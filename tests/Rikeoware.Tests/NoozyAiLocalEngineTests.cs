using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Rikeoware.Ai.Contracts;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class NoozyAiLocalEngineTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly LogService _log;
    private readonly HardwareInfoService _hardware;
    private readonly NoozyAiLocalEngine _engine;

    public NoozyAiLocalEngineTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "NoozyAiTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
        _log = new LogService();
        _hardware = new HardwareInfoService(_log);
        _engine = new NoozyAiLocalEngine(_hardware);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDirectory))
            {
                Directory.Delete(_tempDirectory, true);
            }
        }
        catch { }
    }

    [Fact]
    public void GenerateResponse_AutoTune_ReturnsValidRecommendations()
    {
        var context = new NoozyAiContext();
        var response = _engine.GenerateResponse("Faça o Auto-Tune Inteligente para o meu computador.", context);

        Assert.NotNull(response);
        Assert.Equal("suggest_settings", response.Action);
        Assert.NotEmpty(response.Changes);
        Assert.Contains("Auto-Tune", response.Message);

        foreach (var change in response.Changes)
        {
            Assert.True(
                NoozyAiCatalog.TryNormalizeRecommendation(change.SettingId, change.Value, out _, out _, out _, out _),
                $"Recomendação inválida no catálogo: {change.SettingId}");
        }
    }

    [Fact]
    public void GenerateResponse_PotatoMode_ReturnsExtremePerformanceFlags()
    {
        var context = new NoozyAiContext();
        var response = _engine.GenerateResponse("quero modo batata pc fraco", context);

        Assert.NotNull(response);
        Assert.Equal("suggest_settings", response.Action);
        Assert.Contains(response.Changes, c => c.SettingId == "FIntRenderShadowIntensity");
        Assert.Contains(response.Changes, c => c.SettingId == "DFIntTextureQualityOverride");
        Assert.Contains(response.Changes, c => c.SettingId == "FFlagDisablePostFx");
    }

    [Fact]
    public void GenerateResponse_FpsBoost_ReturnsTaskSchedulerAndCodegen()
    {
        var context = new NoozyAiContext();
        var response = _engine.GenerateResponse("como aumentar fps e fluidez no roblox", context);

        Assert.NotNull(response);
        Assert.Equal("suggest_settings", response.Action);
        Assert.Contains(response.Changes, c => c.SettingId == "DFIntTaskSchedulerTargetFps");
        Assert.Contains(response.Changes, c => c.SettingId == "FFlagLuauCodegen");
    }

    [Fact]
    public void GenerateResponse_NetworkPing_ReturnsRakNetBuffer()
    {
        var context = new NoozyAiContext();
        var response = _engine.GenerateResponse("como diminuir o ping e a latencia de rede", context);

        Assert.NotNull(response);
        Assert.Equal("suggest_settings", response.Action);
        Assert.Contains(response.Changes, c => c.SettingId == "FIntRakNetResendBufferArrayLength");
    }

    [Fact]
    public void GenerateResponse_FlagExplanation_ReturnsClearDescription()
    {
        var context = new NoozyAiContext();
        var response = _engine.GenerateResponse("o que faz a flag FFlagDebugSkyGray?", context);

        Assert.NotNull(response);
        Assert.Equal("explain_setting", response.Action);
        Assert.Contains("FFlagDebugSkyGray", response.Message);
    }

    [Fact]
    public async Task NoozyAiService_SendAsync_WhenRemoteOffline_SeamlesslyFallsBackToLocal()
    {
        var prevEnv = Environment.GetEnvironmentVariable("NOOZY_AI_BACKEND_URL");
        Environment.SetEnvironmentVariable("NOOZY_AI_BACKEND_URL", "http://127.0.0.1:1/offline");
        try
        {
            var json = new JsonFileService();
            var settings = new SettingsService(json, _log, Path.Combine(_tempDirectory, "settings.json"));
            var fastFlags = new FastFlagService(json, _log, Path.Combine(_tempDirectory, "user_flags.json"));
            var mem = new MemoryService(_log);
            var backup = new BackupService(_log);
            var history = new ChangeHistoryService(_log);
            var recovery = new CrashRecoveryService(json, _log);
            var opt = new ProcessOptimizationService(_log, settings);
            var audit = new SessionAuditService(_log);
            var roblox = new RobloxService(_log, mem, backup, history, recovery, settings, optimization: opt, audit: audit);
            var fps = new FpsService();
            var engineSettings = new EngineSettingsService(fastFlags, roblox, fps, settings, _log);

            using var aiService = new NoozyAiService(settings, fastFlags, engineSettings, _log, _hardware);

            var result = await aiService.SendAsync(
                "como melhorar fps",
                [],
                "dashboard",
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.NotNull(result.Response);
            Assert.True(result.IsLocalFallback);
            Assert.NotEmpty(result.Response.Changes);
        }
        finally
        {
            Environment.SetEnvironmentVariable("NOOZY_AI_BACKEND_URL", prevEnv);
        }
    }
}
