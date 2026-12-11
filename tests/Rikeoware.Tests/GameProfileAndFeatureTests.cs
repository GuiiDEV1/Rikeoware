using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class GameProfileAndFeatureTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly LogService _log;
    private readonly JsonFileService _json;

    public GameProfileAndFeatureTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "Rikeoware_Tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
        _log = new LogService();
        _json = new JsonFileService();
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDirectory))
            {
                Directory.Delete(_tempDirectory, true);
            }
        }
        catch { }
    }

    [Fact]
    public void GameProfile_FindMatch_MatchesByPlaceIdOrUniverseId()
    {
        var service = new GameProfileService(_json, _log, Path.Combine(_tempDirectory, "test_profiles_1.json"));

        var p1 = new GameProfile
        {
            Id = "p1",
            Name = "Blox Fruits",
            PlaceId = "2753915549",
            UniverseId = "9999999"
        };
        var p2 = new GameProfile
        {
            Id = "p2",
            Name = "Arsenal",
            PlaceId = "286090429"
        };

        service.Save(p1);
        service.Save(p2);

        var match1 = service.FindMatch(new RobloxLogState(PlaceId: "2753915549", LogUpdatedAt: DateTime.UtcNow));
        Assert.NotNull(match1);
        Assert.Equal("Blox Fruits", match1.Name);

        var match2 = service.FindMatch(new RobloxLogState(UniverseId: "9999999", LogUpdatedAt: DateTime.UtcNow));
        Assert.NotNull(match2);
        Assert.Equal("Blox Fruits", match2.Name);

        var match3 = service.FindMatch(new RobloxLogState(PlaceId: "286090429", LogUpdatedAt: DateTime.UtcNow));
        Assert.NotNull(match3);
        Assert.Equal("Arsenal", match3.Name);

        var matchUnknown = service.FindMatch(new RobloxLogState(PlaceId: "123456789", LogUpdatedAt: DateTime.UtcNow));
        Assert.Null(matchUnknown);
    }

    [Fact]
    public void GameProfileService_AutoSwitch_AppliesAndRestoresGlobalBackup()
    {
        var testProfilesPath = Path.Combine(_tempDirectory, "test_profiles_2.json");
        var testFlagsPath = Path.Combine(_tempDirectory, "test_flags.json");
        var gameProfiles = new GameProfileService(_json, _log, testProfilesPath);
        var fastFlags = new FastFlagService(_json, _log, testFlagsPath);
        var settings = new SettingsService(_json, _log);
        using var memory = new MemoryService(_log);
        var backup = new BackupService(_log);
        var roblox = new RobloxService(_log, memory, backup);

        // Initial global flags
        fastFlags.Add("DFIntTaskSchedulerTargetFps", "144", "Int");
        fastFlags.Add("FFlagDebugDisplayFPS", "true", "Bool");

        // Profile for Place 2753915549 (Blox Fruits)
        var profile = new GameProfile
        {
            Id = "prof_bf",
            Name = "Blox Fruits High FPS",
            PlaceId = "2753915549",
            Flags = new Dictionary<string, string>
            {
                { "DFIntTaskSchedulerTargetFps", "240" },
                { "FFlagFastFlagCustomGame", "True" }
            },
            TargetFps = 240
        };
        gameProfiles.Save(profile);

        // 1. Join Blox Fruits
        var activeState = new RobloxLogState(
            PlaceId: "2753915549",
            UniverseId: "11111",
            ServerIp: "128.116.86.10",
            LogUpdatedAt: DateTime.UtcNow);

        gameProfiles.CheckAndApplyAutoSwitch(activeState, roblox, fastFlags, settings);

        // Verification: Profile applied
        Assert.NotNull(gameProfiles.ActiveProfile);
        Assert.Equal("prof_bf", gameProfiles.ActiveProfile.Id);

        var appliedFps = fastFlags.Flags.FirstOrDefault(f => f.Name == "DFIntTaskSchedulerTargetFps")?.Value;
        Assert.Equal("240", appliedFps);
        Assert.Contains(fastFlags.Flags, f => f.Name == "FFlagFastFlagCustomGame");

        // 2. Leave game (Roblox closes or resets)
        var inactiveState = new RobloxLogState();

        gameProfiles.CheckAndApplyAutoSwitch(inactiveState, roblox, fastFlags, settings);

        // Verification: Global flags restored
        Assert.Null(gameProfiles.ActiveProfile);
        var restoredFps = fastFlags.Flags.FirstOrDefault(f => f.Name == "DFIntTaskSchedulerTargetFps")?.Value;
        Assert.Equal("144", restoredFps);
        Assert.DoesNotContain(fastFlags.Flags, f => f.Name == "FFlagFastFlagCustomGame");
    }

    [Fact]
    public void ServerFiltering_ExcludesFullAndCurrentServers()
    {
        var currentJobId = "job-current";
        var servers = new List<ServerInfo>
        {
            new() { Id = "job-full", Playing = 12, MaxPlayers = 12, PingMs = 25 },
            new() { Id = "job-current", Playing = 5, MaxPlayers = 12, PingMs = 30 },
            new() { Id = "job-available", Playing = 8, MaxPlayers = 12, PingMs = 35 }
        };

        var candidates = servers
            .Where(s => s.Playing < s.MaxPlayers)
            .Where(s => string.IsNullOrWhiteSpace(currentJobId) || !string.Equals(s.Id, currentJobId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.Single(candidates);
        Assert.Equal("job-available", candidates[0].Id);
    }

    [Fact]
    public void ServerSelection_PrefersSaoPauloCandidatesOverOtherRegions()
    {
        var servers = new List<ServerInfo>
        {
            new()
            {
                Id = "job-us",
                Playing = 4,
                MaxPlayers = 12,
                PingMs = 120,
                CountryCode = "US",
                IpAddress = "128.116.2.10",
                Region = "América do Norte"
            },
            new()
            {
                Id = "job-sp-fast",
                Playing = 9,
                MaxPlayers = 12,
                RealPingMs = 22,
                PingMs = 25,
                CountryCode = "BR",
                IpAddress = "128.116.86.10",
                Region = "América do Sul",
                City = "São Paulo"
            },
            new()
            {
                Id = "job-sp-empty",
                Playing = 2,
                MaxPlayers = 12,
                RealPingMs = 35,
                PingMs = 40,
                CountryCode = "BR",
                IpAddress = "128.116.86.20",
                Region = "América do Sul",
                City = "São Paulo"
            }
        };

        // Filter SP candidates
        var spCandidates = servers.Where(s =>
            (!string.IsNullOrWhiteSpace(s.IpAddress) && s.IpAddress.StartsWith("128.116.86.")) ||
            (!string.IsNullOrWhiteSpace(s.CountryCode) && string.Equals(s.CountryCode, "BR", StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(s.Country) && s.Country.Contains("Brasil", StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(s.City) && s.City.Contains("Paulo", StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(s.Region) && s.Region.Contains("América do Sul", StringComparison.OrdinalIgnoreCase))
        ).ToList();

        Assert.Equal(2, spCandidates.Count);

        // Lowest Ping mode: should pick job-sp-fast (22ms)
        var lowestPing = spCandidates
            .OrderBy(s => s.RealPingMs ?? s.PingMs ?? 999)
            .ThenByDescending(s => s.Playing)
            .First();
        Assert.Equal("job-sp-fast", lowestPing.Id);

        // Lowest Players mode: should pick job-sp-empty (2 players)
        var lowestPlayers = spCandidates
            .OrderBy(s => s.Playing)
            .ThenBy(s => s.RealPingMs ?? s.PingMs ?? 999)
            .First();
        Assert.Equal("job-sp-empty", lowestPlayers.Id);
    }

    [Fact]
    public void DatacenterResolution_IdentifiesSaoPauloSubnetsCorrectly()
    {
        Assert.True(ServerBrowserService.TryResolveRobloxDatacenter("128.116.86.15", out var city, out var country, out var code, out var region));
        Assert.Equal("São Paulo", city);
        Assert.Equal("Brasil", country);
        Assert.Equal("BR", code);
        Assert.Equal(RegionCatalog.SouthAmerica, region);

        Assert.True(ServerBrowserService.TryResolveRobloxDatacenter("128.116.87.5", out city, out country, out code, out region));
        Assert.Equal("São Paulo", city);
        Assert.Equal("Brasil", country);
        Assert.Equal("BR", code);

        Assert.True(ServerBrowserService.TryResolveRobloxDatacenter("45.42.165.10", out city, out country, out code, out region));
        Assert.Equal("São Paulo", city);
        Assert.Equal("Brasil", country);
        Assert.Equal("BR", code);
    }
}
