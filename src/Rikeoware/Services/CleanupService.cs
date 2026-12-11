using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed record CleanupItem(string Name, string Path, long Bytes, int Files, string Description);
public sealed record CleanupReport(IReadOnlyList<CleanupItem> Items)
{
    public long TotalBytes => Items.Sum(x => x.Bytes);
    public int TotalFiles => Items.Sum(x => x.Files);
    public string SizeLabel => TotalBytes >= 1024 * 1024 * 1024 ? $"{TotalBytes / 1024d / 1024d / 1024d:0.0} GB" : $"{TotalBytes / 1024d / 1024d:0.0} MB";
}

public sealed class CleanupOptions
{
    public bool RobloxLogs { get; init; } = true;
    public bool RobloxCache { get; init; } = true;
    public bool NoozyLogs { get; init; } = true;
    public bool Backups { get; init; }
    public int RetentionDays { get; init; } = 30;
}

public sealed class CleanupService(LogService log)
{
    public Task<CleanupReport> ScanAsync(CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        var items = new List<CleanupItem>();
        foreach (var (name, path, description) in Sources())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(path)) continue;
            try
            {
                var files = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Select(path => new FileInfo(path)).ToArray();
                if (files.Length > 0) items.Add(new CleanupItem(name, path, files.Sum(x => x.Length), files.Length, description));
            }
            catch (Exception ex) { log.Warning($"Limpeza: não foi possível analisar {name} ({ex.Message})."); }
        }
        return new CleanupReport(items);
    }, cancellationToken);

    public Task<CleanupReport> CleanAsync(CleanupOptions options, IProgress<CleanupItem>? progress = null, CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        var cutoff = DateTime.UtcNow.AddDays(-Math.Clamp(options.RetentionDays, 1, 3650));
        var removed = new List<CleanupItem>();
        foreach (var (name, path, description) in Sources().Where(x => IsEnabled(x.name, options)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(path)) continue;
            var bytes = 0L; var count = 0;
            try
            {
                foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Select(x => new FileInfo(x)))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (file.LastWriteTimeUtc >= cutoff) continue;
                    try { bytes += file.Length; file.Delete(); count++; } catch { }
                }
                var item = new CleanupItem(name, path, bytes, count, description);
                removed.Add(item); progress?.Report(item);
            }
            catch (Exception ex) { log.Warning($"Limpeza: não foi possível limpar {name} ({ex.Message})."); }
        }
        return new CleanupReport(removed);
    }, cancellationToken);

    private static bool IsEnabled(string name, CleanupOptions options) => name switch
    {
        "Logs do Roblox" => options.RobloxLogs,
        "Cache temporário" => options.RobloxCache,
        "Logs do Rikeoware" => options.NoozyLogs,
        "Backups antigos" => options.Backups,
        _ => false
    };

    private static IEnumerable<(string name, string path, string description)> Sources()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        yield return ("Logs do Roblox", Path.Combine(local, "Roblox", "logs"), "Sessões e diagnósticos antigos do Roblox");
        yield return ("Cache temporário", Path.Combine(local, "Temp", "Roblox"), "Downloads temporários do cliente");
        yield return ("Logs do Rikeoware", AppPaths.LogDirectory, "Atividade antiga do Rikeoware");
        yield return ("Backups antigos", AppPaths.BackupsDirectory, "Cópias antigas de ClientAppSettings");
    }
}
