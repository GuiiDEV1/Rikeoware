using System;

namespace Rikeoware.Models;

public sealed class QuickPlayGame
{
    public string PlaceId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ThumbnailUrl { get; set; } = string.Empty;
    public DateTime LastPlayedUtc { get; set; } = DateTime.UtcNow;
    public bool IsPinned { get; set; } = true;
    public string? PreferredAccountId { get; set; }
}
