using System;
using System.Collections.Generic;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed record GamePresetDefinition(
    string Key,
    string DisplayName,
    string Description,
    string Tag,
    IReadOnlyDictionary<string, (string Value, string Type)> Flags
);

public static class GameProfilesRepository
{
    public static IReadOnlyList<GamePresetDefinition> Presets { get; } =
    [
        new(
            "bluelock",
            "Blue Lock Rivals",
            "Giro 360 suave, zero delay de chute/habilidade e latência mínima.",
            "Competitivo",
            new Dictionary<string, (string Value, string Type)>(StringComparer.OrdinalIgnoreCase)
            {
                ["DFIntTaskSchedulerTargetFps"] = ("240", "Int"),
                ["FFlagDebugDisplayFPS"] = ("True", "Bool"),
                ["DFFlagDisableDPIScale"] = ("True", "Bool"),
                ["FIntDebugForceMSAASamples"] = ("0", "Int"),
                ["DFIntS2PhysicsSenderRate"] = ("20", "Int")
            }
        ),
        new(
            "rivals",
            "Rivals (FPS)",
            "Máxima taxa de quadros, mira nítida sem blur e rastreamento de alvos.",
            "Tiroteio",
            new Dictionary<string, (string Value, string Type)>(StringComparer.OrdinalIgnoreCase)
            {
                ["DFIntTaskSchedulerTargetFps"] = ("240", "Int"),
                ["FFlagDebugDisplayFPS"] = ("True", "Bool"),
                ["DFFlagDisableDPIScale"] = ("True", "Bool"),
                ["FIntDebugForceMSAASamples"] = ("0", "Int"),
                ["FFlagRenderGpuTextureCompressor"] = ("True", "Bool"),
                ["FIntRobloxGuiBlurIntensity"] = ("0", "Int")
            }
        ),
        new(
            "bloxfruits",
            "Blox Fruits (Farm & PvP)",
            "Otimização extrema para grind noturno, sem quedas em ilhas pesadas.",
            "Farme & RPG",
            new Dictionary<string, (string Value, string Type)>(StringComparer.OrdinalIgnoreCase)
            {
                ["DFIntTaskSchedulerTargetFps"] = ("60", "Int"),
                ["FFlagDebugSkyGray"] = ("True", "Bool"),
                ["FIntTerrainOTAMaxTextureSize"] = ("256", "Int"),
                ["FIntDebugTextureManagerSkipMips"] = ("2", "Int"),
                ["FIntRobloxGuiBlurIntensity"] = ("0", "Int"),
                ["FIntRenderLocalLightUpdatesMax"] = ("32", "Int"),
                ["FFlagDebugGraphicsPreferD3D11"] = ("True", "Bool")
            }
        ),
        new(
            "dahood",
            "Da Hood / Latência Baixa",
            "Resposta imediata ao mouse, movimentação fluida e sem sombras pesadas.",
            "Latência Mínima",
            new Dictionary<string, (string Value, string Type)>(StringComparer.OrdinalIgnoreCase)
            {
                ["DFIntTaskSchedulerTargetFps"] = ("240", "Int"),
                ["DFFlagDisableDPIScale"] = ("True", "Bool"),
                ["FFlagDebugDisplayFPS"] = ("True", "Bool"),
                ["FIntDebugForceMSAASamples"] = ("0", "Int"),
                ["DFIntS2PhysicsSenderRate"] = ("30", "Int"),
                ["DFIntConnectionMTUSize"] = ("1400", "Int"),
                ["FFlagRenderGpuTextureCompressor"] = ("True", "Bool")
            }
        )
    ];

    public static bool ApplyPreset(string key, FastFlagService fastFlags, RobloxService roblox, AudioFeedbackService? audio = null)
    {
        var preset = Array.Find(Presets.ToArray(), p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (preset == null) return false;

        foreach (var (flagName, (value, type)) in preset.Flags)
        {
            fastFlags.Add(flagName, value, type);
        }
        fastFlags.Save();

        var flagsDict = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var f in fastFlags.Flags)
        {
            if (f.Enabled) flagsDict[f.Name] = FastFlagService.ConvertValue(f.Value, f.Type);
        }
        roblox.ApplyFastFlags(flagsDict, fastFlags.Flags, dfLock: true);
        audio?.PlaySuccessChime();
        return true;
    }
}
