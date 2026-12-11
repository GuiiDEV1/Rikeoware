using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class ProcessMemoryContext
{
    public int Pid { get; init; }
    public ulong BaseAddress { get; set; }
    public string? RunningRobloxVersion { get; set; }
    public HashSet<ulong> LockedAttrs { get; } = [];
    public HashSet<ulong> LockedValuePtrs { get; } = [];
    public Dictionary<ulong, byte> ShadowOriginalBytes { get; } = [];
    public Dictionary<string, (IntPtr Address, int Size)> RemoteAllocations { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<ulong, ulong> HeapProbeCache { get; } = [];
    public Dictionary<string, FastFlag> InjectedFlags { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Value slots whose DF-Lock heap attribute was not found yet,
    /// mapped to the number of scan attempts already spent on them.</summary>
    public Dictionary<ulong, int> PendingLockAttempts { get; } = [];
    public const int MaxPendingLockAttempts = 1;
}

public sealed class MemoryService : IDisposable
{
    private readonly LogService _log;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(6) };
    private int _attachedPid = 0;
    private ulong _baseAddress = 0;
    private string? _runningRobloxVersion;
    private string? _offsetsVersion;
    private string? _runningExeHash;
    private int _runningExeHashPid;
    private string? _offsetsExeHash;
    private readonly Dictionary<string, ulong> _rvaOffsets = new(StringComparer.OrdinalIgnoreCase);
    private ulong _fflagListRva;
    private ulong _flagToValueOffset = AobScanService.DefaultToValueOffset;
    private readonly Dictionary<int, ProcessMemoryContext> _contexts = [];
    private readonly object _singleWriteGate = new();
    private readonly object _offsetsFetchGate = new();
    private Task<bool>? _inFlightOffsetsFetch;
    private string? _inFlightOffsetsTarget;
    private readonly HashSet<int> _autoAobAttemptedPids = [];
    private int _lockedPid = 0;
    private readonly CancellationTokenSource _cts = new();
    private Task? _verifyLoop;
    private static readonly object ExeHashMemoGate = new();
    private static readonly Dictionary<string, (long Size, DateTime WriteUtc, string Hash)> ExeHashMemo = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Consumes the names registered in the live FFlagList map so the
    /// catalog can remember build-specific flags across sessions.</summary>
    public Action<IReadOnlyCollection<string>>? LiveNameSink { get; set; }
    public string? RunningExeHash => _runningExeHash;

    public ProcessMemoryContext? GetContext(int pid)
    {
        lock (_singleWriteGate)
        {
            return _contexts.TryGetValue(pid, out var ctx) ? ctx : null;
        }
    }

    public ProcessMemoryContext GetOrCreateContext(int pid, ulong baseAddress = 0, string? version = null)
    {
        lock (_singleWriteGate)
        {
            if (!_contexts.TryGetValue(pid, out var ctx))
            {
                ctx = new ProcessMemoryContext
                {
                    Pid = pid,
                    BaseAddress = baseAddress,
                    RunningRobloxVersion = version
                };
                _contexts[pid] = ctx;
            }
            else
            {
                if (baseAddress != 0) ctx.BaseAddress = baseAddress;
                if (!string.IsNullOrWhiteSpace(version)) ctx.RunningRobloxVersion = version;
            }
            return ctx;
        }
    }

    public int RemoteAllocationCount
    {
        get
        {
            lock (_singleWriteGate)
            {
                return GetContext(_attachedPid)?.RemoteAllocations.Count ?? 0;
            }
        }
    }

    public const ulong PageSize = 4096;
    public const ulong PageMask = ~0xFFFUL;
    public const ulong LocalizedWindowRadius = 2 * 1024 * 1024;
    public int ShadowTableCount
    {
        get
        {
            lock (_singleWriteGate)
            {
                return GetContext(_attachedPid)?.ShadowOriginalBytes.Count ?? 0;
            }
        }
    }

    public int LockedFlagsCount
    {
        get
        {
            lock (_singleWriteGate)
            {
                return GetContext(_attachedPid)?.LockedAttrs.Count ?? 0;
            }
        }
    }

    #region Win32 Native P/Invoke
    private const uint PROCESS_VM_READ = 0x0010;
    private const uint PROCESS_VM_WRITE = 0x0020;
    private const uint PROCESS_VM_OPERATION = 0x0008;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint PROCESS_ACCESS_STEALTH = PROCESS_VM_READ | PROCESS_VM_WRITE | PROCESS_VM_OPERATION;
    private const uint PAGE_READWRITE = 0x04;
    private const uint PAGE_EXECUTE_READWRITE = 0x40;
    private const uint MEM_COMMIT = 0x1000;
    private const uint MEM_PRIVATE = 0x20000;

    private const uint TH32CS_SNAPMODULE = 0x00000008;
    private const uint TH32CS_SNAPMODULE32 = 0x00000010;

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORY_BASIC_INFORMATION
    {
        public IntPtr BaseAddress;
        public IntPtr AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public IntPtr RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_BASIC_INFORMATION
    {
        public IntPtr ExitStatus;
        public IntPtr PebBaseAddress;
        public IntPtr AffinityMask;
        public IntPtr BasePriority;
        public IntPtr UniqueProcessId;
        public IntPtr InheritedFromUniqueProcessId;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MODULEENTRY32
    {
        public uint dwSize;
        public uint th32ModuleID;
        public uint th32ProcessID;
        public uint GlblcntUsage;
        public uint ProccntUsage;
        public IntPtr modBaseAddr;
        public uint modBaseSize;
        public IntPtr hModule;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szModule;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExePath;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
    private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string lpModuleName);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr LoadLibrary(string lpLibFileName);

    public static IntPtr GetNtdllHandle() => GetModuleHandle("ntdll.dll");
    public static IntPtr GetProcAddressDirect(IntPtr hModule, string name) => GetProcAddress(hModule, name);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
    private delegate bool CloseHandleDelegate(IntPtr hObject);
    private static CloseHandleDelegate? _pfnCloseHandle;
    private static bool CloseHandle(IntPtr hObject)
    {
        _pfnCloseHandle ??= ResolveProc<CloseHandleDelegate>("kernel32.dll", "CloseHandle");
        return _pfnCloseHandle != null && _pfnCloseHandle(hObject);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
    private delegate IntPtr CreateToolhelp32SnapshotDelegate(uint dwFlags, uint th32ProcessID);
    private static CreateToolhelp32SnapshotDelegate? _pfnCreateToolhelp32Snapshot;
    private static IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID)
    {
        _pfnCreateToolhelp32Snapshot ??= ResolveProc<CreateToolhelp32SnapshotDelegate>("kernel32.dll", "CreateToolhelp32Snapshot");
        return _pfnCreateToolhelp32Snapshot != null ? _pfnCreateToolhelp32Snapshot(dwFlags, th32ProcessID) : IntPtr.Zero;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Auto, SetLastError = true)]
    private delegate bool Module32FirstDelegate(IntPtr hSnapshot, ref MODULEENTRY32 lpme);
    private static Module32FirstDelegate? _pfnModule32First;
    private static bool Module32First(IntPtr hSnapshot, ref MODULEENTRY32 lpme)
    {
        _pfnModule32First ??= ResolveProc<Module32FirstDelegate>("kernel32.dll", "Module32FirstW") ?? ResolveProc<Module32FirstDelegate>("kernel32.dll", "Module32First");
        return _pfnModule32First != null && _pfnModule32First(hSnapshot, ref lpme);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Auto, SetLastError = true)]
    private delegate bool Module32NextDelegate(IntPtr hSnapshot, ref MODULEENTRY32 lpme);
    private static Module32NextDelegate? _pfnModule32Next;
    private static bool Module32Next(IntPtr hSnapshot, ref MODULEENTRY32 lpme)
    {
        _pfnModule32Next ??= ResolveProc<Module32NextDelegate>("kernel32.dll", "Module32NextW") ?? ResolveProc<Module32NextDelegate>("kernel32.dll", "Module32Next");
        return _pfnModule32Next != null && _pfnModule32Next(hSnapshot, ref lpme);
    }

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

    [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
    private delegate IntPtr OpenProcessDelegate(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);
    private static OpenProcessDelegate? _pfnOpenProcess;
    private static IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId)
    {
        _pfnOpenProcess ??= ResolveProc<OpenProcessDelegate>("kernel32.dll", "OpenProcess");
        return _pfnOpenProcess != null ? _pfnOpenProcess(dwDesiredAccess, bInheritHandle, dwProcessId) : IntPtr.Zero;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
    private delegate IntPtr VirtualAllocDelegate(IntPtr lpAddress, IntPtr dwSize, uint flAllocationType, uint flProtect);
    private static VirtualAllocDelegate? _pfnVirtualAlloc;
    private static IntPtr VirtualAlloc(IntPtr lpAddress, IntPtr dwSize, uint flAllocationType, uint flProtect)
    {
        _pfnVirtualAlloc ??= ResolveProc<VirtualAllocDelegate>("kernel32.dll", "VirtualAlloc");
        return _pfnVirtualAlloc != null ? _pfnVirtualAlloc(lpAddress, dwSize, flAllocationType, flProtect) : IntPtr.Zero;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
    private delegate bool VirtualProtectDelegate(IntPtr lpAddress, IntPtr dwSize, uint flNewProtect, out uint lpflOldProtect);
    private static VirtualProtectDelegate? _pfnVirtualProtect;
    private static bool VirtualProtect(IntPtr lpAddress, IntPtr dwSize, uint flNewProtect, out uint lpflOldProtect)
    {
        _pfnVirtualProtect ??= ResolveProc<VirtualProtectDelegate>("kernel32.dll", "VirtualProtect");
        if (_pfnVirtualProtect != null) return _pfnVirtualProtect(lpAddress, dwSize, flNewProtect, out lpflOldProtect);
        lpflOldProtect = 0;
        return false;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
    private delegate bool VirtualFreeDelegate(IntPtr lpAddress, IntPtr dwSize, uint dwFreeType);
    private static VirtualFreeDelegate? _pfnVirtualFree;
    private static bool VirtualFree(IntPtr lpAddress, IntPtr dwSize, uint dwFreeType)
    {
        _pfnVirtualFree ??= ResolveProc<VirtualFreeDelegate>("kernel32.dll", "VirtualFree");
        return _pfnVirtualFree != null && _pfnVirtualFree(lpAddress, dwSize, dwFreeType);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
    private delegate IntPtr VirtualAllocExDelegate(IntPtr hProcess, IntPtr lpAddress, IntPtr dwSize, uint flAllocationType, uint flProtect);
    private static VirtualAllocExDelegate? _pfnVirtualAllocEx;
    private static IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, IntPtr dwSize, uint flAllocationType, uint flProtect)
    {
        _pfnVirtualAllocEx ??= ResolveProc<VirtualAllocExDelegate>("kernel32.dll", "VirtualAllocEx");
        return _pfnVirtualAllocEx != null ? _pfnVirtualAllocEx(hProcess, lpAddress, dwSize, flAllocationType, flProtect) : IntPtr.Zero;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
    private delegate bool VirtualFreeExDelegate(IntPtr hProcess, IntPtr lpAddress, IntPtr dwSize, uint dwFreeType);
    private static VirtualFreeExDelegate? _pfnVirtualFreeEx;
    private static bool VirtualFreeEx(IntPtr hProcess, IntPtr lpAddress, IntPtr dwSize, uint dwFreeType)
    {
        _pfnVirtualFreeEx ??= ResolveProc<VirtualFreeExDelegate>("kernel32.dll", "VirtualFreeEx");
        return _pfnVirtualFreeEx != null && _pfnVirtualFreeEx(hProcess, lpAddress, dwSize, dwFreeType);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
    private delegate bool VirtualProtectExDelegate(IntPtr hProcess, IntPtr lpAddress, IntPtr dwSize, uint flNewProtect, out uint lpflOldProtect);
    private static VirtualProtectExDelegate? _pfnVirtualProtectEx;
    private static bool VirtualProtectEx(IntPtr hProcess, IntPtr lpAddress, IntPtr dwSize, uint flNewProtect, out uint lpflOldProtect)
    {
        _pfnVirtualProtectEx ??= ResolveProc<VirtualProtectExDelegate>("kernel32.dll", "VirtualProtectEx");
        if (_pfnVirtualProtectEx != null) return _pfnVirtualProtectEx(hProcess, lpAddress, dwSize, flNewProtect, out lpflOldProtect);
        lpflOldProtect = 0;
        return false;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
    private delegate bool WriteProcessMemoryDelegate(IntPtr hProcess, IntPtr lpAddress, byte[] lpBuffer, IntPtr nSize, out IntPtr lpNumberOfBytesWritten);
    private static WriteProcessMemoryDelegate? _pfnWriteProcessMemory;
    private static bool WriteProcessMemory(IntPtr hProcess, IntPtr lpAddress, byte[] lpBuffer, IntPtr nSize, out IntPtr lpNumberOfBytesWritten)
    {
        _pfnWriteProcessMemory ??= ResolveProc<WriteProcessMemoryDelegate>("kernel32.dll", "WriteProcessMemory");
        if (_pfnWriteProcessMemory != null) return _pfnWriteProcessMemory(hProcess, lpAddress, lpBuffer, nSize, out lpNumberOfBytesWritten);
        lpNumberOfBytesWritten = IntPtr.Zero;
        return false;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
    private delegate bool ReadProcessMemoryDelegate(IntPtr hProcess, IntPtr lpAddress, [Out] byte[] lpBuffer, IntPtr nSize, out IntPtr lpNumberOfBytesRead);
    private static ReadProcessMemoryDelegate? _pfnReadProcessMemory;
    private static bool ReadProcessMemory(IntPtr hProcess, IntPtr lpAddress, [Out] byte[] lpBuffer, IntPtr nSize, out IntPtr lpNumberOfBytesRead)
    {
        _pfnReadProcessMemory ??= ResolveProc<ReadProcessMemoryDelegate>("kernel32.dll", "ReadProcessMemory");
        if (_pfnReadProcessMemory != null) return _pfnReadProcessMemory(hProcess, lpAddress, lpBuffer, nSize, out lpNumberOfBytesRead);
        lpNumberOfBytesRead = IntPtr.Zero;
        return false;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
    private delegate IntPtr VirtualQueryExDelegate(IntPtr hProcess, IntPtr lpAddress, out MEMORY_BASIC_INFORMATION lpBuffer, IntPtr dwLength);
    private static VirtualQueryExDelegate? _pfnVirtualQueryEx;
    private static IntPtr VirtualQueryEx(IntPtr hProcess, IntPtr lpAddress, out MEMORY_BASIC_INFORMATION lpBuffer, IntPtr dwLength)
    {
        _pfnVirtualQueryEx ??= ResolveProc<VirtualQueryExDelegate>("kernel32.dll", "VirtualQueryEx");
        if (_pfnVirtualQueryEx != null) return _pfnVirtualQueryEx(hProcess, lpAddress, out lpBuffer, dwLength);
        lpBuffer = default;
        return IntPtr.Zero;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
    private delegate int NtWriteVirtualMemoryDelegate(IntPtr ProcessHandle, IntPtr BaseAddress, byte[] Buffer, IntPtr NumberOfBytesToWrite, out IntPtr NumberOfBytesWritten);
    private static NtWriteVirtualMemoryDelegate? _pfnNtWriteVirtualMemory;
    private static int NtWriteVirtualMemory(IntPtr ProcessHandle, IntPtr BaseAddress, byte[] Buffer, IntPtr NumberOfBytesToWrite, out IntPtr NumberOfBytesWritten)
    {
        _pfnNtWriteVirtualMemory ??= ResolveProc<NtWriteVirtualMemoryDelegate>("ntdll.dll", "NtWriteVirtualMemory");
        if (_pfnNtWriteVirtualMemory != null) return _pfnNtWriteVirtualMemory(ProcessHandle, BaseAddress, Buffer, NumberOfBytesToWrite, out NumberOfBytesWritten);
        NumberOfBytesWritten = IntPtr.Zero;
        return -1;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
    private delegate int NtReadVirtualMemoryDelegate(IntPtr ProcessHandle, IntPtr BaseAddress, [Out] byte[] Buffer, IntPtr NumberOfBytesToRead, out IntPtr NumberOfBytesRead);
    private static NtReadVirtualMemoryDelegate? _pfnNtReadVirtualMemory;
    private static int NtReadVirtualMemory(IntPtr ProcessHandle, IntPtr BaseAddress, [Out] byte[] Buffer, IntPtr NumberOfBytesToRead, out IntPtr NumberOfBytesRead)
    {
        _pfnNtReadVirtualMemory ??= ResolveProc<NtReadVirtualMemoryDelegate>("ntdll.dll", "NtReadVirtualMemory");
        if (_pfnNtReadVirtualMemory != null) return _pfnNtReadVirtualMemory(ProcessHandle, BaseAddress, Buffer, NumberOfBytesToRead, out NumberOfBytesRead);
        NumberOfBytesRead = IntPtr.Zero;
        return -1;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
    private delegate int NtQueryInformationProcessDelegate(IntPtr ProcessHandle, int ProcessInformationClass, out PROCESS_BASIC_INFORMATION ProcessInformation, int ProcessInformationLength, out int ReturnLength);
    private static NtQueryInformationProcessDelegate? _pfnNtQueryInformationProcess;
    private static int NtQueryInformationProcess(IntPtr ProcessHandle, int ProcessInformationClass, out PROCESS_BASIC_INFORMATION ProcessInformation, int ProcessInformationLength, out int ReturnLength)
    {
        _pfnNtQueryInformationProcess ??= ResolveProc<NtQueryInformationProcessDelegate>("ntdll.dll", "NtQueryInformationProcess");
        if (_pfnNtQueryInformationProcess != null) return _pfnNtQueryInformationProcess(ProcessHandle, ProcessInformationClass, out ProcessInformation, ProcessInformationLength, out ReturnLength);
        ProcessInformation = default;
        ReturnLength = 0;
        return -1;
    }
    #endregion

    #region Direct Syscalls x64 (Byfron / Hyperion Hook Evasion)
    public static class DirectSyscallEngine
    {
        private static bool _initialized;
        private static IntPtr _stubPage = IntPtr.Zero;
        private static int _ssnWrite = -1;
        private static int _ssnProtect = -1;
        private static int _ssnRead = -1;

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate int NtWriteVirtualMemoryFn(IntPtr processHandle, IntPtr baseAddress, IntPtr buffer, IntPtr numberOfBytesToWrite, out IntPtr numberOfBytesWritten);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate int NtProtectVirtualMemoryFn(IntPtr processHandle, ref IntPtr baseAddress, ref IntPtr regionSize, uint newProtect, out uint oldProtect);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate int NtReadVirtualMemoryFn(IntPtr processHandle, IntPtr baseAddress, IntPtr buffer, IntPtr numberOfBytesToRead, out IntPtr numberOfBytesRead);

        private static NtWriteVirtualMemoryFn? _ntWriteSyscall;
        private static NtProtectVirtualMemoryFn? _ntProtectSyscall;
        private static NtReadVirtualMemoryFn? _ntReadSyscall;

        public static bool IsAvailable => _initialized && _ntWriteSyscall != null && _stubPage != IntPtr.Zero;
        public static int SsnWrite => _ssnWrite;
        public static int SsnProtect => _ssnProtect;
        public static int SsnRead => _ssnRead;
        public static IntPtr SyscallAddr { get; private set; }

        static DirectSyscallEngine()
        {
            Initialize();
        }

        public static void Initialize()
        {
            if (_initialized) return;
            if (!Environment.Is64BitProcess) return;

            try
            {
                var hNtdll = GetModuleHandle("ntdll.dll");
                if (hNtdll == IntPtr.Zero) return;

                byte[]? diskNtdll = null;
                try
                {
                    var ntdllPath = Path.Combine(Environment.SystemDirectory, "ntdll.dll");
                    if (File.Exists(ntdllPath))
                    {
                        diskNtdll = File.ReadAllBytes(ntdllPath);
                    }
                }
                catch { }

                // Dynamic SSN Resolution
                _ssnWrite = ResolveSsn("NtWriteVirtualMemory", diskNtdll, hNtdll);
                _ssnProtect = ResolveSsn("NtProtectVirtualMemory", diskNtdll, hNtdll);
                _ssnRead = ResolveSsn("NtReadVirtualMemory", diskNtdll, hNtdll);

                if (_ssnWrite < 0) return;

                // Search for 'syscall; ret' (0F 05 C3) inside ntdll for indirect syscalls
                var ntdllSyscallAddr = FindNtdllSyscall(hNtdll);
                SyscallAddr = ntdllSyscallAddr;

                // Allocate executable memory page for stubs
                _stubPage = VirtualAlloc(IntPtr.Zero, (IntPtr)4096, 0x3000 /* MEM_COMMIT | MEM_RESERVE */, PAGE_EXECUTE_READWRITE);
                if (_stubPage == IntPtr.Zero) return;

                // Offset 0: NtWriteVirtualMemory
                var stubWrite = CreateStub(_ssnWrite, ntdllSyscallAddr);
                Marshal.Copy(stubWrite, 0, _stubPage, stubWrite.Length);
                _ntWriteSyscall = Marshal.GetDelegateForFunctionPointer<NtWriteVirtualMemoryFn>(_stubPage);

                // Offset 64: NtProtectVirtualMemory
                if (_ssnProtect >= 0)
                {
                    var stubProtect = CreateStub(_ssnProtect, ntdllSyscallAddr);
                    var protectPtr = (IntPtr)(_stubPage.ToInt64() + 64);
                    Marshal.Copy(stubProtect, 0, protectPtr, stubProtect.Length);
                    _ntProtectSyscall = Marshal.GetDelegateForFunctionPointer<NtProtectVirtualMemoryFn>(protectPtr);
                }

                // Offset 128: NtReadVirtualMemory
                if (_ssnRead >= 0)
                {
                    var stubRead = CreateStub(_ssnRead, ntdllSyscallAddr);
                    var readPtr = (IntPtr)(_stubPage.ToInt64() + 128);
                    Marshal.Copy(stubRead, 0, readPtr, stubRead.Length);
                    _ntReadSyscall = Marshal.GetDelegateForFunctionPointer<NtReadVirtualMemoryFn>(readPtr);
                }

                VirtualProtect(_stubPage, (IntPtr)4096, 0x20 /* PAGE_EXECUTE_READ */, out _);
                _initialized = true;
            }
            catch
            {
                // Fallback to P/Invoke
            }
        }

        private static int ResolveSsn(string functionName, byte[]? diskNtdll, IntPtr hNtdll)
        {
            if (diskNtdll != null)
            {
                var ssn = ResolveSsnFromDiskPe(diskNtdll, functionName);
                if (ssn >= 0) return ssn;
            }
            return ResolveSsnFromMemory(hNtdll, functionName);
        }

        private static int ResolveSsnFromDiskPe(byte[] pe, string functionName)
        {
            try
            {
                if (pe.Length < 0x200 || pe[0] != 0x4D || pe[1] != 0x5A) return -1;
                var e_lfanew = BitConverter.ToInt32(pe, 0x3C);
                if (e_lfanew <= 0 || e_lfanew + 0x108 > pe.Length) return -1;
                if (pe[e_lfanew] != 0x50 || pe[e_lfanew + 1] != 0x45) return -1;

                var machine = BitConverter.ToUInt16(pe, e_lfanew + 4);
                if (machine != 0x8664) return -1;

                var numSections = BitConverter.ToUInt16(pe, e_lfanew + 6);
                var optHeaderSize = BitConverter.ToUInt16(pe, e_lfanew + 20);
                var optHeaderOffset = e_lfanew + 24;
                var exportRva = BitConverter.ToUInt32(pe, optHeaderOffset + 112);
                if (exportRva == 0) return -1;

                var sectionHeadersOffset = optHeaderOffset + optHeaderSize;
                uint RvaToFileOffset(uint rva)
                {
                    for (int s = 0; s < numSections; s++)
                    {
                        var sOffset = sectionHeadersOffset + s * 40;
                        var vSize = BitConverter.ToUInt32(pe, sOffset + 8);
                        var vAddr = BitConverter.ToUInt32(pe, sOffset + 12);
                        var rawSize = BitConverter.ToUInt32(pe, sOffset + 16);
                        var rawPtr = BitConverter.ToUInt32(pe, sOffset + 20);
                        if (rva >= vAddr && rva < vAddr + Math.Max(vSize, rawSize))
                        {
                            return rawPtr + (rva - vAddr);
                        }
                    }
                    return 0;
                }

                var expFileOffset = RvaToFileOffset(exportRva);
                if (expFileOffset == 0 || expFileOffset + 40 > pe.Length) return -1;

                var numNames = BitConverter.ToUInt32(pe, (int)expFileOffset + 24);
                var funcsRva = BitConverter.ToUInt32(pe, (int)expFileOffset + 28);
                var namesRva = BitConverter.ToUInt32(pe, (int)expFileOffset + 32);
                var ordsRva = BitConverter.ToUInt32(pe, (int)expFileOffset + 36);

                var funcsOffset = RvaToFileOffset(funcsRva);
                var namesOffset = RvaToFileOffset(namesRva);
                var ordsOffset = RvaToFileOffset(ordsRva);

                for (uint i = 0; i < numNames; i++)
                {
                    var nameRva = BitConverter.ToUInt32(pe, (int)(namesOffset + i * 4));
                    var nameOffset = RvaToFileOffset(nameRva);
                    if (nameOffset == 0) continue;

                    int end = (int)nameOffset;
                    while (end < pe.Length && pe[end] != 0) end++;
                    var name = System.Text.Encoding.ASCII.GetString(pe, (int)nameOffset, end - (int)nameOffset);

                    if (string.Equals(name, functionName, StringComparison.OrdinalIgnoreCase))
                    {
                        var ordinal = BitConverter.ToUInt16(pe, (int)(ordsOffset + i * 2));
                        var funcRva = BitConverter.ToUInt32(pe, (int)(funcsOffset + ordinal * 4));
                        var funcOffset = RvaToFileOffset(funcRva);
                        if (funcOffset == 0 || funcOffset + 8 > pe.Length) return -1;

                        if (pe[funcOffset] == 0x4C && pe[funcOffset + 1] == 0x8B && pe[funcOffset + 2] == 0xD1 && pe[funcOffset + 3] == 0xB8)
                        {
                            return BitConverter.ToInt32(pe, (int)funcOffset + 4);
                        }
                        break;
                    }
                }
            }
            catch { }
            return -1;
        }

        private static int ResolveSsnFromMemory(IntPtr ntdll, string functionName)
        {
            try
            {
                var proc = GetProcAddress(ntdll, functionName);
                if (proc == IntPtr.Zero) return -1;

                var bytes = new byte[8];
                Marshal.Copy(proc, bytes, 0, 8);

                if (bytes[0] == 0x4C && bytes[1] == 0x8B && bytes[2] == 0xD1 && bytes[3] == 0xB8)
                {
                    return BitConverter.ToInt32(bytes, 4);
                }

                // Halo's Gate: scan neighboring unhooked syscall stubs
                for (int k = 1; k <= 32; k++)
                {
                    var downAddr = (IntPtr)(proc.ToInt64() + k * 32);
                    Marshal.Copy(downAddr, bytes, 0, 8);
                    if (bytes[0] == 0x4C && bytes[1] == 0x8B && bytes[2] == 0xD1 && bytes[3] == 0xB8)
                    {
                        return BitConverter.ToInt32(bytes, 4) - k;
                    }

                    var upAddr = (IntPtr)(proc.ToInt64() - k * 32);
                    Marshal.Copy(upAddr, bytes, 0, 8);
                    if (bytes[0] == 0x4C && bytes[1] == 0x8B && bytes[2] == 0xD1 && bytes[3] == 0xB8)
                    {
                        return BitConverter.ToInt32(bytes, 4) + k;
                    }
                }
            }
            catch { }
            return -1;
        }

        private static IntPtr FindNtdllSyscall(IntPtr hNtdll)
        {
            string[] candidateFunctions =
            [
                "NtYieldExecution",
                "NtTestAlert",
                "NtQuerySystemInformation",
                "NtClose",
                "NtWriteVirtualMemory",
                "NtProtectVirtualMemory",
                "NtReadVirtualMemory"
            ];

            foreach (var func in candidateFunctions)
            {
                try
                {
                    var proc = GetProcAddress(hNtdll, func);
                    if (proc != IntPtr.Zero)
                    {
                        var buf = new byte[64];
                        Marshal.Copy(proc, buf, 0, 64);
                        for (int i = 0; i < buf.Length - 2; i++)
                        {
                            if (buf[i] == 0x0F && buf[i + 1] == 0x05 && buf[i + 2] == 0xC3)
                            {
                                return (IntPtr)(proc.ToInt64() + i);
                            }
                        }
                    }
                }
                catch { }
            }
            return IntPtr.Zero;
        }

        private static byte[] CreateStub(int ssn, IntPtr ntdllSyscallAddr)
        {
            if (ntdllSyscallAddr != IntPtr.Zero)
            {
                // Indirect Syscall:
                // 4C 8B D1          mov r10, rcx
                // B8 xx xx xx xx    mov eax, ssn
                // 49 BB <addr:8b>   mov r11, ntdllSyscallAddr
                // 41 FF E3          jmp r11
                var stub = new byte[21];
                stub[0] = 0x4C; stub[1] = 0x8B; stub[2] = 0xD1;
                stub[3] = 0xB8;
                Array.Copy(BitConverter.GetBytes(ssn), 0, stub, 4, 4);
                stub[8] = 0x49; stub[9] = 0xBB;
                Array.Copy(BitConverter.GetBytes(ntdllSyscallAddr.ToInt64()), 0, stub, 10, 8);
                stub[18] = 0x41; stub[19] = 0xFF; stub[20] = 0xE3;
                return stub;
            }
            else
            {
                // Direct Syscall:
                // 4C 8B D1          mov r10, rcx
                // B8 xx xx xx xx    mov eax, ssn
                // 0F 05             syscall
                // C3                ret
                var stub = new byte[11];
                stub[0] = 0x4C; stub[1] = 0x8B; stub[2] = 0xD1;
                stub[3] = 0xB8;
                Array.Copy(BitConverter.GetBytes(ssn), 0, stub, 4, 4);
                stub[8] = 0x0F; stub[9] = 0x05;
                stub[10] = 0xC3;
                return stub;
            }
        }

        public static bool TrySyscallWrite(IntPtr hProcess, ulong address, byte[] data)
        {
            if (_ntWriteSyscall == null || hProcess == IntPtr.Zero || data.Length == 0) return false;
            var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                var status = _ntWriteSyscall(hProcess, (IntPtr)address, pin.AddrOfPinnedObject(), (IntPtr)data.Length, out var written);
                return status == 0 && written.ToInt64() == data.Length;
            }
            catch { return false; }
            finally { pin.Free(); }
        }

        public static bool TrySyscallRead(IntPtr hProcess, ulong address, byte[] buffer, int length)
        {
            if (_ntReadSyscall == null || hProcess == IntPtr.Zero || length <= 0 || length > buffer.Length) return false;
            var pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            try
            {
                var status = _ntReadSyscall(hProcess, (IntPtr)address, pin.AddrOfPinnedObject(), (IntPtr)length, out var read);
                return status == 0 && read.ToInt64() == length;
            }
            catch { return false; }
            finally { pin.Free(); }
        }

        public static bool TrySyscallProtect(IntPtr hProcess, ulong address, int size, uint newProtect, out uint oldProtect)
        {
            oldProtect = 0;
            if (_ntProtectSyscall == null || hProcess == IntPtr.Zero || size <= 0) return false;
            try
            {
                var baseAddr = (IntPtr)address;
                var regSize = (IntPtr)size;
                var status = _ntProtectSyscall(hProcess, ref baseAddr, ref regSize, newProtect, out oldProtect);
                return status == 0;
            }
            catch { return false; }
        }

        public static void Shutdown()
        {
            if (_stubPage != IntPtr.Zero)
            {
                VirtualFree(_stubPage, IntPtr.Zero, 0x8000 /* MEM_RELEASE */);
                _stubPage = IntPtr.Zero;
            }
            _initialized = false;
            _ntWriteSyscall = null;
            _ntProtectSyscall = null;
            _ntReadSyscall = null;
        }
    }
    #endregion

    #region Single-Shot Stealth Handle Scope
    private readonly struct StealthHandleScope : IDisposable
    {
        public IntPtr Handle { get; }

        public StealthHandleScope(int pid)
        {
            Handle = OpenStealthHandle(pid);
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
            {
                CloseHandle(Handle);
            }
        }
    }

    private static IntPtr OpenStealthHandle(int pid)
    {
        if (pid <= 0) return IntPtr.Zero;

        uint[] accessLadder = [
            PROCESS_ACCESS_STEALTH,
            PROCESS_ACCESS_STEALTH | PROCESS_QUERY_LIMITED_INFORMATION,
            0x1F0FFF
        ];

        foreach (var access in accessLadder)
        {
            var h = OpenProcess(access, false, pid);
            if (h != IntPtr.Zero) return h;
        }
        return IntPtr.Zero;
    }
    #endregion

    public MemoryService(LogService log)
    {
        _log = log;
        try
        {
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("Rikeoware/1.0 (Windows NT 10.0; Win64; x64)");
        }
        catch { }
        _verifyLoop = Task.Run(VerifyLocksLoopAsync);
        Task.Run(() =>
        {
            LoadCachedOffsets();
            return LoadOffsetsAsync();
        });
    }

    public ulong BaseAddress => _baseAddress;
    public int AttachedPid => _attachedPid;
    public int OffsetCount => _rvaOffsets.Count;
    public IReadOnlyDictionary<string, ulong> RvaOffsets => _rvaOffsets;
    public string? RunningRobloxVersion => _runningRobloxVersion;
    public string? OffsetsVersion => _offsetsVersion;
    public bool HasLiveFlagMap => _fflagListRva != 0;

    public bool HasRva(string flagName)
    {
        if (string.IsNullOrWhiteSpace(flagName)) return false;
        return _rvaOffsets.ContainsKey(flagName) || _rvaOffsets.ContainsKey(CleanFlagName(flagName));
    }

    public readonly record struct LiveMapRefreshResult(bool Success, int LiveFlags, int NewRvas, string Message);

    /// <summary>
    /// Re-enumerates the live FFlagList map with the previously resolved map
    /// location, so flags the engine registers later (after a place loads) get
    /// an RVA without paying for a full signature scan.
    /// </summary>
    public LiveMapRefreshResult RefreshLiveFlagMap()
    {
        if (_attachedPid == 0 || _baseAddress == 0)
            return new(false, 0, 0, "Roblox não está anexado.");
        if (_fflagListRva == 0)
            return new(false, 0, 0, "Mapa vivo ainda não localizado: rode uma varredura de offsets uma vez.");

        using var scope = new StealthHandleScope(_attachedPid);
        if (scope.Handle == IntPtr.Zero)
            return new(false, 0, 0, "Não foi possível abrir o processo do Roblox.");

        var accessor = new DelegateMemoryAccessor(_baseAddress, (addr, size) => ReadMemoryInternal(scope.Handle, addr, size));
        var mapContainer = accessor.ReadUInt64(_baseAddress + _fflagListRva);
        if (mapContainer < 0x100000 || mapContainer > 0x00007FFFFFFFFFFF ||
            accessor.ReadUInt32(mapContainer) != AobScanService.MsvcLoadFactorMarker)
        {
            return new(false, 0, 0, "O mapa de flags mudou de lugar nesta build: rode uma varredura de offsets.");
        }

        // The value slot offset moved between builds (0x20 in current clients,
        // 0xC0 in older ones). Measure it per process before trusting the map.
        var measuredToValue = AobScanService.ResolveFlagToValueOffset(accessor, mapContainer, _flagToValueOffset);
        var offsetChanged = measuredToValue != _flagToValueOffset;
        if (offsetChanged)
        {
            _log.Info($"[Mapa Vivo] Layout do mapa atualizado: ToValue 0x{_flagToValueOffset:X} → 0x{measuredToValue:X}.");
            _flagToValueOffset = measuredToValue;
        }

        var (found, visited) = AobScanService.EnumerateFlagMap(accessor, mapContainer, _flagToValueOffset, 60000, out var neighborRecovered);
        if (found.Count == 0)
        {
            _log.Warning($"[Mapa Vivo] Enumeração vazia: {visited} nós lidos sem RVA válida (ToValue 0x{_flagToValueOffset:X}).");
            return new(false, 0, 0, "Mapa vivo vazio ou inacessível.");
        }

        // Cross-check overlapping RVAs against the loaded table: a stale map
        // pointer from another build would disagree on every shared flag.
        var shared = 0;
        var agree = 0;
        foreach (var (name, rva) in found)
        {
            if (_rvaOffsets.TryGetValue(CleanFlagName(name), out var known))
            {
                shared++;
                if (known == rva) agree++;
            }
        }
        if (agree == 0 && shared > 0 && _rvaOffsets.Count > 0)
        {
            _log.Warning($"[Mapa Vivo] Mapa lido ({found.Count} flags) não confere com a tabela: {shared} RVAs em comum, nenhum igual.");
            return new(false, 0, 0, "Mapa vivo não confere com a tabela desta build: rode uma varredura de offsets.");
        }

        var added = 0;
        var uniqueNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        lock (_singleWriteGate)
        {
            foreach (var (name, rva) in found)
            {
                var clean = CleanFlagName(name);
                uniqueNames.Add(clean);
                if (!_rvaOffsets.ContainsKey(clean)) added++;
                _rvaOffsets[clean] = rva;
                _rvaOffsets[name] = rva;
            }
        }

        var recoveredText = neighborRecovered > 0 ? $"; {neighborRecovered} RVA(s) recuperados por vizinhança" : string.Empty;
        if (added > 0)
        {
            _log.Info($"[Mapa Vivo] {uniqueNames.Count} flags registradas nesta build; {added} RVA(s) novos incorporados ({visited} nós lidos{recoveredText}).");
        }
        else
        {
            _log.Info($"[Mapa Vivo] {uniqueNames.Count} flags relidas; nenhuma RVA nova ({visited} nós lidos{recoveredText}).");
        }
        if (offsetChanged) SaveOffsetsToCache();
        NotifyLiveNames(uniqueNames);
        return new(true, uniqueNames.Count, added,
            $"{uniqueNames.Count} flags no mapa vivo; {added} RVA(s) novos ({visited} nós lidos{recoveredText}).");
    }

    private void NotifyLiveNames(IEnumerable<string> names)
    {
        var sink = LiveNameSink;
        if (sink is null) return;
        try { sink(names.ToArray()); }
        catch (Exception ex) { _log.Warning($"[Catálogo] Falha ao sincronizar nomes do mapa vivo: {ex.Message}"); }
    }

    public static bool VersionKeyMatches(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
        var cleanA = a.StartsWith("version-", StringComparison.OrdinalIgnoreCase) ? a[8..] : a;
        var cleanB = b.StartsWith("version-", StringComparison.OrdinalIgnoreCase) ? b[8..] : b;
        return string.Equals(cleanA, cleanB, StringComparison.OrdinalIgnoreCase);
    }

    public bool IsVersionCompatible
    {
        get
        {
            // A table loaded by executable fingerprint belongs to this exact
            // binary, regardless of how the version folder was named.
            if (_offsetsExeHash is not null && _runningExeHash is not null)
                return string.Equals(_offsetsExeHash, _runningExeHash, StringComparison.OrdinalIgnoreCase);

            // Unlabeled offsets come from a live AOB scan, so they belong to
            // whatever build is in memory. Labeled offsets must match the build.
            if (string.IsNullOrEmpty(_offsetsVersion)) return true;
            if (string.IsNullOrEmpty(_runningRobloxVersion)) return false;

            return VersionKeyMatches(_runningRobloxVersion, _offsetsVersion);
        }
    }

    public bool IsAttached
    {
        get
        {
            if (_attachedPid == 0 || _baseAddress == 0) return false;
            try
            {
                using var p = Process.GetProcessById(_attachedPid);
                return !p.HasExited;
            }
            catch
            {
                _attachedPid = 0;
                _baseAddress = 0;
                _runningRobloxVersion = null;
                _runningExeHash = null;
                _runningExeHashPid = 0;
                return false;
            }
        }
    }

    private static bool IsProcessAlive(int pid)
    {
        if (pid <= 0) return false;
        try
        {
            using var proc = Process.GetProcessById(pid);
            return !proc.HasExited;
        }
        catch
        {
            return false;
        }
    }

    public bool TryApplySingleFlag(FastFlag flag, bool dflockEnabled)
    {
        lock (_singleWriteGate)
        {
            if (!IsAttached || !IsSafeForMemoryInjection(flag.Name)) return false;

            using var scope = new StealthHandleScope(_attachedPid);
            if (scope.Handle == IntPtr.Zero) return false;

            if (!IsVersionCompatible)
            {
                EnsureOffsetsForRunningVersion(_attachedPid, _baseAddress, scope.Handle);
            }

            if (!IsVersionCompatible) return false;

            var clean = CleanFlagName(flag.Name);
            if (!_rvaOffsets.TryGetValue(clean, out var rva) && !_rvaOffsets.TryGetValue(flag.Name, out rva)) return false;
            var address = _baseAddress + rva;

            if (!WriteFlag(flag.Name, flag.Type, flag.Value, address, scope.Handle)) return false;
            if (dflockEnabled) LockDynamicFlagsInternal(scope.Handle, [address]);
            return true;
        }
    }

    public bool Attach(int pid)
    {
        if (pid <= 0) return false;

        lock (_singleWriteGate)
        {
            PruneDeadContexts();
            if (_contexts.TryGetValue(pid, out var existing) && existing.BaseAddress != 0 && IsProcessAlive(pid))
            {
                _attachedPid = pid;
                _baseAddress = existing.BaseAddress;
                _runningRobloxVersion = existing.RunningRobloxVersion;
                return true;
            }

            using var scope = new StealthHandleScope(pid);
            if (scope.Handle == IntPtr.Zero) return false;

            var baseAddr = ResolveRobloxBase(pid, scope.Handle);
            if (baseAddr != 0)
            {
                var version = ResolveRobloxVersion(pid);

                // An unrecognized or uncached build can still match a table by
                // fingerprinting the executable, skipping a full AOB scan.
                if (string.IsNullOrEmpty(version) || !HasOffsetsForVersion(version))
                {
                    var hash = EnsureRunningExeHash(pid);
                    if (hash is not null) TryLoadExeTable(hash);
                }

                var ctx = GetOrCreateContext(pid, baseAddr, version);
                _attachedPid = pid;
                _baseAddress = baseAddr;
                _runningRobloxVersion = version;
                _log.Info($"Memória: Conectado ao Roblox (PID {pid}, Base: 0x{_baseAddress:X}, Versão: {_runningRobloxVersion ?? "Desconhecida"}{(_runningExeHash is not null ? $", Fingerprint: {_runningExeHash[..12]}…" : string.Empty)})");
                EnsureOffsetsForRunningVersion(pid, baseAddr, scope.Handle);
                return true;
            }
            else
            {
                _log.Warning($"Memória: Conectado ao PID {pid}, mas o endereço Base não pôde ser resolvido.");
                return false;
            }
        }
    }

    public void Detach(int pid)
    {
        lock (_singleWriteGate)
        {
            if (_contexts.TryGetValue(pid, out var ctx))
            {
                if (ctx.RemoteAllocations.Count > 0)
                {
                    try
                    {
                        using var scope = new StealthHandleScope(pid);
                        if (scope.Handle != IntPtr.Zero)
                        {
                            foreach (var alloc in ctx.RemoteAllocations.Values)
                            {
                                VirtualFreeEx(scope.Handle, alloc.Address, IntPtr.Zero, 0x8000 /* MEM_RELEASE */);
                            }
                        }
                    }
                    catch { }
                }
                _contexts.Remove(pid);
            }

            if (_attachedPid == pid)
            {
                _attachedPid = 0;
                _baseAddress = 0;
                _runningRobloxVersion = null;
                _runningExeHash = null;
                _runningExeHashPid = 0;
            }
        }
    }

    public void Detach()
    {
        if (_attachedPid != 0)
        {
            Detach(_attachedPid);
        }
    }

    public void PruneDeadContexts()
    {
        lock (_singleWriteGate)
        {
            var deadPids = _contexts.Keys.Where(p => p != 0 && !IsProcessAlive(p)).ToList();
            foreach (var pid in deadPids)
            {
                _contexts.Remove(pid);
                _autoAobAttemptedPids.Remove(pid);
            }
            _autoAobAttemptedPids.RemoveWhere(pid => pid != 0 && !IsProcessAlive(pid));
            if (_attachedPid != 0 && !IsProcessAlive(_attachedPid))
            {
                _attachedPid = 0;
                _baseAddress = 0;
                _runningRobloxVersion = null;
                _runningExeHash = null;
                _runningExeHashPid = 0;
            }
        }
    }

    public static string? ResolveRobloxVersion(int pid)
    {
        if (pid <= 0) return null;

        try
        {
            using var proc = Process.GetProcessById(pid);
            var exePath = proc.MainModule?.FileName;
            if (!string.IsNullOrEmpty(exePath))
            {
                var dirName = Path.GetFileName(Path.GetDirectoryName(exePath));
                if (!string.IsNullOrEmpty(dirName) && dirName.StartsWith("version-", StringComparison.OrdinalIgnoreCase))
                {
                    return dirName;
                }
            }
        }
        catch { }

        try
        {
            var snap = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, (uint)pid);
            if (snap != IntPtr.Zero && snap != (IntPtr)(-1))
            {
                try
                {
                    var me = new MODULEENTRY32 { dwSize = (uint)Marshal.SizeOf<MODULEENTRY32>() };
                    if (Module32First(snap, ref me))
                    {
                        do
                        {
                            if (me.szModule.Equals("RobloxPlayerBeta.exe", StringComparison.OrdinalIgnoreCase) ||
                                me.szModule.Equals("RobloxPlayer.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                var dirName = Path.GetFileName(Path.GetDirectoryName(me.szExePath));
                                if (!string.IsNullOrEmpty(dirName) && dirName.StartsWith("version-", StringComparison.OrdinalIgnoreCase))
                                {
                                    return dirName;
                                }
                            }
                        } while (Module32Next(snap, ref me));
                    }
                }
                finally
                {
                    CloseHandle(snap);
                }
            }
        }
        catch { }

        return null;
    }

    private static string? ResolveRobloxExePath(int pid)
    {
        if (pid <= 0) return null;
        try
        {
            using var proc = Process.GetProcessById(pid);
            var path = proc.MainModule?.FileName;
            if (!string.IsNullOrEmpty(path) && File.Exists(path)) return path;
        }
        catch { }

        try
        {
            var snap = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, (uint)pid);
            if (snap != IntPtr.Zero && snap != (IntPtr)(-1))
            {
                try
                {
                    var me = new MODULEENTRY32 { dwSize = (uint)Marshal.SizeOf<MODULEENTRY32>() };
                    if (Module32First(snap, ref me))
                    {
                        do
                        {
                            if (me.szModule.Equals("RobloxPlayerBeta.exe", StringComparison.OrdinalIgnoreCase) ||
                                me.szModule.Equals("RobloxPlayer.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                if (!string.IsNullOrEmpty(me.szExePath) && File.Exists(me.szExePath)) return me.szExePath;
                            }
                        } while (Module32Next(snap, ref me));
                    }
                }
                finally
                {
                    CloseHandle(snap);
                }
            }
        }
        catch { }
        return null;
    }

    /// <summary>
    /// Hashes the attached executable so a table can be matched to the exact
    /// binary even when the version folder is missing or renamed. The hash is
    /// memoized by path/size/timestamp, so only the first launch of a build
    /// pays for reading the file.
    /// </summary>
    private string? EnsureRunningExeHash(int pid)
    {
        if (_runningExeHash is not null && _runningExeHashPid == pid) return _runningExeHash;
        if (pid <= 0) return null;

        try
        {
            var path = ResolveRobloxExePath(pid);
            if (string.IsNullOrEmpty(path)) return null;

            var info = new FileInfo(path);
            lock (ExeHashMemoGate)
            {
                if (ExeHashMemo.TryGetValue(path, out var cached) &&
                    cached.Size == info.Length && cached.WriteUtc == info.LastWriteTimeUtc)
                {
                    _runningExeHash = cached.Hash;
                    _runningExeHashPid = pid;
                    return cached.Hash;
                }
            }

            string hash;
            using (var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream))[..32].ToLowerInvariant();
            }

            lock (ExeHashMemoGate)
            {
                ExeHashMemo[path] = (info.Length, info.LastWriteTimeUtc, hash);
            }
            _runningExeHash = hash;
            _runningExeHashPid = pid;
            return hash;
        }
        catch (Exception ex)
        {
            _log.Warning($"Memória: não foi possível calcular o fingerprint do executável ({ex.Message}).");
            return null;
        }
    }

    /// <summary>Loads an offsets table keyed by the executable hash.</summary>
    private bool TryLoadExeTable(string? hash)
    {        if (string.IsNullOrEmpty(hash) || !File.Exists(CacheFilePath)) return false;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(CacheFilePath));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("exe_builds", out var builds) ||
                builds.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            foreach (var entry in builds.EnumerateObject())
            {
                if (!entry.Name.Equals(hash, StringComparison.OrdinalIgnoreCase)) continue;
                var node = entry.Value;
                var version = node.TryGetProperty("version", out var vProp) && vProp.ValueKind == JsonValueKind.String
                    ? vProp.GetString()
                    : null;
                if (!IsVersionKey(version)) version = null;

                Dictionary<string, string>? map = null;
                if (node.TryGetProperty("offsets", out var offProp) && offProp.ValueKind == JsonValueKind.Object)
                {
                    map = JsonSerializer.Deserialize<Dictionary<string, string>>(offProp.GetRawText());
                }

                if ((map is null || map.Count < 100) && version is not null)
                {
                    if (!TryLoadFromCacheForVersion(version)) return false;
                    _offsetsExeHash = hash;
                    _log.Info($"Memória: tabela de {version} reutilizada pelo fingerprint do executável ({hash[..12]}…).");
                    return true;
                }
                if (map is null || map.Count < 100) return false;

                var tempMap = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
                foreach (var (key, hex) in map)
                {
                    if (!IsUsableOffsetKey(key) || !TryParseHex(hex, out var rva) || rva == 0) continue;
                    var clean = CleanFlagName(key);
                    tempMap[clean] = rva;
                    tempMap[key] = rva;
                }
                if (tempMap.Count < 100) return false;

                lock (_singleWriteGate)
                {
                    _rvaOffsets.Clear();
                    foreach (var (k, v) in tempMap) _rvaOffsets[k] = v;
                    _offsetsVersion = version;
                    _offsetsExeHash = hash;
                    ApplyMapMetadataFromCache(node);
                }
                _log.Info($"Memória: {_rvaOffsets.Count} RVAs carregados do cache por fingerprint do executável ({hash[..12]}…, {version ?? "sem rótulo de versão"}).");
                return true;
            }
        }
        catch (Exception ex)
        {
            _log.Warning($"Memória: cache de fingerprints ilegível ({ex.Message}).");
        }
        return false;
    }

    private static ulong ResolveRobloxBase(int pid, IntPtr hProcess)
    {
        if (hProcess != IntPtr.Zero)
        {
            try
            {
                var status = NtQueryInformationProcess(
                    hProcess, 0, out var pbi, Marshal.SizeOf<PROCESS_BASIC_INFORMATION>(), out _
                );
                if (status == 0 && pbi.PebBaseAddress != IntPtr.Zero)
                {
                    var basePtrAddr = (IntPtr)(pbi.PebBaseAddress.ToInt64() + 0x10);
                    var buf = new byte[8];
                    var readStatus = NtReadVirtualMemory(hProcess, basePtrAddr, buf, (IntPtr)8, out var bytesRead);
                    if (readStatus == 0 && bytesRead.ToInt64() == 8)
                    {
                        var pebBase = BitConverter.ToUInt64(buf, 0);
                        if (pebBase > 0x10000) return pebBase;
                    }
                }
            }
            catch { }
        }

        try
        {
            var snap = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, (uint)pid);
            if (snap != IntPtr.Zero && snap != (IntPtr)(-1))
            {
                try
                {
                    var me = new MODULEENTRY32 { dwSize = (uint)Marshal.SizeOf<MODULEENTRY32>() };
                    if (Module32First(snap, ref me))
                    {
                        do
                        {
                            if (me.szModule.Equals("RobloxPlayerBeta.exe", StringComparison.OrdinalIgnoreCase) ||
                                me.szModule.Equals("RobloxPlayer.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                return (ulong)me.modBaseAddr.ToInt64();
                            }
                        } while (Module32Next(snap, ref me));
                    }
                }
                finally
                {
                    CloseHandle(snap);
                }
            }
        }
        catch { }

        try
        {
            using var proc = Process.GetProcessById(pid);
            var modBase = proc.MainModule?.BaseAddress.ToInt64() ?? 0;
            if (modBase > 0) return (ulong)modBase;
        }
        catch { }

        return 0;
    }

    #region Offset Loading & Caching
    private string CacheFilePath => AppPaths.OffsetsCacheFile;

    public bool TryLoadFromCacheForVersion(string targetVersion)
    {
        if (string.IsNullOrWhiteSpace(targetVersion) || !File.Exists(CacheFilePath)) return false;
        try
        {
            var jsonText = File.ReadAllText(CacheFilePath);
            using var doc = JsonDocument.Parse(jsonText);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;

            JsonElement targetElement = default;
            string? foundVersion = null;

            if (root.TryGetProperty("version", out var versionProp) &&
                VersionKeyMatches(versionProp.GetString(), targetVersion))
            {
                foundVersion = versionProp.GetString() ?? targetVersion;
                if (root.TryGetProperty("flags", out var flagsProp)) targetElement = flagsProp;
                else if (root.TryGetProperty("offsets", out var offsetsProp)) targetElement = offsetsProp;
            }

            if (targetElement.ValueKind != JsonValueKind.Object &&
                root.TryGetProperty("versions", out var versionsProp) &&
                versionsProp.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in versionsProp.EnumerateObject())
                {
                    if (VersionKeyMatches(p.Name, targetVersion) && p.Value.ValueKind == JsonValueKind.Object)
                    {
                        foundVersion = p.Name;
                        if (p.Value.TryGetProperty("offsets", out var verOffsets)) targetElement = verOffsets;
                        else targetElement = p.Value;
                        break;
                    }
                }
            }

            if (targetElement.ValueKind == JsonValueKind.Object)
            {
                var tempMap = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
                foreach (var prop in targetElement.EnumerateObject())
                {
                    var key = prop.Name;
                    ulong rva = 0;
                    if (prop.Value.ValueKind == JsonValueKind.String)
                    {
                        var s = prop.Value.GetString()?.TrimStart('0', 'x', 'X') ?? "";
                        ulong.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out rva);
                    }
                    else if (prop.Value.ValueKind == JsonValueKind.Number)
                    {
                        prop.Value.TryGetUInt64(out rva);
                    }

                    if (rva > 0 && IsUsableOffsetKey(key))
                    {
                        var clean = CleanFlagName(key);
                        tempMap[clean] = rva;
                        tempMap[key] = rva;
                    }
                }

                if (tempMap.Count > 100)
                {
                    lock (_singleWriteGate)
                    {
                        _rvaOffsets.Clear();
                        foreach (var (k, v) in tempMap) _rvaOffsets[k] = v;
                        _offsetsVersion = foundVersion ?? targetVersion;
                        _offsetsExeHash = null;
                        ApplyMapMetadataFromCache(root);
                    }
                    return true;
                }
            }
        }
        catch { }
        return false;
    }

    public bool HasOffsetsForVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return false;
        if (VersionKeyMatches(_offsetsVersion, version) && _rvaOffsets.Count > 100) return true;
        if (!File.Exists(CacheFilePath)) return false;
        try
        {
            var jsonText = File.ReadAllText(CacheFilePath);
            using var doc = JsonDocument.Parse(jsonText);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;

            if (root.TryGetProperty("version", out var vProp) && VersionKeyMatches(vProp.GetString(), version))
                return true;

            if (root.TryGetProperty("versions", out var versionsProp) && versionsProp.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in versionsProp.EnumerateObject())
                {
                    if (VersionKeyMatches(p.Name, version)) return true;
                }
            }
        }
        catch { }
        return false;
    }

    public bool EnsureOffsetsForRunningVersion(int pid, ulong baseAddr, IntPtr hProcess)
    {
        var runningVersion = _runningRobloxVersion;

        if (!IsVersionCompatible && _runningExeHash is not null && _offsetsExeHash != _runningExeHash &&
            TryLoadExeTable(_runningExeHash))
        {
            return true;
        }

        if (!string.IsNullOrEmpty(runningVersion))
        {
            if (VersionKeyMatches(runningVersion, _offsetsVersion) && _rvaOffsets.Count > 100)
            {
                return true;
            }

            // Tier 1: Cache local em disco (0ms)
            if (TryLoadFromCacheForVersion(runningVersion))
            {
                _log.Info($"Memória: {_rvaOffsets.Count} RVAs carregados do cache local para {_offsetsVersion} (0ms).");
                return true;
            }

            // Tier 2: Nuvem assíncrona — evita bloquear por muito tempo se o endpoint estiver lento,
            // mas reaproveita uma busca já em andamento (ex: iniciada no startup).
            try
            {
                var cloudTask = LoadOffsetsAsync(runningVersion);
                if (cloudTask.IsCompletedSuccessfully && cloudTask.Result)
                {
                    _log.Info($"Memória: {_rvaOffsets.Count} RVAs obtidos da nuvem para {_offsetsVersion}.");
                    return true;
                }
                if (cloudTask.Wait(TimeSpan.FromMilliseconds(1200)) && cloudTask.Result)
                {
                    _log.Info($"Memória: {_rvaOffsets.Count} RVAs obtidos da nuvem para {_offsetsVersion}.");
                    return true;
                }
            }
            catch { }
        }
        else if (IsVersionCompatible)
        {
            // Unlabeled table from a live scan: no build to compare against.
            return true;
        }

        // Tier 3: Scanner AOB autônomo local na RAM de RobloxPlayerBeta.exe (limitado a 1 tentativa automática por PID)
        bool shouldAttemptAob;
        lock (_singleWriteGate)
        {
            shouldAttemptAob = _autoAobAttemptedPids.Add(pid);
        }
        if (shouldAttemptAob && baseAddr != 0 && hProcess != IntPtr.Zero)
        {
            _log.Info($"Memória: {(string.IsNullOrEmpty(runningVersion) ? "Build não identificada" : $"Nova versão do Roblox detectada ({runningVersion})")}. Executando AOB Scanner local...");
            var accessor = new DelegateMemoryAccessor(baseAddr, (addr, size) => ReadMemoryInternal(hProcess, addr, size));
            var scanner = new AobScanService(_log);
            var scanResult = scanner.ScanFastFlags(accessor, runningVersion ?? string.Empty);

            if (scanResult.Success && scanResult.Offsets.Count > 100)
            {
                lock (_singleWriteGate)
                {
                    if (!VersionKeyMatches(_offsetsVersion, runningVersion) || _rvaOffsets.Count < scanResult.Offsets.Count)
                    {
                        _rvaOffsets.Clear();
                    }
                    foreach (var (k, v) in scanResult.Offsets)
                    {
                        _rvaOffsets[k] = v;
                    }
                    // Offsets scanned from the process describe this build, but
                    // without a version key they must not claim one.
                    _offsetsVersion = string.IsNullOrEmpty(runningVersion) ? null : runningVersion;
                    _fflagListRva = scanResult.FFlagListRva;
                    _flagToValueOffset = scanResult.FlagToValueOffset;
                    SaveOffsetsToCache();
                }
                _log.Info($"Memória: AOB Scanner leu {scanResult.Offsets.Count} flags da memória (tabela final com {_rvaOffsets.Count} RVAs) para {_offsetsVersion ?? runningVersion ?? "build em execução"} em {scanResult.ElapsedMilliseconds:F1}ms.");
                NotifyLiveNames(scanResult.Offsets.Keys.Select(CleanFlagName).Distinct(StringComparer.OrdinalIgnoreCase));

                if (!string.IsNullOrEmpty(runningVersion))
                {
                    Task.Run(() => LoadOffsetsAsync(runningVersion));
                }
                return true;
            }
        }

        // Tier 4: Background fetch contínuo (só com build identificada para validar o dump)
        if (!string.IsNullOrEmpty(runningVersion))
        {
            Task.Run(() => LoadOffsetsAsync(runningVersion));
        }
        return false;
    }

    public async Task<(bool Success, int OffsetsFound, string Message)> ForceAobScanAsync(int pid = 0)
    {
        return await Task.Run(() =>
        {
            if (pid <= 0)
            {
                var pids = Process.GetProcessesByName("RobloxPlayerBeta")
                    .Concat(Process.GetProcessesByName("RobloxPlayer"))
                    .Select(p => p.Id)
                    .ToList();
                if (pids.Count == 0)
                {
                    return (false, 0, "Roblox não está em execução. As flags estão gravadas no ClientAppSettings.json e serão aplicadas na inicialização.");
                }
                pid = pids[0];
            }

            using var scope = new StealthHandleScope(pid);
            if (scope.Handle == IntPtr.Zero)
            {
                return (false, 0, $"Não foi possível abrir o processo do Roblox (PID {pid}).");
            }

            var baseAddr = ResolveRobloxBase(pid, scope.Handle);
            if (baseAddr == 0)
            {
                return (false, 0, "Não foi possível resolver o endereço base de RobloxPlayerBeta.exe.");
            }

            var version = ResolveRobloxVersion(pid) ?? _runningRobloxVersion ?? "desconhecida";
            _log.Info($"AOB Scanner Manual acionado para PID {pid} (Versão: {version}). Iniciando varredura profunda...");

            var accessor = new DelegateMemoryAccessor(baseAddr, (addr, size) => ReadMemoryInternal(scope.Handle, addr, size));
            var scanner = new AobScanService(_log);
            var scanResult = scanner.ScanFastFlags(accessor, version);

            if (scanResult.Success && scanResult.Offsets.Count > 100)
            {
                // A structural mismatch resolves plausible names but wrong
                // addresses; refuse the scan instead of poisoning the table.
                if (VersionKeyMatches(_offsetsVersion, version) && _rvaOffsets.Count > 100)
                {
                    var shared = 0;
                    var agree = 0;
                    foreach (var (name, rva) in scanResult.Offsets)
                    {
                        if (_rvaOffsets.TryGetValue(CleanFlagName(name), out var known))
                        {
                            shared++;
                            if (known == rva) agree++;
                        }
                    }
                    if (shared >= 50 && agree == 0)
                    {
                        _log.Warning($"[AOB Scanner] Varredura descartada: {shared} RVAs em comum não coincidem com a tabela carregada.");
                        return (false, 0, "A varredura não confere com a tabela desta build; nenhuma RVA foi alterada.");
                    }
                }

                lock (_singleWriteGate)
                {
                    if (!VersionKeyMatches(_offsetsVersion, version) || _rvaOffsets.Count < scanResult.Offsets.Count)
                    {
                        _rvaOffsets.Clear();
                    }
                    foreach (var (k, v) in scanResult.Offsets)
                    {
                        _rvaOffsets[k] = v;
                    }
                    if (IsVersionKey(version))
                    {
                        _offsetsVersion = version;
                        _runningRobloxVersion = version;
                    }
                    else
                    {
                        // Live scan of an unidentified build: keep it unlabeled
                        // so the version guards allow injecting into it.
                        _offsetsVersion = null;
                    }
                    _fflagListRva = scanResult.FFlagListRva;
                    _flagToValueOffset = scanResult.FlagToValueOffset;
                    SaveOffsetsToCache();
                }

                _log.Info($"AOB Scanner Manual concluído: {scanResult.Offsets.Count} flags lidas da memória (tabela final com {_rvaOffsets.Count} RVAs) para {_offsetsVersion ?? version} em {scanResult.ElapsedMilliseconds:F1}ms.");
                NotifyLiveNames(scanResult.Offsets.Keys.Select(CleanFlagName).Distinct(StringComparer.OrdinalIgnoreCase));
                if (IsVersionKey(version))
                {
                    Task.Run(() => LoadOffsetsAsync(version));
                }
                return (true, scanResult.Offsets.Count, $"Varredura AOB concluída: {scanResult.Offsets.Count} flags lidas da memória; tabela com {_rvaOffsets.Count} RVAs para {version}.");
            }

            return (false, 0, $"Varredura AOB não localizou os marcadores da tabela de flags ({scanResult.ErrorMessage ?? "assinatura STL ausente"}). As flags permanecem ativas via ClientAppSettings.json.");
        });
    }

    private void LoadCachedOffsets()
    {
        // Runs on a worker thread now, so serialise with the other writers.
        lock (_singleWriteGate) LoadCachedOffsetsCore();
    }

    private void LoadCachedOffsetsCore()
    {
        try
        {
            // 1. Try local disk cache
            if (File.Exists(CacheFilePath))
            {
                var jsonText = File.ReadAllText(CacheFilePath);
                using var doc = JsonDocument.Parse(jsonText);
                var targetElement = doc.RootElement;

                string? cacheVersion = null;
                if (targetElement.ValueKind == JsonValueKind.Object && targetElement.TryGetProperty("version", out var versionProp) && versionProp.ValueKind == JsonValueKind.String)
                {
                    var rawVersion = versionProp.GetString();
                    if (IsVersionKey(rawVersion)) cacheVersion = rawVersion;
                }

                if (targetElement.ValueKind == JsonValueKind.Object && targetElement.TryGetProperty("flags", out var flagsProp))
                {
                    targetElement = flagsProp;
                }
                else if (targetElement.ValueKind == JsonValueKind.Object && targetElement.TryGetProperty("offsets", out var offsetsProp))
                {
                    targetElement = offsetsProp;
                }

                if (targetElement.ValueKind == JsonValueKind.Object)
                {
                    var tempMap = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
                    foreach (var prop in targetElement.EnumerateObject())
                    {
                        var key = prop.Name;
                        ulong rva = 0;
                        if (prop.Value.ValueKind == JsonValueKind.String)
                        {
                            var s = prop.Value.GetString()?.TrimStart('0', 'x', 'X') ?? "";
                            ulong.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out rva);
                        }
                        else if (prop.Value.ValueKind == JsonValueKind.Number)
                        {
                            prop.Value.TryGetUInt64(out rva);
                        }

                        if (rva > 0 && IsUsableOffsetKey(key))
                        {
                            var clean = CleanFlagName(key);
                            tempMap[clean] = rva;
                            tempMap[key] = rva;
                        }
                    }

                    if (tempMap.Count > 100)
                    {
                        if (cacheVersion is null)
                        {
                            _log.Warning("Memória: cache de offsets sem versão válida ignorado (tabela não confiável entre builds).");
                        }
                        else
                        {
                            // The cache is authoritative: keeping the embedded baseline
                            // alongside it would leave stale RVAs from an older build.
                            _rvaOffsets.Clear();
                            foreach (var (k, v) in tempMap) _rvaOffsets[k] = v;
                            _offsetsVersion = cacheVersion;
                            _offsetsExeHash = null;
                            ApplyMapMetadataFromCache(doc.RootElement);

                            _log.Info($"Memória: {_rvaOffsets.Count} RVAs carregados do cache local (Versão: {_offsetsVersion}).");
                            return;
                        }
                    }
                }
            }

            // 2. Embedded baseline (used only without a usable disk cache)
            using (var stream = typeof(MemoryService).Assembly.GetManifestResourceStream("Rikeoware.data.FFlags_baseline.hpp"))
            {
                if (stream is not null)
                {
                    using var reader = new StreamReader(stream);
                    var embeddedContent = reader.ReadToEnd();
                    ParseHpp(embeddedContent);
                    var ver = ExtractVersionFromHpp(embeddedContent);
                    if (!string.IsNullOrEmpty(ver)) _offsetsVersion = ver;

                    if (_rvaOffsets.Count > 100)
                    {
                        _log.Info($"Memória: {_rvaOffsets.Count} RVAs carregados da baseline embutida (Versão: {_offsetsVersion ?? "n/a"}).");
                        return;
                    }
                }
            }

            // 3. Try bundled baseline in application directory or src/data
            var candidatePaths = new[]
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "src", "data", "FFlags_baseline.hpp"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "FFlags_baseline.hpp"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "FFlags.hpp"),
                Path.Combine(Directory.GetCurrentDirectory(), "website", "data", "FFlags.hpp"),
                Path.Combine(Directory.GetCurrentDirectory(), "src", "data", "FFlags_baseline.hpp")
            };

            foreach (var path in candidatePaths)
            {
                if (File.Exists(path))
                {
                    var content = File.ReadAllText(path);
                    ParseHpp(content);
                    var ver = ExtractVersionFromHpp(content);
                    if (!string.IsNullOrEmpty(ver)) _offsetsVersion = ver;

                    if (_rvaOffsets.Count > 100)
                    {
                        _log.Info($"Memória: {_rvaOffsets.Count} RVAs carregados do baseline embutido (Versão: {_offsetsVersion ?? "n/a"}).");
                        return;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _log.Warning($"Não foi possível carregar cache de offsets: {ex.Message}");
        }
    }

    private DateTime _lastOffsetsSyncUtc = DateTime.MinValue;

    public Task<bool> LoadOffsetsAsync(string? targetVersion = null)
    {
        if (_rvaOffsets.Count > 1000 &&
            !string.IsNullOrWhiteSpace(_offsetsVersion) &&
            DateTime.UtcNow - _lastOffsetsSyncUtc < TimeSpan.FromMinutes(10) &&
            (string.IsNullOrWhiteSpace(targetVersion) || VersionKeyMatches(_offsetsVersion, targetVersion)))
        {
            return Task.FromResult(true);
        }

        lock (_offsetsFetchGate)
        {
            if (_inFlightOffsetsFetch is { IsCompleted: false } existing &&
                string.Equals(_inFlightOffsetsTarget, targetVersion, StringComparison.OrdinalIgnoreCase))
            {
                return existing;
            }

            _inFlightOffsetsTarget = targetVersion;
            _inFlightOffsetsFetch = FetchOffsetsCoreAsync(targetVersion);
            return _inFlightOffsetsFetch;
        }
    }

    private async Task<bool> FetchOffsetsCoreAsync(string? targetVersion)
    {
        foreach (var url in BuildOffsetUrls(targetVersion))
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                var body = await _http.GetStringAsync(url, cts.Token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(body) || body.Length < 1000 ||
                    body.Contains("<!doctype html>", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var (tempMap, ver) = ParseOffsetsContent(body);
                if (tempMap.Count < 1000) continue;

                if (!string.IsNullOrEmpty(targetVersion))
                {
                    // Undeclared dumps are rejected: applying another build's
                    // RVAs would write into the wrong addresses.
                    if (string.IsNullOrEmpty(ver) || !VersionKeyMatches(ver, targetVersion)) continue;
                }
                else if (!string.IsNullOrEmpty(ver) && !string.IsNullOrEmpty(_runningRobloxVersion) &&
                         !VersionKeyMatches(ver, _runningRobloxVersion))
                {
                    _log.Info($"Memória: dump {ver} ignorado — a sessão em execução usa {_runningRobloxVersion}.");
                    continue;
                }

                lock (_singleWriteGate)
                {
                    _rvaOffsets.Clear();
                    foreach (var (key, rva) in tempMap) _rvaOffsets[key] = rva;
                    _offsetsVersion = !string.IsNullOrEmpty(ver) ? ver : targetVersion;
                    _offsetsExeHash = null;
                    _lastOffsetsSyncUtc = DateTime.UtcNow;
                    SaveOffsetsToCache();
                }

                _log.Info($"Memória: {_rvaOffsets.Count} offsets RVA sincronizados de {new Uri(url).Host} (Versão: {_offsetsVersion ?? "n/a"}).");
                return true;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or IOException)
            {
            }
        }
        return false;
    }

    private static IEnumerable<string> BuildOffsetUrls(string? targetVersion)
    {
        // Prioriza o mirror ativo getvexor.fyi (fflags.hpp / fflags.json),
        // mantendo a API noozy.app e o mirror GitHub como fallbacks.
        yield return "https://getvexor.fyi/fflags.hpp";
        yield return "https://getvexor.fyi/fflags.json";
        yield return "https://noozy.app/api/offsets/hpp";
        yield return "https://noozy.app/api/offsets/FFlags.hpp";
        yield return "https://raw.githubusercontent.com/4anti/Roblox-Fastflag-Manager/main/data/FFlags.hpp";
    }

    private static (Dictionary<string, ulong> Offsets, string? Version) ParseOffsetsContent(string body)
    {
        var tempMap = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
        string? version = null;

        if (body.TrimStart().StartsWith("{"))
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                if ((root.TryGetProperty("version", out var vProp) || root.TryGetProperty("Roblox Version", out vProp)) && vProp.ValueKind == JsonValueKind.String)
                {
                    var rawVersion = vProp.GetString();
                    if (IsVersionKey(rawVersion)) version = rawVersion;
                }

                JsonElement targetElement = root;
                if (root.TryGetProperty("FFlagOffsets", out var vOff) && vOff.ValueKind == JsonValueKind.Object) targetElement = vOff;
                else if (root.TryGetProperty("offsets", out var oProp) && oProp.ValueKind == JsonValueKind.Object) targetElement = oProp;
                else if (root.TryGetProperty("flags", out var fProp) && fProp.ValueKind == JsonValueKind.Object) targetElement = fProp;

                if (targetElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in targetElement.EnumerateObject())
                    {
                        var key = prop.Name;
                        ulong rva = 0;
                        if (prop.Value.ValueKind == JsonValueKind.String)
                        {
                            var s = prop.Value.GetString()?.TrimStart('0', 'x', 'X') ?? "";
                            ulong.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out rva);
                        }
                        else if (prop.Value.ValueKind == JsonValueKind.Number)
                        {
                            prop.Value.TryGetUInt64(out rva);
                        }

                        if (rva > 0 && IsUsableOffsetKey(key))
                        {
                            var clean = CleanFlagName(key);
                            tempMap[clean] = rva;
                            tempMap[key] = rva;
                        }
                    }
                }
            }
            catch { }
        }

        if (tempMap.Count < 100)
        {
            version = ExtractVersionFromHpp(body);
            var regex = new Regex(@"(?:inline\s+constexpr\s+)?uintptr_t\s+([A-Za-z0-9_]+)\s*=\s*0x([0-9a-fA-F]+)", RegexOptions.Compiled);
            foreach (Match match in regex.Matches(body))
            {
                var name = match.Groups[1].Value;
                var rvaHex = match.Groups[2].Value;
                if (ulong.TryParse(rvaHex, System.Globalization.NumberStyles.HexNumber, null, out var rva) && IsUsableOffsetKey(name))
                {
                    var clean = CleanFlagName(name);
                    tempMap[clean] = rva;
                    tempMap[name] = rva;
                }
            }
        }

        return (tempMap, version);
    }

    private void SaveOffsetsToCache()
    {
        try
        {
            // Persisted tables must be labeled by version or by executable
            // fingerprint: an unlabeled AOB scan belongs to one live process.
            var exeHash = _attachedPid != 0 ? EnsureRunningExeHash(_attachedPid) : null;
            if (!IsVersionKey(_offsetsVersion) && exeHash is null) return;

            var offsetMap = new Dictionary<string, string>();
            foreach (var (k, v) in _rvaOffsets)
            {
                if (!IsUsableOffsetKey(k)) continue;
                offsetMap[k] = v.ToString("X");
            }

            var existingVersions = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var existingExeBuilds = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(CacheFilePath))
            {
                try
                {
                    var oldJson = File.ReadAllText(CacheFilePath);
                    using var oldDoc = JsonDocument.Parse(oldJson);
                    if (oldDoc.RootElement.TryGetProperty("versions", out var verProp) && verProp.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var p in verProp.EnumerateObject())
                        {
                            if (!IsVersionKey(p.Name)) continue;
                            existingVersions[p.Name] = JsonSerializer.Deserialize<Dictionary<string, string>>(p.Value.GetRawText()) ?? new();
                        }
                    }
                    if (oldDoc.RootElement.TryGetProperty("exe_builds", out var exeProp) && exeProp.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var p in exeProp.EnumerateObject())
                        {
                            var entry = JsonSerializer.Deserialize<Dictionary<string, object?>>(p.Value.GetRawText());
                            if (entry is not null) existingExeBuilds[p.Name] = entry;
                        }
                    }
                }
                catch { }
            }

            if (IsVersionKey(_offsetsVersion))
            {
                existingVersions[_offsetsVersion!] = offsetMap;
            }

            if (exeHash is not null)
            {
                _offsetsExeHash = exeHash;
                var entry = new Dictionary<string, object?>
                {
                    ["version"] = IsVersionKey(_offsetsVersion) ? _offsetsVersion : string.Empty
                };
                // Known builds keep their table under "versions"; only
                // unrecognized builds carry a private copy here.
                if (!IsVersionKey(_offsetsVersion)) entry["offsets"] = offsetMap;
                if (_flagToValueOffset > 0) entry["to_value"] = _flagToValueOffset.ToString("X");
                if (_fflagListRva > 0) entry["fflaglist_rva"] = _fflagListRva.ToString("X");
                existingExeBuilds[exeHash] = entry;
            }

            var export = new Dictionary<string, object>
            {
                ["version"] = IsVersionKey(_offsetsVersion) ? _offsetsVersion! : "",
                ["offsets"] = offsetMap,
                ["versions"] = existingVersions
            };
            if (existingExeBuilds.Count > 0) export["exe_builds"] = existingExeBuilds;
            if (_fflagListRva > 0) export["fflaglist_rva"] = _fflagListRva.ToString("X");
            if (_flagToValueOffset > 0) export["to_value"] = _flagToValueOffset.ToString("X");

            File.WriteAllText(CacheFilePath, JsonSerializer.Serialize(export, new JsonSerializerOptions { WriteIndented = false }));
        }
        catch { }
    }

    private void ParseHpp(string body)
    {
        var regex = new Regex(@"(?:inline\s+constexpr\s+)?uintptr_t\s+([A-Za-z0-9_]+)\s*=\s*0x([0-9a-fA-F]+)", RegexOptions.Compiled);
        foreach (Match match in regex.Matches(body))
        {
            var name = match.Groups[1].Value;
            var rvaHex = match.Groups[2].Value;
            if (ulong.TryParse(rvaHex, System.Globalization.NumberStyles.HexNumber, null, out var rva) && IsUsableOffsetKey(name))
            {
                var clean = CleanFlagName(name);
                _rvaOffsets[clean] = rva;
                _rvaOffsets[name] = rva;
            }
        }
    }

    private static readonly HashSet<string> PseudoOffsetKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Pointer", "ToFlag", "ToValue", "List", "FFlagList", "ValueGetSet", "FlagToValue", "ClientVersion"
    };

    private static bool IsUsableOffsetKey(string key) =>
        !string.IsNullOrWhiteSpace(key) && !PseudoOffsetKeys.Contains(key);

    private static bool TryParseHex(string? text, out ulong value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        return ulong.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out value);
    }

    private void ApplyMapMetadataFromCache(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return;
        if (root.TryGetProperty("fflaglist_rva", out var rvaProp) && rvaProp.ValueKind == JsonValueKind.String &&
            TryParseHex(rvaProp.GetString(), out var rva) && rva > 0)
        {
            _fflagListRva = rva;
        }
        if (root.TryGetProperty("to_value", out var toProp) && toProp.ValueKind == JsonValueKind.String &&
            TryParseHex(toProp.GetString(), out var toValue) && toValue > 0)
        {
            _flagToValueOffset = toValue;
        }
    }

    private static bool IsVersionKey(string? value) =>
        value is not null && Regex.IsMatch(value, @"^version-[0-9a-fA-F]{16}$");

    internal static string? ExtractVersionFromHpp(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;

        var mClient = Regex.Match(body, @"ClientVersion\s*=\s*""(version-[0-9a-fA-F]{16})""");
        if (mClient.Success) return mClient.Groups[1].Value.ToLowerInvariant();

        var mComment = Regex.Match(body, @"Roblox\s+Version\s*:\s*(version-[0-9a-fA-F]{16})");
        if (mComment.Success) return mComment.Groups[1].Value.ToLowerInvariant();

        var mGuid = Regex.Match(body, @"\b(version-[0-9a-fA-F]{16})\b");
        return mGuid.Success ? mGuid.Groups[1].Value.ToLowerInvariant() : null;
    }

    public static string CleanFlagName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;
        string[] prefixes = ["DFInt", "DFLog", "DFString", "DFFlag", "FInt", "FLog", "FString", "FFlag", "SFFlag", "SFInt", "SFString", "DFFloat", "FFloat"];
        foreach (var p in prefixes)
        {
            if (name.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                return name[p.Length..];
        }
        return name;
    }

    public static bool IsDynamicFlag(string flagName)
    {
        if (string.IsNullOrWhiteSpace(flagName)) return false;
        return flagName.StartsWith("DFFlag", StringComparison.OrdinalIgnoreCase) ||
               flagName.StartsWith("DFInt", StringComparison.OrdinalIgnoreCase) ||
               flagName.StartsWith("DFString", StringComparison.OrdinalIgnoreCase) ||
               flagName.StartsWith("DFFloat", StringComparison.OrdinalIgnoreCase) ||
               flagName.StartsWith("DFLog", StringComparison.OrdinalIgnoreCase) ||
               flagName.StartsWith("SFFlag", StringComparison.OrdinalIgnoreCase) ||
               flagName.StartsWith("SFInt", StringComparison.OrdinalIgnoreCase) ||
               flagName.StartsWith("SFString", StringComparison.OrdinalIgnoreCase);
    }

    private static readonly HashSet<string> MemoryInjectionBlocklist = new(StringComparer.OrdinalIgnoreCase)
    {
        "FFlagRenderDebugCheckThreading2",
        "FFlagDebugCheckRenderThreading",
        "RenderDebugCheckThreading2",
        "DebugCheckRenderThreading"
    };

    public static bool IsSafeForMemoryInjection(string flagName)
    {
        if (string.IsNullOrWhiteSpace(flagName)) return false;
        var clean = CleanFlagName(flagName);
        if (MemoryInjectionBlocklist.Contains(flagName) || MemoryInjectionBlocklist.Contains(clean)) return false;
        if (clean.StartsWith("DebugCheck", StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }
    #endregion

    #region Memory Read / Write & Small String Optimization (SSO)
    public static byte[]? BuildSsoStringBuffer(string value)
    {
        if (value == null) return null;
        var strBytes = System.Text.Encoding.UTF8.GetBytes(value);
        if (strBytes.Length > 15)
        {
            // std::string with length > 15 uses remote heap pointer; skip live RAM patch to avoid corruption.
            return null;
        }

        var buffer = new byte[32];
        Array.Copy(strBytes, 0, buffer, 0, strBytes.Length);
        buffer[strBytes.Length] = 0; // null terminator

        // _Mysize at offset 16 (0x10)
        var sizeBytes = BitConverter.GetBytes((ulong)strBytes.Length);
        Array.Copy(sizeBytes, 0, buffer, 16, 8);

        // _Myres at offset 24 (0x18) = 15 (SSO capacity)
        var resBytes = BitConverter.GetBytes(15UL);
        Array.Copy(resBytes, 0, buffer, 24, 8);

        return buffer;
    }

    /// <summary>
    /// Builds the 32-byte MSVC non-SSO string descriptor for strings longer than 15 bytes.
    /// Offset 0..7: 64-bit remote pointer to the allocated heap buffer.
    /// Offset 8..15: 0 (unused padding in union).
    /// Offset 16..23: uint64_t _Mysize (string length in bytes, excluding null terminator).
    /// Offset 24..31: uint64_t _Myres (capacity, >= 16).
    /// </summary>
    public static byte[] BuildRemoteStringDescriptor(ulong remoteAddress, int stringLength, ulong capacity = 0)
    {
        var buffer = new byte[32];
        var ptrBytes = BitConverter.GetBytes(remoteAddress);
        Array.Copy(ptrBytes, 0, buffer, 0, 8);

        var sizeBytes = BitConverter.GetBytes((ulong)stringLength);
        Array.Copy(sizeBytes, 0, buffer, 16, 8);

        var effectiveCap = capacity > (ulong)stringLength ? capacity : (ulong)stringLength;
        if (effectiveCap < 16) effectiveCap = 16;
        var capBytes = BitConverter.GetBytes(effectiveCap);
        Array.Copy(capBytes, 0, buffer, 24, 8);

        return buffer;
    }

    /// <summary>
    /// Allocates remote heap memory in the target Roblox process for a string value > 15 characters,
    /// writes the UTF-8 bytes and null terminator, and tracks the allocation for cleanup.
    /// </summary>
    public IntPtr AllocateRemoteString(IntPtr hProcess, string flagName, string value, out int allocatedCapacity)
    {
        allocatedCapacity = 0;
        if (hProcess == IntPtr.Zero || value == null) return IntPtr.Zero;

        var utf8Bytes = System.Text.Encoding.UTF8.GetBytes(value);
        var requiredSize = (utf8Bytes.Length + 1 + 15) & ~15; // 16-byte aligned allocation
        allocatedCapacity = requiredSize - 1;

        lock (_singleWriteGate)
        {
            var ctx = GetOrCreateContext(_attachedPid, _baseAddress, _runningRobloxVersion);
            IntPtr targetAddr;
            if (ctx.RemoteAllocations.TryGetValue(flagName, out var existing))
            {
                if (existing.Size >= requiredSize)
                {
                    targetAddr = existing.Address;
                    allocatedCapacity = existing.Size - 1;
                }
                else
                {
                    VirtualFreeEx(hProcess, existing.Address, IntPtr.Zero, 0x8000 /* MEM_RELEASE */);
                    targetAddr = VirtualAllocEx(hProcess, IntPtr.Zero, (IntPtr)requiredSize, 0x3000 /* MEM_COMMIT | MEM_RESERVE */, 0x04 /* PAGE_READWRITE */);
                    if (targetAddr != IntPtr.Zero)
                    {
                        ctx.RemoteAllocations[flagName] = (targetAddr, requiredSize);
                    }
                }
            }
            else
            {
                targetAddr = VirtualAllocEx(hProcess, IntPtr.Zero, (IntPtr)requiredSize, 0x3000 /* MEM_COMMIT | MEM_RESERVE */, 0x04 /* PAGE_READWRITE */);
                if (targetAddr != IntPtr.Zero)
                {
                    ctx.RemoteAllocations[flagName] = (targetAddr, requiredSize);
                }
            }

            if (targetAddr == IntPtr.Zero) return IntPtr.Zero;

            var data = new byte[utf8Bytes.Length + 1];
            Array.Copy(utf8Bytes, data, utf8Bytes.Length);
            data[utf8Bytes.Length] = 0;

            WriteProcessMemory(hProcess, targetAddr, data, (IntPtr)data.Length, out _);
            return targetAddr;
        }
    }

    public bool WriteMemory(ulong address, byte[] data, IntPtr hProcess = default)
    {
        if (hProcess != IntPtr.Zero)
            return WriteMemoryInternal(hProcess, address, data);

        if (_attachedPid == 0) return false;
        using var scope = new StealthHandleScope(_attachedPid);
        if (scope.Handle == IntPtr.Zero) return false;
        return WriteMemoryInternal(scope.Handle, address, data);
    }

    public byte[]? ReadMemory(ulong address, int size, IntPtr hProcess = default)
    {
        if (hProcess != IntPtr.Zero)
            return ReadMemoryInternal(hProcess, address, size);

        if (_attachedPid == 0) return null;
        using var scope = new StealthHandleScope(_attachedPid);
        if (scope.Handle == IntPtr.Zero) return null;
        return ReadMemoryInternal(scope.Handle, address, size);
    }

    public static int WriteMemoryBatchCoalesced(
        IntPtr hProcess,
        IReadOnlyList<(ulong Address, byte[] Data)> writes,
        ISet<ulong>? successfulAddresses = null)
    {
        if (hProcess == IntPtr.Zero || writes.Count == 0) return 0;

        var validWrites = writes.Where(w => w.Data is { Length: > 0 }).ToList();
        if (validWrites.Count == 0) return 0;

        var pageGroups = validWrites
            .GroupBy(w => w.Address & PageMask)
            .OrderBy(g => g.Key);

        int totalWritten = 0;

        foreach (var group in pageGroups)
        {
            var pageBase = group.Key;
            var items = group.ToList();

            var maxEnd = items.Max(x => x.Address + (ulong)x.Data.Length);
            var spanSize = (int)Math.Max(PageSize, ((maxEnd - pageBase + PageSize - 1) / PageSize) * PageSize);

            var pendingItems = new List<(ulong Address, byte[] Data)>();

            foreach (var (addr, data) in items)
            {
                bool directOk = false;
                if (DirectSyscallEngine.IsAvailable)
                {
                    directOk = DirectSyscallEngine.TrySyscallWrite(hProcess, addr, data);
                }
                if (!directOk)
                {
                    var status = NtWriteVirtualMemory(hProcess, (IntPtr)addr, data, (IntPtr)data.Length, out var written);
                    directOk = (status == 0 && written.ToInt64() == data.Length);
                }

                if (directOk)
                {
                    totalWritten++;
                    successfulAddresses?.Add(addr);
                }
                else
                {
                    pendingItems.Add((addr, data));
                }
            }

            if (pendingItems.Count == 0)
                continue;

            foreach (var newProt in new[] { PAGE_READWRITE })
            {
                uint oldProtect = 0;
                bool protectedOk = DirectSyscallEngine.TrySyscallProtect(hProcess, pageBase, spanSize, newProt, out oldProtect)
                    || VirtualProtectEx(hProcess, (IntPtr)pageBase, (IntPtr)spanSize, newProt, out oldProtect);

                if (protectedOk)
                {
                    var remainingPending = new List<(ulong Address, byte[] Data)>();
                    foreach (var (addr, data) in pendingItems)
                    {
                        bool ok = false;
                        if (DirectSyscallEngine.IsAvailable)
                            ok = DirectSyscallEngine.TrySyscallWrite(hProcess, addr, data);

                        if (!ok)
                        {
                            var status = NtWriteVirtualMemory(hProcess, (IntPtr)addr, data, (IntPtr)data.Length, out var w2);
                            ok = (status == 0 && w2.ToInt64() == data.Length);
                        }

                        if (!ok)
                        {
                            ok = WriteProcessMemory(hProcess, (IntPtr)addr, data, (IntPtr)data.Length, out var wpm) && wpm.ToInt64() == data.Length;
                        }

                        if (ok)
                        {
                            totalWritten++;
                            successfulAddresses?.Add(addr);
                        }
                        else
                        {
                            remainingPending.Add((addr, data));
                        }
                    }

                    if (!DirectSyscallEngine.TrySyscallProtect(hProcess, pageBase, spanSize, oldProtect, out _))
                    {
                        VirtualProtectEx(hProcess, (IntPtr)pageBase, (IntPtr)spanSize, oldProtect, out _);
                    }

                    pendingItems = remainingPending;
                    if (pendingItems.Count == 0) break;
                }
            }

            foreach (var (addr, data) in pendingItems)
            {
                if (WriteProcessMemory(hProcess, (IntPtr)addr, data, (IntPtr)data.Length, out var finalWpm) && finalWpm.ToInt64() == data.Length)
                {
                    totalWritten++;
                    successfulAddresses?.Add(addr);
                }
            }
        }

        return totalWritten;
    }

    private static bool WriteMemoryInternal(IntPtr hProcess, ulong address, byte[] data)
    {
        return WriteMemoryBatchCoalesced(hProcess, [(address, data)]) > 0;
    }

    private static string DescribeRegion(IntPtr hProcess, ulong address)
    {
        if (VirtualQueryEx(hProcess, (IntPtr)address, out var info, (IntPtr)Marshal.SizeOf<MEMORY_BASIC_INFORMATION>()) == IntPtr.Zero)
        {
            return $"addr=0x{address:X} region=unknown";
        }
        return $"addr=0x{address:X} base=0x{info.BaseAddress.ToInt64():X} size=0x{info.RegionSize.ToInt64():X} state=0x{info.State:X} protect=0x{info.Protect:X}";
    }

    private static byte[]? ReadMemoryInternal(IntPtr hProcess, ulong address, int size)
    {
        if (hProcess == IntPtr.Zero || size <= 0) return null;
        var buf = new byte[size];

        // Layer 1: Direct / Indirect Syscalls
        if (DirectSyscallEngine.IsAvailable && DirectSyscallEngine.TrySyscallRead(hProcess, address, buf, size))
            return buf;

        // Layer 2: Standard P/Invoke NtReadVirtualMemory
        var status = NtReadVirtualMemory(hProcess, (IntPtr)address, buf, (IntPtr)size, out var bytesRead);
        if (status == 0 && bytesRead.ToInt64() == size) return buf;

        // Layer 3: ReadProcessMemory fallback
        if (ReadProcessMemory(hProcess, (IntPtr)address, buf, (IntPtr)size, out var rpmRead) && rpmRead.ToInt64() == size)
            return buf;

        return null;
    }

    public static string ResolveFlagType(string name, string? type)
    {
        var resolvedType = type?.ToLowerInvariant() ?? "string";
        if (resolvedType is "string" or "unknown" or "")
        {
            if (name.StartsWith("FFlag", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("DFFlag", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("SFFlag", StringComparison.OrdinalIgnoreCase))
            {
                resolvedType = "bool";
            }
            else if (name.StartsWith("FInt", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("DFInt", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("SFInt", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("FLog", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("DFLog", StringComparison.OrdinalIgnoreCase))
            {
                resolvedType = "int";
            }
            else if (name.StartsWith("FFloat", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("DFFloat", StringComparison.OrdinalIgnoreCase))
            {
                resolvedType = "float";
            }
            else if (name.StartsWith("FString", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("DFString", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("SFString", StringComparison.OrdinalIgnoreCase))
            {
                resolvedType = "string";
            }
        }
        return resolvedType;
    }

    public static byte[]? EncodeFlagValue(string name, string type, string value)
    {
        var resolvedType = ResolveFlagType(name, type);
        return resolvedType switch
        {
            "bool" => [(value.Equals("true", StringComparison.OrdinalIgnoreCase) || value == "1" || (bool.TryParse(value, out var b) && b)) ? (byte)1 : (byte)0],
            "int" => TryEncodeInt(value),
            "float" => float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? BitConverter.GetBytes(f) : null,
            "string" => BuildSsoStringBuffer(value),
            _ => null
        };
    }

    private static byte[]? TryEncodeInt(string value)
    {
        if (int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var i))
        {
            return BitConverter.GetBytes(i);
        }
        if (double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)
            && d >= int.MinValue && d <= int.MaxValue)
        {
            return BitConverter.GetBytes((int)d);
        }
        return null;
    }

    public byte[]? EncodeFlagValue(string name, string type, string value, IntPtr hProcess, bool allowRemoteStrings = true)
    {
        var resolvedType = ResolveFlagType(name, type);
        if (resolvedType == "string")
        {
            if (value == null) return null;
            var utf8Bytes = System.Text.Encoding.UTF8.GetBytes(value);
            if (utf8Bytes.Length <= 15)
            {
                return BuildSsoStringBuffer(value);
            }

            if (allowRemoteStrings && hProcess != IntPtr.Zero)
            {
                var remoteAddr = AllocateRemoteString(hProcess, name, value, out var capacity);
                if (remoteAddr != IntPtr.Zero)
                {
                    return BuildRemoteStringDescriptor((ulong)remoteAddr, utf8Bytes.Length, (ulong)capacity);
                }
            }
            return null;
        }

        return EncodeFlagValue(name, type, value);
    }

    public bool WriteFlag(string name, string type, string value, ulong absAddr, IntPtr hProcess = default, bool allowRemoteStrings = true)
    {
        if (hProcess != IntPtr.Zero)
        {
            var bytes = EncodeFlagValue(name, type, value, hProcess, allowRemoteStrings);
            if (bytes is null) return false;
            return WriteMemoryInternal(hProcess, absAddr, bytes);
        }

        if (_attachedPid == 0) return false;
        using var scope = new StealthHandleScope(_attachedPid);
        if (scope.Handle == IntPtr.Zero) return false;

        var data = EncodeFlagValue(name, type, value, scope.Handle, allowRemoteStrings);
        if (data is null) return false;
        return WriteMemoryInternal(scope.Handle, absAddr, data);
    }

    public (int Written, int Skipped, int Locked) ApplyLiveFlags(IEnumerable<FastFlag> flags, bool dflockEnabled, bool allowRemoteStrings = true, bool dynamicOnly = true)
    {
        if (_attachedPid == 0 || _baseAddress == 0) return (0, 0, 0);

        using var scope = new StealthHandleScope(_attachedPid);
        if (scope.Handle == IntPtr.Zero) return (0, 0, 0);

        if (!IsVersionCompatible)
        {
            EnsureOffsetsForRunningVersion(_attachedPid, _baseAddress, scope.Handle);
        }

        if (!IsVersionCompatible)
        {
            _log.Warning($"Injecao Memoria bloqueada por seguranca: Versao do Roblox em execucao ({_runningRobloxVersion ?? "desconhecida"}) nao coincide com a versao dos offsets ({_offsetsVersion ?? "desconhecida"}). As flags permanecem ativas via ClientAppSettings.json.");
            return (0, flags.Count(f => f.Enabled), 0);
        }

        var skipped = 0;
        var writes = new List<(ulong Address, byte[] Data)>();
        var lockTargets = new List<ulong>();

        foreach (var flag in flags)
        {
            if (!flag.Enabled) continue;
            if (string.IsNullOrWhiteSpace(flag.Name) || (dynamicOnly && (!IsSafeForMemoryInjection(flag.Name) || !IsDynamicFlag(flag.Name))))
            {
                skipped++;
                continue;
            }
            var clean = CleanFlagName(flag.Name);

            if (_rvaOffsets.TryGetValue(clean, out var rva) || _rvaOffsets.TryGetValue(flag.Name, out rva))
            {
                var absAddr = _baseAddress + rva;
                var bytes = EncodeFlagValue(flag.Name, flag.Type, flag.Value, scope.Handle, allowRemoteStrings);
                if (bytes is not null)
                {
                    writes.Add((absAddr, bytes));
                    // Apenas Dynamic FastFlags possuem descritores dinâmicos de sincronização no Heap.
                    // Flags estáticas (FFlag/FInt) são de boot e não devem poluir a busca do DF-Lock.
                    if (IsDynamicFlag(flag.Name))
                    {
                        lockTargets.Add(absAddr);
                    }
                }
                else
                {
                    skipped++;
                }
            }
            else
            {
                skipped++;
            }
        }

        var written = WriteMemoryBatchCoalesced(scope.Handle, writes);

        if (writes.Count > 0)
        {
            var mismatched = new List<(ulong Address, byte[] Data)>();
            foreach (var (address, data) in writes)
            {
                var back = ReadMemoryInternal(scope.Handle, address, data.Length);
                if (back is null || !data.AsSpan().SequenceEqual(back))
                {
                    mismatched.Add((address, data));
                }
            }

            if (mismatched.Count > 0)
            {
                var retried = WriteMemoryBatchCoalesced(scope.Handle, mismatched);
                var persistent = 0;
                foreach (var (address, data) in mismatched)
                {
                    var back = ReadMemoryInternal(scope.Handle, address, data.Length);
                    if (back is null || !data.AsSpan().SequenceEqual(back))
                    {
                        persistent++;
                        _log.Warning($"[RAM] Escrita não confirmada em {DescribeRegion(scope.Handle, address)}.");
                    }
                }
                written = Math.Max(0, written - persistent);
                _log.Warning($"[RAM] {mismatched.Count} escrita(s) divergentes; {retried} reescritas; {persistent} persistentes.");
            }
        }

        // Atualiza o mapa de flags ativamente injetadas para reversão diferencial precisa
        var ctx = GetContext(_attachedPid);
        if (ctx != null)
        {
            foreach (var flag in flags.Where(f => f.Enabled && IsSafeForMemoryInjection(f.Name)))
            {
                var clean = CleanFlagName(flag.Name);
                if (_rvaOffsets.ContainsKey(clean) || _rvaOffsets.ContainsKey(flag.Name))
                {
                    ctx.InjectedFlags[flag.Name] = new FastFlag
                    {
                        Name = flag.Name,
                        Type = flag.Type,
                        Value = flag.Value,
                        Enabled = flag.Enabled
                    };
                }
            }
        }

        var locked = 0;
        if (dflockEnabled && lockTargets.Count > 0)
        {
            locked = LockDynamicFlagsInternal(scope.Handle, lockTargets);
        }

        return (written, skipped, locked);
    }

    /// <summary>
    /// Executa uma verificação não intrusiva de leitura (Read-Check-Write).
    /// Apenas reescreve flags cujos valores na RAM tenham sido alterados ou revertidos pela engine/CDN sync.
    /// Se todas as flags na RAM coincidirem com o valor desejado, 0 escritas são executadas, eliminando overhead e micro-stutters.
    /// </summary>
    public (int Rewritten, int ReLocked) VerifyAndReapplyModifiedFlags(IEnumerable<FastFlag> flags, bool dflockEnabled, bool allowRemoteStrings = true, bool dynamicOnly = true)
    {
        if (_attachedPid == 0 || _baseAddress == 0) return (0, 0);

        using var scope = new StealthHandleScope(_attachedPid);
        if (scope.Handle == IntPtr.Zero) return (0, 0);

        if (!IsVersionCompatible)
        {
            EnsureOffsetsForRunningVersion(_attachedPid, _baseAddress, scope.Handle);
        }

        if (!IsVersionCompatible) return (0, 0);

        var modifiedWrites = new List<(ulong Address, byte[] Data)>();
        var modifiedLockTargets = new List<ulong>();

        foreach (var flag in flags)
        {
            if (!flag.Enabled || string.IsNullOrWhiteSpace(flag.Name) || (dynamicOnly && (!IsSafeForMemoryInjection(flag.Name) || !IsDynamicFlag(flag.Name)))) continue;
            var clean = CleanFlagName(flag.Name);
            if (!_rvaOffsets.TryGetValue(clean, out var rva) && !_rvaOffsets.TryGetValue(flag.Name, out rva)) continue;

            var absAddr = _baseAddress + rva;
            var expectedBytes = EncodeFlagValue(flag.Name, flag.Type, flag.Value, scope.Handle, allowRemoteStrings);
            if (expectedBytes == null || expectedBytes.Length == 0) continue;

            var currentBytes = ReadMemoryInternal(scope.Handle, absAddr, expectedBytes.Length);
            if (currentBytes != null && !expectedBytes.AsSpan().SequenceEqual(currentBytes))
            {
                modifiedWrites.Add((absAddr, expectedBytes));
                if (IsDynamicFlag(flag.Name))
                {
                    modifiedLockTargets.Add(absAddr);
                }
            }
        }

        if (modifiedWrites.Count == 0)
        {
            return (0, 0);
        }

        var written = WriteMemoryBatchCoalesced(scope.Handle, modifiedWrites);
        var locked = 0;
        if (dflockEnabled && modifiedLockTargets.Count > 0)
        {
            locked = LockDynamicFlagsInternal(scope.Handle, modifiedLockTargets);
        }

        if (written > 0 || locked > 0)
        {
            _log.Info($"[Watchdog] {written} flag(s) divergente(s) reaplicadas na RAM ({locked} re-imunizadas no Heap).");
        }
        return (written, locked);
    }
    #endregion

    #region DF-Lock (Fast Heap Object Attribute Patch)
    public int LockDynamicFlags(IReadOnlyList<ulong> targetAddrs, ulong startAddr = 0x10000, ulong maxAddr = 0x0000030000000000)
    {
        if (targetAddrs.Count == 0 || _attachedPid == 0) return 0;
        using var scope = new StealthHandleScope(_attachedPid);
        if (scope.Handle == IntPtr.Zero) return 0;
        return LockDynamicFlagsInternal(scope.Handle, targetAddrs, startAddr, maxAddr);
    }

    private int LockDynamicFlagsInternal(IntPtr hProcess, IReadOnlyList<ulong> targetAddrs, ulong startAddr = 0x10000, ulong maxAddr = 0x0000030000000000)
    {
        if (hProcess == IntPtr.Zero || targetAddrs.Count == 0) return 0;

        lock (_singleWriteGate)
        {
            var ctx = GetOrCreateContext(_attachedPid, _baseAddress, _runningRobloxVersion);
            var targetSet = new HashSet<ulong>(targetAddrs);
            if (_lockedPid != _attachedPid)
            {
                _lockedPid = _attachedPid;
            }

            if (targetSet.IsSubsetOf(ctx.LockedValuePtrs))
            {
                foreach (var ptr in targetSet) ctx.PendingLockAttempts.Remove(ptr);
                return targetSet.Count;
            }

            var sw = Stopwatch.StartNew();
            var remainingTargets = new HashSet<ulong>(targetSet.Except(ctx.LockedValuePtrs));
            foreach (var ptr in targetSet)
            {
                if (ctx.LockedValuePtrs.Contains(ptr)) ctx.PendingLockAttempts.Remove(ptr);
            }
            if (remainingTargets.Count == 0)
            {
                sw.Stop();
                foreach (var ptr in targetSet) ctx.PendingLockAttempts.Remove(ptr);
                var alreadyLocked = targetSet.Count(p => ctx.LockedValuePtrs.Contains(p));
                _log.Info($"[DF-Lock] {alreadyLocked} flags ativas imunizadas no Heap em {sw.ElapsedMilliseconds}ms (0x01 Patch).");
                return alreadyLocked;
            }

            // Stage 0: Quick Probe of previously cached dynamic flag attribute addresses
            if (ctx.HeapProbeCache.Count > 0 && remainingTargets.Count > 0)
            {
                var probedMatches = new List<(ulong AttrAddr, ulong Ptr)>();
                foreach (var target in remainingTargets.ToList())
                {
                    if (ctx.HeapProbeCache.TryGetValue(target, out var cachedAttr))
                    {
                        var ptrBytes = ReadMemoryInternal(hProcess, cachedAttr + 0x10, 8);
                        if (ptrBytes != null && ptrBytes.Length == 8 && BitConverter.ToUInt64(ptrBytes, 0) == target)
                        {
                            probedMatches.Add((cachedAttr, target));
                        }
                    }
                }

                if (probedMatches.Count > 0)
                {
                    foreach (var (attrAddr, _) in probedMatches)
                    {
                        if (!ctx.ShadowOriginalBytes.ContainsKey(attrAddr))
                        {
                            var existing = ReadMemoryInternal(hProcess, attrAddr, 1);
                            ctx.ShadowOriginalBytes[attrAddr] = (existing is { Length: > 0 }) ? existing[0] : (byte)0x00;
                        }
                    }

                    var writeBatch = probedMatches
                        .Select(p => (Address: p.AttrAddr, Data: new byte[] { 0x01 }))
                        .ToList();

                    var successfulAddrs = new HashSet<ulong>();
                    WriteMemoryBatchCoalesced(hProcess, writeBatch, successfulAddrs);

                    foreach (var (attrAddr, ptr) in probedMatches)
                    {
                        if (successfulAddrs.Contains(attrAddr))
                        {
                            ctx.LockedAttrs.Add(attrAddr);
                            ctx.LockedValuePtrs.Add(ptr);
                            remainingTargets.Remove(ptr);
                        }
                    }

                    if (remainingTargets.Count == 0)
                    {
                        sw.Stop();
                        foreach (var (_, ptr) in probedMatches) ctx.PendingLockAttempts.Remove(ptr);
                        _log.Info($"[DF-Lock] Quick Probe: {probedMatches.Count} flags re-imunizadas instantaneamente no Heap em {sw.ElapsedMilliseconds}ms (0x01 Patch).");
                        return targetSet.Count;
                    }
                }
            }

            const int chunkSize = 1024 * 1024; // 1MB reusable buffer
            var chunkBuf = new byte[chunkSize];
            var deadline = DateTime.UtcNow.AddMilliseconds(1200);

            ulong? firstMatchAddress = null;
            bool localizedWindowTriggered = false;
            bool allFoundInCluster = false;

            // Stage 1: Sequential scan across committed heap pages until first match triggers cluster
            ScanHeapRange(hProcess, ctx, startAddr, maxAddr, remainingTargets, chunkBuf, deadline, addr =>
            {
                firstMatchAddress ??= addr;
            });

            // Stage 2: Focused 4MB cluster search around firstMatchAddress
            if (firstMatchAddress.HasValue && remainingTargets.Count > 0 && DateTime.UtcNow < deadline)
            {
                localizedWindowTriggered = true;
                var centerAddr = firstMatchAddress.Value;
                ulong winStart = (centerAddr > LocalizedWindowRadius) ? Math.Max(startAddr, centerAddr - LocalizedWindowRadius) : startAddr;
                ulong winEnd = Math.Min(centerAddr + LocalizedWindowRadius, maxAddr);

                _log.Info($"[DF-Lock] Primeiro ponteiro localizado em 0x{centerAddr:X}. Executando busca focada em cluster (janela de 4MB: 0x{winStart:X} - 0x{winEnd:X})...");

                ScanHeapRange(hProcess, ctx, winStart, winEnd, remainingTargets, chunkBuf, deadline, onFirstMatchFound: null);

                if (remainingTargets.Count == 0)
                {
                    allFoundInCluster = true;
                    _log.Info("[DF-Lock] 100% das flags restantes foram imunizadas no cluster localizado.");
                }
                else
                {
                    _log.Info($"[DF-Lock] {remainingTargets.Count} flag(s) restantes nao encontradas no cluster; continuando varredura completa de heap (fallback)...");

                    // Stage 3: Fallback - resume scan from winEnd to maxAddr so 100% of flags are guaranteed to be found
                    if (winEnd < maxAddr && DateTime.UtcNow < deadline)
                    {
                        ScanHeapRange(hProcess, ctx, winEnd, maxAddr, remainingTargets, chunkBuf, deadline, onFirstMatchFound: null);
                    }
                }
            }

            sw.Stop();
            var totalLocked = targetSet.Count(p => ctx.LockedValuePtrs.Contains(p));
            if (totalLocked > 0)
            {
                var clusterInfo = allFoundInCluster ? " via cluster localizado" : (localizedWindowTriggered ? " com fallback de varredura completa" : "");
                _log.Info($"[DF-Lock] {totalLocked} flags ativas imunizadas no Heap em {sw.ElapsedMilliseconds}ms{clusterInfo} (0x01 Patch).");
            }
            else
            {
                _log.Warning($"[DF-Lock] Nenhuma flag imunizada no Heap em {sw.ElapsedMilliseconds}ms.");
            }

            // Late registrations can appear in the map before the engine
            // creates their heap attribute; keep the misses in a retry queue
            // instead of dropping them silently.
            foreach (var ptr in targetSet)
            {
                if (!remainingTargets.Contains(ptr)) ctx.PendingLockAttempts.Remove(ptr);
            }
            foreach (var ptr in remainingTargets)
            {
                ctx.PendingLockAttempts.TryGetValue(ptr, out var attempts);
                if (attempts < ProcessMemoryContext.MaxPendingLockAttempts)
                    ctx.PendingLockAttempts[ptr] = attempts + 1;
            }
            if (remainingTargets.Count > 0)
            {
                _log.Info($"[DF-Lock] {remainingTargets.Count} alvo(s) sem atributo no Heap; na fila para nova tentativa (até {ProcessMemoryContext.MaxPendingLockAttempts}).");
            }
            return totalLocked;
        }
    }

    private void ScanHeapRange(
        IntPtr hProcess,
        ProcessMemoryContext ctx,
        ulong rangeStart,
        ulong rangeEnd,
        HashSet<ulong> remainingTargets,
        byte[] chunkBuf,
        DateTime deadline,
        Action<ulong>? onFirstMatchFound)
    {
        if (remainingTargets.Count == 0 || rangeStart >= rangeEnd) return;

        var mbiSize = (IntPtr)Marshal.SizeOf<MEMORY_BASIC_INFORMATION>();
        ulong cursor = rangeStart;
        var minTarget = remainingTargets.Min();
        var maxTarget = remainingTargets.Max();

        while (cursor < rangeEnd && DateTime.UtcNow < deadline && remainingTargets.Count > 0)
        {
            if (VirtualQueryEx(hProcess, (IntPtr)cursor, out var mbi, mbiSize) == IntPtr.Zero) break;

            var regionBase = (ulong)mbi.BaseAddress.ToInt64();
            var regionSize = (ulong)mbi.RegionSize.ToInt64();
            if (regionSize == 0) break;

            var nextCursor = regionBase + regionSize;
            if (nextCursor <= cursor) break;

            if (mbi.State == MEM_COMMIT && mbi.Type == MEM_PRIVATE &&
                regionSize <= 32UL * 1024 * 1024 &&
                (mbi.Protect & 0x100) == 0 && (mbi.Protect & 0x01) == 0 &&
                (mbi.Protect & 0xEE) != 0)
            {
                var scanStart = Math.Max(regionBase, rangeStart);
                var scanEnd = Math.Min(regionBase + regionSize, rangeEnd);

                if (scanStart < scanEnd)
                {
                    var totalToScan = scanEnd - scanStart;
                    ulong scanned = 0;

                    while (scanned < totalToScan && DateTime.UtcNow < deadline && remainingTargets.Count > 0)
                    {
                        if (scanned > 0 && (scanned & ((4 * 1024 * 1024) - 1)) == 0)
                        {
                            Thread.Yield();
                        }
                        var chunkLen = (int)Math.Min((ulong)chunkBuf.Length, totalToScan - scanned);
                        var chunkAddr = scanStart + scanned;

                        bool readOk = false;
                        if (DirectSyscallEngine.IsAvailable)
                        {
                            readOk = DirectSyscallEngine.TrySyscallRead(hProcess, chunkAddr, chunkBuf, chunkLen);
                        }
                        if (!readOk)
                        {
                            var status = NtReadVirtualMemory(hProcess, (IntPtr)chunkAddr, chunkBuf, (IntPtr)chunkLen, out var bytesRead);
                            readOk = (status == 0 && bytesRead.ToInt64() == chunkLen);
                        }
                        if (!readOk)
                        {
                            readOk = ReadProcessMemory(hProcess, (IntPtr)chunkAddr, chunkBuf, (IntPtr)chunkLen, out var bytesRead) && bytesRead.ToInt64() == chunkLen;
                        }

                        if (readOk && chunkLen >= 8)
                        {
                            var ulongSpan = MemoryMarshal.Cast<byte, ulong>(chunkBuf.AsSpan(0, chunkLen));
                            var pendingPatches = new List<(ulong AttrAddr, ulong Ptr)>();

                            for (int i = 0; i < ulongSpan.Length; i++)
                            {
                                var ptr = ulongSpan[i];
                                if (ptr < minTarget || ptr > maxTarget) continue;
                                if (!remainingTargets.Contains(ptr)) continue;

                                var relByteOffset = (ulong)(i * 8);
                                var currentPtrAddr = chunkAddr + relByteOffset;
                                if (currentPtrAddr >= 0x10)
                                {
                                    var attrAddr = currentPtrAddr - 0x10;
                                    if (attrAddr > 0x10000 && !ctx.LockedAttrs.Contains(attrAddr))
                                    {
                                        pendingPatches.Add((attrAddr, ptr));
                                        remainingTargets.Remove(ptr);
                                        if (remainingTargets.Count == 0) break;
                                        minTarget = remainingTargets.Min();
                                        maxTarget = remainingTargets.Max();
                                    }
                                }
                            }

                            if (pendingPatches.Count > 0)
                            {
                                // Maintain shadow memory table for clean reversion (unpatch)
                                foreach (var (attrAddr, _) in pendingPatches)
                                {
                                    if (!ctx.ShadowOriginalBytes.ContainsKey(attrAddr))
                                    {
                                        var existing = ReadMemoryInternal(hProcess, attrAddr, 1);
                                        ctx.ShadowOriginalBytes[attrAddr] = (existing is { Length: > 0 }) ? existing[0] : (byte)0x00;
                                    }
                                }

                                // Apply 0x01 patch using page-level batched syscall coalescence
                                var writeBatch = pendingPatches
                                    .Select(p => (Address: p.AttrAddr, Data: new byte[] { 0x01 }))
                                    .ToList();

                                var successfulAddrs = new HashSet<ulong>();
                                WriteMemoryBatchCoalesced(hProcess, writeBatch, successfulAddrs);

                                ulong? firstSuccessPtrAddr = null;
                                foreach (var (attrAddr, ptr) in pendingPatches)
                                {
                                    if (successfulAddrs.Contains(attrAddr))
                                    {
                                        ctx.LockedAttrs.Add(attrAddr);
                                        ctx.LockedValuePtrs.Add(ptr);
                                        ctx.HeapProbeCache[ptr] = attrAddr;
                                        firstSuccessPtrAddr ??= attrAddr + 0x10;
                                    }
                                    else
                                    {
                                        // Write failed: rollback tracking so it can be retried
                                        remainingTargets.Add(ptr);
                                        ctx.ShadowOriginalBytes.Remove(attrAddr);
                                    }
                                }

                                if (remainingTargets.Count > 0)
                                {
                                    minTarget = remainingTargets.Min();
                                    maxTarget = remainingTargets.Max();
                                }

                                if (firstSuccessPtrAddr.HasValue && onFirstMatchFound != null)
                                {
                                    onFirstMatchFound(firstSuccessPtrAddr.Value);
                                    return;
                                }

                                if (remainingTargets.Count == 0) return;
                            }
                        }

                        scanned += (ulong)chunkLen;
                    }
                }
            }

            cursor = nextCursor;
        }
    }

    public int UnpatchDynamicFlags(IntPtr hProcess = default)
    {
        lock (_singleWriteGate)
        {
            if (hProcess != IntPtr.Zero)
            {
                return UnpatchDynamicFlagsInternal(hProcess);
            }

            var totalRestored = 0;
            foreach (var (pid, ctx) in _contexts.ToList())
            {
                if (ctx.ShadowOriginalBytes.Count == 0) continue;
                if (!IsProcessAlive(pid))
                {
                    ctx.ShadowOriginalBytes.Clear();
                    ctx.LockedAttrs.Clear();
                    ctx.LockedValuePtrs.Clear();
                    continue;
                }

                using var scope = new StealthHandleScope(pid);
                if (scope.Handle != IntPtr.Zero)
                {
                    totalRestored += UnpatchDynamicFlagsInternal(scope.Handle, ctx);
                }
            }

            return totalRestored;
        }
    }

    private int UnpatchDynamicFlagsInternal(IntPtr hProcess, ProcessMemoryContext? specificCtx = null)
    {
        var ctx = specificCtx ?? GetContext(_attachedPid);
        if (ctx == null || ctx.ShadowOriginalBytes.Count == 0) return 0;

        var restoreBatch = ctx.ShadowOriginalBytes
            .Select(kvp => (Address: kvp.Key, Data: new byte[] { kvp.Value }))
            .ToList();

        var successfulAddrs = new HashSet<ulong>();
        var restored = WriteMemoryBatchCoalesced(hProcess, restoreBatch, successfulAddrs);

        foreach (var addr in successfulAddrs)
        {
            ctx.ShadowOriginalBytes.Remove(addr);
            ctx.LockedAttrs.Remove(addr);
            ctx.LockedValuePtrs.Remove(addr + 0x10);
        }

        if (ctx.ShadowOriginalBytes.Count == 0)
        {
            ctx.LockedAttrs.Clear();
            ctx.LockedValuePtrs.Clear();
        }

        if (restored > 0)
        {
            _log.Info($"[DF-Lock] {restored} flag(s) des-imunizadas (restauradas para o estado original no Heap).");
        }
        return restored;
    }

    public IReadOnlyList<FastFlag> GetInjectedFlags(int pid)
    {
        lock (_singleWriteGate)
        {
            var ctx = GetContext(pid);
            return ctx != null ? ctx.InjectedFlags.Values.ToList() : [];
        }
    }

    private bool ContextOffsetsMatch(ProcessMemoryContext ctx)
    {
        // Reverts address memory through the shared RVA table, so the process
        // and the table must describe the same build.
        if (string.IsNullOrEmpty(_offsetsVersion)) return true;
        if (string.IsNullOrEmpty(ctx.RunningRobloxVersion)) return false;
        return VersionKeyMatches(ctx.RunningRobloxVersion, _offsetsVersion);
    }

    public int RevertSpecificFlags(IEnumerable<FastFlag> flagsToRevert, int? targetPid = null)
    {
        lock (_singleWriteGate)
        {
            var flagsList = flagsToRevert.Where(f => !string.IsNullOrWhiteSpace(f.Name)).ToList();
            if (flagsList.Count == 0) return 0;

            var totalReverted = 0;
            var contextsToProcess = targetPid.HasValue
                ? _contexts.Where(kvp => kvp.Key == targetPid.Value).ToList()
                : _contexts.ToList();

            foreach (var (pid, ctx) in contextsToProcess)
            {
                foreach (var flag in flagsList)
                {
                    ctx.InjectedFlags.Remove(flag.Name);
                }

                if (!IsProcessAlive(pid) || ctx.BaseAddress == 0) continue;
                if (!ContextOffsetsMatch(ctx))
                {
                    _log.Info($"Memória (PID {pid}): reversão ignorada — offsets são de {_offsetsVersion} e o processo usa {ctx.RunningRobloxVersion ?? "build desconhecida"}.");
                    continue;
                }
                using var scope = new StealthHandleScope(pid);
                if (scope.Handle == IntPtr.Zero) continue;

                var writes = new List<(ulong Address, byte[] Data)>();
                var unpatchAttrs = new List<ulong>();

                foreach (var flag in flagsList)
                {
                    var clean = CleanFlagName(flag.Name);
                    if (_rvaOffsets.TryGetValue(clean, out var rva) || _rvaOffsets.TryGetValue(flag.Name, out rva))
                    {
                        var absAddr = ctx.BaseAddress + rva;
                        var defaultVal = (flag.Type.Equals("Bool", StringComparison.OrdinalIgnoreCase) ||
                                          flag.Name.StartsWith("FFlag", StringComparison.OrdinalIgnoreCase) ||
                                          flag.Name.StartsWith("DFFlag", StringComparison.OrdinalIgnoreCase)) ? "false" : "0";

                        var defaultBytes = EncodeFlagValue(flag.Name, flag.Type, defaultVal, scope.Handle, false);
                        if (defaultBytes != null)
                        {
                            writes.Add((absAddr, defaultBytes));
                        }

                        // Se possuir DF-Lock ativo para esta flag, desfazer o patch 0x01
                        if (ctx.HeapProbeCache.TryGetValue(absAddr, out var attrAddr))
                        {
                            unpatchAttrs.Add(attrAddr);
                        }
                    }

                    ctx.InjectedFlags.Remove(flag.Name);
                }

                if (writes.Count > 0)
                {
                    var written = WriteMemoryBatchCoalesced(scope.Handle, writes);
                    totalReverted += written;
                }

                if (unpatchAttrs.Count > 0)
                {
                    var restoreBatch = new List<(ulong Address, byte[] Data)>();
                    foreach (var attr in unpatchAttrs)
                    {
                        var originalByte = ctx.ShadowOriginalBytes.TryGetValue(attr, out var b) ? b : (byte)0x00;
                        restoreBatch.Add((attr, [originalByte]));
                    }

                    var successfulUnpatches = new HashSet<ulong>();
                    WriteMemoryBatchCoalesced(scope.Handle, restoreBatch, successfulUnpatches);

                    foreach (var addr in successfulUnpatches)
                    {
                        ctx.ShadowOriginalBytes.Remove(addr);
                        ctx.LockedAttrs.Remove(addr);
                        ctx.LockedValuePtrs.Remove(addr + 0x10);
                    }
                }

                if (writes.Count > 0)
                {
                    _log.Info($"Memória (PID {pid}): {writes.Count} flag(s) desfeitas e restauradas para os valores padrão na RAM.");
                }
            }

            return totalReverted;
        }
    }

    public void RevertAndClearAll(IEnumerable<FastFlag> flags)
    {
        lock (_singleWriteGate)
        {
            foreach (var (pid, ctx) in _contexts.ToList())
            {
                if (!IsProcessAlive(pid) || ctx.BaseAddress == 0) continue;
                if (!ContextOffsetsMatch(ctx))
                {
                    // Still safe to un-patch: the shadow bytes belong to this process.
                    using (var patchScope = new StealthHandleScope(pid))
                    {
                        if (patchScope.Handle != IntPtr.Zero) UnpatchDynamicFlagsInternal(patchScope.Handle, ctx);
                    }
                    ctx.InjectedFlags.Clear();
                    _log.Info($"Memória (PID {pid}): reversão de valores ignorada — offsets são de {_offsetsVersion} e o processo usa {ctx.RunningRobloxVersion ?? "build desconhecida"}.");
                    continue;
                }
                using var scope = new StealthHandleScope(pid);
                if (scope.Handle == IntPtr.Zero) continue;

                UnpatchDynamicFlagsInternal(scope.Handle, ctx);

                var reverted = 0;
                // Combina as flags informadas com todas as que foram ativamente rastreadas
                var allFlagsToClear = flags.Concat(ctx.InjectedFlags.Values).DistinctBy(f => f.Name, StringComparer.OrdinalIgnoreCase);

                foreach (var flag in allFlagsToClear)
                {
                    var clean = CleanFlagName(flag.Name);
                    if (_rvaOffsets.TryGetValue(clean, out var rva) || _rvaOffsets.TryGetValue(flag.Name, out rva))
                    {
                        var absAddr = ctx.BaseAddress + rva;
                        var defaultVal = (flag.Type.Equals("Bool", StringComparison.OrdinalIgnoreCase) ||
                                          flag.Name.StartsWith("FFlag", StringComparison.OrdinalIgnoreCase) ||
                                          flag.Name.StartsWith("DFFlag", StringComparison.OrdinalIgnoreCase)) ? "false" : "0";
                        if (WriteFlag(flag.Name, flag.Type, defaultVal, absAddr, scope.Handle))
                        {
                            reverted++;
                        }
                    }
                }
                ctx.InjectedFlags.Clear();
                if (reverted > 0)
                {
                    _log.Info($"Memória (PID {pid}): {reverted} flag(s) restauradas para os valores padrão na RAM.");
                }
            }

            _contexts.Clear();
            _attachedPid = 0;
            _baseAddress = 0;
            _runningRobloxVersion = null;
            _runningExeHash = null;
            _runningExeHashPid = 0;
            _log.Info("Kill Switch: Travas de memória (DF-Lock) liberadas.");
        }
    }

    private async Task VerifyLocksLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(25), _cts.Token);
                PruneDeadContexts();

                List<(int Pid, ulong[] LockedSnapshot, ulong[] PendingSnapshot)> targets = [];
                lock (_singleWriteGate)
                {
                    foreach (var (pid, ctx) in _contexts)
                    {
                        if (!IsProcessAlive(pid)) continue;
                        var pending = ctx.PendingLockAttempts
                            .Where(kv => kv.Value < ProcessMemoryContext.MaxPendingLockAttempts)
                            .Select(kv => kv.Key)
                            .Take(64)
                            .ToArray();
                        if (ctx.LockedAttrs.Count > 0 || pending.Length > 0)
                        {
                            targets.Add((pid, ctx.LockedAttrs.ToArray(), pending));
                        }
                    }
                }

                foreach (var (pid, lockedSnapshot, pendingSnapshot) in targets)
                {
                    using var scope = new StealthHandleScope(pid);
                    if (scope.Handle == IntPtr.Zero) continue;

                    var needsRelock = new List<(ulong Address, byte[] Data)>();
                    var one = new byte[] { 0x01 };

                    foreach (var attrAddr in lockedSnapshot)
                    {
                        var val = ReadMemoryInternal(scope.Handle, attrAddr, 1);
                        if (val is not null && val[0] != 0x01)
                        {
                            needsRelock.Add((attrAddr, one));
                        }
                    }

                    if (needsRelock.Count > 0)
                    {
                        var relocked = WriteMemoryBatchCoalesced(scope.Handle, needsRelock);
                        if (relocked > 0)
                        {
                            _log.Info($"DF-Lock (PID {pid}): {relocked} flag(s) re-travadas apos reset da engine.");
                        }
                    }

                    if (pendingSnapshot.Length > 0)
                    {
                        var queued = LockDynamicFlagsInternal(scope.Handle, pendingSnapshot);
                        if (queued > 0)
                        {
                            _log.Info($"[DF-Lock] Fila tardia (PID {pid}): {queued} de {pendingSnapshot.Length} alvo(s) imunizado(s) na nova tentativa.");
                        }
                    }
                }
            }
            catch (OperationCanceledException) { break; }
            catch { }
        }
    }
    #endregion

    public IReadOnlyList<ulong> ResolveTargetAddresses(IEnumerable<FastFlag> flags, bool dynamicOnly = true)
    {
        var list = new List<ulong>();
        if (_baseAddress == 0 || !IsVersionCompatible) return list;
        foreach (var flag in flags)
        {
            if (!flag.Enabled || !IsSafeForMemoryInjection(flag.Name)) continue;
            if (dynamicOnly && !IsDynamicFlag(flag.Name)) continue;
            var clean = CleanFlagName(flag.Name);
            if (_rvaOffsets.TryGetValue(clean, out var rva) || _rvaOffsets.TryGetValue(flag.Name, out rva))
            {
                list.Add(_baseAddress + rva);
            }
        }
        return list;
    }

    public void Dispose()
    {
        _cts.Cancel();
        Detach();
        _cts.Dispose();
    }
}
