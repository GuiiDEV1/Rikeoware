using System.Collections.ObjectModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using Rikeoware.Core.Models;

namespace Rikeoware.Core.Services;

public static class AppPaths
{
    public static string DataDirectory
    {
        get
        {
            string baseDir;
            if (OperatingSystem.IsWindows())
            {
                baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            }
            else
            {
                var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
                baseDir = !string.IsNullOrWhiteSpace(xdg) ? xdg : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            }
            var path = Path.Combine(baseDir, "Rikeoware");
            Directory.CreateDirectory(path);
            return path;
        }
    }

    public static string ConfigFile => Path.Combine(DataDirectory, "settings.json");
    public static string FlagsFile => Path.Combine(DataDirectory, "user_flags.json");
    public static string PresetsFile => Path.Combine(DataDirectory, "custom_presets.json");
    public static string OffsetsCacheFile => Path.Combine(DataDirectory, "offsets_cache.json");
    public static string BackupsDirectory
    {
        get
        {
            var p = Path.Combine(DataDirectory, "backups");
            Directory.CreateDirectory(p);
            return p;
        }
    }
}

public sealed class JsonFileService
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public T Load<T>(string filePath, T fallback)
    {
        try
        {
            if (!File.Exists(filePath)) return fallback;
            var text = File.ReadAllText(filePath);
            return JsonSerializer.Deserialize<T>(text, Options) ?? fallback;
        }
        catch { return fallback; }
    }

    public void Save<T>(string filePath, T data)
    {
        try
        {
            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(filePath, JsonSerializer.Serialize(data, Options));
        }
        catch { }
    }
}

public sealed class LogService
{
    public ObservableCollection<LogEntry> Entries { get; } = new();

    public void Info(string message) => Log("INFO", message);
    public void Warning(string message) => Log("WARN", message);
    public void Error(string message) => Log("ERROR", message);

    private void Log(string level, string message)
    {
        var entry = new LogEntry { Level = level, Message = message };
        try
        {
            if (OperatingSystem.IsWindows() && Environment.CurrentManagedThreadId != 1)
            {
                // Sync to UI dispatcher if available, otherwise direct collection add
                Entries.Add(entry);
            }
            else
            {
                Entries.Add(entry);
            }
        }
        catch
        {
            try { Entries.Add(entry); } catch { }
        }
        Console.WriteLine(entry.Display);
    }
}

public sealed class SettingsService
{
    private readonly JsonFileService _json;
    public AppConfig Current { get; private set; }

    public SettingsService(JsonFileService json)
    {
        _json = json;
        Current = _json.Load(AppPaths.ConfigFile, new AppConfig());
    }

    public void Save() => _json.Save(AppPaths.ConfigFile, Current);
}

public static class LocalizationService
{
    public static bool IsEnglish(string language) =>
        language.StartsWith("en", StringComparison.OrdinalIgnoreCase);

    public static string Text(string key, string language)
    {
        if (!IsEnglish(language)) return key;
        return key switch
        {
            "DASHBOARD" => "DASHBOARD",
            "FASTFLAGS" => "FASTFLAGS",
            "PRESETS" => "PRESETS",
            "INTEGRAÇÕES" => "INTEGRATIONS",
            "TWEAKS" => "TWEAKS",
            "LOGS" => "LOGS",
            "CONFIGURAÇÕES" => "SETTINGS",
            "APLICAR NO ROBLOX" => "APPLY TO ROBLOX",
            "KILL SWITCH" => "KILL SWITCH",
            "SALVAR" => "SAVE",
            "IMPORTAR" => "IMPORT",
            "EXPORTAR" => "EXPORT",
            _ => key
        };
    }
}
