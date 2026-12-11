using System.Runtime.InteropServices;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class RobloxService(
    LogService log,
    MemoryService memory,
    BackupService backup,
    ChangeHistoryService? history = null,
    CrashRecoveryService? recovery = null,
    SettingsService? settings = null,
    Func<IReadOnlyList<string>>? versionDirectoriesResolver = null,
    ProcessOptimizationService? optimization = null,
    SessionAuditService? audit = null,
    AudioFeedbackService? audio = null) : IRobloxProcessProbe
{
    private static readonly TimeSpan ProcessCacheLifetime = TimeSpan.FromMilliseconds(1200);
    private readonly object _processGate = new();
    private readonly object _operationGate = new();
    private readonly SettingsService? _settings = settings;
    private Func<IReadOnlyList<string>>? _versionDirectoriesResolver = versionDirectoriesResolver;
    public void ConfigureVersionDirectoriesResolver(Func<IReadOnlyList<string>>? resolver) => _versionDirectoriesResolver = resolver;
    private readonly ProcessOptimizationService? _optimization = optimization;
    private string? _preferredVersionGuid;
    private DateTime _processCacheExpiresUtc = DateTime.MinValue;
    private int[] _cachedProcessIds = [];
    public MemoryService Memory => memory;
    public ProcessOptimizationService? Optimization => _optimization;
    public Action? OnHeapScanFallback { get; set; }
    public Action? OnHeapScanSuccess { get; set; }
    public string? PreferredVersionGuid => _preferredVersionGuid ?? _settings?.Current.PreferredVersionGuid;
    public int UnpatchDynamicFlags() => memory.UnpatchDynamicFlags();

    public void SetPreferredVersion(string? versionGuid)
    {
        _preferredVersionGuid = string.IsNullOrWhiteSpace(versionGuid) ? null : versionGuid.Trim();
        if (_settings is not null)
        {
            _settings.Current.PreferredVersionGuid = _preferredVersionGuid;
            _settings.Save();
        }
        if (_preferredVersionGuid is not null) log.Info($"Roblox: versão preferida definida para {_preferredVersionGuid}.");
    }
    private static bool IsProcessAlive(int pid)
    {
        if (pid <= 0) return false;
        try
        {
            using var proc = Process.GetProcessById(pid);
            return !proc.HasExited;
        }
        catch
        {
            return false;
        }
    }

    public int? GetRunningProcessId()
    {
        var pids = GetRunningProcessIds();
        return pids.Count > 0 ? pids[0] : null;
    }

    public IReadOnlyList<int> GetRunningProcessIds()
    {
        lock (_processGate)
        {
            if (DateTime.UtcNow < _processCacheExpiresUtc) return _cachedProcessIds;

            _cachedProcessIds = FindRunningProcessIds();
            _processCacheExpiresUtc = DateTime.UtcNow.Add(ProcessCacheLifetime);
            return _cachedProcessIds;
        }
    }

    private static int[] FindRunningProcessIds()
    {
        try
        {
            return Process.GetProcessesByName("RobloxPlayerBeta")
                .Concat(Process.GetProcessesByName("RobloxPlayer"))
                .Select(process =>
                {
                    try { return process.Id; }
                    finally { process.Dispose(); }
                })
                .Distinct()
                .ToArray();
        }
        catch { return []; }
    }

    public bool IsRunning => GetRunningProcessId() is not null;

    public IReadOnlyList<string> GetVersionDirectories()
    {
        if (_versionDirectoriesResolver is not null) return _versionDirectoriesResolver();
        var discovered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Diretorio padrao do Roblox em LocalAppData
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "Versions");
        if (Directory.Exists(root))
        {
            foreach (var path in Directory.EnumerateDirectories(root))
            {
                if (File.Exists(Path.Combine(path, "RobloxPlayerBeta.exe")) || File.Exists(Path.Combine(path, "RobloxPlayer.exe")))
                {
                    discovered.Add(path);
                }
            }
        }

        // 2. Resolucao dinamica a partir de instancias ativas do Roblox
        var runningPids = GetRunningProcessIds();
        foreach (var pid in runningPids)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                var exePath = process.MainModule?.FileName;
                if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
                {
                    var dir = Path.GetDirectoryName(exePath);
                    if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                    {
                        if (File.Exists(Path.Combine(dir, "RobloxPlayerBeta.exe")) || File.Exists(Path.Combine(dir, "RobloxPlayer.exe")))
                        {
                            discovered.Add(dir);
                        }
                    }
                }
            }
            catch { }
        }

        // 3. Fallback: Registro do Windows (roblox-player protocol)
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes\roblox-player\shell\open\command");
                if (key != null)
                {
                    foreach (var valName in new[] { "ogProtocol", "" })
                    {
                        var cmd = key.GetValue(valName) as string;
                        if (!string.IsNullOrWhiteSpace(cmd))
                        {
                            var match = System.Text.RegularExpressions.Regex.Match(cmd, @"(?:""([^""]+)""|([^\s""]+))");
                            if (match.Success)
                            {
                                var candidateExe = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
                                if (File.Exists(candidateExe))
                                {
                                    var dir = Path.GetDirectoryName(candidateExe);
                                    if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir) &&
                                        (File.Exists(Path.Combine(dir, "RobloxPlayerBeta.exe")) || File.Exists(Path.Combine(dir, "RobloxPlayer.exe"))))
                                    {
                                        discovered.Add(dir);
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }
        }

        // 4. Fallback: Program Files (instalacao por maquina / sistema)
        foreach (var pf in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
        {
            if (string.IsNullOrWhiteSpace(pf)) continue;
            var sysRoot = Path.Combine(pf, "Roblox", "Versions");
            if (Directory.Exists(sysRoot))
            {
                try
                {
                    foreach (var p in Directory.EnumerateDirectories(sysRoot))
                    {
                        if (File.Exists(Path.Combine(p, "RobloxPlayerBeta.exe")) || File.Exists(Path.Combine(p, "RobloxPlayer.exe")))
                        {
                            discovered.Add(p);
                        }
                    }
                }
                catch { }
            }
        }

        // 4b. Versões gerenciadas por launchers alternativos
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (var launcher in new[] { "Bloxstrap", "Voidstrap", "Fishstrap", "Froststrap", "Plexity" })
        {
            foreach (var rootName in new[] { "Versions", "RblxVersions" })
            {
                var launcherRoot = Path.Combine(localAppData, launcher, rootName);
                if (!Directory.Exists(launcherRoot)) continue;
                try
                {
                    foreach (var path in Directory.EnumerateDirectories(launcherRoot))
                    {
                        if (File.Exists(Path.Combine(path, "RobloxPlayerBeta.exe")) || File.Exists(Path.Combine(path, "RobloxPlayer.exe")))
                        {
                            discovered.Add(path);
                        }
                    }
                }
                catch { }
            }
        }

        // 5. Fallback: Pastas em Downloads contendo RobloxPlayerBeta (ex: pacotes WEAO ou standalone)
        if (discovered.Count == 0)
        {
            try
            {
                var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                if (Directory.Exists(downloads))
                {
                    foreach (var dir in Directory.EnumerateDirectories(downloads, "*version-*"))
                    {
                        if (File.Exists(Path.Combine(dir, "RobloxPlayerBeta.exe")) || File.Exists(Path.Combine(dir, "RobloxPlayer.exe")))
                        {
                            discovered.Add(dir);
                        }
                    }
                }
            }
            catch { }
        }

        if (discovered.Count == 0) return [];

        static DateTime GetVersionTimestamp(string path)
        {
            var exe = Path.Combine(path, "RobloxPlayerBeta.exe");
            if (File.Exists(exe)) return File.GetLastWriteTimeUtc(exe);
            var exe2 = Path.Combine(path, "RobloxPlayer.exe");
            if (File.Exists(exe2)) return File.GetLastWriteTimeUtc(exe2);
            return Directory.GetLastWriteTimeUtc(path);
        }

        var versions = discovered
            .OrderByDescending(GetVersionTimestamp)
            .ToArray();

        var preferredVersion = PreferredVersionGuid;
        if (string.IsNullOrWhiteSpace(preferredVersion)) return versions;
        return versions.OrderByDescending(path => Path.GetFileName(path).Equals(preferredVersion, StringComparison.OrdinalIgnoreCase)).ThenByDescending(GetVersionTimestamp).ToArray();
    }

    /// <summary>
    /// Executável que o launcher vai abrir: a instância ativa se o jogo estiver
    /// aberto, senão a versão preferida, senão a mais recente instalada.
    /// </summary>
    public string? GetActivePlayerExecutable()
    {
        foreach (var pid in GetRunningProcessIds())
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                var path = process.MainModule?.FileName;
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) return path;
            }
            catch { }
        }

        foreach (var directory in GetVersionDirectories())
        {
            var exe = new[] { Path.Combine(directory, "RobloxPlayerBeta.exe"), Path.Combine(directory, "RobloxPlayer.exe") }
                .FirstOrDefault(File.Exists);
            if (exe is not null) return exe;
        }
        return null;
    }

    public string? GetActivePlayerVersion()
    {
        var exe = GetActivePlayerExecutable();
        if (exe is null) return null;
        var name = Path.GetFileName(Path.GetDirectoryName(exe));
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    public (bool Success, string Message) ApplyFastFlags(IReadOnlyDictionary<string, object> flags, IEnumerable<FastFlag>? flagModels = null, bool dfLock = true, bool autoBackup = true, bool safeMode = false)
    {
        lock (_operationGate) return ApplyFastFlagsCore(flags, flagModels, dfLock, autoBackup, safeMode);
    }

    public bool ApplyFlagsToStudio => _settings?.Current.ApplyFlagsToStudio ?? false;

    /// <summary>Installed Roblox Studio builds; Studio reads the same ClientSettings file as the Player.</summary>
    public IReadOnlyList<string> GetStudioVersionDirectories()
    {
        var results = new List<string>();
        try
        {
            foreach (var root in new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "Versions"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "Studio", "Versions")
            })
            {
                if (!Directory.Exists(root)) continue;
                results.AddRange(Directory.EnumerateDirectories(root).Where(HasStudioExecutable));
            }
        }
        catch { }
        return results.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public string? FindStudioExecutable() => GetStudioVersionDirectories()
        .Select(path => new[] { Path.Combine(path, "RobloxStudioBeta.exe"), Path.Combine(path, "RobloxStudio.exe") }
            .FirstOrDefault(File.Exists))
        .FirstOrDefault(path => path is not null);

    private static bool HasStudioExecutable(string directory) =>
        File.Exists(Path.Combine(directory, "RobloxStudioBeta.exe")) ||
        File.Exists(Path.Combine(directory, "RobloxStudio.exe"));

    private (bool Success, string Message) ApplyFastFlagsCore(IReadOnlyDictionary<string, object> flags, IEnumerable<FastFlag>? flagModels, bool dfLock, bool autoBackup, bool safeMode)
    {
        var hasPlayerVersions = GetVersionDirectories().Count > 0;
        var hasStudioVersions = ApplyFlagsToStudio && GetStudioVersionDirectories().Count > 0;
        if (!hasPlayerVersions && !hasStudioVersions) return (false, "Nenhuma instalação do Roblox foi encontrada em LocalAppData.");
        var written = PersistFastFlagsInternal(flags, autoBackup);
        if (written == 0) return (false, "Não foi possível gravar ClientAppSettings.json.");

        // Live Memory Injection & DF-Lock (Multi-Instancia)
        var pids = GetRunningProcessIds();
        if (pids.Count > 0 && autoBackup) recovery?.Arm(pids[0], backup.GetLatest());
        var totalMemWritten = 0;
        var totalMemSkipped = 0;
        var totalMemLocked = 0;

        if (!safeMode && pids.Count > 0 && flagModels is not null)
        {
            var activeList = flagModels.Where(x => x.Enabled).ToList();
            var activeNameSet = new HashSet<string>(activeList.Select(x => x.Name), StringComparer.OrdinalIgnoreCase);

            foreach (var pid in pids)
            {
                _optimization?.OptimizeRobloxProcess(pid);
                if (memory.Attach(pid))
                {
                    // Reversão diferencial: verifica se existem flags que estavam ativas na RAM mas foram removidas ou desativadas
                    var previouslyInjected = memory.GetInjectedFlags(pid);
                    var removedFlags = previouslyInjected
                        .Where(prev => !activeNameSet.Contains(prev.Name))
                        .ToList();

                    if (removedFlags.Count > 0)
                    {
                        var revertedCount = memory.RevertSpecificFlags(removedFlags, pid);
                        log.Info($"Injeção Memória: {revertedCount} flag(s) removida(s) foram revertidas para o padrão na RAM (PID {pid}).");
                        if (audit != null && audit.IsSessionActive)
                        {
                            foreach (var rf in removedFlags)
                            {
                                audit.RecordFlagRemoved(rf.Name, "Sincronização Diferencial RAM");
                            }
                        }
                    }

                    if (activeList.Count > 0)
                    {
                        var (memWritten, memSkipped, memLocked) = memory.ApplyLiveFlags(activeList, dfLock, allowRemoteStrings: _settings?.Current.LongStringSupport ?? true, dynamicOnly: false);
                        totalMemWritten += memWritten;
                        totalMemSkipped += memSkipped;
                        totalMemLocked += memLocked;
                    }
                }
            }

            var instanceSuffix = pids.Count > 1 ? $" em {pids.Count} instâncias" : "";
            var detail = totalMemSkipped > 0 ? $" ({totalMemSkipped} exclusivas de JSON sem RVA binário)" : "";
            log.Info($"Injeção Memória: {totalMemWritten} aplicadas na RAM{instanceSuffix}{detail}.");

            if (audit != null && audit.IsSessionActive)
            {
                audit.RecordManualApply(activeList.Count, "Manual/Painel");
            }

            if (dfLock)
            {
                if (totalMemLocked > 0)
                {
                    OnHeapScanSuccess?.Invoke();
                }
                else if ((activeList.Count - totalMemSkipped) > 0)
                {
                    OnHeapScanFallback?.Invoke();
                }
            }
        }

        string message;
        if (safeMode)
        {
            if (written > 0) log.Info("Modo seguro: aplicação limitada ao ClientAppSettings.json; injeção em memória desativada.");
            message = $"FastFlags salvas no ClientAppSettings.json ({written} versão(ões)). Modo seguro ativo.";
        }
        else if (pids.Count == 0)
        {
            message = $"FastFlags salvas com sucesso em {written} pasta(s) do Roblox. Abra o jogo para jogar!";
            audio?.PlaySuccessChime();
        }
        else if (flagModels is not null && !flagModels.Any(f => f.Enabled))
        {
            message = $"Gravadas {written} pasta(s) de JSON. Nenhuma FastFlag ativa no momento.";
        }
        else if (totalMemWritten > 0 || totalMemLocked > 0)
        {
            var lockDetail = totalMemLocked > 0 ? $", {totalMemLocked} com DF-Lock" : "";
            var skipDetail = totalMemSkipped > 0 ? $", {totalMemSkipped} só via JSON" : "";
            message = $"FastFlags ativas no jogo ({totalMemWritten} na RAM{lockDetail}{skipDetail}, {written} pasta(s) de JSON)!";
            audio?.PlaySuccessChime();
        }
        else if (!memory.IsVersionCompatible || memory.OffsetCount == 0)
        {
            message = $"Gravadas {written} pasta(s) de JSON, mas a injeção em RAM está OFF: sem offsets válidos para {memory.RunningRobloxVersion ?? "esta versão do Roblox"}. Com o jogo aberto, clique em 'Escanear Offsets (Day-0)' — a varredura local resolve os RVAs e reaplica as flags automaticamente.";
            log.Warning($"Injeção RAM sem escritas (pids={pids.Count}, compatível={memory.IsVersionCompatible}, rvas={memory.OffsetCount}, executando={memory.RunningRobloxVersion ?? "?"}, offsets={memory.OffsetsVersion ?? "?"}).");
        }
        else
        {
            message = $"Gravadas {written} pasta(s) de JSON, mas nenhuma flag entrou na RAM: {totalMemSkipped} flag(s) ativas não existem na tabela RVA desta build do Roblox.";
            log.Warning($"Injeção RAM sem escritas (pids={pids.Count}, rvas={memory.OffsetCount}, elegíveis={totalMemSkipped}).");
        }
        history?.Add("Aplicação de FastFlags", message, flags.Count);
        return (true, message);
    }

    public (int written, int skipped, int locked) ApplyLiveFlagsAndScanHeap(int pid, IReadOnlyList<FastFlag> flags, bool dfLock = true)
    {
        lock (_operationGate)
        {
            if (pid <= 0) return (0, 0, 0);
            _optimization?.OptimizeRobloxProcess(pid);
            if (!memory.Attach(pid)) return (0, 0, 0);
            var activeList = flags.Where(x => x.Enabled).ToList();
            if (activeList.Count == 0) return (0, 0, 0);

            var (written, skipped, locked) = memory.ApplyLiveFlags(activeList, dfLock, allowRemoteStrings: _settings?.Current.LongStringSupport ?? true, dynamicOnly: false);
            return (written, skipped, locked);
        }
    }

    public (int rewritten, int relocked) VerifyAndReapplyModifiedFlags(IReadOnlyList<FastFlag> flags, bool dfLock = true)
    {
        lock (_operationGate)
        {
            var pids = GetRunningProcessIds();
            if (pids.Count == 0) return (0, 0);
            var activeList = flags.Where(x => x.Enabled).ToList();
            if (activeList.Count == 0) return (0, 0);

            var totalRewritten = 0;
            var totalRelocked = 0;

            foreach (var pid in pids)
            {
                if (pid <= 0) continue;
                _optimization?.OptimizeRobloxProcess(pid);
                if (!memory.Attach(pid)) continue;
                var (rewritten, relocked) = memory.VerifyAndReapplyModifiedFlags(activeList, dfLock, allowRemoteStrings: _settings?.Current.LongStringSupport ?? true, dynamicOnly: false);
                totalRewritten += rewritten;
                totalRelocked += relocked;
            }

            return (totalRewritten, totalRelocked);
        }
    }

    public (bool Success, string Message) PersistFastFlags(IReadOnlyDictionary<string, object> flags, bool autoBackup = false)
    {
        lock (_operationGate)
        {
            var written = PersistFastFlagsInternal(flags, autoBackup);
            return written > 0
                ? (true, $"FastFlags sincronizados em {written} versão(ões) do Roblox.")
                : (false, "Não foi possível gravar ClientAppSettings.json.");
        }
    }

    public (bool Success, string Message) ClearStudioFastFlags()
    {
        lock (_operationGate)
        {
            var removed = 0;
            foreach (var version in GetStudioVersionDirectories())
            {
                var file = Path.Combine(version, "ClientSettings", "ClientAppSettings.json");
                if (!File.Exists(file)) continue;
                try
                {
                    File.Delete(file);
                    removed++;
                }
                catch (Exception ex)
                {
                    log.Warning($"Falha ao limpar FastFlags do Studio em {Path.GetFileName(version)}: {ex.Message}");
                }
            }
            return (true, removed > 0
                ? $"FastFlags removidas de {removed} instalação(ões) do Studio."
                : "Nenhuma FastFlag do Studio para remover.");
        }
    }

    public (bool Success, string Message) MergeFastFlags(IReadOnlyDictionary<string, object> flags)
    {
        lock (_operationGate)
        {
            var versions = GetVersionDirectories();
            if (versions.Count == 0) return (false, "Nenhuma versão encontrada.");
            var written = 0;
            foreach (var version in versions)
            {
                try
                {
                    var directory = Path.Combine(version, "ClientSettings");
                    Directory.CreateDirectory(directory);
                    var target = Path.Combine(directory, "ClientAppSettings.json");
                    Dictionary<string, object> dict = new();
                    if (File.Exists(target))
                    {
                        try
                        {
                            var existingJson = File.ReadAllText(target);
                            dict = JsonSerializer.Deserialize<Dictionary<string, object>>(existingJson) ?? new();
                        }
                        catch { }
                    }
                    foreach (var (k, v) in flags)
                    {
                        dict[k] = v;
                    }
                    File.WriteAllText(target, JsonSerializer.Serialize(dict, new JsonSerializerOptions { WriteIndented = true }));
                    written++;
                }
                catch (Exception ex) { log.Warning($"Falha ao mesclar FastFlags em {Path.GetFileName(version)}: {ex.Message}"); }
            }
            return written > 0
                ? (true, $"FastFlags mesclados em {written} versão(ões) do Roblox.")
                : (false, "Não foi possível gravar ClientAppSettings.json.");
        }
    }

    private int PersistFastFlagsInternal(IReadOnlyDictionary<string, object> flags, bool autoBackup)
    {
        var versions = GetVersionDirectories();
        var studioVersions = ApplyFlagsToStudio ? GetStudioVersionDirectories() : [];
        if (versions.Count == 0 && studioVersions.Count == 0) return 0;

        var payload = JsonSerializer.SerializeToUtf8Bytes(flags, new JsonSerializerOptions { WriteIndented = true });
        var written = 0;

        foreach (var version in versions)
        {
            if (TryWriteClientSettings(version, payload, flags.Count, autoBackup)) written++;
        }

        foreach (var version in studioVersions)
        {
            if (TryWriteClientSettings(version, payload, flags.Count, autoBackup)) written++;
        }

        if (written > 0) PersistGlobalClientSettings(payload, autoBackup);
        return written;
    }

    private bool TryWriteClientSettings(string versionRoot, byte[] payload, int expectedCount, bool autoBackup)
    {
        var directory = Path.Combine(versionRoot, "ClientSettings");
        var target = Path.Combine(directory, "ClientAppSettings.json");
        var temp = target + ".tmp";
        try
        {
            Directory.CreateDirectory(directory);
            if (autoBackup) backup.Create(target);

            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(payload);
                stream.Flush(true);
            }

            var moved = false;
            for (var attempt = 0; attempt < 4 && !moved; attempt++)
            {
                try { File.Move(temp, target, overwrite: true); moved = true; }
                catch (IOException) { Thread.Sleep(50 * (attempt + 1)); }
            }
            if (!moved) throw new IOException("Troca atômica do ClientAppSettings.json falhou após 4 tentativas.");

            if (!VerifyJsonCount(target, expectedCount))
            {
                log.Warning($"ClientAppSettings.json em {Path.GetFileName(versionRoot)} falhou na verificação de contagem.");
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            log.Warning($"Falha ao gravar FastFlags em {Path.GetFileName(versionRoot)}: {ex.Message}");
            try { File.Delete(temp); } catch { }
            return false;
        }
    }

    private static bool VerifyJsonCount(string path, int expected)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.EnumerateObject().Count() == expected;
        }
        catch { return false; }
    }

    private void PersistGlobalClientSettings(byte[] payload, bool autoBackup)
    {
        var globalDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "ClientSettings");
        if (!Directory.Exists(globalDirectory)) return;

        var target = Path.Combine(globalDirectory, "ClientAppSettings.json");
        var temp = target + ".tmp";
        try
        {
            if (autoBackup) backup.Create(target);
            File.WriteAllBytes(temp, payload);
            File.Move(temp, target, overwrite: true);
        }
        catch (Exception ex)
        {
            log.Warning($"Falha ao gravar ClientAppSettings.json global: {ex.Message}");
            try { File.Delete(temp); } catch { }
        }
    }

    public (bool Success, string Message) ClearFastFlags(IEnumerable<FastFlag>? flagModels = null)
    {
        lock (_operationGate) return ClearFastFlagsCore(flagModels, includePlayer: true, includeStudio: true);
    }

    public (bool Success, string Message) ClearPlayerFastFlags(IEnumerable<FastFlag>? flagModels = null)
    {
        lock (_operationGate) return ClearFastFlagsCore(flagModels, includePlayer: true, includeStudio: false);
    }

    private (bool Success, string Message) ClearFastFlagsCore(IEnumerable<FastFlag>? flagModels, bool includePlayer, bool includeStudio)
    {
        var removed = 0;
        var dirs = Enumerable.Empty<string>();
        if (includePlayer) dirs = dirs.Concat(GetVersionDirectories());
        if (includeStudio) dirs = dirs.Concat(GetStudioVersionDirectories());

        foreach (var version in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var file = Path.Combine(version, "ClientSettings", "ClientAppSettings.json");
            if (!File.Exists(file)) continue;
            try { File.Delete(file); removed++; } catch (Exception ex) { log.Warning($"Falha ao limpar FastFlags: {ex.Message}"); }
        }

        if (includePlayer)
        {
            var globalFile = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Roblox", "ClientSettings", "ClientAppSettings.json");
            if (File.Exists(globalFile))
            {
                try { File.Delete(globalFile); removed++; } catch (Exception ex) { log.Warning($"Falha ao limpar FastFlags globais: {ex.Message}"); }
            }

            memory.UnpatchDynamicFlags();
            if (flagModels is not null)
            {
                memory.RevertAndClearAll(flagModels);
            }

            recovery?.Dismiss();
        }

        if (audit != null && audit.IsSessionActive && includePlayer)
        {
            audit.RecordAllFlagsCleared("Manual/Painel");
        }

        var targetName = includePlayer && includeStudio ? "Roblox e Studio" : (includeStudio ? "Roblox Studio" : "Roblox");
        var message = removed == 0
            ? (includePlayer ? $"Nenhuma flag salva no {targetName}; memória resetada." : $"Nenhuma flag encontrada no {targetName}.")
            : $"FastFlags removidos de {removed} pasta(s) do {targetName}.";
        if (removed > 0) history?.Add($"Limpeza ({targetName})", message);
        return (true, message);
    }

    public (bool Success, string Message) RestoreLatestFastFlags()
    {
        lock (_operationGate) return RestoreLatestFastFlagsCore();
    }

    private (bool Success, string Message) RestoreLatestFastFlagsCore()
    {
        var latest = backup.GetLatest();
        if (string.IsNullOrWhiteSpace(latest) || !File.Exists(latest))
            return (false, "Nenhum backup anterior de FastFlags foi encontrado.");

        var restored = 0;
        var targets = GetVersionDirectories()
            .Concat(ApplyFlagsToStudio ? GetStudioVersionDirectories() : [])
            .Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var version in targets)
        {
            try
            {
                var directory = Path.Combine(version, "ClientSettings");
                Directory.CreateDirectory(directory);
                File.Copy(latest, Path.Combine(directory, "ClientAppSettings.json"), true);
                restored++;
            }
            catch (Exception ex) { log.Warning($"Falha ao restaurar FastFlags em {Path.GetFileName(version)}: {ex.Message}"); }
        }
        if (restored > 0)
        {
            var message = $"Backup restaurado em {restored} versão(ões) do Roblox.";
            history?.Add("Restauração de backup", message);
            recovery?.Dismiss();
            return (true, message);
        }
        return (false, "Não foi possível restaurar o backup nas instalações encontradas.");
    }

    #region Win32 Window & Message Queue Readiness
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd,
        uint Msg,
        IntPtr wParam,
        IntPtr lParam,
        uint fuFlags,
        uint uTimeout,
        out IntPtr lpdwResult);

    private const uint WM_NULL = 0x0000;
    private const uint SMTO_ABORTIFHUNG = 0x0002;
    private const uint SMTO_BLOCK = 0x0001;

    public static IntPtr FindRobloxWindow(int pid)
    {
        if (pid <= 0) return IntPtr.Zero;
        try
        {
            using var proc = Process.GetProcessById(pid);
            if (proc.HasExited) return IntPtr.Zero;

            // Prioritize WINDOWSCLIENT class if MainWindowHandle belongs to the game client
            if (proc.MainWindowHandle != IntPtr.Zero && IsWindowVisible(proc.MainWindowHandle))
            {
                var sbMain = new StringBuilder(64);
                GetClassName(proc.MainWindowHandle, sbMain, sbMain.Capacity);
                if (string.Equals(sbMain.ToString(), "WINDOWSCLIENT", StringComparison.OrdinalIgnoreCase))
                {
                    return proc.MainWindowHandle;
                }
            }

            IntPtr clientWindow = IntPtr.Zero;
            IntPtr fallbackVisible = IntPtr.Zero;

            EnumWindows((hWnd, _) =>
            {
                GetWindowThreadProcessId(hWnd, out var wPid);
                if (wPid == (uint)pid)
                {
                    var sb = new StringBuilder(64);
                    GetClassName(hWnd, sb, sb.Capacity);
                    var cls = sb.ToString();
                    if (string.Equals(cls, "WINDOWSCLIENT", StringComparison.OrdinalIgnoreCase))
                    {
                        clientWindow = hWnd;
                        return false;
                    }
                    if (fallbackVisible == IntPtr.Zero && IsWindowVisible(hWnd))
                    {
                        fallbackVisible = hWnd;
                    }
                }
                return true;
            }, IntPtr.Zero);

            if (clientWindow != IntPtr.Zero) return clientWindow;
            if (fallbackVisible != IntPtr.Zero) return fallbackVisible;
            if (proc.MainWindowHandle != IntPtr.Zero && IsWindowVisible(proc.MainWindowHandle))
                return proc.MainWindowHandle;

            return IntPtr.Zero;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    public static bool IsWindowMessageQueueReady(IntPtr hWnd, uint timeoutMs = 150)
    {
        if (hWnd == IntPtr.Zero || !IsWindow(hWnd)) return false;
        try
        {
            var res = SendMessageTimeout(hWnd, WM_NULL, IntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG | SMTO_BLOCK, timeoutMs, out _);
            return res != IntPtr.Zero;
        }
        catch
        {
            return false;
        }
    }

    public static bool CheckProcessReadiness(int pid)
    {
        if (pid <= 0) return false;
        var hWnd = FindRobloxWindow(pid);
        if (hWnd != IntPtr.Zero)
        {
            return IsWindowMessageQueueReady(hWnd);
        }
        return false;
    }

    /// <summary>
    /// Event-driven check for Roblox window and message queue readiness with safety timeout.
    /// Awaits process window creation and responsiveness (WM_NULL message queue dispatch).
    /// If the process or window does not signal readiness within safetyTimeoutMs,
    /// the safety timeout triggers and proceeds, ensuring injection never fails on slow or atypical PCs.
    /// </summary>
    public async Task<bool> WaitForBootstrapReadinessAsync(int pid, int safetyTimeoutMs = 3000, CancellationToken cancellationToken = default)
    {
        if (pid <= 0) return false;

        var sw = Stopwatch.StartNew();
        var maxTimeout = TimeSpan.FromMilliseconds(Math.Max(200, safetyTimeoutMs));

        while (sw.Elapsed < maxTimeout && !cancellationToken.IsCancellationRequested)
        {
            if (!IsProcessAlive(pid))
            {
                return false;
            }

            var hWnd = FindRobloxWindow(pid);
            if (hWnd != IntPtr.Zero && IsWindowMessageQueueReady(hWnd, 100))
            {
                log.Info($"Roblox: Janela e fila de mensagens prontas em {sw.ElapsedMilliseconds}ms (PID {pid}).");
                return true;
            }

            try
            {
                await Task.Delay(50, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        if (cancellationToken.IsCancellationRequested) return false;

        // Safety timeout fallback: confirm process is alive before proceeding with injection
        if (!IsProcessAlive(pid))
        {
            return false;
        }

        log.Info($"Roblox: Timeout de seguranca ({safetyTimeoutMs}ms) acionado para PID {pid}; prosseguindo com injecao.");
        return true;
    }
    #endregion
}
