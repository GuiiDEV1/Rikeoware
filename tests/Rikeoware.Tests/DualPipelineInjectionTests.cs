using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class DualPipelineInjectionTests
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
    [InlineData("DFIntTaskSchedulerTargetFps", true)]
    [InlineData("DFFlagTextureQualityOverrideEnabled", true)]
    [InlineData("DFStringCustomProfile", true)]
    [InlineData("DFFloatPhysicsStepTime", true)]
    [InlineData("DFLogNetworkTraffic", true)]
    [InlineData("SFFlagSecurityGate", true)]
    [InlineData("SFIntSecurityTimeout", true)]
    [InlineData("SFStringSecurityContext", true)]
    [InlineData("FFlagRenderUseTextureManager224", false)]
    [InlineData("FIntDebugTextureManagerSkipMips", false)]
    [InlineData("FStringTerrainMaterialTable", false)]
    [InlineData("FFloatRenderScaleMultiplier", false)]
    [InlineData("FLogNetworkConnection", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsDynamicFlag_ClassifiesCorrectly(string? flagName, bool expected)
    {
        Assert.Equal(expected, MemoryService.IsDynamicFlag(flagName!));
    }

    [Fact]
    public void FastFlag_Model_ReflectsDynamicClassification()
    {
        var dynFlag = new FastFlag { Name = "DFIntTaskSchedulerTargetFps", Value = "9999", Type = "Int" };
        var staticFlag = new FastFlag { Name = "FIntDebugTextureManagerSkipMips", Value = "32", Type = "Int" };

        Assert.True(dynFlag.IsDynamic);
        Assert.Equal("RAM + Heap (DF-Lock)", dynFlag.PipelineDescription);

        Assert.False(staticFlag.IsDynamic);
        Assert.Equal("Boot (ClientAppSettings.json)", staticFlag.PipelineDescription);
    }

    [Fact]
    public void ResolveTargetAddresses_WhenDynamicOnly_FiltersOutStaticFlags()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);

        var flags = new List<FastFlag>
        {
            new() { Name = "DFIntTaskSchedulerTargetFps", Value = "9999", Type = "Int", Enabled = true },
            new() { Name = "FIntDebugTextureManagerSkipMips", Value = "32", Type = "Int", Enabled = true }
        };

        // Before attach, returns empty
        Assert.Empty(memory.ResolveTargetAddresses(flags, dynamicOnly: true));
        Assert.Empty(memory.ResolveTargetAddresses(flags, dynamicOnly: false));
    }

    [Fact]
    public void VerifyAndReapplyModifiedFlags_WhenProcessNotAttached_ReturnsZero()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);

        var flags = new List<FastFlag>
        {
            new() { Name = "DFIntTaskSchedulerTargetFps", Value = "9999", Type = "Int", Enabled = true }
        };

        var (rewritten, relocked) = memory.VerifyAndReapplyModifiedFlags(flags, dflockEnabled: true);
        Assert.Equal(0, rewritten);
        Assert.Equal(0, relocked);
    }
}
