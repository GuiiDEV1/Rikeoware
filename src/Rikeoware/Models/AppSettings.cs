using System;
using System.Text.Json.Serialization;

namespace Rikeoware.Models;

public enum FlagPersistenceMode
{
    HeapImmunity = 0,
    Watchdog = 1,
    Hybrid = 2,
    JsonOnly = 3
}

public enum NavigationMode
{
    Sidebar = 0,
    Top = 1
}

public enum SidebarSurfaceMode
{
    Glass = 0,
    Solid = 1
}

public sealed class AppSettings
{
    [JsonIgnore]
    public string InstallationId { get; set; } = Guid.NewGuid().ToString("D");
    public bool AutoApply { get; set; } = true;
    public FlagPersistenceMode PersistenceMode { get; set; } = FlagPersistenceMode.HeapImmunity;
    public bool EnforceAllFlags { get; set; }
    public int WatchdogInterval { get; set; } = 5;
    public bool BlockTelemetry { get; set; }
    public bool FpsUnlockerEnabled { get; set; }
    public int TargetFps { get; set; } = 240;
    public bool DfLock { get; set; } = true;
    public bool LiveMemoryEnabled { get; set; } = true;
    public bool HighProcessPriority { get; set; } = true;
    public bool HighPrecisionTimer { get; set; }
    public bool CpuAffinityOptimization { get; set; }
    public bool WaitForWindowReady { get; set; } = true;
    public bool LongStringSupport { get; set; } = true;
    public bool AutoFallbackToWatchdog { get; set; } = true;
    public bool DiscordPresenceEnabled { get; set; }
    public string DiscordRpcActivityType { get; set; } = "Playing";
    public string DiscordRpcDetails { get; set; } = "{game}";
    public string DiscordRpcState { get; set; } = "Rikeoware • Jogando agora (Place: {placeId})";
    public string DiscordRpcLargeImageMode { get; set; } = "Game";
    public string DiscordRpcLargeImageValue { get; set; } = "rikeoware-rpc";
    public string DiscordRpcLargeText { get; set; } = "Rikeoware — Roblox Optimizer";
    public string DiscordRpcSmallImageMode { get; set; } = "AccountAvatar";
    public string DiscordRpcSmallImageValue { get; set; } = string.Empty;
    public string DiscordRpcSmallText { get; set; } = "{displayName}";
    public bool DiscordRpcShowAccount { get; set; } = true;
    public bool DiscordRpcShowServer { get; set; } = true;
    public bool DiscordRpcShowTimestamps { get; set; } = true;
    public int DiscordRpcUpdateIntervalSeconds { get; set; } = 4;
    public bool DiscordRpcShowWhenRobloxClosed { get; set; } = true;
    public string DiscordRpcButton1Label { get; set; } = "Entrar no jogo";
    public string DiscordRpcButton1Url { get; set; } = string.Empty;
    public string DiscordRpcButton2Label { get; set; } = "Discord Rikeoware";
    public string DiscordRpcButton2Url { get; set; } = "https://discord.gg/DpJDjRdwMj";
    public bool RegionTrackingEnabled { get; set; } = true;
    public bool AutoApplyGameProfiles { get; set; }
    public bool MultiInstanceEnabled { get; set; }
    public bool FarmModeEnabled { get; set; }
    public bool FarmAutoRejoin { get; set; } = true;
    public bool FarmRejoinExactServer { get; set; } = true;
    public bool FarmAntiAfk { get; set; } = true;
    public bool FarmSmartThrottling { get; set; } = true;
    public int FarmRejoinDelaySeconds { get; set; } = 5;
    public bool FarmPreferLowPingServers { get; set; } = true;
    public int FarmMaxAcceptablePingMs { get; set; } = 85;
    public bool StreamingModeEnabled { get; set; }
    public string? PreferredVersionGuid { get; set; }
    public bool CloseToTray { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public string Theme { get; set; } = "Dark";
    public string Accent { get; set; } = "Indigo";
    public string CustomAccentColor { get; set; } = string.Empty;
    public string CustomTextPrimaryColor { get; set; } = string.Empty;
    public string CustomTextSecondaryColor { get; set; } = string.Empty;
    public string Language { get; set; } = "pt-BR";
    public string Density { get; set; } = "Comfortable";
    public string StartPage { get; set; } = "dashboard";
    public string BackgroundMode { get; set; } = "None";
    public string BackgroundPath { get; set; } = string.Empty;
    public double BackgroundOpacity { get; set; } = 0.14;
    public string WallpaperQuality { get; set; } = "Auto";
    public string TaskbarIconMode { get; set; } = "Roblox";
    public string TaskbarCustomIconPath { get; set; } = string.Empty;
    public bool ReduceMotion { get; set; }
    public string UiAnimationStyle { get; set; } = "Smooth";
    public int UiAnimationSpeedPercent { get; set; } = 100;
    public int UiScalePercent { get; set; } = 100;
    public int TextScalePercent { get; set; } = 100;
    public string WindowScalePreset { get; set; } = "Default";
    public bool AutoAdjustWindowSizeOnZoom { get; set; } = true;
    public bool HighContrastMode { get; set; }
    public string ColorFilterMode { get; set; } = "None";
    public bool EnhancedFocusIndicator { get; set; } = true;
    public bool AccessibleTooltips { get; set; } = true;
    public bool ScreenReaderAnnouncements { get; set; } = true;
    public bool ToastsEnabled { get; set; } = true;
    public bool FocusModeEnabled { get; set; }
    public bool AutoBackup { get; set; } = true;
    public bool SafeMode { get; set; }
    public bool SidebarCollapsed { get; set; }
    public SidebarSurfaceMode SidebarSurfaceMode { get; set; } = SidebarSurfaceMode.Glass;
    public NavigationMode NavigationMode { get; set; } = NavigationMode.Sidebar;
    public bool NavigationModeConfigured { get; set; }
    public bool RememberWindowLayout { get; set; } = true;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double WindowWidth { get; set; } = 1200;
    public double WindowHeight { get; set; } = 760;
    public bool HasSeenOnboarding { get; set; }
    public HashSet<string> FavoritePresets { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool BackgroundThrottlingEnabled { get; set; }
    public int BackgroundTargetFps { get; set; } = 30;
    public bool BackgroundRamCleanup { get; set; }
    public DateTime? LastUpdateCheckUtc { get; set; }
    public string LastNotifiedUpdateVersion { get; set; } = string.Empty;
    public bool SoundEffectsEnabled { get; set; } = true;
    public bool CrashGuardEnabled { get; set; } = true;
    public bool ApplyFlagsToStudio { get; set; } = true;
    public bool InterceptRobloxLaunches { get; set; }
    public string AiModel { get; set; } = string.Empty;
    public string AiApiKey { get; set; } = string.Empty;
    public string AiEndpoint { get; set; } = "https://noozy.app/api/ai/chat";
    public bool MicaBackdropEnabled { get; set; } = true;
    public bool AutoUpdateRobloxOnStartup { get; set; } = true;
    public bool AutoCleanupOldRobloxVersions { get; set; } = true;
    public bool LowEndModeEnabled { get; set; }
    public bool SuspendWebUiOnPlay { get; set; } = true;
    public bool UseLegacyWpfUi { get; set; }
    public bool ChristmasThemeEnabled { get; set; }
    public bool ChristmasOfferShown { get; set; }
}
