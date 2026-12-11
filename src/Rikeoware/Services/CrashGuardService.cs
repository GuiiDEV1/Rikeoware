using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class CrashGuardService : IDisposable
{
    private readonly LogService _log;
    private readonly SettingsService _settings;
    private readonly ConcurrentDictionary<int, DateTime> _processStartTimes = new();
    private int _disposed;

    public Action<string>? OnCrashRepaired { get; set; }

    public CrashGuardService(LogService log, SettingsService settings)
    {
        _log = log;
        _settings = settings;
    }

    public void RegisterProcessStart(int pid)
    {
        if (pid <= 0) return;
        _processStartTimes[pid] = DateTime.UtcNow;
    }

    public bool CheckAndHandleProcessExit(int pid, IList<FastFlag> flags, AppServices services)
    {
        if (!_processStartTimes.TryRemove(pid, out var startTime)) return false;
        if (!_settings.Current.CrashGuardEnabled) return false;

        var lifetime = DateTime.UtcNow - startTime;
        if (lifetime.TotalSeconds < 5.0)
        {
            _log.Warning($"Guardiao Anti-Crash: Processo {pid} encerrou subitamente em {lifetime.TotalSeconds:F1}s apos injecao. Acionando reparo de seguranca.");
            try
            {
                var repair = ConflictResolutionService.AnalyzeAndAutoFix(flags, services, killDanglingRoblox: true);
                var msg = "Guardiao Anti-Crash: o Roblox fechou de forma inesperada. Conflitos de FastFlags foram reparados automaticamente para evitar loops de erro.";
                _log.Info(msg);
                OnCrashRepaired?.Invoke(msg);
                return true;
            }
            catch (Exception ex)
            {
                _log.Warning($"Guardiao Anti-Crash: erro ao aplicar auto-reparo ({ex.Message}).");
            }
        }
        return false;
    }

    public void Dispose()
    {
        if (System.Threading.Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _processStartTimes.Clear();
    }
}
