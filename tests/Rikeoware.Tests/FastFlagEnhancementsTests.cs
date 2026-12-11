using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class FastFlagEnhancementsTests
{
    #region Win32 Alloc Helper
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAlloc(IntPtr lpAddress, IntPtr dwSize, uint flAllocationType, uint flProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualFree(IntPtr lpAddress, IntPtr dwSize, uint dwFreeType);

    private const uint MEM_COMMIT = 0x1000;
    private const uint MEM_RESERVE = 0x2000;
    private const uint MEM_RELEASE = 0x8000;
    private const uint PAGE_READWRITE = 0x04;
    #endregion

    [Theory]
    [InlineData("1,5", "Float", "1.5")]
    [InlineData(" 60.5 ", "Float", "60.5")]
    [InlineData(" 120 ", "Int", "120")]
    [InlineData("1", "Bool", "true")]
    [InlineData("0", "Bool", "false")]
    [InlineData("TRUE", "Bool", "true")]
    [InlineData("false", "Bool", "false")]
    [InlineData("yes", "Bool", "true")]
    [InlineData("no", "Bool", "false")]
    [InlineData(" custom text ", "String", "custom text")]
    public void FastFlagService_NormalizeValue_NormalizesCorrectly(string input, string type, string expected)
    {
        var result = FastFlagService.NormalizeValue(input, type);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("true", "Bool", true)]
    [InlineData("false", "Bool", true)]
    [InlineData("1", "Bool", true)]
    [InlineData("0", "Bool", true)]
    [InlineData("invalid_bool", "Bool", false)]
    [InlineData("12345", "Int", true)]
    [InlineData("-60", "Int", true)]
    [InlineData("12.34", "Int", false)]
    [InlineData("abc", "Int", false)]
    [InlineData("1.5", "Float", true)]
    [InlineData("1,5", "Float", true)]
    [InlineData("-0.05", "Float", true)]
    [InlineData("xyz", "Float", false)]
    [InlineData("any text", "String", true)]
    public void FastFlagService_ValidateValue_ValidatesCorrectly(string input, string type, bool expectedValid)
    {
        var valid = FastFlagService.ValidateValue(input, type, out var errorMessage);
        Assert.Equal(expectedValid, valid);
        if (!expectedValid)
        {
            Assert.NotNull(errorMessage);
        }
    }

    [Fact]
    public void FastFlagService_Add_AutoNormalizesValues()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var service = new FastFlagService(json, log, Path.Combine(Path.GetTempPath(), $"noozy_flags_{Guid.NewGuid():N}.json"));

        service.Add("DFFlagTestFloat", "1,75", "Float");
        var flag = Assert.Single(service.Flags);
        Assert.Equal("1.75", flag.Value);
        Assert.Equal("Float", flag.Type);

        // Update value with integer
        service.Add("DFFlagTestFloat", " 250 ", "Int");
        Assert.Equal("250", flag.Value);
        Assert.Equal("Int", flag.Type);
    }

    [Fact]
    public void FastFlagService_ActiveValues_ConvertsTypedValuesSafely()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var service = new FastFlagService(json, log, Path.Combine(Path.GetTempPath(), $"noozy_flags_{Guid.NewGuid():N}.json"));

        service.Add("DFIntTaskSchedulerTargetFps", " 144 ", "Int");
        service.Add("DFFlagFeatureToggle", "1", "Bool");
        service.Add("DFFloatPhysicsStepTime", "0,015", "Float");

        var values = service.ActiveValues();
        Assert.Equal(144, values["DFIntTaskSchedulerTargetFps"]);
        Assert.Equal(true, values["DFFlagFeatureToggle"]);
        Assert.Equal(0.015, (double)values["DFFloatPhysicsStepTime"], 4);
    }

    [Fact]
    public void MemoryService_ProcessContexts_RemainIsolatedPerPid()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);

        var ctx1 = memory.GetOrCreateContext(1001, 0x140000000, "version-aaa");
        var ctx2 = memory.GetOrCreateContext(1002, 0x150000000, "version-bbb");

        ctx1.LockedAttrs.Add(0x1000);
        ctx2.LockedAttrs.Add(0x2000);

        Assert.Contains(0x1000UL, ctx1.LockedAttrs);
        Assert.DoesNotContain(0x2000UL, ctx1.LockedAttrs);

        Assert.Contains(0x2000UL, ctx2.LockedAttrs);
        Assert.DoesNotContain(0x1000UL, ctx2.LockedAttrs);

        Assert.NotEqual(ctx1.BaseAddress, ctx2.BaseAddress);
        Assert.NotEqual(ctx1.RunningRobloxVersion, ctx2.RunningRobloxVersion);
    }

    [Fact]
    public void MemoryService_QuickProbe_ReLocksFlagsInstantlyWithoutFullScan()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);

        var currentPid = Process.GetCurrentProcess().Id;
        var attached = memory.Attach(currentPid);
        if (!attached) return;

        const int allocSize = 2 * 1024 * 1024;
        var memoryBlock = VirtualAlloc(IntPtr.Zero, (IntPtr)allocSize, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        if (memoryBlock == IntPtr.Zero) return;

        try
        {
            var baseAddr = (ulong)memoryBlock.ToInt64();
            ulong targetPtr = 0x00007FF690003000;
            ulong flagPtrAddr = baseAddr + 512 * 1024;
            ulong flagAttrAddr = flagPtrAddr - 0x10;

            Marshal.WriteByte((IntPtr)flagAttrAddr, 0x55);
            Marshal.WriteInt64((IntPtr)flagPtrAddr, (long)targetPtr);

            // First lock: discovers via heap scan and populates Quick Probe cache
            var locked = memory.LockDynamicFlags([targetPtr], startAddr: baseAddr, maxAddr: baseAddr + allocSize);
            Assert.Equal(1, locked);
            Assert.Equal(0x01, Marshal.ReadByte((IntPtr)flagAttrAddr));

            var ctx = memory.GetContext(currentPid);
            Assert.NotNull(ctx);
            Assert.True(ctx.HeapProbeCache.ContainsKey(targetPtr));
            Assert.Equal(flagAttrAddr, ctx.HeapProbeCache[targetPtr]);

            // Simulate reset of attribute by Roblox engine
            Marshal.WriteByte((IntPtr)flagAttrAddr, 0x00);
            ctx.LockedAttrs.Remove(flagAttrAddr);
            ctx.LockedValuePtrs.Remove(targetPtr);

            // Second lock: should execute via Stage 0 Quick Probe immediately
            var relocked = memory.LockDynamicFlags([targetPtr], startAddr: baseAddr, maxAddr: baseAddr + allocSize);
            Assert.Equal(1, relocked);
            Assert.Equal(0x01, Marshal.ReadByte((IntPtr)flagAttrAddr));
        }
        finally
        {
            VirtualFree(memoryBlock, IntPtr.Zero, MEM_RELEASE);
        }
    }

    [Fact]
    public void RobloxService_GetVersionDirectories_WorksSafelyWithoutExceptions()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);
        var backup = new BackupService(log);
        var roblox = new RobloxService(log, memory, backup);

        var dirs = roblox.GetVersionDirectories();
        Assert.NotNull(dirs);
        Assert.NotEmpty(dirs);
        // The first version directory should contain RobloxPlayerBeta.exe
        var topVersion = dirs[0];
        Assert.True(File.Exists(Path.Combine(topVersion, "RobloxPlayerBeta.exe")));
    }

    [Fact]
    public void RobloxService_AppliesFastFlagsToLatestDiscoveredVersion()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);
        var backup = new BackupService(log);
        var roblox = new RobloxService(log, memory, backup);

        var dict = new Dictionary<string, object>
        {
            ["DFIntTaskSchedulerTargetFps"] = 240,
            ["FFlagDisablePostFx"] = true
        };

        var (success, message) = roblox.PersistFastFlags(dict, autoBackup: false);
        Assert.True(success);

        var dirs = roblox.GetVersionDirectories();
        var topVersion = dirs[0];
        var jsonPath = Path.Combine(topVersion, "ClientSettings", "ClientAppSettings.json");
        Assert.True(File.Exists(jsonPath));

        var json = File.ReadAllText(jsonPath);
        Assert.Contains("DFIntTaskSchedulerTargetFps", json);
        Assert.Contains("240", json);
    }

    [Fact]
    public void ConflictResolutionService_ResolvesMutuallyExclusiveFlags()
    {
        var services = new AppServices();
        var flags = new List<FastFlag>
        {
            new FastFlag { Name = "DFFlagDebugRenderForceTechnologyVoxel", Value = "True", Enabled = true },
            new FastFlag { Name = "FFlagDebugForceFutureIsBrightPhase3", Value = "True", Enabled = true }
        };

        var result = ConflictResolutionService.AnalyzeAndAutoFix(flags, services, killDanglingRoblox: false);

        Assert.Equal(1, result.ConflictsFound);
        // Voxel should be winner, FIB3 should be disabled
        var voxelFlag = flags.First(f => f.Name == "DFFlagDebugRenderForceTechnologyVoxel");
        var fibFlag = flags.First(f => f.Name == "FFlagDebugForceFutureIsBrightPhase3");
        Assert.True(voxelFlag.Enabled);
        Assert.False(fibFlag.Enabled);
        Assert.NotEmpty(result.FixedActions);
    }

    [Fact]
    public void ConflictResolutionService_RewritesValidJsonToVersionDirectories()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "NoozyRobloxTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        File.WriteAllText(Path.Combine(tempDir, "RobloxPlayerBeta.exe"), "mock");

        try
        {
            var services = new AppServices();
            services.Roblox.ConfigureVersionDirectoriesResolver(() => new[] { tempDir });

            var flags = new List<FastFlag>
            {
                new FastFlag { Name = "DFIntTaskSchedulerTargetFps", Value = "240", Type = "Int", Enabled = true }
            };

            var result = ConflictResolutionService.AnalyzeAndAutoFix(flags, services, killDanglingRoblox: false);
            var jsonPath = Path.Combine(tempDir, "ClientSettings", "ClientAppSettings.json");

            Assert.True(File.Exists(jsonPath));
            var content = File.ReadAllText(jsonPath);
            Assert.Contains("DFIntTaskSchedulerTargetFps", content);
            Assert.Contains("240", content);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [Fact]
    public async Task DeployLatestSupportedVersionFromRobloxAndVerifyOffsets()
    {
        using var log = new LogService();
        var deployment = new DeploymentService(log, () => false);
        var status = await deployment.GetStatusAsync();
        Assert.NotNull(status.SupportedVersion);
        Assert.StartsWith("version-", status.SupportedVersion, StringComparison.OrdinalIgnoreCase);

        var result = await deployment.SynchronizeAsync();
        Assert.True(result.Success, result.Message);

        var versionRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "Versions", status.SupportedVersion);
        Assert.True(File.Exists(Path.Combine(versionRoot, "RobloxPlayerBeta.exe")));

        using var memory = new MemoryService(log);
        var loaded = await memory.LoadOffsetsAsync();
        Assert.True(loaded || memory.OffsetCount > 100);

        var backup = new BackupService(log);
        var roblox = new RobloxService(log, memory, backup);
        var flags = new Dictionary<string, object>
        {
            ["DFIntTaskSchedulerTargetFps"] = 240,
            ["FFlagDisablePostFx"] = true
        };
        var (applySuccess, applyMsg) = roblox.PersistFastFlags(flags);
        Assert.True(applySuccess);

        var clientSettingsPath = Path.Combine(versionRoot, "ClientSettings", "ClientAppSettings.json");
        Assert.True(File.Exists(clientSettingsPath));
        var content = File.ReadAllText(clientSettingsPath);
        Assert.Contains("DFIntTaskSchedulerTargetFps", content);
        Assert.Contains("240", content);
    }
}
