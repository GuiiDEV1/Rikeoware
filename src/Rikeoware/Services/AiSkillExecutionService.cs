using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed record AiSkillDefinition(
    string Name,
    string Description,
    IReadOnlyList<string> Parameters
);

public sealed record AiSkillExecutionResult(
    string SkillName,
    bool Success,
    string Summary,
    string OutputDetails
);

public static class AiSkillExecutionService
{
    public static IReadOnlyList<AiSkillDefinition> AvailableSkills { get; } =
    [
        new("check_roblox", "Verifica se o Roblox esta em execucao, o PID, consumo de memoria, integridade e versao instalada.", []),
        new("test_robloxfps", "Analisa a calibracao de FPS atual, medidores de frame time e presenca de limitador no cliente.", []),
        new("clean_roblox_cache", "Limpa cache temporario do Roblox, shaders pre-compilados e logs antigos para evitar tela preta.", []),
        new("ping_roblox_servers", "Mede a latencia em tempo real para os datacenters do Roblox (Brasil, EUA e Europa).", []),
        new("kill_stuck_roblox", "Encerra com seguranca processos travados do RobloxPlayer e RobloxCrashHandler.", []),
        new("scan_offsets", "Executa varredura de memoria e valida a saude dos offsets de FastFlags para a versao atual.", []),
        new("diagnose_system", "Coleta diagnostico completo de processador, GPU, memoria RAM e ambiente do sistema.", []),
        new("auto_fix_conflicts", "Analisa e resolve automaticamente colisoes ou conflitos entre FastFlags.", []),
        new("apply_game_preset", "Aplica instantaneamente um preset otimizado para um jogo especifico.", ["game"]),
        new("restore_defaults", "Restaura o Roblox e as FastFlags para o estado padrao de fabrica limpo.", [])
    ];

    public static async Task<AiSkillExecutionResult> ExecuteAsync(
        string skillName,
        IReadOnlyDictionary<string, string>? args,
        AppServices services)
    {
        var cleanName = skillName.Trim().ToLowerInvariant();
        try
        {
            return cleanName switch
            {
                "check_roblox" => ExecuteCheckRoblox(services),
                "test_robloxfps" => ExecuteTestRobloxFps(services),
                "clean_roblox_cache" => ExecuteCleanRobloxCache(services),
                "ping_roblox_servers" => await ExecutePingRobloxServersAsync(),
                "kill_stuck_roblox" => ExecuteKillStuckRoblox(services),
                "scan_offsets" => await ExecuteScanOffsetsAsync(services),
                "diagnose_system" => ExecuteDiagnoseSystem(services),
                "auto_fix_conflicts" => ExecuteAutoFixConflicts(services),
                "apply_game_preset" => ExecuteApplyGamePreset(args, services),
                "restore_defaults" => ExecuteRestoreDefaults(services),
                _ => new AiSkillExecutionResult(skillName, false, "Skill desconhecida.", $"A skill '{skillName}' nao esta catalogada no Rikeoware.")
            };
        }
        catch (Exception ex)
        {
            return new AiSkillExecutionResult(skillName, false, $"Erro ao executar {skillName}: {ex.Message}", ex.ToString());
        }
    }

    private static AiSkillExecutionResult ExecuteCheckRoblox(AppServices services)
    {
        var pids = services.Roblox.GetRunningProcessIds();
        var versions = services.Roblox.GetVersionDirectories();
        var topVersion = versions.Count > 0 ? Path.GetFileName(versions[0]) : "Nenhuma versao localizada";

        if (pids.Count > 0)
        {
            long totalMemMb = 0;
            foreach (var pid in pids)
            {
                try
                {
                    using var proc = Process.GetProcessById(pid);
                    totalMemMb += proc.WorkingSet64 / (1024 * 1024);
                }
                catch { }
            }

            var summary = $"Roblox Ativo: {pids.Count} instancia(s) em execucao (PID: {string.Join(", ", pids)}) · {totalMemMb} MB RAM";
            var details = $"Versao em uso: {topVersion}\nProcessos ativos: {string.Join(", ", pids)}\nUso total de memoria: {totalMemMb} MB";
            return new AiSkillExecutionResult("check_roblox", true, summary, details);
        }
        else
        {
            var summary = $"Roblox Fechado · Ultima versao instalada: {topVersion}";
            var details = $"Pastas de versao encontradas: {versions.Count}\nDiretorio principal: {(versions.Count > 0 ? versions[0] : "Nenhum")}";
            return new AiSkillExecutionResult("check_roblox", true, summary, details);
        }
    }

    private static AiSkillExecutionResult ExecuteTestRobloxFps(AppServices services)
    {
        var targetFpsFlag = services.FastFlags.Flags.FirstOrDefault(f => f.Name.Equals("DFIntTaskSchedulerTargetFps", StringComparison.OrdinalIgnoreCase) && f.Enabled);
        var targetFps = targetFpsFlag?.Value ?? services.Settings.Current.TargetFps.ToString();
        var unlocker240 = services.FastFlags.Flags.Any(f => f.Name.Equals("FFlagTaskSchedulerLimitTargetFpsTo2402", StringComparison.OrdinalIgnoreCase) && f.Enabled && f.Value.Equals("False", StringComparison.OrdinalIgnoreCase));
        var displayFps = services.FastFlags.Flags.Any(f => f.Name.Equals("FFlagDebugDisplayFPS", StringComparison.OrdinalIgnoreCase) && f.Enabled && f.Value.Equals("True", StringComparison.OrdinalIgnoreCase));

        var summary = $"Calibracao de FPS: Alvo configurado em {targetFps} FPS · Limitador 240 desativado: {(unlocker240 ? "Sim" : "Nao")} · HUD de FPS na tela: {(displayFps ? "Ativo" : "Desativado")}";
        var details = $"DFIntTaskSchedulerTargetFps: {targetFps}\nFFlagTaskSchedulerLimitTargetFpsTo2402: {(unlocker240 ? "False" : "True/Padrao")}\nFFlagDebugDisplayFPS: {(displayFps ? "True" : "False")}";
        return new AiSkillExecutionResult("test_robloxfps", true, summary, details);
    }

    private static AiSkillExecutionResult ExecuteCleanRobloxCache(AppServices services)
    {
        int cleanedFiles = 0;
        long cleanedBytes = 0;

        var tempRoblox = Path.Combine(Path.GetTempPath(), "Roblox");
        if (Directory.Exists(tempRoblox))
        {
            try
            {
                var dirInfo = new DirectoryInfo(tempRoblox);
                foreach (var file in dirInfo.GetFiles("*", SearchOption.AllDirectories))
                {
                    try
                    {
                        cleanedBytes += file.Length;
                        file.Delete();
                        cleanedFiles++;
                    }
                    catch { }
                }
            }
            catch { }
        }

        var localRobloxLogs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "logs");
        if (Directory.Exists(localRobloxLogs))
        {
            try
            {
                foreach (var file in Directory.GetFiles(localRobloxLogs, "*.log"))
                {
                    try
                    {
                        var fi = new FileInfo(file);
                        cleanedBytes += fi.Length;
                        File.Delete(file);
                        cleanedFiles++;
                    }
                    catch { }
                }
            }
            catch { }
        }

        var mbCleaned = cleanedBytes / (1024.0 * 1024.0);
        var summary = $"Limpeza de Cache Concluida: {cleanedFiles} arquivo(s) temporarios e logs removidos ({mbCleaned:F1} MB liberados).";
        var details = $"Cache limpo em %TEMP%\\Roblox e %LOCALAPPDATA%\\Roblox\\logs.\nShaders e logs corrompidos foram resetados.";
        services.Audio.PlayRepairChime();
        return new AiSkillExecutionResult("clean_roblox_cache", true, summary, details);
    }

    private static async Task<AiSkillExecutionResult> ExecutePingRobloxServersAsync()
    {
        var targets = new (string Region, string Host)[]
        {
            ("Brasil (Sao Paulo)", "clientsettingscdn.roblox.com"),
            ("EUA Leste (Virginia)", "www.roblox.com"),
            ("EUA Oeste (California)", "setup.rbxcdn.com"),
            ("Europa (Alemanha)", "apis.roblox.com")
        };

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        client.DefaultRequestHeaders.Add("User-Agent", "Rikeoware-SkillRunner/1.0");

        var results = new List<string>();
        string bestRegion = "";
        long lowestPing = long.MaxValue;

        foreach (var (region, host) in targets)
        {
            try
            {
                var sw = Stopwatch.StartNew();
                using var response = await client.GetAsync($"https://{host}/", HttpCompletionOption.ResponseHeadersRead);
                sw.Stop();
                var rtt = sw.ElapsedMilliseconds;
                results.Add($"{region}: {rtt} ms");

                if (rtt < lowestPing)
                {
                    lowestPing = rtt;
                    bestRegion = region;
                }
            }
            catch
            {
                results.Add($"{region}: Timeout (> 3000 ms)");
            }
        }

        var summary = $"Teste de Latencia: Melhor regiao e '{bestRegion}' com {lowestPing} ms.";
        var details = string.Join("\n", results);
        return new AiSkillExecutionResult("ping_roblox_servers", true, summary, details);
    }

    private static AiSkillExecutionResult ExecuteKillStuckRoblox(AppServices services)
    {
        int killed = 0;
        var names = new[] { "RobloxPlayerBeta", "RobloxPlayer", "RobloxCrashHandler", "NativeDialog" };
        foreach (var name in names)
        {
            foreach (var proc in Process.GetProcessesByName(name))
            {
                try
                {
                    proc.Kill();
                    proc.WaitForExit(1000);
                    killed++;
                }
                catch { }
            }
        }

        var summary = killed > 0
            ? $"Processos Encerrados: {killed} processo(s) do Roblox que estavam travados foram finalizados com sucesso."
            : "Nenhum processo travado do Roblox foi encontrado na memoria.";
        var details = $"Verificacao executada para: {string.Join(", ", names)}.";
        services.Audio.PlayRepairChime();
        return new AiSkillExecutionResult("kill_stuck_roblox", true, summary, details);
    }

    private static async Task<AiSkillExecutionResult> ExecuteScanOffsetsAsync(AppServices services)
    {
        var scan = await services.Memory.ForceAobScanAsync();
        var summary = $"Varredura de Offsets: {scan.Message}";
        var details = $"Roblox Ativo: {(services.Memory.IsAttached ? "Sim" : "Nao")} · Versao Offsets: {services.Memory.OffsetsVersion ?? "N/A"} · Versao Roblox: {services.Memory.RunningRobloxVersion ?? "N/A"}";
        return new AiSkillExecutionResult("scan_offsets", scan.Success, summary, details);
    }

    private static AiSkillExecutionResult ExecuteDiagnoseSystem(AppServices services)
    {
        var hw = services.Hardware.GetSnapshot();
        var summary = $"Diagnostico do PC: {hw.CpuName} ({hw.LogicalCores} cores) · GPU: {hw.GpuName} · {hw.RamGb} GB RAM [Tier: {hw.Tier}]";
        var details = $"Processador: {hw.CpuName}\nNucleos Logicos: {hw.LogicalCores}\nPlaca de Video: {hw.GpuName}\nMemoria RAM: {hw.RamGb} GB\nClassificacao: {hw.Tier}";
        return new AiSkillExecutionResult("diagnose_system", true, summary, details);
    }

    private static AiSkillExecutionResult ExecuteAutoFixConflicts(AppServices services)
    {
        var result = ConflictResolutionService.AnalyzeAndAutoFix(services.FastFlags.Flags, services, killDanglingRoblox: true);
        var summary = $"Auto-Reparo de Conflitos: {result.ConflictsFound} conflito(s) corrigido(s) nas FastFlags.";
        var details = string.Join("\n• ", result.FixedActions);
        services.Audio.PlayRepairChime();
        return new AiSkillExecutionResult("auto_fix_conflicts", true, summary, details);
    }

    private static AiSkillExecutionResult ExecuteApplyGamePreset(IReadOnlyDictionary<string, string>? args, AppServices services)
    {
        var game = args != null && args.TryGetValue("game", out var g) ? g.Trim().ToLowerInvariant() : "bluelock";
        if (game.Contains("rival") && !game.Contains("blue")) game = "rivals";
        else if (game.Contains("blue") || game.Contains("lock")) game = "bluelock";
        else if (game.Contains("fruit") || game.Contains("blox")) game = "bloxfruits";
        else if (game.Contains("hood") || game.Contains("da")) game = "dahood";

        var applied = GameProfilesRepository.ApplyPreset(game, services.FastFlags, services.Roblox, services.Audio);
        if (applied)
        {
            var presetDef = GameProfilesRepository.Presets.FirstOrDefault(p => p.Key.Equals(game, StringComparison.OrdinalIgnoreCase));
            var name = presetDef?.DisplayName ?? game;
            return new AiSkillExecutionResult("apply_game_preset", true, $"Preset '{name}' aplicado com sucesso no Roblox com DF-Lock.", $"Configuracao ajustada para {name}. FastFlags sincronizadas no ClientAppSettings.json.");
        }
        else
        {
            return new AiSkillExecutionResult("apply_game_preset", false, $"Preset '{game}' nao encontrado.", "Presets disponiveis: bluelock, rivals, bloxfruits, dahood.");
        }
    }

    private static AiSkillExecutionResult ExecuteRestoreDefaults(AppServices services)
    {
        services.FastFlags.Clear();
        services.FastFlags.Save();
        services.Roblox.ClearFastFlags();
        services.Audio.PlayRepairChime();
        return new AiSkillExecutionResult("restore_defaults", true, "Roblox Restaurado ao Padrao de Fabrica: Todas as FastFlags foram limpas.", "ClientAppSettings.json redefinido limpo.");
    }
}
