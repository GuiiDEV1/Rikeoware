using Rikeoware.Core.Models;

namespace Rikeoware.Core.Abstractions;

public interface IRobloxPlatform
{
    bool IsRunning { get; }
    int? GetRunningProcessId();
    ulong? GetBaseAddress(int pid);
    IReadOnlyList<string> GetVersionDirectories();
    (bool Success, string Message) ApplyFastFlags(IReadOnlyDictionary<string, object> flags, IReadOnlyList<FastFlag>? flagModels = null, bool dfLock = true, bool safeMode = false);
    (bool Success, string Message) ClearFastFlags(IEnumerable<FastFlag>? flagModels = null);
    (bool Success, string Message) UnlockFps(int targetFps = 9999);
    (bool Success, string Message) ApplyPotatoTextures();
    (bool Success, string Message) RestoreTextures();
}

public interface IMemoryPlatform : IDisposable
{
    bool IsAttached { get; }
    int AttachedPid { get; }
    ulong BaseAddress { get; }
    bool Attach(int pid);
    void Detach();
    byte[]? ReadMemory(ulong address, int size);
    bool WriteMemory(ulong address, byte[] data);
    (int Written, int Skipped, int Locked) ApplyLiveFlags(IEnumerable<FastFlag> flags, bool dflockEnabled);
    int LockDynamicFlags(IReadOnlyList<ulong> targetAddrs);
    void RevertAndClearAll(IEnumerable<FastFlag> flags);
    Task LoadOffsetsAsync();
}

public interface IDiscordPlatform : IDisposable
{
    bool IsConnected { get; }
    Task<bool> ConnectAsync(string clientId);
    Task UpdatePresenceAsync(string state, string details, string? largeImage = null, string? largeText = null);
    void Disconnect();
}
