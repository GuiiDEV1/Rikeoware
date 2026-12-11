using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Rikeoware.Models;

namespace Rikeoware.Services;

/// <summary>
/// Manages AFK Farming, automatic reconnection to the same server (JobId recovery),
/// virtual Anti-AFK keep-alive pulses, and smart background resource throttling.
/// </summary>
public sealed class FarmModeService : IDisposable
{
    private readonly LogService _log;
    private readonly SettingsService _settings;
    private readonly RobloxLogService _robloxLogs;
    private readonly RobloxService _roblox;
    private readonly ServerBrowserService _servers;

    private readonly CancellationTokenSource _stopping = new();
    private Task? _loop;
    private readonly object _stateGate = new();

    private bool _hadActiveGame;
    private string? _currentPlaceId;
    private string? _currentJobId;
    private string? _currentGameName;
    private int _reconnectCount;
    private int _consecutiveFailures;
    private DateTime? _farmStartedAt;
    private DateTime _lastAntiAfkPulse = DateTime.MinValue;
    private DateTime _lastRejoinAttempt = DateTime.MinValue;
    private string _statusMessage = "Aguardando ativação do Modo Fazenda";

    public bool IsEnabled => _settings.Current.FarmModeEnabled;
    public string StatusMessage { get { lock (_stateGate) return _statusMessage; } private set { lock (_stateGate) _statusMessage = value; } }
    public string? CurrentPlaceId { get { lock (_stateGate) return _currentPlaceId; } private set { lock (_stateGate) _currentPlaceId = value; } }
    public string? CurrentJobId { get { lock (_stateGate) return _currentJobId; } private set { lock (_stateGate) _currentJobId = value; } }
    public string? CurrentGameName { get { lock (_stateGate) return _currentGameName; } private set { lock (_stateGate) _currentGameName = value; } }
    public int ReconnectCount { get { lock (_stateGate) return _reconnectCount; } private set { lock (_stateGate) _reconnectCount = value; } }
    public int ConsecutiveFailures { get { lock (_stateGate) return _consecutiveFailures; } }
    public DateTime? FarmStartedAt { get { lock (_stateGate) return _farmStartedAt; } private set { lock (_stateGate) _farmStartedAt = value; } }

    public TimeSpan FarmDuration => _farmStartedAt.HasValue ? DateTime.UtcNow - _farmStartedAt.Value : TimeSpan.Zero;

    public event EventHandler? StateChanged;

    #region Win32 P/Invoke
    private const uint WM_KEYDOWN = 0x0100;
    private const uint WM_KEYUP = 0x0101;
    private const uint WM_MOUSEMOVE = 0x0200;
    private const int VK_F15 = 0x7E;

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern int EmptyWorkingSet(IntPtr hProcess);
    #endregion

    public FarmModeService(LogService log, SettingsService settings, RobloxLogService robloxLogs, RobloxService roblox)
        : this(log, settings, robloxLogs, roblox, new ServerBrowserService(log)) { }

    public FarmModeService(LogService log, SettingsService settings, RobloxLogService robloxLogs, RobloxService roblox, ServerBrowserService servers)
    {
        _log = log;
        _settings = settings;
        _robloxLogs = robloxLogs;
        _roblox = roblox;
        _servers = servers;
    }

    public void Start()
    {
        if (_loop is { IsCompleted: false }) return;
        _loop = Task.Run(RunLoopAsync, _stopping.Token);
    }

    public void SetEnabled(bool enabled)
    {
        _settings.Current.FarmModeEnabled = enabled;
        _settings.Save();

        lock (_stateGate)
        {
            if (enabled)
            {
                if (_farmStartedAt == null) _farmStartedAt = DateTime.UtcNow;
                _statusMessage = "Modo Fazenda ativo · monitorando conexões";
                _log.Info("Modo Fazenda ativado pelo usuário.");
            }
            else
            {
                _farmStartedAt = null;
                _consecutiveFailures = 0;
                _statusMessage = "Modo Fazenda pausado";
                _log.Info("Modo Fazenda desativado.");
            }
        }
        NotifyStateChanged();
    }

    public void ResetCounters()
    {
        lock (_stateGate)
        {
            _reconnectCount = 0;
            _consecutiveFailures = 0;
            if (IsEnabled) _farmStartedAt = DateTime.UtcNow;
        }
        NotifyStateChanged();
    }

    public async Task TriggerManualRejoinAsync()
    {
        string? place;
        string? job;
        lock (_stateGate)
        {
            place = _currentPlaceId;
            job = _currentJobId;
        }

        if (string.IsNullOrWhiteSpace(place))
        {
            StatusMessage = "Nenhum jogo anterior foi detectado para reconectar.";
            NotifyStateChanged();
            return;
        }

        await ExecuteRejoinCoreAsync(place, job, forcePlaceOnly: false, CancellationToken.None).ConfigureAwait(false);
    }

    private async Task RunLoopAsync()
    {
        while (!_stopping.IsCancellationRequested)
        {
            try
            {
                if (IsEnabled)
                {
                    await ProcessFarmTickAsync(_stopping.Token).ConfigureAwait(false);
                }

                await Task.Delay(TimeSpan.FromSeconds(2), _stopping.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _log.Warning($"Modo Fazenda loop: {ex.Message}");
                await Task.Delay(3000, _stopping.Token).ConfigureAwait(false);
            }
        }
    }

    private async Task ProcessFarmTickAsync(CancellationToken ct)
    {
        var runningPids = _roblox.GetRunningProcessIds();
        var hasRunning = runningPids.Count > 0;

        RobloxLogState logState;
        try { logState = await _robloxLogs.ReadLatestAsync(ct).ConfigureAwait(false); }
        catch { logState = new RobloxLogState(); }

        var inGame = hasRunning && logState.IsActive && !string.IsNullOrWhiteSpace(logState.PlaceId);

        if (inGame)
        {
            lock (_stateGate)
            {
                _hadActiveGame = true;
                _currentPlaceId = logState.PlaceId;
                if (!string.IsNullOrWhiteSpace(logState.JobId)) _currentJobId = logState.JobId;
                _consecutiveFailures = 0;
                var jobShort = !string.IsNullOrWhiteSpace(_currentJobId) && _currentJobId.Length > 8
                    ? _currentJobId[..8] + "…"
                    : _currentJobId;
                _statusMessage = $"Farm ativo: Place {_currentPlaceId}" + (!string.IsNullOrWhiteSpace(jobShort) ? $" (Server {jobShort})" : "");
            }

            // 1. Anti-AFK keep-alive pulse
            if (_settings.Current.FarmAntiAfk && DateTime.UtcNow - _lastAntiAfkPulse >= TimeSpan.FromMinutes(4))
            {
                SendAntiAfkPulses(runningPids);
                _lastAntiAfkPulse = DateTime.UtcNow;
            }

            // 2. Smart Throttling
            if (_settings.Current.FarmSmartThrottling)
            {
                ApplySmartThrottling(runningPids);
            }

            NotifyStateChanged();
            return;
        }

        // Check if a previously healthy session disconnected
        if (_hadActiveGame && _settings.Current.FarmAutoRejoin)
        {
            if (DateTime.UtcNow - _lastRejoinAttempt < TimeSpan.FromSeconds(_settings.Current.FarmRejoinDelaySeconds + 12))
            {
                // In cooldown or waiting for Roblox to finish booting
                return;
            }

            if (_consecutiveFailures >= 5)
            {
                StatusMessage = "Auto-Rejoin pausado (5 tentativas falharam).";
                NotifyStateChanged();
                return;
            }

            // If the process is still running but disconnected (modal open), kill it
            if (hasRunning)
            {
                _log.Info("Modo Fazenda: Roblox desconectou e ficou preso no modal de erro. Finalizando processo congelado...");
                KillStuckRobloxProcesses(runningPids);
            }

            string? place;
            string? job;
            lock (_stateGate)
            {
                place = _currentPlaceId;
                job = _currentJobId;
            }

            if (!string.IsNullOrWhiteSpace(place))
            {
                var delaySec = Math.Clamp(_settings.Current.FarmRejoinDelaySeconds, 3, 30);
                for (var i = delaySec; i > 0; i--)
                {
                    StatusMessage = $"Desconexão detectada. Reconectando em {i}s...";
                    NotifyStateChanged();
                    await Task.Delay(1000, ct).ConfigureAwait(false);
                }

                int consecutiveFailures;
                lock (_stateGate) consecutiveFailures = _consecutiveFailures;

                if (_settings.Current.FarmRejoinExactServer && consecutiveFailures < 2)
                {
                    await ExecuteRejoinCoreAsync(place, job, forcePlaceOnly: false, ct).ConfigureAwait(false);
                }
                else if (_settings.Current.FarmPreferLowPingServers && consecutiveFailures >= 2)
                {
                    var autoHopped = await TryAutoHopAsync(place, ct).ConfigureAwait(false);
                    if (!autoHopped)
                        await ExecuteRejoinCoreAsync(place, null, forcePlaceOnly: true, ct).ConfigureAwait(false);
                }
                else
                {
                    await ExecuteRejoinCoreAsync(place, null, forcePlaceOnly: true, ct).ConfigureAwait(false);
                }
            }
        }
    }

    private async Task<bool> TryAutoHopAsync(string placeId, CancellationToken ct)
    {
        var maxPing = Math.Clamp(_settings.Current.FarmMaxAcceptablePingMs, 1, 1000);
        try
        {
            var server = await _servers.FindBestLowPingServerAsync(placeId, maxPing, ct).ConfigureAwait(false);
            if (server is null)
            {
                _log.Warning($"Modo Fazenda: nenhum servidor BR disponível abaixo de {maxPing}ms.");
                StatusMessage = "Nenhum servidor BR livre encontrado · usando matchmaking padrão.";
                NotifyStateChanged();
                return false;
            }

            var uri = $"roblox://experiences/start?placeId={Uri.EscapeDataString(placeId)}&gameInstanceId={Uri.EscapeDataString(server.Id)}";
            Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
            lock (_stateGate)
            {
                _reconnectCount++;
                _consecutiveFailures++;
                _statusMessage = $"Auto-Hop BR enviado · {server.PingMs}ms (tentativa {_consecutiveFailures} de 5)";
            }
            _log.Info($"Modo Fazenda: Servidor original fechou. Auto-Hop executado para servidor BR ({server.PingMs}ms).");
            NotifyStateChanged();
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.Warning($"Modo Fazenda: Auto-Hop falhou ({ex.Message}).");
            StatusMessage = "Auto-Hop BR falhou · usando matchmaking padrão.";
            NotifyStateChanged();
            return false;
        }
    }

    private void KillStuckRobloxProcesses(IReadOnlyList<int> pids)
    {
        foreach (var pid in pids)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                if (!p.HasExited) p.Kill();
            }
            catch { }
        }
    }

    private async Task ExecuteRejoinCoreAsync(string placeId, string? jobId, bool forcePlaceOnly, CancellationToken ct)
    {
        await Task.Yield();
        _lastRejoinAttempt = DateTime.UtcNow;

        var targetJob = !forcePlaceOnly && !string.IsNullOrWhiteSpace(jobId) ? jobId.Trim() : null;
        var uri = !string.IsNullOrWhiteSpace(targetJob)
            ? $"roblox://experiences/start?placeId={Uri.EscapeDataString(placeId)}&gameInstanceId={Uri.EscapeDataString(targetJob)}"
            : $"roblox://experiences/start?placeId={Uri.EscapeDataString(placeId)}";

        _log.Info($"Modo Fazenda: Executando auto-rejoin para Place {placeId} " + (!string.IsNullOrWhiteSpace(targetJob) ? $"(Server {targetJob})" : "(Servidor padrão)"));

        try
        {
            var launched = false;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = uri,
                    UseShellExecute = true
                };
                Process.Start(psi);
                launched = true;
            }
            catch (Exception ex)
            {
                _log.Warning($"Modo Fazenda: protocolo roblox:// falhou ({ex.Message}). Tentando via web launcher...");
            }

            if (!launched)
            {
                var webUrl = RobloxLogService.BuildJoinUrl(new RobloxLogState(placeId, JobId: targetJob));
                Process.Start(new ProcessStartInfo(webUrl) { UseShellExecute = true });
            }

            lock (_stateGate)
            {
                _reconnectCount++;
                _consecutiveFailures++;
                _statusMessage = $"Reconexão enviada! (Tentativa {_consecutiveFailures} de 5)";
            }
        }
        catch (Exception ex)
        {
            _log.Warning($"Modo Fazenda: falha ao reconectar ({ex.Message})");
            lock (_stateGate)
            {
                _consecutiveFailures++;
                _statusMessage = $"Falha ao abrir o Roblox: {ex.Message}";
            }
        }

        NotifyStateChanged();
    }

    private void SendAntiAfkPulses(IReadOnlyList<int> pids)
    {
        var sent = 0;
        foreach (var pid in pids)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                var hwnd = p.MainWindowHandle;
                if (hwnd == IntPtr.Zero) continue;

                // Send benign virtual key stroke (VK_F15) and mouse move to update the message queue timestamp
                PostMessage(hwnd, WM_KEYDOWN, (IntPtr)VK_F15, IntPtr.Zero);
                Thread.Sleep(30);
                PostMessage(hwnd, WM_KEYUP, (IntPtr)VK_F15, IntPtr.Zero);
                PostMessage(hwnd, WM_MOUSEMOVE, IntPtr.Zero, IntPtr.Zero);
                sent++;
            }
            catch { }
        }

        if (sent > 0)
        {
            _log.Info($"Modo Fazenda: Pulso Anti-AFK enviado com sucesso para {sent} janela(s) do Roblox.");
        }
    }

    private void ApplySmartThrottling(IReadOnlyList<int> pids)
    {
        var foregroundHwnd = GetForegroundWindow();
        GetWindowThreadProcessId(foregroundHwnd, out var foregroundPid);

        foreach (var pid in pids)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                if (p.HasExited) continue;

                var isForeground = pid == foregroundPid;

                if (!isForeground)
                {
                    // In background: lower priority and trim unused memory working set
                    if (p.PriorityClass != ProcessPriorityClass.BelowNormal && p.PriorityClass != ProcessPriorityClass.Idle)
                    {
                        try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                    }

                    try { EmptyWorkingSet(p.Handle); } catch { }
                }
                else
                {
                    // In foreground: restore normal priority
                    if (p.PriorityClass == ProcessPriorityClass.BelowNormal || p.PriorityClass == ProcessPriorityClass.Idle)
                    {
                        try { p.PriorityClass = ProcessPriorityClass.Normal; } catch { }
                    }
                }
            }
            catch { }
        }
    }

    private void NotifyStateChanged()
    {
        try { StateChanged?.Invoke(this, EventArgs.Empty); }
        catch { }
    }

    public void Dispose()
    {
        _stopping.Cancel();
        try { _loop?.Wait(TimeSpan.FromSeconds(2)); } catch { }
        _stopping.Dispose();
    }
}
