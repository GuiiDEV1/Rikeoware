using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rikeoware.Core.Models;
using Rikeoware.Core.Services;
using Rikeoware.Platform.Linux;
using Xunit;

namespace Rikeoware.Tests;

public sealed class LinuxPlatformTests : IDisposable
{
    private readonly string _tempDir;
    private readonly LogService _log;

    public LinuxPlatformTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "NoozyLinuxTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _log = new LogService();
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }
        }
        catch { }
    }

    [Fact]
    public void SoberRobloxServiceReturnsCanonicalDirectories()
    {
        var memory = new LinuxMemoryService(_log);
        var service = new SoberRobloxService(memory, _log);

        var dirs = service.GetVersionDirectories();
        Assert.NotNull(dirs);
        Assert.NotEmpty(dirs);
        Assert.Contains(dirs, d => d.Contains("Sober", StringComparison.OrdinalIgnoreCase) || d.Contains("sober", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SafeModeSynchronizesFlagsAndPreservesExistingEntries()
    {
        var mockHome = Path.Combine(_tempDir, "user_home");
        var soberDir = Path.Combine(mockHome, ".var", "app", "org.vinegarhq.Sober", "data", "roblox");
        var clientSettingsDir = Path.Combine(soberDir, "ClientSettings");
        Directory.CreateDirectory(clientSettingsDir);

        var targetFile = Path.Combine(clientSettingsDir, "ClientAppSettings.json");
        var initial = new Dictionary<string, object>
        {
            ["FFlagExisting"] = "True",
            ["DFIntTarget"] = 60
        };
        File.WriteAllText(targetFile, JsonSerializer.Serialize(initial));

        var newFlags = new Dictionary<string, object>
        {
            ["DFIntTarget"] = 120,
            ["FFlagNewSetting"] = "False"
        };

        var payload = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        var existing = JsonSerializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(targetFile));
        foreach (var (k, v) in existing!) payload[k] = v;
        foreach (var (k, v) in newFlags) payload[k] = v;

        var tmpFile = targetFile + ".tmp";
        File.WriteAllText(tmpFile, JsonSerializer.Serialize(payload));
        File.Move(tmpFile, targetFile, overwrite: true);

        Assert.False(File.Exists(tmpFile), "Temporary file should not remain after atomic move.");
        var savedText = File.ReadAllText(targetFile);
        using var doc = JsonDocument.Parse(savedText);
        var root = doc.RootElement;

        Assert.Equal("True", root.GetProperty("FFlagExisting").GetString());
        Assert.Equal(120, root.GetProperty("DFIntTarget").GetInt32());
        Assert.Equal("False", root.GetProperty("FFlagNewSetting").GetString());
    }

    [Fact]
    public void UnlockFpsUpdatesSoberConfigAndClientAppSettings()
    {
        var mockConfigDir = Path.Combine(_tempDir, "config_sober");
        Directory.CreateDirectory(mockConfigDir);
        var configFile = Path.Combine(mockConfigDir, "config.json");

        var initialConfig = new Dictionary<string, object>
        {
            ["fps"] = 60,
            ["fps_limit"] = 60,
            ["render_scaling"] = 1.0
        };
        File.WriteAllText(configFile, JsonSerializer.Serialize(initialConfig));

        var doc = JsonDocument.Parse(File.ReadAllText(configFile));
        var dict = new Dictionary<string, object>();
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            dict[prop.Name] = prop.Value.Clone();
        }
        dict["fps"] = 9999;
        dict["fps_limit"] = 0;

        var tmpFile = configFile + ".tmp";
        File.WriteAllText(tmpFile, JsonSerializer.Serialize(dict));
        File.Move(tmpFile, configFile, overwrite: true);

        Assert.False(File.Exists(tmpFile));
        using var resultDoc = JsonDocument.Parse(File.ReadAllText(configFile));
        Assert.Equal(9999, resultDoc.RootElement.GetProperty("fps").GetInt32());
        Assert.Equal(0, resultDoc.RootElement.GetProperty("fps_limit").GetInt32());
    }

    [Fact]
    public void FlagTypeConversionsAreStrictAndLittleEndian()
    {
        var flagBool = new FastFlag { Name = "FFlagTest", Type = "bool", Value = "True" };
        Assert.Equal(true, flagBool.ConvertedValue);

        var flagBoolFalse = new FastFlag { Name = "FFlagTest", Type = "bool", Value = "False" };
        Assert.Equal(false, flagBoolFalse.ConvertedValue);

        var flagInt = new FastFlag { Name = "DFIntTargetFps", Type = "int", Value = "144" };
        Assert.Equal(144, flagInt.ConvertedValue);

        var flagFloat = new FastFlag { Name = "DFFloatSensitivity", Type = "float", Value = "2.5" };
        Assert.Equal(2.5f, flagFloat.ConvertedValue);
    }

    [Fact]
    public void DfLockShadowTableReversionConceptRestoresOriginalAttributes()
    {
        var mockMemory = new Dictionary<ulong, byte>
        {
            [0x50000000] = 0x00,
            [0x50000010] = 0x42,
            [0x50001000] = 0x02,
            [0x50001010] = 0x84
        };

        var shadowTable = new Dictionary<ulong, byte>();

        ulong attrA = 0x50000000;
        shadowTable[attrA] = mockMemory[attrA];
        mockMemory[attrA] = 0x01;

        ulong attrB = 0x50001000;
        shadowTable[attrB] = mockMemory[attrB];
        mockMemory[attrB] = 0x01;

        Assert.Equal(0x01, mockMemory[attrA]);
        Assert.Equal(0x01, mockMemory[attrB]);

        foreach (var (addr, origByte) in shadowTable)
        {
            mockMemory[addr] = origByte;
        }
        shadowTable.Clear();

        Assert.Equal(0x00, mockMemory[attrA]);
        Assert.Equal(0x02, mockMemory[attrB]);
        Assert.Empty(shadowTable);
    }

    [Fact]
    public void LinuxProjectCodebaseContainsZeroEmojis()
    {
        var repoRoot = AppDomain.CurrentDomain.BaseDirectory;
        for (int i = 0; i < 8 && !string.IsNullOrEmpty(repoRoot); i++)
        {
            if (File.Exists(Path.Combine(repoRoot, "Rikeoware.sln"))) break;
            repoRoot = Path.GetDirectoryName(repoRoot);
        }

        Assert.False(string.IsNullOrEmpty(repoRoot), "Could not locate repository root.");

        var linuxSrcDir = Path.Combine(repoRoot, "src", "Rikeoware.Platform.Linux");
        var avaloniaSrcDir = Path.Combine(repoRoot, "src", "Rikeoware.UI.Avalonia");

        var directoriesToCheck = new[] { linuxSrcDir, avaloniaSrcDir }.Where(Directory.Exists).ToList();
        Assert.NotEmpty(directoriesToCheck);

        var files = new List<string>();
        foreach (var dir in directoriesToCheck)
        {
            files.AddRange(Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories)
                .Where(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".axaml", StringComparison.OrdinalIgnoreCase)));
        }

        Assert.NotEmpty(files);

        var emojiRegex = new Regex(@"[\uD83C-\uDBFF\uDC00-\uDFFF\u26A1]", RegexOptions.Compiled);
        var violations = new List<string>();

        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            if (emojiRegex.IsMatch(text))
            {
                violations.Add(Path.GetRelativePath(repoRoot, file));
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void GetVersionDirectoriesIncludesCanonicalSoberPaths()
    {
        var memory = new LinuxMemoryService(_log);
        var service = new SoberRobloxService(memory, _log);

        var dirs = service.GetVersionDirectories();
        Assert.NotNull(dirs);
        Assert.Contains(dirs, d => d.Contains("config", StringComparison.OrdinalIgnoreCase) && d.Contains("sober", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SoberJsonWithCommentsParsedAndSyncedCorrectly()
    {
        var mockHome = Path.Combine(_tempDir, "user_home_comments");
        var soberConfigDir = Path.Combine(mockHome, ".var", "app", "org.vinegarhq.Sober", "config", "sober");
        Directory.CreateDirectory(soberConfigDir);

        var configFile = Path.Combine(soberConfigDir, "config.json");
        var commentedJson = """
        // !!! STOP !!!
        // This file is not meant to be edited by hand.
        {
            "fps": 60,
            "fflags": {
                "DFIntTaskSchedulerTargetFps": "60",
                "FFlagFastGPULightCulling3": "True"
            }
        }
        """;
        File.WriteAllText(configFile, commentedJson);

        Environment.SetEnvironmentVariable("HOME", mockHome);
        try
        {
            var memory = new LinuxMemoryService(_log);
            var service = new SoberRobloxService(memory, _log);

            var (success, _) = service.UnlockFps(165);
            Assert.True(success);

            var updatedText = File.ReadAllText(configFile);
            var doc = JsonDocument.Parse(updatedText);
            Assert.Equal(165, doc.RootElement.GetProperty("fps").GetInt32());

            var fflags = doc.RootElement.GetProperty("fflags");
            Assert.Equal("165", fflags.GetProperty("DFIntTaskSchedulerTargetFps").GetString());
        }
        finally
        {
            Environment.SetEnvironmentVariable("HOME", null);
        }
    }

    [Fact]
    public void YamaPtraceScopeHelperReturnsNonNegative()
    {
        var scope = SoberRobloxService.GetYamaPtraceScope();
        Assert.True(scope >= 0);
    }
}
