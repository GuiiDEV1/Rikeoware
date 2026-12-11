using System;
using System.IO;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class NavigationSettingsTests
{
    [Fact]
    public void NavigationDefaultsToSidebarAndRequiresInitialChoice()
    {
        var settings = new AppSettings();

        Assert.Equal(NavigationMode.Sidebar, settings.NavigationMode);
        Assert.False(settings.NavigationModeConfigured);
    }

    [Fact]
    public void NavigationModePersistsAcrossSettingsReload()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var tempFile = Path.Combine(Path.GetTempPath(), $"noozy_test_navigation_{Guid.NewGuid():N}.json");

        try
        {
            var service = new SettingsService(json, log, tempFile);
            service.Current.NavigationMode = NavigationMode.Top;
            service.Current.NavigationModeConfigured = true;
            service.Save();

            var reloaded = new SettingsService(json, log, tempFile);
            reloaded.Load();

            Assert.Equal(NavigationMode.Top, reloaded.Current.NavigationMode);
            Assert.True(reloaded.Current.NavigationModeConfigured);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }
}
