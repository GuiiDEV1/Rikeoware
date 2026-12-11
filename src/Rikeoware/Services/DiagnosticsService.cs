namespace Rikeoware.Services;

public enum DiagnosticStatus { Passed, Warning, Failed }

public sealed record DiagnosticResult(string Name, string Detail, DiagnosticStatus Status);

public sealed class DiagnosticsService(AppServices services)
{
    public Task<IReadOnlyList<DiagnosticResult>> RunAsync() => Task.Run<IReadOnlyList<DiagnosticResult>>(() =>
    [
        CheckRobloxInstallation(),
        CheckRobloxProcess(),
        CheckFastFlags(),
        CheckOffsets(),
        CheckDataDirectory(),
        CheckBackups(),
        CheckDiscord()
    ]);

    private DiagnosticResult CheckRobloxInstallation()
    {
        var installed = services.Roblox.GetVersionDirectories().Count;
        return installed > 0
            ? new("Instalação do Roblox", $"{installed} versão(ões) encontrada(s).", DiagnosticStatus.Passed)
            : new("Instalação do Roblox", "Nenhuma versão encontrada em LocalAppData.", DiagnosticStatus.Failed);
    }

    private DiagnosticResult CheckRobloxProcess() => services.Roblox.IsRunning
        ? new("Processo do Roblox", "O cliente está em execução.", DiagnosticStatus.Passed)
        : new("Processo do Roblox", "O Roblox está fechado no momento.", DiagnosticStatus.Warning);

    private DiagnosticResult CheckFastFlags() => services.FastFlags.Flags.Count > 0
        ? new("FastFlags carregadas", $"{services.FastFlags.Flags.Count} flag(s) disponíveis.", DiagnosticStatus.Passed)
        : new("FastFlags carregadas", "Nenhuma FastFlag personalizada foi carregada.", DiagnosticStatus.Warning);

    private DiagnosticResult CheckOffsets() => services.Roblox.Memory.OffsetCount > 0
        ? new("Suporte de memória", $"{services.Roblox.Memory.OffsetCount} offsets disponíveis.", DiagnosticStatus.Passed)
        : new("Suporte de memória", "Offsets ainda não sincronizados; o modo JSON continua disponível.", DiagnosticStatus.Warning);

    private static DiagnosticResult CheckDataDirectory()
    {
        try
        {
            AppPaths.EnsureCreated();
            var probe = Path.Combine(AppPaths.DataDirectory, $".diagnostic-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return new("Dados do aplicativo", "A pasta de dados está acessível para leitura e gravação.", DiagnosticStatus.Passed);
        }
        catch (Exception ex) { return new("Dados do aplicativo", $"Não foi possível gravar na pasta local ({ex.Message}).", DiagnosticStatus.Failed); }
    }

    private static DiagnosticResult CheckBackups()
    {
        try
        {
            var count = Directory.Exists(AppPaths.BackupsDirectory) ? Directory.EnumerateFiles(AppPaths.BackupsDirectory, "*.json").Count() : 0;
            return count > 0
                ? new("Backups", $"{count} backup(s) disponível(is) para restauração.", DiagnosticStatus.Passed)
                : new("Backups", "Ainda não existem backups; eles serão criados antes da próxima aplicação.", DiagnosticStatus.Warning);
        }
        catch (Exception ex) { return new("Backups", $"Não foi possível ler a pasta de backups ({ex.Message}).", DiagnosticStatus.Warning); }
    }

    private DiagnosticResult CheckDiscord()
    {
        if (!services.Settings.Current.DiscordPresenceEnabled)
            return new("Discord Rich Presence", "Desativado nas configurações.", DiagnosticStatus.Warning);
        return services.Discord.IsConnected
            ? new("Discord Rich Presence", "Conectado ao Discord.", DiagnosticStatus.Passed)
            : new("Discord Rich Presence", "Ativado, mas ainda não conectado ao Discord.", DiagnosticStatus.Warning);
    }
}
