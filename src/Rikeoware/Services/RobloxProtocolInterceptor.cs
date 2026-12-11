using Microsoft.Win32;

namespace Rikeoware.Services;

/// <summary>
/// Redirects the per-user roblox-player protocol to Rikeoware so browser play
/// buttons go through the launch handler. The original Player command is kept
/// as a backup value and restored when the feature is disabled.
/// </summary>
public static class RobloxProtocolInterceptor
{
    private const string ProtocolKey = @"Software\Classes\roblox-player";
    private const string CommandKey = ProtocolKey + @"\shell\open\command";
    private const string BackupValueName = "RobloxPlayerCommand";

    public static bool IsRikeowareOwned()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(CommandKey);
            return (key?.GetValue(string.Empty) as string)
                ?.Contains(RobloxLaunchHandler.ArgumentName, StringComparison.OrdinalIgnoreCase) == true;
        }
        catch { return false; }
    }

    public static bool Apply(LogService? log = null)
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe)) return false;
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase)) return false;

        try
        {
            using var protocol = Registry.CurrentUser.CreateSubKey(ProtocolKey);
            if (protocol is null) return false;
            protocol.SetValue(string.Empty, "URL:Roblox Game");
            protocol.SetValue("URL Protocol", string.Empty);

            using var command = protocol.CreateSubKey(@"shell\open\command");
            if (command is null) return false;
            var current = command.GetValue(string.Empty) as string;
            if (!string.IsNullOrWhiteSpace(current) &&
                !current.Contains(RobloxLaunchHandler.ArgumentName, StringComparison.OrdinalIgnoreCase))
            {
                command.SetValue(BackupValueName, current);
            }
            command.SetValue(string.Empty, $"\"{exe}\" {RobloxLaunchHandler.ArgumentName} \"%1\"");
            log?.Info("Interceptador: roblox-player agora abre pelo Rikeoware.");
            return true;
        }
        catch (Exception ex)
        {
            log?.Warning($"Interceptador: falha ao registrar roblox-player ({ex.Message}).");
            return false;
        }
    }

    public static bool Restore(LogService? log = null)
    {
        try
        {
            using var command = Registry.CurrentUser.OpenSubKey(CommandKey, writable: true);
            if (command is null) return false;

            var backup = command.GetValue(BackupValueName) as string;
            if (string.IsNullOrWhiteSpace(backup))
            {
                var executable = RobloxAuthService.FindInstalledPlayerExecutable();
                if (executable is null) return false;
                backup = $"\"{executable}\" \"%1\"";
            }

            command.SetValue(string.Empty, backup);
            command.DeleteValue(BackupValueName, throwOnMissingValue: false);
            log?.Info("Interceptador: roblox-player devolvido ao Roblox Player.");
            return true;
        }
        catch (Exception ex)
        {
            log?.Warning($"Interceptador: falha ao restaurar roblox-player ({ex.Message}).");
            return false;
        }
    }
}
