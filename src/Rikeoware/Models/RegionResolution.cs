using System.Collections.Generic;
using System.Linq;

namespace Rikeoware.Models;

public enum RegionConfidence
{
    Unknown,
    Low,
    Medium,
    High
}

public static class RegionCatalog
{
    public const string SouthAmerica = "América do Sul";
    public const string NorthAmerica = "América do Norte";
    public const string Europe = "Europa";
    public const string AsiaOceania = "Ásia/Oceania";
    public const string Unknown = "Não confirmada";

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Unknown;
        var text = value.Trim();
        if (text.Equals("SA", System.StringComparison.OrdinalIgnoreCase) || text.Contains("South America", System.StringComparison.OrdinalIgnoreCase) || text.Contains("América do Sul", System.StringComparison.OrdinalIgnoreCase) || text.Contains("America del Sur", System.StringComparison.OrdinalIgnoreCase)) return SouthAmerica;
        if (text.Equals("NA", System.StringComparison.OrdinalIgnoreCase) || text.Contains("North America", System.StringComparison.OrdinalIgnoreCase) || text.Contains("América do Norte", System.StringComparison.OrdinalIgnoreCase) || text.Contains("America del Norte", System.StringComparison.OrdinalIgnoreCase)) return NorthAmerica;
        if (text.Equals("EU", System.StringComparison.OrdinalIgnoreCase) || text.Contains("Europe", System.StringComparison.OrdinalIgnoreCase) || text.Contains("Europa", System.StringComparison.OrdinalIgnoreCase)) return Europe;
        if (text.Equals("AS", System.StringComparison.OrdinalIgnoreCase) || text.Contains("Asia", System.StringComparison.OrdinalIgnoreCase) || text.Contains("Ásia", System.StringComparison.OrdinalIgnoreCase) || text.Contains("Oceania", System.StringComparison.OrdinalIgnoreCase)) return AsiaOceania;
        return Unknown;
    }

    public static string FromCountryCode(string? value)
    {
        var code = value?.Trim().ToUpperInvariant() ?? string.Empty;
        if (code.Length != 2) return Unknown;
        if (code is "BR" or "AR" or "BO" or "CL" or "CO" or "EC" or "FK" or "GF" or "GY" or "PE" or "PY" or "SR" or "UY" or "VE") return SouthAmerica;
        if (code is "US" or "CA" or "MX" or "GT" or "BZ" or "SV" or "HN" or "NI" or "CR" or "PA" or "CU" or "DO" or "HT" or "JM" or "PR" or "BS" or "BB" or "TT") return NorthAmerica;
        if (code is "AL" or "AD" or "AT" or "BY" or "BE" or "BA" or "BG" or "HR" or "CY" or "CZ" or "DK" or "EE" or "FI" or "FR" or "DE" or "GR" or "HU" or "IS" or "IE" or "IT" or "XK" or "LV" or "LI" or "LT" or "LU" or "MT" or "MD" or "MC" or "ME" or "NL" or "MK" or "NO" or "PL" or "PT" or "RO" or "SM" or "RS" or "SK" or "SI" or "ES" or "SE" or "CH" or "UA" or "GB" or "VA") return Europe;
        if (code is "CN" or "JP" or "KR" or "TW" or "HK" or "MO" or "SG" or "MY" or "TH" or "VN" or "ID" or "PH" or "IN" or "PK" or "BD" or "LK" or "AU" or "NZ") return AsiaOceania;
        return Unknown;
    }
}

public sealed record RegionConsensusResult(string RegionKey, RegionConfidence Confidence, bool IsConfirmed);

public static class RegionConsensus
{
    public static RegionConsensusResult Resolve(IEnumerable<string?> countryCodes)
    {
        var groups = countryCodes
            .Select(RegionCatalog.FromCountryCode)
            .Where(region => region != RegionCatalog.Unknown)
            .GroupBy(region => region, System.StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .ToArray();
        if (groups.Length == 0) return new(RegionCatalog.Unknown, RegionConfidence.Unknown, false);
        var winner = groups[0];
        var tied = groups.Skip(1).Any(group => group.Count() == winner.Count());
        if (tied) return new(RegionCatalog.Unknown, RegionConfidence.Low, false);
        var hasConsensus = winner.Count() >= 2;
        return new(winner.Key, hasConsensus ? RegionConfidence.High : RegionConfidence.Medium, hasConsensus);
    }
}
