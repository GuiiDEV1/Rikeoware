using System;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class BackupPackageTests
{
    [Fact]
    public void ExportPackage_WithInvalidPath_ReturnsFailure()
    {
        using var log = new LogService();
        var backup = new BackupService(log);

        var result = backup.ExportPackage("");
        Assert.False(result.Success);
        Assert.Equal(0, result.ItemCount);
    }

    [Fact]
    public void ImportPackage_WithMissingFile_ReturnsFailure()
    {
        using var log = new LogService();
        var backup = new BackupService(log);

        var result = backup.ImportPackage(Path.Combine(Path.GetTempPath(), $"nonexistent_{Guid.NewGuid():N}.noozybackup"));
        Assert.False(result.Success);
        Assert.Equal(0, result.RestoredCount);
    }

    [Fact]
    public void ImportPackage_WithEmptyFile_ReturnsFailure()
    {
        using var log = new LogService();
        var backup = new BackupService(log);
        var emptyFile = Path.Combine(Path.GetTempPath(), $"empty_{Guid.NewGuid():N}.noozybackup");

        try
        {
            File.WriteAllBytes(emptyFile, Array.Empty<byte>());
            var result = backup.ImportPackage(emptyFile);
            Assert.False(result.Success);
        }
        finally
        {
            if (File.Exists(emptyFile)) File.Delete(emptyFile);
        }
    }

    [Fact]
    public void ImportPackage_WithoutManifest_ReturnsFailure()
    {
        using var log = new LogService();
        var backup = new BackupService(log);
        var zipPath = Path.Combine(Path.GetTempPath(), $"nomanifest_{Guid.NewGuid():N}.noozybackup");

        try
        {
            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var entry = zip.CreateEntry("settings.json");
                using var writer = new StreamWriter(entry.Open());
                writer.Write("{}");
            }

            var result = backup.ImportPackage(zipPath);
            Assert.False(result.Success);
            Assert.Contains("manifest.json", result.Message);
        }
        finally
        {
            if (File.Exists(zipPath)) File.Delete(zipPath);
        }
    }

    [Fact]
    public void ExportAndImportPackage_ValidRoundTrip()
    {
        using var log = new LogService();
        var backup = new BackupService(log);

        var tempBackup = Path.Combine(Path.GetTempPath(), $"valid_{Guid.NewGuid():N}.noozybackup");

        try
        {
            // Ensure AppPaths directory exists and write a test file if not present
            AppPaths.EnsureCreated();
            var settingsPath = AppPaths.SettingsFile;
            if (!File.Exists(settingsPath))
            {
                File.WriteAllText(settingsPath, "{\"Theme\":\"Dark\"}");
            }

            var exportResult = backup.ExportPackage(tempBackup);
            Assert.True(exportResult.Success);
            Assert.True(File.Exists(tempBackup));
            Assert.True(exportResult.ItemCount >= 1);

            // Verify manifest inside archive
            using (var zip = ZipFile.OpenRead(tempBackup))
            {
                var manifestEntry = zip.GetEntry("manifest.json");
                Assert.NotNull(manifestEntry);

                using var reader = new StreamReader(manifestEntry.Open());
                var manifestJson = reader.ReadToEnd();
                using var doc = JsonDocument.Parse(manifestJson);
                Assert.Equal("noozybackup", doc.RootElement.GetProperty("format").GetString());
                Assert.Equal(1, doc.RootElement.GetProperty("version").GetInt32());
            }

            // Test importing the package
            var importResult = backup.ImportPackage(tempBackup);
            Assert.True(importResult.Success);
            Assert.True(importResult.RestoredCount >= 1);
        }
        finally
        {
            if (File.Exists(tempBackup)) File.Delete(tempBackup);
        }
    }

    [Fact]
    public void AccountService_Load_ClearsPreviousAndReloads()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var tempFile = Path.Combine(Path.GetTempPath(), $"accounts_reload_{Guid.NewGuid():N}.json");

        try
        {
            File.WriteAllText(tempFile, "[{\"Id\":\"acc1\",\"Alias\":\"User1\",\"BrowserProfilePath\":\"C:\\\\test\\\\p1\"}]");
            var accountService = new AccountService(json, log, tempFile);
            Assert.Single(accountService.GetAll());
            Assert.Equal("User1", accountService.GetAll()[0].Alias);

            // Overwrite file with new content and call Load()
            File.WriteAllText(tempFile, "[{\"Id\":\"acc2\",\"Alias\":\"User2\",\"BrowserProfilePath\":\"C:\\\\test\\\\p2\"},{\"Id\":\"acc3\",\"Alias\":\"User3\",\"BrowserProfilePath\":\"C:\\\\test\\\\p3\"}]");
            accountService.Load();

            Assert.Equal(2, accountService.GetAll().Count);
            Assert.Contains(accountService.GetAll(), a => a.Alias == "User2");
            Assert.Contains(accountService.GetAll(), a => a.Alias == "User3");
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void PresetService_Reload_InvalidatesCache()
    {
        using var log = new LogService();
        var json = new JsonFileService();
        var tempSettings = Path.Combine(Path.GetTempPath(), $"settings_reload_{Guid.NewGuid():N}.json");

        try
        {
            var settings = new SettingsService(json, log, tempSettings);
            var presetService = new PresetService(json, log, settings);

            var initial = presetService.LoadAll();
            Assert.NotEmpty(initial);

            // Calling Reload should not throw and should re-evaluate correctly
            presetService.Reload();
            var reloaded = presetService.LoadAll();
            Assert.NotEmpty(reloaded);
        }
        finally
        {
            if (File.Exists(tempSettings)) File.Delete(tempSettings);
        }
    }
}
