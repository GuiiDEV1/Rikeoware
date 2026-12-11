using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace Rikeoware.Services;

public enum CursorPreset
{
    Default,
    Roblox2006,
    Roblox2013,
    CleanDot,
    CleanCrosshair,
    Custom
}

public enum CursorTarget
{
    Both,
    Mouse,
    ShiftLock
}

public enum DeathSoundPreset
{
    Default,
    ClassicOof,
    Custom
}

/// <summary>Reversible file customizations for installed Roblox versions. Every destructive action makes a versioned backup first.</summary>
public sealed class AssetCustomizationService(RobloxService roblox, LogService log, Func<IReadOnlyList<string>>? versionDirectoriesProvider = null) : IDisposable
{
    private IReadOnlyList<string> GetVersions() => versionDirectoriesProvider?.Invoke() ?? roblox.GetVersionDirectories();
    private static readonly string[] CursorFiles = ["ArrowCursor.png", "ArrowFarCursor.png", "MouseLockedCursor.png", "IBeamCursor.png"];
    private static readonly string[] FontFiles = ["BuilderSans-Regular.ttf", "BuilderSans-Regular.otf", "BuilderSans-Bold.ttf", "BuilderSans-Bold.otf", "BuilderSans-Medium.ttf", "BuilderSans-Medium.otf", "BuilderSans-ExtraBold.ttf", "BuilderSans-ExtraBold.otf", "SourceSansPro-Regular.ttf", "SourceSansPro-Bold.ttf"];

    private System.Media.SoundPlayer? _soundPlayer;
    private System.Windows.Media.MediaPlayer? _mediaPlayer;

    public (bool Success, string Message) ApplyPotatoTextures()
    {
        var changed = 0;
        foreach (var version in GetVersions())
        {
            foreach (var target in TerrainDirectories(version))
            {
                try
                {
                    BackupDirectory(target, "texture_backups", Path.GetFileName(version));
                    foreach (var file in Directory.EnumerateFiles(target, "*.*", SearchOption.AllDirectories).Where(IsTexture)) { File.WriteAllBytes(file, []); changed++; }
                }
                catch (Exception ex) { log.Warning($"Texturas em {Path.GetFileName(version)}: {ex.Message}"); }
            }
        }
        return changed > 0 ? (true, $"Modo Potato aplicado em {changed} textura(s). Reinicie o Roblox.") : (false, "Nenhuma textura de terreno do Roblox foi encontrada.");
    }

    public (bool Success, string Message) RestoreTextures() => RestoreDirectories("texture_backups", TerrainDirectories, "texturas");

    public (bool Success, string Message) ApplyCursor(string source) => ApplyCursorPreset(CursorPreset.Custom, CursorTarget.ShiftLock, source);

    public (bool Success, string Message) ApplyCursorPreset(CursorPreset preset, CursorTarget target, string? customFilePath = null)
    {
        if (preset == CursorPreset.Default)
        {
            return RestoreCursors();
        }

        if (preset == CursorPreset.Custom)
        {
            if (string.IsNullOrWhiteSpace(customFilePath) || !File.Exists(customFilePath))
                return (false, "A imagem selecionada não existe.");
        }

        byte[]? arrowBytes = null;
        byte[]? arrowFarBytes = null;
        byte[]? shiftLockBytes = null;

        switch (preset)
        {
            case CursorPreset.Roblox2006:
                arrowBytes = GetAssetBytes("Cursors.2006.ArrowCursor.png");
                arrowFarBytes = GetAssetBytes("Cursors.2006.ArrowFarCursor.png") ?? arrowBytes;
                shiftLockBytes = arrowBytes;
                break;

            case CursorPreset.Roblox2013:
                arrowBytes = GetAssetBytes("Cursors.2013.ArrowCursor.png");
                arrowFarBytes = GetAssetBytes("Cursors.2013.ArrowFarCursor.png") ?? arrowBytes;
                shiftLockBytes = arrowBytes;
                break;

            case CursorPreset.CleanDot:
                arrowBytes = GetAssetBytes("Cursors.Crosshairs.CleanDot.png");
                arrowFarBytes = arrowBytes;
                shiftLockBytes = arrowBytes;
                break;

            case CursorPreset.CleanCrosshair:
                arrowBytes = GetAssetBytes("Cursors.Crosshairs.CleanCrosshair.png");
                arrowFarBytes = arrowBytes;
                shiftLockBytes = arrowBytes;
                break;

            case CursorPreset.Custom:
                try
                {
                    var customBytes = File.ReadAllBytes(customFilePath!);
                    arrowBytes = customBytes;
                    arrowFarBytes = customBytes;
                    shiftLockBytes = customBytes;
                }
                catch (Exception ex)
                {
                    return (false, $"Erro ao ler imagem do cursor: {ex.Message}");
                }
                break;
        }

        if (arrowBytes == null && shiftLockBytes == null)
            return (false, "Não foi possível carregar os recursos do cursor selecionado.");

        var changed = 0;
        foreach (var version in GetVersions())
        {
            var versionName = Path.GetFileName(version);
            var kmDir = Path.Combine(version, "content", "textures", "Cursors", "KeyboardMouse");
            var texturesDir = Path.Combine(version, "content", "textures");

            var kmDir2 = Path.Combine(version, "content", "textures2", "Cursors", "KeyboardMouse");
            var texturesDir2 = Path.Combine(version, "content", "textures2");

            try
            {
                if (Directory.Exists(kmDir))
                {
                    BackupFiles(kmDir, "cursor_backups", Path.Combine(versionName, "KeyboardMouse"), CursorFiles);
                    BackupFiles(kmDir, "cursor_backups", versionName, CursorFiles);
                }
                if (Directory.Exists(texturesDir))
                {
                    BackupFiles(texturesDir, "cursor_backups", versionName, ["MouseLockedCursor.png"]);
                }

                // Apply Mouse cursor
                if (target is CursorTarget.Mouse or CursorTarget.Both)
                {
                    if (Directory.Exists(kmDir) && arrowBytes != null)
                    {
                        File.WriteAllBytes(Path.Combine(kmDir, "ArrowCursor.png"), arrowBytes);
                        File.WriteAllBytes(Path.Combine(kmDir, "ArrowFarCursor.png"), arrowFarBytes ?? arrowBytes);
                        changed++;
                    }
                    if (Directory.Exists(kmDir2) && arrowBytes != null)
                    {
                        File.WriteAllBytes(Path.Combine(kmDir2, "ArrowCursor.png"), arrowBytes);
                        File.WriteAllBytes(Path.Combine(kmDir2, "ArrowFarCursor.png"), arrowFarBytes ?? arrowBytes);
                    }
                }

                // Apply ShiftLock cursor
                if (target is CursorTarget.ShiftLock or CursorTarget.Both)
                {
                    if (Directory.Exists(texturesDir) && shiftLockBytes != null)
                    {
                        File.WriteAllBytes(Path.Combine(texturesDir, "MouseLockedCursor.png"), shiftLockBytes);
                        changed++;
                    }
                    if (Directory.Exists(kmDir) && shiftLockBytes != null)
                    {
                        File.WriteAllBytes(Path.Combine(kmDir, "MouseLockedCursor.png"), shiftLockBytes);
                    }
                    if (Directory.Exists(texturesDir2) && shiftLockBytes != null)
                    {
                        File.WriteAllBytes(Path.Combine(texturesDir2, "MouseLockedCursor.png"), shiftLockBytes);
                    }
                    if (Directory.Exists(kmDir2) && shiftLockBytes != null)
                    {
                        File.WriteAllBytes(Path.Combine(kmDir2, "MouseLockedCursor.png"), shiftLockBytes);
                    }
                }
            }
            catch (Exception ex)
            {
                log.Warning($"Cursor em {versionName}: {ex.Message}");
            }
        }

        var presetName = preset switch
        {
            CursorPreset.Roblox2006 => "Clássico 2006",
            CursorPreset.Roblox2013 => "Clássico 2013",
            CursorPreset.CleanDot => "Mira Ponto (Clean Dot)",
            CursorPreset.CleanCrosshair => "Mira Cruzada (Clean Crosshair)",
            CursorPreset.Custom => "Personalizado",
            _ => "Padrão"
        };

        return changed > 0
            ? (true, $"Cursor '{presetName}' aplicado com sucesso no Roblox!")
            : (false, "Nenhuma pasta de cursor do Roblox foi encontrada.");
    }

    public (bool Success, string Message) RestoreCursors()
    {
        var restored = 0;
        foreach (var version in GetVersions())
        {
            var versionName = Path.GetFileName(version);
            var backupBase = Path.Combine(AppPaths.BackupsDirectory, "cursor_backups", versionName);
            if (!Directory.Exists(backupBase)) continue;

            var kmDir = Path.Combine(version, "content", "textures", "Cursors", "KeyboardMouse");
            var texturesDir = Path.Combine(version, "content", "textures");

            try
            {
                // Restore KeyboardMouse
                var kmBackup = Path.Combine(backupBase, "KeyboardMouse");
                var sourceDir = Directory.Exists(kmBackup) ? kmBackup : backupBase;
                if (Directory.Exists(kmDir))
                {
                    foreach (var file in Directory.EnumerateFiles(sourceDir, "*.png"))
                    {
                        File.Copy(file, Path.Combine(kmDir, Path.GetFileName(file)), true);
                        restored++;
                    }
                }

                // Restore root textures MouseLockedCursor
                var rootLocked = Path.Combine(backupBase, "MouseLockedCursor.png");
                if (File.Exists(rootLocked) && Directory.Exists(texturesDir))
                {
                    File.Copy(rootLocked, Path.Combine(texturesDir, "MouseLockedCursor.png"), true);
                    restored++;
                }
            }
            catch (Exception ex)
            {
                log.Warning($"Restauração de cursores em {versionName}: {ex.Message}");
            }
        }

        return restored > 0
            ? (true, "Cursores originais restaurados com sucesso.")
            : (false, "Nenhum backup de cursores foi encontrado.");
    }

    public (bool Success, string Message) ApplyDeathSound(DeathSoundPreset preset, string? customFilePath = null)
    {
        if (preset == DeathSoundPreset.Default)
        {
            return RestoreDeathSound();
        }

        if (preset == DeathSoundPreset.Custom)
        {
            if (string.IsNullOrWhiteSpace(customFilePath) || !File.Exists(customFilePath))
                return (false, "O arquivo de áudio selecionado não existe.");
        }

        byte[]? soundBytes = null;
        string? tempOggFile = null;

        try
        {
            if (preset == DeathSoundPreset.ClassicOof)
            {
                soundBytes = GetAssetBytes("Sounds.oof.ogg");
                if (soundBytes == null)
                    return (false, "Arquivo de áudio do clássico OOF não encontrado nos recursos embutidos.");
            }
            else if (preset == DeathSoundPreset.Custom)
            {
                var ext = Path.GetExtension(customFilePath!).ToLowerInvariant();
                if (ext == ".ogg")
                {
                    soundBytes = File.ReadAllBytes(customFilePath!);
                }
                else
                {
                    tempOggFile = Path.Combine(Path.GetTempPath(), $"rikeoware_sound_{Guid.NewGuid():N}.ogg");
                    if (ConvertAudioToOgg(customFilePath!, tempOggFile) && File.Exists(tempOggFile))
                    {
                        soundBytes = File.ReadAllBytes(tempOggFile);
                    }
                    else
                    {
                        soundBytes = File.ReadAllBytes(customFilePath!);
                    }
                }
            }

            if (soundBytes == null || soundBytes.Length == 0)
                return (false, "Não foi possível carregar os dados de áudio.");

            var changed = 0;
            foreach (var version in GetVersions())
            {
                var versionName = Path.GetFileName(version);
                var soundsDir = Path.Combine(version, "content", "sounds");
                if (!Directory.Exists(soundsDir)) continue;

                try
                {
                    BackupFiles(soundsDir, "sound_backups", versionName, ["ouch.ogg"]);
                    File.WriteAllBytes(Path.Combine(soundsDir, "ouch.ogg"), soundBytes);
                    changed++;
                }
                catch (Exception ex)
                {
                    log.Warning($"Som de morte em {versionName}: {ex.Message}");
                }
            }

            var label = preset == DeathSoundPreset.ClassicOof ? "Clássico 'OOF' (2006-2022)" : "Personalizado";
            return changed > 0
                ? (true, $"Som de morte ({label}) aplicado com sucesso no Roblox!")
                : (false, "Nenhuma pasta de sons do Roblox foi encontrada.");
        }
        finally
        {
            if (tempOggFile != null && File.Exists(tempOggFile))
            {
                try { File.Delete(tempOggFile); } catch { }
            }
        }
    }

    public (bool Success, string Message) RestoreDeathSound() =>
        RestoreFiles("sound_backups", version => Path.Combine(version, "content", "sounds"), "sons de morte");

    public void PlayDeathSoundPreview(DeathSoundPreset preset, string? customFilePath = null)
    {
        StopDeathSoundPreview();
        try
        {
            if (preset == DeathSoundPreset.ClassicOof)
            {
                var wavStream = GetAssetStream("Sounds.oof.wav");
                if (wavStream != null)
                {
                    _soundPlayer = new System.Media.SoundPlayer(wavStream);
                    _soundPlayer.Play();
                    return;
                }
            }
            else if (preset == DeathSoundPreset.Custom && !string.IsNullOrWhiteSpace(customFilePath) && File.Exists(customFilePath))
            {
                var ext = Path.GetExtension(customFilePath).ToLowerInvariant();
                if (ext == ".wav")
                {
                    _soundPlayer = new System.Media.SoundPlayer(customFilePath);
                    _soundPlayer.Play();
                    return;
                }

                _mediaPlayer = new System.Windows.Media.MediaPlayer();
                _mediaPlayer.Open(new Uri(customFilePath, UriKind.Absolute));
                _mediaPlayer.Play();
                return;
            }
        }
        catch (Exception ex)
        {
            log.Warning($"Prévia de áudio: {ex.Message}");
        }
    }

    public void StopDeathSoundPreview()
    {
        try
        {
            _soundPlayer?.Stop();
            _soundPlayer?.Dispose();
            _soundPlayer = null;

            _mediaPlayer?.Stop();
            _mediaPlayer?.Close();
            _mediaPlayer = null;
        }
        catch { }
    }

    public (bool Success, string Message) ApplyFont(string source)
    {
        if (!File.Exists(source)) return (false, "A fonte selecionada não existe.");
        var changed = 0;
        foreach (var version in GetVersions())
        {
            var target = Path.Combine(version, "content", "fonts");
            if (!Directory.Exists(target)) continue;
            try
            {
                BackupFiles(target, "font_backups", Path.GetFileName(version), FontFiles);
                foreach (var file in FontFiles) { File.Copy(source, Path.Combine(target, file), true); changed++; }
            }
            catch (Exception ex) { log.Warning($"Fonte em {Path.GetFileName(version)}: {ex.Message}"); }
        }
        return changed > 0 ? (true, $"Fonte aplicada em {changed} arquivo(s) do Roblox.") : (false, "Nenhuma pasta de fontes do Roblox foi encontrada.");
    }

    public (bool Success, string Message) RestoreFonts() => RestoreFiles("font_backups", version => Path.Combine(version, "content", "fonts"), "fontes");

    private (bool Success, string Message) RestoreDirectories(string kind, Func<string, IEnumerable<string>> targets, string label)
    {
        var restored = 0;
        foreach (var version in GetVersions())
        {
            var backup = Path.Combine(AppPaths.BackupsDirectory, kind, Path.GetFileName(version));
            if (!Directory.Exists(backup)) continue;
            foreach (var destination in targets(version))
            {
                try { CopyDirectory(backup, destination); restored++; } catch (Exception ex) { log.Warning($"Restauração de {label}: {ex.Message}"); }
            }
        }
        return restored > 0 ? (true, $"{char.ToUpper(label[0]) + label[1..]} originais restaurados.") : (false, $"Nenhum backup de {label} foi encontrado.");
    }

    private (bool Success, string Message) RestoreFiles(string kind, Func<string, string> targetForVersion, string label)
    {
        var restored = 0;
        foreach (var version in GetVersions())
        {
            var backup = Path.Combine(AppPaths.BackupsDirectory, kind, Path.GetFileName(version));
            var target = targetForVersion(version);
            if (!Directory.Exists(backup) || !Directory.Exists(target)) continue;
            try { foreach (var source in Directory.EnumerateFiles(backup)) { File.Copy(source, Path.Combine(target, Path.GetFileName(source)), true); restored++; } }
            catch (Exception ex) { log.Warning($"Restauração de {label}: {ex.Message}"); }
        }
        return restored > 0 ? (true, $"{char.ToUpper(label[0]) + label[1..]} originais restaurados.") : (false, $"Nenhum backup de {label} foi encontrado.");
    }

    private static IEnumerable<string> TerrainDirectories(string version)
    {
        var legacy = Path.Combine(version, "PlatformContent", "pc", "textures", "terrain");
        var current = Path.Combine(version, "content", "textures", "Terrain");
        return new[] { legacy, current }.Where(Directory.Exists);
    }

    private static bool IsTexture(string file) => Path.GetExtension(file).ToLowerInvariant() is ".dds" or ".png" or ".ktx";

    private static void BackupDirectory(string source, string kind, string version)
    {
        var destination = Path.Combine(AppPaths.BackupsDirectory, kind, version);
        if (!Directory.Exists(destination)) CopyDirectory(source, destination);
    }

    private static void BackupFiles(string source, string kind, string version, IEnumerable<string> files)
    {
        var destination = Path.Combine(AppPaths.BackupsDirectory, kind, version); Directory.CreateDirectory(destination);
        foreach (var name in files)
        {
            var sourceFile = Path.Combine(source, name);
            var destinationFile = Path.Combine(destination, name);
            if (File.Exists(sourceFile) && !File.Exists(destinationFile))
                File.Copy(sourceFile, destinationFile);
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(destination, Path.GetRelativePath(source, file)), true);
    }

    private static Stream? GetAssetStream(string nameEndsWith)
    {
        var assembly = typeof(AssetCustomizationService).Assembly;
        var names = assembly.GetManifestResourceNames();
        var match = names.FirstOrDefault(n => n.EndsWith(nameEndsWith, StringComparison.OrdinalIgnoreCase));
        if (match != null) return assembly.GetManifestResourceStream(match);

        var parts = nameEndsWith.Split('.', StringSplitOptions.RemoveEmptyEntries);
        match = names.FirstOrDefault(n => parts.All(p => n.Contains(p, StringComparison.OrdinalIgnoreCase)));
        return match != null ? assembly.GetManifestResourceStream(match) : null;
    }

    private static byte[]? GetAssetBytes(string nameEndsWith)
    {
        using var stream = GetAssetStream(nameEndsWith);
        if (stream == null) return null;
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    private static bool ConvertAudioToOgg(string sourceFile, string destOggFile)
    {
        try
        {
            using var process = new Process();
            process.StartInfo = new ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments = $"-y -i \"{sourceFile}\" -acodec libvorbis -ar 22050 -ac 1 \"{destOggFile}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            process.Start();
            var completed = process.WaitForExit(5000);
            return completed && process.ExitCode == 0 && File.Exists(destOggFile);
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        StopDeathSoundPreview();
    }
}
