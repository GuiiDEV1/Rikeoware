using System;
using System.Text.Json;
using System.Globalization;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class SettingsService(JsonFileService json, LogService log, string? customSettingsFile = null)
{
    private readonly string _settingsFile = customSettingsFile ?? AppPaths.SettingsFile;
    private readonly object _saveGate = new();
    private string DataDirectory => Path.GetDirectoryName(_settingsFile) ?? AppPaths.DataDirectory;
    private const int CurrentSettingsSchemaVersion = 10;

    public AppSettings Current { get; private set; } = new();

    public void Load()
    {
        AppPaths.EnsureCreated();
        if (!File.Exists(_settingsFile))
        {
            var restored = TryRestoreLatestBackup();
            if (!restored)
            {
                // Persist the random installation ID immediately so it remains
                // stable even if the user opens Noozy AI before changing a setting.
                Save();
                return;
            }
        }
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(_settingsFile));
            var root = document.RootElement;
            var schemaVersion = ReadInt(root, "settings_schema_version", 0);
            Current.InstallationId = ReadString(root, "installation_id", Current.InstallationId);
            Current.AutoApply = ReadBool(root, "auto_apply", Current.AutoApply);
            Current.EnforceAllFlags = ReadBool(root, "enforce_all_flags", Current.EnforceAllFlags);
            Current.WatchdogInterval = (int)ReadNumber(root, "watchdog_interval", Current.WatchdogInterval);
            Current.BlockTelemetry = ReadBool(root, "block_telemetry", Current.BlockTelemetry);
            Current.FpsUnlockerEnabled = ReadBool(root, "fps_unlocker_enabled", Current.FpsUnlockerEnabled);
            Current.TargetFps = (int)ReadNumber(root, "target_fps", Current.TargetFps);
            Current.DfLock = ReadBool(root, "df_lock", Current.DfLock);
            Current.LiveMemoryEnabled = ReadBool(root, "live_memory_enabled", Current.LiveMemoryEnabled);
            Current.DiscordPresenceEnabled = ReadBool(root, "discord_presence_enabled", Current.DiscordPresenceEnabled);
            Current.DiscordRpcActivityType = ReadString(root, "discord_rpc_activity_type", Current.DiscordRpcActivityType);
            Current.DiscordRpcDetails = ReadString(root, "discord_rpc_details", Current.DiscordRpcDetails);
            Current.DiscordRpcState = ReadString(root, "discord_rpc_state", Current.DiscordRpcState);
            Current.DiscordRpcLargeImageMode = ReadString(root, "discord_rpc_large_image_mode", Current.DiscordRpcLargeImageMode);
            Current.DiscordRpcLargeImageValue = ReadString(root, "discord_rpc_large_image_value", Current.DiscordRpcLargeImageValue);
            Current.DiscordRpcLargeText = ReadString(root, "discord_rpc_large_text", Current.DiscordRpcLargeText);
            Current.DiscordRpcSmallImageMode = ReadString(root, "discord_rpc_small_image_mode", Current.DiscordRpcSmallImageMode);
            Current.DiscordRpcSmallImageValue = ReadString(root, "discord_rpc_small_image_value", Current.DiscordRpcSmallImageValue);
            Current.DiscordRpcSmallText = ReadString(root, "discord_rpc_small_text", Current.DiscordRpcSmallText);
            Current.DiscordRpcShowAccount = ReadBool(root, "discord_rpc_show_account", Current.DiscordRpcShowAccount);
            Current.DiscordRpcShowServer = ReadBool(root, "discord_rpc_show_server", Current.DiscordRpcShowServer);
            Current.DiscordRpcShowTimestamps = ReadBool(root, "discord_rpc_show_timestamps", Current.DiscordRpcShowTimestamps);
            Current.DiscordRpcUpdateIntervalSeconds = (int)Math.Clamp(ReadNumber(root, "discord_rpc_update_interval_seconds", Current.DiscordRpcUpdateIntervalSeconds), 2, 60);
            Current.DiscordRpcShowWhenRobloxClosed = ReadBool(root, "discord_rpc_show_when_roblox_closed", Current.DiscordRpcShowWhenRobloxClosed);
            Current.DiscordRpcButton1Label = ReadString(root, "discord_rpc_button1_label", Current.DiscordRpcButton1Label);
            Current.DiscordRpcButton1Url = ReadString(root, "discord_rpc_button1_url", Current.DiscordRpcButton1Url);
            Current.DiscordRpcButton2Label = ReadString(root, "discord_rpc_button2_label", Current.DiscordRpcButton2Label);
            Current.DiscordRpcButton2Url = ReadString(root, "discord_rpc_button2_url", Current.DiscordRpcButton2Url);
            Current.RegionTrackingEnabled = ReadBool(root, "server_location_enabled", Current.RegionTrackingEnabled);
            Current.AutoApplyGameProfiles = ReadBool(root, "auto_apply_game_profiles", Current.AutoApplyGameProfiles);
            Current.MultiInstanceEnabled = ReadBool(root, "multi_instance_enabled", Current.MultiInstanceEnabled);
            Current.FarmModeEnabled = ReadBool(root, "farm_mode_enabled", Current.FarmModeEnabled);
            Current.FarmAutoRejoin = ReadBool(root, "farm_auto_rejoin", Current.FarmAutoRejoin);
            Current.FarmRejoinExactServer = ReadBool(root, "farm_rejoin_exact_server", Current.FarmRejoinExactServer);
            Current.FarmAntiAfk = ReadBool(root, "farm_anti_afk", Current.FarmAntiAfk);
            Current.FarmSmartThrottling = ReadBool(root, "farm_smart_throttling", Current.FarmSmartThrottling);
            Current.FarmRejoinDelaySeconds = (int)Math.Clamp(ReadNumber(root, "farm_rejoin_delay_seconds", Current.FarmRejoinDelaySeconds), 1, 60);
            Current.FarmPreferLowPingServers = ReadBool(root, "farm_prefer_low_ping_servers", Current.FarmPreferLowPingServers);
            Current.FarmMaxAcceptablePingMs = (int)Math.Clamp(ReadNumber(root, "farm_max_acceptable_ping_ms", Current.FarmMaxAcceptablePingMs), 1, 1000);
            Current.BackgroundThrottlingEnabled = ReadBool(root, "background_throttling_enabled", Current.BackgroundThrottlingEnabled);
            Current.BackgroundTargetFps = (int)Math.Clamp(ReadNumber(root, "background_target_fps", Current.BackgroundTargetFps), 5, 240);
            Current.BackgroundRamCleanup = ReadBool(root, "background_ram_cleanup", Current.BackgroundRamCleanup);
            Current.HighProcessPriority = ReadBool(root, "high_process_priority", Current.HighProcessPriority);
            Current.HighPrecisionTimer = ReadBool(root, "high_precision_timer", Current.HighPrecisionTimer);
            Current.CpuAffinityOptimization = ReadBool(root, "cpu_affinity_optimization", Current.CpuAffinityOptimization);
            Current.WaitForWindowReady = ReadBool(root, "wait_for_window_ready", Current.WaitForWindowReady);
            Current.LongStringSupport = ReadBool(root, "long_string_support", Current.LongStringSupport);
            Current.AutoFallbackToWatchdog = ReadBool(root, "auto_fallback_to_watchdog", Current.AutoFallbackToWatchdog);
            Current.AutoUpdateRobloxOnStartup = ReadBool(root, "auto_update_roblox_on_startup", Current.AutoUpdateRobloxOnStartup);
            Current.AutoCleanupOldRobloxVersions = ReadBool(root, "auto_cleanup_old_roblox_versions", Current.AutoCleanupOldRobloxVersions);
            Current.LowEndModeEnabled = ReadBool(root, "low_end_mode_enabled", Current.LowEndModeEnabled);
            Current.SuspendWebUiOnPlay = ReadBool(root, "suspend_web_ui_on_play", Current.SuspendWebUiOnPlay);
            Current.UseLegacyWpfUi = ReadBool(root, "use_legacy_wpf_ui", Current.UseLegacyWpfUi);
            Current.ChristmasThemeEnabled = ReadBool(root, "christmas_theme_enabled", Current.ChristmasThemeEnabled);
            Current.ChristmasOfferShown = ReadBool(root, "christmas_offer_shown", Current.ChristmasOfferShown);

            if (schemaVersion < 10)
            {
                // Desativa otimizações agressivas herdadas (EmptyWorkingSet, e-core pinning e 0.5ms timer)
                // que causavam travamentos ("Não Respondendo") e quedas de FPS no Roblox.
                Current.BackgroundThrottlingEnabled = false;
                Current.BackgroundRamCleanup = false;
                Current.CpuAffinityOptimization = false;
                Current.HighPrecisionTimer = false;
            }
            Current.StreamingModeEnabled = ReadBool(root, "streaming_mode_enabled", Current.StreamingModeEnabled);
            var preferredVersion = ReadString(root, "preferred_version_guid", Current.PreferredVersionGuid ?? string.Empty);
            Current.PreferredVersionGuid = string.IsNullOrWhiteSpace(preferredVersion) ? null : preferredVersion.Trim();
            Current.ApplyFlagsToStudio = ReadBool(root, "apply_flags_to_studio", Current.ApplyFlagsToStudio);
            Current.InterceptRobloxLaunches = ReadBool(root, "intercept_roblox_launches", Current.InterceptRobloxLaunches);
            Current.CloseToTray = ReadBool(root, "close_to_tray", Current.CloseToTray);
            Current.StartWithWindows = ReadBool(root, "start_with_windows", Current.StartWithWindows);
            Current.Theme = ReadString(root, "theme", Current.Theme);
            // Migrate the legacy value used by the original WPF build so the
            // appearance selector reflects the actual dark theme.
            if (Current.Theme.Equals("dark_fluent", StringComparison.OrdinalIgnoreCase))
                Current.Theme = "Dark";
            Current.Accent = ReadString(root, "accent", Current.Accent);
            Current.CustomAccentColor = ReadString(root, "custom_accent_color", Current.CustomAccentColor);
            Current.CustomTextPrimaryColor = ReadString(root, "custom_text_primary_color", Current.CustomTextPrimaryColor);
            Current.CustomTextSecondaryColor = ReadString(root, "custom_text_secondary_color", Current.CustomTextSecondaryColor);
            Current.CustomTextPrimaryColor = NormalizeTextColor(Current.CustomTextPrimaryColor, Current.Theme, primary: true);
            Current.CustomTextSecondaryColor = NormalizeTextColor(Current.CustomTextSecondaryColor, Current.Theme, primary: false);
            Current.Language = ReadString(root, "language", Current.Language);
            Current.Density = ReadString(root, "density", Current.Density);
            Current.StartPage = ReadString(root, "start_page", Current.StartPage);
            Current.BackgroundMode = NormalizeBackgroundMode(ReadString(root, "background_mode", Current.BackgroundMode));
            Current.BackgroundPath = ReadString(root, "background_path", Current.BackgroundPath);
            Current.BackgroundOpacity = Math.Clamp(ReadNumber(root, "background_opacity", Current.BackgroundOpacity), 0, 1);
            Current.WallpaperQuality = ReadString(root, "wallpaper_quality", Current.WallpaperQuality);
            Current.TaskbarIconMode = ReadString(root, "taskbar_icon_mode", Current.TaskbarIconMode);
            Current.TaskbarCustomIconPath = ReadString(root, "taskbar_custom_icon_path", Current.TaskbarCustomIconPath);
            Current.ReduceMotion = ReadBool(root, "reduce_motion", Current.ReduceMotion);
            Current.UiAnimationStyle = ReadString(root, "ui_animation_style", Current.ReduceMotion ? "Off" : Current.UiAnimationStyle);
            Current.UiAnimationSpeedPercent = ReadInt(root, "ui_animation_speed_percent", Current.UiAnimationSpeedPercent);
            Current.UiScalePercent = (int)Math.Clamp(ReadNumber(root, "ui_scale_percent", Current.UiScalePercent), 80, 200);
            Current.TextScalePercent = (int)Math.Clamp(ReadNumber(root, "text_scale_percent", Current.TextScalePercent), 100, 150);
            Current.WindowScalePreset = ReadString(root, "window_scale_preset", Current.WindowScalePreset);
            Current.AutoAdjustWindowSizeOnZoom = ReadBool(root, "auto_adjust_window_size_on_zoom", Current.AutoAdjustWindowSizeOnZoom);
            Current.HighContrastMode = ReadBool(root, "high_contrast_mode", Current.HighContrastMode);
            Current.ColorFilterMode = ReadString(root, "color_filter_mode", Current.ColorFilterMode);
            Current.EnhancedFocusIndicator = ReadBool(root, "enhanced_focus_indicator", Current.EnhancedFocusIndicator);
            Current.AccessibleTooltips = ReadBool(root, "accessible_tooltips", Current.AccessibleTooltips);
            Current.ScreenReaderAnnouncements = ReadBool(root, "screen_reader_announcements", Current.ScreenReaderAnnouncements);
            Current.ToastsEnabled = ReadBool(root, "toasts_enabled", Current.ToastsEnabled);
            Current.FocusModeEnabled = ReadBool(root, "focus_mode_enabled", Current.FocusModeEnabled);
            Current.AutoBackup = ReadBool(root, "auto_backup", Current.AutoBackup);
            Current.SafeMode = ReadBool(root, "safe_mode", Current.SafeMode);
            Current.SidebarCollapsed = ReadBool(root, "sidebar_collapsed", Current.SidebarCollapsed);
            if (TryGetProperty(root, "navigation_mode", out var navigationMode))
            {
                if (navigationMode.ValueKind == JsonValueKind.Number && navigationMode.TryGetInt32(out var navigationModeInt) && Enum.IsDefined(typeof(NavigationMode), navigationModeInt))
                    Current.NavigationMode = (NavigationMode)navigationModeInt;
                else if (navigationMode.ValueKind == JsonValueKind.String && Enum.TryParse<NavigationMode>(navigationMode.GetString(), true, out var navigationModeEnum))
                    Current.NavigationMode = navigationModeEnum;
            }
            Current.NavigationModeConfigured = ReadBool(root, "navigation_mode_configured", Current.NavigationModeConfigured);
            Current.RememberWindowLayout = ReadBool(root, "remember_window_layout", Current.RememberWindowLayout);
            Current.WindowLeft = ReadNullableNumber(root, "window_left", Current.WindowLeft);
            Current.WindowTop = ReadNullableNumber(root, "window_top", Current.WindowTop);
            Current.WindowWidth = Math.Clamp(ReadNumber(root, "window_width", Current.WindowWidth), 760, 3840);
            Current.WindowHeight = Math.Clamp(ReadNumber(root, "window_height", Current.WindowHeight), 500, 2160);
            // Existing installations should not be interrupted by onboarding;
            // new installations (without a settings file) see it once.
            Current.HasSeenOnboarding = ReadBool(root, "onboarding_seen", true);
            Current.LastUpdateCheckUtc = ReadDateTime(root, "last_update_check_utc", Current.LastUpdateCheckUtc);
            Current.LastNotifiedUpdateVersion = ReadString(root, "last_notified_update_version", Current.LastNotifiedUpdateVersion);
            Current.AiModel = ReadString(root, "ai_model", Current.AiModel);
            Current.AiApiKey = ReadString(root, "ai_api_key", Current.AiApiKey);
            Current.AiEndpoint = ReadString(root, "ai_endpoint", Current.AiEndpoint);
            if ((Current.AiEndpoint.TrimEnd('/').Equals("https://vyceai.com/v1", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(Current.AiEndpoint))
                && string.IsNullOrWhiteSpace(AiCredentials.Resolve(Current.AiApiKey)))
            {
                Current.AiEndpoint = "https://noozy.app/api/ai/chat";
            }
            if (TryGetProperty(root, "favorite_presets", out var favorites) && favorites.ValueKind == JsonValueKind.Array)
                Current.FavoritePresets = favorites.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (TryGetProperty(root, "persistence_mode", out var pmProp))
            {
                if (pmProp.ValueKind == JsonValueKind.Number && pmProp.TryGetInt32(out var pmInt) && Enum.IsDefined(typeof(FlagPersistenceMode), pmInt))
                {
                    Current.PersistenceMode = (FlagPersistenceMode)pmInt;
                }
                else if (pmProp.ValueKind == JsonValueKind.String && Enum.TryParse<FlagPersistenceMode>(pmProp.GetString(), true, out var pmEnum))
                {
                    Current.PersistenceMode = pmEnum;
                }
            }
            else
            {
                if (Current.SafeMode)
                    Current.PersistenceMode = FlagPersistenceMode.JsonOnly;
                else if (Current.EnforceAllFlags && !Current.DfLock)
                    Current.PersistenceMode = FlagPersistenceMode.Watchdog;
                else if (Current.EnforceAllFlags && Current.DfLock)
                    Current.PersistenceMode = FlagPersistenceMode.Hybrid;
                else if (Current.DfLock)
                    Current.PersistenceMode = FlagPersistenceMode.HeapImmunity;
                else
                    Current.PersistenceMode = FlagPersistenceMode.HeapImmunity;
            }
            Current.DfLock = Current.PersistenceMode is FlagPersistenceMode.HeapImmunity or FlagPersistenceMode.Hybrid;
            Current.SafeMode = Current.PersistenceMode is FlagPersistenceMode.JsonOnly;
            Current.EnforceAllFlags = Current.PersistenceMode is FlagPersistenceMode.Watchdog or FlagPersistenceMode.Hybrid;

            Normalize(Current);
            if (schemaVersion < CurrentSettingsSchemaVersion) MigrateLegacySettings();
        }
        catch (Exception ex)
        {
            log.Warning($"Não foi possível ler settings.json: {ex.Message}");
            if (TryRestoreLatestBackup())
            {
                Load();
            }
        }
    }

    public void Save()
    {
        lock (_saveGate)
        {
            var data = new Dictionary<string, object?>
            {
            ["settings_schema_version"] = CurrentSettingsSchemaVersion,
            ["installation_id"] = Current.InstallationId,
            ["persistence_mode"] = (int)Current.PersistenceMode,
            ["auto_apply"] = Current.AutoApply,
            ["enforce_all_flags"] = Current.EnforceAllFlags,
            ["watchdog_interval"] = Current.WatchdogInterval,
            ["block_telemetry"] = Current.BlockTelemetry,
            ["fps_unlocker_enabled"] = Current.FpsUnlockerEnabled,
            ["target_fps"] = Current.TargetFps,
            ["df_lock"] = Current.DfLock,
            ["live_memory_enabled"] = Current.LiveMemoryEnabled,
            ["discord_presence_enabled"] = Current.DiscordPresenceEnabled,
            ["discord_rpc_activity_type"] = Current.DiscordRpcActivityType,
            ["discord_rpc_details"] = Current.DiscordRpcDetails,
            ["discord_rpc_state"] = Current.DiscordRpcState,
            ["discord_rpc_large_image_mode"] = Current.DiscordRpcLargeImageMode,
            ["discord_rpc_large_image_value"] = Current.DiscordRpcLargeImageValue,
            ["discord_rpc_large_text"] = Current.DiscordRpcLargeText,
            ["discord_rpc_small_image_mode"] = Current.DiscordRpcSmallImageMode,
            ["discord_rpc_small_image_value"] = Current.DiscordRpcSmallImageValue,
            ["discord_rpc_small_text"] = Current.DiscordRpcSmallText,
            ["discord_rpc_show_account"] = Current.DiscordRpcShowAccount,
            ["discord_rpc_show_server"] = Current.DiscordRpcShowServer,
            ["discord_rpc_show_timestamps"] = Current.DiscordRpcShowTimestamps,
            ["discord_rpc_update_interval_seconds"] = Current.DiscordRpcUpdateIntervalSeconds,
            ["discord_rpc_show_when_roblox_closed"] = Current.DiscordRpcShowWhenRobloxClosed,
            ["discord_rpc_button1_label"] = Current.DiscordRpcButton1Label,
            ["discord_rpc_button1_url"] = Current.DiscordRpcButton1Url,
            ["discord_rpc_button2_label"] = Current.DiscordRpcButton2Label,
            ["discord_rpc_button2_url"] = Current.DiscordRpcButton2Url,
            ["server_location_enabled"] = Current.RegionTrackingEnabled,
            ["auto_apply_game_profiles"] = Current.AutoApplyGameProfiles,
            ["multi_instance_enabled"] = Current.MultiInstanceEnabled,
            ["farm_mode_enabled"] = Current.FarmModeEnabled,
            ["farm_auto_rejoin"] = Current.FarmAutoRejoin,
            ["farm_rejoin_exact_server"] = Current.FarmRejoinExactServer,
            ["farm_anti_afk"] = Current.FarmAntiAfk,
            ["farm_smart_throttling"] = Current.FarmSmartThrottling,
            ["farm_rejoin_delay_seconds"] = Current.FarmRejoinDelaySeconds,
            ["farm_prefer_low_ping_servers"] = Current.FarmPreferLowPingServers,
            ["farm_max_acceptable_ping_ms"] = Current.FarmMaxAcceptablePingMs,
            ["background_throttling_enabled"] = Current.BackgroundThrottlingEnabled,
            ["background_target_fps"] = Current.BackgroundTargetFps,
            ["background_ram_cleanup"] = Current.BackgroundRamCleanup,
            ["high_process_priority"] = Current.HighProcessPriority,
            ["high_precision_timer"] = Current.HighPrecisionTimer,
            ["cpu_affinity_optimization"] = Current.CpuAffinityOptimization,
            ["wait_for_window_ready"] = Current.WaitForWindowReady,
            ["long_string_support"] = Current.LongStringSupport,
            ["auto_fallback_to_watchdog"] = Current.AutoFallbackToWatchdog,
            ["auto_update_roblox_on_startup"] = Current.AutoUpdateRobloxOnStartup,
            ["auto_cleanup_old_roblox_versions"] = Current.AutoCleanupOldRobloxVersions,
            ["low_end_mode_enabled"] = Current.LowEndModeEnabled,
            ["suspend_web_ui_on_play"] = Current.SuspendWebUiOnPlay,
            ["use_legacy_wpf_ui"] = Current.UseLegacyWpfUi,
            ["christmas_theme_enabled"] = Current.ChristmasThemeEnabled,
            ["christmas_offer_shown"] = Current.ChristmasOfferShown,
            ["streaming_mode_enabled"] = Current.StreamingModeEnabled,
            ["preferred_version_guid"] = Current.PreferredVersionGuid,
            ["apply_flags_to_studio"] = Current.ApplyFlagsToStudio,
            ["intercept_roblox_launches"] = Current.InterceptRobloxLaunches,
            ["close_to_tray"] = Current.CloseToTray,
            ["start_with_windows"] = Current.StartWithWindows,
            ["theme"] = Current.Theme,
            ["accent"] = Current.Accent,
            ["custom_accent_color"] = Current.CustomAccentColor,
            ["custom_text_primary_color"] = Current.CustomTextPrimaryColor,
            ["custom_text_secondary_color"] = Current.CustomTextSecondaryColor,
            ["language"] = Current.Language,
            ["density"] = Current.Density,
            ["start_page"] = Current.StartPage,
            ["background_mode"] = Current.BackgroundMode,
            ["background_path"] = Current.BackgroundPath,
            ["background_opacity"] = Current.BackgroundOpacity,
            ["wallpaper_quality"] = Current.WallpaperQuality,
            ["taskbar_icon_mode"] = Current.TaskbarIconMode,
            ["taskbar_custom_icon_path"] = Current.TaskbarCustomIconPath,
            ["reduce_motion"] = Current.ReduceMotion,
            ["ui_animation_style"] = Current.UiAnimationStyle,
            ["ui_animation_speed_percent"] = Current.UiAnimationSpeedPercent,
            ["ui_scale_percent"] = Current.UiScalePercent,
            ["text_scale_percent"] = Current.TextScalePercent,
            ["window_scale_preset"] = Current.WindowScalePreset,
            ["auto_adjust_window_size_on_zoom"] = Current.AutoAdjustWindowSizeOnZoom,
            ["high_contrast_mode"] = Current.HighContrastMode,
            ["color_filter_mode"] = Current.ColorFilterMode,
            ["enhanced_focus_indicator"] = Current.EnhancedFocusIndicator,
            ["accessible_tooltips"] = Current.AccessibleTooltips,
            ["screen_reader_announcements"] = Current.ScreenReaderAnnouncements,
            ["toasts_enabled"] = Current.ToastsEnabled,
            ["focus_mode_enabled"] = Current.FocusModeEnabled,
            ["auto_backup"] = Current.AutoBackup,
            ["safe_mode"] = Current.SafeMode,
            ["sidebar_collapsed"] = Current.SidebarCollapsed,
            ["navigation_mode"] = (int)Current.NavigationMode,
            ["navigation_mode_configured"] = Current.NavigationModeConfigured,
            ["remember_window_layout"] = Current.RememberWindowLayout,
            ["window_left"] = Current.WindowLeft,
            ["window_top"] = Current.WindowTop,
            ["window_width"] = Current.WindowWidth,
            ["window_height"] = Current.WindowHeight,
            ["onboarding_seen"] = Current.HasSeenOnboarding,
            ["favorite_presets"] = Current.FavoritePresets.ToArray(),
            ["last_update_check_utc"] = Current.LastUpdateCheckUtc,
            ["last_notified_update_version"] = Current.LastNotifiedUpdateVersion,
            ["ai_model"] = Current.AiModel,
            ["ai_api_key"] = Current.AiApiKey,
            ["ai_endpoint"] = Current.AiEndpoint
            };
            json.Save(_settingsFile, data);
        }
    }

    /// <summary>
    /// Exports a portable, shareable profile. Machine paths and startup-specific
    /// preferences are deliberately stripped so the file can be published safely.
    /// </summary>
    public void ExportProfile(string fileName, IEnumerable<FastFlag>? flags = null)
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        var settings = CreateShareableSettings();
        var bundle = new
        {
            format = "rikeoware-profile",
            schema_version = 1,
            settings,
            fastflags = (flags ?? []).Where(flag => !string.IsNullOrWhiteSpace(flag.Name)).Select(flag => new
            {
                name = flag.Name.Trim(),
                value = flag.Value,
                type = flag.Type,
                enabled = flag.Enabled,
                bind = flag.Bind,
                unapply_bind = flag.UnapplyBind,
                cycle_states = flag.CycleStates,
                pulse_enabled = flag.PulseEnabled,
                pulse_interval_ms = flag.PulseIntervalMs,
                pulse_return_interval_ms = flag.PulseReturnIntervalMs
            }).ToArray()
        };
        File.WriteAllText(fileName, JsonSerializer.Serialize(bundle, options));
    }

    public ProfileImportResult ImportProfile(string fileName)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(fileName));
            var root = document.RootElement;
            var settingsNode = root.TryGetProperty("settings", out var nested) && nested.ValueKind == JsonValueKind.Object ? nested : root;
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var imported = JsonSerializer.Deserialize<AppSettings>(settingsNode.GetRawText(), options);
            if (imported is null) return new(false, "O perfil está vazio ou inválido.", []);

            if (TryGetProperty(settingsNode, "persistence_mode", out var pmProp))
            {
                if (pmProp.ValueKind == JsonValueKind.Number && pmProp.TryGetInt32(out var pmInt) && Enum.IsDefined(typeof(FlagPersistenceMode), pmInt))
                {
                    imported.PersistenceMode = (FlagPersistenceMode)pmInt;
                }
                else if (pmProp.ValueKind == JsonValueKind.String && Enum.TryParse<FlagPersistenceMode>(pmProp.GetString(), true, out var pmEnum))
                {
                    imported.PersistenceMode = pmEnum;
                }
            }
            else
            {
                var safe = ReadBool(settingsNode, "safe_mode", false);
                var enforce = ReadBool(settingsNode, "enforce_all_flags", false);
                var dfLock = ReadBool(settingsNode, "df_lock", true);

                if (safe)
                    imported.PersistenceMode = FlagPersistenceMode.JsonOnly;
                else if (enforce && !dfLock)
                    imported.PersistenceMode = FlagPersistenceMode.Watchdog;
                else if (enforce && dfLock)
                    imported.PersistenceMode = FlagPersistenceMode.Hybrid;
                else if (dfLock)
                    imported.PersistenceMode = FlagPersistenceMode.HeapImmunity;
            }

            Normalize(imported);
            // Never carry a local file path or machine startup setting through a
            // shareable profile. The background can be selected again locally.
            imported.BackgroundPath = string.Empty;
            imported.StartWithWindows = false;
            Current = imported;
            Save();
            var flags = root.TryGetProperty("fastflags", out var flagsNode) ? ReadProfileFlags(flagsNode) : [];
            return new(true, flags.Count == 0
                ? "Perfil importado. Nenhuma FastFlag foi incluída."
                : $"Perfil importado com {flags.Count} FastFlags.", flags);
        }
        catch (Exception ex)
        {
            log.Warning($"Não foi possível importar o perfil: {ex.Message}");
            return new(false, "Não foi possível importar esse perfil JSON.", []);
        }
    }

    public AppSettings CreateShareableSettings() => new()
    {
        PersistenceMode = Current.PersistenceMode,
        AutoApply = Current.AutoApply,
        EnforceAllFlags = Current.EnforceAllFlags,
        WatchdogInterval = Current.WatchdogInterval,
        BlockTelemetry = Current.BlockTelemetry,
        FpsUnlockerEnabled = Current.FpsUnlockerEnabled,
        TargetFps = Current.TargetFps,
        DiscordPresenceEnabled = Current.DiscordPresenceEnabled,
        DiscordRpcActivityType = Current.DiscordRpcActivityType,
        DiscordRpcDetails = Current.DiscordRpcDetails,
        DiscordRpcState = Current.DiscordRpcState,
        DiscordRpcLargeImageMode = Current.DiscordRpcLargeImageMode,
        DiscordRpcLargeImageValue = Current.DiscordRpcLargeImageValue,
        DiscordRpcLargeText = Current.DiscordRpcLargeText,
        DiscordRpcSmallImageMode = Current.DiscordRpcSmallImageMode,
        DiscordRpcSmallImageValue = Current.DiscordRpcSmallImageValue,
        DiscordRpcSmallText = Current.DiscordRpcSmallText,
        DiscordRpcShowAccount = Current.DiscordRpcShowAccount,
        DiscordRpcShowServer = Current.DiscordRpcShowServer,
        DiscordRpcShowTimestamps = Current.DiscordRpcShowTimestamps,
        DiscordRpcUpdateIntervalSeconds = Current.DiscordRpcUpdateIntervalSeconds,
        DiscordRpcShowWhenRobloxClosed = Current.DiscordRpcShowWhenRobloxClosed,
        DiscordRpcButton1Label = Current.DiscordRpcButton1Label,
        DiscordRpcButton1Url = string.Empty,
        DiscordRpcButton2Label = Current.DiscordRpcButton2Label,
        DiscordRpcButton2Url = "https://discord.gg/DpJDjRdwMj",
        RegionTrackingEnabled = Current.RegionTrackingEnabled,
        AutoApplyGameProfiles = Current.AutoApplyGameProfiles,
        MultiInstanceEnabled = Current.MultiInstanceEnabled,
        DfLock = Current.DfLock,
        LiveMemoryEnabled = Current.LiveMemoryEnabled,
        FarmModeEnabled = false,
        FarmAutoRejoin = Current.FarmAutoRejoin,
        FarmRejoinExactServer = Current.FarmRejoinExactServer,
        FarmAntiAfk = Current.FarmAntiAfk,
        FarmSmartThrottling = Current.FarmSmartThrottling,
        FarmRejoinDelaySeconds = Current.FarmRejoinDelaySeconds,
        FarmPreferLowPingServers = Current.FarmPreferLowPingServers,
        FarmMaxAcceptablePingMs = Current.FarmMaxAcceptablePingMs,
        BackgroundThrottlingEnabled = Current.BackgroundThrottlingEnabled,
        BackgroundTargetFps = Current.BackgroundTargetFps,
        BackgroundRamCleanup = Current.BackgroundRamCleanup,
        CloseToTray = true,
        StartWithWindows = false,
        Theme = Current.Theme,
        Accent = Current.Accent,
        CustomAccentColor = Current.CustomAccentColor,
        CustomTextPrimaryColor = Current.CustomTextPrimaryColor,
        CustomTextSecondaryColor = Current.CustomTextSecondaryColor,
        Language = Current.Language,
        Density = Current.Density,
        StartPage = Current.StartPage,
        BackgroundMode = Current.BackgroundMode is "Image" or "Animated" ? "None" : Current.BackgroundMode,
        BackgroundPath = string.Empty,
        BackgroundOpacity = Current.BackgroundOpacity,
        WallpaperQuality = Current.WallpaperQuality,
        TaskbarIconMode = Current.TaskbarIconMode.Equals("Custom", StringComparison.OrdinalIgnoreCase) ? "Roblox" : Current.TaskbarIconMode,
        TaskbarCustomIconPath = string.Empty,
        ReduceMotion = Current.ReduceMotion,
        UiAnimationStyle = Current.UiAnimationStyle,
        UiAnimationSpeedPercent = Current.UiAnimationSpeedPercent,
        UiScalePercent = Current.UiScalePercent,
        TextScalePercent = Current.TextScalePercent,
        WindowScalePreset = Current.WindowScalePreset,
        AutoAdjustWindowSizeOnZoom = Current.AutoAdjustWindowSizeOnZoom,
        HighContrastMode = Current.HighContrastMode,
        ColorFilterMode = Current.ColorFilterMode,
        EnhancedFocusIndicator = Current.EnhancedFocusIndicator,
        AccessibleTooltips = Current.AccessibleTooltips,
        ScreenReaderAnnouncements = Current.ScreenReaderAnnouncements,
        ToastsEnabled = Current.ToastsEnabled,
        FocusModeEnabled = Current.FocusModeEnabled,
        AutoBackup = Current.AutoBackup,
        SafeMode = Current.SafeMode,
        SidebarCollapsed = Current.SidebarCollapsed,
        NavigationMode = Current.NavigationMode,
        NavigationModeConfigured = Current.NavigationModeConfigured,
        RememberWindowLayout = false,
        HasSeenOnboarding = true,
        FavoritePresets = new(StringComparer.OrdinalIgnoreCase)
    };

    private static List<FastFlag> ReadProfileFlags(JsonElement node)
    {
        if (node.ValueKind != JsonValueKind.Array) return [];
        var result = new List<FastFlag>();
        foreach (var item in node.EnumerateArray().Take(2000))
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var name = ReadString(item, "name", string.Empty).Trim();
            if (name.Length == 0 || name.Length > 200) continue;
            var type = ReadString(item, "type", "String");
            if (!type.Equals("Bool", StringComparison.OrdinalIgnoreCase) && !type.Equals("Boolean", StringComparison.OrdinalIgnoreCase) && !type.Equals("Int", StringComparison.OrdinalIgnoreCase) && !type.Equals("Integer", StringComparison.OrdinalIgnoreCase) && !type.Equals("Float", StringComparison.OrdinalIgnoreCase)) type = "String";
            var states = new List<string>();
            if (item.TryGetProperty("cycle_states", out var cycle) && cycle.ValueKind == JsonValueKind.Array)
                states.AddRange(cycle.EnumerateArray().Where(value => value.ValueKind == JsonValueKind.String).Select(value => value.GetString() ?? string.Empty).Where(value => value.Length <= 200).Take(12));
            result.Add(new FastFlag
            {
                Name = name,
                Value = ReadString(item, "value", string.Empty)[..Math.Min(4096, ReadString(item, "value", string.Empty).Length)],
                Type = type,
                Enabled = !item.TryGetProperty("enabled", out var enabled) || enabled.ValueKind != JsonValueKind.False,
                Bind = LimitBinding(ReadString(item, "bind", string.Empty)),
                UnapplyBind = LimitBinding(ReadString(item, "unapply_bind", string.Empty)),
                CycleStates = states,
                PulseEnabled = item.TryGetProperty("pulse_enabled", out var pulse) && pulse.ValueKind == JsonValueKind.True,
                PulseIntervalMs = item.TryGetProperty("pulse_interval_ms", out var interval) && interval.TryGetInt32(out var intervalValue) ? Math.Clamp(intervalValue, 1, 5000) : 50,
                PulseReturnIntervalMs = item.TryGetProperty("pulse_return_interval_ms", out var returnInterval) && returnInterval.TryGetInt32(out var returnValue) ? Math.Clamp(returnValue, 1, 5000) : 1
            });
        }
        return result;
    }

    private static string? LimitBinding(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(100, value.Trim().Length)];

    public void Normalize() => Normalize(Current);

    public static void Normalize(AppSettings settings)
    {
        settings.Theme = settings.Theme.ToLowerInvariant() switch { "light" => "Light", "system" => "System", _ => "Dark" };
        settings.InstallationId = Guid.TryParse(settings.InstallationId, out var installationId) && installationId != Guid.Empty
            ? installationId.ToString("D")
            : Guid.NewGuid().ToString("D");
        settings.Accent = settings.Accent.ToLowerInvariant() switch { "blue" => "Blue", "purple" => "Purple", "green" => "Green", "rose" => "Rose", _ => "Indigo" };
        settings.CustomAccentColor = NormalizeColor(settings.CustomAccentColor);
        settings.CustomTextPrimaryColor = NormalizeTextColor(settings.CustomTextPrimaryColor, settings.Theme, primary: true);
        settings.CustomTextSecondaryColor = NormalizeTextColor(settings.CustomTextSecondaryColor, settings.Theme, primary: false);
        settings.Language = settings.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase)
            ? "en-US"
            : settings.Language.StartsWith("es", StringComparison.OrdinalIgnoreCase) ? "es-ES" : "pt-BR";
        settings.Density = settings.Density.Equals("Compact", StringComparison.OrdinalIgnoreCase) ? "Compact" : "Comfortable";
        settings.StartPage = settings.StartPage.ToLowerInvariant() is "fastflags" or "presets" or "integrations" or "servers" or "versions" or "accounts" or "tweaks" or "logs" or "noozy-ai" or "settings" or "accessibility" ? settings.StartPage.ToLowerInvariant() : "dashboard";
        settings.BackgroundMode = NormalizeBackgroundMode(settings.BackgroundMode);
        settings.BackgroundPath ??= string.Empty;
        settings.FarmMaxAcceptablePingMs = Math.Clamp(settings.FarmMaxAcceptablePingMs, 1, 1000);
        settings.BackgroundOpacity = Math.Clamp(settings.BackgroundOpacity, 0, 1);
        settings.WallpaperQuality = settings.WallpaperQuality?.ToLowerInvariant() switch
        {
            "low" or "baixa" => "Low",
            "medium" or "média" or "media" => "Medium",
            "high" or "alta" => "High",
            _ => "Auto"
        };
        settings.TaskbarIconMode = settings.TaskbarIconMode?.ToLowerInvariant() switch
        {
            "game" or "jogo" or "auto" => "Game",
            "custom" or "personalizado" or "file" or "arquivo" => "Custom",
            "roblox" or "noozy" or "default" => "Roblox",
            _ => "Roblox"
        };
        settings.TaskbarCustomIconPath ??= string.Empty;
        settings.DiscordRpcDetails = LimitText(settings.DiscordRpcDetails, "{game}", 128);
        settings.DiscordRpcState = LimitText(settings.DiscordRpcState, "Rikeoware • Jogando agora (Place: {placeId})", 128);
        settings.DiscordRpcActivityType = settings.DiscordRpcActivityType?.ToLowerInvariant() switch
        {
            "streaming" => "Streaming",
            "listening" => "Listening",
            "watching" => "Watching",
            "competing" => "Competing",
            _ => "Playing"
        };
        settings.DiscordRpcLargeImageMode = settings.DiscordRpcLargeImageMode?.ToLowerInvariant() switch
        {
            "asset" => "Asset",
            "url" or "custom" => "Url",
            "rikeoware" or "default" => "Rikeoware",
            _ => "Game"
        };
        settings.DiscordRpcLargeImageValue = LimitText(settings.DiscordRpcLargeImageValue, "rikeoware-rpc", 512);
        settings.DiscordRpcLargeText = LimitText(settings.DiscordRpcLargeText, "Rikeoware — Roblox Performance Suite", 128);
        settings.DiscordRpcSmallImageMode = settings.DiscordRpcSmallImageMode?.ToLowerInvariant() switch
        {
            "asset" => "Asset",
            "url" or "custom" => "Url",
            "none" or "off" => "None",
            _ => "AccountAvatar"
        };
        settings.DiscordRpcSmallImageValue = LimitText(settings.DiscordRpcSmallImageValue, string.Empty, 512);
        settings.DiscordRpcSmallText = LimitText(settings.DiscordRpcSmallText, "{displayName}", 128);
        settings.DiscordRpcUpdateIntervalSeconds = Math.Clamp(settings.DiscordRpcUpdateIntervalSeconds, 2, 60);
        settings.DiscordRpcButton1Label = LimitText(settings.DiscordRpcButton1Label, "Entrar no jogo", 32);
        settings.DiscordRpcButton1Url = LimitText(settings.DiscordRpcButton1Url, string.Empty, 512);
        settings.DiscordRpcButton2Label = LimitText(settings.DiscordRpcButton2Label, "Discord Rikeoware", 32);
        settings.DiscordRpcButton2Url = LimitText(settings.DiscordRpcButton2Url, "https://discord.gg/DpJDjRdwMj", 512);
        settings.WatchdogInterval = Math.Clamp(settings.WatchdogInterval, 1, 120);
        settings.TargetFps = Math.Clamp(settings.TargetFps, 30, 9999);
        settings.PreferredVersionGuid = string.IsNullOrWhiteSpace(settings.PreferredVersionGuid) ? null : settings.PreferredVersionGuid.Trim();
        settings.UiAnimationStyle = settings.UiAnimationStyle?.ToLowerInvariant() switch
        {
            "off" or "none" or "disabled" or "desligadas" or "reduced" => "Off",
            "expressive" or "expressivas" => "Expressive",
            _ => "Smooth"
        };
        settings.UiAnimationSpeedPercent = Math.Clamp(settings.UiAnimationSpeedPercent, 50, 200);
        settings.UiScalePercent = Math.Clamp(settings.UiScalePercent, 80, 200);
        settings.TextScalePercent = Math.Clamp(settings.TextScalePercent, 100, 150);
        settings.WindowScalePreset = settings.WindowScalePreset?.ToLowerInvariant() switch
        {
            "medium" or "1360x840" => "Medium",
            "large" or "1500x920" => "Large",
            "wide" or "1680x1000" => "Wide",
            "full" or "1920x1080" => "Full",
            _ => "Default"
        };
        settings.ColorFilterMode = settings.ColorFilterMode?.ToLowerInvariant() switch
        {
            "protanopia" => "Protanopia",
            "deuteranopia" => "Deuteranopia",
            "tritanopia" => "Tritanopia",
            "grayscale" => "Grayscale",
            _ => "None"
        };
        if (settings.ReduceMotion) settings.UiAnimationStyle = "Off";
        else if (settings.UiAnimationStyle.Equals("Off", StringComparison.OrdinalIgnoreCase)) settings.ReduceMotion = true;
        settings.WindowWidth = Math.Clamp(settings.WindowWidth, 760, 3840);
        settings.WindowHeight = Math.Clamp(settings.WindowHeight, 500, 2160);
        settings.FavoritePresets = settings.FavoritePresets?.ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new(StringComparer.OrdinalIgnoreCase);
        if (!Enum.IsDefined(typeof(FlagPersistenceMode), settings.PersistenceMode))
            settings.PersistenceMode = FlagPersistenceMode.HeapImmunity;
        settings.DfLock = settings.PersistenceMode is FlagPersistenceMode.HeapImmunity or FlagPersistenceMode.Hybrid;
        settings.SafeMode = settings.PersistenceMode is FlagPersistenceMode.JsonOnly;
        settings.EnforceAllFlags = settings.PersistenceMode is FlagPersistenceMode.Watchdog or FlagPersistenceMode.Hybrid;
    }

    private bool TryRestoreLatestBackup()
    {
        try
        {
            if (!Directory.Exists(DataDirectory)) return false;
            var backups = Directory.GetFiles(DataDirectory, "settings.json.backup-*")
                .OrderByDescending(f => f)
                .ToList();
            foreach (var backup in backups)
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(backup));
                    File.Copy(backup, _settingsFile, overwrite: true);
                    log.Info($"Configurações recuperadas automaticamente a partir de {Path.GetFileName(backup)}.");
                    return true;
                }
                catch { }
            }
        }
        catch { }
        return false;
    }

    private void MigrateLegacySettings()
    {
        try
        {
            var backup = $"{_settingsFile}.backup-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Copy(_settingsFile, backup, overwrite: false);
            Save();
            log.Info($"Configurações migradas para o schema {CurrentSettingsSchemaVersion}; backup salvo em {Path.GetFileName(backup)}.");
        }
        catch (Exception ex)
        {
            log.Warning($"Não foi possível migrar settings.json; o arquivo original foi preservado ({ex.Message}).");
        }
    }

    private static bool ReadBool(JsonElement root, string name, bool fallback)
    {
        if (!TryGetProperty(root, name, out var value)) return fallback;
        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False) return value.GetBoolean();
        return value.ValueKind == JsonValueKind.String && bool.TryParse(value.GetString(), out var result) ? result : fallback;
    }

    private static int ReadInt(JsonElement root, string name, int fallback) =>
        (int)Math.Round(ReadNumber(root, name, fallback));

    private static double ReadNumber(JsonElement root, string name, double fallback)
    {
        if (!TryGetProperty(root, name, out var value)) return fallback;
        if (value.TryGetDouble(out var result)) return result;
        return value.ValueKind == JsonValueKind.String && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out result) ? result : fallback;
    }

    private static double? ReadNullableNumber(JsonElement root, string name, double? fallback)
    {
        if (!TryGetProperty(root, name, out var value) || value.ValueKind == JsonValueKind.Null) return fallback;
        if (value.TryGetDouble(out var result)) return result;
        return value.ValueKind == JsonValueKind.String && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out result) ? result : fallback;
    }

    private static DateTime? ReadDateTime(JsonElement root, string name, DateTime? fallback)
    {
        if (!TryGetProperty(root, name, out var value)) return fallback;
        if (value.ValueKind == JsonValueKind.String && DateTime.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var result))
            return result.ToUniversalTime();
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var unixSeconds))
        {
            try { return DateTimeOffset.FromUnixTimeSeconds(unixSeconds).UtcDateTime; } catch (ArgumentOutOfRangeException) { }
        }
        return fallback;
    }

    private static string ReadString(JsonElement root, string name, string fallback) =>
        TryGetProperty(root, name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? fallback : fallback;

    private static bool TryGetProperty(JsonElement root, string name, out JsonElement value)
    {
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out value)) return true;
        var normalizedName = NormalizeKey(name);
        if (root.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in root.EnumerateObject())
            {
                if (NormalizeKey(property.Name).Equals(normalizedName, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
    }

    private static string NormalizeKey(string value) => new string(value.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private static string NormalizeBackgroundMode(string? value) => value?.ToLowerInvariant() switch
    {
        "aurora" => "Aurora",
        "image" => "Image",
        "animated" or "video" => "Animated",
        _ => "None"
    };

    private static string LimitText(string? value, string fallback, int maxLength)
    {
        var text = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        return text.Length <= maxLength ? text : text[..maxLength];
    }

    private static string NormalizeColor(string? value)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.StartsWith('#')) text = text[1..];
        if (text.Length == 6) text = "FF" + text;
        return text.Length == 8 && text.All(Uri.IsHexDigit) ? "#" + text.ToUpperInvariant() : string.Empty;
    }

    private static string NormalizeTextColor(string? value, string theme, bool primary)
    {
        var normalized = NormalizeColor(value);
        if (normalized.Length == 0) return string.Empty;
        var hex = normalized[1..];
        var r = Convert.ToInt32(hex[2..4], 16);
        var g = Convert.ToInt32(hex[4..6], 16);
        var b = Convert.ToInt32(hex[6..8], 16);
        var luminance = (r * 0.2126 + g * 0.7152 + b * 0.0722) / 255d;
        var light = theme.Equals("Light", StringComparison.OrdinalIgnoreCase);
        if ((!light && luminance < (primary ? 0.28 : 0.2)) || (light && luminance > (primary ? 0.9 : 0.82))) return string.Empty;
        return normalized;
    }
}

public sealed record ProfileImportResult(bool Success, string Message, IReadOnlyList<FastFlag> Flags);
