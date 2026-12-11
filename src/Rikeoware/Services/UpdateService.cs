using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Text.Json;

namespace Rikeoware.Services;

public sealed record UpdateInfo(Version Version, string Title, string Notes, string ReleaseUrl, string? DownloadUrl, string? DownloadName, string? Sha256 = null);

public sealed class UpdateService
{
    private const string Repository = "GuiiDEV1/rikeoware";
    private const string ManifestUrl = "https://noozy.app/version.json";
    private static readonly HttpClient Client = CreateClient();

    public Version CurrentVersion => Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(1, 0, 1);

    public async Task<UpdateInfo?> CheckAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var manifestUpdate = await CheckManifestAsync(cancellationToken);
            if (manifestUpdate is not null) return manifestUpdate;
        }
        catch (HttpRequestException) { }
        catch (JsonException) { }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested) { }

        return await CheckGitHubAsync(cancellationToken);
    }

    private async Task<UpdateInfo?> CheckManifestAsync(CancellationToken cancellationToken)
    {
        using var response = await Client.GetAsync(ManifestUrl, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = document.RootElement;
        var rawVersion = GetString(root, "version") ?? GetString(root, "displayVersion");
        if (!TryParseVersion(rawVersion, out var version) || version <= CurrentVersion) return null;

        var title = GetString(root, "title") ?? $"Rikeoware v{rawVersion}";
        var notes = GetString(root, "notes") ?? string.Empty;
        var releaseUrl = GetString(root, "releaseUrl") ?? $"https://github.com/{Repository}/releases";
        var downloadUrl = GetString(root, "downloadUrl");
        var downloadName = GetString(root, "downloadName");
        var sha256 = GetString(root, "sha256");
        return new UpdateInfo(version, title, notes, releaseUrl, downloadUrl, downloadName, sha256);
    }

    private async Task<UpdateInfo?> CheckGitHubAsync(CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await Client.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest", cancellationToken);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // GitHub's /releases/latest endpoint intentionally ignores
            // pre-releases. A repository containing only alpha releases gets
            // a 404, which means "no stable release", not a connectivity error.
            return null;
        }
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            response.Dispose();
            return null;
        }
        using (response)
        {
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = document.RootElement;
        var tag = root.TryGetProperty("tag_name", out var tagElement) ? tagElement.GetString() : null;
        if (string.IsNullOrWhiteSpace(tag) || !TryParseVersion(tag, out var version) || version <= CurrentVersion) return null;
        var title = root.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() ?? tag : tag;
        var notes = root.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String ? body.GetString() ?? string.Empty : string.Empty;
        var releaseUrl = root.TryGetProperty("html_url", out var url) ? url.GetString() ?? $"https://github.com/{Repository}/releases" : $"https://github.com/{Repository}/releases";
        string? downloadUrl = null, downloadName = null;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            var asset = assets.EnumerateArray()
                .Where(x => x.TryGetProperty("browser_download_url", out _) && x.TryGetProperty("name", out _))
                .OrderByDescending(x => (x.GetProperty("name").GetString() ?? string.Empty).Contains("Setup", StringComparison.OrdinalIgnoreCase))
                .FirstOrDefault();
            if (asset.ValueKind != JsonValueKind.Undefined)
            {
                downloadUrl = asset.GetProperty("browser_download_url").GetString();
                downloadName = asset.GetProperty("name").GetString();
            }
        }
        return new UpdateInfo(version, title, notes, releaseUrl, downloadUrl, downloadName);
        }
    }

    private static string? GetString(JsonElement root, string propertyName)
        => root.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool TryParseVersion(string? value, out Version version)
    {
        var normalized = value?.Trim().TrimStart('v', 'V').Split('-', 2)[0];
        return Version.TryParse(normalized, out version!);
    }

    public async Task<string?> DownloadAsync(UpdateInfo update, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(update.DownloadUrl)) return null;
        var extension = Path.GetExtension(update.DownloadName ?? ".exe");
        var target = Path.Combine(Path.GetTempPath(), $"Rikeoware-update-{update.Version}{extension}");
        using var response = await Client.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var destination = File.Create(target);
        var total = response.Content.Headers.ContentLength;
        var buffer = new byte[64 * 1024];
        long readTotal = 0;
        int read;
        while ((read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)) > 0)
        {
            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            readTotal += read;
            if (total is > 0) progress?.Report(Math.Clamp((double)readTotal / total.Value, 0, 1));
        }
        progress?.Report(1);
        return target;
    }

    public static void OpenReleasePage(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Rikeoware-Updater/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
}
