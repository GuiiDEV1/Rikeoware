using System.Diagnostics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Rikeoware.Models;

namespace Rikeoware.Services;

/// <summary>
/// Keeps the multi-instance preference and the account-to-process association
/// alive without taking ownership of Roblox resources. This service launches
/// and tracks processes, but never touches Roblox mutexes, handles, memory or
/// injected modules. Roblox controls whether a parallel session is accepted.
/// </summary>
public sealed class MultiInstanceService(LogService log, string mutexName = "ROBLOX_singletonMutex") : IDisposable
{
    private readonly string _mutexName = mutexName;

    private readonly CancellationTokenSource _stopping = new();
    private Func<bool>? _isEnabled;
    private Func<bool>? _isStreaming;
    private Task? _loop;
    private readonly object _instancesGate = new();
    private readonly Dictionary<int, RobloxInstanceInfo> _instances = new();

    private readonly object _threadGate = new();
    private Thread? _mutexThread;
    private ManualResetEventSlim? _stopSignal;
    private ManualResetEventSlim? _readySignal;

    public bool IsEnabled { get; private set; }
    public bool IsMutexAcquired { get; private set; }

    public event EventHandler? InstancesChanged;

    public bool AcquireMutex()
    {
        lock (_threadGate)
        {
            if (_mutexThread is { IsAlive: true } && IsMutexAcquired)
                return true;

            ReleaseMutexInternal();

            _stopSignal = new ManualResetEventSlim(false);
            _readySignal = new ManualResetEventSlim(false);

            var stopSignal = _stopSignal;
            var readySignal = _readySignal;

            _mutexThread = new Thread(() =>
            {
                Mutex? mutex = null;
                try
                {
                    mutex = new Mutex(initiallyOwned: false, name: _mutexName);
                    IsMutexAcquired = true;
                    log.Info("Múltiplas instâncias: ROBLOX_singletonMutex mantido ativo.");
                }
                catch (Exception ex)
                {
                    log.Warning($"Múltiplas instâncias: não foi possível obter ROBLOX_singletonMutex: {ex.Message}");
                    IsMutexAcquired = false;
                }
                finally
                {
                    readySignal.Set();
                }

                if (IsMutexAcquired && mutex != null)
                {
                    // Keep this thread alive so the Windows kernel keeps the named mutex object alive without locking it
                    stopSignal.Wait();

                    try { mutex.Dispose(); } catch { }
                    IsMutexAcquired = false;
                    log.Info("Múltiplas instâncias: ROBLOX_singletonMutex liberado.");
                }
            })
            {
                IsBackground = true,
                Name = "Rikeoware-SingletonMutex"
            };

            _mutexThread.Start();
            _readySignal.Wait(TimeSpan.FromSeconds(2));
            return IsMutexAcquired;
        }
    }

    public void ReleaseMutex()
    {
        lock (_threadGate)
        {
            ReleaseMutexInternal();
        }
    }

    private void ReleaseMutexInternal()
    {
        if (_stopSignal != null && !_stopSignal.IsSet)
        {
            _stopSignal.Set();
        }

        if (_mutexThread is { IsAlive: true })
        {
            _mutexThread.Join(TimeSpan.FromMilliseconds(500));
        }

        _mutexThread = null;
        _stopSignal?.Dispose();
        _stopSignal = null;
        _readySignal?.Dispose();
        _readySignal = null;
        IsMutexAcquired = false;
    }

    public IReadOnlyList<RobloxInstanceInfo> GetTrackedInstances()
    {
        PruneExited();
        lock (_instancesGate) return _instances.Values.ToArray();
    }

    public void Track(string accountId, int processId)
    {
        if (string.IsNullOrWhiteSpace(accountId) || processId <= 0) return;
        DateTime? processStartTimeUtc = null;
        try
        {
            using var process = Process.GetProcessById(processId);
            if (!process.HasExited) processStartTimeUtc = process.StartTime.ToUniversalTime();
        }
        catch { /* Tracking still works when process start time is inaccessible. */ }
        lock (_instancesGate) _instances[processId] = new RobloxInstanceInfo(accountId, processId, DateTime.UtcNow, processStartTimeUtc);
        InstancesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Reuses a tracked Roblox process after a disconnect instead of launching a
    /// second roblox-player:// request for the same account. Roblox shows the
    /// reconnect dialog inside the existing window, so opening another process
    /// can produce error 276 (same account launched from another device).
    /// </summary>
    public ExistingInstanceReconnectResult TryReconnect(int processId)
    {
        RobloxInstanceInfo? tracked;
        lock (_instancesGate) _instances.TryGetValue(processId, out tracked);
        if (tracked is null)
            return new(false, false, "A instância anterior não está mais rastreada.");

        try
        {
            using var process = Process.GetProcessById(processId);
            if (process.HasExited)
            {
                Remove(processId);
                return new(false, false, "A instância anterior já foi encerrada.");
            }

            if (tracked.ProcessStartTimeUtc is { } expectedStart && !IsSameProcessStart(process, expectedStart))
            {
                Remove(processId);
                return new(false, false, "O PID foi reutilizado por outro processo; a instância não foi reutilizada.");
            }

            var window = process.MainWindowHandle;
            if (window == IntPtr.Zero)
                return new(true, false, "A instância ainda está viva, mas a janela do Roblox não está disponível.");

            if (TryInvokeReconnectButton(window, out var message))
                return new(true, true, message);

            // The process is still the authoritative session. Never launch a
            // second process when the reconnect dialog cannot be inspected;
            // doing so is what caused error 276 in the first place.
            return new(true, false, message);
        }
        catch (ArgumentException)
        {
            Remove(processId);
            return new(false, false, "A instância anterior já foi encerrada.");
        }
        catch (Exception ex)
        {
            return new(true, false, $"A instância continua aberta, mas não foi possível acionar a reconexão ({ex.Message}).");
        }
    }

    private static bool TryInvokeReconnectButton(IntPtr window, out string message)
    {
        message = "A instância do Roblox continua aberta, mas o diálogo de reconexão não foi localizado. Nenhuma nova janela foi criada.";
        try
        {
            var root = AutomationElement.FromHandle(window);
            var buttons = root.FindAll(
                TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));

            for (var index = 0; index < buttons.Count; index++)
            {
                var button = buttons[index];
                var name = button.Current.Name;
                if (!IsReconnectLabel(name)) continue;
                if (!button.TryGetCurrentPattern(InvokePattern.Pattern, out var pattern)) continue;
                ((InvokePattern)pattern).Invoke();
                message = "Reconexão acionada na janela existente do Roblox.";
                return true;
            }

            // Some Roblox client builds expose the modal text but not its
            // buttons through UI Automation. In that case Enter activates the
            // highlighted Reconnect button, but only after confirming that the
            // disconnect dialog is actually present.
            var textNodes = root.FindAll(TreeScope.Descendants, Condition.TrueCondition);
            var dialogFound = false;
            for (var index = 0; index < textNodes.Count; index++)
            {
                var name = textNodes[index].Current.Name;
                if (IsDisconnectDialogText(name))
                {
                    dialogFound = true;
                    break;
                }
            }

            if (dialogFound && FocusWindow(window) && GetForegroundWindow() == window)
            {
                PressEnter();
                message = "Reconexão acionada na janela existente do Roblox.";
                return true;
            }
        }
        catch
        {
            // UI Automation is best-effort because the Roblox renderer can
            // expose no accessible tree depending on the client build.
        }

        return false;
    }

    private static bool IsReconnectLabel(string? value) =>
        string.Equals(value, "Reconnect", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value, "Reconectar", StringComparison.OrdinalIgnoreCase);

    private static bool IsDisconnectDialogText(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        (value.Contains("Disconnected", StringComparison.OrdinalIgnoreCase) ||
         value.Contains("Desconectado", StringComparison.OrdinalIgnoreCase) ||
         value.Contains("Error Code: 276", StringComparison.OrdinalIgnoreCase) ||
         value.Contains("Error Code 276", StringComparison.OrdinalIgnoreCase));

    private static bool FocusWindow(IntPtr window)
    {
        ShowWindow(window, 9); // SW_RESTORE
        return SetForegroundWindow(window);
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    // INPUT is 40 bytes on x64; the keyboard union member starts at offset 4.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input32
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(4)] public ushort Vk;
        [FieldOffset(6)] public ushort Scan;
        [FieldOffset(8)] public uint Flags;
        [FieldOffset(12)] public uint Time;
        [FieldOffset(16)] public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input32[] inputs, int size);

    private const uint InputKeyboard = 1;
    private const uint KeyEventKeyUp = 0x0002;
    private const ushort VkReturn = 0x0D;

    private static void PressEnter()
    {
        var inputs = new[]
        {
            new Input32 { Type = InputKeyboard, Vk = VkReturn },
            new Input32 { Type = InputKeyboard, Vk = VkReturn, Flags = KeyEventKeyUp }
        };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input32>());
    }

    public bool Stop(int processId, out string message)
    {
        RobloxInstanceInfo? tracked;
        lock (_instancesGate) _instances.TryGetValue(processId, out tracked);
        if (tracked is null)
        {
            message = "Nenhuma instância rastreada para esse processo.";
            return false;
        }

        try
        {
            using var process = Process.GetProcessById(processId);
            if (process.HasExited)
            {
                Remove(processId);
                message = "A instância já estava encerrada.";
                return true;
            }
            if (tracked.ProcessStartTimeUtc is { } expectedStart &&
                !IsSameProcessStart(process, expectedStart))
            {
                Remove(processId);
                message = "O PID foi reutilizado por outro processo; nada foi encerrado.";
                return false;
            }
            process.Kill(entireProcessTree: true);
            process.WaitForExit(3000);
            Remove(processId);
            message = "Instância encerrada.";
            return true;
        }
        catch (Exception ex)
        {
            message = $"Não foi possível encerrar a instância: {ex.Message}";
            return false;
        }
    }

    private static bool IsSameProcessStart(Process process, DateTime expectedStartUtc)
    {
        try
        {
            var actualStartUtc = process.StartTime.ToUniversalTime();
            return Math.Abs((actualStartUtc - expectedStartUtc).TotalSeconds) < 2;
        }
        catch { return false; }
    }

    public void Start(Func<bool> isEnabled, Func<bool>? isStreaming = null)
    {
        _isEnabled = isEnabled;
        _isStreaming = isStreaming;
        if (_loop is { IsCompleted: false }) return;
        _loop = Task.Run(async () =>
        {
            while (!_stopping.IsCancellationRequested)
            {
                try
                {
                    var shouldBeEnabled = _isEnabled?.Invoke() == true;
                    if (shouldBeEnabled != IsEnabled || (shouldBeEnabled && !IsMutexAcquired))
                    {
                        SetEnabled(shouldBeEnabled, report: shouldBeEnabled != IsEnabled);
                    }
                    PruneExited();
                    var interval = _isStreaming?.Invoke() == true ? TimeSpan.FromSeconds(10) : TimeSpan.FromSeconds(2.5);
                    await Task.Delay(interval, _stopping.Token);
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex) { log.Warning($"Múltiplas instâncias: {ex.Message}"); }
            }
        }, _stopping.Token);
    }

    public void SetEnabled(bool enabled, bool report = true)
    {
        var changed = IsEnabled != enabled;
        IsEnabled = enabled;

        if (enabled)
        {
            AcquireMutex();
        }
        else
        {
            ReleaseMutex();
        }

        if (report && changed)
            log.Info(enabled
                ? "Controle de múltiplas instâncias ativado. ROBLOX_singletonMutex retido para permitir sessões simultâneas."
                : "Controle de múltiplas instâncias desativado.");
    }

    private void PruneExited()
    {
        var exited = new List<int>();
        lock (_instancesGate)
        {
            foreach (var processId in _instances.Keys.ToArray())
            {
                try
                {
                    using var process = Process.GetProcessById(processId);
                    if (process.HasExited) exited.Add(processId);
                }
                catch { exited.Add(processId); }
            }
            foreach (var processId in exited) _instances.Remove(processId);
        }
        if (exited.Count > 0) InstancesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Remove(int processId)
    {
        lock (_instancesGate) _instances.Remove(processId);
        InstancesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _stopping.Cancel();
        try { _loop?.Wait(TimeSpan.FromSeconds(1)); } catch { }
        ReleaseMutex();
        _stopping.Dispose();
    }
}

public sealed record ExistingInstanceReconnectResult(bool InstanceExists, bool ReconnectRequested, string Message);
