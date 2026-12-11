using Rikeoware.Models;

namespace Rikeoware.Services;

/// <summary>
/// Applies the small set of engine controls that are useful to regular Roblox
/// clients. The service deliberately keeps the user's existing flags and only
/// changes the options selected in the Engine Settings panel.
/// </summary>
public sealed class EngineSettingsService(
    FastFlagService fastFlags,
    RobloxService roblox,
    FpsService fps,
    SettingsService settings,
    LogService log)
{
    private static readonly string[] RendererFlags =
    [
        "FFlagDebugGraphicsPreferD3D11",
        "FFlagDebugGraphicsPreferVulkan",
        "FFlagDebugGraphicsPreferOpenGL"
    ];

    public (bool Success, string Message) Apply(
        string preset,
        int textureQuality,
        int meshQuality,
        int msaa,
        string renderer,
        bool preserveDpi,
        bool graySky,
        bool reducePostFx,
        int targetFps)
    {
        var values = PresetValues(preset, textureQuality, meshQuality, msaa);
        SetFlag("DFFlagTextureQualityOverrideEnabled", "true", "Bool");
        SetFlag("DFIntTextureQualityOverride", values.Texture.ToString(), "Int");
        SetFlag("DFIntCSGLevelOfDetailSwitchingDistance", values.Mesh.ToString(), "Int");
        SetFlag("DFIntCSGLevelOfDetailSwitchingDistanceL12", Math.Max(0, values.Mesh / 2).ToString(), "Int");
        SetFlag("DFIntCSGLevelOfDetailSwitchingDistanceL23", Math.Max(0, (int)(values.Mesh * 0.75)).ToString(), "Int");
        SetFlag("DFIntCSGLevelOfDetailSwitchingDistanceL34", Math.Max(0, values.Mesh * 2).ToString(), "Int");
        SetFlag("FIntDebugForceMSAASamples", values.Msaa.ToString(), "Int");
        SetFlag("DFFlagDisableDPIScale", preserveDpi ? "true" : "false", "Bool", preserveDpi);
        SetFlag("FFlagDebugSkyGray", "true", "Bool", graySky);
        SetFlag("FFlagDisablePostFx", "true", "Bool", reducePostFx);

        foreach (var flag in RendererFlags) SetFlag(flag, "false", "Bool", false);
        switch (renderer)
        {
            case "DirectX 11": SetFlag(RendererFlags[0], "true", "Bool"); break;
            case "Vulkan": SetFlag(RendererFlags[1], "true", "Bool"); break;
            case "OpenGL": SetFlag(RendererFlags[2], "true", "Bool"); break;
        }

        settings.Current.TargetFps = Math.Clamp(targetFps, 30, 9999);
        settings.Current.FpsUnlockerEnabled = true;
        settings.Save();
        fastFlags.Save();

        var flagResult = roblox.ApplyFastFlags(
            fastFlags.ActiveValues(settings.Current.BlockTelemetry),
            fastFlags.Flags,
            settings.Current.DfLock,
            settings.Current.AutoBackup,
            settings.Current.SafeMode);
        var fpsResult = fps.SetCap(settings.Current.TargetFps, true);
        log.Info($"Engine Settings: preset '{preset}' aplicado ({values.Texture} textura, MSAA {values.Msaa}, {renderer}).");

        if (!flagResult.Success && !fpsResult.Success)
            return (false, $"Não foi possível aplicar as configurações: {flagResult.Message}");
        if (!flagResult.Success)
            return (false, $"FPS aplicado, mas as flags não foram sincronizadas: {flagResult.Message}");
        if (!fpsResult.Success)
            return (true, $"Engine Settings aplicadas. {fpsResult.Message}");
        return (true, "Engine Settings aplicadas. Reinicie o Roblox para garantir que todas as opções entrem em vigor.");
    }

    private void SetFlag(string name, string value, string type, bool enabled = true)
    {
        var flag = fastFlags.Flags.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (flag is null)
        {
            fastFlags.Flags.Add(new FastFlag { Name = name, Value = value, Type = type, Enabled = enabled, Source = "Engine Settings" });
            return;
        }
        flag.Value = value;
        flag.Enabled = enabled;
    }

    private static (int Texture, int Mesh, int Msaa) PresetValues(string preset, int texture, int mesh, int msaa) => preset switch
    {
        "Desempenho" => (1, 250, 0),
        "Qualidade" => (3, 5000, 4),
        _ => (Math.Clamp(texture, 0, 3), Math.Clamp(mesh, 0, 10000), Math.Clamp(msaa, 0, 8))
    };
}
