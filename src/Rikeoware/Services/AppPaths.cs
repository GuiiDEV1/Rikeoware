namespace Rikeoware.Services;

public static class AppPaths
{
    public static string LegacyDataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Noozy" + "Strap");
    public static string DataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rikeoware");
    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");
    public static string FlagsFile => Path.Combine(DataDirectory, "user_flags.json");
    public static string PresetsFile => Path.Combine(DataDirectory, "custom_presets.json");
    public static string LogDirectory => Path.Combine(DataDirectory, "logs");
    public static string SessionLogsDirectory => Path.Combine(LogDirectory, "sessoes");
    public static string LatestSessionLogFile => Path.Combine(SessionLogsDirectory, "ultima_sessao.txt");
    public static string OffsetsCacheFile => Path.Combine(DataDirectory, "offsets_cache.json");
    public static string BackupsDirectory => Path.Combine(DataDirectory, "backups");
    public static string HistoryFile => Path.Combine(DataDirectory, "change_history.json");
    public static string GameProfilesFile => Path.Combine(DataDirectory, "game_profiles.json");
    public static string SessionsFile => Path.Combine(DataDirectory, "play_sessions.json");
    public static string RecoveryFile => Path.Combine(DataDirectory, "recovery_state.json");
    public static string AccountsFile => Path.Combine(DataDirectory, "accounts.json");
    public static string BrowserProfilesDirectory => Path.Combine(DataDirectory, "browser-profiles");
    public static string QuickGamesFile => Path.Combine(DataDirectory, "quick_games.json");
    public static string IconsDirectory => Path.Combine(DataDirectory, "icons");

    public static string InstallDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Rikeoware");
    public static string InstallExePath => Path.Combine(InstallDirectory, "Rikeoware.exe");
    public static string StartMenuShortcutPath
    {
        get
        {
            var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            if (string.IsNullOrWhiteSpace(programs))
            {
                programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Start Menu\Programs");
            }
            return Path.Combine(programs, "Rikeoware.lnk");
        }
    }
    public static string DesktopShortcutPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Rikeoware.lnk");

    public static void EnsureCreated()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(LogDirectory);
        Directory.CreateDirectory(SessionLogsDirectory);
        Directory.CreateDirectory(BackupsDirectory);
        Directory.CreateDirectory(BrowserProfilesDirectory);
        Directory.CreateDirectory(IconsDirectory);
    }

    public static (bool Success, int CopiedCount, string Message) MigrateFromLegacyRikeoware()
    {
        try
        {
            if (!Directory.Exists(LegacyDataDirectory))
            {
                return (false, 0, "Nenhuma configuração antiga do Rikeoware foi encontrada neste computador.");
            }

            Directory.CreateDirectory(DataDirectory);
            Directory.CreateDirectory(BackupsDirectory);
            Directory.CreateDirectory(IconsDirectory);

            var files = new[]
            {
                "settings.json", "user_flags.json", "custom_presets.json", "offsets_cache.json",
                "change_history.json", "game_profiles.json", "play_sessions.json",
                "accounts.json", "quick_games.json"
            };
            var copied = 0;
            foreach (var name in files)
            {
                var src = Path.Combine(LegacyDataDirectory, name);
                var dst = Path.Combine(DataDirectory, name);
                if (File.Exists(src))
                {
                    File.Copy(src, dst, overwrite: true);
                    copied++;
                }
            }
            copied += CopyDirectoryOverwrite(Path.Combine(LegacyDataDirectory, "backups"), BackupsDirectory);
            copied += CopyDirectoryOverwrite(Path.Combine(LegacyDataDirectory, "icons"), IconsDirectory);
            File.WriteAllText(Path.Combine(DataDirectory, ".migrated_from_rikeoware"), DateTime.UtcNow.ToString("O"));

            return copied > 0
                ? (true, copied, $"Migração concluída: {copied} arquivo(s) importado(s) do Rikeoware.")
                : (false, 0, "A pasta do Rikeoware existe, mas não há arquivos de configuração para migrar.");
        }
        catch (Exception ex)
        {
            return (false, 0, $"Falha ao migrar configurações: {ex.Message}");
        }
    }

    private static int CopyDirectoryOverwrite(string srcDir, string dstDir)
    {
        if (!Directory.Exists(srcDir)) return 0;
        Directory.CreateDirectory(dstDir);
        var count = 0;
        foreach (var file in Directory.EnumerateFiles(srcDir))
        {
            var dst = Path.Combine(dstDir, Path.GetFileName(file));
            File.Copy(file, dst, overwrite: true);
            count++;
        }
        return count;
    }
}
