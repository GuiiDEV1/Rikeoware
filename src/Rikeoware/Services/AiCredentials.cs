using System.IO;
using System.Text.Json;

namespace Rikeoware.Services;

/// <summary>
/// Resolves the Noozy AI credential at runtime instead of shipping it inside the
/// executable. Priority: environment variable, secrets.json next to the user
/// data, then the value typed into settings.
/// </summary>
public static class AiCredentials
{
    private static string SecretsFile => Path.Combine(AppPaths.DataDirectory, "secrets.json");

    public static string Resolve(string? settingsKey)
    {
        var fromEnvironment = Environment.GetEnvironmentVariable("NOOZY_AI_API_KEY");
        if (!string.IsNullOrWhiteSpace(fromEnvironment)) return fromEnvironment.Trim();

        var fromFile = ReadSecretsFile();
        if (!string.IsNullOrWhiteSpace(fromFile)) return fromFile.Trim();

        return settingsKey?.Trim() ?? string.Empty;
    }

    private static string? ReadSecretsFile()
    {
        try
        {
            if (!File.Exists(SecretsFile)) return null;
            using var document = JsonDocument.Parse(File.ReadAllText(SecretsFile));
            return document.RootElement.TryGetProperty("ai_api_key", out var node) ? node.GetString() : null;
        }
        catch
        {
            return null;
        }
    }
}
