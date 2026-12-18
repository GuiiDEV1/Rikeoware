using System.IO.Compression;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Rikeoware.Services;

public sealed record DeploymentStatus(
    string? SupportedVersion,
    string? InstalledVersion,
    bool IsInstalled,
    string Message);

public sealed record DeploymentProgress(
    string Stage,
    string? PackageName,
    int Completed,
    int Total,
    long BytesTransferred = 0,
    long? TotalBytes = null)
{
    public double Fraction => Total > 0 ? Math.Clamp((double)Completed / Total, 0, 1) : 0;
}

public sealed record DeploymentResult(bool Success, string Message, string VersionGuid);

public sealed record DeploymentCleanupResult(bool Success, string Message, int RemovedCount, string KeptVersionGuid);


/// <summary>
/// Resolves, downloads and deploys an official Roblox Player version without blocking the UI.
/// </summary>
public sealed class DeploymentService(LogService log, Func<bool>? isRobloxRunning = null, Func<string?>? pinnedVersionProvider = null)
{
    private const string VersionApiUrl = "https://clientsettingscdn.roblox.com/v2/client-version/WindowsPlayer";
    private const string ManifestSuffix = "-rbxPkgManifest.txt";
    private static readonly Uri[] CdnBases =
    [
        new("https://setup.rbxcdn.com/"),
        new("https://setup.roblox.com/")
    ];
    private static readonly HttpClient Client = CreateClient();
    private static readonly IReadOnlyDictionary<string, string> PackageDestinations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["RobloxApp.zip"] = "",
        ["Libraries.zip"] = "",
        ["redist.zip"] = "",
        ["shaders.zip"] = "shaders",
        ["ssl.zip"] = "ssl",
        ["WebView2.zip"] = "",
        ["WebView2RuntimeInstaller.zip"] = "WebView2RuntimeInstaller",
        ["content-avatar.zip"] = Path.Combine("content", "avatar"),
        ["content-configs.zip"] = Path.Combine("content", "configs"),
        ["content-fonts.zip"] = Path.Combine("content", "fonts"),
        ["content-sky.zip"] = Path.Combine("content", "sky"),
        ["content-sounds.zip"] = Path.Combine("content", "sounds"),
        ["content-textures.zip"] = Path.Combine("content", "textures"),
        ["content-textures2.zip"] = Path.Combine("content", "textures"),
        ["content-models.zip"] = Path.Combine("content", "models"),
        ["content-textures3.zip"] = Path.Combine("PlatformContent", "pc", "textures"),
        ["content-terrain.zip"] = Path.Combine("PlatformContent", "pc", "terrain"),
        ["content-platform-fonts.zip"] = Path.Combine("PlatformContent", "pc", "fonts"),
        ["content-platform-dictionaries.zip"] = Path.Combine("PlatformContent", "pc", "shared_compression_dictionaries"),
        ["extracontent-luapackages.zip"] = Path.Combine("ExtraContent", "LuaPackages"),
        ["extracontent-translations.zip"] = Path.Combine("ExtraContent", "translations"),
        ["extracontent-models.zip"] = Path.Combine("ExtraContent", "models"),
        ["extracontent-textures.zip"] = Path.Combine("ExtraContent", "textures"),
        ["extracontent-places.zip"] = Path.Combine("ExtraContent", "places")
    };
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private readonly Func<bool> _isRobloxRunning = isRobloxRunning ?? IsRobloxPlayerRunning;

    public static bool IsSupportedVersionInstalled(string? supported, string? installed) =>
        supported is not null &&
        string.Equals(supported, installed, StringComparison.OrdinalIgnoreCase);

    /// <summary>Version the user pinned; when set, deployments never move to a newer build.</summary>
    public string? PinnedVersion
    {
        get
        {
            var pinned = pinnedVersionProvider?.Invoke();
            return IsSafeVersionGuid(pinned) ? pinned!.Trim() : null;
        }
    }

    public bool IsPinned(string? versionGuid) =>
        !string.IsNullOrWhiteSpace(versionGuid) &&
        string.Equals(PinnedVersion, versionGuid.Trim(), StringComparison.OrdinalIgnoreCase);

    private string? _latestOfficialCache;
    private DateTime _latestOfficialCachedUtc;

    /// <summary>Latest official WindowsPlayer build, independent of any pin. Cached for 10 minutes.</summary>
    public async Task<string?> GetLatestOfficialVersionAsync(CancellationToken cancellationToken = default)
    {
        if (_latestOfficialCache is not null && DateTime.UtcNow - _latestOfficialCachedUtc < TimeSpan.FromMinutes(10))
            return _latestOfficialCache;

        var resolved = await ResolveVersionAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(resolved))
        {
            _latestOfficialCache = resolved;
            _latestOfficialCachedUtc = DateTime.UtcNow;
        }
        return resolved;
    }

    public async Task<DeploymentStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var pinned = PinnedVersion;
        if (pinned is not null)
        {
            var pinnedInstalled = File.Exists(Path.Combine(GetVersionRoot(pinned), "RobloxPlayerBeta.exe"));
            return pinnedInstalled
                ? new(pinned, pinned, true, "Versão fixada instalada. Atualizações do Roblox são ignoradas enquanto o pin estiver ativo.")
                : new(pinned, FindInstalledVersion(pinned), false, $"A versão fixada {pinned} não está instalada. Use Reparar para baixá-la.");
        }

        var supported = await ResolveVersionAsync(cancellationToken);
        var installed = FindInstalledVersion(supported);
        var isSupportedVersionInstalled = IsSupportedVersionInstalled(supported, installed);
        return supported is null
            ? new(null, installed, false, "Não foi possível resolver a versão compatível agora.")
            : isSupportedVersionInstalled
                ? new(supported, installed, true, "Versão compatível instalada e pronta.")
                : new(supported, installed, false, "Uma versão compatível está disponível para sincronização.");
    }

    public async Task<DeploymentResult> SynchronizeAsync(IProgress<DeploymentProgress>? progress = null, CancellationToken cancellationToken = default, bool forceRepair = false)
    {
        var pinned = PinnedVersion;
        var versionGuid = pinned ?? await ResolveVersionAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(versionGuid))
            return new(false, "A versão compatível do Roblox não pôde ser resolvida.", string.Empty);
        return await DeployAsync(versionGuid.Trim(), forceRepair, progress, cancellationToken);
    }

    /// <summary>Installs a specific official deployment GUID, which is how users keep an older build.</summary>
    public Task<DeploymentResult> DeploySpecificAsync(string versionGuid, IProgress<DeploymentProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (!IsSafeVersionGuid(versionGuid))
            return Task.FromResult(new DeploymentResult(false, "O identificador da versão não é válido.", string.Empty));
        return DeployAsync(versionGuid.Trim(), forceRepair: false, progress, cancellationToken);
    }

    public async Task<DeploymentResult> DeployAsync(string versionGuid, bool forceRepair, IProgress<DeploymentProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (_syncLock.CurrentCount == 0)
        {
            log.Info($"Deployment: sincronização de {versionGuid} já em andamento; aguardando conclusão...");
        }
        await _syncLock.WaitAsync(cancellationToken);
        try
        {
            if (forceRepair && _isRobloxRunning())
                return new(false, "Feche o Roblox antes de reparar a instalação.", string.Empty);
            if (!IsSafeVersionGuid(versionGuid))
                return new(false, "O identificador da versão não é válido.", string.Empty);

            var versionRoot = GetVersionRoot(versionGuid);
            if (File.Exists(Path.Combine(versionRoot, "RobloxPlayerBeta.exe")) && !forceRepair)
            {
                var executable = Path.Combine(versionRoot, "RobloxPlayerBeta.exe");
                RobloxAuthService.RepairPlayerProtocolRegistration(executable, log);
                RobloxAuthService.RepairPlayerStartMenuShortcut(executable, log);
                var pinnedSuffix = IsPinned(versionGuid) ? " (fixada)" : string.Empty;
                return new(true, $"A versão {versionGuid}{pinnedSuffix} já está instalada.", versionGuid);
            }

            var tempRoot = Path.Combine(AppPaths.DataDirectory, "temp", versionGuid);
            Directory.CreateDirectory(tempRoot);
            try
            {
                progress?.Report(new("manifest", null, 0, 1));
                var packages = await DownloadManifestAsync(versionGuid, cancellationToken);
                if (packages.Count == 0) throw new InvalidDataException("O manifesto não contém pacotes utilizáveis.");

                log.Info($"Deployment: baixando {packages.Count} pacotes da versão {versionGuid}...");
                progress?.Report(new("download", null, 0, packages.Count));
                var downloadedCount = 0;
                await Parallel.ForEachAsync(
                    packages.Select((package, index) => (package, index)),
                    new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancellationToken },
                    async (item, ct) =>
                    {
                        var packagePath = Path.Combine(tempRoot, Path.GetFileName(item.package.FileName));
                        await DownloadPackageAsync(versionGuid, item.package, packagePath, item.index, packages.Count, progress, ct);
                        var done = Interlocked.Increment(ref downloadedCount);
                        progress?.Report(new("download", item.package.FileName, done, packages.Count));
                    });

                log.Info($"Deployment: extraindo {packages.Count} pacotes de {versionGuid}...");
                progress?.Report(new("extract", null, 0, packages.Count));
                Directory.CreateDirectory(versionRoot);
                for (var index = 0; index < packages.Count; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var package = packages[index];
                    var packagePath = Path.Combine(tempRoot, Path.GetFileName(package.FileName));
                    var destination = Path.Combine(versionRoot, PackageDestinations.TryGetValue(package.FileName, out var subfolder) ? subfolder : string.Empty);
                    await ExtractArchiveAsync(packagePath, destination, versionRoot, cancellationToken);
                    progress?.Report(new("extract", package.FileName, index + 1, packages.Count));
                }

                await WriteAppSettingsAsync(versionRoot, cancellationToken);
                if (!File.Exists(Path.Combine(versionRoot, "RobloxPlayerBeta.exe")))
                    throw new InvalidDataException("A extração terminou, mas RobloxPlayerBeta.exe não foi encontrado.");

                var executable = Path.Combine(versionRoot, "RobloxPlayerBeta.exe");
                RobloxAuthService.RepairPlayerProtocolRegistration(executable, log);
                RobloxAuthService.RepairPlayerStartMenuShortcut(executable, log);
                log.Info($"Deployment: versão {versionGuid} sincronizada com sucesso.");
                progress?.Report(new("complete", null, packages.Count, packages.Count));
                return new(true, $"Versão {versionGuid} sincronizada com sucesso.", versionGuid);
            }
            finally
            {
                await DeleteDirectoryAsync(tempRoot);
            }
        }
        catch (OperationCanceledException)
        {
            log.Warning("Deployment cancelado pelo usuário.");
            throw;
        }
        catch (Exception ex)
        {
            log.Warning($"Deployment falhou: {ex.Message}");
            return new(false, $"Não foi possível sincronizar a versão: {ex.Message}", versionGuid);
        }
        finally { _syncLock.Release(); }
    }

    public Task<DeploymentResult> RepairAsync(IProgress<DeploymentProgress>? progress = null, CancellationToken cancellationToken = default) =>
        SynchronizeAsync(progress, cancellationToken, forceRepair: true);

    /// <summary>
    /// Verifica se a versão mais recente do Roblox está instalada; se estiver desatualizada
    /// (e nenhuma versão estiver fixada), instala a build atual, limpa versões antigas
    /// e mantém as FastFlags sincronizadas.
    /// </summary>
    public async Task<(bool Updated, DeploymentResult Result, DeploymentCleanupResult? Cleanup)> EnsureLatestVersionAndCleanupAsync(
        IProgress<DeploymentProgress>? progress = null,
        bool cleanupOld = true,
        CancellationToken cancellationToken = default)
    {
        if (_isRobloxRunning())
        {
            return (false, new DeploymentResult(true, "Roblox em execução; verificação de atualização adiada.", PinnedVersion ?? string.Empty), null);
        }

        var status = await GetStatusAsync(cancellationToken).ConfigureAwait(false);
        if (status.IsInstalled && !string.IsNullOrWhiteSpace(status.SupportedVersion))
        {
            DeploymentCleanupResult? cleanupOnly = null;
            if (cleanupOld)
            {
                cleanupOnly = await CleanupOldVersionsAsync(status.SupportedVersion, cancellationToken).ConfigureAwait(false);
            }
            return (false, new DeploymentResult(true, status.Message, status.SupportedVersion), cleanupOnly);
        }

        var result = await SynchronizeAsync(progress, cancellationToken, forceRepair: false).ConfigureAwait(false);
        DeploymentCleanupResult? cleanup = null;
        if (result.Success && cleanupOld && !string.IsNullOrWhiteSpace(result.VersionGuid))
        {
            cleanup = await CleanupOldVersionsAsync(result.VersionGuid, cancellationToken).ConfigureAwait(false);
        }
        return (result.Success, result, cleanup);
    }

    public async Task<DeploymentCleanupResult> CleanupOldVersionsAsync(string? keepVersionGuid, CancellationToken cancellationToken = default)
    {
        await _syncLock.WaitAsync(cancellationToken);
        try
        {
            if (_isRobloxRunning())
                return new(false, "Feche o Roblox antes de limpar versões antigas.", 0, string.Empty);

            var versionGuid = string.IsNullOrWhiteSpace(keepVersionGuid)
                ? PinnedVersion ?? await ResolveVersionAsync(cancellationToken)
                : keepVersionGuid.Trim();
            if (!IsSafeVersionGuid(versionGuid))
                return new(false, "A versão que deve ser mantida não é válida.", 0, string.Empty);
            var safeVersionGuid = versionGuid!;

            var keepRoot = GetVersionRoot(safeVersionGuid);
            if (!HasPlayerExecutable(keepRoot))
                return new(false, "A versão compatível não está instalada; nenhuma versão foi removida.", 0, safeVersionGuid);

            var keepExecutable = new[]
            {
                Path.Combine(keepRoot, "RobloxPlayerBeta.exe"),
                Path.Combine(keepRoot, "RobloxPlayer.exe")
            }.FirstOrDefault(File.Exists);
            RobloxAuthService.RepairPlayerProtocolRegistration(keepExecutable, log);
            RobloxAuthService.RepairPlayerStartMenuShortcut(keepExecutable, log);

            var root = GetVersionsRoot();
            if (!Directory.Exists(root))
                return new(true, "Nenhuma versão antiga encontrada.", 0, safeVersionGuid);

            var removed = 0;
            var failed = 0;
            foreach (var directory in Directory.EnumerateDirectories(root))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var name = Path.GetFileName(directory);
                if (name.Equals(safeVersionGuid, StringComparison.OrdinalIgnoreCase) || !HasPlayerExecutable(directory)) continue;

                try
                {
                    Directory.Delete(directory, recursive: true);
                    removed++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    failed++;
                    log.Warning($"Deployment: não foi possível remover a versão {name} ({ex.Message}).");
                }
            }

            var message = failed == 0
                ? removed == 0
                    ? $"Nenhuma versão antiga encontrada. A versão {safeVersionGuid} foi mantida."
                    : $"{removed} versão(ões) antiga(s) removida(s). A versão {safeVersionGuid} foi mantida."
                : $"{removed} versão(ões) antiga(s) removida(s); {failed} não puderam ser removidas. A versão {safeVersionGuid} foi mantida.";
            return new(failed == 0, message, removed, safeVersionGuid);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            log.Warning($"Deployment: limpeza de versões falhou ({ex.Message}).");
            return new(false, $"Não foi possível limpar as versões antigas: {ex.Message}", 0, keepVersionGuid ?? string.Empty);
        }
        finally { _syncLock.Release(); }
    }

    public static bool IsSafeVersionGuid(string? versionGuid) =>
        !string.IsNullOrWhiteSpace(versionGuid) &&
        versionGuid.Length <= 128 &&
        string.Equals(Path.GetFileName(versionGuid), versionGuid, StringComparison.Ordinal) &&
        versionGuid.All(character => char.IsLetterOrDigit(character) || character is '-' or '_');

    private async Task<string?> ResolveVersionAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(6));
            using var response = await Client.GetAsync(VersionApiUrl, timeoutCts.Token);
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeoutCts.Token));
            if (document.RootElement.TryGetProperty("clientVersionUpload", out var value))
                return value.GetString();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            log.Warning($"Deployment: API oficial indisponível ({ex.Message}).");
        }
        return null;
    }

    private async Task<IReadOnlyList<PackageInfo>> DownloadManifestAsync(string versionGuid, CancellationToken cancellationToken)
    {
        Exception? lastError = null;
        foreach (var baseUri in CdnBases)
        {
            try
            {
                var uri = new Uri(baseUri, versionGuid + ManifestSuffix);
                var text = await Client.GetStringAsync(uri, cancellationToken);
                return ParseManifest(text);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException)
            {
                lastError = ex;
                log.Warning($"Deployment: manifesto falhou em {baseUri.Host}; tentando fallback.");
            }
        }
        throw new HttpRequestException("Não foi possível baixar o manifesto de pacotes.", lastError);
    }

    private static IReadOnlyList<PackageInfo> ParseManifest(string text)
    {
        var lines = text.Replace("\r", string.Empty).Split('\n');
        var start = Array.FindIndex(lines, line => line.Trim().Equals("v0", StringComparison.OrdinalIgnoreCase));
        if (start < 0) throw new InvalidDataException("Formato de manifesto desconhecido.");

        var packages = new List<PackageInfo>();
        for (var index = start + 1; index + 3 < lines.Length; index += 4)
        {
            var name = lines[index].Trim();
            var md5 = lines[index + 1].Trim();
            if (string.IsNullOrWhiteSpace(name) || name.EndsWith("RobloxPlayerLauncher.exe", StringComparison.OrdinalIgnoreCase)) continue;
            if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
            if (!long.TryParse(lines[index + 2].Trim(), out var packedSize)) packedSize = 0;
            if (!long.TryParse(lines[index + 3].Trim(), out var unpackedSize)) unpackedSize = 0;
            packages.Add(new PackageInfo(Path.GetFileName(name), md5, packedSize, unpackedSize));
        }
        return packages;
    }

    private async Task DownloadPackageAsync(string versionGuid, PackageInfo package, string target, int index, int total, IProgress<DeploymentProgress>? progress, CancellationToken cancellationToken)
    {
        if (File.Exists(target))
        {
            try
            {
                await VerifyMd5Async(target, package.Md5, cancellationToken);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                try { File.Delete(target); } catch { }
            }
        }

        var partial = target + ".part";
        Exception? lastError = null;
        foreach (var baseUri in CdnBases)
        {
            using var stallCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            try
            {
                var uri = new Uri(baseUri, versionGuid + "-" + package.FileName);
                long transferred = 0;
                long? totalBytes;
                stallCts.CancelAfter(TimeSpan.FromSeconds(15));
                using (var response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, stallCts.Token))
                {
                    response.EnsureSuccessStatusCode();
                    totalBytes = response.Content.Headers.ContentLength ?? (package.PackedSize > 0 ? package.PackedSize : null);
                    await using (var input = await response.Content.ReadAsStreamAsync(stallCts.Token))
                    await using (var output = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, useAsync: true))
                    {
                        var buffer = new byte[128 * 1024];
                        int read;
                        while (true)
                        {
                            stallCts.CancelAfter(TimeSpan.FromSeconds(15));
                            read = await input.ReadAsync(buffer.AsMemory(), stallCts.Token);
                            if (read <= 0) break;
                            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                            transferred += read;
                            progress?.Report(new("download", package.FileName, index, total, transferred, totalBytes));
                        }
                        await output.FlushAsync(cancellationToken);
                    }
                }

                // Windows does not allow renaming a file while its FileStream
                // is still open. Keep this outside the stream scope.
                File.Move(partial, target, true);
                await VerifyMd5Async(target, package.Md5, cancellationToken);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or TaskCanceledException or OperationCanceledException)
            {
                lastError = ex;
                try { if (File.Exists(partial)) File.Delete(partial); } catch { }
                try { if (File.Exists(target)) File.Delete(target); } catch { }
                log.Warning($"Deployment: pacote {package.FileName} falhou/travou em {baseUri.Host}; tentando fallback.");
            }
        }
        throw new IOException($"Não foi possível baixar {package.FileName}.", lastError);
    }

    private static async Task VerifyMd5Async(string path, string expected, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(expected)) return;
        var actual = await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(MD5.HashData(stream));
        }, cancellationToken);
        if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Checksum inválido para {Path.GetFileName(path)}.");
    }

    private static async Task ExtractArchiveAsync(string archivePath, string destination, string versionRoot, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destination);
        await using var stream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, useAsync: true);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            if (string.IsNullOrWhiteSpace(relative) || relative.EndsWith(Path.DirectorySeparatorChar)) continue;
            var target = Path.GetFullPath(Path.Combine(destination, relative));
            var root = Path.GetFullPath(versionRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Entrada de pacote fora da pasta de destino: {entry.FullName}");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await using var input = entry.Open();
            await using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, useAsync: true);
            await input.CopyToAsync(output, 128 * 1024, cancellationToken);
        }
    }

    private static Task WriteAppSettingsAsync(string versionRoot, CancellationToken cancellationToken)
    {
        const string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Settings>\n    <ContentFolder>content</ContentFolder>\n    <BaseUrl>http://www.roblox.com</BaseUrl>\n</Settings>\n";
        return File.WriteAllTextAsync(Path.Combine(versionRoot, "AppSettings.xml"), xml, new UTF8Encoding(false), cancellationToken);
    }

    private static string? FindInstalledVersion(string? supported)
    {
        if (!string.IsNullOrWhiteSpace(supported) && File.Exists(Path.Combine(GetVersionRoot(supported), "RobloxPlayerBeta.exe"))) return supported;
        var root = GetVersionsRoot();
        if (!Directory.Exists(root)) return null;
        return Directory.EnumerateDirectories(root)
            .Where(HasPlayerExecutable)
            .Select(Path.GetFileName)
            .FirstOrDefault();
    }

    private static string GetVersionsRoot() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "Versions");

    private static string GetVersionRoot(string versionGuid) => Path.Combine(GetVersionsRoot(), versionGuid);

    private static bool HasPlayerExecutable(string directory) =>
        File.Exists(Path.Combine(directory, "RobloxPlayerBeta.exe")) ||
        File.Exists(Path.Combine(directory, "RobloxPlayer.exe"));

    private static bool IsRobloxPlayerRunning()
    {
        try
        {
            foreach (var name in new[] { "RobloxPlayerBeta", "RobloxPlayer" })
            {
                var processes = Process.GetProcessesByName(name);
                foreach (var process in processes) process.Dispose();
                if (processes.Length > 0) return true;
            }
        }
        catch { }
        return false;
    }

    private static async Task DeleteDirectoryAsync(string path)
    {
        if (!Directory.Exists(path)) return;
        await Task.Run(() => Directory.Delete(path, true));
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Rikeoware-Deployment/1.0");
        return client;
    }

    private sealed record PackageInfo(string FileName, string Md5, long PackedSize, long UnpackedSize);
}
