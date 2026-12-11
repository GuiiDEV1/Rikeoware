using System;
using System.IO;
using Xunit;

namespace Rikeoware.Tests;

public sealed class NavigationVisualContractTests
{
    [Fact]
    public void NavigationModeTogglesUseAVisibleBidirectionalGlyph()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml")));

        Assert.Contains("Text=\"↔\"", xaml);
    }

    [Fact]
    public void GlassNavigationStyleIncludesASeparateHoverHighlight()
    {
        var styles = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "Resources", "Styles.xaml")));

        Assert.Contains("x:Name=\"HoverHighlight\"", styles);
        Assert.Contains("GlassHighlightBrush", styles);
    }

    [Fact]
    public void TopNavigationUsesCenteredLayeredGlassLayout()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml")));

        Assert.Contains("x:Name=\"DockNavigationHost\"", xaml);
        Assert.Contains("x:Name=\"DockNavigationPill\"", xaml);
        Assert.Contains("HorizontalAlignment=\"Center\"", xaml);
    }

    [Fact]
    public void MoreMenuUsesTheGlassContextMenuStyle()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml")));

        Assert.Contains("x:Name=\"DockNavigationItems\"", xaml);
        Assert.Contains("MacDockButtonStyle", xaml);
        Assert.Contains("x:Name=\"DockNavPresetsButton\"", xaml);
        Assert.Contains("x:Name=\"DockNavTweaksButton\"", xaml);
        Assert.Contains("x:Name=\"DockNavIntegrationsButton\"", xaml);
        Assert.Contains("x:Name=\"DockNavLogsButton\"", xaml);
        Assert.Contains("x:Name=\"DockNavSettingsButton\"", xaml);
        Assert.Contains("x:Name=\"DockNavAccessibilityButton\"", xaml);
    }

    [Fact]
    public void MoreMenuIsAnchoredToItsTriggerButton()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml")));

        Assert.Contains("x:Name=\"DockNavigationModeToggleButton\"", xaml);
    }

    [Fact]
    public void WallpaperGlassUsesModerateTransparency()
    {
        var themeService = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "Services", "ThemeService.cs")));

        Assert.Contains("wallpaperActive ? \"B020242D\"", themeService);
        Assert.Contains("wallpaperActive ? \"8820242D\"", themeService);
        Assert.Contains("wallpaperActive ? \"A51E2024\"", themeService);
        Assert.Contains("wallpaperActive ? \"A8282B30\"", themeService);
    }

    [Fact]
    public void DashboardPolishIncludesSemanticStatusColorsAndQuickActionIcons()
    {
        var statusCard = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "Controls", "StatusCard.xaml")));
        var dashboard = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "Views", "DashboardView.xaml")));

        Assert.Contains("StatusBrush", statusCard);
        Assert.Contains("x:Name=\"AutoTuneActionText\"", dashboard);
        Assert.Contains("x:Name=\"ApplyFlagsActionText\"", dashboard);
        Assert.Contains("x:Name=\"SaveActionText\"", dashboard);
        Assert.Contains("x:Name=\"KillSwitchActionText\"", dashboard);
        Assert.Contains("FontFamily=\"Segoe Fluent Icons, Segoe MDL2 Assets\"", dashboard);
    }

    [Fact]
    public void TopNavigationHasAQuietHoverGlowAndAccentFocus()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml")));
        var styles = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "Resources", "Styles.xaml")));

        Assert.Contains("x:Name=\"DockNavigationHoverGlow\"", xaml);
        Assert.Contains("MouseEnter=\"DockNavigationPill_MouseEnter\"", xaml);
        Assert.Contains("MouseLeave=\"DockNavigationPill_MouseLeave\"", xaml);
        Assert.Contains("Value=\"{DynamicResource AccentBrush}\"", styles);
    }

    [Fact]
    public void DefaultButtonsRenderStructuredContentInsteadOfTreatingItAsText()
    {
        var styles = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "Resources", "Styles.xaml")));

        Assert.Contains("<ContentPresenter", styles);
        Assert.DoesNotContain("<TextBlock Text=\"{TemplateBinding Content}\"", styles);
    }

    [Fact]
    public void MainWindowDoesNotReserveSpaceForTheLegacyBottomStatusBar()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml")));

        Assert.DoesNotContain("Height=\"26\"", xaml);
        Assert.DoesNotContain("x:Name=\"StatusText\"", xaml);
        Assert.DoesNotContain("Rikeoware WPF • .NET 8", xaml);
    }

    [Fact]
    public void CollapsedSidebarHidesModeSwitchSoExpandButtonStaysAccessible()
    {
        var code = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml.cs")));

        Assert.Contains("SidebarModeToggleButton.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;", code);
    }

    [Fact]
    public void FeedbackToastUsesAccessibilityAwareTextSizingAndDisplayFormatting()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml")));

        Assert.Contains("x:Name=\"FeedbackToastTitle\" Text=\"Tudo certo\" FontSize=\"{DynamicResource SettingTitleFontSize}\"", xaml);
        Assert.Contains("x:Name=\"FeedbackToastMessage\" Text=\"A operação foi concluída.\" FontSize=\"{DynamicResource DefaultFontSize}\"", xaml);
        Assert.Contains("TextOptions.TextFormattingMode=\"Display\"", xaml);
    }

    [Fact]
    public void SettingsSectionsStartCollapsedByDefault()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "Views", "SettingsView.xaml")));

        Assert.DoesNotContain("IsExpanded=\"True\"", xaml);
        Assert.Equal(5, xaml.Split("IsExpanded=\"False\"", StringSplitOptions.None).Length - 1);
    }

    [Fact]
    public void MoreMenuKeepsPortugueseSourceHeadersForLocalization()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml")));

        Assert.Contains("Text=\"CONFIGURAR\"", xaml);
        Assert.Contains("Text=\"FERRAMENTAS\"", xaml);
        Assert.Contains("Text=\"SISTEMA\"", xaml);
        Assert.DoesNotContain("Text=\"CONFIGURE\"", xaml);
    }

    private static string FindProjectFile(string relativePath)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, relativePath);
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }

        throw new FileNotFoundException($"Could not locate project file: {relativePath}");
    }
}
