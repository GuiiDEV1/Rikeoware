using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class ProcessOptimizationService : IDisposable
{
    private readonly LogService _log;
    private readonly SettingsService _settings;
    private readonly object _gate = new();

    private bool _timerResolutionApplied;
    private uint _originalTimerResolution;
    private int _lastOptimizedPid;

    public bool IsTimerResolutionApplied => _timerResolutionApplied;
    public uint OriginalTimerResolution => _originalTimerResolution;

    public ProcessOptimizationService(LogService log, SettingsService settings)
    {
        _log = log;
        _settings = settings;
    }

    #region Dynamic Native Resolution (IAT Hardening)
    private static T? ResolveProc<T>(string moduleName, string procName) where T : Delegate
    {
        var hMod = GetModuleHandle(moduleName);
        if (hMod == IntPtr.Zero)
        {
            hMod = LoadLibrary(moduleName);
            if (hMod == IntPtr.Zero) return null;
        }
        var pFunc = GetProcAddress(hMod, procName);
        if (pFunc == IntPtr.Zero) return null;
        return Marshal.GetDelegateForFunctionPointer<T>(pFunc);
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern IntPtr GetModuleHandle(string lpModuleName);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern IntPtr LoadLibrary(string lpLibFileName);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int NtQueryTimerResolutionDelegate(out uint minimumResolution, out uint maximumResolution, out uint currentResolution);
    private static NtQueryTimerResolutionDelegate? _pfnNtQueryTimerResolution;
    private static int NtQueryTimerResolution(out uint minRes, out uint maxRes, out uint currentRes)
    {
        _pfnNtQueryTimerResolution ??= ResolveProc<NtQueryTimerResolutionDelegate>("ntdll.dll", "NtQueryTimerResolution");
        if (_pfnNtQueryTimerResolution != null) return _pfnNtQueryTimerResolution(out minRes, out maxRes, out currentRes);
        minRes = maxRes = currentRes = 10000;
        return -1;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int NtSetTimerResolutionDelegate(uint desiredResolution, bool setResolution, out uint currentResolution);
    private static NtSetTimerResolutionDelegate? _pfnNtSetTimerResolution;
    private static int NtSetTimerResolution(uint desiredRes, bool setRes, out uint currentRes)
    {
        _pfnNtSetTimerResolution ??= ResolveProc<NtSetTimerResolutionDelegate>("ntdll.dll", "NtSetTimerResolution");
        if (_pfnNtSetTimerResolution != null) return _pfnNtSetTimerResolution(desiredRes, setRes, out currentRes);
        currentRes = 10000;
        return -1;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetLogicalProcessorInformationEx(
        LOGICAL_PROCESSOR_RELATIONSHIP relationship,
        IntPtr buffer,
        ref int returnedLength);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern int EmptyWorkingSet(IntPtr hProcess);
    #endregion

    #region Win32 Enums & Structs
    private enum LOGICAL_PROCESSOR_RELATIONSHIP
    {
        RelationProcessorCore = 0,
        RelationNumaNode = 1,
        RelationCache = 2,
        RelationProcessorPackage = 3,
        RelationGroup = 4,
        RelationProcessorDie = 5,
        RelationNumaNodeEx = 6,
        RelationProcessorModule = 7,
        RelationAll = 0xffff
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESSOR_RELATIONSHIP
    {
        public byte Flags;
        public byte EfficiencyClass;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 20)]
        public byte[] Reserved;
        public ushort GroupCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GROUP_AFFINITY
    {
        public UIntPtr Mask;
        public ushort Group;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
        public ushort[] Reserved;
    }
    #endregion

    #region Timer Resolution (0.5ms)
    /// <summary>
    /// Sets Windows kernel timer resolution to 0.5ms (5000 * 100ns = 500us = 0.5ms)
    /// to eliminate frame pacing jitter and input polling latency while Roblox runs.
    /// </summary>
    public bool ApplyTimerResolution(uint desiredResolution = 5000)
    {
        lock (_gate)
        {
            if (_timerResolutionApplied) return true;

            var queryStatus = NtQueryTimerResolution(out var minRes, out var maxRes, out var currentRes);
            if (queryStatus != 0)
            {
                _log.Warning($"[Otimizador] Nao foi possivel consultar a resolucao do timer do Windows (Status 0x{queryStatus:X}).");
                return false;
            }

            _originalTimerResolution = currentRes;
            var targetRes = Math.Max(desiredResolution, maxRes); // Clamp to system maximum (e.g. 5000 = 0.5ms)

            var setStatus = NtSetTimerResolution(targetRes, true, out var newRes);
            if (setStatus == 0)
            {
                _timerResolutionApplied = true;
                _log.Info($"[Otimizador] Timer de alta precisao ativado: {newRes / 10000.0:F2}ms (Padrao original: {_originalTimerResolution / 10000.0:F2}ms).");
                return true;
            }

            _log.Warning($"[Otimizador] Falha ao ajustar resolucao do timer do Windows (Status 0x{setStatus:X}).");
            return false;
        }
    }

    /// <summary>
    /// Restores the original Windows timer resolution when Roblox closes or application terminates.
    /// </summary>
    public void RestoreTimerResolution()
    {
        lock (_gate)
        {
            if (!_timerResolutionApplied) return;

            var status = NtSetTimerResolution(_originalTimerResolution, false, out var curRes);
            _timerResolutionApplied = false;
            if (status == 0)
            {
                _log.Info($"[Otimizador] Timer do Windows restaurado para o padrao: {curRes / 10000.0:F2}ms.");
            }
            else
            {
                _log.Warning($"[Otimizador] Falha ao restaurar resolucao do timer do Windows (Status 0x{status:X}).");
            }
        }
    }
    #endregion

    #region Process Priority
    /// <summary>
    /// Elevates Roblox process priority to HIGH_PRIORITY_CLASS to reduce scheduling latency and frame drops.
    /// </summary>
    public bool ApplyHighPriority(int pid)
    {
        if (pid <= 0) return false;
        try
        {
            using var proc = Process.GetProcessById(pid);
            if (proc.HasExited) return false;

            if (proc.PriorityClass != ProcessPriorityClass.High)
            {
                proc.PriorityClass = ProcessPriorityClass.High;
                _log.Info($"[Otimizador] Prioridade de processo do Roblox (PID {pid}) elevada para High.");
            }
            return true;
        }
        catch (Exception ex)
        {
            _log.Warning($"[Otimizador] Nao foi possivel alterar a prioridade do PID {pid}: {ex.Message}");
            return false;
        }
    }
    #endregion

    #region CPU Core Affinity (P-Core Optimization)
    /// <summary>
    /// Computes the CPU core affinity mask favoring Performance cores (P-Cores) on hybrid architectures.
    /// Returns IntPtr.Zero if the CPU is uniform (all cores equal) or if topology cannot be determined.
    /// </summary>
    public static IntPtr CalculateAffinityMask(IEnumerable<(byte EfficiencyClass, ulong CoreMask)> coreData, int totalProcessors)
    {
        var cores = coreData.ToList();
        if (cores.Count == 0 || totalProcessors <= 0) return IntPtr.Zero;

        var minClass = cores.Min(c => c.EfficiencyClass);
        var maxClass = cores.Max(c => c.EfficiencyClass);

        // If heterogeneous / hybrid cores detected (P-Cores vs E-Cores)
        if (maxClass > minClass)
        {
            ulong pCoreMask = 0;
            foreach (var core in cores.Where(c => c.EfficiencyClass == maxClass))
            {
                pCoreMask |= core.CoreMask;
            }

            if (pCoreMask != 0)
            {
                return (IntPtr)(long)pCoreMask;
            }
        }

        return IntPtr.Zero;
    }

    /// <summary>
    /// Queries the OS for CPU core topology and returns an affinity mask for P-Cores.
    /// </summary>
    public IntPtr GetOptimizedAffinityMask()
    {
        try
        {
            var length = 0;
            GetLogicalProcessorInformationEx(LOGICAL_PROCESSOR_RELATIONSHIP.RelationProcessorCore, IntPtr.Zero, ref length);
            if (length <= 0) return IntPtr.Zero;

            var buffer = Marshal.AllocHGlobal(length);
            try
            {
                if (!GetLogicalProcessorInformationEx(LOGICAL_PROCESSOR_RELATIONSHIP.RelationProcessorCore, buffer, ref length))
                {
                    return IntPtr.Zero;
                }

                var coreList = new List<(byte EfficiencyClass, ulong CoreMask)>();
                var offset = 0;

                while (offset < length)
                {
                    var pCurrent = IntPtr.Add(buffer, offset);
                    var relationship = (LOGICAL_PROCESSOR_RELATIONSHIP)Marshal.ReadInt32(pCurrent, 0);
                    var size = Marshal.ReadInt32(pCurrent, 4);
                    if (size <= 0) break;

                    if (relationship == LOGICAL_PROCESSOR_RELATIONSHIP.RelationProcessorCore)
                    {
                        var efficiencyClass = Marshal.ReadByte(pCurrent, 9); // Offset 9: EfficiencyClass
                        var groupCount = (ushort)Marshal.ReadInt16(pCurrent, 30); // Offset 30: GroupCount

                        // GROUP_AFFINITY starts at offset 32
                        ulong coreMask = 0;
                        var groupAffinityOffset = 32;
                        for (int g = 0; g < groupCount; g++)
                        {
                            var maskPtr = Marshal.ReadIntPtr(pCurrent, groupAffinityOffset);
                            coreMask |= (ulong)maskPtr.ToInt64();
                            groupAffinityOffset += Marshal.SizeOf<GROUP_AFFINITY>();
                        }

                        if (coreMask != 0)
                        {
                            coreList.Add((efficiencyClass, coreMask));
                        }
                    }

                    offset += size;
                }

                return CalculateAffinityMask(coreList, Environment.ProcessorCount);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    /// <summary>
    /// Applies P-Core affinity to the Roblox process if on a hybrid CPU architecture.
    /// </summary>
    public bool ApplyCoreAffinity(int pid)
    {
        if (pid <= 0) return false;
        try
        {
            var mask = GetOptimizedAffinityMask();
            if (mask == IntPtr.Zero)
            {
                // Monolithic or uniform CPU; leave default full core mask
                return false;
            }

            using var proc = Process.GetProcessById(pid);
            if (proc.HasExited) return false;

            proc.ProcessorAffinity = mask;
            _log.Info($"[Otimizador] Afinidade de CPU otimizada para P-Cores no Roblox (PID {pid}, Mascara: 0x{mask.ToInt64():X}).");
            return true;
        }
        catch (Exception ex)
        {
            _log.Warning($"[Otimizador] Nao foi possivel aplicar afinidade no PID {pid}: {ex.Message}");
            return false;
        }
    }
    #endregion

    #region Lifecycle Orchestration
    /// <summary>
    /// Applies all active hardware and latency optimizations to the attached Roblox instance.
    /// </summary>
    public void OptimizeRobloxProcess(int pid)
    {
        if (pid <= 0) return;

        lock (_gate)
        {
            if (_settings.Current.HighPrecisionTimer)
            {
                ApplyTimerResolution();
            }

            if (pid != _lastOptimizedPid)
            {
                _lastOptimizedPid = pid;

                if (_settings.Current.HighProcessPriority)
                {
                    ApplyHighPriority(pid);
                }

                if (_settings.Current.CpuAffinityOptimization)
                {
                    ApplyCoreAffinity(pid);
                }
            }
        }
    }

    private readonly HashSet<int> _throttledPids = [];
    private readonly Dictionary<int, DateTime> _firstSeenUtc = [];
    private readonly Dictionary<int, DateTime> _unfocusedSinceUtc = [];

    /// <summary>
    /// Checks running Roblox instances and applies safe background throttling only after the client
    /// has finished starting and has been unfocused for >6s (never evicting live working set unless minimized).
    /// </summary>
    public void ProcessBackgroundThrottling(IReadOnlyList<int> runningPids)
    {
        if (!_settings.Current.BackgroundThrottlingEnabled || runningPids == null || runningPids.Count == 0)
        {
            if (_throttledPids.Count > 0)
            {
                foreach (var pid in _throttledPids.ToList())
                {
                    RestoreProcessPerformance(pid);
                }
                _throttledPids.Clear();
            }
            _unfocusedSinceUtc.Clear();
            return;
        }

        var now = DateTime.UtcNow;
        var foregroundHwnd = GetForegroundWindow();
        GetWindowThreadProcessId(foregroundHwnd, out var foregroundPid);

        foreach (var pid in runningPids)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                if (p.HasExited) continue;

                if (!_firstSeenUtc.TryGetValue(pid, out var firstSeen))
                {
                    firstSeen = now;
                    _firstSeenUtc[pid] = firstSeen;
                }

                // Carência de 20s no boot para não prejudicar carregamento/compilação de shaders
                if ((now - firstSeen).TotalSeconds < 20)
                {
                    continue;
                }

                var isForeground = pid == foregroundPid;
                if (!isForeground)
                {
                    if (!_unfocusedSinceUtc.TryGetValue(pid, out var unfocusedAt))
                    {
                        _unfocusedSinceUtc[pid] = now;
                        continue;
                    }
                    if ((now - unfocusedAt).TotalSeconds < 6)
                    {
                        continue;
                    }

                    if (!_throttledPids.Contains(pid))
                    {
                        _throttledPids.Add(pid);
                        // Mantém prioridade Normal em vez de BelowNormal para evitar travamento ("Não Respondendo")
                        try { p.PriorityClass = ProcessPriorityClass.Normal; } catch { }
                        if (_settings.Current.BackgroundRamCleanup && p.MainWindowHandle != IntPtr.Zero && IsIconic(p.MainWindowHandle))
                        {
                            try { EmptyWorkingSet(p.Handle); } catch { }
                        }
                    }
                }
                else
                {
                    _unfocusedSinceUtc.Remove(pid);
                    if (_throttledPids.Remove(pid))
                    {
                        RestoreProcessPerformance(pid);
                    }
                }
            }
            catch { }
        }
    }

    public void RestoreProcessPerformance(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            if (p.HasExited) return;

            if (_settings.Current.HighProcessPriority)
            {
                try { p.PriorityClass = ProcessPriorityClass.High; } catch { }
            }
            else
            {
                try { p.PriorityClass = ProcessPriorityClass.Normal; } catch { }
            }
        }
        catch { }
    }

    /// <summary>
    /// Invoked when Roblox terminates. Restores timer resolution if no other instance is running.
    /// </summary>
    public void OnRobloxExited()
    {
        lock (_gate)
        {
            _lastOptimizedPid = 0;
            _throttledPids.Clear();
            _firstSeenUtc.Clear();
            _unfocusedSinceUtc.Clear();
            RestoreTimerResolution();
        }
    }

    public void Dispose()
    {
        RestoreTimerResolution();
    }
    #endregion
}
