using System;
using System.Text;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class MemorySafetyTests
{
    [Theory]
    [InlineData("FFlagDebugDisplayFPS", "DebugDisplayFPS")]
    [InlineData("DFFlagDisablePostFx", "DisablePostFx")]
    [InlineData("DFIntTaskSchedulerTargetFps", "TaskSchedulerTargetFps")]
    [InlineData("FIntRenderShadowMapBias", "RenderShadowMapBias")]
    [InlineData("DFStringCrashPadUploadToBacktraceToBacktraceBaseUrl", "CrashPadUploadToBacktraceToBacktraceBaseUrl")]
    [InlineData("FStringPartTexturePack", "PartTexturePack")]
    [InlineData("SFFlagPhysicsSolver", "PhysicsSolver")]
    [InlineData("SFIntMaxClusterCount", "MaxClusterCount")]
    [InlineData("FFloatTargetDt", "TargetDt")]
    [InlineData("DFFloatPhysicsStep", "PhysicsStep")]
    [InlineData("CustomFlagWithoutPrefix", "CustomFlagWithoutPrefix")]
    public void CleanFlagNameStripsStandardFastFlagPrefixes(string input, string expected)
    {
        var cleaned = MemoryService.CleanFlagName(input);
        Assert.Equal(expected, cleaned);
    }

    [Fact]
    public void CleanFlagNameHandlesNullAndEmptyGracefully()
    {
        Assert.Equal(string.Empty, MemoryService.CleanFlagName(""));
        Assert.Equal(string.Empty, MemoryService.CleanFlagName("   "));
        Assert.Equal(string.Empty, MemoryService.CleanFlagName(null!));
    }

    [Fact]
    public void ExtractVersionFromHppParsesHeaderComment()
    {
        var hpp = "/* Roblox Version : version-f5a60436d48947d3 */\n#pragma once\nuintptr_t TaskScheduler = 0x123;";
        var version = MemoryService.ExtractVersionFromHpp(hpp);
        Assert.Equal("version-f5a60436d48947d3", version);
    }

    [Fact]
    public void ExtractVersionFromHppParsesClientVersionConstexpr()
    {
        var hpp = "#pragma once\ninline constexpr const char* ClientVersion = \"version-e7d81637d42c4b23\";\n";
        var version = MemoryService.ExtractVersionFromHpp(hpp);
        Assert.Equal("version-e7d81637d42c4b23", version);
    }

    [Fact]
    public void ExtractVersionFromHppParsesGuidFallback()
    {
        var hpp = "// Generated automatically for version-c5aecda2245e4fae build\nuintptr_t Render = 0x456;";
        var version = MemoryService.ExtractVersionFromHpp(hpp);
        Assert.Equal("version-c5aecda2245e4fae", version);
    }

    [Fact]
    public void ExtractVersionFromHppReturnsNullForMissingVersion()
    {
        var hpp = "uintptr_t Flag1 = 0x100;\nuintptr_t Flag2 = 0x200;";
        Assert.Null(MemoryService.ExtractVersionFromHpp(hpp));
        Assert.Null(MemoryService.ExtractVersionFromHpp(""));
        Assert.Null(MemoryService.ExtractVersionFromHpp(null!));
    }

    [Theory]
    [InlineData("None")]
    [InlineData("120")]
    [InlineData("true")]
    [InlineData("0")]
    [InlineData("123456789012345")] // Exactly 15 chars
    public void BuildSsoStringBufferEncodesValidStringsUpTo15Bytes(string input)
    {
        var buffer = MemoryService.BuildSsoStringBuffer(input);
        Assert.NotNull(buffer);
        Assert.Equal(32, buffer.Length);

        // Verify string characters match
        var strBytes = Encoding.UTF8.GetBytes(input);
        for (int i = 0; i < strBytes.Length; i++)
        {
            Assert.Equal(strBytes[i], buffer[i]);
        }

        // Verify null terminator
        Assert.Equal(0, buffer[strBytes.Length]);

        // Verify size_t _Mysize at offset 16 (0x10)
        var size = BitConverter.ToUInt64(buffer, 16);
        Assert.Equal((ulong)strBytes.Length, size);

        // Verify size_t _Myres at offset 24 (0x18) = 15 (SSO capacity)
        var res = BitConverter.ToUInt64(buffer, 24);
        Assert.Equal(15UL, res);
    }

    [Fact]
    public void BuildSsoStringBufferReturnsNullForStringsLongerThan15Bytes()
    {
        // 16 characters or more exceeds std::string SSO inline buffer
        var longString = "1234567890123456";
        var buffer = MemoryService.BuildSsoStringBuffer(longString);
        Assert.Null(buffer);

        var urlString = "https://roblox.com/crashpad";
        Assert.Null(MemoryService.BuildSsoStringBuffer(urlString));
    }

    [Fact]
    public void BuildSsoStringBufferReturnsNullForNull()
    {
        Assert.Null(MemoryService.BuildSsoStringBuffer(null!));
    }

    [Theory]
    [InlineData("FFlagRenderDebugCheckThreading2", false)]
    [InlineData("FFlagDebugCheckRenderThreading", false)]
    [InlineData("RenderDebugCheckThreading2", false)]
    [InlineData("DebugCheckRenderThreading", false)]
    [InlineData("DFIntDebugCheckSomething", false)]
    [InlineData("DFIntTaskSchedulerTargetFps", true)]
    [InlineData("DFFlagDisablePostFx", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsSafeForMemoryInjectionValidatesBlocklist(string? flagName, bool expectedSafe)
    {
        Assert.Equal(expectedSafe, MemoryService.IsSafeForMemoryInjection(flagName!));
    }

    [Fact]
    public void ResolveTargetAddressesReturnsEmptyWhenNotAttached()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);

        var flags = new List<FastFlag>
        {
            new() { Name = "DFIntTaskSchedulerTargetFps", Value = "120", Type = "int", Enabled = true },
            new() { Name = "DFFlagDisablePostFx", Value = "true", Type = "bool", Enabled = true }
        };

        var addresses = memory.ResolveTargetAddresses(flags);
        Assert.Empty(addresses);
    }

    [Fact]
    public void DirectSyscallEngineIsAvailableDoesNotThrow()
    {
        var available = MemoryService.DirectSyscallEngine.IsAvailable;
        Assert.True(available, "Expected DirectSyscallEngine.IsAvailable to be true on 64-bit Windows");
    }

    [Fact]
    public void DirectSyscallEngineExecutesRealReadAndWrite()
    {
        if (!Environment.Is64BitProcess || !MemoryService.DirectSyscallEngine.IsAvailable) return;

        var testData = new byte[] { 0x42, 0x13, 0x37, 0x99 };
        var unmanagedPtr = System.Runtime.InteropServices.Marshal.AllocHGlobal(testData.Length);
        System.Runtime.InteropServices.Marshal.Copy(testData, 0, unmanagedPtr, testData.Length);
        try
        {
            var currentProcessPseudoHandle = new IntPtr(-1);

            // Read original data
            var readBuf = new byte[testData.Length];
            var readOk = MemoryService.DirectSyscallEngine.TrySyscallRead(currentProcessPseudoHandle, (ulong)unmanagedPtr.ToInt64(), readBuf, readBuf.Length);
            Assert.True(readOk);
            Assert.Equal(testData, readBuf);

            // Write modified data via direct/indirect syscall
            var writeData = new byte[] { 0xAA, 0xBB, 0xCC, 0xDD };
            var writeOk = MemoryService.DirectSyscallEngine.TrySyscallWrite(currentProcessPseudoHandle, (ulong)unmanagedPtr.ToInt64(), writeData);
            Assert.True(writeOk);

            // Read back and confirm modified data was written
            var readBack = new byte[writeData.Length];
            var readBackOk = MemoryService.DirectSyscallEngine.TrySyscallRead(currentProcessPseudoHandle, (ulong)unmanagedPtr.ToInt64(), readBack, readBack.Length);
            Assert.True(readBackOk);
            Assert.Equal(writeData, readBack);
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(unmanagedPtr);
        }
    }
}
