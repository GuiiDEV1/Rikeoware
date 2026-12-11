using System;
using System.IO;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class PersistenceModeTests
{
    [Fact]
    public void AppSettingsDefaultsToHeapImmunity()
    {
        var settings = new AppSettings();
        Assert.Equal(FlagPersistenceMode.HeapImmunity, settings.PersistenceMode);
        Assert.True(settings.DfLock);
        Assert.False(settings.SafeMode);
        Assert.False(settings.EnforceAllFlags);
        Assert.Equal(5, settings.WatchdogInterval);
    }

    [Fact]
    public void LegacyJsonWithSafeModeInfersJsonOnly()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var tempFile = Path.Combine(Path.GetTempPath(), $"noozy_test_pm_{Guid.NewGuid():N}.json");

        try
        {
            File.WriteAllText(tempFile, "{\"safe_mode\": true, \"enforce_all_flags\": false, \"df_lock\": false}");
            var service = new SettingsService(json, log, tempFile);
            service.Load();

            Assert.Equal(FlagPersistenceMode.JsonOnly, service.Current.PersistenceMode);
            Assert.True(service.Current.SafeMode);
            Assert.False(service.Current.DfLock);
            Assert.False(service.Current.EnforceAllFlags);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void LegacyJsonWithEnforceAllFlagsAndNoDfLockInfersWatchdog()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var tempFile = Path.Combine(Path.GetTempPath(), $"noozy_test_pm_{Guid.NewGuid():N}.json");

        try
        {
            File.WriteAllText(tempFile, "{\"safe_mode\": false, \"enforce_all_flags\": true, \"df_lock\": false}");
            var service = new SettingsService(json, log, tempFile);
            service.Load();

            Assert.Equal(FlagPersistenceMode.Watchdog, service.Current.PersistenceMode);
            Assert.False(service.Current.SafeMode);
            Assert.False(service.Current.DfLock);
            Assert.True(service.Current.EnforceAllFlags);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void LegacyJsonWithEnforceAllFlagsAndDfLockInfersHybrid()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var tempFile = Path.Combine(Path.GetTempPath(), $"noozy_test_pm_{Guid.NewGuid():N}.json");

        try
        {
            File.WriteAllText(tempFile, "{\"safe_mode\": false, \"enforce_all_flags\": true, \"df_lock\": true}");
            var service = new SettingsService(json, log, tempFile);
            service.Load();

            Assert.Equal(FlagPersistenceMode.Hybrid, service.Current.PersistenceMode);
            Assert.False(service.Current.SafeMode);
            Assert.True(service.Current.DfLock);
            Assert.True(service.Current.EnforceAllFlags);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void LegacyJsonWithDfLockOnlyInfersHeapImmunity()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var tempFile = Path.Combine(Path.GetTempPath(), $"noozy_test_pm_{Guid.NewGuid():N}.json");

        try
        {
            File.WriteAllText(tempFile, "{\"safe_mode\": false, \"enforce_all_flags\": false, \"df_lock\": true}");
            var service = new SettingsService(json, log, tempFile);
            service.Load();

            Assert.Equal(FlagPersistenceMode.HeapImmunity, service.Current.PersistenceMode);
            Assert.False(service.Current.SafeMode);
            Assert.True(service.Current.DfLock);
            Assert.False(service.Current.EnforceAllFlags);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Theory]
    [InlineData(0, FlagPersistenceMode.HeapImmunity)]
    [InlineData(1, FlagPersistenceMode.Watchdog)]
    [InlineData(2, FlagPersistenceMode.Hybrid)]
    [InlineData(3, FlagPersistenceMode.JsonOnly)]
    public void JsonWithNumericPersistenceModeParsesCorrectly(int numericMode, FlagPersistenceMode expected)
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var tempFile = Path.Combine(Path.GetTempPath(), $"noozy_test_pm_{Guid.NewGuid():N}.json");

        try
        {
            File.WriteAllText(tempFile, $"{{\"persistence_mode\": {numericMode}}}");
            var service = new SettingsService(json, log, tempFile);
            service.Load();

            Assert.Equal(expected, service.Current.PersistenceMode);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Theory]
    [InlineData("HeapImmunity", FlagPersistenceMode.HeapImmunity)]
    [InlineData("Watchdog", FlagPersistenceMode.Watchdog)]
    [InlineData("Hybrid", FlagPersistenceMode.Hybrid)]
    [InlineData("JsonOnly", FlagPersistenceMode.JsonOnly)]
    public void JsonWithStringPersistenceModeParsesCorrectly(string stringMode, FlagPersistenceMode expected)
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var tempFile = Path.Combine(Path.GetTempPath(), $"noozy_test_pm_{Guid.NewGuid():N}.json");

        try
        {
            File.WriteAllText(tempFile, $"{{\"persistence_mode\": \"{stringMode}\"}}");
            var service = new SettingsService(json, log, tempFile);
            service.Load();

            Assert.Equal(expected, service.Current.PersistenceMode);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void SettingsRoundTripPreservesPersistenceModeAndWatchdogInterval()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var tempFile = Path.Combine(Path.GetTempPath(), $"noozy_test_pm_{Guid.NewGuid():N}.json");

        try
        {
            var service = new SettingsService(json, log, tempFile);
            service.Current.PersistenceMode = FlagPersistenceMode.Hybrid;
            service.Current.WatchdogInterval = 15;
            service.Save();

            var reloaded = new SettingsService(json, log, tempFile);
            reloaded.Load();

            Assert.Equal(FlagPersistenceMode.Hybrid, reloaded.Current.PersistenceMode);
            Assert.Equal(15, reloaded.Current.WatchdogInterval);
            Assert.True(reloaded.Current.DfLock);
            Assert.False(reloaded.Current.SafeMode);
            Assert.True(reloaded.Current.EnforceAllFlags);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void FallbackWatchdogCanBeActivatedIndependently()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var tempFile = Path.Combine(Path.GetTempPath(), $"noozy_test_pm_{Guid.NewGuid():N}.json");

        try
        {
            var settings = new SettingsService(json, log, tempFile);
            settings.Current.PersistenceMode = FlagPersistenceMode.HeapImmunity;

            using var memory = new MemoryService(log);
            var backup = new BackupService(log);
            var roblox = new RobloxService(log, memory, backup);
            var flags = new FastFlagService(json, log, Path.Combine(Path.GetTempPath(), $"noozy_flags_{Guid.NewGuid():N}.json"));

            using var watchdog = new WatchdogService(log, settings, flags, roblox);

            Assert.False(watchdog.IsFallbackActive);
            watchdog.ActivateFallbackWatchdog();
            Assert.True(watchdog.IsFallbackActive);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void HasRobloxWindowCreatedReturnsFalseForInvalidPid()
    {
        Assert.False(WatchdogService.HasRobloxWindowCreated(0));
        Assert.False(WatchdogService.HasRobloxWindowCreated(-1));
    }

    [Theory]
    [InlineData(true, false, false, FlagPersistenceMode.JsonOnly)]
    [InlineData(false, true, false, FlagPersistenceMode.Watchdog)]
    [InlineData(false, true, true, FlagPersistenceMode.Hybrid)]
    [InlineData(false, false, true, FlagPersistenceMode.HeapImmunity)]
    public void ImportLegacyProfileInfersPersistenceModeCorrectly(bool safeMode, bool enforceAll, bool dfLock, FlagPersistenceMode expected)
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var tempSettings = Path.Combine(Path.GetTempPath(), $"noozy_test_settings_{Guid.NewGuid():N}.json");
        var tempProfile = Path.Combine(Path.GetTempPath(), $"noozy_test_profile_{Guid.NewGuid():N}.json");

        try
        {
            var profileJson = $"{{\"format\":\"rikeoware-profile\",\"settings\":{{\"safe_mode\":{safeMode.ToString().ToLower()},\"enforce_all_flags\":{enforceAll.ToString().ToLower()},\"df_lock\":{dfLock.ToString().ToLower()}}}}}";
            File.WriteAllText(tempProfile, profileJson);

            var service = new SettingsService(json, log, tempSettings);
            var result = service.ImportProfile(tempProfile);

            Assert.True(result.Success);
            Assert.Equal(expected, service.Current.PersistenceMode);
        }
        finally
        {
            if (File.Exists(tempSettings)) File.Delete(tempSettings);
            if (File.Exists(tempProfile)) File.Delete(tempProfile);
        }
    }

    [Fact]
    public void ApplyLiveFlagsAndScanHeapReturnsTupleWithSkipped()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);
        var backup = new BackupService(log);
        var roblox = new RobloxService(log, memory, backup);

        var flags = new List<FastFlag>
        {
            new() { Name = "DFIntCustomNonExistentFlag", Value = "123", Type = "int", Enabled = true }
        };

        var (written, skipped, locked) = roblox.ApplyLiveFlagsAndScanHeap(0, flags, dfLock: true);
        Assert.Equal(0, written);
        Assert.Equal(0, skipped);
        Assert.Equal(0, locked);
    }
}
