using Microsoft.Win32;

namespace Rikeoware.Services;

public sealed class StartupService(LogService log)
{
    private const string RegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Rikeoware";
    public bool IsEnabled()
    {
        try { using var key = Registry.CurrentUser.OpenSubKey(RegistryPath); return key?.GetValue(ValueName) is string value && !string.IsNullOrWhiteSpace(value); }
        catch { return false; }
    }
    public bool SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RegistryPath);
            if (enabled)
            {
                var targetExe = File.Exists(AppPaths.InstallExePath) ? AppPaths.InstallExePath : Environment.ProcessPath;
                key.SetValue(ValueName, $"\"{targetExe}\"");
            }
            else key.DeleteValue(ValueName, false);
            return true;
        }
        catch (Exception ex) { log.Warning($"Inicializacao automatica: {ex.Message}"); return false; }
    }

    public static bool RemoveStartupEntry()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryPath, true);
            key?.DeleteValue(ValueName, false);
            return true;
        }
        catch { return false; }
    }
}
