using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class VersionOffsetTests
{
    [Theory]
    [InlineData("version-4310300497aa4917", "version-4310300497aa4917", true)]
    [InlineData("version-4310300497aa4917", "4310300497aa4917", true)]
    [InlineData("4310300497aa4917", "version-4310300497aa4917", true)]
    [InlineData("VERSION-ABC", "version-abc", true)]
    [InlineData("version-1111111111111111", "version-2222222222222222", false)]
    [InlineData(null, "version-123", false)]
    [InlineData("version-123", "", false)]
    public void VersionKeyMatchesHandlesVariousFormats(string? a, string? b, bool expected)
    {
        var result = MemoryService.VersionKeyMatches(a, b);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void ExtractVersionFromHppExtractsFromVariousPatterns()
    {
        var hppPattern1 = "namespace FFlagOffsets {\n inline std::string ClientVersion = \"version-c5aecda2245e4fae\";\n}";
        Assert.Equal("version-c5aecda2245e4fae", MemoryService.ExtractVersionFromHpp(hppPattern1));

        var hppPattern2 = "// Roblox Version : version-4310300497aa4917\nuintptr_t flag = 0x123;";
        Assert.Equal("version-4310300497aa4917", MemoryService.ExtractVersionFromHpp(hppPattern2));

        var hppPattern3 = "/* Dump for version-1234567890abcdef */";
        Assert.Equal("version-1234567890abcdef", MemoryService.ExtractVersionFromHpp(hppPattern3));
    }

    [Fact]
    public void CleanFlagNameStripsDynamicAndStaticPrefixes()
    {
        Assert.Equal("TargetFps", MemoryService.CleanFlagName("DFIntTargetFps"));
        Assert.Equal("DebugDisplayFps", MemoryService.CleanFlagName("FFlagDebugDisplayFps"));
        Assert.Equal("CustomSky", MemoryService.CleanFlagName("FStringCustomSky"));
        Assert.Equal("CustomFlag", MemoryService.CleanFlagName("CustomFlag"));
    }

    [Fact]
    public void IsDynamicFlagIdentifiesDynamicFastFlags()
    {
        Assert.True(MemoryService.IsDynamicFlag("DFIntTargetFps"));
        Assert.True(MemoryService.IsDynamicFlag("DFFlagEnableVoice"));
        Assert.True(MemoryService.IsDynamicFlag("DFStringHttpProxy"));
        Assert.False(MemoryService.IsDynamicFlag("FFlagDebugDisplayFps"));
        Assert.False(MemoryService.IsDynamicFlag("FIntRenderQuality"));
    }
}
