using System.Net.Http.Json;
using System.Text.Json;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed record SharedPresetResult(bool Success, string Message, Preset? Preset = null, string? Link = null);

/// <summary>Publishes and retrieves explicitly shared preset JSON bundles.</summary>
public sealed class PresetShareService(LogService log)
{
    private const string Endpoint = "https://noozy.app/api/presets";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    public async Task<SharedPresetResult> UploadAsync(Preset preset, CancellationToken cancellationToken = default)
    {
        if (preset.Flags.Count == 0) return new(false, "Esse preset não possui FastFlags para compartilhar.");
        if (preset.Name.Length is 0 or > 120 || preset.Flags.Count > 2000) return new(false, "O preset excede os limites de compartilhamento.");
        var payload = new { name = preset.Name.Trim(), description = preset.Description.Trim(), flags = preset.Flags };
        try
        {
            using var client = CreateClient();
            using var response = await client.PostAsJsonAsync(Endpoint, payload, JsonOptions, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                try
                {
                    var error = JsonSerializer.Deserialize<UploadError>(body, JsonOptions);
                    if (string.Equals(error?.Error, "cooldown", StringComparison.OrdinalIgnoreCase))
                    {
                        var remaining = Math.Max(1, error?.RetryAfter ?? 600);
                        var minutes = remaining / 60;
                        var seconds = remaining % 60;
                        var wait = minutes > 0 ? $"{minutes} min e {seconds:00}s" : $"{seconds}s";
                        return new(false, $"Aguarde {wait} para publicar outro preset.");
                    }
                }
                catch (JsonException) { }
                return new(false, "O servidor não aceitou esse preset.");
            }
            var result = JsonSerializer.Deserialize<UploadResponse>(body, JsonOptions);
            if (result is null || string.IsNullOrWhiteSpace(result.Token))
                return new(false, "O servidor não aceitou esse preset.");
            var link = $"https://noozy.app/preset-{result.Token}";
            log.Info($"Preset compartilhado: {preset.Name}.");
            return new(true, "Link do preset criado e copiado para a área de transferência.", preset, link);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            log.Warning($"Preset compartilhado: falha no upload ({ex.Message}).");
            return new(false, "Não foi possível publicar o preset agora.");
        }
    }

    public async Task<SharedPresetResult> DownloadAsync(string token, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 120 || token.Any(ch => !(char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.' or '~')))
            return new(false, "O link do preset é inválido.");
        try
        {
            using var client = CreateClient();
            using var response = await client.GetAsync($"{Endpoint}/{Uri.EscapeDataString(token)}", cancellationToken);
            if (!response.IsSuccessStatusCode) return new(false, "Esse preset não existe ou já foi removido.");
            var shared = await response.Content.ReadFromJsonAsync<SharedPreset>(JsonOptions, cancellationToken);
            if (shared is null || string.IsNullOrWhiteSpace(shared.Name) || shared.Flags is null || shared.Flags.Count == 0 || shared.Flags.Count > 2000)
                return new(false, "O preset recebido está vazio ou inválido.");
            var flags = shared.Flags.Where(pair => !string.IsNullOrWhiteSpace(pair.Key) && pair.Key.Length <= 200 && pair.Value is not null).Take(2000).ToDictionary(pair => pair.Key.Trim(), pair => pair.Value.Trim(), StringComparer.OrdinalIgnoreCase);
            if (flags.Count == 0) return new(false, "O preset recebido não possui flags válidas.");
            var preset = new Preset { Id = token, Name = shared.Name.Trim()[..Math.Min(120, shared.Name.Trim().Length)], Description = (shared.Description ?? string.Empty).Trim()[..Math.Min(500, (shared.Description ?? string.Empty).Trim().Length)], Flags = flags, IsCustom = true, Icon = "↗" };
            return new(true, $"Preset '{preset.Name}' recebido com {flags.Count} FastFlags.", preset);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            log.Warning($"Preset compartilhado: falha no download ({ex.Message}).");
            return new(false, "Não foi possível baixar esse preset agora.");
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Rikeoware/0.6");
        return client;
    }

    private sealed class UploadResponse { public string? Token { get; set; } }
    private sealed class UploadError { public string? Error { get; set; } public int RetryAfter { get; set; } }
    private sealed class SharedPreset { public string Name { get; set; } = string.Empty; public string? Description { get; set; } public Dictionary<string, string>? Flags { get; set; } }
}
