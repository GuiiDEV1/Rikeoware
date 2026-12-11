using System.Collections.ObjectModel;
using System.Text.Json;
using Rikeoware.Core.Abstractions;
using Rikeoware.Core.Models;

namespace Rikeoware.Core.Services;

public sealed class FastFlagService
{
    private readonly JsonFileService _json;
    private readonly LogService _log;

    public ObservableCollection<FastFlag> Flags { get; } = new();

    public FastFlagService(JsonFileService json, LogService log)
    {
        _json = json;
        _log = log;
        Load();
    }

    public void Load()
    {
        Flags.Clear();
        var items = _json.Load(AppPaths.FlagsFile, new List<FastFlag>());
        if (items.Count == 0)
        {
            items = DefaultFlags();
            _json.Save(AppPaths.FlagsFile, items);
        }
        foreach (var item in items) Flags.Add(item);
    }

    public void Save() => _json.Save(AppPaths.FlagsFile, Flags.ToList());

    public void DisableAll()
    {
        foreach (var f in Flags) f.Enabled = false;
        Save();
    }

    public void EnableAll()
    {
        foreach (var f in Flags) f.Enabled = true;
        Save();
    }

    public void SetFlags(Dictionary<string, string> flags)
    {
        Flags.Clear();
        foreach (var (k, v) in flags)
        {
            Flags.Add(new FastFlag
            {
                Name = k,
                Value = v,
                Type = InferType(k, v),
                Enabled = true
            });
        }
        Save();
    }

    public IReadOnlyDictionary<string, object> ActiveValues(bool blockTelemetry)
    {
        var dict = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Flags.Where(x => x.Enabled && !string.IsNullOrWhiteSpace(x.Name)))
        {
            dict[f.Name] = f.ConvertedValue;
        }

        if (blockTelemetry)
        {
            dict["FFlagDebugDisableTelemetry"] = true;
            dict["FFlagEnableTelemetryV2"] = false;
        }
        return dict;
    }

    private static string InferType(string name, string value)
    {
        if (name.StartsWith("FFlag", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("DFFlag", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("false", StringComparison.OrdinalIgnoreCase))
            return "bool";

        if (name.StartsWith("FInt", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("DFInt", StringComparison.OrdinalIgnoreCase) ||
            int.TryParse(value, out _))
            return "int";

        if (name.StartsWith("FFloat", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("DFFloat", StringComparison.OrdinalIgnoreCase) ||
            float.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out _))
            return "float";

        return "string";
    }

    private static List<FastFlag> DefaultFlags() => new()
    {
        new FastFlag { Name = "DFIntTaskSchedulerTargetFps", Value = "9999", Type = "int", Enabled = true },
        new FastFlag { Name = "FFlagDebugDisplayFPS", Value = "true", Type = "bool", Enabled = true },
        new FastFlag { Name = "FFlagDebugSkyGray", Value = "true", Type = "bool", Enabled = true },
        new FastFlag { Name = "FFlagDisablePostFx", Value = "true", Type = "bool", Enabled = true },
        new FastFlag { Name = "DFIntDebugFRMQualityLevelOverride", Value = "1", Type = "int", Enabled = true },
        new FastFlag { Name = "DFFlagTextureQualityOverrideEnabled", Value = "true", Type = "bool", Enabled = true },
        new FastFlag { Name = "DFIntTextureQualityOverride", Value = "1", Type = "int", Enabled = true },
        new FastFlag { Name = "FIntRenderShadowIntensity", Value = "0", Type = "int", Enabled = true },
        new FastFlag { Name = "FIntDebugForceMSAASamples", Value = "0", Type = "int", Enabled = true },
        new FastFlag { Name = "FIntSSAO", Value = "0", Type = "int", Enabled = true }
    };
}

public sealed class PresetService
{
    private readonly JsonFileService _json;
    private readonly LogService _log;

    public PresetService(JsonFileService json, LogService log)
    {
        _json = json;
        _log = log;
    }

    public IReadOnlyList<Preset> LoadAll()
    {
        var presets = BuiltIn().ToList();
        presets.AddRange(LoadCommunity());

        if (!File.Exists(AppPaths.PresetsFile)) return presets;
        try
        {
            var custom = _json.Load(AppPaths.PresetsFile, new List<Preset>());
            presets.AddRange(custom);
        }
        catch (Exception ex)
        {
            _log.Warning($"Não foi possível carregar presets customizados: {ex.Message}");
        }
        return presets;
    }

    public void SaveCustom(Preset preset)
    {
        var list = _json.Load(AppPaths.PresetsFile, new List<Preset>());
        list.Add(preset);
        _json.Save(AppPaths.PresetsFile, list);
    }

    private static IEnumerable<Preset> BuiltIn() => new[]
    {
        new Preset
        {
            Name = "Ultra FPS (Potato / Smooth)",
            Description = "Nível máximo de FPS, texturas lisas, céu cinza e shaders desativados.",
            Icon = "Zap",
            Flags = new Dictionary<string, string>
            {
                ["DFIntTaskSchedulerTargetFps"] = "9999",
                ["FFlagDebugDisplayFPS"] = "true",
                ["FFlagDebugSkyGray"] = "true",
                ["FFlagDisablePostFx"] = "true",
                ["DFIntDebugFRMQualityLevelOverride"] = "1",
                ["DFFlagTextureQualityOverrideEnabled"] = "true",
                ["DFIntTextureQualityOverride"] = "0",
                ["FStringTerrainMaterialTable2022"] = "{\"materials\": [{\"name\": \"Air\"}]}",
                ["FStringTerrainMaterialTablePre2022"] = "{\"materials\": [{\"name\": \"Air\"}]}",
                ["FFlagSmoothClusterFixDanglingMaterialTable"] = "True",
                ["FIntDebugTextureManagerSkipMips"] = "2147483647",
                ["DFIntDebugLimitMinTextureResolutionWhenSkipMips"] = "0",
                ["FIntRenderShadowIntensity"] = "0",
                ["FIntDebugForceMSAASamples"] = "0",
                ["FIntSSAO"] = "0",
                ["FRMMinGrassDistance"] = "0",
                ["FRMMaxGrassDistance"] = "0"
            }
        },
        new Preset
        {
            Name = "Competitivo (Zero Delay / Low Latency)",
            Description = "Destravamento de taxa de quadros e redução extrema de atraso visual.",
            Icon = "Crosshair",
            Flags = new Dictionary<string, string>
            {
                ["DFIntTaskSchedulerTargetFps"] = "9999",
                ["FFlagDebugDisplayFPS"] = "true",
                ["FFlagDisablePostFx"] = "true",
                ["DFIntDebugFRMQualityLevelOverride"] = "1",
                ["DFFlagTextureQualityOverrideEnabled"] = "true",
                ["DFIntTextureQualityOverride"] = "1",
                ["FIntRenderShadowIntensity"] = "0"
            }
        },
        new Preset
        {
            Name = "Qualidade Gráfica Máxima",
            Description = "Renderização máxima, sombras de alta fidelidade e MSAA 4x.",
            Icon = "Eye",
            Flags = new Dictionary<string, string>
            {
                ["DFIntTaskSchedulerTargetFps"] = "9999",
                ["DFIntDebugFRMQualityLevelOverride"] = "21",
                ["FIntDebugForceMSAASamples"] = "4",
                ["FIntRenderShadowIntensity"] = "100"
            }
        }
    };

    private static IEnumerable<Preset> LoadCommunity()
    {
        try
        {
            var assembly = typeof(PresetService).Assembly;
            var resource = assembly.GetManifestResourceNames().FirstOrDefault(name => name.EndsWith("community_flags.json", StringComparison.OrdinalIgnoreCase));
            if (resource is null) return [];
            using var stream = assembly.GetManifestResourceStream(resource);
            if (stream is null) return [];
            using var document = JsonDocument.Parse(stream);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return [];
            var result = new List<Preset>();
            foreach (var item in document.RootElement.EnumerateArray())
            {
                var flags = new Dictionary<string, string>();
                if (item.TryGetProperty("flags", out var values) && values.ValueKind == JsonValueKind.Array)
                {
                    foreach (var flag in values.EnumerateArray())
                    {
                        if (flag.TryGetProperty("name", out var name) && flag.TryGetProperty("value", out var value))
                            flags[name.GetString() ?? ""] = value.ToString();
                    }
                }
                var title = item.TryGetProperty("title", out var t) ? t.GetString() ?? "Preset Comunidade" : "Preset Comunidade";
                var desc = item.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "";
                result.Add(new Preset { Name = title, Description = desc, Icon = "Community", Flags = flags });
            }
            return result;
        }
        catch { return []; }
    }
}

public sealed class WatchdogService : IDisposable
{
    private readonly IRobloxPlatform _roblox;
    private readonly FastFlagService _flags;
    private readonly SettingsService _settings;
    private readonly LogService _log;
    private readonly CancellationTokenSource _cts = new();
    private DateTime _lastApply = DateTime.MinValue;

    public WatchdogService(IRobloxPlatform roblox, FastFlagService flags, SettingsService settings, LogService log)
    {
        _roblox = roblox;
        _flags = flags;
        _settings = settings;
        _log = log;
        Task.Run(RunLoopAsync);
    }

    private async Task RunLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var interval = TimeSpan.FromSeconds(Math.Clamp(_settings.Current.WatchdogInterval, 1, 60));
                if (_settings.Current.EnforceAllFlags && _roblox.IsRunning && DateTime.UtcNow - _lastApply >= interval)
                {
                    var activeFlags = _flags.Flags.Where(x => x.Enabled).ToList();
                    if (activeFlags.Count > 0)
                    {
                        var outcome = _roblox.ApplyFastFlags(
                            _flags.ActiveValues(_settings.Current.BlockTelemetry),
                            activeFlags,
                            _settings.Current.DfLock,
                            _settings.Current.SafeMode
                        );
                        if (outcome.Success) _lastApply = DateTime.UtcNow;
                    }
                }
                await Task.Delay(TimeSpan.FromSeconds(1), _cts.Token);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _log.Warning($"Watchdog falhou: {ex.Message}");
                await Task.Delay(TimeSpan.FromSeconds(5), _cts.Token);
            }
        }
    }

    public void Dispose() => _cts.Cancel();
}
