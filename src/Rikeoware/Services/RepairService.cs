using System.Text.Json;

namespace Rikeoware.Services;

public sealed record RepairResult(bool Success, string Message, int FixedItems, IReadOnlyList<string> Details);

/// <summary>
/// Performs conservative, reversible repairs for the local Roblox integration.
/// Corrupt ClientAppSettings files are moved aside instead of overwritten.
/// </summary>
public sealed class RepairService(AppServices services)
{
    public Task<RepairResult> RepairAsync(CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        var details = new List<string>();
        var fixedItems = 0;
        try
        {
            AppPaths.EnsureCreated();
            foreach (var version in services.Roblox.GetVersionDirectories())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var clientSettings = Path.Combine(version, "ClientSettings");
                Directory.CreateDirectory(clientSettings);
                var file = Path.Combine(clientSettings, "ClientAppSettings.json");
                if (!File.Exists(file))
                {
                    File.WriteAllText(file, "{}\n");
                    fixedItems++;
                    details.Add($"Criado ClientAppSettings em {Path.GetFileName(version)}");
                    continue;
                }

                if (IsValidSettings(file)) continue;
                var quarantine = file + $".corrupt-{DateTime.Now:yyyyMMdd-HHmmss}";
                File.Move(file, quarantine, overwrite: false);
                File.WriteAllText(file, "{}\n");
                fixedItems++;
                details.Add($"Reparado ClientAppSettings em {Path.GetFileName(version)} (cópia original preservada)");
            }

            if (fixedItems == 0)
            {
                services.Log.Info("Reparo: nenhuma inconsistência encontrada.");
                return new RepairResult(true, "Nenhuma correção necessária. A instalação está saudável.", 0, details);
            }

            services.Log.Info($"Reparo: {fixedItems} item(ns) corrigido(s) com segurança.");
            return new RepairResult(true, $"{fixedItems} item(ns) corrigido(s) com segurança.", fixedItems, details);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            services.Log.Warning($"Reparo: falha ({ex.Message}).");
            return new RepairResult(false, "Não foi possível concluir o reparo. Nenhuma alteração adicional foi feita.", fixedItems, details);
        }
    }, cancellationToken);

    private static bool IsValidSettings(string path)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch { return false; }
    }
}
