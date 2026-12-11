using System.Text.Json;

namespace Rikeoware.Ai.Contracts;

public sealed class NoozyAiChatMessage
{
    public string Role { get; set; } = "user";
    public string Content { get; set; } = string.Empty;
}

public sealed class NoozyAiSettingSnapshot
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string CurrentValue { get; set; } = string.Empty;
}

public sealed class NoozyAiFlagSnapshot
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}

public sealed class NoozyAiContext
{
    public string CurrentPage { get; set; } = "dashboard";
    public int TargetFps { get; set; } = 240;
    public bool FpsUnlockerEnabled { get; set; }
    public string GraphicsPreset { get; set; } = "Equilibrado";
    public List<NoozyAiSettingSnapshot> Settings { get; set; } = [];
    public List<NoozyAiFlagSnapshot> SupportedFlags { get; set; } = [];
}

public sealed class NoozyAiChatRequest
{
    public string InstallationId { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public List<NoozyAiChatMessage> Conversation { get; set; } = [];
    public NoozyAiContext Context { get; set; } = new();
}

public sealed class NoozyAiRecommendation
{
    public string SettingId { get; set; } = string.Empty;
    public JsonElement Value { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string? Type { get; set; }
    public string? Confidence { get; set; }
    public string? Category { get; set; }
    public string? Risk { get; set; }
}

public sealed class NoozyAiExecutedSkill
{
    public string SkillName { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string OutputDetails { get; set; } = string.Empty;
}

public sealed class NoozyAiChatResponse
{
    public string Status { get; set; } = "answer";
    public string Action { get; set; } = "answer";
    public string Message { get; set; } = string.Empty;
    public List<NoozyAiRecommendation> Changes { get; set; } = [];
    public List<NoozyAiExecutedSkill> ExecutedSkills { get; set; } = [];
    public string? ClientVersion { get; set; }
    public List<string> Warnings { get; set; } = [];
    public string? RequestId { get; set; }
    public int RemainingToday { get; set; } = 20;
}

public enum NoozyAiValueKind
{
    Integer,
    Boolean,
    Enum
}

public sealed record NoozyAiSettingDefinition(
    string Id,
    string DisplayName,
    NoozyAiValueKind ValueKind,
    int Minimum = 0,
    int Maximum = 0,
    IReadOnlyList<string>? AllowedValues = null);

public static class NoozyAiCatalog
{
    public static IReadOnlyList<NoozyAiSettingDefinition> Settings { get; } =
    [
        new("target_fps", "FPS alvo", NoozyAiValueKind.Integer, 30, 9999),
        new("texture_quality", "Qualidade de texturas", NoozyAiValueKind.Integer, 0, 3),
        new("mesh_quality", "Qualidade de meshes", NoozyAiValueKind.Integer, 0, 10000),
        new("msaa", "MSAA", NoozyAiValueKind.Enum, AllowedValues: ["0", "2", "4", "8"]),
        new("renderer", "Motor gráfico", NoozyAiValueKind.Enum, AllowedValues: ["Automático", "DirectX 11", "Vulkan", "OpenGL"]),
        new("preserve_dpi", "Preservar qualidade com DPI", NoozyAiValueKind.Boolean),
        new("reduce_post_fx", "Reduzir pós-processamento", NoozyAiValueKind.Boolean),
        new("gray_sky", "Gray sky", NoozyAiValueKind.Boolean),
        new("graphics_preset", "Preset de engine", NoozyAiValueKind.Enum, AllowedValues: ["Desempenho", "Equilibrado", "Qualidade", "Personalizado"])
    ];

    public static IReadOnlyList<NoozyAiFlagSnapshot> SupportedFlags { get; } =
    [
        new() { Id = "DFIntTaskSchedulerTargetFps", Name = "DFIntTaskSchedulerTargetFps", Type = "Int", Description = "Destrava a taxa de quadros (FPS) máxima no Roblox (ex: 9999)." },
        new() { Id = "FFlagTaskSchedulerLimitTargetFpsTo2402", Name = "FFlagTaskSchedulerLimitTargetFpsTo2402", Type = "Bool", Description = "Desativa o limite artificial de 240 FPS no agendador de tarefas." },
        new() { Id = "FFlagGameBasicSettingsFramerateCap5", Name = "FFlagGameBasicSettingsFramerateCap5", Type = "Bool", Description = "Desativa o limitador de FPS das opções do jogo." },
        new() { Id = "FFlagDebugDisplayFPS", Name = "FFlagDebugDisplayFPS", Type = "Bool", Description = "Exibe o medidor de FPS oficial em tempo real na tela." },
        new() { Id = "FFlagEnableFPSAndFrameTime", Name = "FFlagEnableFPSAndFrameTime", Type = "Bool", Description = "Exibe FPS e Frame Time (tempo de renderização em ms)." },
        new() { Id = "FFlagFastGPULightCulling3", Name = "FFlagFastGPULightCulling3", Type = "Bool", Description = "Culling de luzes acelerado por GPU, aliviando o uso de CPU." },
        new() { Id = "FIntRenderShadowIntensity", Name = "FIntRenderShadowIntensity", Type = "Int", Description = "Intensidade das sombras. 0 desativa sombras dinâmicas para ganho massivo de FPS." },
        new() { Id = "FIntFRMMaxGrassDistance", Name = "FIntFRMMaxGrassDistance", Type = "Int", Description = "Distância máxima de grama. 0 desativa grama 3D por completo." },
        new() { Id = "FIntFRMMinGrassDistance", Name = "FIntFRMMinGrassDistance", Type = "Int", Description = "Distância mínima de renderização de grama." },
        new() { Id = "FIntRenderGrassDetailStrands", Name = "FIntRenderGrassDetailStrands", Type = "Int", Description = "Detalhe dos fios de grama (0 para desativar)." },
        new() { Id = "FFlagClouds", Name = "FFlagClouds", Type = "Bool", Description = "Desativa nuvens 3D volumétricas pesadas." },
        new() { Id = "FFlagGrassGPUDensityCull", Name = "FFlagGrassGPUDensityCull", Type = "Bool", Description = "Culling de densidade de grama na GPU." },
        new() { Id = "FFlagDebugRenderTerrainShadow", Name = "FFlagDebugRenderTerrainShadow", Type = "Bool", Description = "Desativa cálculo de sombras sobre o terreno." },
        new() { Id = "FStringTerrainMaterialTable2022", Name = "FStringTerrainMaterialTable2022", Type = "String", Description = "Modo Batata: substitui materiais de terreno por textura lisa/ar para FPS extremo." },
        new() { Id = "FStringTerrainMaterialTablePre2022", Name = "FStringTerrainMaterialTablePre2022", Type = "String", Description = "Modo Batata legado para texturas pré-2022." },
        new() { Id = "FFlagDebugSkyGray", Name = "FFlagDebugSkyGray", Type = "Bool", Description = "Céu cinza neutro, desativando céu volumétrico e skybox pesados." },
        new() { Id = "FFlagDisablePostFx", Name = "FFlagDisablePostFx", Type = "Bool", Description = "Desativa efeitos pós-processamento (Bloom, Blur, SunRays, ColorCorrection)." },
        new() { Id = "DFFlagTextureQualityOverrideEnabled", Name = "DFFlagTextureQualityOverrideEnabled", Type = "Bool", Description = "Ativa o controle manual da qualidade de texturas." },
        new() { Id = "DFIntTextureQualityOverride", Name = "DFIntTextureQualityOverride", Type = "Int", Description = "Nível de resolução de texturas (1 = baixa resolução/máximo FPS, 3 = padrão)." },
        new() { Id = "FIntDebugTextureManagerSkipMips", Name = "FIntDebugTextureManagerSkipMips", Type = "Int", Description = "Pula mipmaps de textura para reduzir consumo de VRAM e aliviar GPU." },
        new() { Id = "DFIntCSGLevelOfDetailSwitchingDistance", Name = "DFIntCSGLevelOfDetailSwitchingDistance", Type = "Int", Description = "Distância de troca de nível de detalhe (LOD) de meshes." },
        new() { Id = "FIntDebugForceMSAASamples", Name = "FIntDebugForceMSAASamples", Type = "Int", Description = "Amostras MSAA (0 desativa anti-aliasing para ganho máximo de FPS)." },
        new() { Id = "FFlagGlobalWindActivated", Name = "FFlagGlobalWindActivated", Type = "Bool", Description = "Desativa simulação de vento global em árvores e partículas." },
        new() { Id = "FFlagRenderFixFog", Name = "FFlagRenderFixFog", Type = "Bool", Description = "Otimiza renderização e cálculo de névoa no motor gráfico." },
        new() { Id = "FFlagLuauCodegen", Name = "FFlagLuauCodegen", Type = "Bool", Description = "Compilação nativa Luau JIT para execução ultrarrápida de scripts." },
        new() { Id = "FIntRuntimeMaxNumOfThreads", Name = "FIntRuntimeMaxNumOfThreads", Type = "Int", Description = "Pool de threads paralelas do motor para processadores multicore (ex: 2400)." },
        new() { Id = "FIntTerrainArraySliceSize", Name = "FIntTerrainArraySliceSize", Type = "Int", Description = "Reduz tamanho do slice de terreno para economizar memória RAM (ex: 4)." },
        new() { Id = "FFlagPreloadAllFonts", Name = "FFlagPreloadAllFonts", Type = "Bool", Description = "Pré-carrega fontes para evitar micro-travamentos ao abrir interfaces e menus." },
        new() { Id = "FIntRakNetResendBufferArrayLength", Name = "FIntRakNetResendBufferArrayLength", Type = "Int", Description = "Reduz buffer de reenvio de rede para menor latência/bufferbloat (ex: 128)." },
        new() { Id = "FFlagDisableTelemetry", Name = "FFlagDisableTelemetry", Type = "Bool", Description = "Bloqueia envio de telemetria e diagnósticos de segundo plano." },
        new() { Id = "FFlagDebugGraphicsPreferD3D11", Name = "FFlagDebugGraphicsPreferD3D11", Type = "Bool", Description = "Prefere DirectX 11." },
        new() { Id = "FFlagDebugGraphicsPreferVulkan", Name = "FFlagDebugGraphicsPreferVulkan", Type = "Bool", Description = "Prefere Vulkan." },
        new() { Id = "FFlagDebugGraphicsPreferOpenGL", Name = "FFlagDebugGraphicsPreferOpenGL", Type = "Bool", Description = "Prefere OpenGL." },
        new() { Id = "DFFlagDisableDPIScale", Name = "DFFlagDisableDPIScale", Type = "Bool", Description = "Preserva a apresentação em escalas DPI altas sem borrão ou atraso." }
    ];

    public static bool TryGet(string id, out NoozyAiSettingDefinition definition)
    {
        var found = Settings.FirstOrDefault(item => item.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        definition = found!;
        return found is not null;
    }

    public static bool IsValidFastFlagName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        var trimmed = name.Trim();
        return (trimmed.StartsWith("DFInt", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("FInt", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("DFFlag", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("FFlag", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("DFString", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("FString", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("DFLog", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("FLog", StringComparison.OrdinalIgnoreCase)) &&
               trimmed.All(c => char.IsLetterOrDigit(c) || c == '_');
    }

    public static string InferFastFlagType(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.StartsWith("DFInt", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("FInt", StringComparison.OrdinalIgnoreCase))
            return "Int";
        if (trimmed.StartsWith("DFFlag", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("FFlag", StringComparison.OrdinalIgnoreCase))
            return "Bool";
        return "String";
    }

    public static bool TryNormalizeRecommendation(
        string id,
        JsonElement value,
        out object normalized,
        out string canonical,
        out string type,
        out string error)
    {
        normalized = string.Empty;
        canonical = string.Empty;
        type = "String";
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(id))
        {
            error = "Identificador vazio.";
            return false;
        }

        id = id.Trim();

        // 1. Check if it's a built-in Rikeoware engine setting
        if (TryGet(id, out var definition))
        {
            type = definition.ValueKind.ToString();
            return TryNormalizeValue(id, value, out normalized, out canonical, out error);
        }

        // 2. Check if it's a known or valid FastFlag
        if (IsValidFastFlagName(id))
        {
            type = InferFastFlagType(id);
            switch (type)
            {
                case "Int":
                    if (!TryReadInteger(value, out var intVal))
                    {
                        error = $"{id} precisa ser um número inteiro.";
                        return false;
                    }
                    normalized = intVal;
                    canonical = intVal.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    return true;

                case "Bool":
                    if (value.ValueKind == JsonValueKind.True) { normalized = true; canonical = "true"; return true; }
                    if (value.ValueKind == JsonValueKind.False) { normalized = false; canonical = "false"; return true; }
                    if (value.ValueKind == JsonValueKind.String && bool.TryParse(value.GetString(), out var parsedBool))
                    {
                        normalized = parsedBool;
                        canonical = parsedBool ? "true" : "false";
                        return true;
                    }
                    error = $"{id} precisa ser booleano (true/false).";
                    return false;

                default: // String
                    var strVal = value.ValueKind == JsonValueKind.String
                        ? value.GetString() ?? string.Empty
                        : value.ToString();
                    normalized = strVal;
                    canonical = strVal;
                    return true;
            }
        }

        error = $"Configuração ou FastFlag '{id}' não reconhecida.";
        return false;
    }

    public static bool TryNormalizeValue(string id, JsonElement value, out object normalized, out string canonical, out string error)
    {
        normalized = string.Empty;
        canonical = string.Empty;
        error = string.Empty;
        if (!TryGet(id, out var definition))
        {
            error = "Configuração não permitida.";
            return false;
        }

        switch (definition.ValueKind)
        {
            case NoozyAiValueKind.Integer:
                if (!TryReadInteger(value, out var integer) || integer < definition.Minimum || integer > definition.Maximum)
                {
                    error = $"{definition.DisplayName} está fora do intervalo permitido.";
                    return false;
                }
                normalized = integer;
                canonical = integer.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return true;
            case NoozyAiValueKind.Boolean:
                if (value.ValueKind != JsonValueKind.True && value.ValueKind != JsonValueKind.False)
                {
                    error = $"{definition.DisplayName} precisa ser booleano.";
                    return false;
                }
                var boolean = value.GetBoolean();
                normalized = boolean;
                canonical = boolean ? "true" : "false";
                return true;
            case NoozyAiValueKind.Enum:
                var text = value.ValueKind == JsonValueKind.String
                    ? value.GetString()?.Trim() ?? string.Empty
                    : value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
                var allowed = definition.AllowedValues ?? [];
                var match = allowed.FirstOrDefault(item => item.Equals(text, StringComparison.OrdinalIgnoreCase));
                if (match is null)
                {
                    error = $"Valor inválido para {definition.DisplayName}.";
                    return false;
                }
                normalized = match;
                canonical = match;
                return true;
            default:
                error = "Tipo de configuração não suportado.";
                return false;
        }
    }

    private static bool TryReadInteger(JsonElement value, out int result)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out result)) return true;
        if (value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out result)) return true;
        result = 0;
        return false;
    }
}
