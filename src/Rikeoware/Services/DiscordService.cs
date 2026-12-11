using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class DiscordService(
    LogService log,
    RobloxLogService robloxLogs,
    SettingsService settings,
    AccountService accounts,
    MultiInstanceService instances) : IDisposable
{
    private const string ClientId = "1543207651683598436";
    private readonly CancellationTokenSource _stopping = new();
    private Task? _loop;
    private string? _currentPlace;
    private string? _currentAccountId;
    private DateTimeOffset? _started;
    private NamedPipeClientStream? _pipe;
    private DateTimeOffset _lastConnectionWarning;
    private string? _lastStateKey;
    private DateTimeOffset _previewUntil;
    private int _disposed;
    private string _currentPage = "dashboard";
    private readonly DateTimeOffset _launcherStarted = DateTimeOffset.UtcNow;

    public bool IsRunning => _loop is { IsCompleted: false };
    public bool IsConnected { get; private set; }

    public void SetCurrentPage(string page)
    {
        if (string.IsNullOrWhiteSpace(page)) return;
        _currentPage = page.Trim().ToLowerInvariant();
    }

    public void Start(Func<bool> enabled)
    {
        if (IsRunning) return;
        _loop = Task.Run(async () =>
        {
            while (!_stopping.IsCancellationRequested)
            {
                try
                {
                    if (enabled()) await UpdateAsync(_stopping.Token).ConfigureAwait(false);
                    else await ClearAsync(_stopping.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    IsConnected = false;
                    ClosePipe();
                    if (DateTimeOffset.UtcNow - _lastConnectionWarning > TimeSpan.FromSeconds(30))
                    {
                        _lastConnectionWarning = DateTimeOffset.UtcNow;
                        log.Warning($"Discord RPC: {ex.Message}");
                    }
                }

                var intervalSeconds = Math.Clamp(settings.Current.DiscordRpcUpdateIntervalSeconds, 2, 60);
                var interval = settings.Current.StreamingModeEnabled
                    ? TimeSpan.FromSeconds(Math.Max(10, intervalSeconds))
                    : TimeSpan.FromSeconds(intervalSeconds);
                await Task.Delay(interval, _stopping.Token).ConfigureAwait(false);
            }
        }, _stopping.Token);
    }

    private async Task UpdateAsync(CancellationToken cancellationToken)
    {
        if (_previewUntil > DateTimeOffset.UtcNow) return;
        var state = await robloxLogs.ReadLatestAsync(cancellationToken).ConfigureAwait(false);
        var account = await ResolveActiveAccountAsync(state, cancellationToken).ConfigureAwait(false);
        var accountKey = account?.UserId ?? account?.Id ?? string.Empty;

        if (!state.IsActive || string.IsNullOrWhiteSpace(state.PlaceId))
        {
            if (!settings.Current.DiscordRpcShowWhenRobloxClosed)
            {
                var inactiveKey = "inactive";
                if (_lastStateKey != inactiveKey)
                {
                    _lastStateKey = inactiveKey;
                    log.Info("Discord RPC estado: sem sessão ativa (Roblox fechado)");
                }
                await ClearAsync(cancellationToken).ConfigureAwait(false);
                return;
            }

            var standbyKey = $"standby:{_currentPage}:{accountKey}";
            if (_lastStateKey != standbyKey)
            {
                _lastStateKey = standbyKey;
                log.Info($"Discord RPC estado: Rikeoware ativo ({FormatPageName(_currentPage)})");
            }

            await UpdateStandbyAsync(account, cancellationToken).ConfigureAwait(false);
            return;
        }

        var stateKey = $"active:{state.PlaceId}:{state.UniverseId}:{accountKey}";
        if (_lastStateKey != stateKey)
        {
            _lastStateKey = stateKey;
            log.Info($"Discord RPC estado: jogando (Place {state.PlaceId})");
        }

        if (!await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false)) return;

        if (_currentPlace != state.PlaceId || _currentAccountId != accountKey)
        {
            _currentPlace = state.PlaceId;
            _currentAccountId = accountKey;
            _started = DateTimeOffset.UtcNow;
        }

        var gameName = await robloxLogs.ResolveGameNameAsync(state.UniverseId, cancellationToken).ConfigureAwait(false);
        var streaming = settings.Current.StreamingModeEnabled;
        var details = streaming ? "Rikeoware" : Render(settings.Current.DiscordRpcDetails, gameName, state, account);
        var stateText = streaming ? "Jogando Roblox" : Render(settings.Current.DiscordRpcState, gameName, state, account);
        var buttons = BuildButtons(gameName, state, account, streaming);
        var assets = await BuildAssetsAsync(settings.Current, gameName, state, account, cancellationToken).ConfigureAwait(false);

        await SendActivityAsync(details, stateText, assets, buttons, cancellationToken).ConfigureAwait(false);
    }

    private async Task UpdateStandbyAsync(AccountProfile? account, CancellationToken cancellationToken)
    {
        if (!await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false)) return;

        _currentPlace = null;
        var streaming = settings.Current.StreamingModeEnabled;
        var details = streaming ? "Rikeoware" : FormatPageName(_currentPage);
        var stateText = streaming ? "Rikeoware" : (settings.Current.DiscordRpcShowAccount && !string.IsNullOrWhiteSpace(account?.DisplayName ?? account?.Username)
            ? $"Roblox pronto para iniciar ({account!.DisplayName ?? account.Username})"
            : "Roblox pronto para iniciar");

        var buttons = new List<object>();
        if (!streaming)
        {
            buttons.Add(new { label = "Acessar Rikeoware", url = "https://noozy.app" });
            buttons.Add(new { label = "Discord Oficial", url = "https://discord.gg/DpJDjRdwMj" });
        }

        var assets = new Dictionary<string, object>
        {
            ["large_image"] = "rikeoware-rpc",
            ["large_text"] = "Rikeoware"
        };

        if (settings.Current.DiscordRpcShowAccount && account is not null)
        {
            var avatarUrl = await robloxLogs.ResolveAvatarUrlAsync(account.UserId, cancellationToken).ConfigureAwait(false);
            var smallImg = avatarUrl ?? (IsWebUrl(account.AvatarUrl) ? account.AvatarUrl : null);
            if (!string.IsNullOrWhiteSpace(smallImg))
            {
                assets["small_image"] = smallImg;
                assets["small_text"] = account.DisplayName ?? account.Username;
            }
        }

        await SendActivityAsync(details, stateText, assets, buttons, cancellationToken, isStandby: true).ConfigureAwait(false);
    }

    /// <summary>Publishes the configured RPC with sample data so users can validate their layout without launching Roblox.</summary>
    public async Task<bool> TestPreviewAsync(CancellationToken cancellationToken = default)
    {
        var sample = new RobloxLogState("123456789", "987654321", "8405bebf-53bf-411c-93cb-232a142c3ec4", "127.0.0.1", "53640", DateTime.UtcNow);
        if (!await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false)) return false;

        _previewUntil = DateTimeOffset.UtcNow.AddSeconds(8);
        var gameName = "Fish an Anime RNG";
        var account = await ResolveActiveAccountAsync(sample, cancellationToken, isPreview: true).ConfigureAwait(false);
        var streaming = settings.Current.StreamingModeEnabled;
        var details = streaming ? "Rikeoware" : Render(settings.Current.DiscordRpcDetails, gameName, sample, account);
        var stateText = streaming ? "Jogando Roblox" : Render(settings.Current.DiscordRpcState, gameName, sample, account);
        var buttons = BuildButtons(gameName, sample, account, streaming);
        var assets = await BuildAssetsAsync(settings.Current, gameName, sample, account, cancellationToken).ConfigureAwait(false);

        await SendActivityAsync(details, stateText, assets, buttons, cancellationToken, preview: true).ConfigureAwait(false);
        _ = ClearPreviewAfterDelayAsync();
        return true;
    }

    private async Task SendActivityAsync(string details, string stateText, Dictionary<string, object> assets, List<object> buttons, CancellationToken cancellationToken, bool preview = false, bool isStandby = false)
    {
        await SendAsync(1, new
        {
            cmd = "SET_ACTIVITY",
            args = new
            {
                pid = Environment.ProcessId,
                activity = new
                {
                    type = ResolveActivityType(settings.Current.DiscordRpcActivityType),
                    details,
                    state = stateText,
                    timestamps = settings.Current.DiscordRpcShowTimestamps
                        ? new { start = (preview ? DateTimeOffset.UtcNow : (isStandby ? _launcherStarted : _started ?? DateTimeOffset.UtcNow)).ToUnixTimeSeconds() }
                        : null,
                    assets,
                    buttons
                }
            },
            nonce = Guid.NewGuid().ToString("N")
        }, cancellationToken).ConfigureAwait(false);
    }

    private static string FormatPageName(string page) => page?.ToLowerInvariant() switch
    {
        "fastflags" => "Configurando FastFlags",
        "presets" => "Explorando Presets",
        "integrations" => "Ajustando Integrações",
        "servers" => "Navegador de Servidores",
        "versions" => "Gerenciador de Versões",
        "accounts" => "Gerenciando Contas",
        "tweaks" => "Ajustes de Desempenho",
        "logs" => "Consultando Logs",
        "noozy-ai" => "Rikeoware AI Assistente",
        "settings" => "Personalizando Rikeoware",
        "accessibility" => "Ajustando Acessibilidade",
        _ => "Navegando no Dashboard"
    };

    private List<object> BuildButtons(string gameName, RobloxLogState state, AccountProfile? account, bool streaming)
    {
        var buttons = new List<object>();
        if (streaming) return buttons;

        var button1Label = Render(settings.Current.DiscordRpcButton1Label, gameName, state, account);
        var button1Url = Render(settings.Current.DiscordRpcButton1Url, gameName, state, account);
        if (!string.IsNullOrWhiteSpace(button1Label))
        {
            var url = string.IsNullOrWhiteSpace(button1Url) ? RobloxLogService.BuildJoinUrl(state) : button1Url;
            if (IsWebUrl(url)) buttons.Add(new { label = button1Label, url });
        }

        var button2Label = Render(settings.Current.DiscordRpcButton2Label, gameName, state, account);
        var button2Url = Render(settings.Current.DiscordRpcButton2Url, gameName, state, account);
        if (!string.IsNullOrWhiteSpace(button2Label) && IsWebUrl(button2Url))
            buttons.Add(new { label = button2Label, url = button2Url });
        return buttons;
    }

    private async Task<Dictionary<string, object>> BuildAssetsAsync(AppSettings current, string gameName, RobloxLogState state, AccountProfile? account, CancellationToken cancellationToken)
    {
        var assets = new Dictionary<string, object>();
        var largeImage = await ResolveImageAsync(current.DiscordRpcLargeImageMode, current.DiscordRpcLargeImageValue, state, account, current.DiscordRpcShowAccount, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(largeImage))
        {
            assets["large_image"] = largeImage;
            var largeText = Render(current.DiscordRpcLargeText, gameName, state, account);
            if (!string.IsNullOrWhiteSpace(largeText)) assets["large_text"] = largeText;
        }

        var smallImage = await ResolveImageAsync(current.DiscordRpcSmallImageMode, current.DiscordRpcSmallImageValue, state, account, current.DiscordRpcShowAccount, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(smallImage))
        {
            assets["small_image"] = smallImage;
            var smallText = Render(current.DiscordRpcSmallText, gameName, state, account);
            if (!string.IsNullOrWhiteSpace(smallText)) assets["small_text"] = smallText;
        }
        return assets;
    }

    private async Task<string?> ResolveImageAsync(string mode, string value, RobloxLogState state, AccountProfile? account, bool showAccount, CancellationToken cancellationToken)
    {
        switch (mode)
        {
            case "Game":
                return await robloxLogs.ResolveGameIconUrlAsync(state.UniverseId, cancellationToken).ConfigureAwait(false) ?? "rikeoware-rpc";
            case "Rikeoware":
                return "rikeoware-rpc";
            case "Asset":
                return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            case "Url":
                return IsWebUrl(value) ? value.Trim() : null;
            case "AccountAvatar":
                if (!showAccount || account is null) return null;
                var resolvedAvatar = await robloxLogs.ResolveAvatarUrlAsync(account.UserId, cancellationToken).ConfigureAwait(false);
                return resolvedAvatar ?? (IsWebUrl(account.AvatarUrl) ? account.AvatarUrl : null);
            case "None":
                return null;
            default:
                return null;
        }
    }

    private string Render(string? template, string gameName, RobloxLogState state, AccountProfile? account) =>
        (string.IsNullOrWhiteSpace(template) ? string.Empty : template.Trim())
            .Replace("{game}", gameName, StringComparison.OrdinalIgnoreCase)
            .Replace("{placeId}", settings.Current.DiscordRpcShowServer ? state.PlaceId ?? string.Empty : string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{universeId}", settings.Current.DiscordRpcShowServer ? state.UniverseId ?? string.Empty : string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{jobId}", settings.Current.DiscordRpcShowServer ? state.JobId ?? string.Empty : string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{serverIp}", settings.Current.DiscordRpcShowServer ? state.ServerIp ?? string.Empty : string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{username}", settings.Current.DiscordRpcShowAccount ? account?.Username ?? string.Empty : string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{displayName}", settings.Current.DiscordRpcShowAccount ? account?.DisplayName ?? account?.Alias ?? string.Empty : string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{userId}", settings.Current.DiscordRpcShowAccount ? account?.UserId ?? string.Empty : string.Empty, StringComparison.OrdinalIgnoreCase);

    private async Task<AccountProfile?> ResolveActiveAccountAsync(RobloxLogState state, CancellationToken cancellationToken, bool isPreview = false)
    {
        // 1. If we have a detected UserId from the active Roblox session log, prefer it over anything else
        if (!string.IsNullOrWhiteSpace(state.UserId))
        {
            var localMatch = accounts.GetAll()
                .FirstOrDefault(account => string.Equals(account.UserId, state.UserId, StringComparison.OrdinalIgnoreCase));
            if (localMatch is not null) return localMatch;

            // External account (not registered in Rikeoware): resolve live username, displayName and avatar
            var userInfo = await robloxLogs.ResolveUserInfoAsync(state.UserId, cancellationToken).ConfigureAwait(false);
            var avatarUrl = await robloxLogs.ResolveAvatarUrlAsync(state.UserId, cancellationToken).ConfigureAwait(false);
            return new AccountProfile
            {
                Id = "external_" + state.UserId,
                UserId = state.UserId,
                Username = userInfo?.Username ?? ("user_" + state.UserId),
                DisplayName = userInfo?.DisplayName ?? userInfo?.Username ?? ("user_" + state.UserId),
                AvatarUrl = avatarUrl ?? string.Empty
            };
        }

        // 2. Tracked instances started from Rikeoware multi-instance
        var tracked = instances.GetTrackedInstances();
        var available = accounts.GetAll()
            .Where(account => !string.IsNullOrWhiteSpace(account.UserId) || IsWebUrl(account.AvatarUrl))
            .ToArray();
        if (available.Length == 0) return null;

        var trackedAccount = tracked
            .OrderByDescending(instance => instance.StartedAt)
            .Select(instance => available.FirstOrDefault(account => account.Id.Equals(instance.AccountId, StringComparison.OrdinalIgnoreCase)))
            .FirstOrDefault(account => account is not null);
        if (trackedAccount is not null) return trackedAccount;

        // 3. Fallback: only if Roblox is not currently running an untracked unknown session
        // (if active in-game but no UserId was found yet, returning an alt account would show the wrong user)
        if (state.IsActive && !isPreview) return null;

        return available
            .OrderByDescending(account => account.LastUsedAt ?? account.LoginConfirmedAt ?? account.CreatedAt)
            .FirstOrDefault();
    }

    private static int ResolveActivityType(string? value) => value?.ToLowerInvariant() switch
    {
        "streaming" => 1,
        "listening" => 2,
        "watching" => 3,
        "competing" => 5,
        _ => 0
    };

    private async Task ClearPreviewAfterDelayAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(8), _stopping.Token).ConfigureAwait(false);
            if (_previewUntil <= DateTimeOffset.UtcNow)
            {
                _previewUntil = default;
                await ClearAsync(_stopping.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
    }

    private static bool IsWebUrl(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) || uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase));

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        _currentPlace = null;
        _currentAccountId = null;
        if (!IsConnected || _pipe is null) return;
        try { await SendAsync(1, new { cmd = "SET_ACTIVITY", args = new { pid = Environment.ProcessId, activity = new { } }, nonce = Guid.NewGuid().ToString("N") }, cancellationToken).ConfigureAwait(false); }
        catch { IsConnected = false; ClosePipe(); }
    }

    private async Task<bool> EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (IsConnected && _pipe is { IsConnected: true }) return true;
        ClosePipe();
        for (var index = 0; index < 10; index++)
        {
            try
            {
                var pipe = new NamedPipeClientStream(".", $"discord-ipc-{index}", PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(1000, cancellationToken).ConfigureAwait(false);
                _pipe = pipe;
                await SendAsync(0, new { v = 1, client_id = ClientId }, cancellationToken).ConfigureAwait(false);
                await ReadFrameAsync(cancellationToken).ConfigureAwait(false);
                IsConnected = true;
                log.Info("Discord Rich Presence conectado.");
                return true;
            }
            catch { ClosePipe(); }
        }
        return false;
    }

    private async Task ReadFrameAsync(CancellationToken cancellationToken)
    {
        if (_pipe is null) throw new IOException("Discord IPC não conectado.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        var header = new byte[8];
        await _pipe.ReadExactlyAsync(header, timeout.Token).ConfigureAwait(false);
        var length = BitConverter.ToInt32(header, 4);
        if (length < 0 || length > 1024 * 1024) throw new InvalidDataException("Resposta IPC inválida.");
        var payload = new byte[length];
        await _pipe.ReadExactlyAsync(payload, timeout.Token).ConfigureAwait(false);
    }

    private async Task SendAsync(int opcode, object payload, CancellationToken cancellationToken)
    {
        if (_pipe is null) throw new IOException("Discord IPC não conectado.");
        var data = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
        var header = new byte[8];
        BitConverter.GetBytes(opcode).CopyTo(header, 0);
        BitConverter.GetBytes(data.Length).CopyTo(header, 4);
        await _pipe.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await _pipe.WriteAsync(data, cancellationToken).ConfigureAwait(false);
        await _pipe.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private void ClosePipe() { IsConnected = false; _pipe?.Dispose(); _pipe = null; }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stopping.Cancel();
        ClosePipe();
        try { _loop?.Wait(TimeSpan.FromSeconds(1)); } catch { }
        try { _stopping.Dispose(); } catch { }
    }
}
