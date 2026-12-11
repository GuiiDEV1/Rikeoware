using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Rikeoware.Controls;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class AccessibilityView : UserControl
{
    private ComboBox UiScaleCombo => Combo(UiScaleRow);
    private ComboBox TextScaleCombo => Combo(TextScaleRow);
    private ComboBox WindowPresetCombo => Combo(WindowPresetRow);
    private ComboBox ColorFilterCombo => Combo(ColorFilterRow);
    private ComboBox AnimationStyleCombo => Combo(AnimationStyleRow);
    private CheckBox AutoResizeCheck => Toggle(AutoResizeRow);
    private CheckBox HighContrastCheck => Toggle(HighContrastRow);
    private CheckBox FocusIndicatorCheck => Toggle(FocusIndicatorRow);
    private CheckBox ReduceMotionCheck => Toggle(ReduceMotionRow);
    private CheckBox AccessibleTooltipsCheck => Toggle(AccessibleTooltipsRow);
    private CheckBox ScreenReaderCheck => Toggle(ScreenReaderRow);

    private static ComboBox Combo(SettingRow row) =>
        row.ControlContent as ComboBox ?? throw new InvalidOperationException("Controle ComboBox não inicializado.");

    private static CheckBox Toggle(SettingRow row) =>
        row.ControlContent as CheckBox ?? throw new InvalidOperationException("Controle CheckBox não inicializado.");

    private readonly AppServices _services;
    private readonly Action<string> _setStatus;
    private readonly Action _applyVisualPreferences;
    private readonly Action<int, bool>? _applyUiScale;
    private readonly Action<string>? _applyWindowPreset;
    private readonly Action? _centerWindow;
    private readonly Action? _resetWindowDimensions;
    private bool _initializing = true;

    public AccessibilityView(
        AppServices services,
        Action<string> setStatus,
        Action applyVisualPreferences,
        Action<int, bool>? applyUiScale = null,
        Action<string>? applyWindowPreset = null,
        Action? centerWindow = null,
        Action? resetWindowDimensions = null)
    {
        _services = services;
        _setStatus = setStatus;
        _applyVisualPreferences = applyVisualPreferences;
        _applyUiScale = applyUiScale;
        _applyWindowPreset = applyWindowPreset;
        _centerWindow = centerWindow;
        _resetWindowDimensions = resetWindowDimensions;

        InitializeComponent();
        Loaded += AccessibilityView_Loaded;
    }

    public void RefreshSettings()
    {
        _initializing = true;
        LoadCurrentSettings();
        _initializing = false;
    }

    private void AccessibilityView_Loaded(object sender, RoutedEventArgs e)
    {
        RefreshSettings();
    }

    private void LoadCurrentSettings()
    {
        var settings = _services.Settings.Current;

        SelectCombo(UiScaleCombo, settings.UiScalePercent.ToString());
        SelectCombo(TextScaleCombo, settings.TextScalePercent.ToString());
        SelectCombo(WindowPresetCombo, settings.WindowScalePreset);
        SelectCombo(ColorFilterCombo, settings.ColorFilterMode);
        SelectCombo(AnimationStyleCombo, settings.UiAnimationStyle);

        AutoResizeCheck.IsChecked = settings.AutoAdjustWindowSizeOnZoom;
        HighContrastCheck.IsChecked = settings.HighContrastMode;
        FocusIndicatorCheck.IsChecked = settings.EnhancedFocusIndicator;
        ReduceMotionCheck.IsChecked = settings.ReduceMotion;
        AccessibleTooltipsCheck.IsChecked = settings.AccessibleTooltips;
        ScreenReaderCheck.IsChecked = settings.ScreenReaderAnnouncements;
    }

    private void UiScaleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        if (UiScaleCombo.SelectedItem is ComboBoxItem item &&
            int.TryParse(item.Tag?.ToString(), out var percent))
        {
            _services.Settings.Current.UiScalePercent = Math.Clamp(percent, 80, 200);
            _applyUiScale?.Invoke(percent, _services.Settings.Current.AutoAdjustWindowSizeOnZoom);
            _applyVisualPreferences();
            _services.Settings.Save();
        }
    }

    private void TextScaleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        if (TextScaleCombo.SelectedItem is ComboBoxItem item &&
            int.TryParse(item.Tag?.ToString(), out var percent))
        {
            _services.Settings.Current.TextScalePercent = Math.Clamp(percent, 100, 150);
            _applyVisualPreferences();
            _services.Settings.Save();
        }
    }

    private void WindowPresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        if (WindowPresetCombo.SelectedItem is ComboBoxItem item && item.Tag is string preset)
        {
            _services.Settings.Current.WindowScalePreset = preset;
            _applyWindowPreset?.Invoke(preset);
            _services.Settings.Save();
        }
    }

    private void HighContrastChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _services.Settings.Current.HighContrastMode = HighContrastCheck.IsChecked == true;
        _applyVisualPreferences();
        _services.Settings.Save();
    }

    private void ColorFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        if (ColorFilterCombo.SelectedItem is ComboBoxItem item && item.Tag is string filter)
        {
            _services.Settings.Current.ColorFilterMode = filter;
            _applyVisualPreferences();
            _services.Settings.Save();
        }
    }

    private void ReduceMotionChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        var reduce = ReduceMotionCheck.IsChecked == true;
        _services.Settings.Current.ReduceMotion = reduce;
        if (reduce)
        {
            _services.Settings.Current.UiAnimationStyle = "Off";
            SelectCombo(AnimationStyleCombo, "Off");
        }
        else if (_services.Settings.Current.UiAnimationStyle.Equals("Off", StringComparison.OrdinalIgnoreCase))
        {
            _services.Settings.Current.UiAnimationStyle = "Smooth";
            SelectCombo(AnimationStyleCombo, "Smooth");
        }
        _applyVisualPreferences();
        _services.Settings.Save();
    }

    private void AnimationStyleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        if (AnimationStyleCombo.SelectedItem is ComboBoxItem item && item.Tag is string style)
        {
            _services.Settings.Current.UiAnimationStyle = style;
            var isOff = style.Equals("Off", StringComparison.OrdinalIgnoreCase);
            _services.Settings.Current.ReduceMotion = isOff;
            ReduceMotionCheck.IsChecked = isOff;
            _applyVisualPreferences();
            _services.Settings.Save();
        }
    }

    private void OptionChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _services.Settings.Current.AutoAdjustWindowSizeOnZoom = AutoResizeCheck.IsChecked == true;
        _services.Settings.Current.EnhancedFocusIndicator = FocusIndicatorCheck.IsChecked == true;
        _services.Settings.Current.AccessibleTooltips = AccessibleTooltipsCheck.IsChecked == true;
        _services.Settings.Current.ScreenReaderAnnouncements = ScreenReaderCheck.IsChecked == true;
        _applyVisualPreferences();
        _services.Settings.Save();
    }

    private void ApplyWindowPreset_Click(object sender, RoutedEventArgs e)
    {
        var preset = (WindowPresetCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Default";
        _applyWindowPreset?.Invoke(preset);
    }

    private void CenterWindow_Click(object sender, RoutedEventArgs e)
    {
        _centerWindow?.Invoke();
    }

    private void ResetWindowDimensions_Click(object sender, RoutedEventArgs e)
    {
        SelectCombo(WindowPresetCombo, "Default");
        _resetWindowDimensions?.Invoke();
    }

    private void SaveAccessibility_Click(object sender, RoutedEventArgs e)
    {
        _services.Settings.Save();
        _setStatus(LocalizationService.Text("Preferências de acessibilidade salvas com sucesso!", _services.Settings.Current.Language));
    }

    private void ResetAccessibility_Click(object sender, RoutedEventArgs e)
    {
        _initializing = true;
        var settings = _services.Settings.Current;
        settings.UiScalePercent = 100;
        settings.TextScalePercent = 100;
        settings.WindowScalePreset = "Default";
        settings.AutoAdjustWindowSizeOnZoom = true;
        settings.HighContrastMode = false;
        settings.ColorFilterMode = "None";
        settings.EnhancedFocusIndicator = true;
        settings.AccessibleTooltips = true;
        settings.ScreenReaderAnnouncements = true;
        settings.ReduceMotion = false;
        settings.UiAnimationStyle = "Smooth";

        LoadCurrentSettings();
        _initializing = false;

        _applyUiScale?.Invoke(100, true);
        _applyVisualPreferences();
        _services.Settings.Save();
        _setStatus(LocalizationService.Text("Padrões de acessibilidade restaurados.", _services.Settings.Current.Language));
    }

    private static void SelectCombo(ComboBox combo, string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return;
        ComboBoxItem? exact = null;
        ComboBoxItem? closest = null;
        int closestDiff = int.MaxValue;
        bool isNumeric = int.TryParse(tag, out var tagNum);

        foreach (var item in combo.Items.OfType<ComboBoxItem>())
        {
            var itemTag = item.Tag?.ToString();
            if (string.Equals(itemTag, tag, StringComparison.OrdinalIgnoreCase))
            {
                exact = item;
                break;
            }
            if (isNumeric && int.TryParse(itemTag, out var itemNum))
            {
                var diff = Math.Abs(itemNum - tagNum);
                if (diff < closestDiff)
                {
                    closestDiff = diff;
                    closest = item;
                }
            }
        }
        combo.SelectedItem = exact ?? closest;
    }
}
