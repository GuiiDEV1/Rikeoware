using System;
using System.IO;
using System.Threading.Tasks;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public class FarmModeTests
{
    [Fact]
    public void FarmModeServiceEnablesAndDisablesCorrectly()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var tempSettings = Path.Combine(Path.GetTempPath(), $"noozy_test_farm_{Guid.NewGuid():N}.json");
        var settings = new SettingsService(json, log, tempSettings);
        var robloxLogs = new RobloxLogService();
        var memory = new MemoryService(log);
        var backup = new BackupService(log);
        var roblox = new RobloxService(log, memory, backup);

        using var farm = new FarmModeService(log, settings, robloxLogs, roblox);

        Assert.False(farm.IsEnabled);
        Assert.Null(farm.FarmStartedAt);

        var eventsFired = 0;
        farm.StateChanged += (s, e) => eventsFired++;

        farm.SetEnabled(true);
        Assert.True(farm.IsEnabled);
        Assert.True(settings.Current.FarmModeEnabled);
        Assert.NotNull(farm.FarmStartedAt);
        Assert.True(eventsFired > 0);

        farm.SetEnabled(false);
        Assert.False(farm.IsEnabled);
        Assert.False(settings.Current.FarmModeEnabled);
        Assert.Null(farm.FarmStartedAt);
    }

    [Fact]
    public void ResetCountersClearsReconnectCount()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var tempSettings = Path.Combine(Path.GetTempPath(), $"noozy_test_farm_{Guid.NewGuid():N}.json");
        var settings = new SettingsService(json, log, tempSettings);
        var robloxLogs = new RobloxLogService();
        var memory = new MemoryService(log);
        var backup = new BackupService(log);
        var roblox = new RobloxService(log, memory, backup);

        using var farm = new FarmModeService(log, settings, robloxLogs, roblox);
        farm.SetEnabled(true);
        farm.ResetCounters();

        Assert.Equal(0, farm.ReconnectCount);
    }

    [Fact]
    public void JoinUrlGeneratesValidExactServerAndPlaceUrls()
    {
        var exactState = new RobloxLogState("123456", JobId: "abcd-1234-efgh");
        var exactUrl = RobloxLogService.BuildJoinUrl(exactState);
        Assert.Contains("placeId=123456", exactUrl);
        Assert.Contains("gameInstanceId=abcd-1234-efgh", exactUrl);

        var placeOnlyState = new RobloxLogState("987654");
        var placeUrl = RobloxLogService.BuildJoinUrl(placeOnlyState);
        Assert.Contains("placeId=987654", placeUrl);
        Assert.DoesNotContain("gameInstanceId", placeUrl);
    }
}
