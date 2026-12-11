using System;
using System.Diagnostics;
using System.IO;

namespace Rikeoware.Services;

/// <summary>
/// Dev-only startup timeline. Enabled with NOOZY_STARTUP_TRACE=1 and written
/// to %TEMP%\rikeoware-startup.txt; zero allocations when disabled.
/// </summary>
internal static class StartupTrace
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly bool Enabled = Environment.GetEnvironmentVariable("NOOZY_STARTUP_TRACE") == "1";
    private static readonly string? TraceFile = Enabled
        ? Path.Combine(Path.GetTempPath(), "rikeoware-startup.txt")
        : null;
    private static readonly object Gate = new();
    private static bool _started;

    public static long ElapsedMs => Clock.ElapsedMilliseconds;

    public static void Mark(string stage)
    {
        if (TraceFile is null) return;
        try
        {
            lock (Gate)
            {
                var line = $"{Clock.ElapsedMilliseconds,6} ms  {stage}{Environment.NewLine}";
                if (!_started)
                {
                    _started = true;
                    File.WriteAllText(TraceFile, line);
                }
                else
                {
                    File.AppendAllText(TraceFile, line);
                }
            }
        }
        catch { }
    }
}
