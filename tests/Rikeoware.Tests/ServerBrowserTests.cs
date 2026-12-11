using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public class ServerBrowserTests
{
    [Fact]
    public void ServerSortingOrdersCorrectly()
    {
        var servers = new List<ServerInfo>
        {
            new ServerInfo { Id = "s1", Playing = 12, MaxPlayers = 12, PingMs = 45 },
            new ServerInfo { Id = "s2", Playing = 1, MaxPlayers = 12, PingMs = 120 },
            new ServerInfo { Id = "s3", Playing = 3, MaxPlayers = 12, PingMs = 30 }
        };

        // Lowest Ping
        var lowestPing = servers.OrderBy(s => s.PingMs ?? 9999).ToList();
        Assert.Equal("s3", lowestPing[0].Id);
        Assert.Equal("s1", lowestPing[1].Id);
        Assert.Equal("s2", lowestPing[2].Id);

        // Smallest / Empty (BTRoblox style)
        var smallest = servers.OrderBy(s => s.Playing).ToList();
        Assert.Equal("s2", smallest[0].Id);
        Assert.Equal("s3", smallest[1].Id);
        Assert.Equal("s1", smallest[2].Id);

        // Fullest
        var fullest = servers.OrderByDescending(s => s.Playing).ToList();
        Assert.Equal("s1", fullest[0].Id);
        Assert.Equal("s3", fullest[1].Id);
        Assert.Equal("s2", fullest[2].Id);
    }

    [Fact]
    public void ServerWithoutExplicitRegionRemainsUnconfirmed()
    {
        var jsonLocal = "{\"id\":\"job-local\",\"playing\":2,\"maxPlayers\":12,\"ping\":45,\"fps\":60.0}";
        using var docLocal = JsonDocument.Parse(jsonLocal);
        var method = typeof(ServerBrowserService).GetMethod("Parse", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(method);

        var serverLocal = method.Invoke(null, [docLocal.RootElement]) as ServerInfo;
        Assert.NotNull(serverLocal);
        Assert.Null(serverLocal.Region);
        Assert.Equal(RegionCatalog.Unknown, serverLocal.RegionLabel);
        Assert.Equal(RegionConfidence.Unknown, serverLocal.Confidence);

        var jsonUS = "{\"id\":\"job-us\",\"playing\":5,\"maxPlayers\":12,\"ping\":130,\"fps\":60.0}";
        using var docUS = JsonDocument.Parse(jsonUS);
        var serverUS = method.Invoke(null, [docUS.RootElement]) as ServerInfo;
        Assert.NotNull(serverUS);
        Assert.Null(serverUS.Region);
        Assert.Equal(RegionCatalog.Unknown, serverUS.RegionLabel);
        Assert.Equal(RegionConfidence.Unknown, serverUS.Confidence);
    }

    [Fact]
    public async Task EnrichServerRegions_ResolvesViaRoValraCommunityApi()
    {
        using var log = new LogService();
        var handler = new TestHttpMessageHandler(req =>
        {
            if (req.RequestUri?.Host.Contains("rovalra.com", StringComparison.OrdinalIgnoreCase) == true)
            {
                var json = """
                {
                    "place_id": "2753915549",
                    "servers": [
                        {
                            "server_id": "job-br",
                            "city": "São Paulo",
                            "country": "Brazil",
                            "region_code": "BR",
                            "ip_address": "128.116.86.33",
                            "datacenter_id": 25796
                        },
                        {
                            "server_id": "job-us",
                            "city": "Atlanta",
                            "country": "United States",
                            "region_code": "US",
                            "ip_address": "128.116.2.33",
                            "datacenter_id": 26184
                        }
                    ],
                    "status": "success"
                }
                """;
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
                };
            }
            return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
        });

        using var client = new System.Net.Http.HttpClient(handler);
        var service = new ServerBrowserService(log, client);

        var servers = new List<ServerInfo>
        {
            new ServerInfo { Id = "job-br", PingMs = 32, Playing = 5, MaxPlayers = 12 },
            new ServerInfo { Id = "job-us", PingMs = 120, Playing = 8, MaxPlayers = 12 }
        };

        await service.EnrichServerRegionsAsync("2753915549", servers);

        Assert.Equal(RegionCatalog.SouthAmerica, servers[0].Region);
        Assert.Equal(RegionConfidence.High, servers[0].Confidence);
        Assert.Equal("RoValra API", servers[0].RegionSource);
        Assert.Equal("São Paulo", servers[0].City);
        Assert.Equal("Brazil", servers[0].Country);
        Assert.Equal("BR", servers[0].CountryCode);
        Assert.Contains("São Paulo", servers[0].RegionLabel);
        Assert.Contains("América do Sul", servers[0].RegionLabel);
        Assert.Equal(RegionCatalog.SouthAmerica, servers[0].RegionKey);

        Assert.Equal(RegionCatalog.NorthAmerica, servers[1].Region);
        Assert.Equal(RegionConfidence.High, servers[1].Confidence);
        Assert.Equal("RoValra API", servers[1].RegionSource);
        Assert.Equal("Atlanta", servers[1].City);
        Assert.Equal(RegionCatalog.NorthAmerica, servers[1].RegionKey);
    }

    [Fact]
    public async Task EnrichServerRegions_AppliesPingHeuristicFallback_WhenApiFails()
    {
        using var log = new LogService();
        var handler = new TestHttpMessageHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));
        using var client = new System.Net.Http.HttpClient(handler);
        var service = new ServerBrowserService(log, client);

        var servers = new List<ServerInfo>
        {
            new ServerInfo { Id = "job-local-fast", PingMs = 28, Playing = 3, MaxPlayers = 12 },
            new ServerInfo { Id = "job-na", PingMs = 135, Playing = 10, MaxPlayers = 12 },
            new ServerInfo { Id = "job-eu", PingMs = 210, Playing = 6, MaxPlayers = 12 }
        };

        await service.EnrichServerRegionsAsync("2753915549", servers);

        // Low ping (<= 70ms) in fallback maps to South America with Medium confidence
        Assert.Equal(RegionCatalog.SouthAmerica, servers[0].Region);
        Assert.Equal(RegionConfidence.Medium, servers[0].Confidence);
        Assert.Contains("Ping <", servers[0].RegionSource);
        Assert.Equal(RegionCatalog.SouthAmerica, servers[0].RegionKey);

        // Medium ping (71-170ms) maps to North America
        Assert.Equal(RegionCatalog.NorthAmerica, servers[1].Region);
        Assert.Equal(RegionConfidence.Low, servers[1].Confidence);
        Assert.Equal(RegionCatalog.NorthAmerica, servers[1].RegionKey);

        // High ping (171-270ms) maps to Europe
        Assert.Equal(RegionCatalog.Europe, servers[2].Region);
        Assert.Equal(RegionConfidence.Low, servers[2].Confidence);
        Assert.Equal(RegionCatalog.Europe, servers[2].RegionKey);
    }

    [Fact]
    public void LatencyAdjustment_CorrectsImpossibleIntercontinentalPings()
    {
        var localServer = new ServerInfo
        {
            Id = "local-br",
            Region = RegionCatalog.SouthAmerica,
            Country = "Brazil",
            City = "São Paulo",
            PingMs = 24
        };

        var singaporeServer = new ServerInfo
        {
            Id = "singapore-dc",
            Region = RegionCatalog.AsiaOceania,
            Country = "Singapore",
            City = "Singapore",
            PingMs = 4 // Raw player ping reported by Roblox in Singapore
        };

        ServerBrowserService.AdjustLatencyForUser(localServer, RegionCatalog.SouthAmerica);
        ServerBrowserService.AdjustLatencyForUser(singaporeServer, RegionCatalog.SouthAmerica);

        // Local server remains unchanged and fast
        Assert.Equal(24, localServer.PingMs);
        Assert.Equal("24 ms", localServer.QualityLabel);

        // Distant server gets adjusted to realistic round-trip latency, preserving local ping in label
        Assert.True(singaporeServer.PingMs >= 280);
        Assert.Equal(4, singaporeServer.RawPingMs);
        Assert.Contains("local 4ms", singaporeServer.QualityLabel);
    }

    [Theory]
    [InlineData("BR", "[BR]")]
    [InlineData("US", "[US]")]
    [InlineData("DE", "[DE]")]
    [InlineData(null, "")]
    [InlineData("", "")]
    public void CountryCodeToFlag_ConvertsIsoCodesCorrectly(string? code, string expected)
    {
        Assert.Equal(expected, ServerInfo.CountryCodeToFlag(code));
    }

    [Fact]
    public void TryResolveRobloxDatacenter_ResolvesKnownPrefixes()
    {
        // Brazil São Paulo
        Assert.True(ServerBrowserService.TryResolveRobloxDatacenter("128.116.86.42", out var city, out var country, out var code, out var region));
        Assert.Equal("São Paulo", city);
        Assert.Equal("Brasil", country);
        Assert.Equal("BR", code);
        Assert.Equal(RegionCatalog.SouthAmerica, region);

        // US Ashburn
        Assert.True(ServerBrowserService.TryResolveRobloxDatacenter("128.116.2.15", out city, out country, out code, out region));
        Assert.Equal("Ashburn", city);
        Assert.Equal("Estados Unidos", country);
        Assert.Equal("US", code);
        Assert.Equal(RegionCatalog.NorthAmerica, region);

        // Europe Frankfurt
        Assert.True(ServerBrowserService.TryResolveRobloxDatacenter("128.116.98.10", out city, out country, out code, out region));
        Assert.Equal("Frankfurt", city);
        Assert.Equal("Alemanha", country);
        Assert.Equal("DE", code);
        Assert.Equal(RegionCatalog.Europe, region);

        // Unknown IP
        Assert.False(ServerBrowserService.TryResolveRobloxDatacenter("8.8.8.8", out _, out _, out _, out _));
    }

    [Fact]
    public void RealPingMeasured_TakesPrecedenceInQualityLabel()
    {
        var server = new ServerInfo
        {
            Id = "test-real",
            PingMs = 120, // Roblox reported average ping
            RealPingMs = 14,
            RealPingMeasured = true
        };

        Assert.Equal("14 ms (real)", server.QualityLabel);
    }

    private sealed class TestHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, System.Threading.CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
