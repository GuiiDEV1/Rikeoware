using System.Text.Json;
using Rikeoware.Core.Abstractions;
using Rikeoware.Core.Models;
using Rikeoware.Core.Services;

namespace Rikeoware.Platform.Linux;

public sealed class SoberRobloxService : IRobloxPlatform
{
    private static readonly string[] TargetProcessNames = ["sober", "sober-bin", "org.vinegarhq.Sober", "robloxplayerbeta.exe"];
    private readonly IMemoryPlatform _memory;
    private readonly LogService _log;

    public bool IsRunning => GetRunningProcessId() is not null;

    public SoberRobloxService(IMemoryPlatform memory, LogService log)
    {
        _memory = memory;
        _log = log;
    }

    public int? GetRunningProcessId()
    {
        try
        {
            var procDir = new DirectoryInfo("/proc");
            if (!procDir.Exists) return null;

            int? fallbackPid = null;

            foreach (var dir in procDir.EnumerateDirectories())
            {
                if (!int.TryParse(dir.Name, out var pid)) continue;

                // 1. Check comm (exact binary name, e.g. 'sober')
                var commPath = Path.Combine(dir.FullName, "comm");
                if (File.Exists(commPath))
                {
                    try
                    {
                        var comm = File.ReadAllText(commPath).Trim();
                        if (comm.Equals("sober", StringComparison.OrdinalIgnoreCase) ||
                            comm.Equals("sober-bin", StringComparison.OrdinalIgnoreCase) ||
                            comm.Equals("RobloxPlayerBeta", StringComparison.OrdinalIgnoreCase))
                        {
                            return pid;
                        }
                    }
                    catch { }
                }

                // 2. Check cmdline (full command line arguments)
                var cmdlinePath = Path.Combine(dir.FullName, "cmdline");
                if (File.Exists(cmdlinePath))
                {
                    try
                    {
                        var bytes = File.ReadAllBytes(cmdlinePath);
                        var cmd = System.Text.Encoding.UTF8.GetString(bytes).Replace('\0', ' ');
                        foreach (var target in TargetProcessNames)
                        {
                            if (cmd.Contains(target, StringComparison.OrdinalIgnoreCase))
                            {
                                if (cmd.Contains("bwrap", StringComparison.OrdinalIgnoreCase))
                                {
                                    fallbackPid ??= pid;
                                }
                                else
                                {
                                    return pid;
                                }
                            }
                        }
                    }
                    catch { }
                }
            }

            return fallbackPid;
        }
        catch { }
        return null;
    }

    public ulong? GetBaseAddress(int pid)
    {
        var mapsPath = $"/proc/{pid}/maps";
        if (!File.Exists(mapsPath)) return null;

        try
        {
            ulong? firstExec = null;
            foreach (var line in File.ReadLines(mapsPath))
            {
                var lower = line.ToLowerInvariant();
                if (!firstExec.HasValue && (lower.Contains(" r-xp ") || lower.Contains(" r--p ")))
                {
                    var range = line.Split(' ')[0];
                    if (ulong.TryParse(range.Split('-')[0], System.Globalization.NumberStyles.HexNumber, null, out var addr))
                        firstExec = addr;
                }

                if (lower.Contains("libroblox.so") || lower.Contains("sober") || lower.Contains("roblox"))
                {
                    var range = line.Split(' ')[0];
                    if (ulong.TryParse(range.Split('-')[0], System.Globalization.NumberStyles.HexNumber, null, out var addr))
                        return addr;
                }
            }
            return firstExec;
        }
        catch { return null; }
    }

    private static string GetHomeDirectory() =>
        Environment.GetEnvironmentVariable("HOME") is { Length: > 0 } envHome
            ? envHome
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public IReadOnlyList<string> GetVersionDirectories()
    {
        var home = GetHomeDirectory();
        var candidates = new[]
        {
            Path.Combine(home, ".var/app/org.vinegarhq.Sober/data/sober/exe"),
            Path.Combine(home, ".var/app/org.vinegarhq.Sober/data/sober"),
            Path.Combine(home, ".var/app/org.vinegarhq.Sober/data/roblox"),
            Path.Combine(home, ".var/app/org.vinegarhq.Sober/config/sober"),
            Path.Combine(home, ".config/sober"),
            Path.Combine(home, ".local/share/sober"),
            Path.Combine(home, ".var/app/org.vinegarhq.Vinegar/data/vinegar/prefixes/roblox/drive_c/users")
        };

        var list = new List<string>();
        foreach (var c in candidates)
        {
            if (Directory.Exists(c)) list.Add(c);
        }

        // Default paths even if directory will be created
        if (list.Count == 0)
        {
            list.Add(Path.Combine(home, ".var/app/org.vinegarhq.Sober/data/sober/exe"));
            list.Add(Path.Combine(home, ".var/app/org.vinegarhq.Sober/data/roblox"));
            list.Add(Path.Combine(home, ".var/app/org.vinegarhq.Sober/config/sober"));
        }
        return list;
    }

    public (bool Success, string Message) ApplyFastFlags(IReadOnlyDictionary<string, object> flags, IReadOnlyList<FastFlag>? flagModels = null, bool dfLock = true, bool safeMode = false)
    {
        var written = 0;
        foreach (var dir in GetVersionDirectories())
        {
            try
            {
                var clientSettingsDir = Path.Combine(dir, "ClientSettings");
                Directory.CreateDirectory(clientSettingsDir);
                var targetFile = Path.Combine(clientSettingsDir, "ClientAppSettings.json");
                var tmpFile = targetFile + ".tmp";

                var payload = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                if (File.Exists(targetFile))
                {
                    try
                    {
                        var text = File.ReadAllText(targetFile);
                        var existing = JsonSerializer.Deserialize<Dictionary<string, object>>(text);
                        if (existing is not null)
                        {
                            foreach (var (k, v) in existing) payload[k] = v;
                        }
                    }
                    catch { }
                }

                foreach (var (k, v) in flags) payload[k] = v;

                var options = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(tmpFile, JsonSerializer.Serialize(payload, options));
                File.Move(tmpFile, targetFile, overwrite: true);
                written++;
            }
            catch (Exception ex)
            {
                _log.Warning($"Falha ao gravar ClientAppSettings.json em {dir}: {ex.Message}");
            }
        }

        SyncSoberConfigFFlags(flags);

        // Live Memory Injection on Linux
        var pid = GetRunningProcessId();
        if (pid.HasValue && flagModels is not null && !safeMode)
        {
            if (_memory.Attach(pid.Value))
            {
                var activeList = flagModels.Where(x => x.Enabled).ToList();
                if (activeList.Count > 0)
                {
                    var (memWritten, memSkipped, memLocked) = _memory.ApplyLiveFlags(activeList, dfLock);
                    var detail = memSkipped > 0 ? $" ({memSkipped} exclusivas de JSON sem RVA)" : "";
                    _log.Info($"Injeção Memória Linux: {memWritten} aplicadas ao vivo ({memLocked} travadas via DF-Lock){detail}.");
                }
            }
            else
            {
                var yama = GetYamaPtraceScope();
                if (yama > 0)
                {
                    _log.Info($"Sober: Injeção em RAM bloqueada pelo Yama LSM (ptrace_scope = {yama}). Execute 'sudo sysctl kernel.yama.ptrace_scope=0' para habilitar DF-Lock, ou use o Modo Seguro.");
                }
                else
                {
                    _log.Info("Sober: Injeção em RAM indisponível para o processo atual. Modo Seguro manteve todas as FastFlags ativas via ClientAppSettings.json.");
                }
            }
        }

        var msg = $"FastFlags sincronizadas no Sober ({written} diretório(s)).";
        return (true, msg);
    }

    private static readonly JsonSerializerOptions SoberJsonOptions = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true
    };

    private void SyncSoberConfigFFlags(IReadOnlyDictionary<string, object> flags)
    {
        var home = GetHomeDirectory();
        var configPaths = new[]
        {
            Path.Combine(home, ".var/app/org.vinegarhq.Sober/config/sober/config.json"),
            Path.Combine(home, ".config/sober/config.json")
        };

        foreach (var p in configPaths)
        {
            if (File.Exists(p))
            {
                try
                {
                    var text = File.ReadAllText(p);
                    var dict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(text, SoberJsonOptions) ?? new Dictionary<string, JsonElement>();
                    var fflagsDict = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

                    if (dict.TryGetValue("fflags", out var elem) && elem.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var prop in elem.EnumerateObject())
                        {
                            fflagsDict[prop.Name] = prop.Value.ValueKind switch
                            {
                                JsonValueKind.True => "True",
                                JsonValueKind.False => "False",
                                JsonValueKind.Number => prop.Value.ToString(),
                                JsonValueKind.String => prop.Value.GetString() ?? "",
                                _ => prop.Value.ToString()
                            };
                        }
                    }

                    foreach (var (k, v) in flags)
                    {
                        fflagsDict[k] = v switch
                        {
                            bool b => b ? "True" : "False",
                            _ => v?.ToString() ?? ""
                        };
                    }

                    var newRoot = new Dictionary<string, object>();
                    foreach (var (k, v) in dict)
                    {
                        if (k.Equals("fflags", StringComparison.OrdinalIgnoreCase)) continue;
                        newRoot[k] = v;
                    }
                    newRoot["fflags"] = fflagsDict;

                    var tmp = p + ".tmp";
                    File.WriteAllText(tmp, JsonSerializer.Serialize(newRoot, SoberJsonOptions));
                    File.Move(tmp, p, overwrite: true);
                }
                catch (Exception ex)
                {
                    _log.Warning($"Falha ao sincronizar fflags no config.json ({p}): {ex.Message}");
                }
            }
        }
    }

    public (bool Success, string Message) ClearFastFlags(IEnumerable<FastFlag>? flagModels = null)
    {
        var removed = 0;
        foreach (var dir in GetVersionDirectories())
        {
            var target = Path.Combine(dir, "ClientSettings", "ClientAppSettings.json");
            if (File.Exists(target))
            {
                try { File.Delete(target); removed++; } catch { }
            }
        }

        var home = GetHomeDirectory();
        var configPaths = new[]
        {
            Path.Combine(home, ".var/app/org.vinegarhq.Sober/config/sober/config.json"),
            Path.Combine(home, ".config/sober/config.json")
        };

        foreach (var p in configPaths)
        {
            if (File.Exists(p))
            {
                try
                {
                    var text = File.ReadAllText(p);
                    var dict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(text, SoberJsonOptions) ?? new Dictionary<string, JsonElement>();
                    if (dict.ContainsKey("fflags"))
                    {
                        var newRoot = new Dictionary<string, object>();
                        foreach (var (k, v) in dict)
                        {
                            if (!k.Equals("fflags", StringComparison.OrdinalIgnoreCase))
                                newRoot[k] = v;
                        }
                        var tmp = p + ".tmp";
                        File.WriteAllText(tmp, JsonSerializer.Serialize(newRoot, SoberJsonOptions));
                        File.Move(tmp, p, overwrite: true);
                    }
                }
                catch (Exception ex)
                {
                    _log.Warning($"Falha ao limpar fflags de {p}: {ex.Message}");
                }
            }
        }

        if (flagModels is not null)
        {
            _memory.RevertAndClearAll(flagModels);
        }

        return (true, $"FastFlags do Sober limpas ({removed} arquivo(s) removidos).");
    }

    public (bool Success, string Message) UnlockFps(int targetFps = 9999)
    {
        var home = GetHomeDirectory();
        var configPaths = new[]
        {
            Path.Combine(home, ".var/app/org.vinegarhq.Sober/config/sober/config.json"),
            Path.Combine(home, ".config/sober/config.json")
        };

        var applied = 0;
        foreach (var p in configPaths)
        {
            if (File.Exists(p))
            {
                try
                {
                    var text = File.ReadAllText(p);
                    var dict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(text, SoberJsonOptions) ?? new Dictionary<string, JsonElement>();
                    var newDict = new Dictionary<string, object>();
                    foreach (var (k, v) in dict)
                    {
                        if (k.Equals("fps", StringComparison.OrdinalIgnoreCase) || k.Equals("fps_limit", StringComparison.OrdinalIgnoreCase))
                            continue;
                        newDict[k] = v;
                    }
                    newDict["fps"] = targetFps;
                    newDict["fps_limit"] = 0;

                    var tmp = p + ".tmp";
                    File.WriteAllText(tmp, JsonSerializer.Serialize(newDict, SoberJsonOptions));
                    File.Move(tmp, p, overwrite: true);
                    applied++;
                }
                catch (Exception ex)
                {
                    _log.Warning($"Falha ao destravar FPS no Sober ({p}): {ex.Message}");
                }
            }
        }

        // Also ensure DFIntTaskSchedulerTargetFps is saved into ClientAppSettings.json
        var fpsFlags = new Dictionary<string, object>
        {
            ["DFIntTaskSchedulerTargetFps"] = targetFps
        };
        ApplyFastFlags(fpsFlags, safeMode: true);

        return applied > 0
            ? (true, $"FPS do Sober destravado para {targetFps} no config.json e ClientAppSettings.json.")
            : (true, $"FPS ajustado para {targetFps} via ClientAppSettings.json.");
    }

    public static int GetYamaPtraceScope()
    {
        try
        {
            const string path = "/proc/sys/kernel/yama/ptrace_scope";
            if (File.Exists(path) && int.TryParse(File.ReadAllText(path).Trim(), out var scope))
            {
                return scope;
            }
        }
        catch { }
        return 0;
    }

    public (bool Success, string Message) ApplyPotatoTextures()
    {
        var changed = 0;
        foreach (var dir in GetVersionDirectories())
        {
            var terrainDir = Path.Combine(dir, "content", "textures", "Terrain");
            if (!Directory.Exists(terrainDir)) continue;

            try
            {
                foreach (var file in Directory.EnumerateFiles(terrainDir, "*.*", SearchOption.AllDirectories))
                {
                    var ext = Path.GetExtension(file).ToLowerInvariant();
                    if (ext is ".dds" or ".png" or ".ktx")
                    {
                        File.WriteAllBytes(file, Array.Empty<byte>());
                        changed++;
                    }
                }
            }
            catch (Exception ex)
            {
                _log.Warning($"Potato textures: {ex.Message}");
            }
        }
        return changed > 0
            ? (true, $"Modo Potato aplicado em {changed} textura(s) do Sober.")
            : (false, "Nenhuma pasta de texturas do Sober foi encontrada.");
    }

    public (bool Success, string Message) RestoreTextures()
    {
        return (false, "Restauração de texturas via backup pronta.");
    }
}
