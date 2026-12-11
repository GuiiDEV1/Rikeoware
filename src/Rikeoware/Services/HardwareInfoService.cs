using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Rikeoware.Services;

public sealed class HardwareSnapshot
{
    public string CpuName { get; init; } = "Desconhecido";
    public int LogicalCores { get; init; } = Environment.ProcessorCount;
    public int RamGb { get; init; } = 8;
    public string GpuName { get; init; } = "Integrada / Básica";
    public string WindowsVersion { get; init; } = Environment.OSVersion.VersionString;

    public string Summary => $"{CpuName} ({LogicalCores} threads) · {RamGb} GB RAM · {GpuName}";

    public string Tier
    {
        get
        {
            var isDedicatedGpu = GpuName.Contains("GeForce", StringComparison.OrdinalIgnoreCase) ||
                                 GpuName.Contains("Radeon RX", StringComparison.OrdinalIgnoreCase) ||
                                 GpuName.Contains("RTX", StringComparison.OrdinalIgnoreCase) ||
                                 GpuName.Contains("GTX", StringComparison.OrdinalIgnoreCase) ||
                                 GpuName.Contains("Arc A", StringComparison.OrdinalIgnoreCase);

            if (RamGb < 8 || LogicalCores <= 4 || (!isDedicatedGpu && GpuName.Contains("Intel", StringComparison.OrdinalIgnoreCase)))
                return "PC Fraco (Batata)";

            if (RamGb <= 16 && isDedicatedGpu)
                return "PC Médio / Gamer";

            if (RamGb > 16 && isDedicatedGpu)
                return "PC Alto Desempenho";

            return "PC Intermediário";
        }
    }
}

public sealed class HardwareInfoService
{
    private readonly LogService _log;
    private HardwareSnapshot? _cached;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private class MEMORYSTATUSEX
    {
        public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

    public HardwareInfoService(LogService log)
    {
        _log = log;
    }

    public HardwareSnapshot GetSnapshot()
    {
        if (_cached is not null) return _cached;

        var cpu = ReadCpuName();
        var cores = Environment.ProcessorCount;
        var ramGb = ReadTotalRamGb();
        var gpu = ReadPrimaryGpu();

        _cached = new HardwareSnapshot
        {
            CpuName = cpu,
            LogicalCores = cores,
            RamGb = ramGb,
            GpuName = gpu,
            WindowsVersion = Environment.OSVersion.VersionString
        };

        _log.Info($"Hardware detectado: {_cached.Summary} [Classificação: {_cached.Tier}]");
        return _cached;
    }

    public string BuildAutoTunePrompt()
    {
        var hw = GetSnapshot();
        return $"Faça o Auto-Tune Inteligente para o meu computador. Especificações detectadas: {hw.CpuName} ({hw.LogicalCores} threads), {hw.RamGb} GB de memória RAM, Placa de Vídeo: {hw.GpuName}. Classifique o perfil do PC, explique quais gargalos (CPU vs GPU) você considerou e recomende o melhor conjunto de FastFlags e ajustes do Rikeoware para máxima estabilidade e FPS.";
    }

    private string ReadCpuName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            var name = key?.GetValue("ProcessorNameString") as string;
            if (!string.IsNullOrWhiteSpace(name))
                return CleanDeviceName(name);
        }
        catch (Exception ex)
        {
            _log.Warning($"Não foi possível ler o nome do processador: {ex.Message}");
        }

        var env = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER");
        return string.IsNullOrWhiteSpace(env) ? "Processador Genérico" : env;
    }

    private int ReadTotalRamGb()
    {
        try
        {
            var mem = new MEMORYSTATUSEX();
            if (GlobalMemoryStatusEx(mem) && mem.ullTotalPhys > 0)
            {
                var gb = (double)mem.ullTotalPhys / (1024 * 1024 * 1024);
                return Math.Max(1, (int)Math.Round(gb));
            }
        }
        catch (Exception ex)
        {
            _log.Warning($"Não foi possível obter memória RAM via GlobalMemoryStatusEx: {ex.Message}");
        }
        return 8;
    }

    private string ReadPrimaryGpu()
    {
        try
        {
            using var baseKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (baseKey is not null)
            {
                var candidates = new List<string>();
                foreach (var subName in baseKey.GetSubKeyNames())
                {
                    if (!subName.All(char.IsDigit)) continue;
                    using var subKey = baseKey.OpenSubKey(subName);
                    if (subKey?.GetValue("DriverDesc") is string desc && !string.IsNullOrWhiteSpace(desc))
                    {
                        var trimmed = desc.Trim();
                        if (!trimmed.Contains("Virtual", StringComparison.OrdinalIgnoreCase) &&
                            !trimmed.Contains("Remote", StringComparison.OrdinalIgnoreCase) &&
                            !trimmed.Contains("Basic Display", StringComparison.OrdinalIgnoreCase))
                        {
                            candidates.Add(trimmed);
                        }
                    }
                }

                var dedicated = candidates.FirstOrDefault(g =>
                    g.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                    g.Contains("GeForce", StringComparison.OrdinalIgnoreCase) ||
                    g.Contains("Radeon RX", StringComparison.OrdinalIgnoreCase) ||
                    g.Contains("Arc", StringComparison.OrdinalIgnoreCase));

                if (!string.IsNullOrEmpty(dedicated))
                    return CleanDeviceName(dedicated);

                if (candidates.Count > 0)
                    return CleanDeviceName(candidates[0]);
            }
        }
        catch (Exception ex)
        {
            _log.Warning($"Não foi possível obter placa de vídeo do registro: {ex.Message}");
        }

        return "Placa de Vídeo Padrão";
    }

    private static string CleanDeviceName(string name)
    {
        var cleaned = System.Text.RegularExpressions.Regex.Replace(name, @"\s+", " ").Trim();
        return cleaned;
    }
}
