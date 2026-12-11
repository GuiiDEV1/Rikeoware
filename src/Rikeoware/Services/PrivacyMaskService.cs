using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Linq;

namespace Rikeoware.Services;

public static partial class PrivacyMaskService
{
    [GeneratedRegex(@"\b(?:\d{1,3}\.){3}\d{1,3}\b|\b(?<label>Place|PID|Job(?:Id)?|User(?:Id)?|Universe)\s*[:#]?\s*[0-9a-f-]{4,}\b|\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b", RegexOptions.IgnoreCase)]
    private static partial Regex SensitiveValueRegex();

    public static string Mask(string? value, bool enabled, IEnumerable<string>? accountNames = null)
    {
        if (!enabled || string.IsNullOrEmpty(value)) return value ?? string.Empty;
        var masked = SensitiveValueRegex().Replace(value, match =>
        {
            var label = match.Groups["label"].Success ? match.Groups["label"].Value + " " : string.Empty;
            return label + "••••";
        });
        if (accountNames is null) return masked;

        foreach (var accountName in accountNames
                     .Where(name => !string.IsNullOrWhiteSpace(name) && name.Trim().Length >= 3)
                     .Select(name => name.Trim())
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .OrderByDescending(name => name.Length))
        {
            masked = Regex.Replace(masked, Regex.Escape(accountName), "Conta protegida", RegexOptions.IgnoreCase);
        }
        return masked;
    }

    public static string MaskAccount(string? value, bool enabled) => enabled ? "Conta protegida" : value ?? string.Empty;
}
