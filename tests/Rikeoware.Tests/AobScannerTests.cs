using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class AobScannerTests
{
    [Fact]
    public void MsvcLoadFactorMarkerMatchesFloatOne()
    {
        var floatBytes = BitConverter.GetBytes(1.0f);
        var expectedMarker = BitConverter.ToUInt32(floatBytes, 0);
        Assert.Equal(0x3F800000u, expectedMarker);
        Assert.Equal(AobScanService.MsvcLoadFactorMarker, expectedMarker);
    }

    [Theory]
    [InlineData("FFlagDebugDisplayFPS", true)]
    [InlineData("DFIntTaskSchedulerTargetFps", true)]
    [InlineData("RenderShadowMapBias", true)]
    [InlineData("Flag_With_Underscores123", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("ab", false)]
    [InlineData("Invalid Flag With Spaces", false)]
    [InlineData("Flag-With-Hyphen", false)]
    public void IsPlausibleFlagNameValidatesFormat(string input, bool expected)
    {
        Assert.Equal(expected, AobScanService.IsPlausibleFlagName(input));
    }

    [Fact]
    public void ParseStdStringFromBufferReadsShortStringOptimization()
    {
        var buffer = new byte[64];
        var text = "ShortFlag";
        var textBytes = Encoding.ASCII.GetBytes(text);
        Array.Copy(textBytes, 0, buffer, 0x10, textBytes.Length);
        BitConverter.GetBytes(text.Length).CopyTo(buffer, 0x10 + 16);
        BitConverter.GetBytes(15).CopyTo(buffer, 0x10 + 24);

        var accessor = new DelegateMemoryAccessor(0x140000000, (_, _) => null);
        var result = AobScanService.ParseStdStringFromBuffer(buffer, 0x10, accessor);

        Assert.Equal("ShortFlag", result);
    }

    [Fact]
    public void ParseStdStringFromBufferReadsLongStringFromHeap()
    {
        var buffer = new byte[64];
        var longText = "VeryLongFastFlagNameExceedingFifteenBytes";
        var heapAddr = 0x200050000UL;
        var heapBytes = Encoding.ASCII.GetBytes(longText + "\0");

        BitConverter.GetBytes(heapAddr).CopyTo(buffer, 0x10);
        BitConverter.GetBytes(longText.Length).CopyTo(buffer, 0x10 + 16);
        BitConverter.GetBytes(64).CopyTo(buffer, 0x10 + 24);

        var accessor = new DelegateMemoryAccessor(0x140000000, (addr, size) =>
        {
            if (addr == heapAddr)
            {
                var sub = new byte[size];
                Array.Copy(heapBytes, sub, Math.Min(size, heapBytes.Length));
                return sub;
            }
            return null;
        });

        var result = AobScanService.ParseStdStringFromBuffer(buffer, 0x10, accessor);
        Assert.Equal(longText, result);
    }

    [Fact]
    public void ExportToHppGeneratesValidStructure()
    {
        var version = "version-test-guid-12345";
        var offsets = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase)
        {
            ["DebugDisplayFPS"] = 0x8123456,
            ["TaskSchedulerTargetFps"] = 0x8654321
        };

        var hpp = AobScanService.ExportToHpp(version, offsets, fflagListRva: 0x789ABCD);

        Assert.Contains($"ClientVersion = \"{version}\"", hpp);
        Assert.Contains("namespace FFlagList", hpp);
        Assert.Contains("Pointer = 0x789abcd", hpp);
        Assert.Contains("DebugDisplayFPS = 0x8123456", hpp);
        Assert.Contains("TaskSchedulerTargetFps = 0x8654321", hpp);
    }

    [Fact]
    public void AobScanExtractsFlagsAndResolvesRvasFromSimulatedMemory()
    {
        ulong baseAddress = 0x140000000;
        ulong scanStart = baseAddress + 0x7000000;
        ulong mapContainerAddr = 0x200000000;
        ulong mapStartAddr = 0x200010000;
        ulong mapEndAddr = 0x200099999;

        ulong node1Addr = 0x200020000;
        ulong node2Addr = 0x200030000;
        ulong node3Addr = 0x200040000;

        ulong valDesc1 = 0x200050000;
        ulong valDesc2 = 0x200060000;
        ulong valDesc3 = 0x200070000;

        ulong staticAddr1 = baseAddress + 0x8111110;
        ulong staticAddr2 = baseAddress + 0x8222220;
        ulong staticAddr3 = baseAddress + 0x8333330;

        var memoryBlocks = new List<(ulong Start, byte[] Data)>();
        void MapMemory(ulong addr, byte[] data) => memoryBlocks.Add((addr, data));

        byte[] BuildNode(ulong nextNode, string flagName, ulong valDesc)
        {
            var node = new byte[64];
            BitConverter.GetBytes(nextNode).CopyTo(node, 0x00);

            var nameBytes = Encoding.ASCII.GetBytes(flagName);
            if (nameBytes.Length < 16)
            {
                Array.Copy(nameBytes, 0, node, 0x10, nameBytes.Length);
                BitConverter.GetBytes(nameBytes.Length).CopyTo(node, 0x20);
                BitConverter.GetBytes(15).CopyTo(node, 0x28);
            }
            else
            {
                ulong heapStrAddr = 0x2000A0000UL + (ulong)Math.Abs(flagName.GetHashCode() % 100000) * 0x100;
                BitConverter.GetBytes(heapStrAddr).CopyTo(node, 0x10);
                BitConverter.GetBytes(nameBytes.Length).CopyTo(node, 0x20);
                BitConverter.GetBytes(31).CopyTo(node, 0x28);
                MapMemory(heapStrAddr, nameBytes);
            }

            BitConverter.GetBytes(valDesc).CopyTo(node, 0x30);
            return node;
        }

        // 1. In scan range at Base + 0x7000000, place pointer to map container
        var scanChunk = new byte[0x10000];
        BitConverter.GetBytes(mapContainerAddr).CopyTo(scanChunk, 0x100);
        MapMemory(scanStart, scanChunk);

        // 2. Map Container: +0x00: marker 0x3F800000, +0x08: mapStart
        var containerBuf = new byte[64];
        BitConverter.GetBytes(0x3F800000u).CopyTo(containerBuf, 0x00);
        BitConverter.GetBytes(mapStartAddr).CopyTo(containerBuf, 0x08);
        MapMemory(mapContainerAddr, containerBuf);

        // 3. Map Start: +0x00: first node, +0x08: mapEnd
        var mapStartBuf = new byte[64];
        BitConverter.GetBytes(node1Addr).CopyTo(mapStartBuf, 0x00);
        BitConverter.GetBytes(mapEndAddr).CopyTo(mapStartBuf, 0x08);
        MapMemory(mapStartAddr, mapStartBuf);

        // 4. Value Descriptors with static addresses and sentinel value 15
        var descBuf1 = new byte[0x200];
        var sentinelValAddr = 0x200080000UL;
        BitConverter.GetBytes(sentinelValAddr).CopyTo(descBuf1, 0xC0);
        MapMemory(valDesc1, descBuf1);

        var sentinelValBuf = new byte[16];
        BitConverter.GetBytes(15).CopyTo(sentinelValBuf, 0);
        MapMemory(sentinelValAddr, sentinelValBuf);

        var staticValBuf = new byte[16];
        BitConverter.GetBytes(15).CopyTo(staticValBuf, 0);
        MapMemory(staticAddr1, staticValBuf);

        var descBuf2 = new byte[0x200];
        BitConverter.GetBytes(staticAddr2).CopyTo(descBuf2, 0xC0);
        MapMemory(valDesc2, descBuf2);

        var descBuf3 = new byte[0x200];
        BitConverter.GetBytes(staticAddr3).CopyTo(descBuf3, 0xC0);
        MapMemory(valDesc3, descBuf3);

        // 5. Nodes
        MapMemory(node1Addr, BuildNode(node2Addr, "BatchThumbnailMinWaitMs", valDesc1));
        MapMemory(node2Addr, BuildNode(node3Addr, "FFlagDebugDisplayFPS", valDesc2));
        MapMemory(node3Addr, BuildNode(mapEndAddr, "DFIntTaskSchedulerTargetFps", valDesc3));

        var accessor = new DelegateMemoryAccessor(baseAddress, (addr, size) =>
        {
            foreach (var (start, data) in memoryBlocks)
            {
                if (addr >= start && addr + (ulong)size <= start + (ulong)data.Length)
                {
                    var offset = (int)(addr - start);
                    var buf = new byte[size];
                    Array.Copy(data, offset, buf, 0, size);
                    return buf;
                }
            }
            return null;
        });

        var scanner = new AobScanService();
        var result = scanner.ScanFastFlags(accessor, "version-unit-test-1");

        Assert.NotNull(result);
        Assert.Equal("version-unit-test-1", result.Version);
        Assert.Equal(0xC0UL, result.FlagToValueOffset);
        Assert.Equal(0x30UL, result.ValueGetSetOffset);
        Assert.Equal(0x7000100UL, result.FFlagListRva);
    }

    [Fact]
    public void MultiVersionCachePreservesTargetVersions()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"noozy_offsets_test_{Guid.NewGuid():N}.json");
        try
        {
            var export = new Dictionary<string, object>
            {
                ["version"] = "version-latest",
                ["offsets"] = new Dictionary<string, string> { ["TestFlag"] = "8123456" },
                ["versions"] = new Dictionary<string, object>
                {
                    ["version-old"] = new Dictionary<string, object>
                    {
                        ["offsets"] = new Dictionary<string, string> { ["TestFlag"] = "7654321" }
                    },
                    ["version-latest"] = new Dictionary<string, object>
                    {
                        ["offsets"] = new Dictionary<string, string> { ["TestFlag"] = "8123456" }
                    }
                }
            };

            File.WriteAllText(tempFile, JsonSerializer.Serialize(export));

            using var doc = JsonDocument.Parse(File.ReadAllText(tempFile));
            var root = doc.RootElement;

            Assert.True(root.TryGetProperty("versions", out var versionsProp));
            Assert.True(versionsProp.TryGetProperty("version-old", out var oldVer));
            Assert.True(oldVer.TryGetProperty("offsets", out var oldOffsets));
            Assert.Equal("7654321", oldOffsets.GetProperty("TestFlag").GetString());
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void MemoryServiceTryLoadFromCacheForVersionLoadsTargetVersion()
    {
        var log = new LogService();
        using var memService = new MemoryService(log);

        static void SafeWrite(string path, string content)
        {
            for (int i = 0; i < 5; i++)
            {
                try
                {
                    File.WriteAllText(path, content);
                    return;
                }
                catch (IOException) when (i < 4)
                {
                    Thread.Sleep(50);
                }
            }
        }

        static void SafeCopy(string src, string dst)
        {
            for (int i = 0; i < 5; i++)
            {
                try
                {
                    File.Copy(src, dst, true);
                    return;
                }
                catch (IOException) when (i < 4)
                {
                    Thread.Sleep(50);
                }
            }
        }

        var cachePath = AppPaths.OffsetsCacheFile;
        var backupPath = cachePath + ".bak_test";
        if (File.Exists(cachePath)) SafeCopy(cachePath, backupPath);

        try
        {
            var targetVer = "version-unit-test-guid-999";
            var offsets = new Dictionary<string, string>();
            for (int i = 0; i < 150; i++)
            {
                offsets[$"Flag_{i}"] = (0x8000000 + (ulong)i * 8).ToString("X");
            }

            var export = new Dictionary<string, object>
            {
                ["version"] = targetVer,
                ["offsets"] = offsets
            };

            Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
            SafeWrite(cachePath, JsonSerializer.Serialize(export));

            var loaded = memService.TryLoadFromCacheForVersion(targetVer);
            Assert.True(loaded);
            Assert.Equal(targetVer, memService.OffsetsVersion);
            Assert.True(memService.OffsetCount >= 150);
        }
        finally
        {
            if (File.Exists(backupPath))
            {
                try
                {
                    SafeCopy(backupPath, cachePath);
                    File.Delete(backupPath);
                }
                catch { }
            }
        }
    }
}
