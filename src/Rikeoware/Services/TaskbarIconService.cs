using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace Rikeoware.Services;

/// <summary>
/// Loads and generates taskbar icons for Roblox windows, supporting multi-resolution ICO
/// generation for high DPI and Windows 10/11 taskbar integration.
/// </summary>
public sealed class TaskbarIconService
{
    private const int MaxIconBytes = 8 * 1024 * 1024;
    private static readonly HttpClient Http = CreateHttpClient();

    private readonly LruCache<string, (BitmapImage Image, string IcoPath)> _gameIconCache = new(64, StringComparer.Ordinal);
    private readonly LruCache<string, string> _placeToUniverseCache = new(64, StringComparer.Ordinal);

    public async Task<(BitmapImage? Image, string? IcoPath)> ResolveIconAsync(
        string mode,
        string? universeId,
        string? placeId,
        string? customPath,
        CancellationToken cancellationToken = default)
    {
        return mode switch
        {
            "Custom" => LoadCustomIcon(customPath),
            "Game" => await LoadGameIconAsync(universeId, placeId, cancellationToken).ConfigureAwait(false),
            _ => (null, null)
        };
    }

    public async Task<string?> ResolveUniverseFromPlaceAsync(string? placeId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(placeId) || !long.TryParse(placeId, out var numericPlaceId) || numericPlaceId <= 0)
            return null;

        var key = numericPlaceId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (_placeToUniverseCache.TryGetValue(key, out var cached)) return cached;

        try
        {
            var url = $"https://apis.roblox.com/universes/v1/places/{key}/universe";
            using var response = await Http.GetAsync(url, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (doc.RootElement.TryGetProperty("universeId", out var uNode))
            {
                var resolved = uNode.GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);
                _placeToUniverseCache.Set(key, resolved);
                return resolved;
            }
        }
        catch { }
        return null;
    }

    public async Task<(BitmapImage? Image, string? IcoPath)> LoadGameIconAsync(
        string? universeId,
        string? placeId = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(universeId) && !string.IsNullOrWhiteSpace(placeId))
        {
            universeId = await ResolveUniverseFromPlaceAsync(placeId, cancellationToken).ConfigureAwait(false);
        }

        if (!long.TryParse(universeId, out var numericUniverseId) || numericUniverseId <= 0) return (null, null);
        var cacheKey = numericUniverseId.ToString(System.Globalization.CultureInfo.InvariantCulture);

        if (_gameIconCache.TryGetValue(cacheKey, out var cached) && File.Exists(cached.IcoPath)) return cached;

        AppPaths.EnsureCreated();
        var icoPath = Path.Combine(AppPaths.IconsDirectory, $"game_{cacheKey}.ico");
        if (File.Exists(icoPath) && new FileInfo(icoPath).Length > 0)
        {
            var img = LoadImage(File.ReadAllBytes(icoPath));
            if (img is not null)
            {
                _gameIconCache.Set(cacheKey, (img, icoPath));
                return (img, icoPath);
            }
        }

        try
        {
            var metadataUrl = $"https://thumbnails.roblox.com/v1/games/icons?universeIds={cacheKey}&size=512x512&format=Png&isCircular=false";
            using var metadataResponse = await Http.GetAsync(metadataUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!metadataResponse.IsSuccessStatusCode) return (null, null);

            await using var metadataStream = await metadataResponse.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var metadata = await JsonDocument.ParseAsync(metadataStream, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (!metadata.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return (null, null);
            var item = data.EnumerateArray().FirstOrDefault();
            if (item.ValueKind != JsonValueKind.Object ||
                !item.TryGetProperty("imageUrl", out var imageUrlNode) ||
                imageUrlNode.ValueKind != JsonValueKind.String ||
                !Uri.TryCreate(imageUrlNode.GetString(), UriKind.Absolute, out var imageUri) ||
                imageUri.Scheme != Uri.UriSchemeHttps ||
                !IsRobloxCdnHost(imageUri.Host)) return (null, null);

            var rawBytes = await DownloadBytesAsync(imageUri, cancellationToken).ConfigureAwait(false);
            if (rawBytes is null || rawBytes.Length == 0) return (null, null);

            SaveImageAsIco(rawBytes, icoPath);
            var image = LoadImage(rawBytes);
            if (image is null) return (null, null);

            _gameIconCache.Set(cacheKey, (image, icoPath));
            return (image, icoPath);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return (null, null);
        }
    }

    public (BitmapImage? Image, string? IcoPath) LoadCustomIcon(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return (null, null);
        try
        {
            var fullPath = Path.GetFullPath(path.Trim());
            var file = new FileInfo(fullPath);
            if (!file.Exists || file.Length <= 0 || file.Length > MaxIconBytes) return (null, null);

            var rawBytes = File.ReadAllBytes(fullPath);
            if (string.Equals(file.Extension, ".ico", StringComparison.OrdinalIgnoreCase))
            {
                var icoImage = LoadImage(rawBytes);
                return icoImage is not null ? (icoImage, fullPath) : (null, null);
            }

            AppPaths.EnsureCreated();
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fullPath + "|" + file.LastWriteTimeUtc.Ticks)))[..16].ToLowerInvariant();
            var icoPath = Path.Combine(AppPaths.IconsDirectory, $"custom_{hash}.ico");

            if (!File.Exists(icoPath) || new FileInfo(icoPath).Length == 0)
            {
                SaveImageAsIco(rawBytes, icoPath);
            }

            var image = LoadImage(rawBytes);
            return image is not null ? (image, icoPath) : (null, null);
        }
        catch
        {
            return (null, null);
        }
    }

    public static void SaveImageAsIco(byte[] imageBytes, string outputPath)
    {
        int[] sizes = [16, 24, 32, 48, 64, 128, 256];
        var pngFrames = new List<byte[]>();
        var frameSizes = new List<int>();

        using (var msIn = new MemoryStream(imageBytes))
        using (var originalBmp = new System.Drawing.Bitmap(msIn))
        {
            foreach (var size in sizes)
            {
                using var resized = new System.Drawing.Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = System.Drawing.Graphics.FromImage(resized))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                    g.Clear(System.Drawing.Color.Transparent);
                    g.DrawImage(originalBmp, 0, 0, size, size);
                }

                using var msFrame = new MemoryStream();
                resized.Save(msFrame, System.Drawing.Imaging.ImageFormat.Png);
                pngFrames.Add(msFrame.ToArray());
                frameSizes.Add(size);
            }
        }

        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var tempPath = outputPath + ".tmp";
        using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write((ushort)0);
            bw.Write((ushort)1);
            bw.Write((ushort)pngFrames.Count);

            int offset = 6 + (16 * pngFrames.Count);
            for (int i = 0; i < pngFrames.Count; i++)
            {
                int s = frameSizes[i];
                bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write((uint)pngFrames[i].Length);
                bw.Write((uint)offset);
                offset += pngFrames[i].Length;
            }

            for (int i = 0; i < pngFrames.Count; i++)
            {
                bw.Write(pngFrames[i]);
            }
        }

        File.Move(tempPath, outputPath, overwrite: true);
    }

    private static async Task<byte[]?> DownloadBytesAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;
        if (response.Content.Headers.ContentLength is > MaxIconBytes) return null;

        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        while (buffer.Length <= MaxIconBytes)
        {
            var read = await source.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            buffer.Write(chunk, 0, read);
        }
        return buffer.Length is > 0 and <= MaxIconBytes ? buffer.ToArray() : null;
    }

    public static BitmapImage? LoadImage(byte[] bytes)
    {
        try
        {
            using var source = new MemoryStream(bytes, writable: false);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
            image.DecodePixelWidth = 256;
            image.StreamSource = source;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsRobloxCdnHost(string host) =>
        host.Equals("rbxcdn.com", StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith(".rbxcdn.com", StringComparison.OrdinalIgnoreCase);

    private static HttpClient CreateHttpClient() => new()
    {
        Timeout = TimeSpan.FromSeconds(8)
    };
}
