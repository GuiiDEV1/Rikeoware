using System;
using System.Collections.Generic;
using System.Linq;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed record ConflictRule(
    string PrimaryFlag,
    string ConflictingFlag,
    string RecommendedWinner,
    string Reason
);

public sealed record FastFlagAutoFixResult(
    int TotalFlagsAnalyzed,
    int ConflictsFound,
    IReadOnlyList<string> FixedActions,
    IReadOnlyList<string> Warnings,
    bool CleanedDanglingInstances
);

public static class ConflictResolutionService
{
    // Conjunto de regras de conflitos conhecidos que causam incompatibilidade ou anulação
    private static readonly List<ConflictRule> Rules =
    [
        // Conflito de Renderizador / Shaders
        new ConflictRule(
            "DFFlagDebugRenderForceTechnologyVoxel",
            "FFlagDebugForceFutureIsBrightPhase3",
            "DFFlagDebugRenderForceTechnologyVoxel",
            "Voxel Technology e Future Phase 3 são mutuamente exclusivos e quebram a iluminação se combinados."
        ),
        new ConflictRule(
            "FFlagDebugGraphicsPreferD3D11FL10",
            "FFlagDebugGraphicsPreferD3D11",
            "FFlagDebugGraphicsPreferD3D11",
            "Forçar Feature Level 10 anula a inicialização padrão do D3D11 em GPUs modernas."
        ),
        // Conflito de Textura e Mips
        new ConflictRule(
            "FIntDebugTextureManagerSkipMips",
            "DFIntTextureQualityOverride",
            "FIntDebugTextureManagerSkipMips",
            "TextureQualityOverride interfere com o SkipMips agressivo (texturas lisas)."
        ),
        // Conflito de Iluminação e Sombras
        new ConflictRule(
            "FFlagDisablePostFx",
            "FFlagRenderNoLowFrmBloom",
            "FFlagDisablePostFx",
            "Desativar PostFX já remove o Bloom. Manter ambos ativos cria verificação duplicada."
        ),
        // Conflito de Física / Humanoid
        new ConflictRule(
            "DFFlagSimSmoothedRunningController2",
            "DFIntRunningBaseOrientationP",
            "DFFlagSimSmoothedRunningController2",
            "RunningBaseOrientationP com valores extremos pode sobrescrever o controlador de corrida suave."
        )
    ];

    public static FastFlagAutoFixResult AnalyzeAndAutoFix(
        IList<FastFlag> flags,
        AppServices services,
        bool killDanglingRoblox = true)
    {
        var fixedActions = new List<string>();
        var warnings = new List<string>();
        var conflictsCount = 0;
        var killedRoblox = false;

        // 1. Matar instâncias zumbis do Roblox se solicitado
        if (killDanglingRoblox)
        {
            var pids = services.Roblox.GetRunningProcessIds();
            if (pids.Count > 0)
            {
                foreach (var pid in pids)
                {
                    try
                    {
                        using var proc = System.Diagnostics.Process.GetProcessById(pid);
                        proc.Kill(true);
                        killedRoblox = true;
                    }
                    catch { }
                }
                if (killedRoblox)
                {
                    fixedActions.Add($"Encerradas {pids.Count} instância(s) do Roblox que estavam presas em segundo plano.");
                }
            }
        }

        // 2. Análise e resolução de conflitos entre flags
        var flagMap = new Dictionary<string, FastFlag>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in flags.Where(x => x.Enabled))
        {
            var clean = MemoryService.CleanFlagName(f.Name);
            flagMap[clean] = f;
            flagMap[f.Name] = f;
        }

        foreach (var rule in Rules)
        {
            var cleanPrimary = MemoryService.CleanFlagName(rule.PrimaryFlag);
            var cleanConflict = MemoryService.CleanFlagName(rule.ConflictingFlag);

            if (flagMap.TryGetValue(cleanPrimary, out var primaryFlag) &&
                flagMap.TryGetValue(cleanConflict, out var conflictFlag))
            {
                conflictsCount++;
                // Desativa a flag conflitante recomendada para manter a estabilidade
                if (rule.RecommendedWinner.Equals(rule.PrimaryFlag, StringComparison.OrdinalIgnoreCase))
                {
                    conflictFlag.Enabled = false;
                    fixedActions.Add($"Conflito resolvido: '{conflictFlag.Name}' desativada em favor de '{primaryFlag.Name}' ({rule.Reason})");
                }
                else
                {
                    primaryFlag.Enabled = false;
                    fixedActions.Add($"Conflito resolvido: '{primaryFlag.Name}' desativada em favor de '{conflictFlag.Name}' ({rule.Reason})");
                }
            }
        }

        // 3. Verificação de integridade dos arquivos ClientAppSettings
        var versionDirs = services.Roblox.GetVersionDirectories();
        if (versionDirs.Count == 0)
        {
            warnings.Add("Nenhuma pasta de instalação do Roblox encontrada. O jogo precisa ser instalado ou iniciado uma vez.");
        }
        else
        {
            foreach (var v in versionDirs)
            {
                try
                {
                    var csDir = System.IO.Path.Combine(v, "ClientSettings");
                    System.IO.Directory.CreateDirectory(csDir);
                    var jsonPath = System.IO.Path.Combine(csDir, "ClientAppSettings.json");
                    // Regrava o JSON limpo e garantido
                    var activeDict = flags
                        .Where(x => x.Enabled)
                        .ToDictionary(x => x.Name, x => FastFlagService.ConvertValue(x.Value, x.Type), StringComparer.Ordinal);

                    var options = new System.Text.Json.JsonSerializerOptions { WriteIndented = true };
                    var jsonString = System.Text.Json.JsonSerializer.Serialize(activeDict, options);
                    System.IO.File.WriteAllText(jsonPath, jsonString);
                }
                catch (Exception ex)
                {
                    warnings.Add($"Não foi possível regravar ClientAppSettings em {System.IO.Path.GetFileName(v)}: {ex.Message}");
                }
            }
            fixedActions.Add($"ClientAppSettings.json regravado e sincronizado com sucesso em {versionDirs.Count} versão(ões).");
        }

        return new FastFlagAutoFixResult(
            TotalFlagsAnalyzed: flags.Count,
            ConflictsFound: conflictsCount,
            FixedActions: fixedActions,
            Warnings: warnings,
            CleanedDanglingInstances: killedRoblox
        );
    }
}
