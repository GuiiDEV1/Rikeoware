using System.Collections.ObjectModel;
using System.Text.Json;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class FastFlagService(JsonFileService json, LogService log, string? storagePath = null)
{
    private readonly string _storagePath = storagePath ?? AppPaths.FlagsFile;
    public ObservableCollection<FastFlag> Flags { get; } = [];

    public void Load()
    {
        Flags.Clear();
        if (!File.Exists(_storagePath)) return;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(_storagePath));
            if (document.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in document.RootElement.EnumerateArray())
                {
                    if (!item.TryGetProperty("name", out var name)) continue;
                    Flags.Add(new FastFlag
                    {
                        Name = name.GetString() ?? string.Empty,
                        Value = item.TryGetProperty("value", out var value) ? value.ToString() : string.Empty,
                        Type = item.TryGetProperty("type", out var type) ? type.GetString() ?? "String" : "String",
                        Enabled = !item.TryGetProperty("enabled", out var enabled) || enabled.GetBoolean(),
                        Bind = item.TryGetProperty("bind", out var bind) && bind.ValueKind == JsonValueKind.String ? bind.GetString() : null,
                        UnapplyBind = item.TryGetProperty("unapply_bind", out var unapply) && unapply.ValueKind == JsonValueKind.String ? unapply.GetString() : null,
                        CycleStates = item.TryGetProperty("cycle_states", out var cycle) && cycle.ValueKind == JsonValueKind.Array
                            ? cycle.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString() ?? string.Empty).Where(x => !string.IsNullOrWhiteSpace(x)).ToList()
                            : [],
                        PulseEnabled = item.TryGetProperty("pulse_enabled", out var pulse) && pulse.ValueKind == JsonValueKind.True,
                        PulseIntervalMs = item.TryGetProperty("pulse_interval_ms", out var interval) && interval.TryGetInt32(out var intervalValue) ? intervalValue : 50,
                        PulseReturnIntervalMs = item.TryGetProperty("pulse_return_interval_ms", out var returnInterval) && returnInterval.TryGetInt32(out var returnIntervalValue) ? returnIntervalValue : 1
                    });
                }
            }
            else if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in document.RootElement.EnumerateObject())
                    Flags.Add(new FastFlag { Name = property.Name, Value = property.Value.ToString(), Type = InferType(property.Value) });
            }
        }
        catch (Exception ex) { log.Warning($"Não foi possível ler FastFlags: {ex.Message}"); }
    }

    public void Save()
    {
        var data = Flags.Select(flag => new Dictionary<string, object?>
        {
            ["name"] = flag.Name, ["value"] = flag.Value, ["type"] = flag.Type.ToLowerInvariant(), ["enabled"] = flag.Enabled, ["bind"] = flag.Bind, ["unapply_bind"] = flag.UnapplyBind, ["cycle_states"] = flag.CycleStates, ["pulse_enabled"] = flag.PulseEnabled, ["pulse_interval_ms"] = flag.PulseIntervalMs, ["pulse_return_interval_ms"] = flag.PulseReturnIntervalMs
        }).ToList();
        json.Save(_storagePath, data);
    }

    public void Add(string name, string value, string type = "String")
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("O nome do FastFlag é obrigatório.");
        var normalizedValue = NormalizeValue(value, type);
        var current = Flags.FirstOrDefault(x => x.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (current is not null) { current.Value = normalizedValue; current.Type = type; current.Enabled = true; return; }
        Flags.Add(new FastFlag { Name = name.Trim(), Value = normalizedValue, Type = type });
    }

    public Dictionary<string, object> ActiveValues(bool blockTelemetry = false, bool multiInstance = false)
    {
        var values = Flags.Where(x => x.Enabled).ToDictionary(x => x.Name, x => ConvertValue(x.Value, x.Type), StringComparer.Ordinal);
        if (blockTelemetry)
        {
            values.TryAdd("FFlagEnableTelemetryV2", false);
            values.TryAdd("DFIntTelemetryReportingRate", 0);
            values.TryAdd("FFlagLogBrowserTracker", false);
            values.TryAdd("FFlagDebugDisableTelemetry", true);
        }
        if (multiInstance)
        {
            values.TryAdd("FFlagEnableWindowsAppReloadCheck", false);
            values.TryAdd("FFlagEnableLocalLaunchNoReload", false);
            values.TryAdd("FFlagEnableNoReloadTrayWithWebPlayELT", false);
            values.TryAdd("FFlagEnableNoReloadTTIFlow", false);
        }
        return values;
    }

    public void Clear() => Flags.Clear();
    public void DisableAll()
    {
        foreach (var flag in Flags) flag.Enabled = false;
        Save();
    }
    public bool ToggleBound(string bind)
    {
        var changed = false;
        foreach (var flag in Flags.Where(flag => flag.Enabled && string.Equals(flag.Bind, bind, StringComparison.OrdinalIgnoreCase) && flag.Type.Equals("Bool", StringComparison.OrdinalIgnoreCase)))
        {
            flag.Value = bool.TryParse(flag.Value, out var current) && current ? "false" : "true";
            changed = true;
        }
        if (changed) Save();
        return changed;
    }

    public void Replace(IEnumerable<KeyValuePair<string, string>> values)
    {
        Flags.Clear();
        foreach (var pair in values) Add(pair.Key, pair.Value, InferType(pair.Value));
    }

    public void ReplaceModels(IEnumerable<FastFlag> values)
    {
        Flags.Clear();
        foreach (var flag in values.Where(flag => !string.IsNullOrWhiteSpace(flag.Name)))
        {
            Flags.Add(new FastFlag
            {
                Name = flag.Name.Trim(),
                Value = flag.Value,
                Type = flag.Type,
                Enabled = flag.Enabled,
                Bind = flag.Bind,
                UnapplyBind = flag.UnapplyBind,
                CycleStates = [.. flag.CycleStates],
                PulseEnabled = flag.PulseEnabled,
                PulseIntervalMs = flag.PulseIntervalMs,
                PulseReturnIntervalMs = flag.PulseReturnIntervalMs,
                Source = "Perfil compartilhado"
            });
        }
    }

    public void Import(string fileName) => ImportJson(File.ReadAllText(fileName));

    public void ImportJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind == JsonValueKind.Object)
        {
            // Suporta formatos de presets compartilhados e exportações do Bloxstrap (ClientAppSettings)
            var targetElement = document.RootElement;
            if (targetElement.TryGetProperty("ClientAppSettings", out var clientAppSettings) && clientAppSettings.ValueKind == JsonValueKind.Object)
            {
                targetElement = clientAppSettings;
            }
            else if (targetElement.TryGetProperty("flags", out var sharedFlags) && sharedFlags.ValueKind == JsonValueKind.Object)
            {
                targetElement = sharedFlags;
            }
            else if (targetElement.TryGetProperty("fastflags", out var sharedFastFlags) && sharedFastFlags.ValueKind == JsonValueKind.Object)
            {
                targetElement = sharedFastFlags;
            }

            foreach (var property in targetElement.EnumerateObject())
            {
                Add(property.Name, property.Value.ToString(), InferType(property.Value));
            }
            return;
        }
        if (document.RootElement.ValueKind != JsonValueKind.Array) throw new InvalidDataException("O JSON deve conter um objeto ou lista de FastFlags.");
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (!item.TryGetProperty("name", out var name) || string.IsNullOrWhiteSpace(name.GetString())) continue;
            Add(name.GetString()!, item.TryGetProperty("value", out var value) ? value.ToString() : "", item.TryGetProperty("type", out var type) ? type.GetString() ?? "String" : "String");
        }
    }

    public void Export(string fileName) => json.Save(fileName, Flags.Select(flag => new Dictionary<string, object?> { ["name"] = flag.Name, ["value"] = flag.Value, ["type"] = flag.Type.ToLowerInvariant(), ["enabled"] = flag.Enabled, ["bind"] = flag.Bind, ["unapply_bind"] = flag.UnapplyBind, ["cycle_states"] = flag.CycleStates, ["pulse_enabled"] = flag.PulseEnabled, ["pulse_interval_ms"] = flag.PulseIntervalMs, ["pulse_return_interval_ms"] = flag.PulseReturnIntervalMs }).ToList());

    public static string NormalizeValue(string value, string type)
    {
        if (value is null) return string.Empty;
        var trimmed = value.Trim();
        var lowerType = type?.Trim().ToLowerInvariant() ?? "string";

        switch (lowerType)
        {
            case "bool" or "boolean":
                if (string.Equals(trimmed, "1", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(trimmed, "yes", StringComparison.OrdinalIgnoreCase))
                    return "true";
                if (string.Equals(trimmed, "0", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(trimmed, "false", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(trimmed, "no", StringComparison.OrdinalIgnoreCase))
                    return "false";
                return trimmed;

            case "int" or "integer":
                // Remove separadores de milhares ou espacos acidentais
                return trimmed.Replace(" ", string.Empty);

            case "float" or "double":
                // Converte virgula para ponto para garantir compatibilidade com invariant culture da engine C++
                return trimmed.Replace(',', '.').Replace(" ", string.Empty);

            default:
                return trimmed;
        }
    }

    public static bool ValidateValue(string value, string type, out string? errorMessage)
    {
        errorMessage = null;
        var normalized = NormalizeValue(value, type);
        var lowerType = type?.Trim().ToLowerInvariant() ?? "string";

        switch (lowerType)
        {
            case "bool" or "boolean":
                if (bool.TryParse(normalized, out _) || normalized is "0" or "1") return true;
                errorMessage = "Valor booleano invalido (use true ou false).";
                return false;

            case "int" or "integer":
                if (long.TryParse(normalized, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out _)) return true;
                errorMessage = "Valor inteiro invalido (deve ser um numero inteiro).";
                return false;

            case "float" or "double":
                if (double.TryParse(normalized, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _)) return true;
                errorMessage = "Valor decimal invalido (deve ser um numero em ponto flutuante).";
                return false;

            default:
                return true;
        }
    }

    private static string InferType(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True or JsonValueKind.False => "Bool",
        JsonValueKind.Number when value.TryGetInt64(out _) => "Int",
        JsonValueKind.Number => "Float",
        _ => "String"
    };

    public static object ConvertValue(string value, string type)
    {
        var normalized = NormalizeValue(value, type);
        var lowerType = type?.Trim().ToLowerInvariant() ?? "string";

        switch (lowerType)
        {
            case "bool" or "boolean":
                if (bool.TryParse(normalized, out var b)) return b;
                if (normalized == "1") return true;
                if (normalized == "0") return false;
                return false;

            case "int" or "integer":
                if (int.TryParse(normalized, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var i)) return i;
                if (long.TryParse(normalized, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var l)) return l;
                return 0;

            case "float" or "double":
                if (double.TryParse(normalized, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)) return d;
                return 0.0;

            default:
                return normalized;
        }
    }

    private static string InferType(string value) => bool.TryParse(value, out _) ? "Bool" : int.TryParse(value, out _) ? "Int" : double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _) ? "Float" : "String";
}
