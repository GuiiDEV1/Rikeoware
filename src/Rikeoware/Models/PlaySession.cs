namespace Rikeoware.Models;

public sealed class PlaySession
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public string? PlaceId { get; set; }
    public string? UniverseId { get; set; }
    public string? JobId { get; set; }
    public string? ServerIp { get; set; }
    public string? ServerPort { get; set; }
    public string GameName { get; set; } = "Roblox";
    public string ServerDisplay { get; set; } = "Localização indisponível";
    public bool IsActive => EndedAt is null;
    public TimeSpan Duration => (EndedAt ?? DateTime.UtcNow) - StartedAt;
    public string DurationLabel => Duration.TotalHours >= 1 ? Duration.ToString(@"h\h\ mm\m\i\n") : Duration.ToString(@"mm\:ss");
    public string DateLabel => StartedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
}
