using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class GameHubService
{
    private readonly JsonFileService _json;
    private readonly LogService _log;
    private readonly string _gamesFile;
    private readonly HttpClient _http;
    private readonly IAccountLaunchService? _accountLaunch;
    private readonly object _gate = new();
    private readonly List<QuickPlayGame> _games = [];

    public GameHubService(
        JsonFileService json,
        LogService log,
        string? gamesFile = null,
        HttpClient? http = null,
        IAccountLaunchService? accountLaunch = null)
    {
        _json = json;
        _log = log;
        _gamesFile = gamesFile ?? AppPaths.QuickGamesFile;
        _http = http ?? CreateHttpClient();
        _accountLaunch = accountLaunch;
        Load();
    }

    public IReadOnlyList<QuickPlayGame> GetGames()
    {
        lock (_gate)
        {
            return _games
                .OrderByDescending(game => game.IsPinned)
                .ThenByDescending(game => game.LastPlayedUtc)
                .Select(Clone)
                .ToArray();
        }
    }

    public async Task<QuickPlayGame> AddOrUpdateGameAsync(string placeIdOrUrl, string? name = null, CancellationToken cancellationToken = default)
    {
        var normalizedPlaceId = NormalizePlaceId(placeIdOrUrl);
        if (string.IsNullOrWhiteSpace(normalizedPlaceId))
            throw new ArgumentException("Informe um Place ID ou link válido do Roblox.", nameof(placeIdOrUrl));

        var titleHint = ExtractTitleHint(placeIdOrUrl);
        var resolvedName = string.IsNullOrWhiteSpace(name) ? titleHint : name.Trim();
        var thumbnailUrl = string.Empty;

        try
        {
            var apiName = await ResolveGameNameAsync(normalizedPlaceId, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(apiName)) resolvedName = apiName;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _log.Warning($"Game Hub: não foi possível consultar o nome do Place {normalizedPlaceId} ({ex.Message}).");
        }

        try
        {
            thumbnailUrl = await ResolveThumbnailAsync(normalizedPlaceId, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _log.Warning($"Game Hub: não foi possível consultar o thumbnail do Place {normalizedPlaceId} ({ex.Message}).");
        }

        lock (_gate)
        {
            var game = _games.FirstOrDefault(item => item.PlaceId.Equals(normalizedPlaceId, StringComparison.OrdinalIgnoreCase));
            if (game is null)
            {
                game = new QuickPlayGame { PlaceId = normalizedPlaceId };
                _games.Add(game);
            }

            if (!string.IsNullOrWhiteSpace(resolvedName)) game.Name = resolvedName;
            if (string.IsNullOrWhiteSpace(game.Name) || game.Name.StartsWith("Place ", StringComparison.OrdinalIgnoreCase))
            {
                game.Name = !string.IsNullOrWhiteSpace(resolvedName) ? resolvedName : $"Place {normalizedPlaceId}";
            }

            if (!string.IsNullOrWhiteSpace(thumbnailUrl)) game.ThumbnailUrl = thumbnailUrl;
            game.LastPlayedUtc = DateTime.UtcNow;
            game.IsPinned = true;
            Save();
            return Clone(game);
        }
    }

    public async Task RefreshMissingMetadataAsync(CancellationToken cancellationToken = default)
    {
        QuickPlayGame[] missing;
        lock (_gate)
        {
            missing = _games
                .Where(g => string.IsNullOrWhiteSpace(g.ThumbnailUrl) || string.IsNullOrWhiteSpace(g.Name) || g.Name.StartsWith("Place ", StringComparison.OrdinalIgnoreCase))
                .Select(Clone)
                .ToArray();
        }

        if (missing.Length == 0) return;

        var changed = false;
        foreach (var game in missing)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string? name = null;
            string? thumb = null;
            try { name = await ResolveGameNameAsync(game.PlaceId, cancellationToken).ConfigureAwait(false); } catch { }
            try { thumb = await ResolveThumbnailAsync(game.PlaceId, cancellationToken).ConfigureAwait(false); } catch { }

            lock (_gate)
            {
                var target = _games.FirstOrDefault(g => g.PlaceId.Equals(game.PlaceId, StringComparison.OrdinalIgnoreCase));
                if (target is not null)
                {
                    if (!string.IsNullOrWhiteSpace(name) && (string.IsNullOrWhiteSpace(target.Name) || target.Name.StartsWith("Place ", StringComparison.OrdinalIgnoreCase)))
                    {
                        target.Name = name;
                        changed = true;
                    }
                    if (!string.IsNullOrWhiteSpace(thumb) && string.IsNullOrWhiteSpace(target.ThumbnailUrl))
                    {
                        target.ThumbnailUrl = thumb;
                        changed = true;
                    }
                }
            }
        }

        if (changed)
        {
            Save();
        }
    }

    public void SetPreferredAccount(string placeId, string? accountId)
    {
        var normalized = NormalizePlaceId(placeId);
        if (string.IsNullOrWhiteSpace(normalized)) return;
        lock (_gate)
        {
            var game = _games.FirstOrDefault(item => item.PlaceId.Equals(normalized, StringComparison.OrdinalIgnoreCase));
            if (game is null) return;
            game.PreferredAccountId = string.IsNullOrWhiteSpace(accountId) ? null : accountId;
            Save();
        }
    }

    public void RemoveGame(string placeId)
    {
        var normalized = NormalizePlaceId(placeId);
        if (string.IsNullOrWhiteSpace(normalized)) return;
        lock (_gate)
        {
            _games.RemoveAll(item => item.PlaceId.Equals(normalized, StringComparison.OrdinalIgnoreCase));
            Save();
        }
    }

    public async Task LaunchGameAsync(string placeId, AccountProfile? account = null, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizePlaceId(placeId);
        if (string.IsNullOrWhiteSpace(normalized))
            throw new ArgumentException("Place ID inválido.", nameof(placeId));

        cancellationToken.ThrowIfCancellationRequested();
        if (account is not null)
        {
            if (_accountLaunch is null)
                throw new InvalidOperationException("O serviço de lançamento por conta não está disponível.");

            var result = await _accountLaunch.LaunchAsync(account, normalized, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (!result.Success) throw new InvalidOperationException(result.Message);
        }
        else
        {
            var uri = BuildDefaultLaunchUri(normalized);
            Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
        }

        lock (_gate)
        {
            var game = _games.FirstOrDefault(item => item.PlaceId.Equals(normalized, StringComparison.OrdinalIgnoreCase));
            if (game is not null)
            {
                game.LastPlayedUtc = DateTime.UtcNow;
                if (account is not null) game.PreferredAccountId = account.Id;
                Save();
            }
        }
    }

    public static string BuildDefaultLaunchUri(string placeId) =>
        $"roblox://experiences/start?placeId={Uri.EscapeDataString(NormalizePlaceId(placeId))}";

    public static string ExtractTitleHint(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri))
            return string.Empty;

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < segments.Length - 1; i++)
        {
            if (long.TryParse(segments[i], out var id) && id > 0)
            {
                var slug = Uri.UnescapeDataString(segments[i + 1]).Replace('-', ' ').Replace('_', ' ').Trim();
                if (!string.IsNullOrWhiteSpace(slug)) return slug;
            }
        }
        return string.Empty;
    }

    public static string NormalizePlaceId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var input = value.Trim();
        if (long.TryParse(input, out var directId) && directId > 0) return directId.ToString();
        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri)) return string.Empty;

        var queryPlace = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .Where(parts => parts.Length == 2 && parts[0].Equals("placeId", StringComparison.OrdinalIgnoreCase))
            .Select(parts => Uri.UnescapeDataString(parts[1]))
            .FirstOrDefault();
        if (long.TryParse(queryPlace, out var queryId) && queryId > 0) return queryId.ToString();
        foreach (var segment in uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries))
            if (long.TryParse(segment, out var pathId) && pathId > 0) return pathId.ToString();
        return string.Empty;
    }

    private async Task<string?> ResolveGameNameAsync(string placeId, CancellationToken cancellationToken)
    {
        // 1. Resolve Universe ID then query games details (public unauthenticated endpoints)
        try
        {
            var universeUrl = $"https://apis.roblox.com/universes/v1/places/{Uri.EscapeDataString(placeId)}/universe";
            using var universeResp = await _http.GetAsync(universeUrl, cancellationToken).ConfigureAwait(false);
            if (universeResp.IsSuccessStatusCode)
            {
                using var universeDoc = JsonDocument.Parse(await universeResp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                if (universeDoc.RootElement.TryGetProperty("universeId", out var universeProp))
                {
                    var universeId = universeProp.GetInt64().ToString();
                    var gamesUrl = $"https://games.roblox.com/v1/games?universeIds={Uri.EscapeDataString(universeId)}";
                    using var gamesResp = await _http.GetAsync(gamesUrl, cancellationToken).ConfigureAwait(false);
                    if (gamesResp.IsSuccessStatusCode)
                    {
                        using var gamesDoc = JsonDocument.Parse(await gamesResp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                        if (gamesDoc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0)
                        {
                            var first = data[0];
                            if (first.TryGetProperty("name", out var nameProp))
                            {
                                var name = nameProp.GetString();
                                if (!string.IsNullOrWhiteSpace(name)) return name.Trim();
                            }
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _log.Warning($"Game Hub: falha ao consultar nome pelo universe ({ex.Message}).");
        }

        // 2. Fallback: multiget-place-details (works in tests and when supported)
        try
        {
            var url = $"https://games.roblox.com/v1/games/multiget-place-details?placeIds={Uri.EscapeDataString(placeId)}";
            using var response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                if (document.RootElement.ValueKind == JsonValueKind.Array && document.RootElement.GetArrayLength() > 0)
                {
                    var item = document.RootElement[0];
                    if (item.TryGetProperty("name", out var name) && !string.IsNullOrWhiteSpace(name.GetString()))
                        return name.GetString()!.Trim();
                }
            }
        }
        catch { }

        return null;
    }

    private async Task<string> ResolveThumbnailAsync(string placeId, CancellationToken cancellationToken)
    {
        // 1. High-resolution 512x512
        try
        {
            var url = $"https://thumbnails.roblox.com/v1/places/gameicons?placeIds={Uri.EscapeDataString(placeId)}&returnPolicy=PlaceHolder&size=512x512&format=Png&isCircular=false";
            using var response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                if (document.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0)
                {
                    var item = data[0];
                    if (item.TryGetProperty("imageUrl", out var imageUrl))
                    {
                        var urlStr = imageUrl.GetString();
                        if (!string.IsNullOrWhiteSpace(urlStr)) return urlStr;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _log.Warning($"Game Hub: falha ao consultar thumbnail 512x512 ({ex.Message}).");
        }

        // 2. Fallback: 150x150
        try
        {
            var url = $"https://thumbnails.roblox.com/v1/places/gameicons?placeIds={Uri.EscapeDataString(placeId)}&returnPolicy=PlaceHolder&size=150x150&format=Png&isCircular=false";
            using var response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                if (document.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0)
                {
                    var item = data[0];
                    if (item.TryGetProperty("imageUrl", out var imageUrl)) return imageUrl.GetString() ?? string.Empty;
                }
            }
        }
        catch { }

        return string.Empty;
    }

    private void Load()
    {
        try
        {
            var loaded = _json.Load(_gamesFile, new List<QuickPlayGame>());
            lock (_gate)
            {
                _games.AddRange(loaded.Where(game => game is not null && !string.IsNullOrWhiteSpace(NormalizePlaceId(game.PlaceId)))
                    .GroupBy(game => NormalizePlaceId(game.PlaceId), StringComparer.OrdinalIgnoreCase)
                    .Select(group => group.First()));
            }
        }
        catch (Exception ex) { _log.Warning($"Game Hub: não foi possível carregar jogos ({ex.Message})."); }
    }

    private void Save()
    {
        try { _json.Save(_gamesFile, _games.ToArray()); }
        catch (Exception ex) { _log.Warning($"Game Hub: não foi possível salvar jogos ({ex.Message})."); }
    }

    private static QuickPlayGame Clone(QuickPlayGame game) => new()
    {
        PlaceId = game.PlaceId,
        Name = game.Name,
        ThumbnailUrl = game.ThumbnailUrl,
        LastPlayedUtc = game.LastPlayedUtc,
        IsPinned = game.IsPinned,
        PreferredAccountId = game.PreferredAccountId
    };

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Rikeoware-GameHub/1.0");
        return client;
    }
}
