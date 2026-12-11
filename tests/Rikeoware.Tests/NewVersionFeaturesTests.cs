using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class NewVersionFeaturesTests
{
    [Fact]
    public void GameProfilesRepository_PresetsAreValidAndPresent()
    {
        Assert.NotEmpty(GameProfilesRepository.Presets);
        var expectedKeys = new[] { "bluelock", "rivals", "bloxfruits", "dahood" };

        foreach (var key in expectedKeys)
        {
            var match = GameProfilesRepository.Presets.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(match);
            Assert.NotEmpty(match.DisplayName);
            Assert.NotEmpty(match.Description);
            Assert.NotEmpty(match.Flags);
            Assert.True(match.Flags.ContainsKey("DFIntTaskSchedulerTargetFps"));
        }
    }

    [Fact]
    public void AudioFeedbackService_DoesNotThrow()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "noozy_audio_test_" + Guid.NewGuid());
        Directory.CreateDirectory(tempDir);
        try
        {
            var json = new JsonFileService();
            using var log = new LogService();
            var settings = new SettingsService(json, log, Path.Combine(tempDir, "settings.json"));
            var audio = new AudioFeedbackService(settings, log);

            settings.Current.SoundEffectsEnabled = true;
            audio.PlaySuccessChime();
            audio.PlayRepairChime();

            settings.Current.SoundEffectsEnabled = false;
            audio.PlaySuccessChime();
            audio.PlayRepairChime();
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void CrashGuardService_TracksProcessSafely()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "noozy_guard_test_" + Guid.NewGuid());
        Directory.CreateDirectory(tempDir);
        try
        {
            var json = new JsonFileService();
            using var log = new LogService();
            var settings = new SettingsService(json, log, Path.Combine(tempDir, "settings.json"));
            using var crashGuard = new CrashGuardService(log, settings);

            crashGuard.RegisterProcessStart(99999);
            settings.Current.CrashGuardEnabled = false;
            var handled = crashGuard.CheckAndHandleProcessExit(99999, [], null!);
            Assert.False(handled);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void GameProfilesRepository_ApplyPreset_UpdatesFlagsAndSaves()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "noozy_preset_test_" + Guid.NewGuid());
        Directory.CreateDirectory(tempDir);
        try
        {
            var json = new JsonFileService();
            using var log = new LogService();
            var settings = new SettingsService(json, log, Path.Combine(tempDir, "settings.json"));
            using var mem = new MemoryService(log);
            var backup = new BackupService(log);
            var flags = new FastFlagService(json, log, Path.Combine(tempDir, "flags.json"));
            var roblox = new RobloxService(log, mem, backup);
            var audio = new AudioFeedbackService(settings, log);

            var success = GameProfilesRepository.ApplyPreset("bluelock", flags, roblox, audio);
            Assert.True(success);

            var targetFps = flags.Flags.FirstOrDefault(f => f.Name.Equals("DFIntTaskSchedulerTargetFps", StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(targetFps);
            Assert.Equal("240", targetFps.Value);

            var physicsRate = flags.Flags.FirstOrDefault(f => f.Name.Equals("DFIntS2PhysicsSenderRate", StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(physicsRate);
            Assert.Equal("20", physicsRate.Value);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void ThemeService_PalettesAreValidAndApplyCorrectly()
    {
        Assert.NotEmpty(ThemeService.AvailablePalettes);
        var expectedThemes = new[] { "Violet", "Emerald", "Cyan", "Crimson" };
        foreach (var t in expectedThemes)
        {
            Assert.True(ThemeService.AvailablePalettes.ContainsKey(t));
        }

        var tempDir = Path.Combine(Path.GetTempPath(), "noozy_theme_test_" + Guid.NewGuid());
        Directory.CreateDirectory(tempDir);
        try
        {
            var json = new JsonFileService();
            using var log = new LogService();
            var settings = new SettingsService(json, log, Path.Combine(tempDir, "settings.json"));
            var themeService = new ThemeService(settings, log);

            themeService.InitializeTheme();
            var applied = themeService.ApplyAccentTheme("Emerald", save: true);
            Assert.True(applied);
            Assert.Equal("Emerald", settings.Current.Accent);

            ThemeService.Apply(settings.Current);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task AiSkillExecutionService_SkillsExecuteCorrectly()
    {
        Assert.NotEmpty(AiSkillExecutionService.AvailableSkills);
        Assert.True(AiSkillExecutionService.AvailableSkills.Count >= 10);

        var services = new AppServices();

        var checkResult = await AiSkillExecutionService.ExecuteAsync("check_roblox", null, services);
        Assert.True(checkResult.Success);
        Assert.NotEmpty(checkResult.Summary);

        var fpsResult = await AiSkillExecutionService.ExecuteAsync("test_robloxfps", null, services);
        Assert.True(fpsResult.Success);
        Assert.NotEmpty(fpsResult.Summary);

        var diagResult = await AiSkillExecutionService.ExecuteAsync("diagnose_system", null, services);
        Assert.True(diagResult.Success);
        Assert.NotEmpty(diagResult.Summary);

        var cacheResult = await AiSkillExecutionService.ExecuteAsync("clean_roblox_cache", null, services);
        Assert.True(cacheResult.Success);
        Assert.NotEmpty(cacheResult.Summary);

        var presetResult = await AiSkillExecutionService.ExecuteAsync("apply_game_preset", new Dictionary<string, string> { ["game"] = "bluelock" }, services);
        Assert.True(presetResult.Success);
        Assert.Contains("Blue Lock", presetResult.Summary);

        var autoFixResult = await AiSkillExecutionService.ExecuteAsync("auto_fix_conflicts", null, services);
        Assert.True(autoFixResult.Success);
        Assert.NotEmpty(autoFixResult.Summary);
    }
}
