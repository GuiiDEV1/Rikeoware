using System.Diagnostics;
using System.Text.Json;

namespace Rikeoware.Services;

public sealed class CrashRecoveryService : IDisposable
{
    private readonly object _gate = new();
    private readonly JsonFileService _json;
    private readonly LogService _log;
    private Process? _trackedProcess;
    private string? _backupPath;
    private bool _pending;
    private int _crashStreak;

    public event EventHandler? RecoveryAvailable;
    public event EventHandler? SafeModeSuggested;
    public bool HasPending { get { lock (_gate) return _pending && File.Exists(_backupPath); } }
    public string? BackupPath { get { lock (_gate) return _backupPath; } }
    public int CrashStreak { get { lock (_gate) return _crashStreak; } }

    public CrashRecoveryService(JsonFileService json, LogService log)
    {
        _json = json;
        _log = log;
        var state = _json.Load(AppPaths.RecoveryFile, new RecoverySnapshot());
        _pending = state.Pending && File.Exists(state.BackupPath);
        _backupPath = _pending ? state.BackupPath : null;
        _crashStreak = Math.Clamp(state.CrashStreak, 0, 10);
    }

    public void Arm(int processId, string? backupPath)
    {
        if (string.IsNullOrWhiteSpace(backupPath) || !File.Exists(backupPath)) return;
        lock (_gate)
        {
            StopTrackingLocked();
            try
            {
                _trackedProcess = Process.GetProcessById(processId);
                _trackedProcess.EnableRaisingEvents = true;
                _trackedProcess.Exited += TrackedProcess_Exited;
                _backupPath = backupPath;
                _pending = false;
                SaveLocked();
            }
            catch { StopTrackingLocked(); }
        }
    }

    public void Dismiss()
    {
        lock (_gate)
        {
            _pending = false;
            _backupPath = null;
            _crashStreak = 0;
            StopTrackingLocked();
            SaveLocked();
        }
    }

    private void TrackedProcess_Exited(object? sender, EventArgs e)
    {
        bool available;
        bool suggestSafeMode = false;
        lock (_gate)
        {
            // A normal Roblox exit should not trigger a recovery banner. Treat the
            // session as a crash only when Windows reports a non-zero exit code.
            var crashed = false;
            try { crashed = _trackedProcess?.ExitCode is not 0; } catch { }
            if (crashed) _crashStreak = Math.Clamp(_crashStreak + 1, 0, 10);
            else _crashStreak = 0;
            available = crashed && !string.IsNullOrWhiteSpace(_backupPath) && File.Exists(_backupPath);
            suggestSafeMode = crashed && _crashStreak >= 2;
            if (available) { _pending = true; SaveLocked(); }
            else SaveLocked();
            StopTrackingLocked();
        }
        if (available) RecoveryAvailable?.Invoke(this, EventArgs.Empty);
        if (suggestSafeMode) SafeModeSuggested?.Invoke(this, EventArgs.Empty);
    }

    private void StopTrackingLocked()
    {
        if (_trackedProcess is null) return;
        try { _trackedProcess.Exited -= TrackedProcess_Exited; _trackedProcess.Dispose(); } catch { }
        _trackedProcess = null;
    }

    private void SaveLocked()
    {
        try { _json.Save(AppPaths.RecoveryFile, new { pending = _pending, backupPath = _backupPath, crashStreak = _crashStreak }); } catch (Exception ex) { _log.Warning($"Recuperação: não foi possível salvar estado ({ex.Message})."); }
    }

    public void Dispose()
    {
        lock (_gate) StopTrackingLocked();
    }

    private sealed class RecoverySnapshot
    {
        public bool Pending { get; set; }
        public string? BackupPath { get; set; }
        public int CrashStreak { get; set; }
    }
}
