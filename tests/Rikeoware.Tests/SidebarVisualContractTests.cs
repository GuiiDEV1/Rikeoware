using System;
using System.IO;
using Rikeoware.Models;
using Xunit;

namespace Rikeoware.Tests;

public sealed class SidebarVisualContractTests
{
    [Fact]
    public void SidebarUsesLayeredGlassSurfacesWithoutChangingItsShellTargets()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml")));

        Assert.Contains("x:Name=\"SidebarHost\" Background=\"{DynamicResource GlassSurfaceBrush}\"", xaml);
        Assert.Contains("BorderBrush=\"{DynamicResource GlassBorderBrush}\"", xaml);
        Assert.Contains("x:Name=\"SidebarBrandCard\"", xaml);
        Assert.Contains("x:Name=\"SidebarStatusPanel\" Background=\"{DynamicResource GlassMenuSurfaceBrush}\"", xaml);
        Assert.Contains("Tag=\"dashboard\"", xaml);
        Assert.Contains("Tag=\"settings\"", xaml);
        Assert.Contains("Tag=\"accessibility\"", xaml);
    }

    [Fact]
    public void SidebarNavigationKeepsKeyboardFocusAndSemanticSelectionStates()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml")));

        Assert.Contains("GlassHighlightBrush", xaml);
        Assert.Contains("GlassSelectedBrush", xaml);
        Assert.Contains("IsKeyboardFocusWithin", xaml);
        Assert.Contains("FocusVisualBrush", xaml);
        Assert.Contains("AutomationProperties.Name=\"Configurações\"", xaml);
    }

    [Fact]
    public void CollapsedSidebarCompactsTheBrandCardWithoutHidingItsExpandControl()
    {
        var code = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml.cs")));

        Assert.Contains("SidebarHeader.Margin = expanded ? new Thickness(6, 2, 6, 8) : new Thickness(0);", code);
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml")));
        Assert.Contains("x:Name=\"SidebarToggleButton\"", xaml);
    }

    [Fact]
    public void SidebarBrandCardUsesCompactSpacingAndExposesAppearanceToggle()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml")));

        Assert.Contains("x:Name=\"SidebarBrandCard\"", xaml);
        Assert.Contains("Padding=\"2\"", xaml);
        Assert.Contains("x:Name=\"SidebarSurfaceModeToggleButton\"", xaml);
        Assert.Contains("Click=\"SidebarSurfaceModeToggle_Click\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"Alternar aparência da sidebar\"", xaml);
        var code = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml.cs")));
        Assert.Contains("SidebarSurfaceMode == SidebarSurfaceMode.Glass", code);
    }

    [Fact]
    public void SidebarBrandCardShowsOnlyTheLogoAndControls()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml")));

        Assert.DoesNotContain("Text=\"RIKEOWARE\"", xaml);
        Assert.DoesNotContain("Text=\"ROBLOX PERFORMANCE SUITE\"", xaml);
        Assert.Contains("x:Name=\"SidebarSurfaceModeToggleButton\"", xaml);
        Assert.Contains("x:Name=\"SidebarModeToggleButton\"", xaml);
        Assert.Contains("x:Name=\"SidebarToggleButton\"", xaml);
    }

    [Fact]
    public void SidebarLogoIsTransparentAndVerticallyCenteredWithTheControls()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "MainWindow.xaml")));

        Assert.Contains("Background=\"Transparent\" BorderBrush=\"Transparent\" BorderThickness=\"0\"", xaml);
        Assert.Contains("VerticalAlignment=\"Center\" Margin=\"0,0,8,0\"", xaml);
        Assert.Contains("<Image Source=\"/Assets/rikeoware-rpc.png\" Stretch=\"Uniform\" Margin=\"0\">", xaml);
        Assert.Contains("<TranslateTransform Y=\"2\"/>", xaml);
    }

    [Fact]
    public void SidebarSurfaceModeDefaultsToGlass()
    {
        var settings = new AppSettings();

        Assert.Equal(SidebarSurfaceMode.Glass, settings.SidebarSurfaceMode);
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
