using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rikeoware.Ai.Contracts;

namespace Rikeoware.Services;

public sealed class NoozyAiLocalEngine
{
    private readonly HardwareInfoService _hardware;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public NoozyAiLocalEngine(HardwareInfoService hardware)
    {
        _hardware = hardware;
    }

    public NoozyAiChatResponse GenerateResponse(string userPrompt, NoozyAiContext context)
    {
        var prompt = (userPrompt ?? string.Empty).Trim();
        var lower = prompt.ToLowerInvariant();

        // 1. Pedido explícito de explicação de FastFlag ou Configuração
        bool isQuestionOrExplanation = lower.Contains("o que é") ||
                                       lower.Contains("o que faz") ||
                                       lower.Contains("explica") ||
                                       lower.Contains("significa") ||
                                       lower.Contains("pra que serve") ||
                                       lower.Contains("o que significa");

        var matchedFlag = NoozyAiCatalog.SupportedFlags.FirstOrDefault(f => lower.Contains(f.Id.ToLowerInvariant()));
        if (matchedFlag is not null && (isQuestionOrExplanation || !lower.Contains("recomende") && !lower.Contains("ativar") && !lower.Contains("colocar")))
        {
            return BuildFlagExplanationResponse(matchedFlag);
        }

        var matchedSetting = NoozyAiCatalog.Settings.FirstOrDefault(s => lower.Contains(s.Id.ToLowerInvariant()) || lower.Contains(s.DisplayName.ToLowerInvariant()));
        if (matchedSetting is not null && isQuestionOrExplanation)
        {
            return BuildSettingExplanationResponse(matchedSetting);
        }

        // 2. Auto-Tune de Hardware
        if (lower.Contains("auto-tune") || lower.Contains("autotune") || lower.Contains("especificações") || lower.Contains("especificacoes"))
        {
            return BuildAutoTuneResponse();
        }

        // 3. PC Fraco / Modo Batata
        if (Regex.IsMatch(lower, @"\b(batata|fraco|fracos|leve|leves)\b") || lower.Contains("modo batata") || lower.Contains("pc fraco"))
        {
            return BuildPotatoResponse();
        }

        // 4. FPS / Destravar FPS / Fluidez / Redução de Lag (sem colidir com 'flag')
        if (Regex.IsMatch(lower, @"\b(fps|quadros|fluidez|stutter|desempenho|lag|lags|travando|travamento|travamentos)\b"))
        {
            return BuildFpsOptimizationResponse();
        }

        // 5. Rede / Ping / Latência / Bufferbloat / Desync / Pacotes
        if (Regex.IsMatch(lower, @"\b(ping|rede|latencia|latência|bufferbloat|desync|pacote|pacotes)\b"))
        {
            return BuildNetworkOptimizationResponse();
        }

        // 6. Física / Hitbox / Debounce / Movimentação
        if (Regex.IsMatch(lower, @"\b(fisica|física|hitbox|debounce|pulo|simulacao|simulação|gravidade)\b"))
        {
            return BuildPhysicsOptimizationResponse();
        }

        // 7. Qualidade Gráfica / Visual / Resolução / Texturas
        if (Regex.IsMatch(lower, @"\b(grafico|gráfico|graficos|gráficos|qualidade|visual|textura|texturas|bonito|resolucao|resolução)\b"))
        {
            return BuildGraphicsQualityResponse();
        }

        // 8. Se mencionou uma flag mesmo sem termos formais de explicação
        if (matchedFlag is not null)
        {
            return BuildFlagExplanationResponse(matchedFlag);
        }

        // 9. Resposta Genérica de Suporte e Diagnóstico
        return BuildGeneralAssistanceResponse();
    }

    private NoozyAiChatResponse BuildAutoTuneResponse()
    {
        var hw = _hardware.GetSnapshot();
        var changes = new List<NoozyAiRecommendation>();

        string classification = hw.Tier;
        string explanation;

        if (classification.Contains("Batata", StringComparison.OrdinalIgnoreCase) || hw.RamGb < 8 || hw.LogicalCores <= 4)
        {
            explanation = $"Auto-Tune aplicado para perfil de entrada/integrado ({hw.CpuName}, {hw.LogicalCores} threads, {hw.RamGb} GB RAM, {hw.GpuName}). Gargalo identificado em VRAM/GPU. Ajustes focados em desativar sombras dinâmicas, skip mips e alívio do agendador gráfico.";

            AddRec(changes, "DFIntTaskSchedulerTargetFps", 9999, "Int", "Destrava FPS maximo");
            AddRec(changes, "FFlagTaskSchedulerLimitTargetFpsTo2402", false, "Bool", "Remove trava 240 FPS");
            AddRec(changes, "FIntRenderShadowIntensity", 0, "Int", "Desativa sombras dinamicas");
            AddRec(changes, "FIntFRMMaxGrassDistance", 0, "Int", "Desativa grama 3D");
            AddRec(changes, "FFlagDisablePostFx", true, "Bool", "Desativa pos-processamento");
            AddRec(changes, "DFFlagTextureQualityOverrideEnabled", true, "Bool", "Ativa controle de textura");
            AddRec(changes, "DFIntTextureQualityOverride", 1, "Int", "Texturas otimizadas");
            AddRec(changes, "FIntDebugTextureManagerSkipMips", 1, "Int", "Economiza VRAM");
            AddRec(changes, "FFlagFastGPULightCulling3", true, "Bool", "Culling rapido por GPU");
            AddRec(changes, "FFlagLuauCodegen", true, "Bool", "Compilacao Luau JIT");
            AddRec(changes, "FIntRuntimeMaxNumOfThreads", Math.Clamp(hw.LogicalCores * 150, 600, 2400), "Int", "Balanceamento de threads");
            AddRec(changes, "FIntRakNetResendBufferArrayLength", 128, "Int", "Menor latencia de rede");
        }
        else if (classification.Contains("Alto", StringComparison.OrdinalIgnoreCase) || (hw.RamGb >= 16 && hw.LogicalCores >= 8))
        {
            explanation = $"Auto-Tune aplicado para perfil de alta performance ({hw.CpuName}, {hw.LogicalCores} threads, {hw.RamGb} GB RAM, {hw.GpuName}). Hardware potente com folga de processamento. Foco em estabilidade de frametime e fidelidade com alta taxa de quadros.";

            AddRec(changes, "DFIntTaskSchedulerTargetFps", 9999, "Int", "Destrava FPS maximo");
            AddRec(changes, "FFlagTaskSchedulerLimitTargetFpsTo2402", false, "Bool", "Remove trava 240 FPS");
            AddRec(changes, "FFlagLuauCodegen", true, "Bool", "Compilacao Luau JIT");
            AddRec(changes, "FIntRuntimeMaxNumOfThreads", 2400, "Int", "Maximo paralelismo de threads");
            AddRec(changes, "FFlagFastGPULightCulling3", true, "Bool", "Culling rapido por GPU");
            AddRec(changes, "FFlagPreloadAllFonts", true, "Bool", "Evita micro-travamentos de interface");
            AddRec(changes, "FIntRakNetResendBufferArrayLength", 128, "Int", "Buffer otimizado de rede");
            AddRec(changes, "DFFlagDisableDPIScale", true, "Bool", "Nitidez em monitores DPI alto");
        }
        else
        {
            explanation = $"Auto-Tune aplicado para perfil intermediario ({hw.CpuName}, {hw.LogicalCores} threads, {hw.RamGb} GB RAM, {hw.GpuName}). Balanceamento ideal entre qualidade visual e altas taxas de quadros sem sobrecarregar a CPU.";

            AddRec(changes, "DFIntTaskSchedulerTargetFps", 9999, "Int", "Destrava FPS maximo");
            AddRec(changes, "FFlagTaskSchedulerLimitTargetFpsTo2402", false, "Bool", "Remove trava 240 FPS");
            AddRec(changes, "FFlagFastGPULightCulling3", true, "Bool", "Culling rapido por GPU");
            AddRec(changes, "FFlagLuauCodegen", true, "Bool", "Compilacao Luau JIT");
            AddRec(changes, "FIntRuntimeMaxNumOfThreads", Math.Clamp(hw.LogicalCores * 200, 800, 2400), "Int", "Uso inteligente de threads");
            AddRec(changes, "FIntDebugForceMSAASamples", 2, "Int", "Anti-aliasing balanceado");
            AddRec(changes, "FFlagPreloadAllFonts", true, "Bool", "Fluidez ao abrir menus");
            AddRec(changes, "FIntRakNetResendBufferArrayLength", 128, "Int", "Reducao de lag de rede");
        }

        return new NoozyAiChatResponse
        {
            Status = "ok",
            Action = "suggest_settings",
            Message = explanation,
            Changes = changes,
            RemainingToday = 999
        };
    }

    private NoozyAiChatResponse BuildPotatoResponse()
    {
        var changes = new List<NoozyAiRecommendation>();
        AddRec(changes, "DFIntTaskSchedulerTargetFps", 9999, "Int", "Destrava taxa de quadros");
        AddRec(changes, "FFlagTaskSchedulerLimitTargetFpsTo2402", false, "Bool", "Remove trava 240 FPS");
        AddRec(changes, "FIntRenderShadowIntensity", 0, "Int", "Desativa sombras pesadas");
        AddRec(changes, "FIntFRMMaxGrassDistance", 0, "Int", "Desativa grama 3D");
        AddRec(changes, "FFlagDisablePostFx", true, "Bool", "Desativa pos-processamento");
        AddRec(changes, "DFFlagTextureQualityOverrideEnabled", true, "Bool", "Permite override de textura");
        AddRec(changes, "DFIntTextureQualityOverride", 1, "Int", "Texturas em resolucao reduzida");
        AddRec(changes, "FFlagDebugSkyGray", true, "Bool", "Ceu cinza para alivio de render");
        AddRec(changes, "FFlagClouds", false, "Bool", "Desativa nuvens volumetricas");
        AddRec(changes, "FFlagGlobalWindActivated", false, "Bool", "Desativa calculo de vento");
        AddRec(changes, "FIntDebugTextureManagerSkipMips", 1, "Int", "Economiza memoria VRAM");
        AddRec(changes, "FFlagFastGPULightCulling3", true, "Bool", "Otimiza iluminacao na GPU");

        return new NoozyAiChatResponse
        {
            Status = "ok",
            Action = "suggest_settings",
            Message = "Configuracao de Desempenho Extremo (Modo Batata) preparada. Estes ajustes removem sombras dinamicas, grama 3D, efeitos de pos-processamento e reduzem resolucao de texturas, proporcionando o maior ganho de FPS possivel para computadores modestos.",
            Changes = changes,
            RemainingToday = 999
        };
    }

    private NoozyAiChatResponse BuildFpsOptimizationResponse()
    {
        var changes = new List<NoozyAiRecommendation>();
        AddRec(changes, "DFIntTaskSchedulerTargetFps", 9999, "Int", "Destrava FPS maximo");
        AddRec(changes, "FFlagTaskSchedulerLimitTargetFpsTo2402", false, "Bool", "Desativa trava de 240 FPS");
        AddRec(changes, "FFlagGameBasicSettingsFramerateCap5", false, "Bool", "Desativa limite interno de menu");
        AddRec(changes, "FFlagLuauCodegen", true, "Bool", "JIT nativo para scripts Luau");
        AddRec(changes, "FIntRuntimeMaxNumOfThreads", 2400, "Int", "Multi-threading do motor");
        AddRec(changes, "FFlagFastGPULightCulling3", true, "Bool", "Culling acelerado por GPU");
        AddRec(changes, "FIntDebugForceMSAASamples", 0, "Int", "Sem anti-aliasing pesado");
        AddRec(changes, "FFlagPreloadAllFonts", true, "Bool", "Evita travamentos de interface");
        AddRec(changes, "FFlagDisableTelemetry", true, "Bool", "Sem telemetria de fundo");
        AddRec(changes, "FIntTerrainArraySliceSize", 4, "Int", "Economia de memoria de terreno");

        return new NoozyAiChatResponse
        {
            Status = "ok",
            Action = "suggest_settings",
            Message = "Conjunto de otimizacoes para FPS maximo montado. As flags selecionadas liberam o limite de quadros da engine, ativam a compilacao JIT do Luau, expandem a fila de threads paralelas e aliviam gargalos no pipeline de renderizacao.",
            Changes = changes,
            RemainingToday = 999
        };
    }

    private NoozyAiChatResponse BuildNetworkOptimizationResponse()
    {
        var changes = new List<NoozyAiRecommendation>();
        AddRec(changes, "FIntRakNetResendBufferArrayLength", 128, "Int", "Reduz bufferbloat de rede");
        AddRec(changes, "FFlagDisableTelemetry", true, "Bool", "Bloqueia telemetria desnecessaria");
        AddRec(changes, "FFlagPreloadAllFonts", true, "Bool", "Reduz congelamentos de pacote");
        AddRec(changes, "DFIntTaskSchedulerTargetFps", 9999, "Int", "Sincronia suave de quadros");

        return new NoozyAiChatResponse
        {
            Status = "ok",
            Action = "suggest_settings",
            Message = "Ajustes de rede e latencia configurados. Reduzem o buffer de reenvio de pacotes do protocolo RakNet para diminuir bufferbloat e desativam servicos de telemetria em segundo plano que consomem largura de banda.",
            Changes = changes,
            RemainingToday = 999
        };
    }

    private NoozyAiChatResponse BuildPhysicsOptimizationResponse()
    {
        var changes = new List<NoozyAiRecommendation>();
        AddRec(changes, "FFlagLuauCodegen", true, "Bool", "Execucao rapida de fisica");
        AddRec(changes, "DFIntTaskSchedulerTargetFps", 9999, "Int", "Taxa constante de simulacao");
        AddRec(changes, "FIntRakNetResendBufferArrayLength", 128, "Int", "Replica dados sem atraso");
        AddRec(changes, "FFlagFastGPULightCulling3", true, "Bool", "Libera CPU para fisica");

        return new NoozyAiChatResponse
        {
            Status = "ok",
            Action = "suggest_settings",
            Message = "Conjunto de parametros de simulacao e estabilidade preparado. O uso de FastFlags avancadas ou de fisica e de total e exclusiva responsabilidade do usuario e nao do Rikeoware. Os ajustes propostos priorizam fluidez do agendador de tarefas e resposta dos scripts locais.",
            Changes = changes,
            RemainingToday = 999
        };
    }

    private NoozyAiChatResponse BuildGraphicsQualityResponse()
    {
        var changes = new List<NoozyAiRecommendation>();
        AddRec(changes, "DFFlagTextureQualityOverrideEnabled", true, "Bool", "Ativa controle de textura");
        AddRec(changes, "DFIntTextureQualityOverride", 3, "Int", "Texturas em maxima resolucao");
        AddRec(changes, "FIntDebugForceMSAASamples", 4, "Int", "Anti-aliasing MSAA 4x");
        AddRec(changes, "DFIntCSGLevelOfDetailSwitchingDistance", 5000, "Int", "LOD detalhado a longa distancia");
        AddRec(changes, "DFFlagDisableDPIScale", true, "Bool", "Nitidez sem borroes");
        AddRec(changes, "FFlagPreloadAllFonts", true, "Bool", "Fontes renderizadas com nitidez");

        return new NoozyAiChatResponse
        {
            Status = "ok",
            Action = "suggest_settings",
            Message = "Perfil de Alta Fidelidade Visual montado. Inclui MSAA 4x para eliminacao de serrilhados, distancia maxima de detalhe para objetos 3D e texturas em resolucao nativa.",
            Changes = changes,
            RemainingToday = 999
        };
    }

    private NoozyAiChatResponse BuildFlagExplanationResponse(NoozyAiFlagSnapshot flag)
    {
        return new NoozyAiChatResponse
        {
            Status = "ok",
            Action = "explain_setting",
            Message = $"A FastFlag {flag.Name} (Tipo: {flag.Type}) e responsavel por: {flag.Description}. Pode ser configurada de forma segura pelo painel de FastFlags do Rikeoware.",
            Changes = [],
            RemainingToday = 999
        };
    }

    private NoozyAiChatResponse BuildSettingExplanationResponse(NoozyAiSettingDefinition setting)
    {
        string extra = setting.AllowedValues is not null ? $" Valores permitidos: {string.Join(", ", setting.AllowedValues)}." : string.Empty;
        return new NoozyAiChatResponse
        {
            Status = "ok",
            Action = "explain_setting",
            Message = $"A opcao '{setting.DisplayName}' ({setting.Id}) controla parametros nativos do motor do Roblox.{extra}",
            Changes = [],
            RemainingToday = 999
        };
    }

    private NoozyAiChatResponse BuildGeneralAssistanceResponse()
    {
        return new NoozyAiChatResponse
        {
            Status = "ok",
            Action = "answer",
            Message = "Sou a Noozy AI do Rikeoware. Posso analisar suas pecas de computador com o Auto-Tune, recomendar combinacoes de FastFlags para aumento de FPS, configurar o Modo Batata para PCs fracos, otimizar rede e ping, ou explicar o funcionamento de qualquer flag do Roblox. Como posso ajudar voce hoje?",
            Changes = [],
            RemainingToday = 999
        };
    }

    private static void AddRec(List<NoozyAiRecommendation> list, string settingId, object val, string type, string reason)
    {
        list.Add(new NoozyAiRecommendation
        {
            SettingId = settingId,
            Value = JsonSerializer.SerializeToElement(val, JsonOptions),
            Type = type,
            Reason = reason
        });
    }
}
