using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class DifferentialSyncTests
{
    [Fact]
    public void MemoryService_TracksInjectedFlags_AndSupportsDifferentialRollback()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);

        const int testPid = 999999;
        var ctx = memory.GetOrCreateContext(testPid, 0x7FF700000000, "version-differential-test");

        // Simula flags injetadas anteriormente
        ctx.InjectedFlags["DFIntCanHideGuiGroupId"] = new FastFlag
        {
            Name = "DFIntCanHideGuiGroupId",
            Type = "Int",
            Value = "32380007",
            Enabled = true
        };
        ctx.InjectedFlags["FFlagDebugSkyGray"] = new FastFlag
        {
            Name = "FFlagDebugSkyGray",
            Type = "Bool",
            Value = "True",
            Enabled = true
        };

        var currentlyInjected = memory.GetInjectedFlags(testPid);
        Assert.Equal(2, currentlyInjected.Count);
        Assert.Contains(currentlyInjected, f => f.Name == "DFIntCanHideGuiGroupId");
        Assert.Contains(currentlyInjected, f => f.Name == "FFlagDebugSkyGray");

        // Reverte uma flag específica (simulando remoção do DFIntCanHideGuiGroupId)
        var flagsToRevert = new List<FastFlag>
        {
            new() { Name = "DFIntCanHideGuiGroupId", Type = "Int", Value = "32380007" }
        };

        // Como o processo não existe de verdade, RevertSpecificFlags limpa o rastreamento com segurança sem crashar
        var reverted = memory.RevertSpecificFlags(flagsToRevert, testPid);

        var remaining = memory.GetInjectedFlags(testPid);
        Assert.Single(remaining);
        Assert.Equal("FFlagDebugSkyGray", remaining[0].Name);
        Assert.DoesNotContain(remaining, f => f.Name == "DFIntCanHideGuiGroupId");
    }

    [Fact]
    public void RobloxService_ClearFastFlags_RevertsAllTrackedAndSnapshotFlags()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);
        var backup = new BackupService(log);

        var tempDir = Path.Combine(Path.GetTempPath(), $"noozy_diff_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var roblox = new RobloxService(
                log,
                memory,
                backup,
                versionDirectoriesResolver: () => new[] { tempDir }
            );

            // Cria um ClientAppSettings.json de teste
            var settingsDir = Path.Combine(tempDir, "ClientSettings");
            Directory.CreateDirectory(settingsDir);
            var jsonPath = Path.Combine(settingsDir, "ClientAppSettings.json");
            File.WriteAllText(jsonPath, "{\"FFlagTest\": true}");

            Assert.True(File.Exists(jsonPath));

            var snapshot = new List<FastFlag>
            {
                new() { Name = "FFlagTest", Value = "True", Type = "Bool", Enabled = true }
            };

            var (success, _) = roblox.ClearFastFlags(snapshot);
            Assert.True(success);
            Assert.False(File.Exists(jsonPath));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }
}
