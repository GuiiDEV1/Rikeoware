using System.Text.Json;
using System.Text;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class SessionService
{
    private const int MaxSessions = 200;
    private readonly object _gate = new();
    private readonly JsonFileService _json;
    private readonly LogService _log;
    private readonly List<PlaySession> _sessions = [];
    private PlaySession? _active;
    private DateTime _lastSave = DateTime.MinValue;

    public SessionService(JsonFileService json, LogService log)
    {
        _json = json;
        _log = log;
        Load();
    }

    public IReadOnlyList<PlaySession> GetRecent(int count = 100)
    {
        lock (_gate) return _sessions.OrderByDescending(x => x.StartedAt).Take(Math.Max(1, count)).ToArray();
    }

    public PlaySession? Active { get { lock (_gate) return _active; } }

    public string BuildReport(bool maskSensitiveData = false)
    {
        var sessions = GetRecent(200);
        var builder = new StringBuilder();
        builder.AppendLine("# Rikeoware · Relatório de sessões");
        builder.AppendLine($"Gerado em: {DateTime.Now:dd/MM/yyyy HH:mm}");
        builder.AppendLine($"Sessões registradas: {sessions.Count}");
        builder.AppendLine();
        if (sessions.Count == 0) { builder.AppendLine("Nenhuma sessão registrada."); return builder.ToString(); }
        foreach (var session in sessions)
        {
            builder.AppendLine($"## {session.GameName}");
            builder.AppendLine($"- Início: {session.DateLabel}");
            builder.AppendLine($"- Duração: {session.DurationLabel}");
            builder.AppendLine($"- Servidor: {(maskSensitiveData ? "Servidor protegido" : session.ServerDisplay)}");
            builder.AppendLine($"- PlaceId: {(maskSensitiveData ? "••••" : session.PlaceId ?? "—")}");
            if (!string.IsNullOrWhiteSpace(session.JobId)) builder.AppendLine($"- JobId: {(maskSensitiveData ? "••••" : session.JobId)}");
            builder.AppendLine();
        }
        return builder.ToString();
    }

    public void ExportReport(string path, bool maskSensitiveData = false)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Caminho inválido.", nameof(path));
        File.WriteAllText(path, BuildReport(maskSensitiveData), Encoding.UTF8);
        _log.Info($"Sessões: relatório exportado para {Path.GetFileName(path)}.");
    }

    public void Update(RobloxLogState state, string? gameName, ServerLocation location)
    {
        lock (_gate)
        {
            var active = state.IsActive && !string.IsNullOrWhiteSpace(state.PlaceId);
            if (!active)
            {
                if (_active is not null) { _active.EndedAt = DateTime.UtcNow; _active = null; SaveLocked(); }
                return;
            }

            var changed = _active is null || !string.Equals(_active.JobId, state.JobId, StringComparison.OrdinalIgnoreCase) || !string.Equals(_active.PlaceId, state.PlaceId, StringComparison.OrdinalIgnoreCase);
            if (changed)
            {
                if (_active is not null) _active.EndedAt = DateTime.UtcNow;
                var session = new PlaySession
                {
                    StartedAt = DateTime.UtcNow,
                    PlaceId = state.PlaceId,
                    UniverseId = state.UniverseId,
                    JobId = state.JobId,
                    ServerIp = state.ServerIp,
                    ServerPort = state.ServerPort,
                    GameName = string.IsNullOrWhiteSpace(gameName) ? "Roblox" : gameName,
                    ServerDisplay = location.State == "Connected" ? location.Display : "Localização indisponível"
                };
                _active = session;
                _sessions.Add(session);
                while (_sessions.Count > MaxSessions) _sessions.RemoveAt(0);
                SaveLocked();
            }
            else
            {
                if (_active is null) return;
                if (!string.IsNullOrWhiteSpace(gameName)) _active.GameName = gameName;
                if (location.State == "Connected") _active.ServerDisplay = location.Display;
                if (DateTime.UtcNow - _lastSave > TimeSpan.FromMinutes(1)) SaveLocked();
            }
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _sessions.Clear(); _active = null;
            try { if (File.Exists(AppPaths.SessionsFile)) File.Delete(AppPaths.SessionsFile); } catch (Exception ex) { _log.Warning($"Sessões: não foi possível limpar ({ex.Message})."); }
        }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(AppPaths.SessionsFile)) return;
            var loaded = JsonSerializer.Deserialize<List<PlaySession>>(File.ReadAllText(AppPaths.SessionsFile));
            if (loaded is null) return;
            lock (_gate) _sessions.AddRange(loaded.Where(x => x.EndedAt is not null).OrderBy(x => x.StartedAt).TakeLast(MaxSessions));
        }
        catch (Exception ex) { _log.Warning($"Sessões: não foi possível carregar histórico ({ex.Message})."); }
    }

    private void SaveLocked()
    {
        try
        {
            AppPaths.EnsureCreated();
            File.WriteAllText(AppPaths.SessionsFile, JsonSerializer.Serialize(_sessions, new JsonSerializerOptions { WriteIndented = true }));
            _lastSave = DateTime.UtcNow;
        }
        catch (Exception ex) { _log.Warning($"Sessões: não foi possível salvar histórico ({ex.Message})."); }
    }
}
