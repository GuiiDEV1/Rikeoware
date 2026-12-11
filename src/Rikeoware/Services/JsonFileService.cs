using System.Text.Json;

namespace Rikeoware.Services;

public sealed class JsonFileService
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public T Load<T>(string path, T fallback)
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? fallback
                : fallback;
        }
        catch { return fallback; }
    }

    public void Save<T>(string path, T value)
    {
        AppPaths.EnsureCreated();
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(value, Options));
        File.Move(temporary, path, true);
    }
}
