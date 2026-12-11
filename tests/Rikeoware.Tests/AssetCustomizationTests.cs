using System;
using System.IO;
using System.Text;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class AssetCustomizationTests : IDisposable
{
    private readonly string _testRoot;
    private readonly string _mockVersionDir;
    private readonly string _kmDir;
    private readonly string _texturesDir;
    private readonly string _soundsDir;

    private readonly byte[] _originalArrowBytes = Encoding.UTF8.GetBytes("ORIGINAL_ARROW_CURSOR_V1");
    private readonly byte[] _originalFarBytes = Encoding.UTF8.GetBytes("ORIGINAL_FAR_CURSOR_V1");
    private readonly byte[] _originalLockedBytes = Encoding.UTF8.GetBytes("ORIGINAL_LOCKED_CURSOR_V1");
    private readonly byte[] _originalOuchBytes = Encoding.UTF8.GetBytes("ORIGINAL_OUCH_SOUND_PUFF");

    public AssetCustomizationTests()
    {
        _testRoot = Path.Combine(Path.GetTempPath(), $"rikeoware_test_assets_{Guid.NewGuid():N}");
        _mockVersionDir = Path.Combine(_testRoot, "version-mock123");
        _kmDir = Path.Combine(_mockVersionDir, "content", "textures", "Cursors", "KeyboardMouse");
        _texturesDir = Path.Combine(_mockVersionDir, "content", "textures");
        _soundsDir = Path.Combine(_mockVersionDir, "content", "sounds");

        Directory.CreateDirectory(_kmDir);
        Directory.CreateDirectory(_texturesDir);
        Directory.CreateDirectory(_soundsDir);

        File.WriteAllBytes(Path.Combine(_kmDir, "ArrowCursor.png"), _originalArrowBytes);
        File.WriteAllBytes(Path.Combine(_kmDir, "ArrowFarCursor.png"), _originalFarBytes);
        File.WriteAllBytes(Path.Combine(_texturesDir, "MouseLockedCursor.png"), _originalLockedBytes);
        File.WriteAllBytes(Path.Combine(_soundsDir, "ouch.ogg"), _originalOuchBytes);
    }

    [Fact]
    public void ApplyCursorPreset_Roblox2006_ReplacesFilesAndRestoresOriginals()
    {
        var log = new LogService();
        var roblox = new RobloxService(log, new MemoryService(log), new BackupService(log));
        using var service = new AssetCustomizationService(roblox, log, () => [_mockVersionDir]);

        // 1. Apply 2006 preset to both
        var applyResult = service.ApplyCursorPreset(CursorPreset.Roblox2006, CursorTarget.Both);
        Assert.True(applyResult.Success);

        var arrowFile = Path.Combine(_kmDir, "ArrowCursor.png");
        var farFile = Path.Combine(_kmDir, "ArrowFarCursor.png");
        var lockedFile = Path.Combine(_texturesDir, "MouseLockedCursor.png");

        Assert.NotEqual(_originalArrowBytes, File.ReadAllBytes(arrowFile));
        Assert.NotEqual(_originalFarBytes, File.ReadAllBytes(farFile));
        Assert.NotEqual(_originalLockedBytes, File.ReadAllBytes(lockedFile));

        // 2. Restore cursors
        var restoreResult = service.RestoreCursors();
        Assert.True(restoreResult.Success);

        Assert.Equal(_originalArrowBytes, File.ReadAllBytes(arrowFile));
        Assert.Equal(_originalFarBytes, File.ReadAllBytes(farFile));
        Assert.Equal(_originalLockedBytes, File.ReadAllBytes(lockedFile));
    }

    [Fact]
    public void ApplyCursorPreset_CleanDot_OnlyModifiesTargetedCursor()
    {
        var log = new LogService();
        var roblox = new RobloxService(log, new MemoryService(log), new BackupService(log));
        using var service = new AssetCustomizationService(roblox, log, () => [_mockVersionDir]);

        // Target only ShiftLock
        var applyResult = service.ApplyCursorPreset(CursorPreset.CleanDot, CursorTarget.ShiftLock);
        Assert.True(applyResult.Success);

        var arrowFile = Path.Combine(_kmDir, "ArrowCursor.png");
        var lockedFile = Path.Combine(_texturesDir, "MouseLockedCursor.png");

        // Arrow cursor must remain unchanged
        Assert.Equal(_originalArrowBytes, File.ReadAllBytes(arrowFile));
        // ShiftLock must be changed to the CleanDot
        Assert.NotEqual(_originalLockedBytes, File.ReadAllBytes(lockedFile));

        // Restore
        service.RestoreCursors();
        Assert.Equal(_originalLockedBytes, File.ReadAllBytes(lockedFile));
    }

    [Fact]
    public void ApplyDeathSound_ClassicOof_AppliesSoundAndRestoresOriginal()
    {
        var log = new LogService();
        var roblox = new RobloxService(log, new MemoryService(log), new BackupService(log));
        using var service = new AssetCustomizationService(roblox, log, () => [_mockVersionDir]);

        var ouchFile = Path.Combine(_soundsDir, "ouch.ogg");

        // 1. Apply Classic OOF
        var applyResult = service.ApplyDeathSound(DeathSoundPreset.ClassicOof);
        Assert.True(applyResult.Success);

        var oofBytes = File.ReadAllBytes(ouchFile);
        Assert.NotEqual(_originalOuchBytes, oofBytes);
        Assert.True(oofBytes.Length > 100);
        // OGG header check
        Assert.Equal((byte)'O', oofBytes[0]);
        Assert.Equal((byte)'g', oofBytes[1]);
        Assert.Equal((byte)'g', oofBytes[2]);
        Assert.Equal((byte)'S', oofBytes[3]);

        // 2. Restore Death Sound
        var restoreResult = service.RestoreDeathSound();
        Assert.True(restoreResult.Success);
        Assert.Equal(_originalOuchBytes, File.ReadAllBytes(ouchFile));
    }

    [Fact]
    public void ApplyDeathSound_CustomOgg_AppliesCustomBytes()
    {
        var log = new LogService();
        var roblox = new RobloxService(log, new MemoryService(log), new BackupService(log));
        using var service = new AssetCustomizationService(roblox, log, () => [_mockVersionDir]);

        var customOggPath = Path.Combine(_testRoot, "custom_sound.ogg");
        var customBytes = Encoding.UTF8.GetBytes("CUSTOM_OGG_AUDIO_STREAM_DATA");
        File.WriteAllBytes(customOggPath, customBytes);

        var applyResult = service.ApplyDeathSound(DeathSoundPreset.Custom, customOggPath);
        Assert.True(applyResult.Success);

        var ouchFile = Path.Combine(_soundsDir, "ouch.ogg");
        Assert.Equal(customBytes, File.ReadAllBytes(ouchFile));

        service.RestoreDeathSound();
        Assert.Equal(_originalOuchBytes, File.ReadAllBytes(ouchFile));
    }

    [Fact]
    public void PlayPreview_RunsSafelyWithoutThrowing()
    {
        var log = new LogService();
        var roblox = new RobloxService(log, new MemoryService(log), new BackupService(log));
        using var service = new AssetCustomizationService(roblox, log, () => [_mockVersionDir]);

        var ex = Record.Exception(() =>
        {
            service.PlayDeathSoundPreview(DeathSoundPreset.ClassicOof);
            service.StopDeathSoundPreview();
        });

        Assert.Null(ex);
    }

    [Fact]
    public void ApplyCursorPreset_Roblox2013_ReplacesFilesCorrectly()
    {
        var log = new LogService();
        var roblox = new RobloxService(log, new MemoryService(log), new BackupService(log));
        using var service = new AssetCustomizationService(roblox, log, () => [_mockVersionDir]);

        var applyResult = service.ApplyCursorPreset(CursorPreset.Roblox2013, CursorTarget.Both);
        Assert.True(applyResult.Success);

        var arrowFile = Path.Combine(_kmDir, "ArrowCursor.png");
        Assert.NotEqual(_originalArrowBytes, File.ReadAllBytes(arrowFile));

        service.RestoreCursors();
        Assert.Equal(_originalArrowBytes, File.ReadAllBytes(arrowFile));
    }

    [Fact]
    public void ApplyCursorPreset_CleanCrosshair_ReplacesMouseOnly()
    {
        var log = new LogService();
        var roblox = new RobloxService(log, new MemoryService(log), new BackupService(log));
        using var service = new AssetCustomizationService(roblox, log, () => [_mockVersionDir]);

        var applyResult = service.ApplyCursorPreset(CursorPreset.CleanCrosshair, CursorTarget.Mouse);
        Assert.True(applyResult.Success);

        var arrowFile = Path.Combine(_kmDir, "ArrowCursor.png");
        var lockedFile = Path.Combine(_texturesDir, "MouseLockedCursor.png");

        Assert.NotEqual(_originalArrowBytes, File.ReadAllBytes(arrowFile));
        Assert.Equal(_originalLockedBytes, File.ReadAllBytes(lockedFile));

        service.RestoreCursors();
        Assert.Equal(_originalArrowBytes, File.ReadAllBytes(arrowFile));
    }

    [Fact]
    public void ApplyCursorPreset_Custom_ReplacesWithUserImage()
    {
        var log = new LogService();
        var roblox = new RobloxService(log, new MemoryService(log), new BackupService(log));
        using var service = new AssetCustomizationService(roblox, log, () => [_mockVersionDir]);

        var customPath = Path.Combine(_testRoot, "my_cursor.png");
        var customBytes = Encoding.UTF8.GetBytes("CUSTOM_USER_CURSOR_IMAGE_DATA");
        File.WriteAllBytes(customPath, customBytes);

        var applyResult = service.ApplyCursorPreset(CursorPreset.Custom, CursorTarget.ShiftLock, customPath);
        Assert.True(applyResult.Success);

        var lockedFile = Path.Combine(_texturesDir, "MouseLockedCursor.png");
        Assert.Equal(customBytes, File.ReadAllBytes(lockedFile));

        service.RestoreCursors();
        Assert.Equal(_originalLockedBytes, File.ReadAllBytes(lockedFile));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_testRoot))
                Directory.Delete(_testRoot, true);
        }
        catch { }
    }
}
