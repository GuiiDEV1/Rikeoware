using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace Rikeoware.Services;

/// <summary>
/// Handles roblox-player: links while Rikeoware backs the protocol. Each link
/// is applied to the saved FastFlags and then handed to the real Player
/// executable, so browser play buttons keep working with the strap enabled.
/// </summary>
public static class RobloxLaunchHandler
{
    public const string ArgumentName = "--roblox-uri";
    public const string LaunchEventName = "Rikeoware_LaunchRequest_Event";

    private static string PendingFile => Path.Combine(AppPaths.DataDirectory, "pending_launch.json");

    public static string? TryGetLaunchUri(IReadOnlyList<string>? args)
    {
        if (args is null || args.Count == 0) return null;
        for (var index = 0; index < args.Count; index++)
        {
            var arg = args[index]?.Trim();
            if (string.IsNullOrEmpty(arg)) continue;
            if (arg.Equals(ArgumentName, StringComparison.OrdinalIgnoreCase))
                return index + 1 < args.Count ? Normalize(args[index + 1]) : null;
            if (arg.StartsWith(ArgumentName + "=", StringComparison.OrdinalIgnoreCase))
                return Normalize(arg[(ArgumentName.Length + 1)..]);
            if (arg.StartsWith("roblox-player:", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("roblox:", StringComparison.OrdinalIgnoreCase))
                return Normalize(arg);
        }
        return null;
    }

    private static string? Normalize(string? value)
    {
        var trimmed = value?.Trim().Trim('"');
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    public static void ForwardToRunningInstance(string uri)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            File.WriteAllText(PendingFile, JsonSerializer.Serialize(new { uri, requested_utc = DateTime.UtcNow }));
            if (EventWaitHandle.TryOpenExisting(LaunchEventName, out var handle))
            {
                handle.Set();
                handle.Dispose();
            }
        }
        catch { }
    }

    public static string? TakePendingUri()
    {
        try
        {
            if (!File.Exists(PendingFile)) return null;
            var json = File.ReadAllText(PendingFile);
            File.Delete(PendingFile);
            using var document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty("uri", out var node) ? Normalize(node.GetString()) : null;
        }
        catch { return null; }
    }

    public static (bool Success, string Message) Launch(string uri, AppServices services)
    {
        var executable = FindPlayerExecutable(services.Roblox.PreferredVersionGuid);
        if (executable is null)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
                return (true, "Roblox iniciado pelo sistema (executável local não encontrado).");
            }
            catch (Exception ex)
            {
                return (false, $"Não foi possível iniciar o Roblox: {ex.Message}");
            }
        }

        try
        {
            var start = new ProcessStartInfo
            {
                FileName = executable,
                WorkingDirectory = Path.GetDirectoryName(executable) ?? Environment.CurrentDirectory,
                UseShellExecute = false
            };
            start.ArgumentList.Add(uri);
            Process.Start(start);
            services.Log.Info($"Interceptador: Roblox iniciado com as FastFlags do Rikeoware ({Path.GetFileName(Path.GetDirectoryName(executable))}).");
            return (true, "Roblox iniciado com as FastFlags do Rikeoware.");
        }
        catch (Exception ex)
        {
            return (false, $"Falha ao iniciar o Roblox: {ex.Message}");
        }
    }

    private static string? FindPlayerExecutable(string? preferredVersionGuid)
    {
        try
        {
            var versions = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "Versions");
            if (Directory.Exists(versions))
            {
                var candidates = Directory.EnumerateDirectories(versions)
                    .Select(directory => new
                    {
                        Directory = directory,
                        Exe = new[] { "RobloxPlayerBeta.exe", "RobloxPlayer.exe" }
                            .Select(name => Path.Combine(directory, name))
                            .FirstOrDefault(File.Exists)
                    })
                    .Where(candidate => candidate.Exe is not null)
                    .ToList();

                if (!string.IsNullOrWhiteSpace(preferredVersionGuid))
                {
                    var pinned = candidates.FirstOrDefault(candidate => string.Equals(
                        Path.GetFileName(candidate.Directory), preferredVersionGuid.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (pinned?.Exe is not null) return pinned.Exe;
                }

                var newest = candidates
                    .OrderByDescending(candidate => File.GetLastWriteTimeUtc(candidate.Exe!))
                    .FirstOrDefault();
                if (newest?.Exe is not null) return newest.Exe;
            }

            foreach (var root in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
            })
            {
                if (string.IsNullOrWhiteSpace(root)) continue;
                foreach (var name in new[] { "RobloxPlayerBeta.exe", "RobloxPlayer.exe" })
                {
                    var path = Path.Combine(root, "Roblox", name);
                    if (File.Exists(path)) return path;
                }
            }
        }
        catch { }
        return null;
    }
}
