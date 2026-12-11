using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Concurrent;
using System.Windows.Input;
using Rikeoware.Models;

namespace Rikeoware.Services;

/// <summary>Applies opt-in per-flag binds without replacing the normal Apply FastFlags flow.</summary>
public sealed class HotkeyService(LogService log, FastFlagService flags, SettingsService settings, RobloxService roblox, SessionAuditService? audit = null) : IDisposable
{
    // A short, high-resolution window keeps the intermediate false value
    // observable without holding the pulse long enough to feel sluggish.
    private const int RobloxStateVisibilityFloorMs = 3;
    private static readonly IReadOnlyDictionary<string, int> Keys = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["F1"] = 0x70, ["F2"] = 0x71, ["F3"] = 0x72, ["F4"] = 0x73, ["F5"] = 0x74, ["F6"] = 0x75,
        ["F7"] = 0x76, ["F8"] = 0x77, ["F9"] = 0x78, ["F10"] = 0x79, ["F11"] = 0x7A, ["F12"] = 0x7B,
        ["Insert"] = 0x2D, ["Delete"] = 0x2E, ["Home"] = 0x24, ["End"] = 0x23,
        ["PageUp"] = 0x21, ["PageDown"] = 0x22,
        ["Numpad0"] = 0x60, ["Numpad1"] = 0x61, ["Numpad2"] = 0x62, ["Numpad3"] = 0x63,
        ["Numpad4"] = 0x64, ["Numpad5"] = 0x65, ["Numpad6"] = 0x66, ["Numpad7"] = 0x67,
        ["Numpad8"] = 0x68, ["Numpad9"] = 0x69
    };
    private const double MinimumTriggerIntervalSeconds = 0.016;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Dictionary<int, bool> _keyStates = [];
    private readonly Dictionary<string, bool> _chordStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Task> _pulseTasks = new(StringComparer.OrdinalIgnoreCase);
    private HotkeySnapshot _snapshot = HotkeySnapshot.Empty;
    private long _snapshotUpdatedAt;
    private Task? _loop;
    private volatile bool _inhibited;
    private double _lastTrigger;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    public static IReadOnlyList<string> SupportedKeys => Keys.Keys.ToArray();

    /// <summary>Validates a single key or a + separated keyboard chord.</summary>
    public static bool TryParseBinding(string? binding, out string canonical)
        => TryParseBinding(binding, out canonical, out _);

    private static bool TryParseBinding(string? binding, out string canonical, out int[] virtualKeys)
    {
        canonical = string.Empty;
        virtualKeys = [];
        if (string.IsNullOrWhiteSpace(binding)) return false;

        var parts = binding.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        var keys = new List<int>(parts.Length);
        var names = new List<string>(parts.Length);
        var seen = new HashSet<int>();
        foreach (var rawPart in parts)
        {
            var part = rawPart.Trim();
            if (!TryResolveVirtualKey(part, out var virtualKey, out var displayName) || !seen.Add(virtualKey))
                return false;
            keys.Add(virtualKey);
            names.Add(displayName);
        }

        // Keep modifiers first so equivalent strings (F + Ctrl / Ctrl + F)
        // resolve to the same binding and edge detection remains stable.
        var ordered = names
            .Select((name, index) => (name, key: keys[index]))
            .OrderBy(item => IsModifier(item.key) ? 0 : 1)
            .ThenBy(item => item.name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        canonical = string.Join("+", ordered.Select(item => item.name));
        virtualKeys = ordered.Select(item => item.key).ToArray();
        return true;
    }

    private static bool TryResolveVirtualKey(string value, out int virtualKey, out string displayName)
    {
        virtualKey = 0;
        displayName = string.Empty;
        var normalized = value.Trim();
        if (normalized.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || normalized.Equals("Control", StringComparison.OrdinalIgnoreCase))
        { virtualKey = 0x11; displayName = "Ctrl"; return true; }
        if (normalized.Equals("Shift", StringComparison.OrdinalIgnoreCase))
        { virtualKey = 0x10; displayName = "Shift"; return true; }
        if (normalized.Equals("Alt", StringComparison.OrdinalIgnoreCase) || normalized.Equals("Menu", StringComparison.OrdinalIgnoreCase))
        { virtualKey = 0x12; displayName = "Alt"; return true; }
        if (normalized.Equals("Win", StringComparison.OrdinalIgnoreCase) || normalized.Equals("Windows", StringComparison.OrdinalIgnoreCase))
        { virtualKey = 0x5B; displayName = "Win"; return true; }

        if (normalized.Length == 1 && char.IsDigit(normalized[0]))
        {
            virtualKey = 0x30 + (normalized[0] - '0');
            displayName = normalized;
            return true;
        }

        if (!Enum.TryParse<Key>(normalized, true, out var key)) return false;
        virtualKey = KeyInterop.VirtualKeyFromKey(key);
        if (virtualKey == 0) return false;
        displayName = key switch
        {
            Key.D0 => "0", Key.D1 => "1", Key.D2 => "2", Key.D3 => "3", Key.D4 => "4",
            Key.D5 => "5", Key.D6 => "6", Key.D7 => "7", Key.D8 => "8", Key.D9 => "9",
            Key.LeftCtrl or Key.RightCtrl => "Ctrl", Key.LeftShift or Key.RightShift => "Shift",
            Key.LeftAlt or Key.RightAlt => "Alt", Key.LWin or Key.RWin => "Win",
            Key.OemPlus => "OemPlus", Key.OemMinus => "OemMinus", _ => key.ToString()
        };
        return true;
    }

    private static bool IsModifier(int virtualKey) => virtualKey is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C;

    public void SetInhibited(bool inhibited) => _inhibited = inhibited;

    public void Start()
    {
        if (_loop is { IsCompleted: false }) return;
        _loop = Task.Run(LoopAsync, _stopping.Token);
    }

    private async Task LoopAsync()
    {
        while (!_stopping.IsCancellationRequested)
        {
            try
            {
                var snapshot = GetSnapshot();
                await Task.Delay(snapshot.Bindings.Length == 0 ? 40 : 5, _stopping.Token);
                if (_inhibited) continue;

                var pressed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var binding in snapshot.Bindings)
                {
                    var down = binding.Keys.All(key => (GetAsyncKeyState(key) & 0x8000) != 0);
                    if (down && !_chordStates.GetValueOrDefault(binding.Canonical)) pressed.Add(binding.Canonical);
                    _chordStates[binding.Canonical] = down;
                }
                var now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
                if (pressed.Count == 0 || now - _lastTrigger < MinimumTriggerIntervalSeconds) continue;
                if (!roblox.Memory.IsAttached && roblox.GetRunningProcessId() is int runningPid)
                    roblox.Memory.Attach(runningPid);

                var changed = false;
                var triggered = new List<string>();
                foreach (var boundFlag in snapshot.Flags)
                {
                    var flag = boundFlag.Flag;
                    if (boundFlag.UnapplyBind is not null && pressed.Contains(boundFlag.UnapplyBind) && flag.Enabled)
                    {
                        flag.Enabled = false;
                        changed = true;
                        triggered.Add($"{flag.Name} desativada");
                        audit?.RecordHotkeyUnapply(boundFlag.UnapplyBind, 0, flag.Name);
                        continue;
                    }

                    if (boundFlag.Bind is null || !pressed.Contains(boundFlag.Bind) || !flag.Enabled) continue;
                    if (flag.PulseEnabled)
                    {
                        if (TryStartPulse(flag))
                        {
                            changed = true;
                            triggered.Add($"{flag.Name} pulso iniciado ({flag.PulseIntervalMs} ms + retorno {flag.PulseReturnIntervalMs} ms)");
                            audit?.RecordHotkeyPulse(boundFlag.Bind, 0, flag.Name, flag.PulseIntervalMs, flag.PulseReturnIntervalMs);
                        }
                        continue;
                    }
                    var oldVal = flag.Value;
                    var next = NextValue(flag);
                    if (next is null) continue;
                    flag.Value = next;
                    changed = true;
                    var live = !settings.Current.SafeMode && roblox.Memory.TryApplySingleFlag(flag, settings.Current.DfLock);
                    var targetDesc = live ? "memória" : "JSON";
                    triggered.Add($"{flag.Name} → {next}{(live ? " (memória)" : " (JSON)")}");
                    audit?.RecordHotkeyMutation(boundFlag.Bind, 0, flag.Name, oldVal, next, targetDesc);
                }

                if (changed)
                {
                    flags.Save();
                    var persisted = roblox.PersistFastFlags(flags.ActiveValues(settings.Current.BlockTelemetry));
                    _lastTrigger = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
                    log.Info($"[HOTKEY] {string.Join("; ", triggered)}. {persisted.Message}");
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { log.Warning($"Atalhos: {ex.Message}"); }
        }
    }

    private HotkeySnapshot GetSnapshot()
    {
        var now = Stopwatch.GetTimestamp();
        if (now - Volatile.Read(ref _snapshotUpdatedAt) < Stopwatch.Frequency / 4)
            return _snapshot;

        try
        {
            var flagSnapshot = flags.Flags.ToArray();
            var bindings = new Dictionary<string, BindingEntry>(StringComparer.OrdinalIgnoreCase);
            var boundFlags = new List<BoundFlag>(flagSnapshot.Length);
            foreach (var flag in flagSnapshot)
            {
                string? bind = null;
                string? unapplyBind = null;
                if (TryParseBinding(flag.Bind, out var bindCanonical, out var bindKeys))
                {
                    bind = bindCanonical;
                    bindings.TryAdd(bindCanonical, new BindingEntry(bindCanonical, bindKeys));
                }
                if (TryParseBinding(flag.UnapplyBind, out var unapplyCanonical, out var unapplyKeys))
                {
                    unapplyBind = unapplyCanonical;
                    bindings.TryAdd(unapplyCanonical, new BindingEntry(unapplyCanonical, unapplyKeys));
                }
                boundFlags.Add(new BoundFlag(flag, bind, unapplyBind));
            }

            _snapshot = new HotkeySnapshot(bindings.Values.ToArray(), boundFlags.ToArray());
            Volatile.Write(ref _snapshotUpdatedAt, now);
        }
        catch (InvalidOperationException)
        {
            // A collection edit can briefly overlap this background snapshot.
            // Keep the previous immutable snapshot and retry on the next cycle.
        }
        return _snapshot;
    }

    private sealed record BindingEntry(string Canonical, int[] Keys);
    private sealed record BoundFlag(FastFlag Flag, string? Bind, string? UnapplyBind);
    private sealed record HotkeySnapshot(BindingEntry[] Bindings, BoundFlag[] Flags)
    {
        public static HotkeySnapshot Empty { get; } = new([], []);
    }

    private bool TryStartPulse(FastFlag flag)
    {
        if (_pulseTasks.TryGetValue(flag.Name, out var running) && !running.IsCompleted) return false;

        var task = RunPulseAsync(flag, _stopping.Token);
        _pulseTasks[flag.Name] = task;
        _ = task.ContinueWith(completedTask => { _pulseTasks.TryRemove(flag.Name, out var removed); }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return true;
    }

    private async Task RunPulseAsync(FastFlag flag, CancellationToken cancellationToken)
    {
        var states = PulseStates(flag);
        if (states.Count == 0) return;

        try
        {
            // Keep the polling loop responsive while the pulse runs on its
            // own continuation/thread-pool turn.
            await Task.Yield();
            for (var index = 0; index < states.Count; index++)
            {
                if (index > 0)
                {
                    // Keep the intermediate state observable in the client.
                    // Values below 3 ms are promoted only for live memory mode.
                    var requestedDelay = index == states.Count - 1 && states.Count >= 3
                        ? flag.PulseReturnIntervalMs
                        : flag.PulseIntervalMs;
                    var delay = roblox.Memory.IsAttached
                        ? Math.Max(requestedDelay, RobloxStateVisibilityFloorMs)
                        : requestedDelay;
                    WaitPulseInterval(delay, cancellationToken);
                }
                if (!flag.Enabled) return;

                flag.Value = states[index];
                var live = !settings.Current.SafeMode && roblox.Memory.TryApplySingleFlag(flag, settings.Current.DfLock);
                log.Info($"[HOTKEY] Pulso {flag.Name} → {states[index]}{(live ? " (memória)" : " (JSON)")}.");
            }

            // Persist only the final state once. Writing ClientAppSettings.json
            // between every pulse state adds disk latency and can hide the
            // intermediate value from the Roblox client.
            flags.Save();
            var persisted = roblox.PersistFastFlags(flags.ActiveValues(settings.Current.BlockTelemetry));
            log.Info($"[HOTKEY] Pulso {flag.Name} concluído. {persisted.Message}");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception ex) { log.Warning($"Pulso de {flag.Name}: {ex.Message}"); }
    }

    private static void WaitPulseInterval(int milliseconds, CancellationToken cancellationToken)
    {
        if (milliseconds <= 0) return;

        // Task.Delay(1) is commonly rounded by the Windows timer. A short
        // yield/spin wait gives 3 ms pulses much tighter timing while the
        // pulse itself remains off the UI thread.
        var target = Stopwatch.GetTimestamp() + (long)(milliseconds * (double)Stopwatch.Frequency / 1000d);
        while (Stopwatch.GetTimestamp() < target)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var remaining = target - Stopwatch.GetTimestamp();
            if (remaining > Stopwatch.Frequency / 2000) Thread.Yield();
            else Thread.SpinWait(64);
        }
    }

    private static List<string> PulseStates(FastFlag flag)
    {
        var states = flag.CycleStates.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Take(12).ToList();
        if (states.Count > 0) return states;
        return flag.Type.Equals("Bool", StringComparison.OrdinalIgnoreCase) || flag.Type.Equals("Boolean", StringComparison.OrdinalIgnoreCase)
            ? ["true", "false", "true"]
            : [];
    }

    private static string? NextValue(FastFlag flag)
    {
        var states = flag.CycleStates.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).ToList();
        if (states.Count > 0)
        {
            var index = states.FindIndex(x => x.Equals(flag.Value.Trim(), StringComparison.OrdinalIgnoreCase));
            var nextIndex = index < 0 ? 0 : (index + 1) % states.Count;
            flag.CycleIndex = nextIndex;
            return states[nextIndex];
        }
        if (!flag.Type.Equals("Bool", StringComparison.OrdinalIgnoreCase) && !flag.Type.Equals("Boolean", StringComparison.OrdinalIgnoreCase)) return null;
        return bool.TryParse(flag.Value, out var currentBool) && currentBool ? "false" : "true";
    }

    public void Dispose()
    {
        _stopping.Cancel();
        try { _loop?.Wait(TimeSpan.FromSeconds(1)); } catch { }
        _stopping.Dispose();
    }
}
