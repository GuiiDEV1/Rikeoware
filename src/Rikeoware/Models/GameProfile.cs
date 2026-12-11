namespace Rikeoware.Models;

public sealed class GameProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string? PlaceId { get; set; }
    public string? UniverseId { get; set; }
    public string Description { get; set; } = string.Empty;
    public string? ThumbnailUrl { get; set; }
    public int? TargetFps { get; set; }
    public Dictionary<string, string> Flags { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public string ScopeLabel => !string.IsNullOrWhiteSpace(UniverseId) ? $"Universe {UniverseId}" : $"Place {PlaceId}";
}
