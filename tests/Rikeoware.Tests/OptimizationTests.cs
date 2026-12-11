using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class OptimizationTests
{
    [Fact]
    public void HasConnectionEventKeywordIdentifiesAllValidEvents()
    {
        var method = typeof(RobloxLogService).GetMethod("HasConnectionEventKeyword", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);

        Func<string, bool> check = line => (bool)method.Invoke(null, [line])!;

        // True for relevant events
        Assert.True(check("2026-09-10T12:00:00Z [FLog::Output] Joining game 'abcd1234-1234-5678-90ab-1234567890ab' place 10449761463"));
        Assert.True(check("2026-09-10T12:00:01Z [FLog::Output] game_join_loadtime placeid: 10449761463 universeid: 3805171129"));
        Assert.True(check("2026-09-10T12:00:02Z [FLog::Output] Connecting to 128.116.45.10:50000"));
        Assert.True(check("2026-09-10T12:00:03Z [FLog::Output] Connection accepted from 128.116.45.10|50000"));
        Assert.True(check("2026-09-10T12:00:04Z [FLog::Output] Connected to server at 128.116.45.10:50000"));
        Assert.True(check("2026-09-10T12:00:05Z [FLog::Output] Entered play session"));
        Assert.True(check("2026-09-10T12:00:06Z [FLog::Output] setStage: (stage:UGCGame)"));
        Assert.True(check("2026-09-10T12:00:07Z [FLog::Output] leaveUGCGameInternal"));
        Assert.True(check("2026-09-10T12:00:08Z [FLog::Output] SessionTransitionFSM] Tearing down"));
        Assert.True(check("2026-09-10T12:00:09Z [FLog::Output] Client:Disconnect"));
        Assert.True(check("2026-09-10T12:00:10Z [FLog::Output] setStage: (stage:None)"));

        // False for normal rendering / audio / frame noise
        Assert.False(check("2026-09-10T12:00:00Z [FLog::Output] Initializing Direct3D11 rendering backend"));
        Assert.False(check("2026-09-10T12:00:01Z [FLog::Output] Audio device initialized: Realtek Audio"));
        Assert.False(check("2026-09-10T12:00:02Z [FLog::Output] Asset preloading 45 textures completed"));
        Assert.False(check("2026-09-10T12:00:03Z [FLog::Output] Physics step 60.00 FPS frametime 16.6ms"));
    }

    [Fact]
    public void ReadIncrementalLinesDetectsAppendedLinesWithoutReparsingEntireFile()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"roblox_test_log_{Guid.NewGuid():N}.log");
        try
        {
            var initialJobId = "11111111-2222-3333-4444-555555555555";
            var secondJobId = "99999999-8888-7777-6666-555555555555";

            // Initial log lines
            File.WriteAllText(tempFile,
                "2026-09-10T12:00:00Z [FLog::Output] RobloxPlayerBeta start\n" +
                $"2026-09-10T12:00:01Z [FLog::Output] Joining game '{initialJobId}' place 10449761463\n" +
                "2026-09-10T12:00:02Z [FLog::Output] Connecting to 128.116.45.10:50000\n" +
                "2026-09-10T12:00:03Z [FLog::Output] Connected to server at 128.116.45.10:50000\n" +
                "2026-09-10T12:00:04Z [FLog::Output] Entered play session\n");

            var parseMethod = typeof(RobloxLogService).GetMethod("Parse", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(parseMethod);

            object[] args = [new FileInfo(tempFile), 0L];
            var candidate = parseMethod.Invoke(null, args);
            Assert.NotNull(candidate);
            var initialOffset = (long)args[1];
            Assert.True(initialOffset > 0);

            var placeProp = candidate.GetType().GetProperty("PlaceId");
            Assert.Equal("10449761463", placeProp?.GetValue(candidate));

            // Now append a teleport / new game join
            File.AppendAllText(tempFile,
                $"2026-09-10T12:10:00Z [FLog::Output] Joining game '{secondJobId}' place 189707\n" +
                "2026-09-10T12:10:01Z [FLog::Output] Connecting to 10.0.0.1:60000\n" +
                "2026-09-10T12:10:02Z [FLog::Output] Connected to server at 10.0.0.1:60000\n" +
                "2026-09-10T12:10:03Z [FLog::Output] Entered play session\n");

            var incrementalMethod = typeof(RobloxLogService).GetMethod("ReadIncrementalLines", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(incrementalMethod);

            var result = incrementalMethod.Invoke(null, [tempFile, initialOffset, candidate]);
            Assert.NotNull(result);

            var item1Prop = result.GetType().GetField("Item1") ?? (MemberInfo)result.GetType().GetProperty("Candidate")!;
            var newCandidate = item1Prop is FieldInfo f ? f.GetValue(result) : ((PropertyInfo)item1Prop).GetValue(result);
            Assert.NotNull(newCandidate);

            var newPlace = newCandidate.GetType().GetProperty("PlaceId")?.GetValue(newCandidate);
            Assert.Equal("189707", newPlace);

            var newJob = newCandidate.GetType().GetProperty("JobId")?.GetValue(newCandidate);
            Assert.Equal(secondJobId, newJob);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void ReadIncrementalLines_ResetsUniverseAndHandlesLeave()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"noozy_test_log_{Guid.NewGuid():N}.log");
        try
        {
            File.WriteAllText(tempFile,
                "2026-09-14T12:00:00Z [FLog::GameJoinLoadTime] Report game_join_loadtime: placeid:11111, join_time:0.5, universeid:22222\n" +
                "2026-09-14T12:00:01Z [FLog::SessionTransitionFSM] Entered play session.\n");

            var incrementalMethod = typeof(RobloxLogService).GetMethod("ReadIncrementalLines", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(incrementalMethod);

            var result = incrementalMethod.Invoke(null, [tempFile, 0L, null]);
            Assert.NotNull(result);

            var item1Prop = result.GetType().GetField("Item1") ?? (MemberInfo)result.GetType().GetProperty("Candidate")!;
            var candidate = item1Prop is FieldInfo f ? f.GetValue(result) : ((PropertyInfo)item1Prop).GetValue(result);
            Assert.NotNull(candidate);
            Assert.Equal("11111", candidate.GetType().GetProperty("PlaceId")?.GetValue(candidate));
            Assert.Equal("22222", candidate.GetType().GetProperty("UniverseId")?.GetValue(candidate));
            Assert.Equal(true, candidate.GetType().GetProperty("InGame")?.GetValue(candidate));

            var offsetProp = result.GetType().GetField("Item2") ?? (MemberInfo)result.GetType().GetProperty("NewOffset")!;
            var offset = (long)(offsetProp is FieldInfo f2 ? f2.GetValue(result)! : ((PropertyInfo)offsetProp).GetValue(result)!);

            // User leaves game
            File.AppendAllText(tempFile, "2026-09-14T12:05:00Z [FLog::SingleSurfaceApp] leaveUGCGameInternal\n");
            result = incrementalMethod.Invoke(null, [tempFile, offset, candidate]);
            candidate = item1Prop is FieldInfo f3 ? f3.GetValue(result) : ((PropertyInfo)item1Prop).GetValue(result);
            Assert.NotNull(candidate);
            Assert.Equal(false, candidate.GetType().GetProperty("InGame")?.GetValue(candidate));

            offset = (long)(offsetProp is FieldInfo f4 ? f4.GetValue(result)! : ((PropertyInfo)offsetProp).GetValue(result)!);

            // User joins another game with placeOnly (e.g. no universeid line yet)
            File.AppendAllText(tempFile, "2026-09-14T12:10:00Z [FLog::Output] Joining game 'abc' place 33333\n");
            result = incrementalMethod.Invoke(null, [tempFile, offset, candidate]);
            candidate = item1Prop is FieldInfo f5 ? f5.GetValue(result) : ((PropertyInfo)item1Prop).GetValue(result);
            Assert.NotNull(candidate);
            Assert.Equal("33333", candidate.GetType().GetProperty("PlaceId")?.GetValue(candidate));
            // UniverseId must be reset to null instead of inheriting 22222 from the previous game!
            Assert.Null(candidate.GetType().GetProperty("UniverseId")?.GetValue(candidate));
            Assert.Equal(true, candidate.GetType().GetProperty("InGame")?.GetValue(candidate));
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void LruCacheEvictsLeastRecentlyUsedCorrectly()
    {
        var cache = new LruCache<string, int>(3);

        cache.Set("item1", 1);
        cache.Set("item2", 2);
        cache.Set("item3", 3);
        Assert.Equal(3, cache.Count);

        // Access item1 to make it most recently used
        Assert.True(cache.TryGetValue("item1", out var v1));
        Assert.Equal(1, v1);

        // Add item4 -> capacity exceeded, item2 should be evicted (item1 was recently accessed, item3 was inserted later)
        cache.Set("item4", 4);
        Assert.Equal(3, cache.Count);
        Assert.False(cache.ContainsKey("item2"));
        Assert.True(cache.ContainsKey("item1"));
        Assert.True(cache.ContainsKey("item3"));
        Assert.True(cache.ContainsKey("item4"));

        // Add item5 -> item3 should be evicted
        cache.Set("item5", 5);
        Assert.Equal(3, cache.Count);
        Assert.False(cache.ContainsKey("item3"));
        Assert.True(cache.ContainsKey("item1"));
        Assert.True(cache.ContainsKey("item4"));
        Assert.True(cache.ContainsKey("item5"));
    }

    [Fact]
    public void IsProcessAliveHandlesDeadPidGracefully()
    {
        var method = typeof(RobloxService).GetMethod("IsProcessAlive", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);

        Assert.False((bool)method.Invoke(null, [-1])!);
        Assert.False((bool)method.Invoke(null, [0])!);
        Assert.False((bool)method.Invoke(null, [99999999])!);

        var currentPid = Environment.ProcessId;
        Assert.True((bool)method.Invoke(null, [currentPid])!);
    }

    [Fact]
    public void BuildRemoteStringDescriptorConstructsValidMsvcDescriptorForLongStrings()
    {
        ulong testRemoteAddress = 0x00007FF712345678;
        int stringLength = 42;
        ulong capacity = 63;

        var descriptor = MemoryService.BuildRemoteStringDescriptor(testRemoteAddress, stringLength, capacity);

        Assert.NotNull(descriptor);
        Assert.Equal(32, descriptor.Length);

        // Offset 0..7: 64-bit remote pointer
        var pointer = BitConverter.ToUInt64(descriptor, 0);
        Assert.Equal(testRemoteAddress, pointer);

        // Offset 8..15: 8 bytes of padding / zeros in union
        for (int i = 8; i < 16; i++)
        {
            Assert.Equal(0, descriptor[i]);
        }

        // Offset 16..23: uint64_t _Mysize
        var size = BitConverter.ToUInt64(descriptor, 16);
        Assert.Equal((ulong)stringLength, size);

        // Offset 24..31: uint64_t _Myres (capacity)
        var res = BitConverter.ToUInt64(descriptor, 24);
        Assert.Equal(capacity, res);
    }

    [Fact]
    public void BuildRemoteStringDescriptorDefaultsCapacityToAtLeast16()
    {
        ulong testRemoteAddress = 0x00000180AABBCCDD;
        int stringLength = 18;

        var descriptor = MemoryService.BuildRemoteStringDescriptor(testRemoteAddress, stringLength, 0);

        var size = BitConverter.ToUInt64(descriptor, 16);
        var res = BitConverter.ToUInt64(descriptor, 24);

        Assert.Equal(18UL, size);
        Assert.True(res >= 16UL);
    }

    [Theory]
    [InlineData("FFlagEnableNewPhysics", null, "bool")]
    [InlineData("DFFlagEnableStreaming", "string", "bool")]
    [InlineData("SFFlagDebugOption", "", "bool")]
    [InlineData("FIntRenderQuality", null, "int")]
    [InlineData("DFIntTaskSchedulerTargetFps", "unknown", "int")]
    [InlineData("SFIntNetworkThrottle", null, "int")]
    [InlineData("FFloatMouseSensitivity", null, "float")]
    [InlineData("DFFloatCameraSpeed", "float", "float")]
    [InlineData("FStringCustomProfile", null, "string")]
    [InlineData("DFStringMaterialPackageUrl", "", "string")]
    [InlineData("CustomUnknownFlag", "bool", "bool")]
    public void ResolveFlagTypeIdentifiesKnownPrefixesCorrectly(string flagName, string? explicitType, string expectedType)
    {
        var resolved = MemoryService.ResolveFlagType(flagName, explicitType);
        Assert.Equal(expectedType, resolved);
    }

    [Fact]
    public void CalculateAffinityMaskFavorsPCoresOnHybridCpu()
    {
        // 8 Cores: 4 P-Cores (EfficiencyClass 1, cores 0..3) + 4 E-Cores (EfficiencyClass 0, cores 4..7)
        var coreData = new List<(byte EfficiencyClass, ulong CoreMask)>
        {
            (1, 0x00000001UL), // P-Core 0
            (1, 0x00000002UL), // P-Core 1
            (1, 0x00000004UL), // P-Core 2
            (1, 0x00000008UL), // P-Core 3
            (0, 0x00000010UL), // E-Core 4
            (0, 0x00000020UL), // E-Core 5
            (0, 0x00000040UL), // E-Core 6
            (0, 0x00000080UL), // E-Core 7
        };

        var mask = ProcessOptimizationService.CalculateAffinityMask(coreData, 8);

        // Mask should include only P-Cores: 0x01 | 0x02 | 0x04 | 0x08 = 0x0F
        Assert.Equal((IntPtr)0x0F, mask);
    }

    [Fact]
    public void CalculateAffinityMaskReturnsZeroForUniformCpu()
    {
        // 6 Cores: all uniform (EfficiencyClass 0)
        var coreData = new List<(byte EfficiencyClass, ulong CoreMask)>
        {
            (0, 0x00000001UL),
            (0, 0x00000002UL),
            (0, 0x00000004UL),
            (0, 0x00000008UL),
            (0, 0x00000010UL),
            (0, 0x00000020UL),
        };

        var mask = ProcessOptimizationService.CalculateAffinityMask(coreData, 6);

        // Uniform CPU should return IntPtr.Zero so all cores are preserved
        Assert.Equal(IntPtr.Zero, mask);
    }

    [Fact]
    public void CalculateAffinityMaskHandlesEmptyCoreDataGracefully()
    {
        var mask = ProcessOptimizationService.CalculateAffinityMask(new List<(byte, ulong)>(), 8);
        Assert.Equal(IntPtr.Zero, mask);
    }

    [Fact]
    public void ProcessOptimizationServiceManagesTimerResolutionLifecycleSafely()
    {
        var log = new LogService();
        var json = new JsonFileService();
        var settings = new SettingsService(json, log);
        using var optService = new ProcessOptimizationService(log, settings);

        // Apply timer resolution
        var applied = optService.ApplyTimerResolution(5000);
        if (applied)
        {
            Assert.True(optService.IsTimerResolutionApplied);
            Assert.True(optService.OriginalTimerResolution > 0);

            // Calling again is idempotent
            Assert.True(optService.ApplyTimerResolution(5000));

            // Restore
            optService.RestoreTimerResolution();
            Assert.False(optService.IsTimerResolutionApplied);
        }
    }

    [Fact]
    public void AppSettingsSerializesHardwareOptimizationSettingsCorrectly()
    {
        var settings = new AppSettings
        {
            HighProcessPriority = true,
            HighPrecisionTimer = true,
            CpuAffinityOptimization = false,
            WaitForWindowReady = false,
            LongStringSupport = true,
            AutoFallbackToWatchdog = false
        };

        var json = System.Text.Json.JsonSerializer.Serialize(settings);
        var deserialized = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json);

        Assert.NotNull(deserialized);
        Assert.True(deserialized.HighProcessPriority);
        Assert.True(deserialized.HighPrecisionTimer);
        Assert.False(deserialized.CpuAffinityOptimization);
        Assert.False(deserialized.WaitForWindowReady);
        Assert.True(deserialized.LongStringSupport);
        Assert.False(deserialized.AutoFallbackToWatchdog);
    }
}
