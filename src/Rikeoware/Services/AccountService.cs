using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Rikeoware.Models;

namespace Rikeoware.Services;

public interface IAccountStore
{
    void Update(AccountProfile account);
}

public sealed class AccountService : IAccountStore
{
    private readonly JsonFileService _json;
    private readonly LogService _log;
    private readonly string _accountsFile;
    private readonly string _browserProfilesDirectory;
    private readonly object _gate = new();
    private readonly List<AccountProfile> _accounts = [];

    public AccountService(JsonFileService json, LogService log, string? accountsFile = null, string? browserProfilesDirectory = null)
    {
        _json = json;
        _log = log;
        _accountsFile = accountsFile ?? AppPaths.AccountsFile;
        _browserProfilesDirectory = browserProfilesDirectory ?? AppPaths.BrowserProfilesDirectory;
        Load();
    }

    public IReadOnlyList<AccountProfile> GetAll()
    {
        lock (_gate) return _accounts.ToArray();
    }

    public string GetSuggestedDisplayName()
    {
        lock (_gate)
        {
            var number = 1;
            while (_accounts.Any(account => string.Equals(account.Label, $"Conta {number}", StringComparison.OrdinalIgnoreCase)))
                number++;

            return $"Conta {number}";
        }
    }

    public AccountProfile Create(string displayName, string username, string userId, string browserKind)
    {
        var account = new AccountProfile
        {
            Alias = displayName.Trim(),
            Username = username.Trim().TrimStart('@'),
            UserId = userId.Trim(),
            BrowserKind = browserKind.Equals("Edge", StringComparison.OrdinalIgnoreCase) ? "Edge" : "Chrome"
        };
        account.BrowserProfilePath = Path.Combine(_browserProfilesDirectory, account.Id, account.BrowserKind.ToLowerInvariant());
        Directory.CreateDirectory(account.BrowserProfilePath);
        lock (_gate) _accounts.Add(account);
        Save();
        return account;
    }

    public AccountProfile CreateOrUpdate(string cookie, string userId, string username, string displayName, string avatarUrl, string? alias = null)
    {
        lock (_gate)
        {
            var existing = _accounts.FirstOrDefault(x =>
                (!string.IsNullOrWhiteSpace(userId) && string.Equals(x.UserId, userId, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(username) && string.Equals(x.Username, username, StringComparison.OrdinalIgnoreCase)));

            if (existing is not null)
            {
                existing.SetSecurityToken(cookie);
                existing.UserId = userId;
                existing.Username = username;
                existing.DisplayName = displayName;
                if (!string.IsNullOrWhiteSpace(avatarUrl)) existing.AvatarUrl = avatarUrl;
                if (!string.IsNullOrWhiteSpace(alias)) existing.Alias = alias;
                existing.IsValid = true;
                existing.LoginConfirmedAt = DateTime.UtcNow;
                existing.LastValidatedAt = DateTime.UtcNow;
                Save();
                return existing;
            }

            var account = new AccountProfile
            {
                UserId = userId,
                Username = username,
                DisplayName = displayName,
                AvatarUrl = avatarUrl,
                Alias = alias ?? string.Empty,
                IsValid = true,
                LoginConfirmedAt = DateTime.UtcNow,
                LastValidatedAt = DateTime.UtcNow
            };
            account.SetSecurityToken(cookie);
            account.BrowserProfilePath = Path.Combine(_browserProfilesDirectory, account.Id);
            Directory.CreateDirectory(account.BrowserProfilePath);
            _accounts.Add(account);
            Save();
            return account;
        }
    }

    public void Update(AccountProfile account)
    {
        if (account is null) return;
        lock (_gate)
        {
            var index = _accounts.FindIndex(x => x.Id.Equals(account.Id, StringComparison.OrdinalIgnoreCase));
            if (index >= 0) _accounts[index] = account;
        }
        Save();
    }

    public bool Remove(string accountId)
    {
        lock (_gate)
        {
            var removed = _accounts.RemoveAll(x => x.Id.Equals(accountId, StringComparison.OrdinalIgnoreCase)) > 0;
            if (!removed) return false;
        }
        // The isolated browser profile is deliberately retained. Removing the
        // Rikeoware entry must not unexpectedly delete a user's browser data.
        Save();
        return true;
    }

    public void ConfirmIdentity(AccountProfile account, AccountIdentityResult identity)
    {
        if (account is null || !identity.Success) return;
        if (!string.IsNullOrWhiteSpace(identity.Username)) account.Username = identity.Username.Trim().TrimStart('@');
        if (string.IsNullOrWhiteSpace(account.DisplayName) && !string.IsNullOrWhiteSpace(identity.DisplayName))
            account.DisplayName = identity.DisplayName.Trim();
        if (!string.IsNullOrWhiteSpace(identity.UserId)) account.UserId = identity.UserId.Trim();
        account.LoginConfirmedAt = DateTime.UtcNow;
        Update(account);
    }

    public void Load()
    {
        try
        {
            var loaded = _json.Load(_accountsFile, new List<AccountProfile>());
            lock (_gate)
            {
                _accounts.Clear();
                _accounts.AddRange(loaded.Where(IsValid));
            }
        }
        catch (Exception ex) { _log.Warning($"Contas: não foi possível carregar perfis ({ex.Message})."); }
    }

    private void Save()
    {
        try
        {
            lock (_gate) _json.Save(_accountsFile, _accounts.ToArray());
        }
        catch (Exception ex) { _log.Warning($"Contas: não foi possível salvar perfis ({ex.Message})."); }
    }

    private static bool IsValid(AccountProfile account) => account is not null &&
        !string.IsNullOrWhiteSpace(account.Id) &&
        !string.IsNullOrWhiteSpace(account.BrowserProfilePath);
}

public interface IBrowserProfileLauncher
{
    Task<BrowserLaunchResult> OpenRobloxAsync(AccountProfile account, string url, CancellationToken cancellationToken = default);
}

public sealed record BrowserLaunchResult(bool Success, string Message, int? BrowserProcessId = null);

public interface IRobloxProcessProbe
{
    IReadOnlyList<int> GetRunningProcessIds();
}

public sealed class BrowserProfileLauncher(LogService log) : IBrowserProfileLauncher
{
    public static int GetDebuggingPort(string accountId)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(accountId ?? string.Empty));
        var hash = BitConverter.ToInt32(bytes, 0) & 0x7fffffff;
        return 9222 + (hash % 700);
    }

    public Task<BrowserLaunchResult> OpenRobloxAsync(AccountProfile account, string url, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (account is null || string.IsNullOrWhiteSpace(account.BrowserProfilePath))
            return Task.FromResult(new BrowserLaunchResult(false, "O perfil da conta não está configurado."));

        try
        {
            Directory.CreateDirectory(account.BrowserProfilePath);
            var executable = FindBrowser(account.BrowserKind);
            if (executable is null)
                return Task.FromResult(new BrowserLaunchResult(false, "Chrome ou Edge não foi encontrado para abrir o perfil da conta."));

            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = executable,
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(executable) ?? AppContext.BaseDirectory
            };
            startInfo.ArgumentList.Add($"--user-data-dir={account.BrowserProfilePath}");
            startInfo.ArgumentList.Add("--new-window");
            startInfo.ArgumentList.Add("--no-first-run");
            startInfo.ArgumentList.Add("--no-default-browser-check");
            startInfo.ArgumentList.Add($"--remote-debugging-address=127.0.0.1");
            startInfo.ArgumentList.Add($"--remote-debugging-port={GetDebuggingPort(account.Id)}");
            startInfo.ArgumentList.Add(url);
            var process = System.Diagnostics.Process.Start(startInfo);
            if (process is null) return Task.FromResult(new BrowserLaunchResult(false, "Não foi possível iniciar o navegador."));
            log.Info($"Conta {account.Label}: navegador isolado iniciado.");
            return Task.FromResult(new BrowserLaunchResult(true, "Navegador da conta iniciado.", process.Id));
        }
        catch (Exception ex)
        {
            log.Warning($"Conta {account.Label}: falha ao abrir o navegador ({ex.Message}).");
            return Task.FromResult(new BrowserLaunchResult(false, "Não foi possível abrir o perfil do navegador."));
        }
    }

    private static string? FindBrowser(string browserKind)
    {
        var candidates = browserKind.Equals("Edge", StringComparison.OrdinalIgnoreCase)
            ? new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft", "Edge", "Application", "msedge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Edge", "Application", "msedge.exe")
            }
            : new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google", "Chrome", "Application", "chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "Application", "chrome.exe")
            };
        return candidates.FirstOrDefault(File.Exists);
    }
}

public enum AccountLaunchMode
{
    Player,
    BrowserProfile
}

public enum AccountValidationStatus
{
    NotAttempted,
    BlockedBySettings,
    BrowserStarted,
    PlayerStarted,
    BrowserFailed,
    RobloxRejected
}

public sealed record AccountLaunchResult(
    bool Success,
    string Message,
    AccountProfile Account,
    AccountLaunchMode Mode = AccountLaunchMode.Player,
    AccountValidationStatus ValidationStatus = AccountValidationStatus.NotAttempted,
    int? PlayerProcessId = null,
    int? BrowserProcessId = null);

public interface IAccountLaunchService
{
    Task<BrowserLaunchResult> OpenLoginAsync(AccountProfile account, CancellationToken cancellationToken = default);
    Task<AccountIdentityResult> ConfirmLoginAsync(AccountProfile account, CancellationToken cancellationToken = default);
    Task<AccountLaunchResult> LaunchAsync(AccountProfile account, string? placeId = null, string? jobId = null, AccountLaunchMode mode = AccountLaunchMode.Player, CancellationToken cancellationToken = default);
}

public sealed class AccountLaunchService(
    IAccountStore accounts,
    IBrowserProfileLauncher browser,
    IRobloxProcessProbe roblox,
    MultiInstanceService multiInstance,
    LogService log,
    TimeSpan? playerLaunchTimeout = null,
    TimeSpan? playerPollInterval = null,
    IBrowserIdentityService? identity = null,
    RobloxAuthService? robloxAuth = null) : IAccountLaunchService
{
    private readonly TimeSpan _playerLaunchTimeout = playerLaunchTimeout ?? TimeSpan.FromSeconds(20);
    private readonly TimeSpan _playerPollInterval = playerPollInterval ?? TimeSpan.FromMilliseconds(500);
    private readonly IBrowserIdentityService _identity = identity ?? new BrowserIdentityService(log);
    private readonly RobloxAuthService _robloxAuth = robloxAuth ?? new RobloxAuthService(log);

    public async Task<BrowserLaunchResult> OpenLoginAsync(AccountProfile account, CancellationToken cancellationToken = default)
    {
        var result = await browser.OpenRobloxAsync(account, "https://www.roblox.com/home", cancellationToken).ConfigureAwait(false);
        if (result.Success)
        {
            account.LastUsedAt = DateTime.UtcNow;
            accounts.Update(account);
        }
        return result;
    }

    public async Task<AccountIdentityResult> ConfirmLoginAsync(AccountProfile account, CancellationToken cancellationToken = default)
    {
        var identity = await _identity.ReadAsync(account, cancellationToken).ConfigureAwait(false);
        if (identity.Success)
        {
            if (!string.IsNullOrWhiteSpace(identity.Username)) account.Username = identity.Username;
            if (string.IsNullOrWhiteSpace(account.DisplayName) && !string.IsNullOrWhiteSpace(identity.DisplayName))
                account.DisplayName = identity.DisplayName;
            if (!string.IsNullOrWhiteSpace(identity.UserId)) account.UserId = identity.UserId;
            account.LoginConfirmedAt = DateTime.UtcNow;
            accounts.Update(account);
        }
        return identity;
    }

    public async Task<AccountLaunchResult> LaunchAsync(AccountProfile account, string? placeId = null, string? jobId = null, AccountLaunchMode mode = AccountLaunchMode.Player, CancellationToken cancellationToken = default)
    {
        if (account is null)
            return new(false, "Conta não selecionada.", new AccountProfile());

        var requestedPlayer = mode == AccountLaunchMode.Player;
        var before = roblox.GetRunningProcessIds().ToHashSet();
        if (requestedPlayer && before.Count > 0 && !multiInstance.IsEnabled)
            return new(false, "Ative 'Permitir múltiplas instâncias' para abrir outra conta sem fechar as sessões atuais.", account, mode, AccountValidationStatus.BlockedBySettings);

        if (requestedPlayer && multiInstance.IsEnabled)
        {
            multiInstance.AcquireMutex();
            if (before.Count > 0 && !multiInstance.IsMutexAcquired)
                return new(false, "O Roblox já estava aberto antes do Rikeoware assumir o controle do singleton. Feche o Roblox atual uma vez para permitir múltiplas instâncias.", account, mode, AccountValidationStatus.BlockedBySettings);

            try
            {
                (roblox as RobloxService)?.MergeFastFlags(new Dictionary<string, object>
                {
                    ["FFlagEnableWindowsAppReloadCheck"] = false,
                    ["FFlagEnableLocalLaunchNoReload"] = false,
                    ["FFlagEnableNoReloadTrayWithWebPlayELT"] = false,
                    ["FFlagEnableNoReloadTTIFlow"] = false
                });
            }
            catch { }
        }

        // 1. Direct Roblox Player launch via roblox-player: protocol using RAM authentication ticket
        var cookie = account.GetSecurityToken();
        if (!string.IsNullOrWhiteSpace(cookie))
        {
            var rbxResult = await _robloxAuth.LaunchPlayerAsync(account, placeId, jobId, cancellationToken).ConfigureAwait(false);
            if (!rbxResult.Success)
            {
                accounts.Update(account);
                return new(false, rbxResult.Message, account, mode, AccountValidationStatus.RobloxRejected);
            }

            account.LastUsedAt = DateTime.UtcNow;
            accounts.Update(account);

            var deadline = DateTime.UtcNow.Add(_playerLaunchTimeout);
            while (DateTime.UtcNow < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var playerId = roblox.GetRunningProcessIds().FirstOrDefault(id => !before.Contains(id));
                if (playerId > 0)
                {
                    multiInstance.Track(account.Id, playerId);
                    log.Info($"Conta {account.Label}: Roblox iniciado no processo {playerId}.");
                    return new(true, $"Roblox iniciado na conta {account.Label}.", account, AccountLaunchMode.Player, AccountValidationStatus.PlayerStarted, playerId);
                }
                await Task.Delay(_playerPollInterval, cancellationToken).ConfigureAwait(false);
            }

            return new(true, $"Roblox iniciado na conta {account.Label}.", account, AccountLaunchMode.Player, AccountValidationStatus.PlayerStarted);
        }

        // Fallback for legacy accounts without security token
        var url = BuildLaunchUrl(placeId, jobId);
        var browserResult = await browser.OpenRobloxAsync(account, url, cancellationToken).ConfigureAwait(false);
        if (!browserResult.Success)
            return new(false, browserResult.Message, account, mode, AccountValidationStatus.BrowserFailed, BrowserProcessId: browserResult.BrowserProcessId);

        account.LastUsedAt = DateTime.UtcNow;
        accounts.Update(account);
        if (!requestedPlayer)
            return new AccountLaunchResult(true, $"Perfil de {account.Label} aberto. Escolha um jogo no navegador para iniciar o Player.", account, AccountLaunchMode.BrowserProfile, AccountValidationStatus.BrowserStarted, BrowserProcessId: browserResult.BrowserProcessId);

        var deadlineFallback = DateTime.UtcNow.Add(_playerLaunchTimeout);
        while (DateTime.UtcNow < deadlineFallback)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var playerId = roblox.GetRunningProcessIds().FirstOrDefault(id => !before.Contains(id));
            if (playerId > 0)
            {
                multiInstance.Track(account.Id, playerId);
                log.Info($"Conta {account.Label}: Roblox iniciado no processo {playerId}.");
                return new(true, $"Roblox iniciado na conta {account.Label}.", account, AccountLaunchMode.Player, AccountValidationStatus.PlayerStarted, playerId, browserResult.BrowserProcessId);
            }
            await Task.Delay(_playerPollInterval, cancellationToken).ConfigureAwait(false);
        }

        return new(false, "O navegador foi aberto, mas o Roblox não criou uma nova instância. O cliente pode ter bloqueado a sessão paralela.", account, AccountLaunchMode.Player, AccountValidationStatus.RobloxRejected, BrowserProcessId: browserResult.BrowserProcessId);
    }

    public static string BuildLaunchUrl(string? placeId, string? jobId)
    {
        if (string.IsNullOrWhiteSpace(placeId)) return "https://www.roblox.com/home";
        var query = $"placeId={Uri.EscapeDataString(placeId)}";
        if (!string.IsNullOrWhiteSpace(jobId)) query += $"&gameInstanceId={Uri.EscapeDataString(jobId)}";
        return $"https://www.roblox.com/games/start?{query}";
    }
}
