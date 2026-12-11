using System;

namespace Rikeoware.Models;

public sealed record RobloxInstanceInfo(string AccountId, int ProcessId, DateTime StartedAt, DateTime? ProcessStartTimeUtc = null)
{
    public bool IsRunning
    {
        get
        {
            try { using var process = System.Diagnostics.Process.GetProcessById(ProcessId); return !process.HasExited; }
            catch { return false; }
        }
    }
}
