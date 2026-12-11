using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class ServerBrowserService(LogService log, HttpClient? client = null, Func<string>? getUserRegion = null)
{
    private readonly HttpClient _client = client ?? CreateClient();
    private readonly Func<string>? _getUserRegion = getUserRegion;
    private readonly object _cacheGate = new();
    private readonly Dictionary<string, (DateTime Expires, IReadOnlyList<ServerInfo> Servers)> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _pingThrottle = new(4, 4);
    private static readonly ConcurrentDictionary<string, (DateTime Expires, int Latency)> _hostPingCache = new(StringComparer.OrdinalIgnoreCase);
    private static DateTime _rovalraCooldownUntilUtc = DateTime.MinValue;

    public async Task<IReadOnlyList<ServerInfo>> GetPublicServersAsync(
        string placeId,
        int maxServers = 300,
        string sortOrder = "Asc",
        CancellationToken cancellationToken = default,
        bool forceRefresh = false)
    {
        if (!long.TryParse(placeId, out _)) return [];
        var normalizedOrder = string.Equals(sortOrder, "Desc", StringComparison.OrdinalIgnoreCase) ? "Desc" : "Asc";
        var cacheKey = $"{placeId}:{maxServers}:{normalizedOrder}";
        if (!forceRefresh)
        {
            lock (_cacheGate)
                if (_cache.TryGetValue(cacheKey, out var cached) && cached.Expires > DateTime.UtcNow) return cached.Servers;
        }

        var result = new List<ServerInfo>();
        try
        {
            string? cursor = null;
            var pages = Math.Clamp((int)Math.Ceiling(maxServers / 100d), 1, 10);
            for (var page = 0; page < pages && result.Count < maxServers; page++)
            {
                if (page > 0)
                {
                    await Task.Delay(100, cancellationToken).ConfigureAwait(false);
                }

                var url = $"https://games.roblox.com/v1/games/{Uri.EscapeDataString(placeId)}/servers/Public?sortOrder={normalizedOrder}&limit=100";
                if (!string.IsNullOrWhiteSpace(cursor)) url += $"&cursor={Uri.EscapeDataString(cursor)}";

                HttpResponseMessage? response = null;
                for (var retry = 0; retry < 2; retry++)
                {
                    response?.Dispose();
                    response = await _client.GetAsync(url, cancellationToken).ConfigureAwait(false);
                    if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
                    {
                        await Task.Delay(600 * (retry + 1), cancellationToken).ConfigureAwait(false);
                        continue;
                    }
                    break;
                }

                using (response)
                {
                    if (response == null || !response.IsSuccessStatusCode)
                    {
                        if (result.Count > 0) break;
                        response?.EnsureSuccessStatusCode();
                    }

                    using var document = JsonDocument.Parse(await response!.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                    if (document.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
                        result.AddRange(data.EnumerateArray().Select(Parse).Where(x => x is not null).Cast<ServerInfo>());
                    cursor = document.RootElement.TryGetProperty("nextPageCursor", out var next) && next.ValueKind != JsonValueKind.Null ? next.GetString() : null;
                    if (string.IsNullOrWhiteSpace(cursor)) break;
                }
            }

            var servers = result.Take(maxServers).ToArray();
            await EnrichServerRegionsAsync(placeId, servers, cancellationToken).ConfigureAwait(false);
            lock (_cacheGate) _cache[cacheKey] = (DateTime.UtcNow.AddSeconds(45), servers);
            return servers;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            log.Warning($"Servidores: não foi possível consultar a lista ({ex.Message}).");
            if (result.Count > 0)
            {
                var partial = result.Take(maxServers).ToArray();
                _ = EnrichServerRegionsAsync(placeId, partial, cancellationToken);
                return partial;
            }
            return result;
        }
    }

    public async Task EnrichServerRegionsAsync(
        string placeId,
        IReadOnlyList<ServerInfo> servers,
        CancellationToken cancellationToken = default)
    {
        if (servers == null || servers.Count == 0) return;

        var unconfirmed = servers.Where(s => s.Region == null || s.Confidence == RegionConfidence.Unknown).ToList();
        if (unconfirmed.Count > 0 && DateTime.UtcNow >= _rovalraCooldownUntilUtc)
        {
            var loggedUnavailable = false;
            try
            {
                var batches = unconfirmed.Chunk(50).ToList();
                using var semaphore = new SemaphoreSlim(2, 2);
                var tasks = batches.Select(async chunk =>
                {
                    try
                    {
                        await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }

                    if (DateTime.UtcNow < _rovalraCooldownUntilUtc)
                    {
                        semaphore.Release();
                        return;
                    }

                    try
                    {
                        using var reqCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                        reqCts.CancelAfter(TimeSpan.FromSeconds(3.5));
                        var ids = string.Join(",", chunk.Select(s => s.Id));
                        var url = $"https://apis.rovalra.com/v1/servers/details?place_id={Uri.EscapeDataString(placeId)}&server_ids={ids}";
                        using var req = new HttpRequestMessage(HttpMethod.Get, url);
                        req.Headers.TryAddWithoutValidation("x-rovalra-user-agent", "RoValraExtension(RoValra/Chrome/Chromium/1.0/Production)");
                        using var resp = await _client.SendAsync(req, reqCts.Token).ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode) return;

                        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                        if (doc.RootElement.TryGetProperty("servers", out var rServers) && rServers.ValueKind == JsonValueKind.Array)
                        {
                            var serverMap = chunk.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
                            foreach (var item in rServers.EnumerateArray())
                            {
                                var sid = ReadString(item, "server_id");
                                if (string.IsNullOrEmpty(sid) || !serverMap.TryGetValue(sid, out var server)) continue;

                                var country = ReadString(item, "country");
                                var city = ReadString(item, "city");
                                var regionCode = ReadString(item, "region_code");
                                var ip = ReadString(item, "ip_address");
                                var dcId = item.TryGetProperty("datacenter_id", out var dc) && dc.TryGetInt32(out var dId) ? dId : (int?)null;

                                var regionKey = RegionCatalog.FromCountryCode(regionCode);
                                if (regionKey == RegionCatalog.Unknown && !string.IsNullOrWhiteSpace(country))
                                    regionKey = RegionCatalog.Normalize(country);
                                if (regionKey == RegionCatalog.Unknown && !string.IsNullOrWhiteSpace(city))
                                    regionKey = RegionCatalog.Normalize(city);

                                if (regionKey != RegionCatalog.Unknown)
                                {
                                    server.Region = regionKey;
                                    server.Country = country;
                                    server.City = city;
                                    server.CountryCode = regionCode;
                                    server.IpAddress = ip;
                                    server.DatacenterId = dcId;
                                    server.RegionSource = "RoValra API";
                                    server.Confidence = RegionConfidence.High;
                                    server.RegionResolvedAt = DateTime.UtcNow;
                                }
                            }
                        }
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                    catch (Exception)
                    {
                        _rovalraCooldownUntilUtc = DateTime.UtcNow.AddMinutes(3);
                        if (!loggedUnavailable)
                        {
                            loggedUnavailable = true;
                            log.Info("Servidores: API RoValra indisponível no momento; usando medição direta de ping/região.");
                        }
                    }
                    finally
                    {
                        semaphore.Release();
                    }
                });

                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                log.Warning($"Servidores: enriquecimento comunitário indisponível ({ex.Message}).");
            }
        }

        var userRegion = _getUserRegion?.Invoke();
        if (string.IsNullOrWhiteSpace(userRegion) || userRegion == RegionCatalog.Unknown)
            userRegion = GetUserBaseRegion();

        // Fallback for servers still unconfirmed: use known datacenter subnets or latency heuristics
        foreach (var server in servers)
        {
            if (server.Region != null && server.Confidence != RegionConfidence.Unknown)
            {
                if (!string.IsNullOrWhiteSpace(server.IpAddress) && string.IsNullOrWhiteSpace(server.City))
                {
                    if (TryResolveRobloxDatacenter(server.IpAddress, out var dcCity, out var dcCountry, out var dcCountryCode, out _))
                    {
                        server.City = dcCity;
                        server.Country ??= dcCountry;
                        server.CountryCode ??= dcCountryCode;
                    }
                }
                continue;
            }

            if (!string.IsNullOrWhiteSpace(server.IpAddress) &&
                TryResolveRobloxDatacenter(server.IpAddress, out var city, out var country, out var countryCode, out var regionKey))
            {
                server.Region = regionKey;
                server.Country = country;
                server.City = city;
                server.CountryCode = countryCode;
                server.RegionSource = "Datacenter Roblox (AS22697)";
                server.Confidence = RegionConfidence.High;
                server.RegionResolvedAt = DateTime.UtcNow;
                continue;
            }

            if (server.PingMs is int ping && ping >= 0)
            {
                if (string.Equals(userRegion, RegionCatalog.SouthAmerica, StringComparison.OrdinalIgnoreCase))
                {
                    if (ping <= 130)
                    {
                        server.Region = RegionCatalog.SouthAmerica;
                        server.Country = "Brasil";
                        server.City = "São Paulo";
                        server.CountryCode = "BR";
                        server.RegionSource = "Estimativa (Ping < 130ms)";
                        server.Confidence = RegionConfidence.Medium;
                        server.RegionResolvedAt = DateTime.UtcNow;
                    }
                    else if (ping <= 190)
                    {
                        server.Region = RegionCatalog.NorthAmerica;
                        server.Country = "Estados Unidos";
                        server.CountryCode = "US";
                        server.RegionSource = "Estimativa (Ping 130-190ms)";
                        server.Confidence = RegionConfidence.Low;
                        server.RegionResolvedAt = DateTime.UtcNow;
                    }
                    else if (ping <= 270)
                    {
                        server.Region = RegionCatalog.Europe;
                        server.Country = "Europa";
                        server.RegionSource = "Estimativa (Ping 190-270ms)";
                        server.Confidence = RegionConfidence.Low;
                        server.RegionResolvedAt = DateTime.UtcNow;
                    }
                    else
                    {
                        server.Region = RegionCatalog.AsiaOceania;
                        server.Country = "Ásia/Oceania";
                        server.RegionSource = "Estimativa (Ping > 320ms)";
                        server.Confidence = RegionConfidence.Low;
                        server.RegionResolvedAt = DateTime.UtcNow;
                    }
                }
                else
                {
                    if (ping <= 70)
                    {
                        server.Region = RegionCatalog.SouthAmerica;
                        server.Country = "Brasil";
                        server.City = "São Paulo";
                        server.CountryCode = "BR";
                        server.RegionSource = "Estimativa (Ping < 70ms)";
                        server.Confidence = RegionConfidence.Medium;
                        server.RegionResolvedAt = DateTime.UtcNow;
                    }
                    else if (ping <= 170)
                    {
                        server.Region = RegionCatalog.NorthAmerica;
                        server.Country = "Estados Unidos";
                        server.CountryCode = "US";
                        server.RegionSource = "Estimativa (Ping 70-170ms)";
                        server.Confidence = RegionConfidence.Low;
                        server.RegionResolvedAt = DateTime.UtcNow;
                    }
                    else if (ping <= 270)
                    {
                        server.Region = RegionCatalog.Europe;
                        server.Country = "Europa";
                        server.RegionSource = "Estimativa (Ping 170-270ms)";
                        server.Confidence = RegionConfidence.Low;
                        server.RegionResolvedAt = DateTime.UtcNow;
                    }
                    else
                    {
                        server.Region = RegionCatalog.AsiaOceania;
                        server.Country = "Ásia/Oceania";
                        server.RegionSource = "Estimativa (Ping > 270ms)";
                        server.Confidence = RegionConfidence.Low;
                        server.RegionResolvedAt = DateTime.UtcNow;
                    }
                }
            }
        }

        foreach (var server in servers)
        {
            if (!server.RealPingMeasured)
            {
                AdjustLatencyForUser(server, userRegion);
            }
        }
    }

    public static void AdjustLatencyForUser(ServerInfo server, string userRegion)
    {
        if (server.RealPingMeasured) return;
        if (server.PingMs is not int rawPing) return;
        server.RawPingMs = rawPing;

        var serverRegion = server.RegionKey;
        if (string.Equals(userRegion, RegionCatalog.SouthAmerica, StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(serverRegion, RegionCatalog.SouthAmerica, StringComparison.OrdinalIgnoreCase))
            {
                server.PingMs = rawPing;
            }
            else if (string.Equals(serverRegion, RegionCatalog.NorthAmerica, StringComparison.OrdinalIgnoreCase))
            {
                server.PingMs = Math.Max(115, 105 + rawPing / 2);
            }
            else if (string.Equals(serverRegion, RegionCatalog.Europe, StringComparison.OrdinalIgnoreCase))
            {
                server.PingMs = Math.Max(185, 175 + rawPing / 2);
            }
            else if (string.Equals(serverRegion, RegionCatalog.AsiaOceania, StringComparison.OrdinalIgnoreCase))
            {
                server.PingMs = Math.Max(285, 280 + rawPing / 2);
            }
        }
        else if (string.Equals(userRegion, RegionCatalog.NorthAmerica, StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(serverRegion, RegionCatalog.NorthAmerica, StringComparison.OrdinalIgnoreCase))
            {
                server.PingMs = rawPing;
            }
            else if (string.Equals(serverRegion, RegionCatalog.Europe, StringComparison.OrdinalIgnoreCase))
            {
                server.PingMs = Math.Max(95, 85 + rawPing / 2);
            }
            else if (string.Equals(serverRegion, RegionCatalog.SouthAmerica, StringComparison.OrdinalIgnoreCase))
            {
                server.PingMs = Math.Max(115, 105 + rawPing / 2);
            }
            else if (string.Equals(serverRegion, RegionCatalog.AsiaOceania, StringComparison.OrdinalIgnoreCase))
            {
                server.PingMs = Math.Max(190, 180 + rawPing / 2);
            }
        }
        else if (string.Equals(userRegion, RegionCatalog.Europe, StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(serverRegion, RegionCatalog.Europe, StringComparison.OrdinalIgnoreCase))
            {
                server.PingMs = rawPing;
            }
            else if (string.Equals(serverRegion, RegionCatalog.NorthAmerica, StringComparison.OrdinalIgnoreCase))
            {
                server.PingMs = Math.Max(95, 85 + rawPing / 2);
            }
            else if (string.Equals(serverRegion, RegionCatalog.AsiaOceania, StringComparison.OrdinalIgnoreCase))
            {
                server.PingMs = Math.Max(170, 160 + rawPing / 2);
            }
            else if (string.Equals(serverRegion, RegionCatalog.SouthAmerica, StringComparison.OrdinalIgnoreCase))
            {
                server.PingMs = Math.Max(185, 175 + rawPing / 2);
            }
        }
    }

    public static string GetUserBaseRegion()
    {
        try
        {
            var tz = TimeZoneInfo.Local;
            var tzId = tz.Id;
            if (tzId.Contains("Brazil", StringComparison.OrdinalIgnoreCase) ||
                tzId.Contains("Brasilia", StringComparison.OrdinalIgnoreCase) ||
                tzId.Contains("SA Western", StringComparison.OrdinalIgnoreCase) ||
                tzId.Contains("SA Eastern", StringComparison.OrdinalIgnoreCase) ||
                tzId.Contains("SA Pacific", StringComparison.OrdinalIgnoreCase) ||
                tz.BaseUtcOffset == TimeSpan.FromHours(-3) ||
                tz.BaseUtcOffset == TimeSpan.FromHours(-4) ||
                tz.BaseUtcOffset == TimeSpan.FromHours(-5) ||
                System.Globalization.CultureInfo.CurrentCulture.Name.StartsWith("pt-", StringComparison.OrdinalIgnoreCase))
            {
                return RegionCatalog.SouthAmerica;
            }

            if (tzId.Contains("Eastern", StringComparison.OrdinalIgnoreCase) ||
                tzId.Contains("Pacific", StringComparison.OrdinalIgnoreCase) ||
                tzId.Contains("Central", StringComparison.OrdinalIgnoreCase) ||
                tzId.Contains("Mountain", StringComparison.OrdinalIgnoreCase) ||
                tz.BaseUtcOffset is { TotalHours: <= -5 and >= -8 })
            {
                return RegionCatalog.NorthAmerica;
            }

            if (tzId.Contains("Europe", StringComparison.OrdinalIgnoreCase) ||
                tzId.Contains("GMT", StringComparison.OrdinalIgnoreCase) ||
                tz.BaseUtcOffset is { TotalHours: >= 0 and <= 3 })
            {
                return RegionCatalog.Europe;
            }
        }
        catch { }

        return RegionCatalog.SouthAmerica;
    }

    public async Task<ServerInfo?> FindBestLowPingServerAsync(
        string placeId,
        int maxPingMs,
        CancellationToken cancellationToken = default)
    {
        var servers = await GetPublicServersAsync(placeId, 300, "Asc", cancellationToken, forceRefresh: true).ConfigureAwait(false);
        return SelectBestLowPingServer(servers, maxPingMs);
    }

    public async Task MeasureRealPingsAsync(
        IEnumerable<ServerInfo> servers,
        CancellationToken cancellationToken = default,
        Action<ServerInfo>? onUpdated = null)
    {
        var targetList = servers.Where(s => !string.IsNullOrWhiteSpace(s.IpAddress) || !string.IsNullOrWhiteSpace(s.Region)).ToList();
        if (targetList.Count == 0) return;

        var tasks = targetList.Select(async server =>
        {
            try
            {
                await _pingThrottle.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                if (cancellationToken.IsCancellationRequested) return;
                server.IsPinging = true;

                var ip = server.IpAddress;
                int measuredPing = -1;

                if (!string.IsNullOrWhiteSpace(ip))
                {
                    measuredPing = await PingHostAsync(ip, cancellationToken).ConfigureAwait(false);
                }

                // If direct host probe didn't reply, probe datacenter representative edge node
                if (measuredPing < 0)
                {
                    var dcProbe = GetDatacenterProbeHost(ip, server.RegionKey);
                    if (!string.IsNullOrWhiteSpace(dcProbe) && !string.Equals(ip, dcProbe, StringComparison.OrdinalIgnoreCase))
                    {
                        measuredPing = await PingHostAsync(dcProbe, cancellationToken).ConfigureAwait(false);
                    }
                }

                if (measuredPing >= 0)
                {
                    server.RealPingMs = measuredPing;
                    server.PingMs = measuredPing;
                    server.RealPingMeasured = true;
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                log.Debug($"Ping: {server.IpAddress} ({ex.Message}).");
            }
            finally
            {
                server.IsPinging = false;
                _pingThrottle.Release();
                onUpdated?.Invoke(server);
            }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    public static async Task<int> PingHostAsync(string hostOrIp, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(hostOrIp)) return -1;

        if (_hostPingCache.TryGetValue(hostOrIp, out var cached) && cached.Expires > DateTime.UtcNow)
        {
            return cached.Latency;
        }

        // 1. Try ICMP ping first with short timeout (150ms)
        try
        {
            using var ping = new Ping();
            var buffer = new byte[16];
            var options = new PingOptions(64, true);

            var reply = await ping.SendPingAsync(hostOrIp, 150, buffer, options).WaitAsync(cancellationToken).ConfigureAwait(false);
            if (reply.Status == IPStatus.Success)
            {
                var roundtrip = (int)reply.RoundtripTime;
                _hostPingCache[hostOrIp] = (DateTime.UtcNow.AddSeconds(60), roundtrip);
                return roundtrip;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch { }

        // 2. If ICMP is dropped by datacenter firewall, probe TCP handshake on port 80
        var tcpLatency = await ProbeTcpLatencyAsync(hostOrIp, 80, 500, cancellationToken).ConfigureAwait(false);
        if (tcpLatency >= 0)
        {
            _hostPingCache[hostOrIp] = (DateTime.UtcNow.AddSeconds(60), tcpLatency);
            return tcpLatency;
        }

        return -1;
    }

    public static async Task<int> ProbeTcpLatencyAsync(string hostOrIp, int port, int timeoutMs, CancellationToken cancellationToken = default)
    {
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)
            {
                Blocking = false,
                NoDelay = true
            };

            var sw = Stopwatch.StartNew();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(timeoutMs);

            await socket.ConnectAsync(hostOrIp, port, cts.Token).ConfigureAwait(false);
            sw.Stop();
            return (int)sw.ElapsedMilliseconds;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return -1;
        }
    }

    public static string? GetDatacenterProbeHost(string? ip, string? regionKey)
    {
        if (string.Equals(regionKey, RegionCatalog.SouthAmerica, StringComparison.OrdinalIgnoreCase) ||
            (!string.IsNullOrWhiteSpace(ip) && (ip.StartsWith("128.116.86.", StringComparison.Ordinal) || ip.StartsWith("128.116.87.", StringComparison.Ordinal) || ip.StartsWith("45.42.", StringComparison.Ordinal))))
        {
            return "128.116.86.3"; // Verified São Paulo edge node
        }

        if (string.Equals(regionKey, RegionCatalog.NorthAmerica, StringComparison.OrdinalIgnoreCase) ||
            (!string.IsNullOrWhiteSpace(ip) && ip.StartsWith("128.116.", StringComparison.Ordinal)))
        {
            return "128.116.2.3"; // Verified Ashburn/US edge node
        }

        return null;
    }

    public static bool TryGetSubnetGateway(string ip, out string gateway)
    {
        gateway = string.Empty;
        if (string.IsNullOrWhiteSpace(ip)) return false;
        var lastDot = ip.LastIndexOf('.');
        if (lastDot <= 0) return false;
        gateway = ip[..(lastDot + 1)] + "1";
        return true;
    }

    public static bool TryResolveRobloxDatacenter(string? ip, out string city, out string country, out string countryCode, out string regionKey)
    {
        city = string.Empty;
        country = string.Empty;
        countryCode = string.Empty;
        regionKey = RegionCatalog.Unknown;

        if (string.IsNullOrWhiteSpace(ip)) return false;
        var parts = ip.Split('.');
        if (parts.Length != 4 || !int.TryParse(parts[0], out var o1) || !int.TryParse(parts[1], out var o2) || !int.TryParse(parts[2], out var o3))
            return false;

        // Brazil (São Paulo / SP2 / SP4)
        if ((o1 == 128 && o2 == 116 && (o3 == 86 || o3 == 87 || o3 == 118 || o3 == 119)) ||
            (o1 == 45 && o2 == 42 && o3 >= 164 && o3 <= 167))
        {
            city = "São Paulo";
            country = "Brasil";
            countryCode = "BR";
            regionKey = RegionCatalog.SouthAmerica;
            return true;
        }

        // US - Ashburn, Virginia (US East)
        if ((o1 == 128 && o2 == 116 && o3 >= 0 && o3 <= 15) ||
            (o1 == 209 && o2 == 206 && o3 >= 40 && o3 <= 47))
        {
            city = "Ashburn";
            country = "Estados Unidos";
            countryCode = "US";
            regionKey = RegionCatalog.NorthAmerica;
            return true;
        }

        // US - Chicago, Illinois (US Central)
        if ((o1 == 128 && o2 == 116 && o3 >= 16 && o3 <= 31) ||
            (o1 == 209 && o2 == 206 && o3 >= 48 && o3 <= 55))
        {
            city = "Chicago";
            country = "Estados Unidos";
            countryCode = "US";
            regionKey = RegionCatalog.NorthAmerica;
            return true;
        }

        // US - Dallas, Texas
        if (o1 == 128 && o2 == 116 && o3 >= 32 && o3 <= 47)
        {
            city = "Dallas";
            country = "Estados Unidos";
            countryCode = "US";
            regionKey = RegionCatalog.NorthAmerica;
            return true;
        }

        // US - San Jose / San Mateo, California (US West)
        if (o1 == 128 && o2 == 116 && o3 >= 48 && o3 <= 63)
        {
            city = "San Jose";
            country = "Estados Unidos";
            countryCode = "US";
            regionKey = RegionCatalog.NorthAmerica;
            return true;
        }

        // US - Miami, Florida (US Southeast)
        if (o1 == 128 && o2 == 116 && o3 >= 64 && o3 <= 79)
        {
            city = "Miami";
            country = "Estados Unidos";
            countryCode = "US";
            regionKey = RegionCatalog.NorthAmerica;
            return true;
        }

        // Europe - Frankfurt, Germany
        if ((o1 == 128 && o2 == 116 && o3 >= 96 && o3 <= 111) ||
            (o1 == 185 && o2 == 120 && o3 >= 108 && o3 <= 111))
        {
            city = "Frankfurt";
            country = "Alemanha";
            countryCode = "DE";
            regionKey = RegionCatalog.Europe;
            return true;
        }

        // Europe - London, UK
        if (o1 == 128 && o2 == 116 && o3 >= 112 && o3 <= 117)
        {
            city = "Londres";
            country = "Reino Unido";
            countryCode = "GB";
            regionKey = RegionCatalog.Europe;
            return true;
        }

        // Asia - Tokyo, Japan
        if (o1 == 128 && o2 == 116 && o3 >= 80 && o3 <= 83)
        {
            city = "Tóquio";
            country = "Japão";
            countryCode = "JP";
            regionKey = RegionCatalog.AsiaOceania;
            return true;
        }

        // Asia - Singapore
        if (o1 == 128 && o2 == 116 && o3 >= 84 && o3 <= 85)
        {
            city = "Singapura";
            country = "Singapura";
            countryCode = "SG";
            regionKey = RegionCatalog.AsiaOceania;
            return true;
        }

        // General fallback for Roblox AS22697 block
        if (o1 == 128 && o2 == 116)
        {
            country = "Estados Unidos";
            countryCode = "US";
            regionKey = RegionCatalog.NorthAmerica;
            return true;
        }

        return false;
    }

    public static ServerInfo? SelectBestLowPingServer(IEnumerable<ServerInfo> servers, int maxPingMs)
    {
        if (servers is null) return null;
        var limit = Math.Clamp(maxPingMs, 1, 1000);
        return servers
            .Where(server => server.Playing < server.MaxPlayers)
            .Where(server => server.PingMs is int ping && ping >= 0 && ping <= limit)
            .Where(server => string.Equals(server.RegionKey, RegionCatalog.SouthAmerica, StringComparison.OrdinalIgnoreCase))
            .OrderBy(server => server.PingMs)
            .ThenByDescending(server => server.MaxPlayers - server.Playing)
            .FirstOrDefault();
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Rikeoware/0.5");
        return client;
    }

    private static ServerInfo? Parse(JsonElement item)
    {
        if (!item.TryGetProperty("id", out var id)) return null;
        var created = item.TryGetProperty("created", out var createdValue) && DateTime.TryParse(createdValue.GetString(), out var date) ? date : (DateTime?)null;
        var rawRegion = ReadString(item, "region") ?? ReadString(item, "serverRegion") ?? ReadString(item, "location");
        var pingMs = item.TryGetProperty("ping", out var ping) && ping.TryGetInt32(out var pingValue) ? pingValue : (int?)null;
        var fps = item.TryGetProperty("fps", out var fpsVal) && fpsVal.TryGetDouble(out var fpsValue) ? fpsValue : (double?)null;

        string? region = null;
        string regionSource = "Não disponível";
        var confidence = RegionConfidence.Unknown;

        var normalized = RegionCatalog.Normalize(rawRegion);
        if (normalized != RegionCatalog.Unknown)
        {
            region = normalized;
            regionSource = "API da Roblox";
            confidence = RegionConfidence.High;
        }
        return new ServerInfo
        {
            Id = id.GetString() ?? string.Empty,
            Playing = ReadInt(item, "playing"),
            MaxPlayers = ReadInt(item, "maxPlayers"),
            PingMs = pingMs,
            Fps = fps,
            Region = region,
            RegionSource = regionSource,
            Confidence = confidence,
            RegionResolvedAt = region != null ? DateTime.UtcNow : null,
            CreatedAt = created
        };
    }

    private static int ReadInt(JsonElement item, string name) => item.TryGetProperty(name, out var value) && value.TryGetInt32(out var result) ? result : 0;
    private static string? ReadString(JsonElement item, string name) => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public async Task<ServerHopResult> HopToBestServerAsync(
        string placeId,
        ServerHopMode mode = ServerHopMode.SaoPauloLowestPing,
        string? currentJobId = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(placeId) || !long.TryParse(placeId, out _))
            return new ServerHopResult(false, "Informe um Place ID válido para procurar servidores.");

        try
        {
            var servers = await GetPublicServersAsync(placeId, maxServers: 150, sortOrder: "Asc", cancellationToken: cancellationToken).ConfigureAwait(false);
            if (servers.Count == 0)
                return new ServerHopResult(false, "Nenhum servidor público encontrado para esta experiência.");

            var candidates = servers
                .Where(s => s.Playing < s.MaxPlayers)
                .Where(s => string.IsNullOrWhiteSpace(currentJobId) || !string.Equals(s.Id, currentJobId, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (candidates.Count == 0)
                return new ServerHopResult(false, "Não há outros servidores disponíveis com vagas no momento.");

            var spCandidates = candidates.Where(s =>
                (!string.IsNullOrWhiteSpace(s.IpAddress) && s.IpAddress.StartsWith("128.116.86.")) ||
                (!string.IsNullOrWhiteSpace(s.CountryCode) && string.Equals(s.CountryCode, "BR", StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(s.Country) && s.Country.Contains("Brasil", StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(s.City) && s.City.Contains("Paulo", StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(s.Region) && s.Region.Contains("América do Sul", StringComparison.OrdinalIgnoreCase))
            ).ToList();

            ServerInfo selected;
            string feedback;

            if (spCandidates.Count > 0)
            {
                if (mode == ServerHopMode.SaoPauloLowestPlayers)
                {
                    selected = spCandidates
                        .OrderBy(s => s.Playing)
                        .ThenBy(s => s.RealPingMs ?? s.PingMs ?? 999)
                        .First();
                    feedback = $"Conectando ao servidor mais vazio de São Paulo ({selected.Playing}/{selected.MaxPlayers} jogadores)...";
                }
                else
                {
                    selected = spCandidates
                        .OrderBy(s => s.RealPingMs ?? s.PingMs ?? 999)
                        .ThenByDescending(s => s.Playing)
                        .First();
                    var pingText = (selected.RealPingMs ?? selected.PingMs) is { } p ? $"{p} ms" : "baixa latência";
                    feedback = $"Conectando ao melhor servidor de São Paulo ({pingText}, {selected.Playing}/{selected.MaxPlayers} jogadores)...";
                }
            }
            else
            {
                selected = candidates
                    .OrderBy(s => s.RealPingMs ?? s.PingMs ?? 999)
                    .ThenByDescending(s => s.Playing)
                    .First();
                feedback = $"Nenhum servidor em SP disponível no momento. Conectando na melhor rota global ({selected.RegionLabel})...";
            }

            var joinUrl = $"roblox://experiences/start?placeId={Uri.EscapeDataString(placeId)}&gameInstanceId={Uri.EscapeDataString(selected.Id)}";
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = joinUrl,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                log.Warning($"Falha ao iniciar protocolo roblox://: {ex.Message}");
                return new ServerHopResult(false, $"Não foi possível iniciar o Roblox ({ex.Message}).", selected, joinUrl);
            }

            return new ServerHopResult(true, feedback, selected, joinUrl);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            log.Warning($"Hop de servidor: erro ({ex.Message})");
            return new ServerHopResult(false, $"Erro ao buscar servidores: {ex.Message}");
        }
    }
}

public enum ServerHopMode
{
    SaoPauloLowestPing,
    SaoPauloLowestPlayers,
    WorldwideLowestPing
}

public sealed record ServerHopResult(bool Success, string Message, ServerInfo? Server = null, string? JoinUrl = null);
