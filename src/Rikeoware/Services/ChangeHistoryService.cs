using System.Text.Json;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed record ChangeHistoryEntry(DateTime Timestamp, string Action, string Detail, int? FlagCount = null, string? VersionGuid = null)
{
    public string DisplayTime => Timestamp.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
    public string Summary => FlagCount is { } count ? $"{Detail} · {count} flag(s)" : Detail;
}

public sealed class ChangeHistoryService
{
    private const int MaxEntries = 250;
    private readonly object _gate = new();
    private readonly List<ChangeHistoryEntry> _entries = [];
    private readonly LogService _log;

    public ChangeHistoryService(LogService log)
    {
        _log = log;
        Load();
    }

    public IReadOnlyList<ChangeHistoryEntry> GetRecent(int count = 100)
    {
        lock (_gate) return _entries.OrderByDescending(x => x.Timestamp).Take(Math.Max(1, count)).ToArray();
    }

    public void Add(string action, string detail, int? flagCount = null, string? versionGuid = null)
    {
        lock (_gate)
        {
            _entries.Add(new ChangeHistoryEntry(DateTime.UtcNow, action, detail, flagCount, versionGuid));
            if (_entries.Count > MaxEntries) _entries.RemoveRange(0, _entries.Count - MaxEntries);
            SaveLocked();
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            try { if (File.Exists(AppPaths.HistoryFile)) File.Delete(AppPaths.HistoryFile); }
            catch (Exception ex) { _log.Warning($"Histórico: não foi possível limpar o arquivo ({ex.Message})."); }
        }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(AppPaths.HistoryFile)) return;
            var data = JsonSerializer.Deserialize<List<ChangeHistoryEntry>>(File.ReadAllText(AppPaths.HistoryFile));
            if (data is null) return;
            lock (_gate) _entries.AddRange(data.OrderBy(x => x.Timestamp).TakeLast(MaxEntries));
        }
        catch (Exception ex) { _log.Warning($"Histórico: não foi possível carregar alterações ({ex.Message})."); }
    }

    private void SaveLocked()
    {
        try
        {
            AppPaths.EnsureCreated();
            File.WriteAllText(AppPaths.HistoryFile, JsonSerializer.Serialize(_entries, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { _log.Warning($"Histórico: não foi possível salvar alterações ({ex.Message})."); }
    }
}
