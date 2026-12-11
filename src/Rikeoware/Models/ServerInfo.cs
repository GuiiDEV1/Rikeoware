namespace Rikeoware.Models;

public sealed class ServerInfo
{
    public string Id { get; init; } = string.Empty;
    public int Playing { get; init; }
    public int MaxPlayers { get; init; }
    public int? PingMs { get; set; }
    public int? RealPingMs { get; set; }
    public bool RealPingMeasured { get; set; }
    public bool IsPinging { get; set; }
    public double? Fps { get; set; }
    public string? Region { get; set; }
    public string? City { get; set; }
    public string? Country { get; set; }
    public string? CountryCode { get; set; }
    public string? IpAddress { get; set; }
    public int? DatacenterId { get; set; }
    public string RegionSource { get; set; } = "Não disponível";
    public RegionConfidence Confidence { get; set; } = RegionConfidence.Unknown;
    public DateTime? RegionResolvedAt { get; set; }
    public int? RawPingMs { get; set; }
    public DateTime? CreatedAt { get; init; }
    public string PlayerLabel => $"{Playing}/{MaxPlayers} jogadores";
    public string QualityLabel
    {
        get
        {
            if (RealPingMeasured && RealPingMs is { } realPing)
                return $"{realPing} ms (real)";
            if (IsPinging)
                return "Medindo ping...";
            if (PingMs is not { } ping) return "Ping indisponível";
            if (RawPingMs is { } raw && raw != ping)
                return $"~{ping} ms (local {raw}ms)";
            return $"{ping} ms";
        }
    }
    /// <summary>Simple health indicator derived from the server FPS reported by Roblox.</summary>
    public string StabilityLabel => Fps switch
    {
        >= 50 => "Estável",
        null => "Status indisponível",
        _ => "Instável"
    };
    public bool IsConfirmed => Confidence is RegionConfidence.High;
    public string RegionKey => RegionCatalog.Normalize(Region);
    public string RegionLabel
    {
        get
        {
            var baseRegion = RegionCatalog.Normalize(Region);
            if (baseRegion == RegionCatalog.Unknown) return "Não confirmada";
            var tag = CountryCodeToFlag(CountryCode);
            var prefix = string.IsNullOrEmpty(tag) ? string.Empty : tag + " ";
            if (!string.IsNullOrWhiteSpace(City) && !string.IsNullOrWhiteSpace(Country))
                return $"{prefix}{baseRegion} ({City}, {Country})";
            if (!string.IsNullOrWhiteSpace(Country))
                return $"{prefix}{baseRegion} ({Country})";
            return $"{prefix}{baseRegion}";
        }
    }

    public static string CountryCodeToFlag(string? countryCode)
    {
        if (string.IsNullOrWhiteSpace(countryCode) || countryCode.Length != 2) return string.Empty;
        var c1 = char.ToUpperInvariant(countryCode[0]);
        var c2 = char.ToUpperInvariant(countryCode[1]);
        if (c1 < 'A' || c1 > 'Z' || c2 < 'A' || c2 > 'Z') return string.Empty;
        return $"[{c1}{c2}]";
    }

    public string EvidenceLabel => RegionSource == "Não disponível"
        ? $"Região não confirmada · {ConfidenceLabel}"
        : $"{RegionSource} · {ConfidenceLabel} · {ResolutionLabel}";
    public string ResolutionLabel => RegionResolvedAt is { } resolvedAt
        ? $"resolvida {resolvedAt.ToLocalTime():HH:mm:ss}"
        : "data indisponível";
    public string ConfidenceLabel => Confidence switch
    {
        RegionConfidence.High => "alta confiança",
        RegionConfidence.Medium => "confiança média",
        RegionConfidence.Low => "baixa confiança",
        _ => "sem evidência"
    };
}
