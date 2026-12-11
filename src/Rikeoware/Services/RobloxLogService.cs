using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class RobloxLogService
{
    private static readonly TimeSpan StateCacheLifetime = TimeSpan.FromMilliseconds(1200);
    private static readonly TimeSpan GameNameCacheLifetime = TimeSpan.FromMinutes(15);
    private static readonly HttpClient Http = CreateHttpClient();
    private static readonly Regex Join = new(@"(?:game_join_loadtime.*?placeid\s*:\s*(?<place>\d+).*?universeid\s*:\s*(?<universe>\d+)|Joining game .*?place\s+(?<placeOnly>\d+))", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex GameJoin = new(@"Joining game\s+['""](?<job>[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})['""]\s+place\s+(?<place>\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Connecting = new(@"Connecting to (\d{1,3}(?:\.\d{1,3}){3}):(\d+)", RegexOptions.Compiled);
    private static readonly Regex Accepted = new(@"Connection accepted from (\d{1,3}(?:\.\d{1,3}){3})\|(\d+)", RegexOptions.Compiled);
    private static readonly Regex Connected = new(@"Connected to server at (\d{1,3}(?:\.\d{1,3}){3}):(\d+)", RegexOptions.Compiled);
    private static readonly Regex RbxTransportConnect = new(@"(?:connect to server|connection to)\s+(\d{1,3}(?:\.\d{1,3}){3}):(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex EnteredPlay = new(@"Entered play session|setStage: \(stage:UGCGame\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LeftPlay = new(@"leaveUGCGameInternal|SessionTransitionFSM\] Tearing down|setStage: \(stage:None\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Timestamp = new(@"^(?<value>\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?Z)", RegexOptions.Compiled);
    private static readonly Regex UserIdRegex = new(@"(?:userid\s*:\s*(?<uid>\d+)|rbxuid=(?<uid>\d+))", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly object _stateGate = new();
    private readonly object _gameNameGate = new();
    private readonly LruCache<string, (string Name, DateTime Expires)> _gameNameCache = new(64, StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Task<string>> _gameNameRequests = new(StringComparer.OrdinalIgnoreCase);
    private readonly LruCache<string, (string? Url, DateTime Expires)> _thumbnailCache = new(64, StringComparer.OrdinalIgnoreCase);
    private readonly LruCache<string, ((string Username, string DisplayName)? Info, DateTime Expires)> _userInfoCache = new(64, StringComparer.OrdinalIgnoreCase);
    private RobloxLogState _cachedState = new();
    private DateTime _stateCacheExpiresUtc = DateTime.MinValue;
    private Task<RobloxLogState>? _stateRefresh;
    private string? _activeLogPath;
    private long _activeLogOffset;
    private LogCandidate? _activeCandidate;

    /// <summary>
    /// Returns a cached snapshot when possible. The first uncached read is still
    /// coalesced so the log directory is never parsed concurrently by every consumer.
    /// </summary>
    public RobloxLogState ReadLatest() => ReadLatestAsync().GetAwaiter().GetResult();

    public Task<RobloxLogState> ReadLatestAsync(CancellationToken cancellationToken = default)
    {
        lock (_stateGate)
        {
            if (DateTime.UtcNow < _stateCacheExpiresUtc)
                return Task.FromResult(_cachedState);

            if (_stateRefresh is null || _stateRefresh.IsCompleted)
                _stateRefresh = Task.Run(RefreshState, CancellationToken.None);

            return WaitForStateAsync(_stateRefresh, cancellationToken);
        }
    }

    private async Task<RobloxLogState> WaitForStateAsync(Task<RobloxLogState> refresh, CancellationToken cancellationToken)
    {
        try
        {
            return await refresh.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            lock (_stateGate) return _cachedState;
        }
    }

    internal static bool HasConnectionEventKeyword(string line)
    {
        return line.Contains("Joining", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("game_join", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("Connect", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("Entered play", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("UGCGame", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("leaveUGCGame", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("Tearing down", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("stage:", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("userid:", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("rbxuid=", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("RbxTransport", StringComparison.OrdinalIgnoreCase);
    }

    private RobloxLogState RefreshState()
    {
        RobloxLogState state;
        try { state = ReadLatestCore(); }
        catch { state = new RobloxLogState(); }

        lock (_stateGate)
        {
            _cachedState = state;
            _stateCacheExpiresUtc = DateTime.UtcNow.Add(StateCacheLifetime);
        }
        return state;
    }

    private RobloxLogState ReadLatestCore()
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "logs");
        if (!Directory.Exists(directory)) return new RobloxLogState();
        if (!IsRobloxProcessRunning())
        {
            _activeLogPath = null;
            _activeLogOffset = 0;
            _activeCandidate = null;
            return new RobloxLogState();
        }

        // Get the newest log file for the running Roblox player session.
        // We only inspect *Player*.log and never fall back to older logs from terminated sessions.
        var newestLog = Directory.EnumerateFiles(directory, "*Player*.log")
            .Select(path => new FileInfo(path))
            .OrderByDescending(info => info.LastWriteTimeUtc)
            .FirstOrDefault();

        if (newestLog is null)
        {
            _activeLogPath = null;
            _activeLogOffset = 0;
            _activeCandidate = null;
            return new RobloxLogState();
        }

        // If Roblox restarted and created a new log file, switch tracking immediately
        if (!string.Equals(_activeLogPath, newestLog.FullName, StringComparison.OrdinalIgnoreCase))
        {
            _activeLogPath = newestLog.FullName;
            _activeLogOffset = 0;
            _activeCandidate = null;
        }

        try
        {
            newestLog.Refresh();
            if (newestLog.Length < _activeLogOffset)
            {
                _activeLogOffset = 0;
                _activeCandidate = null;
            }

            if (newestLog.Length > _activeLogOffset)
            {
                var (updatedCandidate, newOffset) = ReadIncrementalLines(newestLog.FullName, _activeLogOffset, _activeCandidate);
                _activeLogOffset = newOffset;
                _activeCandidate = updatedCandidate;
            }

            if (_activeCandidate is not null && (_activeCandidate.InGame || !string.IsNullOrWhiteSpace(_activeCandidate.ServerIp)) && !string.IsNullOrWhiteSpace(_activeCandidate.PlaceId))
            {
                return new RobloxLogState(
                    _activeCandidate.PlaceId,
                    _activeCandidate.UniverseId,
                    _activeCandidate.JobId,
                    _activeCandidate.ServerIp,
                    _activeCandidate.ServerPort,
                    DateTime.UtcNow,
                    _activeCandidate.UserId);
            }
            if (_activeCandidate is not null && !string.IsNullOrWhiteSpace(_activeCandidate.ServerIp))
            {
                return new RobloxLogState(
                    PlaceId: _activeCandidate.PlaceId,
                    UniverseId: _activeCandidate.UniverseId,
                    JobId: _activeCandidate.JobId,
                    ServerIp: _activeCandidate.ServerIp,
                    ServerPort: _activeCandidate.ServerPort,
                    LogUpdatedAt: DateTime.UtcNow,
                    UserId: _activeCandidate.UserId);
            }
        }
        catch
        {
            // Log file might be briefly locked while Roblox writes to it
        }

        return new RobloxLogState();
    }

    private static (LogCandidate? Candidate, long NewOffset) ReadIncrementalLines(string path, long startOffset, LogCandidate? currentCandidate)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length < startOffset)
        {
            startOffset = 0;
            currentCandidate = null;
        }
        if (stream.Length == startOffset)
            return (currentCandidate, stream.Length);

        stream.Seek(startOffset, SeekOrigin.Begin);
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);

        var place = currentCandidate?.PlaceId;
        var universe = currentCandidate?.UniverseId;
        var jobId = currentCandidate?.JobId;
        var ip = currentCandidate?.ServerIp;
        var port = currentCandidate?.ServerPort;
        var userId = currentCandidate?.UserId;
        var inGame = currentCandidate?.InGame ?? false;
        var sawJoin = !string.IsNullOrWhiteSpace(place);
        var eventAt = currentCandidate?.EventAt ?? DateTime.UtcNow;

        while (reader.ReadLine() is { } line)
        {
            if (line.Length < 10) continue;
            if (!HasConnectionEventKeyword(line)) continue;

            var timestamp = Timestamp.Match(line);
            if (timestamp.Success && DateTime.TryParse(timestamp.Groups["value"].Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
                eventAt = parsed.ToUniversalTime();

            var uidMatch = UserIdRegex.Match(line);
            if (uidMatch.Success)
            {
                userId = uidMatch.Groups["uid"].Value;
            }

            var join = Join.Match(line);
            if (join.Success)
            {
                var newPlace = join.Groups["place"].Success ? join.Groups["place"].Value : join.Groups["placeOnly"].Value;
                if (!string.Equals(place, newPlace, StringComparison.Ordinal))
                {
                    place = newPlace;
                    universe = null;
                }
                if (join.Groups["universe"].Success)
                {
                    universe = join.Groups["universe"].Value;
                }
                sawJoin = true;
                inGame = true;
            }

            var gameJoin = GameJoin.Match(line);
            if (gameJoin.Success)
            {
                var newPlace = gameJoin.Groups["place"].Value;
                if (!string.Equals(place, newPlace, StringComparison.Ordinal))
                {
                    place = newPlace;
                    universe = null;
                }
                jobId = gameJoin.Groups["job"].Value;
                sawJoin = true;
                inGame = true;
            }

            var server = Connecting.Match(line);
            if (!server.Success) server = Accepted.Match(line);
            if (!server.Success) server = Connected.Match(line);
            if (!server.Success) server = RbxTransportConnect.Match(line);
            if (server.Success)
            {
                ip = server.Groups[1].Value;
                port = server.Groups[2].Value;
                if (sawJoin) inGame = true;
            }

            if (EnteredPlay.IsMatch(line) && sawJoin) inGame = true;
            if (sawJoin && LeftPlay.IsMatch(line)) inGame = false;
        }

        var candidate = sawJoin && !string.IsNullOrWhiteSpace(place)
            ? new LogCandidate(place!, universe, jobId, ip, port, eventAt, inGame, userId)
            : null;

        return (candidate, stream.Length);
    }

    private static LogCandidate? Parse(FileInfo log, out long finalOffset)
    {
        finalOffset = 0;
        string? place = null, universe = null, jobId = null, ip = null, port = null, userId = null;
        var inGame = false;
        var sawJoin = false;
        var eventAt = log.LastWriteTimeUtc;

        var (lines, streamLen) = ReadTailLinesWithLength(log.FullName, 3_000);
        finalOffset = streamLen;

        foreach (var line in lines)
        {
            if (line.Length < 10) continue;
            if (!HasConnectionEventKeyword(line)) continue;

            var timestamp = Timestamp.Match(line);
            if (timestamp.Success && DateTime.TryParse(timestamp.Groups["value"].Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
                eventAt = parsed.ToUniversalTime();

            var uidMatch = UserIdRegex.Match(line);
            if (uidMatch.Success)
            {
                userId = uidMatch.Groups["uid"].Value;
            }

            var join = Join.Match(line);
            if (join.Success)
            {
                var newPlace = join.Groups["place"].Success ? join.Groups["place"].Value : join.Groups["placeOnly"].Value;
                if (!string.Equals(place, newPlace, StringComparison.Ordinal))
                {
                    place = newPlace;
                    universe = null;
                }
                if (join.Groups["universe"].Success)
                {
                    universe = join.Groups["universe"].Value;
                }
                sawJoin = true;
                inGame = true;
            }

            var gameJoin = GameJoin.Match(line);
            if (gameJoin.Success)
            {
                var newPlace = gameJoin.Groups["place"].Value;
                if (!string.Equals(place, newPlace, StringComparison.Ordinal))
                {
                    place = newPlace;
                    universe = null;
                }
                jobId = gameJoin.Groups["job"].Value;
                sawJoin = true;
                inGame = true;
            }

            var server = Connecting.Match(line);
            if (!server.Success) server = Accepted.Match(line);
            if (!server.Success) server = Connected.Match(line);
            if (!server.Success) server = RbxTransportConnect.Match(line);
            if (server.Success)
            {
                ip = server.Groups[1].Value;
                port = server.Groups[2].Value;
                if (sawJoin) inGame = true;
            }

            if (EnteredPlay.IsMatch(line) && sawJoin) inGame = true;
            if (sawJoin && LeftPlay.IsMatch(line)) inGame = false;
        }

        return sawJoin && inGame && !string.IsNullOrWhiteSpace(place)
            ? new LogCandidate(place!, universe, jobId, ip, port, eventAt, inGame, userId)
            : null;
    }

    private static (IEnumerable<string> Lines, long StreamLength) ReadTailLinesWithLength(string path, int capacity)
    {
        var tail = new Queue<string>(capacity);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var streamLength = stream.Length;
        if (streamLength == 0) return (tail, 0);

        if (streamLength < 256 * 1024)
        {
            using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
            while (reader.ReadLine() is { } line)
            {
                if (tail.Count == capacity) tail.Dequeue();
                tail.Enqueue(line);
            }
            return (tail, streamLength);
        }

        var lastBytePosition = stream.Length - 1;
        stream.Position = lastBytePosition;
        var endsWithNewline = stream.ReadByte() == '\n';
        var targetNewlines = capacity + (endsWithNewline ? 1 : 0);
        var start = 0L;
        var position = stream.Length;
        var found = false;
        var buffer = new byte[64 * 1024];
        var newlineCount = 0;
        while (position > 0 && !found)
        {
            var chunkStart = Math.Max(0, position - buffer.Length);
            stream.Position = chunkStart;
            var read = stream.Read(buffer, 0, (int)(position - chunkStart));
            for (var index = read - 1; index >= 0; index--)
            {
                if (buffer[index] != (byte)'\n') continue;
                newlineCount++;
                if (newlineCount >= targetNewlines)
                {
                    start = chunkStart + index + 1;
                    found = true;
                    break;
                }
            }
            position = chunkStart;
        }

        stream.Position = start;
        using var streamReader = new StreamReader(stream, System.Text.Encoding.UTF8);
        while (streamReader.ReadLine() is { } line)
        {
            if (tail.Count == capacity) tail.Dequeue();
            tail.Enqueue(line);
        }
        return (tail, streamLength);
    }

    private static bool IsRobloxProcessRunning()
    {
        try
        {
            foreach (var process in Process.GetProcessesByName("RobloxPlayerBeta"))
            {
                process.Dispose();
                return true;
            }
            foreach (var process in Process.GetProcessesByName("RobloxPlayer"))
            {
                process.Dispose();
                return true;
            }
        }
        catch { return false; }
        return false;
    }

    private sealed record LogCandidate(string PlaceId, string? UniverseId, string? JobId, string? ServerIp, string? ServerPort, DateTime EventAt, bool InGame = true, string? UserId = null);

    public static string BuildJoinUrl(RobloxLogState state)
    {
        if (string.IsNullOrWhiteSpace(state.PlaceId)) return "https://www.roblox.com/games";
        var query = $"placeId={Uri.EscapeDataString(state.PlaceId)}";
        if (!string.IsNullOrWhiteSpace(state.JobId)) query += $"&gameInstanceId={Uri.EscapeDataString(state.JobId)}";
        return $"https://www.roblox.com/games/start?{query}";
    }

    public async Task<string> ResolveGameNameAsync(string? universeId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(universeId)) return "Roblox";
        Task<string> request;
        lock (_gameNameGate)
        {
            if (_gameNameCache.TryGetValue(universeId, out var cached) && cached.Expires > DateTime.UtcNow)
                return cached.Name;
            if (!_gameNameRequests.TryGetValue(universeId, out request!))
            {
                request = FetchGameNameAsync(universeId);
                _gameNameRequests[universeId] = request;
            }
        }

        try { return await request.WaitAsync(cancellationToken).ConfigureAwait(false); }
        finally
        {
            lock (_gameNameGate)
            {
                if (request.IsCompleted) _gameNameRequests.Remove(universeId);
            }
        }
    }

    public Task<string?> ResolveGameIconUrlAsync(string? universeId, CancellationToken cancellationToken = default) =>
        ResolveThumbnailUrlAsync(
            string.IsNullOrWhiteSpace(universeId)
                ? null
                : $"https://thumbnails.roblox.com/v1/games/icons?universeIds={Uri.EscapeDataString(universeId)}&size=512x512&format=Png&isCircular=false",
            "game:" + (universeId ?? string.Empty),
            cancellationToken);

    public Task<string?> ResolveAvatarUrlAsync(string? userId, CancellationToken cancellationToken = default) =>
        ResolveThumbnailUrlAsync(
            string.IsNullOrWhiteSpace(userId)
                ? null
                : $"https://thumbnails.roblox.com/v1/users/avatar-headshot?userIds={Uri.EscapeDataString(userId)}&size=150x150&format=Png&isCircular=true",
            "avatar:" + (userId ?? string.Empty),
            cancellationToken);

    public async Task<(string Username, string DisplayName)?> ResolveUserInfoAsync(string? userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId)) return null;
        lock (_stateGate)
        {
            if (_userInfoCache.TryGetValue(userId, out var cached) && cached.Expires > DateTime.UtcNow)
                return cached.Info;
        }

        (string Username, string DisplayName)? result = null;
        try
        {
            using var response = await Http.GetAsync($"https://users.roblox.com/v1/users/{Uri.EscapeDataString(userId)}", cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                using var document = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                var root = document.RootElement;
                var username = root.TryGetProperty("name", out var nameProp) ? nameProp.GetString() : null;
                var displayName = root.TryGetProperty("displayName", out var dispProp) ? dispProp.GetString() : null;
                if (!string.IsNullOrWhiteSpace(username))
                {
                    result = (username, displayName ?? username);
                }
            }
        }
        catch { }

        lock (_stateGate)
        {
            _userInfoCache.Set(userId, (result, DateTime.UtcNow.AddMinutes(result is null ? 2 : 60)));
        }
        return result;
    }

    private async Task<string?> ResolveThumbnailUrlAsync(string? endpoint, string cacheKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(cacheKey)) return null;
        if (_thumbnailCache.TryGetValue(cacheKey, out var cached) && cached.Expires > DateTime.UtcNow)
            return cached.Url;

        string? url = null;
        try
        {
            using var response = await Http.GetAsync(endpoint, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var document = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            if (document.RootElement.TryGetProperty("data", out var data) && data.GetArrayLength() > 0 &&
                data[0].TryGetProperty("imageUrl", out var imageUrl))
                url = imageUrl.GetString();
        }
        catch { }

        _thumbnailCache.Set(cacheKey, (url, DateTime.UtcNow.AddMinutes(url is null ? 1 : 15)));
        return url;
    }

    private async Task<string> FetchGameNameAsync(string universeId)
    {
        var name = "Roblox";
        try
        {
            using var response = await Http.GetAsync($"https://games.roblox.com/v1/games?universeIds={Uri.EscapeDataString(universeId)}");
            response.EnsureSuccessStatusCode();
            using var document = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (document.RootElement.TryGetProperty("data", out var data) && data.GetArrayLength() > 0 && data[0].TryGetProperty("name", out var value))
                name = value.GetString() ?? "Roblox";
        }
        catch { }

        _gameNameCache.Set(universeId, (name, DateTime.UtcNow.Add(name == "Roblox" ? TimeSpan.FromMinutes(1) : GameNameCacheLifetime)));
        return name;
    }

    public string GetRecentLogTail(int maxLines = 40)
    {
        try
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "logs");
            if (!Directory.Exists(directory)) return string.Empty;

            var latest = Directory.EnumerateFiles(directory, "*.log")
                .Select(p => new FileInfo(p))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            if (latest is null || !latest.Exists) return string.Empty;

            using var stream = new FileStream(latest.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            var lines = new Queue<string>(maxLines);
            while (reader.ReadLine() is { } line)
            {
                if (lines.Count >= maxLines) lines.Dequeue();
                lines.Enqueue(line);
            }
            return string.Join(Environment.NewLine, lines);
        }
        catch
        {
            return string.Empty;
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Rikeoware/2.0");
        return client;
    }
}
