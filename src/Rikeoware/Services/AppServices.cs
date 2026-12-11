using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class AppServices : IDisposable
{
    private int _disposed;

    public LogService Log { get; } = new();
    public JsonFileService Json { get; } = new();
    public SettingsService Settings { get; }
    public FastFlagService FastFlags { get; }
    public MemoryService Memory { get; }
    public BackupService Backup { get; }
    public RobloxService Roblox { get; }
    public PresetService Presets { get; }
    public PresetShareService PresetShare { get; }
    public FpsService Fps { get; } = new();
    public EngineSettingsService EngineSettings { get; }
    public NoozyAiService NoozyAi { get; }
    public RobloxLogService RobloxLogs { get; } = new();
    public DiscordService Discord { get; }
    public RegionService Region { get; }
    public WatchdogService Watchdog { get; }
    public AssetCustomizationService Assets { get; }
    public StartupService Startup { get; }
    public TrayService Tray { get; }
    public HotkeyService Hotkeys { get; }
    public MultiInstanceService MultiInstance { get; }
    public DeploymentService Deployment { get; }
    public FastFlagCatalogService Catalog { get; }
    public ChangeHistoryService History { get; }
    public GameProfileService GameProfiles { get; }
    public SessionService Sessions { get; }
    public ServerBrowserService Servers { get; }
    public CleanupService Cleanup { get; }
    public CrashRecoveryService Recovery { get; }
    public RepairService Repair { get; }
    public ProtocolService Protocols { get; }
    public HardwareInfoService Hardware { get; }
    public AccountService Accounts { get; }
    public RobloxAuthService RobloxAuth { get; }
    public AccountLaunchService AccountLaunch { get; }
    public GameHubService GameHub { get; }
    public FarmModeService FarmMode { get; }
    public ProcessOptimizationService Optimization { get; }
    public SessionAuditService SessionAudit { get; }
    public AudioFeedbackService Audio { get; }
    public CrashGuardService CrashGuard { get; }
    public ThemeService Theme { get; }
    public RuntimeMonitorService Monitor { get; }

    public AppServices()
    {
        StartupTrace.Mark("AppServices ctor begin");
        AppPaths.EnsureCreated();
        SessionAudit = new SessionAuditService(Log);
        Settings = new SettingsService(Json, Log);
        FastFlags = new FastFlagService(Json, Log);
        Accounts = new AccountService(Json, Log);
        StartupTrace.Mark("accounts loaded");
        Hardware = new HardwareInfoService(Log);
        Audio = new AudioFeedbackService(Settings, Log);
        CrashGuard = new CrashGuardService(Log, Settings);
        Theme = new ThemeService(Settings, Log);
        Optimization = new ProcessOptimizationService(Log, Settings);
        Memory = new MemoryService(Log);
        StartupTrace.Mark("memory service constructed");
        Backup = new BackupService(Log);
        History = new ChangeHistoryService(Log);
        Recovery = new CrashRecoveryService(Json, Log);
        Repair = new RepairService(this);
        Protocols = new ProtocolService(Log);
        Roblox = new RobloxService(Log, Memory, Backup, History, Recovery, Settings, optimization: Optimization, audit: SessionAudit, audio: Audio);
        StartupTrace.Mark("roblox service constructed");
        Presets = new PresetService(Json, Log, Settings);
        PresetShare = new PresetShareService(Log);
        GameProfiles = new GameProfileService(Json, Log);
        Sessions = new SessionService(Json, Log);
        Region = new RegionService(Log, RobloxLogs);
        Servers = new ServerBrowserService(Log, getUserRegion: ServerBrowserService.GetUserBaseRegion);
        StartupTrace.Mark("server services constructed");
        Cleanup = new CleanupService(Log);
        EngineSettings = new EngineSettingsService(FastFlags, Roblox, Fps, Settings, Log);
        StartupTrace.Mark("engine settings constructed");
        NoozyAi = new NoozyAiService(Settings, FastFlags, EngineSettings, Log, Hardware);
        NoozyAi.Services = this;
        StartupTrace.Mark("ai service constructed");
        Watchdog = new WatchdogService(Log, Settings, FastFlags, Roblox, audit: SessionAudit, robloxLogs: RobloxLogs, accounts: Accounts, gameProfiles: GameProfiles, crashGuard: CrashGuard, services: this);
        Roblox.OnHeapScanFallback = () => Watchdog.ActivateFallbackWatchdog();
        Roblox.OnHeapScanSuccess = () => Watchdog.DeactivateFallbackWatchdog();
        Assets = new AssetCustomizationService(Roblox, Log);
        Startup = new StartupService(Log);
        Tray = new TrayService();
        Hotkeys = new HotkeyService(Log, FastFlags, Settings, Roblox, audit: SessionAudit);
        MultiInstance = new MultiInstanceService(Log);
        Discord = new DiscordService(Log, RobloxLogs, Settings, Accounts, MultiInstance);
        RobloxAuth = new RobloxAuthService(Log);
        AccountLaunch = new AccountLaunchService(Accounts, new BrowserProfileLauncher(Log), Roblox, MultiInstance, Log, robloxAuth: RobloxAuth);
        GameHub = new GameHubService(Json, Log, accountLaunch: AccountLaunch);
        FarmMode = new FarmModeService(Log, Settings, RobloxLogs, Roblox, Servers);
        Deployment = new DeploymentService(Log, pinnedVersionProvider: () => Roblox.PreferredVersionGuid);
        Catalog = new FastFlagCatalogService(Log);
        Memory.LiveNameSink = names => Catalog.MergeLiveNames(names);
        Monitor = new RuntimeMonitorService(Log, Settings, FastFlags, Roblox, RobloxLogs, Region, Sessions, Tray, Watchdog);
        StartupTrace.Mark("core services constructed");
        Settings.Load();
        StartupTrace.Mark("settings loaded");
        RobloxAuthService.InterceptLaunches = Settings.Current.InterceptRobloxLaunches;
        if (RobloxAuthService.InterceptLaunches && !RobloxProtocolInterceptor.IsRikeowareOwned())
            RobloxProtocolInterceptor.Apply(Log);
        else if (!RobloxAuthService.InterceptLaunches && RobloxProtocolInterceptor.IsRikeowareOwned())
            RobloxProtocolInterceptor.Restore(Log);
        FastFlags.Load();
        StartupTrace.Mark("flags loaded");
        WireFastFlagAuditTracking();
        Log.Info("Rikeoware iniciado com suporte a Memória e DF-Lock.");
    }

    /// <summary>
    /// Work that is not needed to build the main window: protocol repair,
    /// applying saved flags/FPS and the background loops. Runs after the
    /// window is on screen so it never delays the first frame.
    /// </summary>
    public void InitializeRuntime()
    {
        StartupTrace.Mark("runtime init begin");
        Protocols.Register();
        StartupTrace.Mark("protocols registered");
        RobloxAuthService.RepairInstalledPlayerIntegration(Log, Roblox.PreferredVersionGuid);
        StartupTrace.Mark("player integration repaired");
        ApplyStartupConfiguration();
        StartupTrace.Mark("startup config applied");
        Watchdog.Start();
        Hotkeys.Start();
        MultiInstance.Start(() => Settings.Current.MultiInstanceEnabled, () => Settings.Current.StreamingModeEnabled);
        FarmMode.Start();
        Discord.Start(() => Settings.Current.DiscordPresenceEnabled);
        Region.Start(() => Settings.Current.RegionTrackingEnabled, () => Settings.Current.StreamingModeEnabled);
        Monitor.Start();
        _ = InitializeCloudAndRobloxAsync();
        StartupTrace.Mark("background services started");
    }

    private async Task InitializeCloudAndRobloxAsync()
    {
        try
        {
            // Pré-carrega offsets do noozy.app em segundo plano e notifica a UI assim que carregar
            await Memory.LoadOffsetsAsync().ConfigureAwait(false);
            _ = Monitor.RefreshNowAsync();

            if (Settings.Current.AutoUpdateRobloxOnStartup && Roblox.GetRunningProcessId() is null)
            {
                var (updated, result, cleanup) = await Deployment.EnsureLatestVersionAndCleanupAsync(
                    cleanupOld: Settings.Current.AutoCleanupOldRobloxVersions).ConfigureAwait(false);
                if (updated && result.Success)
                {
                    Log.Info($"Auto-Update Roblox: {result.Message}");
                    await Memory.LoadOffsetsAsync(result.VersionGuid).ConfigureAwait(false);
                    ApplyStartupConfiguration();
                    _ = Monitor.RefreshNowAsync();
                }
                if (cleanup is { RemovedCount: > 0 })
                {
                    Log.Info($"Limpeza automática: {cleanup.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warning($"Sincronização inicial em segundo plano: {ex.Message}");
        }
    }

    private void ApplyStartupConfiguration()
    {
        if (Settings.Current.AutoApply && FastFlags.Flags.Count > 0)
        {
            var outcome = Roblox.ApplyFastFlags(
                FastFlags.ActiveValues(Settings.Current.BlockTelemetry, Settings.Current.MultiInstanceEnabled),
                FastFlags.Flags,
                Settings.Current.DfLock,
                Settings.Current.AutoBackup,
                Settings.Current.SafeMode
            );
            if (outcome.Success) Log.Info($"Inicialização: {outcome.Message}");
        }
        if (Settings.Current.FpsUnlockerEnabled)
        {
            var outcome = Fps.SetCap(Settings.Current.TargetFps, true);
            if (outcome.Success) Log.Info($"Inicialização: {outcome.Message}");
        }
    }

    private void WireFastFlagAuditTracking()
    {
        foreach (var flag in FastFlags.Flags)
        {
            flag.PropertyChanged += OnFlagPropertyChanged;
        }

        FastFlags.Flags.CollectionChanged += (s, e) =>
        {
            if (e.OldItems != null)
            {
                foreach (FastFlag flag in e.OldItems)
                {
                    flag.PropertyChanged -= OnFlagPropertyChanged;
                    if (SessionAudit.IsSessionActive)
                    {
                        SessionAudit.RecordFlagRemoved(flag.Name, "UI/Gerenciador");
                    }
                }
            }

            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset && SessionAudit.IsSessionActive)
            {
                SessionAudit.RecordAllFlagsCleared("UI/Gerenciador");
            }

            if (e.NewItems != null)
            {
                foreach (FastFlag flag in e.NewItems)
                {
                    flag.PropertyChanged += OnFlagPropertyChanged;
                    if (SessionAudit.IsSessionActive)
                    {
                        SessionAudit.RecordFlagAdded(flag.Name, flag.Value, flag.Type, flag.Enabled, "UI/Gerenciador");
                    }
                }
            }
        };

        void OnFlagPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (sender is FastFlag flag && SessionAudit.IsSessionActive)
            {
                if (e.PropertyName == nameof(FastFlag.Enabled))
                {
                    SessionAudit.RecordFlagToggled(flag.Name, flag.Enabled, "UI/Tabela");
                }
                else if (e.PropertyName == nameof(FastFlag.Value))
                {
                    SessionAudit.RecordFlagMutation(flag.Name, flag.Value, "UI/Edicao");
                }
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        // Shutdown must continue even if one optional integration fails to
        // release its native or network resource.
        DisposeSafely(Monitor);
        DisposeSafely(Optimization);
        DisposeSafely(FarmMode);
        DisposeSafely(Watchdog);
        DisposeSafely(Discord);
        DisposeSafely(Region);
        DisposeSafely(Hotkeys);
        DisposeSafely(MultiInstance);
        DisposeSafely(Memory);
        DisposeSafely(Tray);
        DisposeSafely(Recovery);
        DisposeSafely(RobloxAuth);
        DisposeSafely(NoozyAi);
        DisposeSafely(Log);
    }

    private static void DisposeSafely(IDisposable disposable)
    {
        try { disposable.Dispose(); } catch { }
    }
}
