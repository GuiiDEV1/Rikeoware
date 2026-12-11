using System;
using System.IO;
using Xunit;

namespace Rikeoware.Tests;

public sealed class StatusIndicatorVisualContractTests
{
    [Fact]
    public void DashboardWorkspaceBadgeDoesNotRenderAStatusDot()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "Views", "DashboardView.xaml")));

        Assert.DoesNotContain("Fill=\"{StaticResource SuccessBrush}\" Margin=\"0,0,7,0\"", xaml);
        Assert.Contains("Text=\"LOCAL WORKSPACE\"", xaml);
    }

    [Fact]
    public void StatusCardsKeepTheirLabelsWithoutDecorativeTitleDots()
    {
        var xaml = File.ReadAllText(FindProjectFile(Path.Combine("src", "Rikeoware", "Controls", "StatusCard.xaml")));

        Assert.DoesNotContain("<Ellipse Width=\"6\" Height=\"6\" Fill=\"{Binding StatusBrush, ElementName=Root}\"", xaml);
        Assert.Contains("Text=\"{Binding Title, ElementName=Root}\"", xaml);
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
