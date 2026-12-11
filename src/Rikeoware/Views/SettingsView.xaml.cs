using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.IO;
using Microsoft.Win32;
using Rikeoware.Controls;
using Rikeoware.Models;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class SettingsView : UserControl
{
    private bool _sectionAnimationsAttached;
    private ComboBox TaskbarIconModeComboBox => ((StackPanel)TaskbarIconRow.ControlContent!).Children.OfType<ComboBox>().First();
    private StackPanel TaskbarCustomIconPanel => ((StackPanel)TaskbarIconRow.ControlContent!).Children.OfType<StackPanel>().First();
    private TextBox TaskbarCustomIconPathBox => TaskbarCustomIconPanel.Children.OfType<TextBox>().First();

    private readonly AppServices _services; private readonly Action<string> _status; private readonly Action _replayTutorial; private readonly Action _openDiagnostics; private readonly Action _openHistory; private readonly Action _openSessions; private readonly Action _openMaintenance; private readonly Func<Task> _checkUpdates; private readonly Func<Task> _testRpc; private readonly Action _applyAppearance; private readonly Action<double> _applyBackgroundOpacity; private readonly Action _applyTaskbarIcon; private readonly Action<NavigationMode> _applyNavigationMode; private bool _ready;
    public SettingsView(AppServices services, Action<string> status, Action replayTutorial, Action openDiagnostics, Action openHistory, Action openSessions, Action openMaintenance, Func<Task> checkUpdates, Func<Task> testRpc, Action applyAppearance, Action<double> applyBackgroundOpacity, Action applyTaskbarIcon, Action<NavigationMode> applyNavigationMode)
    {
        _services = services; _status = status; _replayTutorial = replayTutorial; _openDiagnostics = openDiagnostics; _openHistory = openHistory; _openSessions = openSessions; _openMaintenance = openMaintenance; _checkUpdates = checkUpdates; _testRpc = testRpc; _applyAppearance = applyAppearance; _applyBackgroundOpacity = applyBackgroundOpacity; _applyTaskbarIcon = applyTaskbarIcon; _applyNavigationMode = applyNavigationMode; InitializeComponent();
        Loaded += SettingsView_Loaded;
        ReloadUiFromSettings();
    }

    private bool SettingsAnimationsEnabled => !_services.Settings.Current.StreamingModeEnabled &&
        !_services.Settings.Current.ReduceMotion &&
        !_services.Settings.Current.UiAnimationStyle.Equals("Off", StringComparison.OrdinalIgnoreCase);

    private TimeSpan SettingsMotionDuration(int baseMilliseconds)
    {
        if (!SettingsAnimationsEnabled) return TimeSpan.Zero;
        var speed = Math.Clamp(_services.Settings.Current.UiAnimationSpeedPercent, 50, 200);
        var styleMultiplier = _services.Settings.Current.UiAnimationStyle.Equals("Expressive", StringComparison.OrdinalIgnoreCase) ? 1.2 : 1d;
        var duration = baseMilliseconds * 100d / speed * styleMultiplier;
        return TimeSpan.FromMilliseconds(Math.Clamp(duration, 55d, 520d));
    }

    private void SettingsView_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_sectionAnimationsAttached)
        {
            foreach (var section in SettingsSections())
            {
                section.Expanded += SettingsSection_Expanded;
                section.Collapsed += SettingsSection_Collapsed;
            }
            _sectionAnimationsAttached = true;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(AnimateSettingsEntrance));
    }

    private Expander[] SettingsSections() =>
        [PersonalizationSection, ExperienceSection, RobloxSection, DiscordSection, MaintenanceSection];

    private void AnimateSettingsEntrance()
    {
        var elements = new FrameworkElement[]
        {
            PersonalizationSection, ExperienceSection, RobloxSection, DiscordSection, MaintenanceSection
        };

        var animated = SettingsAnimationsEnabled;
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = new Duration(SettingsMotionDuration(230));

        for (var index = 0; index < elements.Length; index++)
        {
            var element = elements[index];
            element.BeginAnimation(UIElement.OpacityProperty, null);
            var transform = element.RenderTransform as TranslateTransform ?? new TranslateTransform();
            element.RenderTransform = transform;
            transform.BeginAnimation(TranslateTransform.YProperty, null);

            if (!animated)
            {
                element.Opacity = 1;
                transform.Y = 0;
                continue;
            }

            var offset = index == 0 ? 10d : 15d;
            var delay = TimeSpan.FromMilliseconds(index * 42);
            element.Opacity = 0;
            transform.Y = offset;
            element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration)
            {
                BeginTime = delay,
                EasingFunction = easing
            });
            transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(offset, 0, duration)
            {
                BeginTime = delay,
                EasingFunction = easing
            });
        }
    }

    private void SettingsSection_Expanded(object? sender, RoutedEventArgs e)
    {
        if (sender is not Expander section) return;
        AnimateSectionArrow(section, 180);
        if (!SettingsAnimationsEnabled) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (!section.IsExpanded || section.Template.FindName("ExpandSite", section) is not FrameworkElement content) return;
            var transform = content.RenderTransform as TranslateTransform ?? new TranslateTransform();
            content.RenderTransform = transform;
            content.BeginAnimation(UIElement.OpacityProperty, null);
            transform.BeginAnimation(TranslateTransform.YProperty, null);
            content.Opacity = 0;
            transform.Y = 7;
            var duration = new Duration(SettingsMotionDuration(180));
            var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
            content.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
            transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(7, 0, duration) { EasingFunction = easing });
        }));
    }

    private void SettingsSection_Collapsed(object? sender, RoutedEventArgs e)
    {
        if (sender is Expander section) AnimateSectionArrow(section, 0);
    }

    private void AnimateSectionArrow(Expander section, double targetAngle)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (section.Template.FindName("HeaderSite", section) is not ToggleButton header ||
                header.Template.FindName("ArrowRotate", header) is not RotateTransform arrow)
                return;

            arrow.BeginAnimation(RotateTransform.AngleProperty, null);
            if (!SettingsAnimationsEnabled)
            {
                arrow.Angle = targetAngle;
                return;
            }

            arrow.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(arrow.Angle, targetAngle, new Duration(SettingsMotionDuration(150)))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }));
    }
    private void Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _services.Settings.Current.AutoApply = Toggle(AutoApplyRow).IsChecked == true;
        _services.Settings.Current.AutoApplyGameProfiles = Toggle(GameProfilesRow).IsChecked == true;

        _services.Settings.Current.HighProcessPriority = Toggle(HighPriorityRow).IsChecked == true;
        _services.Settings.Current.HighPrecisionTimer = Toggle(TimerResolutionRow).IsChecked == true;
        _services.Settings.Current.CpuAffinityOptimization = Toggle(CpuAffinityRow).IsChecked == true;
        _services.Settings.Current.BackgroundThrottlingEnabled = Toggle(BackgroundThrottlingRow).IsChecked == true;
        _services.Settings.Current.BackgroundRamCleanup = Toggle(BackgroundRamCleanupRow).IsChecked == true;
        if (Combo(BackgroundTargetFpsRow).SelectedItem is ComboBoxItem fpsItem && int.TryParse(fpsItem.Tag?.ToString(), out var fps))
        {
            _services.Settings.Current.BackgroundTargetFps = fps;
        }
        _services.Settings.Current.WaitForWindowReady = true;
        _services.Settings.Current.LongStringSupport = true;
        _services.Settings.Current.AutoFallbackToWatchdog = true;
        _services.Settings.Current.BlockTelemetry = Toggle(TelemetryRow).IsChecked == true;
        _services.Settings.Current.CloseToTray = Toggle(TrayRow).IsChecked == true;
        _services.Settings.Current.AutoBackup = Toggle(BackupRow).IsChecked == true;

        _services.Settings.Current.ToastsEnabled = Toggle(ToastsRow).IsChecked == true;
        _services.Settings.Current.FocusModeEnabled = Toggle(FocusModeRow).IsChecked == true;
        _services.Settings.Current.StreamingModeEnabled = Toggle(StreamingModeRow).IsChecked == true;
        UpdateRpcPreview();
        _services.Settings.Current.RememberWindowLayout = Toggle(RememberWindowRow).IsChecked == true;
        _applyAppearance();
    }
    private void StartupChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        var startupToggle = Toggle(StartupRow);
        var enabled = startupToggle.IsChecked == true;
        if (!_services.Startup.SetEnabled(enabled)) { startupToggle.IsChecked = _services.Startup.IsEnabled(); _status("Não foi possível atualizar a inicialização automática."); return; }
        _services.Settings.Current.StartWithWindows = enabled;
    }
    private void NavigationModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        var tag = (Combo(NavigationModeRow).SelectedItem as ComboBoxItem)?.Tag?.ToString();
        if (!Enum.TryParse<NavigationMode>(tag, true, out var mode)) return;
        _services.Settings.Current.NavigationMode = mode;
        _services.Settings.Current.NavigationModeConfigured = true;
        _services.Settings.Save();
        _applyNavigationMode(mode);
        _status(mode == NavigationMode.Top ? "Dock flutuante ativada." : "Navegação lateral ativada.");
    }
    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_services.Settings.Current.BlockTelemetry)
        {
            _services.FastFlags.Add("FFlagDebugDisableTelemetry", "true", "Bool");
            _services.FastFlags.Add("FFlagEnableTelemetryV2", "false", "Bool");
            _services.FastFlags.Save();
        }
        SyncRpcSettingsFromUi();
        _services.Settings.Save(); _applyAppearance(); _status("Configurações salvas.");
    }
    private void Tutorial_Click(object sender, RoutedEventArgs e)
    {
        _replayTutorial();
    }
    private void Diagnostics_Click(object sender, RoutedEventArgs e) => _openDiagnostics();
    private void History_Click(object sender, RoutedEventArgs e) => _openHistory();
    private void Sessions_Click(object sender, RoutedEventArgs e) => _openSessions();
    private void Maintenance_Click(object sender, RoutedEventArgs e) => _openMaintenance();
    private async void Updates_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;
        button.IsEnabled = false;
        try { await _checkUpdates(); }
        finally { button.IsEnabled = true; }
    }
    private async void TestRpc_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;
        button.IsEnabled = false;
        try { await _testRpc(); }
        finally { button.IsEnabled = true; }
    }
    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        var outcome = await Task.Run(_services.Roblox.RestoreLatestFastFlags);
        _status(outcome.Message);
    }
    private void PersistenceModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        var tag = (Combo(PersistenceModeRow).SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "HeapImmunity";
        if (Enum.TryParse<FlagPersistenceMode>(tag, out var mode))
        {
            var oldDfLock = _services.Settings.Current.DfLock;
            _services.Settings.Current.PersistenceMode = mode;
            _services.Settings.Current.DfLock = mode is FlagPersistenceMode.HeapImmunity or FlagPersistenceMode.Hybrid;
            _services.Settings.Current.SafeMode = mode is FlagPersistenceMode.JsonOnly;
            _services.Settings.Current.EnforceAllFlags = mode is FlagPersistenceMode.Watchdog or FlagPersistenceMode.Hybrid;
            UpdateWatchdogIntervalRow();
            _services.Settings.Save();

            if (oldDfLock && !_services.Settings.Current.DfLock)
            {
                _services.Roblox.UnpatchDynamicFlags();
            }
        }
    }

    private void WatchdogIntervalChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        var tag = (Combo(WatchdogIntervalRow).SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "5";
        if (int.TryParse(tag, out var interval))
        {
            _services.Settings.Current.WatchdogInterval = Math.Clamp(interval, 1, 60);
            _services.Settings.Save();
        }
    }

    private void UpdateWatchdogIntervalRow()
    {
        var mode = _services.Settings.Current.PersistenceMode;
        var show = mode is FlagPersistenceMode.Watchdog or FlagPersistenceMode.Hybrid;
        WatchdogIntervalRow.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        WatchdogIntervalRow.IsEnabled = show;
    }

    private void VisualChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        _services.Settings.Current.Theme = (Combo(ThemeRow).SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Dark";
        _services.Settings.Current.Accent = (Combo(AccentRow).SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Indigo";
        _services.Settings.Current.Language = (Combo(LanguageRow).SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "pt-BR";
        _services.Settings.Current.Density = (Combo(DensityRow).SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Comfortable";
        _services.Settings.Current.StartPage = (Combo(StartPageRow).SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "dashboard";
        ThemeService.Apply(_services.Settings.Current);
        _applyAppearance();
        LocalizationService.Apply(this, _services.Settings.Current.Language);
        _services.Settings.Save();
        UpdateCustomColorSwatches();
    }

    private void TaskbarIconModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        _services.Settings.Current.TaskbarIconMode = (TaskbarIconModeComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Roblox";
        UpdateTaskbarIconControls();
        _services.Settings.Save();
        _applyTaskbarIcon();
    }

    private void BrowseTaskbarIcon_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Ícones e imagens|*.ico;*.png;*.jpg;*.jpeg;*.bmp;*.gif|Todos os arquivos|*.*",
            Title = "Escolher ícone da taskbar"
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;

        var settings = _services.Settings.Current;
        settings.TaskbarCustomIconPath = dialog.FileName;
        TaskbarCustomIconPathBox.Text = dialog.FileName;
        Select(TaskbarIconModeComboBox, "Custom");
        UpdateTaskbarIconControls();
        _services.Settings.Save();
        _applyTaskbarIcon();
        _status("Ícone personalizado atualizado.");
    }

    private void ClearTaskbarIcon_Click(object sender, RoutedEventArgs e)
    {
        var settings = _services.Settings.Current;
        settings.TaskbarCustomIconPath = string.Empty;
        TaskbarCustomIconPathBox.Clear();
        Select(TaskbarIconModeComboBox, "Roblox");
        UpdateTaskbarIconControls();
        _services.Settings.Save();
        _applyTaskbarIcon();
        _status("Ícone padrão restaurado.");
    }

    private void UpdateTaskbarIconControls()
    {
        TaskbarCustomIconPanel.Visibility = string.Equals(
            (TaskbarIconModeComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString(),
            "Custom",
            StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SettingsView_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (BackgroundRow.ControlContent is not StackPanel backgroundControls) return;
        var stacked = ActualWidth > 0 && ActualWidth < 780;
        backgroundControls.Orientation = stacked ? Orientation.Vertical : Orientation.Horizontal;
        var children = backgroundControls.Children.OfType<FrameworkElement>().ToArray();
        if (!stacked)
        {
            var margins = new[]
            {
                new Thickness(0), new Thickness(8, 0, 0, 0), new Thickness(4, 0, 0, 0),
                new Thickness(10, 0, 0, 0), new Thickness(5, 0, 0, 0)
            };
            for (var index = 0; index < children.Length; index++) children[index].Margin = margins[Math.Min(index, margins.Length - 1)];
            return;
        }
        for (var index = 0; index < children.Length; index++)
            children[index].Margin = new Thickness(0, index == 0 ? 0 : 6, 0, 0);
    }

    private void CustomColors_Click(object sender, RoutedEventArgs e)
    {
        if (!TryNormalizeColor(CustomColorBox("custom_accent").Text, out var accent) ||
            !TryNormalizeColor(CustomColorBox("custom_text_primary").Text, out var primary) ||
            !TryNormalizeColor(CustomColorBox("custom_text_secondary").Text, out var secondary))
        {
            _status("Use cores em hexadecimal, por exemplo #8B73F6, ou deixe vazio para usar o padrão.");
            return;
        }
        var lightTheme = _services.Settings.Current.Theme.Equals("Light", StringComparison.OrdinalIgnoreCase);
        // Text colors are optional: an empty value means "use the theme default".
        // Only validate contrast when the user actually supplied a text color.
        if ((!string.IsNullOrWhiteSpace(primary) && !IsReadableTextColor(primary, lightTheme, primary: true)) ||
            (!string.IsNullOrWhiteSpace(secondary) && !IsReadableTextColor(secondary, lightTheme, primary: false)))
        {
            _status(lightTheme
                ? "No tema claro, use textos mais escuros (ex.: #1B1D24) ou deixe vazio para usar o padrão."
                : "No tema escuro, use textos claros (ex.: #F2F3F5) ou deixe vazio para usar o padrão.");
            return;
        }
        var settings = _services.Settings.Current;
        settings.CustomAccentColor = accent;
        settings.CustomTextPrimaryColor = primary;
        settings.CustomTextSecondaryColor = secondary;
        _services.Settings.Save();
        ThemeService.Apply(settings);
        _applyAppearance();
        UpdateCustomColorSwatches();
        _status("Cores personalizadas aplicadas.");
    }

    private void OpenColorPanel_Click(object sender, RoutedEventArgs e)
    {
        var settings = _services.Settings.Current;
        var picker = new ColorPickerWindow(settings.CustomAccentColor, settings.CustomTextPrimaryColor, settings.CustomTextSecondaryColor)
        {
            Owner = Window.GetWindow(this)
        };
        if (picker.ShowDialog() != true) return;
        CustomColorBox("custom_accent").Text = picker.AccentColor;
        CustomColorBox("custom_text_primary").Text = picker.PrimaryColor;
        CustomColorBox("custom_text_secondary").Text = picker.SecondaryColor;
        CustomColors_Click(sender, e);
    }

    private void ResetCustomColors_Click(object sender, RoutedEventArgs e)
    {
        CustomColorBox("custom_accent").Clear();
        CustomColorBox("custom_text_primary").Clear();
        CustomColorBox("custom_text_secondary").Clear();
        var settings = _services.Settings.Current;
        settings.CustomAccentColor = string.Empty;
        settings.CustomTextPrimaryColor = string.Empty;
        settings.CustomTextSecondaryColor = string.Empty;
        _services.Settings.Save();
        ThemeService.Apply(settings);
        _applyAppearance();
        UpdateCustomColorSwatches();
        _status("Cores padrão restauradas.");
    }

    private static bool TryNormalizeColor(string? value, out string normalized)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length == 0) { normalized = string.Empty; return true; }
        if (!text.StartsWith('#')) text = "#" + text;
        if (text.Length == 7) text = "#FF" + text[1..];
        if (text.Length != 9 || text.Skip(1).Any(c => !Uri.IsHexDigit(c))) { normalized = string.Empty; return false; }
        normalized = text.ToUpperInvariant();
        return ColorConverter.ConvertFromString(normalized) is Color;
    }

    private static bool IsReadableTextColor(string value, bool light, bool primary)
    {
        var hex = value.TrimStart('#');
        var r = Convert.ToInt32(hex[2..4], 16);
        var g = Convert.ToInt32(hex[4..6], 16);
        var b = Convert.ToInt32(hex[6..8], 16);
        var luminance = (r * 0.2126 + g * 0.7152 + b * 0.0722) / 255d;
        return light ? luminance <= (primary ? 0.9 : 0.82) : luminance >= (primary ? 0.28 : 0.2);
    }

    private void UpdateCustomColorSwatches()
    {
        CustomColorSwatch("custom_accent_swatch").Background = (Brush)FindResource("AccentBrush");
        CustomColorSwatch("custom_text_primary_swatch").Background = (Brush)FindResource("TextPrimaryBrush");
        CustomColorSwatch("custom_text_secondary_swatch").Background = (Brush)FindResource("TextSecondaryBrush");
    }

    private void BackgroundChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        _services.Settings.Current.BackgroundMode = (BackgroundCombo().SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "None";
        BackgroundButton("choose_background").IsEnabled = IsFileBackgroundMode(_services.Settings.Current.BackgroundMode);
        BackgroundButton("clear_background").IsEnabled = !string.IsNullOrWhiteSpace(_services.Settings.Current.BackgroundPath);
        BackgroundOpacitySlider().Value = _services.Settings.Current.BackgroundOpacity;
        _applyAppearance();
        _services.Settings.Save();
    }

    private void ChooseBackground_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Imagens e wallpapers|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif;*.mp4;*.m4v;*.wmv;*.avi;*.mov|Todos os arquivos|*.*", Title = "Escolher plano de fundo" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        _services.Settings.Current.BackgroundPath = dialog.FileName;
        _services.Settings.Current.BackgroundMode = IsAnimatedFile(dialog.FileName) ? "Animated" : "Image";
        Select(BackgroundCombo(), _services.Settings.Current.BackgroundMode);
        BackgroundButton("choose_background").IsEnabled = true; BackgroundButton("clear_background").IsEnabled = true;
        _services.Settings.Save(); _applyAppearance(); _status("Plano de fundo atualizado.");
    }

    private void ClearBackground_Click(object sender, RoutedEventArgs e)
    {
        _services.Settings.Current.BackgroundPath = string.Empty;
        _services.Settings.Current.BackgroundMode = "None";
        Select(BackgroundCombo(), "None");
        BackgroundButton("choose_background").IsEnabled = false; BackgroundButton("clear_background").IsEnabled = false;
        _services.Settings.Save(); _applyAppearance(); _status("Plano de fundo removido.");
    }

    private void BackgroundOpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        _services.Settings.Current.BackgroundOpacity = Math.Clamp(e.NewValue, 0.03, 0.65);
        BackgroundOpacityLabel().Text = $"{Math.Round(_services.Settings.Current.BackgroundOpacity * 100)}%";
        _applyBackgroundOpacity(_services.Settings.Current.BackgroundOpacity);
    }

    private void RpcTextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready) return;
        SyncRpcSettingsFromUi();
        UpdateRpcPreview();
    }

    private void RpcSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        SyncRpcSettingsFromUi();
        UpdateRpcImageInputs();
        UpdateRpcPreview();
    }

    private void RpcOptionChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        SyncRpcSettingsFromUi();
        UpdateRpcPreview();
    }

    private void RestoreRpc_Click(object sender, RoutedEventArgs e)
    {
        _ready = false;
        RpcDetailsBox.Text = "{game}";
        RpcStateBox.Text = "Rikeoware • Jogando agora (Place: {placeId})";
        Select(RpcActivityTypeCombo, "Playing");
        Select(RpcUpdateIntervalCombo, "4");
        RpcShowAccountToggle.IsChecked = true;
        RpcShowServerToggle.IsChecked = true;
        RpcShowTimestampsToggle.IsChecked = true;
        RpcShowWhenRobloxClosedToggle.IsChecked = true;
        Select(RpcLargeImageModeCombo, "Game");
        RpcLargeImageValueBox.Text = "rikeoware-rpc";
        RpcLargeTextBox.Text = "Rikeoware — Roblox Performance Suite";
        Select(RpcSmallImageModeCombo, "AccountAvatar");
        RpcSmallImageValueBox.Text = string.Empty;
        RpcSmallTextBox.Text = "{displayName}";
        RpcButton1LabelBox.Text = "Entrar no jogo";
        RpcButton1UrlBox.Text = string.Empty;
        RpcButton2LabelBox.Text = "Discord Rikeoware";
        RpcButton2UrlBox.Text = "https://discord.gg/DpJDjRdwMj";
        _ready = true;
        SyncRpcSettingsFromUi();
        UpdateRpcImageInputs();
        UpdateRpcPreview();
        _services.Settings.Save();
        _status("Padrões do Discord restaurados.");
    }

    private void ExportFullBackup_Click(object sender, RoutedEventArgs e)
    {
        var timestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm");
        var dialog = new SaveFileDialog
        {
            Filter = "Backup do Rikeoware (*.noozybackup)|*.noozybackup|Arquivo Zip (*.zip)|*.zip",
            FileName = $"noozy-backup-{timestamp}.noozybackup",
            Title = "Exportar backup completo do Rikeoware"
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;

        var result = _services.Backup.ExportPackage(dialog.FileName);
        _status(result.Message);
    }

    private void ImportFullBackup_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Backup do Rikeoware (*.noozybackup)|*.noozybackup|Arquivo Zip (*.zip)|*.zip",
            Title = "Restaurar backup completo do Rikeoware"
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;

        var result = _services.Backup.ImportPackage(dialog.FileName);
        if (!result.Success)
        {
            _status(result.Message);
            return;
        }

        _services.Settings.Load();
        _services.FastFlags.Load();
        _services.Accounts.Load();
        _services.Presets.Reload();
        _services.GameProfiles.Reload();

        ReloadUiFromSettings();
        _status(result.Message);
    }

    private void ReloadUiFromSettings()
    {
        _ready = false;
        Toggle(AutoApplyRow).IsChecked = _services.Settings.Current.AutoApply;
        Toggle(GameProfilesRow).IsChecked = _services.Settings.Current.AutoApplyGameProfiles;
        Select(Combo(PersistenceModeRow), _services.Settings.Current.PersistenceMode.ToString());
        Select(Combo(WatchdogIntervalRow), _services.Settings.Current.WatchdogInterval.ToString());
        UpdateWatchdogIntervalRow();
        Toggle(HighPriorityRow).IsChecked = _services.Settings.Current.HighProcessPriority;
        Toggle(TimerResolutionRow).IsChecked = _services.Settings.Current.HighPrecisionTimer;
        Toggle(CpuAffinityRow).IsChecked = _services.Settings.Current.CpuAffinityOptimization;
        Toggle(BackgroundThrottlingRow).IsChecked = _services.Settings.Current.BackgroundThrottlingEnabled;
        Toggle(BackgroundRamCleanupRow).IsChecked = _services.Settings.Current.BackgroundRamCleanup;
        Select(Combo(BackgroundTargetFpsRow), _services.Settings.Current.BackgroundTargetFps.ToString());
        Toggle(TelemetryRow).IsChecked = _services.Settings.Current.BlockTelemetry;
        Toggle(TrayRow).IsChecked = _services.Settings.Current.CloseToTray;
        Toggle(BackupRow).IsChecked = _services.Settings.Current.AutoBackup;

        Toggle(StartupRow).IsChecked = _services.Settings.Current.StartWithWindows;
        _services.Startup.SetEnabled(_services.Settings.Current.StartWithWindows);
        Toggle(ToastsRow).IsChecked = _services.Settings.Current.ToastsEnabled;
        Toggle(FocusModeRow).IsChecked = _services.Settings.Current.FocusModeEnabled;
        Toggle(StreamingModeRow).IsChecked = _services.Settings.Current.StreamingModeEnabled;
        Toggle(RememberWindowRow).IsChecked = _services.Settings.Current.RememberWindowLayout;
        Select(Combo(ThemeRow), _services.Settings.Current.Theme); Select(Combo(AccentRow), _services.Settings.Current.Accent);
        CustomColorBox("custom_accent").Text = _services.Settings.Current.CustomAccentColor;
        CustomColorBox("custom_text_primary").Text = _services.Settings.Current.CustomTextPrimaryColor;
        CustomColorBox("custom_text_secondary").Text = _services.Settings.Current.CustomTextSecondaryColor;
         Select(Combo(LanguageRow), _services.Settings.Current.Language); Select(Combo(DensityRow), _services.Settings.Current.Density); Select(Combo(NavigationModeRow), _services.Settings.Current.NavigationMode.ToString());
        Select(Combo(StartPageRow), _services.Settings.Current.StartPage); Select(BackgroundCombo(), _services.Settings.Current.BackgroundMode);
        Select(TaskbarIconModeComboBox, _services.Settings.Current.TaskbarIconMode); TaskbarCustomIconPathBox.Text = _services.Settings.Current.TaskbarCustomIconPath; UpdateTaskbarIconControls();
        BackgroundButton("choose_background").IsEnabled = IsFileBackgroundMode(_services.Settings.Current.BackgroundMode);
        BackgroundButton("clear_background").IsEnabled = !string.IsNullOrWhiteSpace(_services.Settings.Current.BackgroundPath);
        BackgroundOpacitySlider().Value = _services.Settings.Current.BackgroundOpacity;
        LoadRpcFields();
        _ready = true; BackgroundOpacityLabel().Text = $"{Math.Round(_services.Settings.Current.BackgroundOpacity * 100)}%"; UpdateRpcPreview(); ThemeService.Apply(_services.Settings.Current); _applyAppearance(); UpdateCustomColorSwatches(); LocalizationService.Apply(this, _services.Settings.Current.Language);
    }
    private static void Select(ComboBox combo, string tag)
    {
        combo.SelectedItem = combo.Items.OfType<ComboBoxItem>().FirstOrDefault(item => string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase)) ?? combo.Items[0];
    }
    private static CheckBox Toggle(SettingRow row) => row.ControlContent as CheckBox ?? throw new InvalidOperationException("Controle de configuração não inicializado.");
    private static ComboBox Combo(SettingRow row) => row.ControlContent as ComboBox ?? throw new InvalidOperationException("Controle visual não inicializado.");
    private static bool IsFileBackgroundMode(string? mode) => mode is not null && (mode.Equals("Image", StringComparison.OrdinalIgnoreCase) || mode.Equals("Animated", StringComparison.OrdinalIgnoreCase));
    private static bool IsAnimatedFile(string path) => Path.GetExtension(path).ToLowerInvariant() is ".gif" or ".mp4" or ".m4v" or ".wmv" or ".avi" or ".mov";
    private ComboBox BackgroundCombo() => (BackgroundRow.ControlContent as StackPanel)?.Children.OfType<ComboBox>().FirstOrDefault() ?? throw new InvalidOperationException("Controle de plano de fundo não inicializado.");
    private Button BackgroundButton(string tag) => (BackgroundRow.ControlContent as StackPanel)?.Children.OfType<Button>().FirstOrDefault(button => string.Equals(button.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("Controle de plano de fundo não inicializado.");
    private Slider BackgroundOpacitySlider() => (BackgroundRow.ControlContent as StackPanel)?.Children.OfType<Slider>().FirstOrDefault(slider => string.Equals(slider.Tag?.ToString(), "background_opacity", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("Controle de opacidade não inicializado.");
    private TextBlock BackgroundOpacityLabel() => (BackgroundRow.ControlContent as StackPanel)?.Children.OfType<TextBlock>().FirstOrDefault(label => string.Equals(label.Tag?.ToString(), "background_opacity_text", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("Indicador de opacidade não inicializado.");
    private TextBox CustomColorBox(string tag) => (CustomColorsRow.ControlContent as StackPanel)?.Children.OfType<DockPanel>().SelectMany(panel => panel.Children.OfType<TextBox>()).FirstOrDefault(box => string.Equals(box.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("Controle de cor não inicializado.");
    private Border CustomColorSwatch(string tag) => (CustomColorsRow.ControlContent as StackPanel)?.Children.OfType<DockPanel>().SelectMany(panel => panel.Children.OfType<Border>()).FirstOrDefault(border => string.Equals(border.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("Amostra de cor não inicializada.");

    private void LoadRpcFields()
    {
        var settings = _services.Settings.Current;
        _ready = false;
        RpcDetailsBox.Text = settings.DiscordRpcDetails;
        RpcStateBox.Text = settings.DiscordRpcState;
        Select(RpcActivityTypeCombo, settings.DiscordRpcActivityType);
        Select(RpcUpdateIntervalCombo, settings.DiscordRpcUpdateIntervalSeconds.ToString());
        RpcShowAccountToggle.IsChecked = settings.DiscordRpcShowAccount;
        RpcShowServerToggle.IsChecked = settings.DiscordRpcShowServer;
        RpcShowTimestampsToggle.IsChecked = settings.DiscordRpcShowTimestamps;
        RpcShowWhenRobloxClosedToggle.IsChecked = settings.DiscordRpcShowWhenRobloxClosed;
        Select(RpcLargeImageModeCombo, settings.DiscordRpcLargeImageMode);
        RpcLargeImageValueBox.Text = settings.DiscordRpcLargeImageValue;
        RpcLargeTextBox.Text = settings.DiscordRpcLargeText;
        Select(RpcSmallImageModeCombo, settings.DiscordRpcSmallImageMode);
        RpcSmallImageValueBox.Text = settings.DiscordRpcSmallImageValue;
        RpcSmallTextBox.Text = settings.DiscordRpcSmallText;
        RpcButton1LabelBox.Text = settings.DiscordRpcButton1Label;
        RpcButton1UrlBox.Text = settings.DiscordRpcButton1Url;
        RpcButton2LabelBox.Text = settings.DiscordRpcButton2Label;
        RpcButton2UrlBox.Text = settings.DiscordRpcButton2Url;
        _ready = true;
        UpdateRpcImageInputs();
        UpdateRpcPreview();
    }

    private void UpdateRpcImageInputs()
    {
        var largeMode = SelectedTag(RpcLargeImageModeCombo, "Game");
        var largeCustom = largeMode.Equals("Asset", StringComparison.OrdinalIgnoreCase) || largeMode.Equals("Url", StringComparison.OrdinalIgnoreCase);
        RpcLargeImageValuePanel.Visibility = largeCustom ? Visibility.Visible : Visibility.Collapsed;
        RpcLargeImageHelp.Text = largeMode.ToLowerInvariant() switch
        {
            "game" => "A logo do jogo atual será usada automaticamente.",
            "rikeoware" => "Usa a logo interna do Rikeoware.",
            "asset" => "Informe a chave do asset publicado no Developer Portal.",
            "url" => "Cole uma URL HTTPS de imagem acessível publicamente.",
            _ => "Escolha como a imagem principal será exibida."
        };

        var smallMode = SelectedTag(RpcSmallImageModeCombo, "AccountAvatar");
        var smallCustom = smallMode.Equals("Asset", StringComparison.OrdinalIgnoreCase) || smallMode.Equals("Url", StringComparison.OrdinalIgnoreCase);
        RpcSmallImageValuePanel.Visibility = smallCustom ? Visibility.Visible : Visibility.Collapsed;
        RpcSmallImageHelp.Text = smallMode.ToLowerInvariant() switch
        {
            "accountavatar" => "Usa o avatar da conta Roblox selecionada automaticamente.",
            "asset" => "Informe a chave do asset publicado no Developer Portal.",
            "url" => "Cole uma URL HTTPS de imagem acessível publicamente.",
            "none" => "O canto pequeno ficará sem imagem.",
            _ => "Escolha como o ícone pequeno será exibido."
        };
    }

    private void SyncRpcSettingsFromUi()
    {
        var settings = _services.Settings.Current;
        settings.DiscordRpcDetails = RpcDetailsBox.Text.Trim();
        settings.DiscordRpcState = RpcStateBox.Text.Trim();
        settings.DiscordRpcActivityType = SelectedTag(RpcActivityTypeCombo, "Playing");
        settings.DiscordRpcUpdateIntervalSeconds = int.TryParse(SelectedTag(RpcUpdateIntervalCombo, "4"), out var interval) ? Math.Clamp(interval, 2, 60) : 4;
        settings.DiscordRpcShowAccount = RpcShowAccountToggle.IsChecked == true;
        settings.DiscordRpcShowServer = RpcShowServerToggle.IsChecked == true;
        settings.DiscordRpcShowTimestamps = RpcShowTimestampsToggle.IsChecked == true;
        settings.DiscordRpcShowWhenRobloxClosed = RpcShowWhenRobloxClosedToggle.IsChecked == true;
        settings.DiscordRpcLargeImageMode = SelectedTag(RpcLargeImageModeCombo, "Game");
        settings.DiscordRpcLargeImageValue = RpcLargeImageValueBox.Text.Trim();
        settings.DiscordRpcLargeText = RpcLargeTextBox.Text.Trim();
        settings.DiscordRpcSmallImageMode = SelectedTag(RpcSmallImageModeCombo, "AccountAvatar");
        settings.DiscordRpcSmallImageValue = RpcSmallImageValueBox.Text.Trim();
        settings.DiscordRpcSmallText = RpcSmallTextBox.Text.Trim();
        settings.DiscordRpcButton1Label = RpcButton1LabelBox.Text.Trim();
        settings.DiscordRpcButton1Url = RpcButton1UrlBox.Text.Trim();
        settings.DiscordRpcButton2Label = RpcButton2LabelBox.Text.Trim();
        settings.DiscordRpcButton2Url = RpcButton2UrlBox.Text.Trim();
    }

    private void UpdateRpcPreview()
    {
        if (RpcPreviewDetails is null) return;
        var sample = new RobloxLogState("123456789", "987654321", "8405bebf-53bf-411c-93cb-232a142c3ec4", "127.0.0.1", "53640", DateTime.UtcNow);
        var settings = _services.Settings.Current;
        if (settings.StreamingModeEnabled)
        {
            RpcPreviewDetails.Text = "Rikeoware";
            RpcPreviewState.Text = "Jogando Roblox";
            RpcPreviewAssets.Text = "Dados ocultos no modo streaming";
            RpcPreviewTimestamp.Text = "Tempo oculto no modo streaming";
            RpcPreviewButton1.Visibility = Visibility.Collapsed;
            RpcPreviewButton2.Visibility = Visibility.Collapsed;
            return;
        }
        RpcPreviewDetails.Text = RenderRpc(settings.DiscordRpcDetails, "Fish an Anime RNG", sample, "Fish an Anime RNG", settings.DiscordRpcShowAccount, settings.DiscordRpcShowServer);
        RpcPreviewState.Text = RenderRpc(settings.DiscordRpcState, "Fish an Anime RNG", sample, "Rikeoware • Jogando agora", settings.DiscordRpcShowAccount, settings.DiscordRpcShowServer);
        RpcPreviewAssets.Text = $"Grande: {DescribeRpcImage(settings.DiscordRpcLargeImageMode, settings.DiscordRpcLargeImageValue, "logo do jogo")} · Pequena: {DescribeRpcImage(settings.DiscordRpcSmallImageMode, settings.DiscordRpcSmallImageValue, "avatar da conta")}";
        RpcPreviewTimestamp.Text = settings.DiscordRpcShowTimestamps ? "00:24 em sessão" : "Tempo da sessão oculto";
        RpcPreviewButton1.Content = string.IsNullOrWhiteSpace(settings.DiscordRpcButton1Label) ? "Entrar no jogo" : settings.DiscordRpcButton1Label;
        RpcPreviewButton2.Content = string.IsNullOrWhiteSpace(settings.DiscordRpcButton2Label) ? "Discord Rikeoware" : settings.DiscordRpcButton2Label;
        RpcPreviewButton1.Visibility = string.IsNullOrWhiteSpace(settings.DiscordRpcButton1Label) ? Visibility.Collapsed : Visibility.Visible;
        RpcPreviewButton2.Visibility = string.IsNullOrWhiteSpace(settings.DiscordRpcButton2Label) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static string RenderRpc(string? template, string gameName, RobloxLogState state, string fallback, bool showAccount, bool showServer) =>
        (string.IsNullOrWhiteSpace(template) ? fallback : template.Trim())
            .Replace("{game}", gameName, StringComparison.OrdinalIgnoreCase)
            .Replace("{placeId}", showServer ? state.PlaceId ?? string.Empty : string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{universeId}", showServer ? state.UniverseId ?? string.Empty : string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{jobId}", showServer ? state.JobId ?? string.Empty : string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{serverIp}", showServer ? state.ServerIp ?? string.Empty : string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{username}", showAccount ? "NoozyPlayer" : string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{displayName}", showAccount ? "Noozy Player" : string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{userId}", showAccount ? "123456789" : string.Empty, StringComparison.OrdinalIgnoreCase);

    private static string SelectedTag(ComboBox combo, string fallback) =>
        (combo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? fallback;

    private static string DescribeRpcImage(string? mode, string? value, string fallback) => mode?.ToLowerInvariant() switch
    {
        "game" => "logo do jogo atual",
        "rikeoware" => "logo do Rikeoware",
        "asset" => string.IsNullOrWhiteSpace(value) ? "asset não definido" : $"asset {value.Trim()}",
        "url" => string.IsNullOrWhiteSpace(value) ? "URL não definida" : "URL personalizada",
        "accountavatar" => "avatar da conta",
        "none" => "desativada",
        _ => fallback
    };
}
