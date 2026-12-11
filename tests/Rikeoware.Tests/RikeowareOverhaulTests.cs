using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class RikeowareOverhaulTests
{
    [Fact]
    public void AppSettingsDefaultsEnableAutoUpdateAndPreserveLiteModeOptIn()
    {
        var settings = new AppSettings();
        Assert.True(settings.AutoUpdateRobloxOnStartup);
        Assert.True(settings.AutoCleanupOldRobloxVersions);
        Assert.True(settings.SuspendWebUiOnPlay);
        Assert.False(settings.LowEndModeEnabled);
        Assert.False(settings.UseLegacyWpfUi);
    }

    [Fact]
    public void MemoryServiceExposesLockedFlagsCountSafelyWhenDetached()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);
        Assert.Equal(0, memory.LockedFlagsCount);
    }

    [Fact]
    public async Task UiBridgeServiceHandlesBootstrapSettingsAndFlagsRoundTrip()
    {
        using var services = new AppServices();
        var emitted = string.Empty;
        using var bridge = new UiBridgeService(
            services,
            json =>
            {
                emitted = json;
                return Task.CompletedTask;
            },
            _ => { });

        await bridge.HandleMessageAsync("""{"id":"1","action":"settings.get","payload":{}}""");
        using var respDoc = JsonDocument.Parse(emitted);
        Assert.True(respDoc.RootElement.GetProperty("ok").GetBoolean());
        Assert.True(respDoc.RootElement.GetProperty("data").TryGetProperty("lowEndModeEnabled", out _));

        await bridge.HandleMessageAsync("""{"id":"2","action":"app.bootstrap","payload":{}}""");
        using var bootDoc = JsonDocument.Parse(emitted);
        Assert.True(bootDoc.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal("Rikeoware", bootDoc.RootElement.GetProperty("data").GetProperty("appName").GetString());
    }

    [Fact]
    public void WebUiBundleContainsRequiredFilesAllPagesAndLiteModeStyles()
    {
        var webRoot = Path.Combine(AppContext.BaseDirectory, "WebUi");
        Assert.True(Directory.Exists(webRoot), $"WebUi directory missing at {webRoot}");
        Assert.True(File.Exists(Path.Combine(webRoot, "index.html")));
        Assert.True(File.Exists(Path.Combine(webRoot, "styles.css")));
        Assert.True(File.Exists(Path.Combine(webRoot, "app.js")));
        Assert.True(File.Exists(Path.Combine(webRoot, "rikeoware-logo.png")));

        var html = File.ReadAllText(Path.Combine(webRoot, "index.html"));
        foreach (var pageId in new[]
        {
            "page-dashboard", "page-accounts", "page-servers", "page-fastflags",
            "page-presets", "page-tweaks", "page-versions", "page-integrations",
            "page-logs", "page-noozy-ai", "page-settings", "page-accessibility"
        })
        {
            Assert.Contains($"id=\"{pageId}\"", html);
        }
        Assert.Contains("id=\"compatStrip\"", html);
        Assert.Contains("id=\"ffQuickStatusFilter\"", html);
        Assert.Contains("id=\"btnFfRemoveMissing\"", html);

        var css = File.ReadAllText(Path.Combine(webRoot, "styles.css"));
        Assert.Contains("body.mode-lite", css);
        Assert.Contains("liquid-glass-refract", css);
    }

    [Fact]
    public void AppPathsPointsToRikeowareAndKeepsLegacyMigrationSource()
    {
        Assert.EndsWith("Rikeoware", AppPaths.DataDirectory, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("Noozy" + "Strap", AppPaths.LegacyDataDirectory, StringComparison.OrdinalIgnoreCase);
    }
}
