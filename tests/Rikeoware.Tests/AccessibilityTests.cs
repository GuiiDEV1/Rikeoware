using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class AccessibilityTests
{
    [Fact]
    public void AppSettingsDefaultsHaveAccessibilityFeaturesConfigured()
    {
        var settings = new AppSettings();

        Assert.Equal(100, settings.UiScalePercent);
        Assert.Equal(100, settings.TextScalePercent);
        Assert.Equal("Default", settings.WindowScalePreset);
        Assert.True(settings.AutoAdjustWindowSizeOnZoom);
        Assert.False(settings.HighContrastMode);
        Assert.Equal("None", settings.ColorFilterMode);
        Assert.True(settings.EnhancedFocusIndicator);
        Assert.True(settings.AccessibleTooltips);
        Assert.True(settings.ScreenReaderAnnouncements);
    }

    [Theory]
    [InlineData(0, 80)]
    [InlineData(50, 80)]
    [InlineData(100, 100)]
    [InlineData(125, 125)]
    [InlineData(175, 175)]
    [InlineData(200, 200)]
    [InlineData(300, 200)]
    public void SettingsServiceNormalizesUiScalePercent(int input, int expected)
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var service = new SettingsService(json, log);

        service.Current.UiScalePercent = input;
        service.Normalize();

        Assert.Equal(expected, service.Current.UiScalePercent);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(80, 100)]
    [InlineData(100, 100)]
    [InlineData(120, 120)]
    [InlineData(150, 150)]
    [InlineData(200, 150)]
    public void SettingsServiceNormalizesTextScalePercent(int input, int expected)
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var service = new SettingsService(json, log);

        service.Current.TextScalePercent = input;
        service.Normalize();

        Assert.Equal(expected, service.Current.TextScalePercent);
    }

    [Theory]
    [InlineData("Default", "Default")]
    [InlineData("Medium", "Medium")]
    [InlineData("Large", "Large")]
    [InlineData("Wide", "Wide")]
    [InlineData("Full", "Full")]
    [InlineData("invalid", "Default")]
    [InlineData("", "Default")]
    [InlineData(null, "Default")]
    public void SettingsServiceNormalizesWindowScalePreset(string? input, string expected)
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var service = new SettingsService(json, log);

        service.Current.WindowScalePreset = input!;
        service.Normalize();

        Assert.Equal(expected, service.Current.WindowScalePreset);
    }

    [Theory]
    [InlineData("None", "None")]
    [InlineData("Protanopia", "Protanopia")]
    [InlineData("Deuteranopia", "Deuteranopia")]
    [InlineData("Tritanopia", "Tritanopia")]
    [InlineData("Grayscale", "Grayscale")]
    [InlineData("unknown_filter", "None")]
    [InlineData("", "None")]
    [InlineData(null, "None")]
    public void SettingsServiceNormalizesColorFilterMode(string? input, string expected)
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var service = new SettingsService(json, log);

        service.Current.ColorFilterMode = input!;
        service.Normalize();

        Assert.Equal(expected, service.Current.ColorFilterMode);
    }

    [Fact]
    public void SettingsServiceNormalizesAccessibilityStartPage()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var service = new SettingsService(json, log);

        service.Current.StartPage = "accessibility";
        service.Normalize();

        Assert.Equal("accessibility", service.Current.StartPage);
    }

    [Fact]
    public void SettingsServiceRoundTripsAccessibilitySettings()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var tempFile = Path.Combine(Path.GetTempPath(), $"noozy_test_acc_{Guid.NewGuid():N}.json");

        try
        {
            var service1 = new SettingsService(json, log, tempFile);
            service1.Current.UiScalePercent = 125;
            service1.Current.TextScalePercent = 120;
            service1.Current.WindowScalePreset = "Large";
            service1.Current.AutoAdjustWindowSizeOnZoom = false;
            service1.Current.HighContrastMode = true;
            service1.Current.ColorFilterMode = "Deuteranopia";
            service1.Current.EnhancedFocusIndicator = false;
            service1.Current.AccessibleTooltips = false;
            service1.Current.ScreenReaderAnnouncements = false;
            service1.Current.StartPage = "accessibility";
            service1.Save();

            var service2 = new SettingsService(json, log, tempFile);
            service2.Load();

            Assert.Equal(125, service2.Current.UiScalePercent);
            Assert.Equal(120, service2.Current.TextScalePercent);
            Assert.Equal("Large", service2.Current.WindowScalePreset);
            Assert.False(service2.Current.AutoAdjustWindowSizeOnZoom);
            Assert.True(service2.Current.HighContrastMode);
            Assert.Equal("Deuteranopia", service2.Current.ColorFilterMode);
            Assert.False(service2.Current.EnhancedFocusIndicator);
            Assert.False(service2.Current.AccessibleTooltips);
            Assert.False(service2.Current.ScreenReaderAnnouncements);
            Assert.Equal("accessibility", service2.Current.StartPage);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void SettingsServiceLoadsLegacyJsonWithoutAccessibilityFields()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var tempFile = Path.Combine(Path.GetTempPath(), $"noozy_test_legacy_acc_{Guid.NewGuid():N}.json");

        try
        {
            File.WriteAllText(tempFile, "{\"theme\": \"Dark\", \"accent\": \"Indigo\", \"auto_apply\": true}");
            var service = new SettingsService(json, log, tempFile);
            service.Load();

            Assert.Equal(100, service.Current.UiScalePercent);
            Assert.Equal(100, service.Current.TextScalePercent);
            Assert.Equal("Default", service.Current.WindowScalePreset);
            Assert.True(service.Current.AutoAdjustWindowSizeOnZoom);
            Assert.False(service.Current.HighContrastMode);
            Assert.Equal("None", service.Current.ColorFilterMode);
            Assert.True(service.Current.EnhancedFocusIndicator);
            Assert.True(service.Current.AccessibleTooltips);
            Assert.True(service.Current.ScreenReaderAnnouncements);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void ShareableSettingsIncludesAccessibilityPreferences()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var service = new SettingsService(json, log);

        service.Current.UiScalePercent = 150;
        service.Current.TextScalePercent = 130;
        service.Current.WindowScalePreset = "Wide";
        service.Current.AutoAdjustWindowSizeOnZoom = false;
        service.Current.HighContrastMode = true;
        service.Current.ColorFilterMode = "Tritanopia";
        service.Current.EnhancedFocusIndicator = false;
        service.Current.AccessibleTooltips = false;
        service.Current.ScreenReaderAnnouncements = false;

        var shareable = service.CreateShareableSettings();

        Assert.Equal(150, shareable.UiScalePercent);
        Assert.Equal(130, shareable.TextScalePercent);
        Assert.Equal("Wide", shareable.WindowScalePreset);
        Assert.False(shareable.AutoAdjustWindowSizeOnZoom);
        Assert.True(shareable.HighContrastMode);
        Assert.Equal("Tritanopia", shareable.ColorFilterMode);
        Assert.False(shareable.EnhancedFocusIndicator);
        Assert.False(shareable.AccessibleTooltips);
        Assert.False(shareable.ScreenReaderAnnouncements);
    }

    [Fact]
    public void ThemeServiceAppliesHighContrastBrushes()
    {
        var settings = new AppSettings
        {
            Theme = "Dark",
            HighContrastMode = true
        };

        var dict = new ResourceDictionary();
        ThemeService.Apply(settings, dict);

        var bg = dict["AppBackgroundBrush"] as SolidColorBrush;
        Assert.NotNull(bg);
        Assert.Equal(Color.FromArgb(0xFF, 0, 0, 0), bg.Color);

        var border = dict["BorderBrush"] as SolidColorBrush;
        Assert.NotNull(border);
        Assert.Equal(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), border.Color);

        var text = dict["TextPrimaryBrush"] as SolidColorBrush;
        Assert.NotNull(text);
        Assert.Equal(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), text.Color);
    }

    [Theory]
    [InlineData("Protanopia", 0x3A, 0x86, 0xFF)]
    [InlineData("Deuteranopia", 0x43, 0x61, 0xEE)]
    [InlineData("Tritanopia", 0x06, 0xD6, 0xA0)]
    public void ThemeServiceAppliesColorFilterAccents(string filterMode, byte r, byte g, byte b)
    {
        var settings = new AppSettings
        {
            Theme = "Dark",
            HighContrastMode = false,
            ColorFilterMode = filterMode
        };

        var dict = new ResourceDictionary();
        ThemeService.Apply(settings, dict);

        var accent = dict["AccentBrush"] as SolidColorBrush;
        Assert.NotNull(accent);
        Assert.Equal(Color.FromArgb(0xFF, r, g, b), accent.Color);
    }

    [Fact]
    public void ThemeServiceScalesDynamicFontSizes()
    {
        var settings = new AppSettings
        {
            TextScalePercent = 125
        };

        var dict = new ResourceDictionary();
        ThemeService.Apply(settings, dict);

        Assert.Equal(15.0, (double)dict["DefaultFontSize"]);
        Assert.Equal(26.2, (double)dict["PageTitleFontSize"]);
        Assert.Equal(16.2, (double)dict["PageSubtitleFontSize"]);
    }

    [Theory]
    [InlineData("en-US", "Acessibilidade", "Accessibility")]
    [InlineData("es-ES", "Acessibilidade", "Accesibilidad")]
    [InlineData("en-US", "Recursos de acessibilidade", "Accessibility features")]
    [InlineData("es-ES", "Recursos de acessibilidade", "Funciones de accesibilidad")]
    [InlineData("en-US", "Modo Alto Contraste", "High Contrast Mode")]
    [InlineData("es-ES", "Modo Alto Contraste", "Modo Alto Contraste")]
    [InlineData("en-US", "ZOOM E ESCALA DA INTERFACE", "UI ZOOM AND SCALING")]
    [InlineData("es-ES", "ZOOM E ESCALA DA INTERFACE", "ZOOM Y ESCALA DE LA INTERFAZ")]
    [InlineData("en-US", "DIMENSÕES DA JANELA", "WINDOW DIMENSIONS")]
    [InlineData("es-ES", "DIMENSÕES DA JANELA", "DIMENSIONES DE LA VENTANA")]
    public void LocalizationServiceTranslatesAccessibilityKeys(string lang, string key, string expected)
    {
        var result = LocalizationService.Text(key, lang);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("Default", 1200, 760)]
    [InlineData("Medium", 1360, 840)]
    [InlineData("Large", 1500, 920)]
    [InlineData("Wide", 1680, 1000)]
    [InlineData("Full", 1920, 1080)]
    [InlineData("Unknown", 1200, 760)]
    [InlineData(null, 1200, 760)]
    public void MainWindowProvidesAccuratePresetDimensions(string? preset, double expectedW, double expectedH)
    {
        var (w, h) = MainWindow.GetBaseDimensionsForPreset(preset);
        Assert.Equal(expectedW, w);
        Assert.Equal(expectedH, h);
    }

    [Theory]
    [InlineData("dashboard", 0)]
    [InlineData("fastflags", 1)]
    [InlineData("presets", 2)]
    [InlineData("integrations", 3)]
    [InlineData("servers", 4)]
    [InlineData("versions", 5)]
    [InlineData("accounts", 6)]
    [InlineData("tweaks", 7)]
    [InlineData("logs", 8)]
    [InlineData("noozy-ai", 9)]
    [InlineData("settings", 10)]
    [InlineData("accessibility", 11)]
    [InlineData("unknown", -1)]
    public void MainWindowMaintainsCorrectNavigationOrder(string page, int expectedIndex)
    {
        var index = MainWindow.PageOrder(page);
        Assert.Equal(expectedIndex, index);
    }

    [Theory]
    [InlineData("servers", "servers")]
    [InlineData("versions", "versions")]
    [InlineData("accounts", "accounts")]
    [InlineData("accessibility", "accessibility")]
    [InlineData("settings", "settings")]
    [InlineData("invalid_page", "dashboard")]
    public void SettingsServiceNormalizesAdditionalPages(string input, string expected)
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var service = new SettingsService(json, log);

        service.Current.StartPage = input;
        service.Normalize();

        Assert.Equal(expected, service.Current.StartPage);
    }

    [Theory]
    [InlineData(true, 250, 20000)]
    [InlineData(false, 500, 5000)]
    public void ThemeServiceConfiguresAccessibleTooltips(bool accessible, int expectedDelay, int expectedDuration)
    {
        var settings = new AppSettings
        {
            AccessibleTooltips = accessible
        };

        var dict = new ResourceDictionary();
        ThemeService.Apply(settings, dict);

        Assert.Equal(expectedDelay, (int)dict["ToolTipInitialShowDelay"]);
        Assert.Equal(expectedDuration, (int)dict["ToolTipShowDuration"]);
    }

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    public void ThemeServiceConfiguresEnhancedFocusIndicator(bool enhanced, double expectedThickness)
    {
        var settings = new AppSettings
        {
            EnhancedFocusIndicator = enhanced
        };

        var dict = new ResourceDictionary();
        ThemeService.Apply(settings, dict);

        var thickness = (Thickness)dict["FocusVisualThickness"];
        Assert.Equal(expectedThickness, thickness.Left);
        Assert.NotNull(dict["FocusVisualBrush"]);
    }
}