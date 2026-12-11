using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Rikeoware.Models;

namespace Rikeoware.Services;

/// <summary>
/// Orchestrates FastFlag persistence lifecycle:
/// - Startup Heap Scan with ~2s stabilization delay upon window creation (DF-Lock 0x01 patch)
/// - Continuous periodic reapplication for Watchdog and Hybrid modes
/// - Intelligent Fallback activating watchdog if Heap Scan finds no pointers
/// </summary>
public sealed class WatchdogService(
    LogService log,
    SettingsService settings,
    FastFlagService flags,
    RobloxService roblox,
    SessionAuditService? audit = null,
    RobloxLogService? robloxLogs = null,
    AccountService? accounts = null,
    GameProfileService? gameProfiles = null,
    CrashGuardService? crashGuard = null,
    AppServices? services = null) : IDisposable
{
    private readonly CancellationTokenSource _stopping = new();
    private Task? _loop;
    private DateTime _lastApply = DateTime.MinValue;
    private int _lastObservedPid = 0;
    private bool _fallbackWatchdogActive = false;
    private readonly HashSet<int> _scannedPids = [];
    private readonly HashSet<int> _autoScannedPids = [];
    private DateTime _lastLiveMapRefresh = DateTime.MinValue;
    private TimeSpan _liveMapRefreshDelay = TimeSpan.FromSeconds(20);
    private DateTime _lastThrottleCheck = DateTime.MinValue;
    private DateTime _lastLogCheck = DateTime.MinValue;

    public bool IsWatching => _loop is { IsCompleted: false };
    public bool IsFallbackActive => _fallbackWatchdogActive;
    public bool HasPerformedStartupScan => _scannedPids.Count > 0;

    #region Win32 Window Detection
    public static bool HasRobloxWindowCreated(int pid)
    {
        if (pid <= 0) return false;
        return RobloxService.FindRobloxWindow(pid) != IntPtr.Zero;
    }
    #endregion

    public void ActivateFallbackWatchdog()
    {
        if (!_fallbackWatchdogActive)
        {
            _fallbackWatchdogActive = true;
            log.Warning("[DF-Lock] Alerta: Nenhum ponteiro encontrado no Heap após tentativas. Ativando Watchdog contínuo como contingência.");
        }
    }

    public void DeactivateFallbackWatchdog()
    {
        if (_fallbackWatchdogActive)
        {
            _fallbackWatchdogActive = false;
            log.Info("[DF-Lock] Flags imunizadas com sucesso no Heap. Watchdog de contingência desativado.");
        }
    }

    public void Start()
    {
        if (IsWatching) return;
        _loop = Task.Run(async () =>
        {
            while (!_stopping.IsCancellationRequested)
            {
                try
                {
                    var currentPids = roblox.GetRunningProcessIds();
                    if (currentPids.Count > 0)
                    {
                        // Limpa processos que foram encerrados e checa crash rapido
                        var deadPids = _scannedPids.Where(p => !currentPids.Contains(p)).ToList();
                        foreach (var dp in deadPids)
                        {
                            _scannedPids.Remove(dp);
                            _autoScannedPids.Remove(dp);
                            if (services != null)
                            {
                                crashGuard?.CheckAndHandleProcessExit(dp, flags.Flags, services);
                            }
                        }

                        // Processa cada processo ativo novo ou ainda nao escaneado
                        foreach (var currentPid in currentPids)
                        {
                            if (!_scannedPids.Contains(currentPid))
                            {
                                crashGuard?.RegisterProcessStart(currentPid);
                                roblox.Optimization?.OptimizeRobloxProcess(currentPid);

                                var ready = !settings.Current.WaitForWindowReady || await roblox.WaitForBootstrapReadinessAsync(currentPid, safetyTimeoutMs: 7000, _stopping.Token);
                                if (ready)
                                {
                                    // Pequena folga após a janela responder para não competir com bootstrap de shaders/DX11
                                    await Task.Delay(500, _stopping.Token);
                                    var mode = settings.Current.PersistenceMode;
                                    if (mode is FlagPersistenceMode.HeapImmunity or FlagPersistenceMode.Hybrid)
                                    {
                                        var activeFlags = flags.Flags.Where(x => x.Enabled).ToList();
                                        if (activeFlags.Count > 0)
                                        {
                                            var outcome = roblox.ApplyLiveFlagsAndScanHeap(currentPid, activeFlags, dfLock: true);
                                            var locked = outcome.locked;
                                            var eligible = activeFlags.Count - outcome.skipped;
                                            if (locked > 0 || eligible == 0)
                                            {
                                                DeactivateFallbackWatchdog();
                                            }
                                            else if (settings.Current.AutoFallbackToWatchdog)
                                            {
                                                ActivateFallbackWatchdog();
                                            }
                                        }
                                    }
                                    else if (mode == FlagPersistenceMode.Watchdog)
                                    {
                                        var activeFlags = flags.Flags.Where(x => x.Enabled).ToList();
                                        if (activeFlags.Count > 0)
                                        {
                                            roblox.ApplyLiveFlagsAndScanHeap(currentPid, activeFlags, dfLock: false);
                                        }
                                    }

                                    _scannedPids.Add(currentPid);
                                    _lastObservedPid = currentPid;
                                    _lastApply = DateTime.UtcNow;
                                    _liveMapRefreshDelay = TimeSpan.FromSeconds(20);

                                    if (audit != null && !audit.IsSessionActive)
                                    {
                                        var activeAcc = accounts?.GetAll().OrderByDescending(a => a.LastUsedAt).FirstOrDefault();
                                        long? parsedUid = (activeAcc != null && long.TryParse(activeAcc.UserId, out var uid)) ? uid : null;
                                        audit.StartSession(
                                            currentPid,
                                            roblox.Memory.BaseAddress,
                                            roblox.Memory.RunningRobloxVersion,
                                            roblox.Memory.OffsetsVersion,
                                            settings.Current.PersistenceMode.ToString(),
                                            flags.Flags.Where(x => x.Enabled),
                                            roblox.Memory.RvaOffsets,
                                            initialAccount: activeAcc?.Username,
                                            initialUserId: parsedUid
                                        );
                                    }
                                }
                            }
                        }

                        // Flags registradas pelo engine depois do bootstrap (menu/place load)
                        // ganham RVA sem uma varredura AOB completa: reenumera o mapa vivo.
                        var lateMode = settings.Current.PersistenceMode;
                        if (settings.Current.LiveMemoryEnabled && lateMode != FlagPersistenceMode.JsonOnly && _scannedPids.Count > 0)
                        {
                            var activeFlags = flags.Flags.Where(x => x.Enabled).ToList();
                            var missing = activeFlags.Where(f => !roblox.Memory.HasRva(f.Name)).ToList();
                            // Names the catalog already reports as absent will
                            // never appear in the map; don't poll for them.
                            if (services?.Catalog.IsReady == true)
                                missing = missing.Where(f => services.Catalog.Classify(f.Name) != FlagCatalogState.Missing).ToList();
                            if (missing.Count > 0 && DateTime.UtcNow - _lastLiveMapRefresh >= _liveMapRefreshDelay)
                            {
                                _lastLiveMapRefresh = DateTime.UtcNow;
                                var lateDfLock = lateMode is FlagPersistenceMode.HeapImmunity or FlagPersistenceMode.Hybrid;
                                var targetPid = _scannedPids.Contains(_lastObservedPid) ? _lastObservedPid : currentPids[0];

                                if (!roblox.Memory.HasLiveFlagMap)
                                {
                                    // Se getvexor/cache já carregou >1000 RVAs compatíveis com a build atual,
                                    // não disparar varredura AOB pesada (3.7s) por flags ausentes na build.
                                    if ((!roblox.Memory.IsVersionCompatible || roblox.Memory.OffsetCount < 1000) && _autoScannedPids.Add(targetPid))
                                    {
                                        log.Info($"[Mapa Vivo] {missing.Count} flag(s) ativa(s) sem RVA e mapa vivo não localizado: iniciando varredura AOB automática (PID {targetPid}).");
                                        _ = Task.Run(async () =>
                                        {
                                            try
                                            {
                                                var scan = await roblox.Memory.ForceAobScanAsync(targetPid);
                                                if (!scan.Success)
                                                {
                                                    log.Warning($"[Mapa Vivo] Varredura automática sem sucesso: {scan.Message}");
                                                    return;
                                                }
                                                var outcome = roblox.ApplyLiveFlagsAndScanHeap(targetPid, activeFlags, dfLock: lateDfLock);
                                                if (outcome.written > 0 || outcome.locked > 0)
                                                {
                                                    audit?.RecordWatchdogEnforce(outcome.written, outcome.locked);
                                                    log.Info($"[Mapa Vivo] Varredura automática resolveu {scan.OffsetsFound} flags; {outcome.written} reaplicada(s) na RAM ({outcome.locked} com DF-Lock).");
                                                }
                                            }
                                            catch (Exception ex)
                                            {
                                                log.Warning($"[Mapa Vivo] Falha na varredura automática: {ex.Message}");
                                            }
                                        });
                                    }
                                }
                                else
                                {
                                    var refresh = roblox.Memory.RefreshLiveFlagMap();
                                    if (refresh.Success && refresh.NewRvas > 0)
                                    {
                                        var reapplied = 0;
                                        var relocked = 0;
                                        foreach (var pid in currentPids)
                                        {
                                            var outcome = roblox.ApplyLiveFlagsAndScanHeap(pid, activeFlags, dfLock: lateDfLock);
                                            reapplied += outcome.written;
                                            relocked += outcome.locked;
                                        }
                                        if (reapplied > 0 || relocked > 0)
                                        {
                                            audit?.RecordWatchdogEnforce(reapplied, relocked);
                                            _lastApply = DateTime.UtcNow;
                                        }
                                        var covered = activeFlags.Count(f => roblox.Memory.HasRva(f.Name));
                                        log.Info($"[Mapa Vivo] {refresh.NewRvas} RVA(s) tardios resolvidos ({covered}/{activeFlags.Count} flags ativas cobertas); {reapplied} reaplicada(s) na RAM.");
                                        _liveMapRefreshDelay = TimeSpan.FromSeconds(20);
                                    }
                                    else
                                    {
                                        if (!refresh.Success)
                                        {
                                            // Mapa deslocado nesta build: libera uma nova varredura automática.
                                            _autoScannedPids.Remove(targetPid);
                                        }
                                        _liveMapRefreshDelay = TimeSpan.FromSeconds(Math.Min(_liveMapRefreshDelay.TotalSeconds * 2, 300));
                                    }
                                }
                            }
                        }

                        // Processa otimizacao e estrangulamento de recursos em segundo plano (a cada 3s)
                        if (DateTime.UtcNow - _lastThrottleCheck >= TimeSpan.FromSeconds(3))
                        {
                            _lastThrottleCheck = DateTime.UtcNow;
                            roblox.Optimization?.ProcessBackgroundThrottling(currentPids);
                        }

                        // Atualiza informacoes de conexao da auditoria se disponiveis e aplica perfil por jogo (a cada 2s)
                        if (robloxLogs != null && DateTime.UtcNow - _lastLogCheck >= TimeSpan.FromSeconds(2))
                        {
                            _lastLogCheck = DateTime.UtcNow;
                            try
                            {
                                var logState = await robloxLogs.ReadLatestAsync(_stopping.Token);
                                if (settings.Current.AutoApplyGameProfiles && gameProfiles != null)
                                {
                                    gameProfiles.CheckAndApplyAutoSwitch(logState, roblox, flags, settings);
                                }

                                if (audit != null && audit.IsSessionActive && (logState.IsActive || !string.IsNullOrWhiteSpace(logState.PlaceId) || !string.IsNullOrWhiteSpace(logState.ServerIp)))
                                {
                                    var currentAcc = accounts?.GetAll().OrderByDescending(a => a.LastUsedAt).FirstOrDefault();
                                    long? currentUid = (currentAcc != null && long.TryParse(currentAcc.UserId, out var cUid)) ? cUid : null;
                                    var serverEp = string.IsNullOrWhiteSpace(logState.ServerIp) ? null : $"{logState.ServerIp}:{logState.ServerPort}";
                                    audit.UpdateConnectionInfo(
                                        logState.PlaceId,
                                        logState.JobId,
                                        serverEp,
                                        currentAcc?.Username,
                                        currentUid
                                    );
                                }
                            }
                            catch (OperationCanceledException) { break; }
                            catch { }
                        }

                        // Loop continuo do Watchdog aplicado a todas as instancias ativas
                        var currentMode = settings.Current.PersistenceMode;
                        var shouldRunPeriodic = currentMode == FlagPersistenceMode.Watchdog ||
                                                currentMode == FlagPersistenceMode.Hybrid ||
                                                (currentMode == FlagPersistenceMode.HeapImmunity && _fallbackWatchdogActive);

                        var interval = TimeSpan.FromSeconds(Math.Clamp(settings.Current.WatchdogInterval, 1, 60));
                        if (_scannedPids.Count > 0 && shouldRunPeriodic && DateTime.UtcNow - _lastApply >= interval)
                        {
                            var activeFlags = flags.Flags.Where(x => x.Enabled).ToList();
                            if (activeFlags.Count > 0 && currentMode != FlagPersistenceMode.JsonOnly)
                            {
                                var (rewritten, relocked) = roblox.VerifyAndReapplyModifiedFlags(
                                    activeFlags,
                                    dfLock: currentMode is FlagPersistenceMode.HeapImmunity or FlagPersistenceMode.Hybrid
                                );
                                _lastApply = DateTime.UtcNow;
                                if (rewritten > 0 || relocked > 0)
                                {
                                    audit?.RecordWatchdogEnforce(rewritten, relocked);
                                }
                                if (currentMode == FlagPersistenceMode.HeapImmunity && relocked > 0)
                                {
                                    DeactivateFallbackWatchdog();
                                }
                            }
                        }
                    }
                    else
                    {
                        // Todas as instancias do Roblox foram encerradas
                        if (_lastObservedPid != 0 || _scannedPids.Count > 0)
                        {
                            _scannedPids.Clear();
                            _autoScannedPids.Clear();
                            _lastObservedPid = 0;
                            _fallbackWatchdogActive = false;
                            roblox.Optimization?.OnRobloxExited();
                            audit?.EndSession(0);
                            gameProfiles?.CheckAndApplyAutoSwitch(new RobloxLogState(), roblox, flags, settings);
                        }
                    }

                    var pollInterval = settings.Current.StreamingModeEnabled
                        ? TimeSpan.FromSeconds(4)
                        : (currentPids.Count > 0 ? TimeSpan.FromMilliseconds(1500) : TimeSpan.FromSeconds(2.5));
                    await Task.Delay(pollInterval, _stopping.Token);
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    log.Warning($"Watchdog: {ex.Message}");
                    await Task.Delay(1000, _stopping.Token);
                }
            }
        }, _stopping.Token);
    }

    public void Dispose()
    {
        _stopping.Cancel();
        try { _loop?.Wait(TimeSpan.FromSeconds(2)); } catch { }
        _stopping.Dispose();
    }
}
