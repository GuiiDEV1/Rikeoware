using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace Rikeoware.Services;

public sealed class BackupService(LogService log)
{
    private const int MaxBackups = 10;
    private const int MaxPreImportBackups = 10;

    public bool Create(string sourceFile)
    {
        try
        {
            if (!File.Exists(sourceFile)) return false;
            AppPaths.EnsureCreated();

            var sourceBytes = File.ReadAllBytes(sourceFile);
            var latest = GetLatest();
            if (latest is not null && File.Exists(latest))
            {
                var latestBytes = File.ReadAllBytes(latest);
                if (sourceBytes.AsSpan().SequenceEqual(latestBytes))
                {
                    Prune();
                    return false;
                }
            }

            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            var name = Path.GetFileNameWithoutExtension(sourceFile);
            var destination = Path.Combine(AppPaths.BackupsDirectory, $"{name}-{stamp}-{Guid.NewGuid():N}.json");
            File.WriteAllBytes(destination, sourceBytes);
            Prune();
            log.Info($"Backup automático criado antes da aplicação ({Path.GetFileName(destination)}).");
            return true;
        }
        catch (Exception ex) { log.Warning($"Backup automático indisponível: {ex.Message}"); return false; }
    }

    public string? GetLatest()
    {
        try
        {
            AppPaths.EnsureCreated();
            return Directory.EnumerateFiles(AppPaths.BackupsDirectory, "ClientAppSettings-*.json")
                .OrderByDescending(File.GetCreationTimeUtc)
                .FirstOrDefault();
        }
        catch (Exception ex) { log.Warning($"Não foi possível localizar o backup mais recente: {ex.Message}"); return null; }
    }

    private static void Prune()
    {
        var jsonBackups = Directory.EnumerateFiles(AppPaths.BackupsDirectory, "ClientAppSettings-*.json")
            .Select(path => new FileInfo(path)).OrderByDescending(x => x.CreationTimeUtc).ToList();
        foreach (var file in jsonBackups.Skip(MaxBackups))
        {
            try { file.Delete(); } catch { }
        }

        var preBackups = Directory.EnumerateFiles(AppPaths.BackupsDirectory, "*.pre-*")
            .Select(path => new FileInfo(path)).OrderByDescending(x => x.CreationTimeUtc).ToList();
        foreach (var file in preBackups.Skip(MaxPreImportBackups))
        {
            try { file.Delete(); } catch { }
        }
    }

    /// <summary>
    /// Exports all user data, settings, active FastFlags, presets, game profiles and accounts
    /// into a single compressed .noozybackup archive.
    /// </summary>
    public (bool Success, string Message, int ItemCount) ExportPackage(string destinationPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(destinationPath))
                return (false, "Caminho de destino inválido.", 0);

            var dir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            if (File.Exists(destinationPath)) File.Delete(destinationPath);

            var candidateFiles = new (string FileName, string FullPath)[]
            {
                ("settings.json", AppPaths.SettingsFile),
                ("user_flags.json", AppPaths.FlagsFile),
                ("custom_presets.json", AppPaths.PresetsFile),
                ("game_profiles.json", AppPaths.GameProfilesFile),
                ("quick_games.json", AppPaths.QuickGamesFile),
                ("accounts.json", AppPaths.AccountsFile)
            };

            var includedFiles = new List<string>();

            using (var zip = ZipFile.Open(destinationPath, ZipArchiveMode.Create))
            {
                foreach (var (fileName, fullPath) in candidateFiles)
                {
                    if (File.Exists(fullPath) && new FileInfo(fullPath).Length > 0)
                    {
                        zip.CreateEntryFromFile(fullPath, fileName, CompressionLevel.Optimal);
                        includedFiles.Add(fileName);
                    }
                }

                var manifest = new
                {
                    format = "noozybackup",
                    version = 1,
                    createdAtUtc = DateTime.UtcNow.ToString("o"),
                    appVersion = "Rikeoware 2.0",
                    files = includedFiles
                };

                var manifestEntry = zip.CreateEntry("manifest.json", CompressionLevel.Optimal);
                using var writer = new StreamWriter(manifestEntry.Open());
                writer.Write(JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
            }

            log.Info($"Backup completo exportado para {Path.GetFileName(destinationPath)} ({includedFiles.Count} arquivos incluídos).");
            return (true, $"Backup completo criado com sucesso ({includedFiles.Count} arquivos incluídos).", includedFiles.Count);
        }
        catch (Exception ex)
        {
            log.Warning($"Falha ao exportar backup completo: {ex.Message}");
            return (false, $"Erro ao exportar backup: {ex.Message}", 0);
        }
    }

    /// <summary>
    /// Restores a .noozybackup archive into the user's LocalAppData folder, creating safety copies
    /// before overwriting.
    /// </summary>
    public (bool Success, string Message, int RestoredCount) ImportPackage(string sourcePath)
    {
        try
        {
            if (!File.Exists(sourcePath))
                return (false, "Arquivo de backup não encontrado.", 0);

            var fileInfo = new FileInfo(sourcePath);
            if (fileInfo.Length == 0)
                return (false, "Arquivo de backup vazio.", 0);

            AppPaths.EnsureCreated();

            var allowedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "settings.json",
                "user_flags.json",
                "custom_presets.json",
                "game_profiles.json",
                "quick_games.json",
                "accounts.json"
            };

            var restoredCount = 0;

            using (var zip = ZipFile.OpenRead(sourcePath))
            {
                var manifestEntry = zip.GetEntry("manifest.json");
                if (manifestEntry is null)
                {
                    return (false, "Arquivo inválido: manifest.json não encontrado no pacote.", 0);
                }

                var backupStamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                foreach (var entry in zip.Entries)
                {
                    if (string.Equals(entry.Name, "manifest.json", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!allowedFiles.Contains(entry.Name)) continue;
                    if (entry.FullName.Contains("..") || entry.FullName.Contains('/') || entry.FullName.Contains('\\')) continue;

                    var destPath = Path.Combine(AppPaths.DataDirectory, entry.Name);
                    if (File.Exists(destPath))
                    {
                        var safetyBackup = Path.Combine(AppPaths.BackupsDirectory, $"{entry.Name}.pre-import-{backupStamp}");
                        try { File.Copy(destPath, safetyBackup, overwrite: true); } catch { }
                    }

                    entry.ExtractToFile(destPath, overwrite: true);
                    restoredCount++;
                }
            }

            log.Info($"Backup completo importado com sucesso de {Path.GetFileName(sourcePath)} ({restoredCount} arquivos restaurados).");
            return (true, $"Backup restaurado com sucesso ({restoredCount} arquivos atualizados).", restoredCount);
        }
        catch (Exception ex)
        {
            log.Warning($"Falha ao importar backup completo: {ex.Message}");
            return (false, $"Erro ao restaurar backup: {ex.Message}", 0);
        }
    }
}
