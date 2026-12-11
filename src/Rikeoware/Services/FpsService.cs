using System.Text.RegularExpressions;

namespace Rikeoware.Services;

public sealed class FpsService
{
    private static readonly Regex Cap = new("(<int name=\"FramerateCap\">)\\d+(</int>)", RegexOptions.Compiled);
    private static string SettingsFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "GlobalBasicSettings_13.xml");

    public (bool Success, string Message) SetCap(int targetFps, bool lockFile)
    {
        if (!File.Exists(SettingsFile)) return (false, "GlobalBasicSettings_13.xml não encontrado. Abra o Roblox uma vez antes.");
        try
        {
            File.SetAttributes(SettingsFile, FileAttributes.Normal);
            var text = File.ReadAllText(SettingsFile);
            var cap = Math.Clamp(targetFps, 30, 9999);
            // Use a MatchEvaluator instead of a replacement string.  A value such
            // as 9999 next to "$1" is parsed by Regex.Replace as a (non-existent)
            // group named 19999, corrupting GlobalBasicSettings_13.xml.
            text = Cap.IsMatch(text)
                ? Cap.Replace(text, match => $"{match.Groups[1].Value}{cap}{match.Groups[2].Value}")
                : text.Replace("<Properties>", $"<Properties>{Environment.NewLine}\t\t\t<int name=\"FramerateCap\">{cap}</int>", StringComparison.Ordinal);
            File.WriteAllText(SettingsFile, text);
            // Do not mark the whole Roblox settings file read-only: Roblox needs
            // to write this file on shutdown to persist graphics and input prefs.
            // The cap is reapplied by Rikeoware on its next start instead.
            File.SetAttributes(SettingsFile, FileAttributes.Normal);
            return (true, $"Limite de FPS ajustado para {cap}.");
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    public (bool Success, string Message) RestoreWritable()
    {
        if (!File.Exists(SettingsFile)) return (false, "GlobalBasicSettings_13.xml não encontrado.");
        try { File.SetAttributes(SettingsFile, FileAttributes.Normal); return (true, "Arquivo de FPS liberado para o Roblox."); } catch (Exception ex) { return (false, ex.Message); }
    }
}
