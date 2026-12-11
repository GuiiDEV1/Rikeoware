using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed record RuntimeStatusSnapshot(
    bool RobloxRunning,
    int? ProcessId,
    string? PlaceId,
    string? UniverseId,
    string? GameName,
    string? ServerDisplay,
    string? ServerIp,
    bool ServerConnected,
    int ActiveFlagsCount,
    int LockedFlagsCount,
    bool FallbackWatchdogActive,
    string? OffsetsVersion,
    string? RunningRobloxVersion,
    string? GameIconUrl = null);

/// <summary>
/// Monitor único em segundo plano que substitui múltiplos DispatcherTimers na UI.
/// Só dispara notificações quando há mudança real de estado.
/// </summary>
public sealed class RuntimeMonitorService(
    LogService log,
    SettingsService settings,
    FastFlagService fastFlags,
    RobloxService roblox,
    RobloxLogService robloxLogs,
    RegionService region,
    SessionService sessions,
    TrayService tray,
    WatchdogService watchdog) : IDisposable
{
    private readonly CancellationTokenSource _stopping = new();
    private Task? _loop;
    private string? _lastUniverseId;
    private string? _cachedGameName;
    private string? _cachedGameIconUrl;
    private RuntimeStatusSnapshot _current = new(
        false, null, null, null, null, "Offline", null, false, 0, 0, false, null, null);

    public RuntimeStatusSnapshot Current => _current;
    public event Action<RuntimeStatusSnapshot>? SnapshotChanged;

    public void Start()
    {
        if (_loop is { IsCompleted: false }) return;
        _loop = Task.Run(RunLoopAsync, _stopping.Token);
    }

    public async Task<RuntimeStatusSnapshot> RefreshNowAsync(CancellationToken cancellationToken = default)
    {
        var pid = roblox.GetRunningProcessId();
        var running = pid is not null;
        var logState = await robloxLogs.ReadLatestAsync(cancellationToken).ConfigureAwait(false);

        string? gameName = null;
        string? gameIconUrl = null;
        if (running && !string.IsNullOrWhiteSpace(logState.UniverseId))
        {
            if (!string.Equals(_lastUniverseId, logState.UniverseId, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(_cachedGameName))
            {
                _lastUniverseId = logState.UniverseId;
                try
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    cts.CancelAfter(TimeSpan.FromSeconds(3));
                    var nameTask = robloxLogs.ResolveGameNameAsync(logState.UniverseId, cts.Token);
                    var iconTask = robloxLogs.ResolveGameIconUrlAsync(logState.UniverseId, cts.Token);
                    await Task.WhenAll((Task)nameTask, iconTask).ConfigureAwait(false);
                    _cachedGameName = nameTask.Result;
                    _cachedGameIconUrl = iconTask.Result;
                }
                catch
                {
                    _cachedGameName = "Roblox";
                    _cachedGameIconUrl = null;
                }
            }
            gameName = _cachedGameName;
            gameIconUrl = _cachedGameIconUrl;
        }
        else
        {
            _lastUniverseId = null;
            _cachedGameName = null;
            _cachedGameIconUrl = null;
        }

        var regionSnapshot = region.Current;
        var serverConnected = running && regionSnapshot.State == "Connected";
        var serverDisplay = regionSnapshot.Display;
        var serverIp = regionSnapshot.Ip;

        if (running && !string.IsNullOrWhiteSpace(logState.ServerIp) &&
            (!serverConnected || string.IsNullOrWhiteSpace(serverDisplay) || serverDisplay is "Offline" or "Roblox fechado"))
        {
            if (ServerBrowserService.TryResolveRobloxDatacenter(logState.ServerIp, out var dcCity, out var dcCountry, out _, out _))
            {
                serverConnected = true;
                serverDisplay = $"{dcCity}, {dcCountry}";
                serverIp = logState.ServerIp;
            }
        }

        var gameLabel = logState.IsActive && !string.IsNullOrWhiteSpace(logState.PlaceId)
            ? (settings.Current.StreamingModeEnabled ? "Sessão Roblox" : $"Place {logState.PlaceId}")
            : null;
        sessions.Update(logState, gameName, regionSnapshot);
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            _ = dispatcher.BeginInvoke(() => tray.UpdateContext(running, gameLabel, regionSnapshot, settings.Current.RegionTrackingEnabled));
        }
        else
        {
            tray.UpdateContext(running, gameLabel, regionSnapshot, settings.Current.RegionTrackingEnabled);
        }

        var next = new RuntimeStatusSnapshot(
            RobloxRunning: running,
            ProcessId: pid,
            PlaceId: running ? logState.PlaceId : null,
            UniverseId: running ? logState.UniverseId : null,
            GameName: gameName,
            ServerDisplay: running ? (string.IsNullOrWhiteSpace(serverDisplay) ? "Conectando..." : serverDisplay) : "Offline",
            ServerIp: running ? serverIp : null,
            ServerConnected: serverConnected,
            ActiveFlagsCount: fastFlags.Flags.Count(f => f.Enabled),
            LockedFlagsCount: roblox.Memory.LockedFlagsCount,
            FallbackWatchdogActive: watchdog.IsFallbackActive,
            OffsetsVersion: roblox.Memory.OffsetsVersion,
            RunningRobloxVersion: roblox.Memory.RunningRobloxVersion,
            GameIconUrl: gameIconUrl);

        if (!Equals(next, _current))
        {
            _current = next;
            SnapshotChanged?.Invoke(next);
        }
        else
        {
            _current = next;
        }

        return next;
    }

    private async Task RunLoopAsync()
    {
        while (!_stopping.IsCancellationRequested)
        {
            try
            {
                var snap = await RefreshNowAsync(_stopping.Token).ConfigureAwait(false);
                var delay = settings.Current.StreamingModeEnabled
                    ? TimeSpan.FromSeconds(8)
                    : (snap.RobloxRunning ? TimeSpan.FromSeconds(2) : TimeSpan.FromSeconds(3.5));
                await Task.Delay(delay, _stopping.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                log.Warning($"Monitor: {ex.Message}");
                await Task.Delay(3000, _stopping.Token).ConfigureAwait(false);
            }
        }
    }

    public void Dispose()
    {
        _stopping.Cancel();
        try { _loop?.Wait(TimeSpan.FromSeconds(1)); } catch { }
        _stopping.Dispose();
    }
}
