namespace Rikeoware.Models;

public sealed record RobloxLogState(
    string? PlaceId = null,
    string? UniverseId = null,
    string? JobId = null,
    string? ServerIp = null,
    string? ServerPort = null,
    DateTime? LogUpdatedAt = null,
    string? UserId = null)
{
    public bool IsActive => LogUpdatedAt is { } timestamp && DateTime.UtcNow - timestamp.ToUniversalTime() < TimeSpan.FromMinutes(5);
}

public sealed record ServerLocation(
    string Ip,
    string Country,
    string CountryCode,
    string City,
    string State = "Offline",
    string RegionKey = RegionCatalog.Unknown,
    string RegionSource = "Não disponível",
    RegionConfidence Confidence = RegionConfidence.Unknown,
    DateTime? ResolvedAtUtc = null)
{
    public static ServerLocation Offline { get; } = new("Offline", "Roblox fechado", "", "—");
    public string Display => State == "Connected" ? (string.IsNullOrWhiteSpace(City) ? Country : $"{City}, {Country}") : Country;
    public string RegionLabel => State == "Connected" ? RegionKey : RegionCatalog.Unknown;
    public string ConfidenceLabel => Confidence switch
    {
        RegionConfidence.High => "confiança alta",
        RegionConfidence.Medium => "confiança média",
        RegionConfidence.Low => "confiança baixa",
        _ => "sem evidência"
    };
    public string ResolutionLabel => ResolvedAtUtc is { } resolvedAt
        ? $"resolvida {resolvedAt.ToLocalTime():HH:mm:ss}"
        : "data indisponível";
}
