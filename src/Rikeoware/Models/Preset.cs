namespace Rikeoware.Models;

public sealed class Preset
{
    public required string Name { get; init; }
    public string? Id { get; init; }
    public string Description { get; init; } = string.Empty;
    public string Icon { get; init; } = "✦";
    public Dictionary<string, string> Flags { get; init; } = [];
    public bool IsCustom { get; init; }
    public bool IsPublic { get; set; }
    public bool IsFavorite { get; init; }
}
