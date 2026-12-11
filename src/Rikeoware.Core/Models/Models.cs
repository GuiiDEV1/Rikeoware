using System.Text.Json.Serialization;

namespace Rikeoware.Core.Models;

public sealed class FastFlag
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("value")]
    public string Value { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = "string";

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("bind")]
    public string? Bind { get; set; }

    [JsonIgnore]
    public bool IsDynamic => Name.StartsWith("DF", StringComparison.OrdinalIgnoreCase) || Name.StartsWith("SF", StringComparison.OrdinalIgnoreCase);

    public object ConvertedValue => Type.ToLowerInvariant() switch
    {
        "bool" => bool.TryParse(Value, out var b) && b,
        "int" => int.TryParse(Value, out var i) ? i : 0,
        "float" => float.TryParse(Value, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : 0f,
        _ => Value
    };
}

public sealed class Preset
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("icon")]
    public string Icon { get; set; } = "Preset";

    [JsonPropertyName("flags")]
    public Dictionary<string, string> Flags { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonPropertyName("isCustom")]
    public bool IsCustom { get; set; }
}

public sealed class AppConfig
{
    [JsonPropertyName("version")]
    public string Version { get; set; } = "1.0.1";

    [JsonPropertyName("theme")]
    public string Theme { get; set; } = "dark";

    [JsonPropertyName("language")]
    public string Language { get; set; } = "pt-BR";

    [JsonPropertyName("blockTelemetry")]
    public bool BlockTelemetry { get; set; } = true;

    [JsonPropertyName("targetFps")]
    public int TargetFps { get; set; } = 9999;

    [JsonPropertyName("enableDiscordRpc")]
    public bool EnableDiscordRpc { get; set; } = true;

    [JsonPropertyName("autoStartRoblox")]
    public bool AutoStartRoblox { get; set; }

    [JsonPropertyName("enforceAllFlags")]
    public bool EnforceAllFlags { get; set; } = true;

    [JsonPropertyName("dfLock")]
    public bool DfLock { get; set; } = true;

    [JsonPropertyName("watchdogInterval")]
    public int WatchdogInterval { get; set; } = 10;

    [JsonPropertyName("safeMode")]
    public bool SafeMode { get; set; }

    [JsonPropertyName("persistenceMode")]
    public LinuxPersistenceMode PersistenceMode { get; set; } = LinuxPersistenceMode.Hybrid;

    [JsonPropertyName("customRobloxPath")]
    public string? CustomRobloxPath { get; set; }
}

public enum LinuxPersistenceMode
{
    SafeMode = 0,
    LiveInjection = 1,
    Hybrid = 2
}

public sealed class LogEntry
{
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string Level { get; set; } = "INFO";
    public string Message { get; set; } = string.Empty;

    public string Display => $"{Timestamp:HH:mm:ss}  [{Level}]  {Message}";
}

public sealed class RobloxVersionInfo
{
    public string Guid { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public bool HasClientSettings { get; set; }
    public int FlagCount { get; set; }
}

public sealed class DeploymentStatus
{
    public string? SupportedVersion { get; set; }
    public string? InstalledVersion { get; set; }
    public bool IsInstalled { get; set; }
    public string Message { get; set; } = string.Empty;
}
