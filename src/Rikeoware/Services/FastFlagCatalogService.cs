using System.IO;
using System.Text.Json;

namespace Rikeoware.Services;

public enum FlagCatalogState
{
    Unverified,
    Known,
    Missing
}

public sealed record FlagCatalogSnapshot(string? Version, IReadOnlySet<string> Names, DateTime FetchedUtc);

/// <summary>
/// Mirrors the FastFlag list that ships with each Roblox client build so the
/// editor can tell whether a saved flag still exists. Names that are absent from
/// the current build are silently ignored by the engine, which is the usual
/// reason a flag "stops working" after an update.
/// </summary>
public sealed class FastFlagCatalogService(LogService log)
{
    private static readonly Uri[] Sources =
    [
        new("https://raw.githubusercontent.com/MaximumADHD/Roblox-Client-Tracker/roblox/FVariables.txt"),
        new("https://raw.githubusercontent.com/MaximumADHD/Roblox-Client-Tracker/main/FVariables.txt")
    ];

    private static readonly HttpClient Client = CreateClient();
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromHours(12);

    public FlagCatalogSnapshot? Current { get; private set; }
    public bool IsReady => Current is not null;
    public bool IsFetching { get; private set; }
    public string? LastError { get; private set; }

    /// <summary>Names the engine registered in the live FFlagList map but that
    /// FVariables.txt does not list (dynamic DF flags). Kept separately so a
    /// catalog refresh never wipes them.</summary>
    private readonly HashSet<string> _liveNames = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _catalogRawNames = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _catalogCleanKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _mergeGate = new();

    public event EventHandler? Updated;

    private static string CacheFile(string? version) =>
        Path.Combine(AppPaths.DataDirectory, "catalog", $"fflags-{(string.IsNullOrWhiteSpace(version) ? "latest" : version)}.json");

    /// <summary>Loads a cached snapshot if it is fresh; never blocks on the network.</summary>
    public FlagCatalogSnapshot? TryLoadCached(string? version)
    {
        var file = CacheFile(version);
        if (!File.Exists(file)) return null;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            var root = document.RootElement;
            if (!root.TryGetProperty("names", out var names) || names.ValueKind != JsonValueKind.Array) return null;
            var fetched = root.TryGetProperty("fetched_utc", out var fetchedNode) && fetchedNode.TryGetDateTime(out var parsed)
                ? parsed.ToUniversalTime()
                : File.GetLastWriteTimeUtc(file);
            if (DateTime.UtcNow - fetched > CacheLifetime) return null;
            var set = names.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.String)
                .Select(item => item.GetString()!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (set.Count == 0) return null;

            var live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty("live", out var liveProp) && liveProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in liveProp.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String) live.Add(item.GetString()!);
                }
            }

            var union = new HashSet<string>(set, StringComparer.OrdinalIgnoreCase);
            union.UnionWith(live);
            lock (_mergeGate)
            {
                Current = new FlagCatalogSnapshot(version, union, fetched);
                _liveNames.Clear();
                _liveNames.UnionWith(live);
                _catalogRawNames = set;
                _catalogCleanKeys = set.Select(MemoryService.CleanFlagName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            }
            return Current;
        }
        catch (Exception ex)
        {
            log.Warning($"Catálogo: cache ilegível ({ex.Message}).");
            return null;
        }
    }

    public async Task<bool> RefreshAsync(string? version, bool force = false, CancellationToken cancellationToken = default)
    {
        if (IsFetching) return false;
        IsFetching = true;
        LastError = null;
        try
        {
            if (!force)
            {
                var cached = TryLoadCached(version);
                if (cached is not null)
                {
                    Updated?.Invoke(this, EventArgs.Empty);
                    return true;
                }
            }

            foreach (var source in Sources)
            {
                try
                {
                    using var response = await Client.GetAsync(source, cancellationToken);
                    if (!response.IsSuccessStatusCode)
                    {
                        LastError = $"HTTP {(int)response.StatusCode}";
                        continue;
                    }

                    var body = await response.Content.ReadAsStringAsync(cancellationToken);
                    var names = ExtractFlagNames(body);
                    if (names.Count == 0)
                    {
                        LastError = "Lista de flags vazia.";
                        continue;
                    }

                    var union = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
                    lock (_mergeGate)
                    {
                        union.UnionWith(_liveNames);
                        _catalogRawNames = names;
                        _catalogCleanKeys = names.Select(MemoryService.CleanFlagName).ToHashSet(StringComparer.OrdinalIgnoreCase);
                        var snapshot = new FlagCatalogSnapshot(version, union, DateTime.UtcNow);
                        SaveCache(version, snapshot, names);
                        Current = snapshot;
                    }
                    log.Info($"Catálogo: {names.Count} FastFlags conhecidas carregadas para {version ?? "versão atual"} ({_liveNames.Count} nomes dinâmicos do mapa vivo).");
                    Updated?.Invoke(this, EventArgs.Empty);
                    return true;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException)
                {
                    LastError = ex.Message;
                    log.Warning($"Catálogo: falha ao consultar {source.Host} ({ex.Message}).");
                }
            }
            return false;
        }
        finally
        {
            IsFetching = false;
        }
    }

    public FlagCatalogState Classify(string flagName)
    {
        var catalog = Current;
        if (catalog is null || string.IsNullOrWhiteSpace(flagName)) return FlagCatalogState.Unverified;
        var raw = flagName.Trim();
        if (catalog.Names.Contains(raw)) return FlagCatalogState.Known;
        // The live map stores names without the DF/FF prefix.
        var clean = MemoryService.CleanFlagName(raw);
        return catalog.Names.Contains(clean) ? FlagCatalogState.Known : FlagCatalogState.Missing;
    }

    /// <summary>
    /// Adds names discovered in the live FFlagList map to the catalog cache so
    /// dynamically registered flags stay visible in the browser even before
    /// the game is running next session. Names already covered by the
    /// downloaded catalog are ignored.
    /// </summary>
    public int MergeLiveNames(IEnumerable<string> names)
    {
        var candidates = names
            .Where(name => !string.IsNullOrWhiteSpace(name) && name.Length <= 200)
            .Select(name => name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (candidates.Length == 0) return 0;

        lock (_mergeGate)
        {
            // The watchdog can enumerate the map before the UI opens the
            // catalog tab; load the cached snapshot instead of dropping names.
            if (Current is null) TryLoadCached(null);
            if (Current is null) return 0;

            var additions = new List<string>();
            foreach (var candidate in candidates)
            {
                var clean = MemoryService.CleanFlagName(candidate);
                if (Current.Names.Contains(candidate) || _catalogCleanKeys.Contains(clean)) continue;
                if (!_liveNames.Add(clean)) continue;
                additions.Add(clean);
            }
            if (additions.Count == 0) return 0;

            var union = new HashSet<string>(Current.Names, StringComparer.OrdinalIgnoreCase);
            union.UnionWith(additions);
            var snapshot = new FlagCatalogSnapshot(Current.Version, union, Current.FetchedUtc);
            SaveCache(Current.Version, snapshot, _catalogRawNames);
            Current = snapshot;
            log.Info($"Catálogo: {additions.Count} nome(s) dinâmico(s) do mapa vivo adicionados ({_liveNames.Count} no total).");
            Updated?.Invoke(this, EventArgs.Empty);
            return additions.Count;
        }
    }

    private static HashSet<string> ExtractFlagNames(string body)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawLine in body.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            // FVariables.txt prefixes each entry with its type, e.g. "[C++] DFFlagFoo".
            if (line[0] == '[')
            {
                var close = line.IndexOf(']');
                if (close < 0) continue;
                line = line[(close + 1)..].Trim();
            }

            if (line.Length == 0) continue;
            if (!char.IsLetter(line[0]) || line.Any(ch => !char.IsLetterOrDigit(ch) && ch != '_')) continue;
            result.Add(line);
        }
        return result;
    }

    private void SaveCache(string? version, FlagCatalogSnapshot snapshot, IReadOnlyCollection<string> baseNames)
    {
        try
        {
            var file = CacheFile(version);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var data = new
            {
                version = snapshot.Version,
                fetched_utc = snapshot.FetchedUtc,
                names = baseNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray(),
                live = _liveNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray()
            };
            File.WriteAllText(file, JsonSerializer.Serialize(data));
        }
        catch { }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Rikeoware-Catalog/1.0");
        return client;
    }
}
