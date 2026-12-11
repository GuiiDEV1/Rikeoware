using System.Text.Json;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class PresetService(JsonFileService json, LogService log, SettingsService settings)
{
    private readonly object _cacheGate = new();
    private List<Preset>? _catalogCache;
    private DateTime _catalogFileStampUtc = DateTime.MinValue;

    public IReadOnlyList<Preset> LoadAll()
    {
        var catalog = GetCatalog();
        var favorites = settings.Current.FavoritePresets;
        return catalog.Select(p => MarkFavorite(p, favorites)).ToList();
    }

    private List<Preset> GetCatalog()
    {
        var fileStamp = File.Exists(AppPaths.PresetsFile)
            ? File.GetLastWriteTimeUtc(AppPaths.PresetsFile)
            : DateTime.MinValue;
        lock (_cacheGate)
        {
            if (_catalogCache is not null && _catalogFileStampUtc == fileStamp)
                return _catalogCache;

            var presets = BuiltIn().ToList();
            presets.AddRange(LoadCommunity());
            LoadCustomInto(presets);
            _catalogCache = presets;
            _catalogFileStampUtc = fileStamp;
            return presets;
        }
    }

    private void LoadCustomInto(List<Preset> presets)
    {
        if (!File.Exists(AppPaths.PresetsFile)) return;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(AppPaths.PresetsFile));
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return;
            foreach (var item in doc.RootElement.EnumerateObject())
            {
                var root = item.Value;
                var flags = new Dictionary<string, string>();
                if (root.TryGetProperty("flags", out var node) && node.ValueKind == JsonValueKind.Array)
                    foreach (var flag in node.EnumerateArray())
                        if (flag.TryGetProperty("name", out var name) && flag.TryGetProperty("value", out var value)) flags[name.GetString() ?? ""] = value.ToString();
                var preset = new Preset { Id = item.Name, Name = Read(root, "name", item.Name), Description = Read(root, "description", ""), Flags = flags, IsCustom = true, IsPublic = ReadBool(root, "is_public", false) };
                presets.Add(preset);
            }
        }
        catch (Exception ex) { log.Warning($"Não foi possível ler presets personalizados: {ex.Message}"); }
    }

    public void InvalidateCatalog() { lock (_cacheGate) _catalogCache = null; }
    public void Reload() => InvalidateCatalog();

    public void ToggleFavorite(Preset preset)
    {
        var key = preset.Id ?? preset.Name;
        if (!settings.Current.FavoritePresets.Add(key)) settings.Current.FavoritePresets.Remove(key);
        settings.Save();
    }

    private static Preset MarkFavorite(Preset preset, ISet<string> favorites) => new()
    {
        Id = preset.Id,
        Name = preset.Name,
        Description = preset.Description,
        Icon = preset.Icon,
        Flags = preset.Flags,
        IsCustom = preset.IsCustom,
        IsPublic = preset.IsPublic,
        IsFavorite = favorites.Contains(preset.Id ?? preset.Name) || favorites.Contains(preset.Name)
    };

    public void SaveCustom(Preset preset)
    {
        var all = json.Load(AppPaths.PresetsFile, new Dictionary<string, object?>());
        var key = preset.Id;
        if (string.IsNullOrWhiteSpace(key))
        {
            key = all.FirstOrDefault(pair => pair.Value is JsonElement root &&
                root.TryGetProperty("name", out var name) &&
                string.Equals(name.GetString(), preset.Name, StringComparison.OrdinalIgnoreCase)).Key;
        }
        key = string.IsNullOrWhiteSpace(key) ? Guid.NewGuid().ToString("N") : key;
        all[key] = new { id = key, name = preset.Name, description = preset.Description, is_public = preset.IsPublic, flags = preset.Flags.Select(x => new { name = x.Key, value = x.Value, type = "string", enabled = true }) };
        json.Save(AppPaths.PresetsFile, all);
        InvalidateCatalog();
    }

    public bool SetVisibility(Preset preset, bool isPublic)
    {
        if (!preset.IsCustom || string.IsNullOrWhiteSpace(preset.Id)) return false;
        var all = json.Load(AppPaths.PresetsFile, new Dictionary<string, object?>());
        if (!all.TryGetValue(preset.Id, out var raw) || raw is not JsonElement root || root.ValueKind != JsonValueKind.Object) return false;
        var flags = new Dictionary<string, string>();
        if (root.TryGetProperty("flags", out var node) && node.ValueKind == JsonValueKind.Array)
            foreach (var flag in node.EnumerateArray())
                if (flag.TryGetProperty("name", out var name) && flag.TryGetProperty("value", out var value)) flags[name.GetString() ?? ""] = value.ToString();
        all[preset.Id] = new { id = preset.Id, name = preset.Name, description = preset.Description, is_public = isPublic, flags = flags.Select(x => new { name = x.Key, value = x.Value, type = "string", enabled = true }) };
        json.Save(AppPaths.PresetsFile, all);
        preset.IsPublic = isPublic;
        InvalidateCatalog();
        return true;
    }

    public bool DeleteCustom(Preset preset)
    {
        var all = json.Load(AppPaths.PresetsFile, new Dictionary<string, object?>());
        var key = !string.IsNullOrWhiteSpace(preset.Id)
            ? preset.Id
            : all.FirstOrDefault(pair => pair.Value is JsonElement root &&
                root.TryGetProperty("name", out var name) &&
                string.Equals(name.GetString(), preset.Name, StringComparison.OrdinalIgnoreCase)).Key;
        if (string.IsNullOrWhiteSpace(key) || !all.Remove(key)) return false;
        json.Save(AppPaths.PresetsFile, all);
        InvalidateCatalog();
        return true;
    }

    private static string Read(JsonElement element, string name, string fallback) => element.TryGetProperty(name, out var value) ? value.GetString() ?? fallback : fallback;
    private static bool ReadBool(JsonElement element, string name, bool fallback) => element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : fallback;
    private static IEnumerable<Preset> LoadCommunity()
    {
        try
        {
            var assembly = typeof(PresetService).Assembly;
            var resource = assembly.GetManifestResourceNames().FirstOrDefault(name => name.EndsWith("community_flags.json", StringComparison.OrdinalIgnoreCase));
            if (resource is null) return [];
            using var stream = assembly.GetManifestResourceStream(resource);
            using var document = JsonDocument.Parse(stream!);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return [];
            var result = new List<Preset>();
            foreach (var item in document.RootElement.EnumerateArray())
            {
                var flags = new Dictionary<string, string>();
                if (item.TryGetProperty("flags", out var values) && values.ValueKind == JsonValueKind.Array)
                    foreach (var flag in values.EnumerateArray()) if (flag.TryGetProperty("name", out var name) && flag.TryGetProperty("value", out var value)) flags[name.GetString() ?? ""] = value.ToString();
                result.Add(new Preset { Name = Read(item, "title", "Preset da comunidade"), Description = Read(item, "description", ""), Icon = "Community", Flags = flags });
            }
            return result;
        }
        catch { return []; }
    }
    private static IEnumerable<Preset> BuiltIn() =>
    [
        new Preset { Name = "Ultra FPS Boost", Description = "Reduz efeitos, sombras e telemetria para desempenho competitivo.", Icon = "◆", Flags = new() { ["DFIntTextureQualityOverride"] = "1", ["DFFlagTextureQualityOverrideEnabled"] = "true", ["FFlagDisablePostFx"] = "true", ["FFlagDebugDisableTelemetry"] = "true", ["FFlagDebugDisplayFPS"] = "true" } },
        new Preset { Name = "Lowest Input Lag", Description = "Otimiza a fila de renderização para a menor latência possível.", Icon = "◈", Flags = new() { ["FFlagTaskSchedulerLimitTargetFpsTo2402"] = "false", ["DFIntMaxFrameBufferSize"] = "1", ["FFlagDebugDisableTelemetry"] = "true" } },
        new Preset { Name = "Ultra Graphics", Description = "Prioriza texturas, sombras e iluminação para uma apresentação cinematográfica.", Icon = "✦", Flags = new() { ["DFFlagTextureQualityOverrideEnabled"] = "true", ["DFIntTextureQualityOverride"] = "3", ["FIntRenderShadowMapBias"] = "100" } }
    ];
}
