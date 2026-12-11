using System;
using System.IO;
using Xunit;

namespace Rikeoware.Tests;

public sealed class PremiumUiVisualContractTests
{
    [Fact]
    public void ThemeDefinesSemanticControlSurfacesAndMotionTokens()
    {
        var colors = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "Resources", "Colors.xaml")));
        var theme = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "Services", "ThemeService.cs")));

        Assert.Contains("SecondaryControlBrush", colors);
        Assert.Contains("DangerControlBrush", colors);
        Assert.Contains("ControlHoverBrush", colors);
        Assert.Contains("ControlPressedBrush", colors);
        var accessibility = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "Views", "AccessibilityView.xaml.cs")));
        var settings = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "Views", "SettingsView.xaml.cs")));
        Assert.Contains("ReduceMotion", accessibility);
        Assert.Contains("StreamingModeEnabled", settings);
    }

    [Fact]
    public void GlobalStylesConsumeSemanticSurfacesAndAccessibleMotionTokens()
    {
        var styles = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "Resources", "Styles.xaml")));

        Assert.Contains("DynamicResource SecondaryControlBrush", styles);
        Assert.Contains("DynamicResource DangerControlBrush", styles);
        Assert.Contains("DynamicResource ControlHoverBrush", styles);
        Assert.Contains("DynamicResource ControlPressedBrush", styles);
        Assert.Contains("FocusVisualBrush", styles);
    }

    [Fact]
    public void SettingsExpandersKeepKeyboardFocusAndMotionFriendlyHeaderStates()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "Views", "SettingsView.xaml")));

        Assert.Contains("x:Name=\"HeaderChrome\"", xaml);
        Assert.Contains("x:Name=\"ArrowRotate\"", xaml);
        Assert.Contains("IsKeyboardFocusWithin", xaml);
        Assert.Contains("FocusVisualBrush", xaml);
        var code = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "Views", "SettingsView.xaml.cs")));
        Assert.Contains("SettingsAnimationsEnabled", code);
        Assert.Contains("ReduceMotion", code);
        Assert.Contains("Collapsed += SettingsSection_Collapsed", code);
        Assert.Contains("RotateTransform.AngleProperty", code);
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
