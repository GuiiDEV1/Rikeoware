using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;
using Rikeoware.Models;
using Rikeoware.Services;

namespace Rikeoware.Tests;

public sealed class RobloxLogServiceTests
{
    [Fact]
    public void RobloxLogStateStoresUserIdCorrectly()
    {
        var state = new RobloxLogState("101142035112107", "6957250918", "job-123", "128.116.86.3", "53640", DateTime.UtcNow, "453531154");

        Assert.Equal("101142035112107", state.PlaceId);
        Assert.Equal("6957250918", state.UniverseId);
        Assert.Equal("453531154", state.UserId);
        Assert.True(state.IsActive);
    }

    [Fact]
    public void HasConnectionEventKeywordIdentifiesUserIdKeywords()
    {
        var line1 = "Report game_join_loadtime: placeid:101142035112107, universeid:6957250918, userid:453531154, ";
        var line2 = "LogWin32BTId, rbxuid=453531154, btid=test";

        Assert.True(RobloxLogService.HasConnectionEventKeyword(line1));
        Assert.True(RobloxLogService.HasConnectionEventKeyword(line2));
    }

    [Fact]
    public void RobloxLogState_IsActive_RespectsFiveMinuteWindow()
    {
        var active = new RobloxLogState("100", "200", "job", "128.116.86.33", "50000", DateTime.UtcNow.AddMinutes(-3));
        Assert.True(active.IsActive);

        var stale = new RobloxLogState("100", "200", "job", "128.116.86.33", "50000", DateTime.UtcNow.AddMinutes(-6));
        Assert.False(stale.IsActive);
    }

    [Fact]
    public void RegionTrackingEnabled_DefaultsToTrue()
    {
        var settings = new AppSettings();
        Assert.True(settings.RegionTrackingEnabled);
    }

    [Fact]
    public async Task RegionService_ResolvesRobloxDatacenterInstantly()
    {
        var log = new LogService();
        var robloxLogs = new RobloxLogService();
        using var regionService = new RegionService(log, robloxLogs);

        var resolved = await regionService.ResolveAsync("128.116.86.33");
        Assert.True(resolved);
        Assert.Equal("Connected", regionService.Current.State);
        Assert.Equal("São Paulo", regionService.Current.City);
        Assert.Equal("Brasil", regionService.Current.Country);
        Assert.Equal(RegionCatalog.SouthAmerica, regionService.Current.RegionKey);
        Assert.Equal(RegionConfidence.High, regionService.Current.Confidence);
        Assert.Equal("São Paulo, Brasil", regionService.Current.Display);
    }
}
