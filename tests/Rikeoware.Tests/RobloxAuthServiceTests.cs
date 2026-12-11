using System;
using Xunit;
using Rikeoware.Services;

namespace Rikeoware.Tests;

public sealed class RobloxAuthServiceTests
{
    [Fact]
    public void SelectPreferredPlayerExecutableUsesSavedVersionBeforeNewestCandidate()
    {
        var root = Path.Combine(Path.GetTempPath(), "Rikeoware_Roblox_" + Guid.NewGuid().ToString("N"));
        var newVersion = Path.Combine(root, "version-new");
        var oldVersion = Path.Combine(root, "version-old");
        Directory.CreateDirectory(newVersion);
        Directory.CreateDirectory(oldVersion);

        var candidates = new[]
        {
            Path.Combine(newVersion, "RobloxPlayerBeta.exe"),
            Path.Combine(oldVersion, "RobloxPlayerBeta.exe")
        };

        try
        {
            File.WriteAllText(candidates[0], "new");
            File.WriteAllText(candidates[1], "old");

            var selected = RobloxAuthService.SelectPreferredPlayerExecutable(candidates, "version-old");

            Assert.Equal(candidates[1], selected);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
