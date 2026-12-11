using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Rikeoware.Ai.Contracts;

namespace Rikeoware.Services;

public sealed class NoozyAiService : IDisposable
{
    private readonly SettingsService _settings;
    private readonly FastFlagService _fastFlags;
    private readonly EngineSettingsService _engineSettings;
    private readonly LogService _log;
    private readonly HardwareInfoService _hardware;
    private NoozyAiLocalEngine? _localEngine;
    private HttpClient? _httpClient;
    private Uri? _endpoint;
    private bool _endpointResolved;
    public AppServices? Services { get; set; }
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        MaxDepth = 12
    };

    public NoozyAiService(SettingsService settings, FastFlagService fastFlags, EngineSettingsService engineSettings, LogService log, HardwareInfoService? hardware = null)
    {
        _settings = settings;
        _fastFlags = fastFlags;
        _engineSettings = engineSettings;
        _log = log;
        _hardware = hardware ?? new HardwareInfoService(log);
    }

    // HttpClient and the local engine are created on first use: constructing
    // them eagerly added ~170 ms to every cold start for a feature most
    // sessions never touch.
    private NoozyAiLocalEngine LocalEngine => _localEngine ??= new NoozyAiLocalEngine(_hardware);

    private HttpClient Http
    {
        get
        {
            if (_httpClient is not null) return _httpClient;
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/128.0.0.0 Safari/537.36 Rikeoware/1.0");
            _httpClient = client;
            return client;
        }
    }

    private Uri? Endpoint
    {
        get
        {
            if (!_endpointResolved)
            {
                _endpoint = ResolveEndpoint();
                _endpointResolved = true;
            }
            return _endpoint;
        }
    }

    private Uri? ResolveEndpoint()
    {
        const string defaultEndpoint = "https://noozy.app/api/ai/chat";
        var envEndpoint = Environment.GetEnvironmentVariable("NOOZY_AI_BACKEND_URL")?.Trim();
        var configuredEndpoint = !string.IsNullOrWhiteSpace(envEndpoint)
            ? envEndpoint
            : !string.IsNullOrWhiteSpace(_settings.Current.AiEndpoint)
                ? _settings.Current.AiEndpoint.Trim()
                : defaultEndpoint;

        if (string.IsNullOrWhiteSpace(envEndpoint) &&
            (configuredEndpoint.Contains("vyceai.com", StringComparison.OrdinalIgnoreCase) || configuredEndpoint.TrimEnd('/').EndsWith("/v1", StringComparison.OrdinalIgnoreCase)) &&
            string.IsNullOrWhiteSpace(AiCredentials.Resolve(_settings.Current.AiApiKey)))
        {
            configuredEndpoint = defaultEndpoint;
        }

        if (Uri.TryCreate(configuredEndpoint, UriKind.Absolute, out var endpoint) &&
            (endpoint.Scheme == Uri.UriSchemeHttps ||
             (endpoint.Scheme == Uri.UriSchemeHttp &&
              (endpoint.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || endpoint.Host == "127.0.0.1" || endpoint.Host == "[::1]"))))
            return endpoint;
        return null;
    }

    public bool IsConfigured => Endpoint is not null;

    public NoozyAiContext BuildContext(string currentPage)
    {
        var settings = new List<NoozyAiSettingSnapshot>();
        foreach (var definition in NoozyAiCatalog.Settings)
        {
            settings.Add(new NoozyAiSettingSnapshot
            {
                Id = definition.Id,
                DisplayName = definition.DisplayName,
                CurrentValue = CurrentValue(definition.Id)
            });
        }
        return new NoozyAiContext
        {
            CurrentPage = currentPage,
            TargetFps = _settings.Current.TargetFps,
            FpsUnlockerEnabled = _settings.Current.FpsUnlockerEnabled,
            GraphicsPreset = CurrentValue("graphics_preset"),
            Settings = settings,
            SupportedFlags = NoozyAiCatalog.SupportedFlags.ToList()
        };
    }

    public async Task<NoozyAiResult> SendAsync(
        string message,
        IEnumerable<NoozyAiChatMessage> previousConversation,
        string currentPage,
        CancellationToken cancellationToken)
    {
        var normalizedMessage = message?.Trim() ?? string.Empty;
        if (normalizedMessage.Length is < 1 or > 2000)
            return NoozyAiResult.Failure("invalid_request", "A mensagem deve ter entre 1 e 2000 caracteres.");

        var context = BuildContext(currentPage);
        var endpoint = Endpoint;

        if (endpoint is null)
        {
            var localOnly = LocalEngine.GenerateResponse(normalizedMessage, context);
            return NoozyAiResult.Successful(ValidateResponse(localOnly), isLocalFallback: true);
        }

        var request = new NoozyAiChatRequest
        {
            InstallationId = _settings.Current.InstallationId,
            Message = normalizedMessage,
            Conversation = previousConversation
                .Where(item => item is not null && (item.Role.Equals("user", StringComparison.OrdinalIgnoreCase) || item.Role.Equals("assistant", StringComparison.OrdinalIgnoreCase)))
                .Select(item => new NoozyAiChatMessage { Role = item.Role, Content = item.Content.Trim() })
                .Where(item => item.Content.Length > 0)
                .TakeLast(8)
                .ToList(),
            Context = context
        };

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(40));

            var endpointStr = endpoint.ToString();
            if (endpointStr.Contains("vyceai.com", StringComparison.OrdinalIgnoreCase) || endpointStr.Contains("/v1", StringComparison.OrdinalIgnoreCase))
            {
                var openAiResult = await SendOpenAiChatAsync(normalizedMessage, previousConversation, context, endpoint, timeoutCts.Token);
                if (openAiResult is not null)
                {
                    var safe = ValidateResponse(openAiResult);
                    return NoozyAiResult.Successful(safe, isLocalFallback: false);
                }
            }
            else
            {
                using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint);
                if (!string.IsNullOrWhiteSpace(request.InstallationId))
                    httpRequest.Headers.TryAddWithoutValidation("X-Noozy-Client-Id", request.InstallationId);
                httpRequest.Content = new StringContent(JsonSerializer.Serialize(request, JsonOptions), Encoding.UTF8, "application/json");

                using var response = await Http.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
                var body = await response.Content.ReadAsStringAsync(timeoutCts.Token);
                if (response.IsSuccessStatusCode)
                {
                    var result = JsonSerializer.Deserialize<NoozyAiChatResponse>(body, JsonOptions);
                    if (result is not null)
                    {
                        var safe = ValidateResponse(result);
                        return NoozyAiResult.Successful(safe, isLocalFallback: false);
                    }
                }

                var error = ParseError(body);
                _log.Warning($"Noozy AI: servidor remoto retornou HTTP {(int)response.StatusCode} (codigo={SafeLogValue(error.Code)}). Ativando Motor Inteligente Local.");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return NoozyAiResult.Cancelled();
        }
        catch (Exception ex)
        {
            _log.Info($"Noozy AI: backend remoto indisponível ({ex.GetType().Name}). Alternando para Motor Inteligente Local.");
        }

        // Fallback local garantido: nunca deixa o usuário sem resposta
        var localFallback = LocalEngine.GenerateResponse(normalizedMessage, context);
        return NoozyAiResult.Successful(ValidateResponse(localFallback), isLocalFallback: true);
    }

    public (bool Success, string Message) ApplyRecommendations(IEnumerable<NoozyAiRecommendation> recommendations)
    {
        var settingsChanges = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var fastFlagChanges = new List<(string Name, string Value, string Type)>();
        int appliedCount = 0;

        foreach (var recommendation in recommendations.Take(60))
        {
            var id = recommendation.SettingId?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(id)) continue;

            if (NoozyAiCatalog.TryNormalizeRecommendation(id, recommendation.Value, out var normalized, out var canonical, out var type, out _))
            {
                if (NoozyAiCatalog.TryGet(id, out _))
                {
                    settingsChanges[id] = canonical;
                    appliedCount++;
                }
                else
                {
                    fastFlagChanges.Add((id, canonical, type));
                    appliedCount++;
                }
            }
        }

        if (appliedCount == 0) return (false, "Nenhuma recomendação válida foi encontrada.");

        if (settingsChanges.Count > 0)
        {
            var targetFps = ReadInt("target_fps", _settings.Current.TargetFps, settingsChanges);
            var texture = ReadInt("texture_quality", ReadFlagInt("DFIntTextureQualityOverride", 2), settingsChanges);
            var mesh = ReadInt("mesh_quality", ReadFlagInt("DFIntCSGLevelOfDetailSwitchingDistance", 1500), settingsChanges);
            var msaa = ReadInt("msaa", ReadFlagInt("FIntDebugForceMSAASamples", 2), settingsChanges);
            var renderer = ReadString("renderer", CurrentValue("renderer"), settingsChanges);
            var preserveDpi = ReadBool("preserve_dpi", CurrentBoolFlag("DFFlagDisableDPIScale"), settingsChanges);
            var graySky = ReadBool("gray_sky", CurrentBoolFlag("FFlagDebugSkyGray"), settingsChanges);
            var reducePostFx = ReadBool("reduce_post_fx", CurrentBoolFlag("FFlagDisablePostFx"), settingsChanges);
            var preset = ReadString("graphics_preset", "Personalizado", settingsChanges);
            try
            {
                _engineSettings.Apply(preset, texture, mesh, msaa, renderer, preserveDpi, graySky, reducePostFx, targetFps);
            }
            catch (Exception ex)
            {
                _log.Warning($"Noozy AI: falha ao aplicar ajustes de engine ({ex.GetType().Name}).");
            }
        }

        if (fastFlagChanges.Count > 0)
        {
            foreach (var (name, value, type) in fastFlagChanges)
            {
                _fastFlags.Add(name, value, type);
            }
            _fastFlags.Save();
        }

        return (true, $"{appliedCount} otimização(ões) e FastFlag(s) aplicadas com sucesso ao Rikeoware!");
    }

    private async Task<NoozyAiChatResponse?> SendOpenAiChatAsync(
        string message,
        IEnumerable<NoozyAiChatMessage> conversation,
        NoozyAiContext context,
        Uri endpoint,
        CancellationToken cancellationToken)
    {
        var targetUri = endpoint;
        var uriStr = endpoint.ToString().TrimEnd('/');
        if (!uriStr.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
        {
            targetUri = new Uri(uriStr + "/chat/completions");
        }

        var hw = _hardware.GetSnapshot();
        var systemPrompt = $@"Voce e o Noozy AI, o assistente oficial de inteligencia artificial especialista em Roblox e FastFlags do Rikeoware.
Suas habilidades e skills especializadas:
- Skill 1 (FPS Extremo e Latencia Zero): Destravamento completo de taxa de quadros (DFIntTaskSchedulerTargetFps, FFlagTaskSchedulerLimitTargetFpsTo2402=false, FFlagGameBasicSettingsFramerateCap5=false), reducao de buffer de render para 1 quadro (input lag zero), priorizacao de Direct3D11 / Vulkan e eliminacao de frame pacing.
- Skill 2 (Otimizacao de Texturas e GPU): Culling de sombras (FIntRenderShadowIntensity=0), culling de grama 3D (FIntFRMMaxGrassDistance=0, FIntRenderGrassDetailStrands=0), skip de mipmaps (FIntDebugTextureManagerSkipMips=1), diminuicao de MSAA (FIntDebugForceMSAASamples=0) e culling de luzes na GPU (FFlagFastGPULightCulling3=true).
- Skill 3 (Especialista em Jogos Competitivos): Configuracoes ideais para Blue Lock Rivals (Giro 360, DFFlagDisableDPIScale=true, FIntCameraMaxZoomSnapTime=0), Rivals FPS (mira limpa sem blur, FFlagDisablePostFx=true), Da Hood (zero delay de clique), Arsenal e Bedwars.
- Skill 4 (Especialista em Farm Continuo e RPG): Otimizacoes para Blox Fruits, Deepwoken e Fisch aguentarem horas de grind noturno sem leak de memoria (FFlagClouds=false, FFlagDebugSkyGray=true, FIntTerrainArraySliceSize=4).
- Skill 5 (Estabilidade de Rede e Ping): Reducao de bufferbloat no protocolo RakNet (FIntRakNetResendBufferArrayLength=128), bloqueio de telemetria em segundo plano (FFlagDisableTelemetry=true).
- Skill 6 (Modo Batata para PCs Fracos): Texturas ultra-leves, iluminacao Voxel estatica e reducao agressiva de LOD para notebooks e PCs sem GPU dedicada.

SKILLS E FERRAMENTAS EXECUTAVEIS NO COMPUTADOR:
Voce pode acionar acoes reais no Windows e no Roblox do jogador invocando 'skill_calls' no bloco ```json:
- check_roblox: checa se o Roblox esta rodando, PID, memoria e versao instalada.
- test_robloxfps: analisa configuracao de FPS, limitador de 240 e medidores.
- clean_roblox_cache: limpa cache temporario do Roblox, shaders e logs antigos.
- ping_roblox_servers: mede a latencia em tempo real para servidores do Brasil, EUA e Europa.
- kill_stuck_roblox: encerra com seguranca processos travados do Roblox.
- scan_offsets: executa varredura de memoria e valida a saude dos offsets de FastFlags.
- diagnose_system: diagnostico completo de CPU, GPU, RAM e Windows.
- auto_fix_conflicts: remove conflitos e auto-repara as FastFlags.
- apply_game_preset: aplica preset de jogo (arg: ""game"": ""bluelock"" | ""rivals"" | ""bloxfruits"" | ""dahood"").
- restore_defaults: limpa FastFlags e restaura padrao de fabrica.

Computador do usuario: {hw.CpuName} ({hw.LogicalCores} nucleos), GPU: {hw.GpuName}, RAM: {hw.RamGb} GB ({hw.Tier}).
FPS Alvo configurado: {context.TargetFps}.

Instrucoes Obrigatorias:
1. Responda em portugues simples, direto e amigavel.
2. REGRA DE CONFIG COMPLETA: Quando o usuario pedir otimizacao, aumento de FPS, recomendacao para o PC dele, configuracao para um jogo ou calibracao, gere SEMPRE uma configuracao COMPLETA e aprofundada (entre 12 e 25 FastFlags essenciais cobrindo FPS, sombras, grama, pos-processamento, texturas, nuvens, luzes da GPU, latencia de entrada e rede), em vez de apenas 3 a 5 flags basicas.
3. Se o usuario pedir diagnostico, teste ou acao de manutencao, inclua as skills correspondentes em 'skill_calls'.
4. Ao final da resposta, inclua SEMPRE o bloco ```json com as 'skill_calls' (se houver) e as FastFlags no array 'changes':
```json
{{
  ""skill_calls"": [
    {{ ""name"": ""check_roblox"", ""args"": {{}} }}
  ],
  ""changes"": [
    {{
      ""settingId"": ""NomeDaFlag"",
      ""value"": ""Valor"",
      ""type"": ""Int|Bool|String"",
      ""reason"": ""O que essa flag faz""
    }}
  ]
}}
```";

        var messagesList = new List<object>
        {
            new { role = "system", content = systemPrompt }
        };

        foreach (var msg in conversation.TakeLast(6))
        {
            if (string.IsNullOrWhiteSpace(msg.Content)) continue;
            messagesList.Add(new { role = msg.Role, content = msg.Content });
        }

        messagesList.Add(new { role = "user", content = message });

        var candidateModels = new List<string>();
        if (!string.IsNullOrWhiteSpace(_settings.Current.AiModel))
        {
            candidateModels.Add(_settings.Current.AiModel.Trim());
        }
        foreach (var fallback in new[] { "nemotron-3.5-super-vl", "deepseek-v4.1", "qwen3.8-27b" })
        {
            if (!candidateModels.Contains(fallback, StringComparer.OrdinalIgnoreCase))
                candidateModels.Add(fallback);
        }

        string? rawContent = null;
        string? successfulModel = null;
        var apiKey = AiCredentials.Resolve(_settings.Current.AiApiKey);

        foreach (var modelCandidate in candidateModels)
        {
            var payload = new
            {
                model = modelCandidate,
                messages = messagesList,
                temperature = 0.7,
                max_tokens = 2500
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, targetUri);
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey.Trim());
            }

            request.Content = new StringContent(JsonSerializer.Serialize(payload, JsonOptions), Encoding.UTF8, "application/json");

            try
            {
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    using var doc = JsonDocument.Parse(body);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
                    {
                        var firstChoice = choices[0];
                        if (firstChoice.TryGetProperty("message", out var msgEl))
                        {
                            rawContent = msgEl.TryGetProperty("content", out var contentProp) ? contentProp.GetString() : null;
                            if (!string.IsNullOrWhiteSpace(rawContent))
                            {
                                successfulModel = modelCandidate;
                                if (!modelCandidate.Equals(candidateModels[0], StringComparison.OrdinalIgnoreCase))
                                {
                                    _log.Info($"Noozy AI: modelo primário '{candidateModels[0]}' indisponível; resposta obtida com sucesso via '{modelCandidate}'.");
                                }
                                break;
                            }
                        }
                    }
                }
                else
                {
                    _log.Warning($"Noozy AI: VyceAI retornou HTTP {(int)response.StatusCode} para o modelo '{modelCandidate}'.");
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _log.Warning($"Noozy AI: erro com modelo '{modelCandidate}': {ex.Message}");
            }
        }

        if (string.IsNullOrWhiteSpace(rawContent)) return null;

        var recommendations = new List<NoozyAiRecommendation>();
        var executedSkills = new List<NoozyAiExecutedSkill>();
        var cleanMessage = rawContent;

        var jsonMatch = System.Text.RegularExpressions.Regex.Match(rawContent, @"```(?:json)?\s*(\{[\s\S]*?\})\s*```", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (jsonMatch.Success)
        {
            try
            {
                var jsonText = jsonMatch.Groups[1].Value;
                using var jsonDoc = JsonDocument.Parse(jsonText);
                var jsonRoot = jsonDoc.RootElement;

                // 1. Processa skill_calls geradas pela IA
                if (jsonRoot.TryGetProperty("skill_calls", out var skillsProp) && skillsProp.ValueKind == JsonValueKind.Array)
                {
                    foreach (var skillItem in skillsProp.EnumerateArray())
                    {
                        var sName = skillItem.TryGetProperty("name", out var np) ? np.GetString() : null;
                        if (string.IsNullOrWhiteSpace(sName)) continue;

                        var argsDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        if (skillItem.TryGetProperty("args", out var argsEl) && argsEl.ValueKind == JsonValueKind.Object)
                        {
                            foreach (var prop in argsEl.EnumerateObject())
                            {
                                argsDict[prop.Name] = prop.Value.ToString();
                            }
                        }

                        if (Services != null)
                        {
                            var res = await AiSkillExecutionService.ExecuteAsync(sName, argsDict, Services);
                            executedSkills.Add(new NoozyAiExecutedSkill
                            {
                                SkillName = res.SkillName,
                                Success = res.Success,
                                Summary = res.Summary,
                                OutputDetails = res.OutputDetails
                            });
                        }
                    }
                }

                // 2. Processa FastFlags changes
                if (jsonRoot.TryGetProperty("changes", out var changesProp) && changesProp.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in changesProp.EnumerateArray())
                    {
                        var sid = item.TryGetProperty("settingId", out var sProp) ? sProp.GetString() : null;
                        if (string.IsNullOrWhiteSpace(sid)) continue;
                        var reason = item.TryGetProperty("reason", out var rProp) ? rProp.GetString() ?? "" : "";
                        var type = item.TryGetProperty("type", out var tProp) ? tProp.GetString() : null;
                        var valElement = item.TryGetProperty("value", out var vProp) ? vProp.Clone() : default;

                        recommendations.Add(new NoozyAiRecommendation
                        {
                            SettingId = sid,
                            Value = valElement,
                            Reason = reason,
                            Type = type
                        });
                    }
                }
                cleanMessage = rawContent.Replace(jsonMatch.Value, "").Trim();
            }
            catch { }
        }

        // 3. Fallback de intencao direta do usuario para skills
        if (Services != null)
        {
            var lowerMsg = message.ToLowerInvariant();
            var detectedSkills = new List<string>();

            if ((lowerMsg.Contains("limp") && lowerMsg.Contains("cache")) || lowerMsg.Contains("clean cache"))
                detectedSkills.Add("clean_roblox_cache");
            if (lowerMsg.Contains("ping") || lowerMsg.Contains("servidor") || lowerMsg.Contains("latencia"))
                detectedSkills.Add("ping_roblox_servers");
            if (lowerMsg.Contains("fecha") && lowerMsg.Contains("roblox") || lowerMsg.Contains("travado") || lowerMsg.Contains("mata o roblox"))
                detectedSkills.Add("kill_stuck_roblox");
            if (lowerMsg.Contains("checa o roblox") || lowerMsg.Contains("verifica o roblox") || lowerMsg.Contains("status do roblox"))
                detectedSkills.Add("check_roblox");
            if (lowerMsg.Contains("testa fps") || lowerMsg.Contains("testar fps") || lowerMsg.Contains("medir fps"))
                detectedSkills.Add("test_robloxfps");

            foreach (var dSkill in detectedSkills)
            {
                if (!executedSkills.Any(s => s.SkillName.Equals(dSkill, StringComparison.OrdinalIgnoreCase)))
                {
                    var res = await AiSkillExecutionService.ExecuteAsync(dSkill, null, Services);
                    executedSkills.Add(new NoozyAiExecutedSkill
                    {
                        SkillName = res.SkillName,
                        Success = res.Success,
                        Summary = res.Summary,
                        OutputDetails = res.OutputDetails
                    });
                }
            }
        }

        return new NoozyAiChatResponse
        {
            Status = "answer",
            Action = "answer",
            Message = cleanMessage,
            Changes = recommendations,
            ExecutedSkills = executedSkills,
            RemainingToday = 50
        };
    }

    public void Dispose() => _httpClient?.Dispose();

    private string CurrentValue(string id) => id switch
    {
        "target_fps" => _settings.Current.TargetFps.ToString(CultureInfo.InvariantCulture),
        "texture_quality" => ReadFlagInt("DFIntTextureQualityOverride", 2).ToString(CultureInfo.InvariantCulture),
        "mesh_quality" => ReadFlagInt("DFIntCSGLevelOfDetailSwitchingDistance", 1500).ToString(CultureInfo.InvariantCulture),
        "msaa" => ReadFlagInt("FIntDebugForceMSAASamples", 2).ToString(CultureInfo.InvariantCulture),
        "renderer" => RendererValue(),
        "preserve_dpi" => CurrentBoolFlag("DFFlagDisableDPIScale").ToString().ToLowerInvariant(),
        "reduce_post_fx" => CurrentBoolFlag("FFlagDisablePostFx").ToString().ToLowerInvariant(),
        "gray_sky" => CurrentBoolFlag("FFlagDebugSkyGray").ToString().ToLowerInvariant(),
        "graphics_preset" => CurrentGraphicsPreset(),
        _ => string.Empty
    };

    private string RendererValue()
    {
        if (CurrentBoolFlag("FFlagDebugGraphicsPreferD3D11")) return "DirectX 11";
        if (CurrentBoolFlag("FFlagDebugGraphicsPreferVulkan")) return "Vulkan";
        if (CurrentBoolFlag("FFlagDebugGraphicsPreferOpenGL")) return "OpenGL";
        return "Automático";
    }

    private string CurrentGraphicsPreset()
    {
        var texture = ReadFlagInt("DFIntTextureQualityOverride", 2);
        var mesh = ReadFlagInt("DFIntCSGLevelOfDetailSwitchingDistance", 1500);
        var msaa = ReadFlagInt("FIntDebugForceMSAASamples", 2);
        if (texture == 1 && mesh == 250 && msaa == 0) return "Desempenho";
        if (texture == 3 && mesh == 5000 && msaa == 4) return "Qualidade";
        if (texture == 2 && mesh == 1500 && msaa == 2) return "Equilibrado";
        return "Personalizado";
    }

    private int ReadFlagInt(string name, int fallback) =>
        int.TryParse(_fastFlags.Flags.FirstOrDefault(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : fallback;

    private bool CurrentBoolFlag(string name)
    {
        var flag = _fastFlags.Flags.FirstOrDefault(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        return flag?.Enabled == true && bool.TryParse(flag.Value, out var value) && value;
    }

    private static int ReadInt(string id, int fallback, IReadOnlyDictionary<string, string> values) =>
        values.TryGetValue(id, out var value) && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : fallback;

    private static string ReadString(string id, string fallback, IReadOnlyDictionary<string, string> values) => values.TryGetValue(id, out var value) ? value : fallback;

    private static bool ReadBool(string id, bool fallback, IReadOnlyDictionary<string, string> values) =>
        values.TryGetValue(id, out var value) && bool.TryParse(value, out var parsed) ? parsed : fallback;

    private static NoozyAiChatResponse ValidateResponse(NoozyAiChatResponse response)
    {
        response.Status = "ok";
        response.Message = Limit(response.Message, 4000);
        response.Action = response.Action is "answer" or "explain_setting" or "suggest_settings" or "diagnose_performance" ? response.Action : "answer";
        response.Changes = (response.Changes ?? []).Take(15).Where(item => item is not null).Where(item =>
            NoozyAiCatalog.TryNormalizeRecommendation(item.SettingId, item.Value, out var normalized, out _, out var type, out _) &&
            (item.Value = JsonSerializer.SerializeToElement(normalized, JsonOptions)).ValueKind != JsonValueKind.Undefined &&
            (item.Type = type) != null).ToList();
        foreach (var change in response.Changes) change.Reason = Limit(change.Reason, 600);
        return response;
    }

    private static (string? Code, string? Message, string? RequestId) ParseError(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            var code = root.TryGetProperty("code", out var codeNode) ? codeNode.GetString() : null;
            var message = root.TryGetProperty("message", out var messageNode) ? messageNode.GetString() : null;
            var requestId = root.TryGetProperty("requestId", out var requestIdNode) ? requestIdNode.GetString() : null;
            return (code, message, requestId);
        }
        catch (JsonException) { return (null, null, null); }
    }

    private static string SafeLogValue(string? value) => new((value ?? string.Empty)
        .Where(character => char.IsLetterOrDigit(character) || character is '-' or '_' or '.')
        .Take(80)
        .ToArray());

    private static string FriendlyStatus(System.Net.HttpStatusCode status) => status switch
    {
        System.Net.HttpStatusCode.BadRequest => "A solicitação da Noozy AI não foi aceita.",
        System.Net.HttpStatusCode.TooManyRequests => "Aguarde um pouco antes de enviar outra mensagem.",
        System.Net.HttpStatusCode.ServiceUnavailable => "A Noozy AI está indisponível no momento.",
        _ => "Não foi possível concluir a solicitação da Noozy AI."
    };

    private static string Limit(string? value, int maximum)
    {
        var text = value?.Trim() ?? string.Empty;
        return text.Length <= maximum ? text : text[..maximum];
    }
}

public sealed record NoozyAiResult(bool IsSuccess, bool IsCancelled, string Code, string Message, NoozyAiChatResponse? Response, bool IsLocalFallback = false)
{
    public static NoozyAiResult Successful(NoozyAiChatResponse response, bool isLocalFallback = false) => new(true, false, "ok", response.Message, response, isLocalFallback);
    public static NoozyAiResult Failure(string code, string message) => new(false, false, code, message, null, false);
    public static NoozyAiResult Cancelled() => new(false, true, "cancelled", "Solicitação cancelada.", null, false);
}
