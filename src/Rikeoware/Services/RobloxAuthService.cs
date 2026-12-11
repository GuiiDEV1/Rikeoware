using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class RobloxAuthService : IDisposable
{
    private const string RobloxProtocolCommand = @"roblox-player\shell\open\command";
    private const string RobloxProtocolOpenCommand = @"shell\open\command";
    private readonly HttpClient _http;
    private readonly LogService _log;

    public RobloxAuthService(LogService log, HttpClient? http = null)
    {
        _log = log;
        if (http is not null)
        {
            _http = http;
        }
        else
        {
            var handler = new SocketsHttpHandler
            {
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.All,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            };
            _http = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(15)
            };
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/128.0.0.0 Safari/537.36 Rikeoware/1.0");
        }
    }

    public async Task<(bool Success, string UserId, string Username, string DisplayName, string? Error)> ValidateSessionAsync(string cookie, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cookie))
            return (false, string.Empty, string.Empty, string.Empty, "Cookie vazio.");

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://users.roblox.com/v1/users/authenticated");
            req.Headers.TryAddWithoutValidation("Cookie", $".ROBLOSECURITY={cookie.Trim()}");

            using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
            {
                var code = (int)res.StatusCode;
                return (false, string.Empty, string.Empty, string.Empty, code == 401 ? "Sessão inválida ou expirada." : $"Erro HTTP {code}");
            }

            var json = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var id = root.TryGetProperty("id", out var idProp) ? idProp.ToString() : string.Empty;
            var name = root.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? string.Empty : string.Empty;
            var displayName = root.TryGetProperty("displayName", out var dispProp) ? dispProp.GetString() ?? name : name;

            return (true, id, name, displayName, null);
        }
        catch (Exception ex)
        {
            _log.Warning($"RobloxAuth: falha ao validar sessão ({ex.Message})");
            return (false, string.Empty, string.Empty, string.Empty, ex.Message);
        }
    }

    public async Task<string> GetAvatarHeadshotAsync(string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId)) return string.Empty;

        try
        {
            var url = $"https://thumbnails.roblox.com/v1/users/avatar-headshot?userIds={Uri.EscapeDataString(userId)}&size=150x150&format=Png&isCircular=true";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode) return string.Empty;

            var json = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("data", out var data) && data.GetArrayLength() > 0)
            {
                var item = data[0];
                if (item.TryGetProperty("imageUrl", out var imgUrl))
                {
                    return imgUrl.GetString() ?? string.Empty;
                }
            }
        }
        catch (Exception ex)
        {
            _log.Warning($"RobloxAuth: falha ao obter thumbnail ({ex.Message})");
        }

        return string.Empty;
    }

    public async Task<string?> GetCSRFTokenAsync(string cookie, CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://auth.roblox.com/v1/authentication-ticket/");
            req.Headers.TryAddWithoutValidation("Cookie", $".ROBLOSECURITY={cookie.Trim()}");
            req.Headers.TryAddWithoutValidation("Referer", "https://www.roblox.com/");
            req.Headers.TryAddWithoutValidation("Origin", "https://www.roblox.com");
            req.Content = new StringContent("{}", Encoding.UTF8, "application/json");

            using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);

            if (res.Headers.TryGetValues("x-csrf-token", out var values))
                return values.FirstOrDefault();

            if (res.StatusCode == HttpStatusCode.Forbidden && res.Headers.TryGetValues("x-csrf-token", out var fValues))
                return fValues.FirstOrDefault();
        }
        catch (Exception ex)
        {
            _log.Warning($"RobloxAuth: erro ao obter CSRF token ({ex.Message})");
        }

        return null;
    }

    public async Task<string?> GetAuthTicketAsync(string cookie, CancellationToken ct = default)
    {
        var csrf = await GetCSRFTokenAsync(cookie, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(csrf))
        {
            _log.Warning("RobloxAuth: não foi possível obter o CSRF token para a requisição de ticket.");
            return null;
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://auth.roblox.com/v1/authentication-ticket/");
            req.Headers.TryAddWithoutValidation("Cookie", $".ROBLOSECURITY={cookie.Trim()}");
            req.Headers.TryAddWithoutValidation("X-CSRF-TOKEN", csrf);
            req.Headers.TryAddWithoutValidation("Referer", "https://www.roblox.com/");
            req.Headers.TryAddWithoutValidation("Origin", "https://www.roblox.com");
            req.Headers.TryAddWithoutValidation("RBXAuthenticationNegotiation", "1");
            req.Content = new StringContent("{}", Encoding.UTF8, "application/json");

            using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);

            // 1. Check response header 'rbx-authentication-ticket'
            if (res.Headers.TryGetValues("rbx-authentication-ticket", out var ticketValues))
            {
                var ticket = ticketValues.FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(ticket))
                    return ticket;
            }

            // 2. Check JSON body if header is not present
            if (res.IsSuccessStatusCode)
            {
                var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("ticket", out var ticketProp))
                    return ticketProp.GetString();
            }
            else
            {
                _log.Warning($"RobloxAuth: falha ao gerar ticket HTTP {(int)res.StatusCode}");
            }
        }
        catch (Exception ex)
        {
            _log.Warning($"RobloxAuth: exceção ao gerar ticket ({ex.Message})");
        }

        return null;
    }

    public static string BuildLaunchUri(string ticket, string? placeId = null, string? jobId = null)
    {
        var launchTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var trackerId = Random.Shared.Next(100000, 999999);

        if (!string.IsNullOrWhiteSpace(placeId))
        {
            var cleanPlace = placeId.Trim();
            var launcherUrl = !string.IsNullOrWhiteSpace(jobId)
                ? $"https://assetgame.roblox.com/game/PlaceLauncher.ashx?request=RequestGameJob&placeId={cleanPlace}&gameId={jobId.Trim()}"
                : $"https://assetgame.roblox.com/game/PlaceLauncher.ashx?request=RequestGame&placeId={cleanPlace}";
            var encodedLauncher = Uri.EscapeDataString(launcherUrl);
            return $"roblox-player:1+launchmode:play+gameinfo:{ticket}+launchtime:{launchTime}+placelauncherurl:{encodedLauncher}+browsertrackerid:{trackerId}+robloxLocale:pt_br+gameLocale:pt_br+channel:+LaunchExp:InApp";
        }

        return $"roblox-player:1+launchmode:app+gameinfo:{ticket}+launchtime:{launchTime}+browsertrackerid:{trackerId}+robloxLocale:pt_br+gameLocale:pt_br";
    }

    /// <summary>
    /// Finds the actual Player executable instead of trusting a potentially
    /// stale roblox-player protocol registration. Roblox updates by creating
    /// a new version directory, so the old registration can point to a file
    /// that no longer exists after cleanup.
    /// </summary>
    public static string? FindInstalledPlayerExecutable(string? preferredVersionGuid = null)
    {
        var candidates = new List<string>();
        var localVersions = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Roblox", "Versions");

        try
        {
            if (Directory.Exists(localVersions))
            {
                foreach (var directory in Directory.EnumerateDirectories(localVersions))
                {
                    AddPlayerCandidate(candidates, Path.Combine(directory, "RobloxPlayerBeta.exe"));
                    AddPlayerCandidate(candidates, Path.Combine(directory, "RobloxPlayer.exe"));
                }
            }

            foreach (var root in new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Roblox"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Roblox")
            })
            {
                AddPlayerCandidate(candidates, Path.Combine(root, "RobloxPlayerBeta.exe"));
                AddPlayerCandidate(candidates, Path.Combine(root, "RobloxPlayer.exe"));
            }
        }
        catch
        {
            // A broken or partially removed installation should be reported
            // as unavailable; it must not crash the account launcher.
        }

        return SelectPreferredPlayerExecutable(candidates, preferredVersionGuid);
    }

    public static string? SelectPreferredPlayerExecutable(IEnumerable<string> candidates, string? preferredVersionGuid = null)
    {
        var validCandidates = candidates
            .Where(File.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (!string.IsNullOrWhiteSpace(preferredVersionGuid))
        {
            var preferred = validCandidates.FirstOrDefault(path =>
                string.Equals(
                    Path.GetFileName(Path.GetDirectoryName(path)),
                    preferredVersionGuid.Trim(),
                    StringComparison.OrdinalIgnoreCase));
            if (preferred is not null) return preferred;
        }

        return validCandidates
            .OrderByDescending(GetPlayerTimestamp)
            .FirstOrDefault();
    }

    /// <summary>
    /// Set from settings so Roblox deployments/repairs keep the protocol routed
    /// through Rikeoware instead of undoing the launch interception.
    /// </summary>
    public static bool InterceptLaunches { get; set; }

    /// <summary>
    /// Repairs the per-user protocol registration used by Windows and by
    /// browsers. It does not require administrator privileges.
    /// </summary>
    public static bool RepairPlayerProtocolRegistration(string? executablePath, LogService? log = null)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath)) return false;
        var fileName = Path.GetFileName(executablePath);
        if (!fileName.Equals("RobloxPlayerBeta.exe", StringComparison.OrdinalIgnoreCase) &&
            !fileName.Equals("RobloxPlayer.exe", StringComparison.OrdinalIgnoreCase)) return false;

        try
        {
            var fullPath = Path.GetFullPath(executablePath);
            using var protocol = Registry.CurrentUser.CreateSubKey(@"Software\Classes\roblox-player");
            protocol?.SetValue(string.Empty, "URL:Roblox Game");
            protocol?.SetValue("URL Protocol", string.Empty);
            using var icon = protocol?.CreateSubKey("DefaultIcon");
            icon?.SetValue(string.Empty, $"\"{fullPath}\",0");
            using var command = protocol?.CreateSubKey(RobloxProtocolOpenCommand);
            command?.SetValue(string.Empty, $"\"{fullPath}\" \"%1\"");
            protocol?.DeleteSubKeyTree("roblox-player", throwOnMissingSubKey: false);
            if (InterceptLaunches)
            {
                RobloxProtocolInterceptor.Apply(log);
            }
            else
            {
                log?.Info($"Roblox: protocolo roblox-player apontado para {fullPath}.");
            }
            return true;
        }
        catch (Exception ex)
        {
            log?.Warning($"Roblox: não foi possível reparar o protocolo roblox-player ({ex.Message}).");
            return false;
        }
    }

    public static bool RepairInstalledPlayerProtocol(LogService? log = null) =>
        RepairPlayerProtocolRegistration(FindInstalledPlayerExecutable(), log);

    /// <summary>
    /// Keeps a Start Menu entry available for the portable Player deployment.
    /// Roblox's downloaded version folders are not indexed as applications by
    /// Windows Search on their own.
    /// </summary>
    public static bool RepairPlayerStartMenuShortcut(string? executablePath, LogService? log = null)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath)) return false;
        try
        {
            var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            if (string.IsNullOrWhiteSpace(programs)) return false;
            Directory.CreateDirectory(programs);

            var shortcutPaths = new[]
            {
                Path.Combine(programs, "Roblox Player.lnk"),
                Path.Combine(programs, "Roblox.lnk")
            };
            var fullPath = Path.GetFullPath(executablePath);
            var workingDirectory = Path.GetDirectoryName(fullPath) ?? string.Empty;
            var repaired = false;
            foreach (var shortcutPath in shortcutPaths)
            {
                // Always refresh the generated links so a newly selected
                // Roblox version and the direct Player launch argument are used.
                repaired |= InstallService.CreateShortcut(
                    shortcutPath,
                    fullPath,
                    "Roblox Player",
                    workingDirectory,
                    fullPath,
                    "--app");
            }

            if (repaired) log?.Info("Roblox: entrada do Player restaurada no menu Iniciar.");
            else log?.Warning("Roblox: não foi possível criar a entrada do Player no menu Iniciar.");
            return repaired;
        }
        catch (Exception ex)
        {
            log?.Warning($"Roblox: não foi possível restaurar a entrada do menu Iniciar ({ex.Message}).");
            return false;
        }
    }

    private static string? _lastRepairedExe;
    private static DateTime _lastRepairUtc = DateTime.MinValue;

    public static bool RepairInstalledPlayerIntegration(LogService? log = null, string? preferredVersionGuid = null)
    {
        var executable = FindInstalledPlayerExecutable(preferredVersionGuid);
        if (executable is null) return false;
        if (string.Equals(_lastRepairedExe, executable, StringComparison.OrdinalIgnoreCase) &&
            DateTime.UtcNow - _lastRepairUtc < TimeSpan.FromSeconds(60))
        {
            return false;
        }
        var protocol = RepairPlayerProtocolRegistration(executable, log);
        var shortcut = RepairPlayerStartMenuShortcut(executable, log);
        _lastRepairedExe = executable;
        _lastRepairUtc = DateTime.UtcNow;
        return protocol || shortcut;
    }

    private static void AddPlayerCandidate(ICollection<string> candidates, string path)
    {
        if (File.Exists(path)) candidates.Add(path);
    }

    private static DateTime GetPlayerTimestamp(string path)
    {
        try { return File.GetLastWriteTimeUtc(path); }
        catch { return DateTime.MinValue; }
    }

    private static string? GetRegisteredPlayerExecutable()
    {
        try
        {
            using var command = Registry.ClassesRoot.OpenSubKey(RobloxProtocolCommand);
            var value = command?.GetValue(string.Empty) as string;
            if (string.IsNullOrWhiteSpace(value)) return null;

            var expanded = Environment.ExpandEnvironmentVariables(value).Trim();
            var end = expanded.IndexOf('%');
            if (end >= 0) expanded = expanded[..end].Trim();
            if (expanded.Length >= 2 && expanded[0] == '"' && expanded[^1] == '"')
                expanded = expanded[1..^1];
            else expanded = expanded.Trim('"');

            return File.Exists(expanded) ? Path.GetFullPath(expanded) : null;
        }
        catch { return null; }
    }

    public async Task<(bool Success, string Message)> LaunchPlayerAsync(AccountProfile account, string? placeId = null, string? jobId = null, CancellationToken ct = default)
    {
        var cookie = account.GetSecurityToken();
        if (string.IsNullOrWhiteSpace(cookie))
            return (false, "Esta conta não possui token .ROBLOSECURITY configurado.");

        _log.Info($"Conta {account.Label}: gerando ticket de autenticação...");
        var ticket = await GetAuthTicketAsync(cookie, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(ticket))
        {
            account.IsValid = false;
            return (false, "A sessão desta conta expirou ou o token foi invalidado pelo Roblox. Faça login novamente.");
        }

        var launchUri = BuildLaunchUri(ticket, placeId, jobId);
        _log.Info($"Conta {account.Label}: preparando inicialização do Roblox...");

        var registeredExecutable = GetRegisteredPlayerExecutable();
        try
        {
            if (registeredExecutable is not null)
            {
                _log.Info($"Conta {account.Label}: iniciando Roblox via protocolo roblox-player...");
                Process.Start(new ProcessStartInfo
                {
                    FileName = launchUri,
                    UseShellExecute = true
                });

                account.LastUsedAt = DateTime.UtcNow;
                account.IsValid = true;
                return (true, $"Roblox iniciado com sucesso para {account.Label}!");
            }

            var executable = FindInstalledPlayerExecutable();
            if (executable is null)
                return (false, "O Roblox Player não foi encontrado neste computador. Instale ou atualize o Roblox pelo site oficial e tente novamente.");

            _log.Warning($"Roblox: registro roblox-player ausente ou desatualizado; usando {executable} diretamente.");
            var directStart = new ProcessStartInfo
            {
                FileName = executable,
                WorkingDirectory = Path.GetDirectoryName(executable) ?? Environment.CurrentDirectory,
                UseShellExecute = false
            };
            directStart.ArgumentList.Add(launchUri);
            Process.Start(directStart);
            RepairInstalledPlayerIntegration(_log);

            account.LastUsedAt = DateTime.UtcNow;
            account.IsValid = true;
            return (true, $"Roblox iniciado com sucesso para {account.Label}!");
        }
        catch (Exception ex)
        {
            _log.Warning($"RobloxAuth: erro ao iniciar o Player ({ex.Message})");

            // The protocol can remain registered while pointing to a deleted
            // version. Retry once using the newest executable we can find.
            var executable = FindInstalledPlayerExecutable();
            if (executable is null || string.Equals(executable, registeredExecutable, StringComparison.OrdinalIgnoreCase))
                return (false, $"Não foi possível iniciar o Roblox Player: {ex.Message}");

            try
            {
                var directStart = new ProcessStartInfo
                {
                    FileName = executable,
                    WorkingDirectory = Path.GetDirectoryName(executable) ?? Environment.CurrentDirectory,
                    UseShellExecute = false
                };
                directStart.ArgumentList.Add(launchUri);
                Process.Start(directStart);
                RepairInstalledPlayerIntegration(_log);
                account.LastUsedAt = DateTime.UtcNow;
                account.IsValid = true;
                return (true, $"Roblox iniciado com sucesso para {account.Label}!");
            }
            catch (Exception fallbackEx)
            {
                _log.Warning($"RobloxAuth: fallback direto também falhou ({fallbackEx.Message})");
                return (false, $"Não foi possível iniciar o Roblox Player: {fallbackEx.Message}");
            }
        }
    }

    public void Dispose()
    {
        _http.Dispose();
    }
}
