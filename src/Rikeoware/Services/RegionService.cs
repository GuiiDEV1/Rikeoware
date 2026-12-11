using System.Text.Json;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class RegionService(LogService log, RobloxLogService robloxLogs) : IDisposable
{
    private readonly CancellationTokenSource _stopping = new();
    private readonly HttpClient _client = CreateClient();
    private readonly Dictionary<string, (ServerLocation Location, DateTime Expires)> _cache = new(StringComparer.OrdinalIgnoreCase);
    private Task? _loop;
    private string? _lastIp;
    private Func<bool>? _isStreaming;
    public ServerLocation Current { get; private set; } = ServerLocation.Offline;
    public event EventHandler<ServerLocation>? LocationChanged;

    public void Start(Func<bool>? enabled = null, Func<bool>? isStreaming = null)
    {
        _isStreaming = isStreaming;
        if (_loop is { IsCompleted: false }) return;
        _loop = Task.Run(async () =>
        {
            while (!_stopping.IsCancellationRequested)
            {
                try
                {
                    var state = await robloxLogs.ReadLatestAsync(_stopping.Token);
                    if (!string.IsNullOrEmpty(state.ServerIp))
                    {
                        if (state.ServerIp != _lastIp || Current.State != "Connected")
                        {
                            if (await ResolveAsync(state.ServerIp, _stopping.Token))
                            {
                                _lastIp = state.ServerIp;
                            }
                        }
                    }
                    else if (!state.IsActive && string.IsNullOrEmpty(state.ServerIp))
                    {
                        _lastIp = null;
                        Set(ServerLocation.Offline);
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex) { log.Warning($"Detecção de região indisponível: {ex.Message}"); }
                var interval = _isStreaming?.Invoke() == true ? TimeSpan.FromSeconds(15) : TimeSpan.FromSeconds(5);
                await Task.Delay(interval, _stopping.Token);
            }
        }, _stopping.Token);
    }

    public async Task<bool> ResolveAsync(string ip, CancellationToken cancellationToken = default)
    {
        if (_cache.TryGetValue(ip, out var cached) && cached.Expires > DateTime.UtcNow)
        {
            Set(cached.Location);
            return true;
        }

        // 1. Instant check against known Roblox datacenters (São Paulo, Chicago, Ashburn, Frankfurt, etc.)
        if (ServerBrowserService.TryResolveRobloxDatacenter(ip, out var dcCity, out var dcCountry, out var dcCountryCode, out var dcRegionKey))
        {
            var dcLocation = new ServerLocation(
                ip,
                dcCountry,
                dcCountryCode,
                dcCity,
                "Connected",
                dcRegionKey,
                "Datacenter Roblox",
                RegionConfidence.High,
                DateTime.UtcNow);
            Set(dcLocation);
            _cache[ip] = (dcLocation, DateTime.UtcNow.AddHours(2));
            log.Info($"Região do servidor: {dcLocation.Display} ({dcLocation.RegionLabel}) via Datacenter Roblox.");
            return true;
        }

        // 2. Resolve through multiple providers if not in known datacenter list
        var providers = new Func<CancellationToken, Task<GeoLookup?>>[]
        {
            token => ResolveIpWhoAsync(_client, ip, token),
            token => ResolveIpInfoAsync(_client, ip, token),
            token => ResolveIpApiAsync(_client, ip, token)
        };

        var lookups = new List<GeoLookup>();
        foreach (var provider in providers)
        {
            try
            {
                var lookup = await provider(cancellationToken);
                if (lookup is not null) lookups.Add(lookup);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch { /* Try the next provider before reporting the location as unavailable. */ }
        }

        if (lookups.Count == 0)
        {
            var fallback = new ServerLocation(ip, "Servidor Roblox", "", ip, "Connected", RegionCatalog.Unknown, "IP direto", RegionConfidence.Low, DateTime.UtcNow);
            Set(fallback);
            _cache[ip] = (fallback, DateTime.UtcNow.AddMinutes(5));
            log.Info($"Servidor conectado: {ip} (Localização geográfica não confirmada).");
            return true;
        }

        var consensus = RegionConsensus.Resolve(lookups.Select(x => x.CountryCode));
        var bestLookup = lookups.FirstOrDefault(x => RegionCatalog.FromCountryCode(x.CountryCode) == consensus.RegionKey) ?? lookups[0];
        var sources = string.Join(" + ", lookups.Select(x => x.Source).Distinct(StringComparer.OrdinalIgnoreCase));
        var sourceLabel = consensus.IsConfirmed
            ? sources
            : consensus.Confidence == RegionConfidence.Medium
                ? $"Fonte única: {sources}"
                : consensus.Confidence == RegionConfidence.Low
                    ? $"Fontes divergentes: {sources}"
                    : $"Sem região confirmada: {sources}";
        var location = new ServerLocation(ip, bestLookup.Country, bestLookup.CountryCode, bestLookup.City, "Connected", consensus.RegionKey, sourceLabel, consensus.Confidence, DateTime.UtcNow);
        Set(location);
        _cache[ip] = (location, DateTime.UtcNow.AddMinutes(15));
        log.Info($"Região do servidor: {Current.RegionLabel} ({Current.Confidence}) via {Current.RegionSource}.");
        return true;
    }

    private static async Task<GeoLookup?> ResolveIpWhoAsync(HttpClient client, string ip, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync($"https://ipwho.is/{Uri.EscapeDataString(ip)}", cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = document.RootElement;
        if (!root.TryGetProperty("success", out var success) || !success.GetBoolean()) return null;
        return new GeoLookup("ipwho.is", Read(root, "country", "Desconhecido"), Read(root, "country_code", ""), Read(root, "city", "Desconhecida"));
    }

    private static async Task<GeoLookup?> ResolveIpInfoAsync(HttpClient client, string ip, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync($"https://ipinfo.io/{Uri.EscapeDataString(ip)}/json", cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = document.RootElement;
        var country = Read(root, "country", "");
        var city = Read(root, "city", "");
        if (string.IsNullOrWhiteSpace(country) || string.IsNullOrWhiteSpace(city)) return null;
        return new GeoLookup("ipinfo.io", country, country, city);
    }

    private static async Task<GeoLookup?> ResolveIpApiAsync(HttpClient client, string ip, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync($"http://ip-api.com/json/{Uri.EscapeDataString(ip)}?fields=status,country,countryCode,city,query", cancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = document.RootElement;
        if (!root.TryGetProperty("status", out var status) || status.GetString() != "success") return null;
        return new GeoLookup("ip-api.com", Read(root, "country", "Desconhecido"), Read(root, "countryCode", ""), Read(root, "city", "Desconhecida"));
    }
    private sealed record GeoLookup(string Source, string Country, string CountryCode, string City);
    private static string Read(JsonElement root, string name, string fallback) => root.TryGetProperty(name, out var value) ? value.GetString() ?? fallback : fallback;
    private void Set(ServerLocation location) { if (Current == location) return; Current = location; LocationChanged?.Invoke(this, location); }
    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Rikeoware/2.0");
        return client;
    }

    public void Dispose() { _stopping.Cancel(); try { _loop?.Wait(TimeSpan.FromSeconds(1)); } catch { } _client.Dispose(); _stopping.Dispose(); }
}
