using Microsoft.Win32;
using Rikeoware.Models;

namespace Rikeoware.Services;

public enum ProtocolAction { None, Join, ApplyPreset, ImportPreset, OpenPage }

public sealed record ProtocolRequest(ProtocolAction Action, string? PlaceId = null, string? JobId = null, string? PresetName = null, string? Page = null)
{
    public string? JoinUrl => Action == ProtocolAction.Join && !string.IsNullOrWhiteSpace(PlaceId)
        ? RobloxLogService.BuildJoinUrl(new RobloxLogState(PlaceId, JobId: JobId))
        : null;
}

/// <summary>Registers and parses safe, local noozy:// deep links.</summary>
public sealed class ProtocolService(LogService log)
{
    private const uint ShcneAssocChanged = 0x08000000;
    private const uint ShcnfIdList = 0x0000;

    [System.Runtime.InteropServices.DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);

    public void Register()
    {
        try
        {
            var executable = File.Exists(AppPaths.InstallExePath) ? AppPaths.InstallExePath : Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executable)) return;
            var commandLine = $"\"{executable}\" \"%1\"";

            // Register the scheme in the per-user hive so portable builds do
            // not require elevation.  Keep the descriptive default value (it
            // is what Windows shows in the protocol picker) and also expose a
            // proper ProgID through Capabilities for Chromium/Edge's
            // AssocQueryString lookup.
            foreach (var scheme in new[] { "noozy", "rikeoware" })
            {
                using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{scheme}");
                key?.SetValue(string.Empty, "URL:Rikeoware");
                key?.SetValue("URL Protocol", string.Empty);
                key?.SetValue("FriendlyTypeName", "Rikeoware link");
                key?.SetValue("FriendlyAppName", "Rikeoware");
                using var icon = key?.CreateSubKey("DefaultIcon");
                icon?.SetValue(string.Empty, $"\"{executable}\",0");
                using var command = key?.CreateSubKey(@"shell\open\command");
                command?.SetValue(string.Empty, commandLine);
            }

            using (var app = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Applications\Rikeoware.exe"))
            {
                app?.SetValue("FriendlyAppName", "Rikeoware");
                app?.SetValue("DefaultIcon", $"\"{executable}\",0");
                using var appCommand = app?.CreateSubKey(@"shell\open\command");
                appCommand?.SetValue(string.Empty, commandLine);
                using var capabilities = app?.CreateSubKey("Capabilities");
                capabilities?.SetValue("ApplicationName", "Rikeoware");
                capabilities?.SetValue("ApplicationDescription", "Importe presets compartilhados no Rikeoware");
                using var urls = capabilities?.CreateSubKey("UrlAssociations");
                urls?.SetValue("noozy", "RikeowareURL");
                urls?.SetValue("rikeoware", "RikeowareURL");
            }

            using (var progId = Registry.CurrentUser.CreateSubKey(@"Software\Classes\RikeowareURL"))
            {
                progId?.SetValue(string.Empty, "Rikeoware URL");
                progId?.SetValue("FriendlyAppName", "Rikeoware");
                using var progCommand = progId?.CreateSubKey(@"shell\open\command");
                progCommand?.SetValue(string.Empty, commandLine);
            }
            using (var registered = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
                registered?.SetValue("Rikeoware", @"Software\Classes\Applications\Rikeoware.exe\Capabilities");

            // Give ShellExecute/Chromium a per-user App Paths entry as well.
            // This is especially important when the browser was already open
            // before the installer registered the protocol.
            using var appPath = Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\App Paths\Rikeoware.exe");
            appPath?.SetValue(string.Empty, executable);
            appPath?.SetValue("Path", Path.GetDirectoryName(executable) ?? string.Empty);
            appPath?.SetValue("UseUrl", 1, RegistryValueKind.DWord);
            appPath?.SetValue("SupportedProtocols", "noozy;rikeoware");

            SHChangeNotify(ShcneAssocChanged, ShcnfIdList, IntPtr.Zero, IntPtr.Zero);
        }
        catch (Exception ex) { log.Warning($"Links Rikeoware: nao foi possivel registrar o protocolo ({ex.Message})."); }
    }

    public static void Unregister()
    {
        try
        {
            foreach (var scheme in new[] { "noozy", "rikeoware" })
            {
                Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{scheme}", false);
            }
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Applications\Rikeoware.exe", false);
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\RikeowareURL", false);

            using (var registered = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true))
            {
                registered?.DeleteValue("Rikeoware", false);
            }

            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\App Paths\Rikeoware.exe", false);

            SHChangeNotify(ShcneAssocChanged, ShcnfIdList, IntPtr.Zero, IntPtr.Zero);
        }
        catch { }
    }

    public bool TryParse(IEnumerable<string> args, out ProtocolRequest request)
    {
        foreach (var argument in args)
        {
            if (!Uri.TryCreate(argument, UriKind.Absolute, out var uri) ||
                (!uri.Scheme.Equals("noozy", StringComparison.OrdinalIgnoreCase) &&
                 !uri.Scheme.Equals("rikeoware", StringComparison.OrdinalIgnoreCase))) continue;
            var host = uri.Host.ToLowerInvariant();
            if (host == "join")
            {
                var place = Query(uri, "placeId");
                if (!string.IsNullOrWhiteSpace(place) && place.All(char.IsDigit))
                {
                    request = new ProtocolRequest(ProtocolAction.Join, place, Query(uri, "jobId"));
                    return true;
                }
            }
            else if (host == "preset")
            {
                var name = Uri.UnescapeDataString(uri.AbsolutePath.Trim('/'));
                if (name.Length is > 0 and <= 120) { request = new ProtocolRequest(ProtocolAction.ApplyPreset, PresetName: name); return true; }
            }
            else if (host == "preset-import")
            {
                var token = uri.AbsolutePath.Trim('/');
                if (token.Length is > 0 and <= 120) { request = new ProtocolRequest(ProtocolAction.ImportPreset, PresetName: Uri.UnescapeDataString(token)); return true; }
            }
            else if (host == "open")
            {
                var page = Uri.UnescapeDataString(uri.AbsolutePath.Trim('/')).ToLowerInvariant();
                if (page is "dashboard" or "fastflags" or "presets" or "integrations" or "tweaks" or "logs" or "settings")
                { request = new ProtocolRequest(ProtocolAction.OpenPage, Page: page); return true; }
            }
        }
        request = new ProtocolRequest(ProtocolAction.None);
        return false;
    }

    private static string? Query(Uri uri, string key)
    {
        var query = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
        foreach (var pair in query)
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2 && parts[0].Equals(key, StringComparison.OrdinalIgnoreCase)) return Uri.UnescapeDataString(parts[1]);
        }
        return null;
    }
}
