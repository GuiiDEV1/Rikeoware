using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class DfLockEngineTests
{
    #region Win32 Alloc Helper
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAlloc(IntPtr lpAddress, IntPtr dwSize, uint flAllocationType, uint flProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualFree(IntPtr lpAddress, IntPtr dwSize, uint dwFreeType);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualProtect(IntPtr lpAddress, IntPtr dwSize, uint flNewProtect, out uint lpflOldProtect);

    private const uint MEM_COMMIT = 0x1000;
    private const uint MEM_RESERVE = 0x2000;
    private const uint MEM_RELEASE = 0x8000;
    private const uint PAGE_READONLY = 0x02;
    private const uint PAGE_READWRITE = 0x04;
    #endregion

    [Fact]
    public void Constants_VerifyRequiredSpecifications()
    {
        Assert.Equal(4096UL, MemoryService.PageSize);
        Assert.Equal(~0xFFFUL, MemoryService.PageMask);
        Assert.Equal(2 * 1024 * 1024UL, MemoryService.LocalizedWindowRadius);
    }

    [Fact]
    public void WriteMemoryBatchCoalesced_EmptyOrZeroHandle_ReturnsZero()
    {
        var zeroHandle = IntPtr.Zero;
        var writes = new List<(ulong Address, byte[] Data)>
        {
            (0x10000, new byte[] { 0x01 })
        };

        var resultZeroHandle = MemoryService.WriteMemoryBatchCoalesced(zeroHandle, writes);
        Assert.Equal(0, resultZeroHandle);

        var currentProcess = new IntPtr(-1);
        var resultEmptyWrites = MemoryService.WriteMemoryBatchCoalesced(currentProcess, []);
        Assert.Equal(0, resultEmptyWrites);
    }

    [Fact]
    public void WriteMemoryBatchCoalesced_SamePageWrites_CoalescesAndWritesAll()
    {
        var pageSize = (IntPtr)4096;
        var page = VirtualAlloc(IntPtr.Zero, pageSize, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        Assert.NotEqual(IntPtr.Zero, page);

        try
        {
            var baseAddr = (ulong)page.ToInt64();
            var writes = new List<(ulong Address, byte[] Data)>
            {
                (baseAddr + 0x10, new byte[] { 0xAA, 0xBB }),
                (baseAddr + 0x40, new byte[] { 0x11, 0x22, 0x33, 0x44 }),
                (baseAddr + 0x80, new byte[] { 0x99 })
            };

            var currentProcess = new IntPtr(-1);
            var written = MemoryService.WriteMemoryBatchCoalesced(currentProcess, writes);
            Assert.Equal(3, written);

            var b1 = Marshal.ReadByte((IntPtr)(page.ToInt64() + 0x10));
            var b2 = Marshal.ReadByte((IntPtr)(page.ToInt64() + 0x11));
            var b3 = Marshal.ReadInt32((IntPtr)(page.ToInt64() + 0x40));
            var b4 = Marshal.ReadByte((IntPtr)(page.ToInt64() + 0x80));

            Assert.Equal(0xAA, b1);
            Assert.Equal(0xBB, b2);
            Assert.Equal(0x44332211, b3);
            Assert.Equal(0x99, b4);
        }
        finally
        {
            VirtualFree(page, IntPtr.Zero, MEM_RELEASE);
        }
    }

    [Fact]
    public void WriteMemoryBatchCoalesced_ReadOnlyPage_ProtectsPageAndRestoresOldProtection()
    {
        var pageSize = (IntPtr)4096;
        var page = VirtualAlloc(IntPtr.Zero, pageSize, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        Assert.NotEqual(IntPtr.Zero, page);

        try
        {
            // Set initial value
            Marshal.WriteByte(page, 0x10);

            // Change protection to READONLY
            var protectOk = VirtualProtect(page, pageSize, PAGE_READONLY, out var oldProt);
            Assert.True(protectOk);

            var baseAddr = (ulong)page.ToInt64();
            var writes = new List<(ulong Address, byte[] Data)>
            {
                (baseAddr, new byte[] { 0x42 })
            };

            var currentProcess = new IntPtr(-1);
            var written = MemoryService.WriteMemoryBatchCoalesced(currentProcess, writes);
            Assert.Equal(1, written);

            // Verify the write succeeded
            var readValue = Marshal.ReadByte(page);
            Assert.Equal(0x42, readValue);

            // Verify old protection was restored to PAGE_READONLY
            VirtualProtect(page, pageSize, PAGE_READWRITE, out var currentProt);
            Assert.Equal(PAGE_READONLY, currentProt);
        }
        finally
        {
            VirtualFree(page, IntPtr.Zero, MEM_RELEASE);
        }
    }

    [Fact]
    public void EncodeFlagValue_EncodesTypesAccurately()
    {
        var boolTrue = MemoryService.EncodeFlagValue("FFlagTest", "bool", "true");
        Assert.NotNull(boolTrue);
        Assert.Single(boolTrue);
        Assert.Equal(1, boolTrue[0]);

        var boolFalse = MemoryService.EncodeFlagValue("DFFlagTest", "bool", "false");
        Assert.NotNull(boolFalse);
        Assert.Single(boolFalse);
        Assert.Equal(0, boolFalse[0]);

        var intVal = MemoryService.EncodeFlagValue("DFIntMaxFps", "int", "240");
        Assert.NotNull(intVal);
        Assert.Equal(4, intVal.Length);
        Assert.Equal(240, BitConverter.ToInt32(intVal, 0));

        var floatVal = MemoryService.EncodeFlagValue("DFFloatZoom", "float", "1.75");
        Assert.NotNull(floatVal);
        Assert.Equal(4, floatVal.Length);
        Assert.Equal(1.75f, BitConverter.ToSingle(floatVal, 0));

        var strVal = MemoryService.EncodeFlagValue("FStringName", "string", "Noozy");
        Assert.NotNull(strVal);
        Assert.Equal(32, strVal.Length);
    }

    [Fact]
    public void LocalizedWindowScanning_WithFallback_GuaranteesAllFlagsFoundAndShadowUnpatched()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);

        // Attach to current process for memory testing
        var currentPid = Process.GetCurrentProcess().Id;
        var attached = memory.Attach(currentPid);
        if (!attached) return;

        // Allocate 12 MB region:
        // Flag 1 will be at offset 1 MB
        // Flag 2 will be at offset 8 MB (7 MB away from Flag 1, strictly outside the 4 MB window radius)
        const int allocSize = 12 * 1024 * 1024;
        var memoryBlock = VirtualAlloc(IntPtr.Zero, (IntPtr)allocSize, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        if (memoryBlock == IntPtr.Zero) return;

        try
        {
            var baseAddr = (ulong)memoryBlock.ToInt64();

            // Target pointer values (distinct fake pointer values to search for)
            ulong targetPtr1 = 0x00007FF610001000;
            ulong targetPtr2 = 0x00007FF620002000;

            ulong flag1PtrAddr = baseAddr + 1 * 1024 * 1024;
            ulong flag1AttrAddr = flag1PtrAddr - 0x10;

            ulong flag2PtrAddr = baseAddr + 8 * 1024 * 1024;
            ulong flag2AttrAddr = flag2PtrAddr - 0x10;

            // Write pre-patch initial attribute bytes
            Marshal.WriteByte((IntPtr)flag1AttrAddr, 0x55);
            Marshal.WriteByte((IntPtr)flag2AttrAddr, 0x77);

            // Write pointer values into heap memory
            Marshal.WriteInt64((IntPtr)flag1PtrAddr, (long)targetPtr1);
            Marshal.WriteInt64((IntPtr)flag2PtrAddr, (long)targetPtr2);

            // Verify initial values before DF-Lock
            Assert.Equal(0x55, Marshal.ReadByte((IntPtr)flag1AttrAddr));
            Assert.Equal(0x77, Marshal.ReadByte((IntPtr)flag2AttrAddr));
            Assert.Equal(0, memory.ShadowTableCount);

            // Execute LockDynamicFlags:
            // Flag 1 will trigger localized window scanning.
            // Flag 2 is outside the 4MB window, so fallback continues scan across remaining pages.
            var targets = new List<ulong> { targetPtr1, targetPtr2 };
            var lockedCount = memory.LockDynamicFlags(targets, startAddr: baseAddr, maxAddr: baseAddr + allocSize);

            // Both flags must be locked (100% discovery via fallback)
            Assert.Equal(2, lockedCount);
            Assert.Equal(2, memory.ShadowTableCount);

            // Verify both attributes have been patched to 0x01
            Assert.Equal(0x01, Marshal.ReadByte((IntPtr)flag1AttrAddr));
            Assert.Equal(0x01, Marshal.ReadByte((IntPtr)flag2AttrAddr));

            // Test Clean Unpatch:
            // Restores original pre-patch bytes (0x55 and 0x77) without restart
            var unpatchedCount = memory.UnpatchDynamicFlags();
            Assert.Equal(2, unpatchedCount);
            Assert.Equal(0, memory.ShadowTableCount);

            // Verify memory is cleanly restored to original bytes
            Assert.Equal(0x55, Marshal.ReadByte((IntPtr)flag1AttrAddr));
            Assert.Equal(0x77, Marshal.ReadByte((IntPtr)flag2AttrAddr));
        }
        finally
        {
            VirtualFree(memoryBlock, IntPtr.Zero, MEM_RELEASE);
        }
    }

    [Fact]
    public void UnpatchDynamicFlags_WhenEmpty_ReturnsZero()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);
        Assert.Equal(0, memory.UnpatchDynamicFlags());
    }

    [Fact]
    public async Task WaitForBootstrapReadinessAsync_InvalidPid_ReturnsFalseImmediately()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);
        var backup = new BackupService(log);
        var roblox = new RobloxService(log, memory, backup);

        var resZero = await roblox.WaitForBootstrapReadinessAsync(0, safetyTimeoutMs: 1000);
        Assert.False(resZero);

        var resNegative = await roblox.WaitForBootstrapReadinessAsync(-1, safetyTimeoutMs: 1000);
        Assert.False(resNegative);
    }

    [Fact]
    public async Task WaitForBootstrapReadinessAsync_CancelledToken_ReturnsFalse()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);
        var backup = new BackupService(log);
        var roblox = new RobloxService(log, memory, backup);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var currentPid = Process.GetCurrentProcess().Id;
        var result = await roblox.WaitForBootstrapReadinessAsync(currentPid, safetyTimeoutMs: 3000, cts.Token);
        Assert.False(result);
    }

    [Fact]
    public async Task WaitForBootstrapReadinessAsync_SafetyTimeoutFallback_TriggersWithoutHanging()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);
        var backup = new BackupService(log);
        var roblox = new RobloxService(log, memory, backup);

        var currentPid = Process.GetCurrentProcess().Id;
        var sw = Stopwatch.StartNew();
        var result = await roblox.WaitForBootstrapReadinessAsync(currentPid, safetyTimeoutMs: 200);
        sw.Stop();

        Assert.True(result);
        Assert.True(sw.ElapsedMilliseconds >= 150, "Expected safety timeout to elapse before returning");
    }

    [Fact]
    public void RobloxService_WindowHelpers_HandleInvalidInputsGracefully()
    {
        Assert.Equal(IntPtr.Zero, RobloxService.FindRobloxWindow(0));
        Assert.Equal(IntPtr.Zero, RobloxService.FindRobloxWindow(-5));
        Assert.False(RobloxService.IsWindowMessageQueueReady(IntPtr.Zero));
        Assert.False(RobloxService.CheckProcessReadiness(0));
    }

    [Fact]
    public void RobloxService_ClearFastFlags_InvokesUnpatch()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);
        var backup = new BackupService(log);
        var roblox = new RobloxService(log, memory, backup, versionDirectoriesResolver: () => Array.Empty<string>());

        // When ClearFastFlags runs, UnpatchDynamicFlags is executed safely
        var result = roblox.ClearFastFlags();
        Assert.True(result.Success);
        Assert.Equal(0, memory.ShadowTableCount);
    }

    [Fact]
    public void LocalizedWindowScanning_AllFlagsInCluster_Discovers100PercentInCluster()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);

        var currentPid = Process.GetCurrentProcess().Id;
        var attached = memory.Attach(currentPid);
        if (!attached) return;

        // Allocate 4 MB buffer: both flags located within 500 KB of each other (well inside 4 MB cluster)
        const int allocSize = 4 * 1024 * 1024;
        var memoryBlock = VirtualAlloc(IntPtr.Zero, (IntPtr)allocSize, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        if (memoryBlock == IntPtr.Zero) return;

        try
        {
            var baseAddr = (ulong)memoryBlock.ToInt64();
            ulong targetPtr1 = 0x00007FF630001000;
            ulong targetPtr2 = 0x00007FF640002000;

            ulong flag1PtrAddr = baseAddr + 1 * 1024 * 1024;
            ulong flag1AttrAddr = flag1PtrAddr - 0x10;

            ulong flag2PtrAddr = baseAddr + 1 * 1024 * 1024 + 500 * 1024;
            ulong flag2AttrAddr = flag2PtrAddr - 0x10;

            Marshal.WriteByte((IntPtr)flag1AttrAddr, 0x12);
            Marshal.WriteByte((IntPtr)flag2AttrAddr, 0x34);

            Marshal.WriteInt64((IntPtr)flag1PtrAddr, (long)targetPtr1);
            Marshal.WriteInt64((IntPtr)flag2PtrAddr, (long)targetPtr2);

            var targets = new List<ulong> { targetPtr1, targetPtr2 };
            var lockedCount = memory.LockDynamicFlags(targets, startAddr: baseAddr, maxAddr: baseAddr + allocSize);

            Assert.Equal(2, lockedCount);
            Assert.Equal(2, memory.ShadowTableCount);
            Assert.Equal(0x01, Marshal.ReadByte((IntPtr)flag1AttrAddr));
            Assert.Equal(0x01, Marshal.ReadByte((IntPtr)flag2AttrAddr));

            var unpatched = memory.UnpatchDynamicFlags();
            Assert.Equal(2, unpatched);
            Assert.Equal(0x12, Marshal.ReadByte((IntPtr)flag1AttrAddr));
            Assert.Equal(0x34, Marshal.ReadByte((IntPtr)flag2AttrAddr));
        }
        finally
        {
            VirtualFree(memoryBlock, IntPtr.Zero, MEM_RELEASE);
        }
    }

    [Fact]
    public void WriteMemoryBatchCoalesced_MultiPage10Writes_CoalescesAcross3Pages()
    {
        var pageSize = 4096;
        var totalSize = (IntPtr)(pageSize * 3);
        var memoryBlock = VirtualAlloc(IntPtr.Zero, totalSize, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        Assert.NotEqual(IntPtr.Zero, memoryBlock);

        try
        {
            var baseAddr = (ulong)memoryBlock.ToInt64();
            var writes = new List<(ulong Address, byte[] Data)>();

            // Page 0 writes
            writes.Add((baseAddr + 0x10, new byte[] { 0x11 }));
            writes.Add((baseAddr + 0x30, new byte[] { 0x22, 0x33 }));
            writes.Add((baseAddr + 0x80, new byte[] { 0x44, 0x55, 0x66, 0x77 }));

            // Page 1 writes
            var p1 = baseAddr + 4096;
            writes.Add((p1 + 0x00, new byte[] { 0xAA }));
            writes.Add((p1 + 0x20, new byte[] { 0xBB }));
            writes.Add((p1 + 0x50, new byte[] { 0xCC, 0xDD }));
            writes.Add((p1 + 0x90, new byte[] { 0xEE }));

            // Page 2 writes
            var p2 = baseAddr + 8192;
            writes.Add((p2 + 0x10, new byte[] { 0x01 }));
            writes.Add((p2 + 0x40, new byte[] { 0x02 }));
            writes.Add((p2 + 0x70, new byte[] { 0x03, 0x04 }));

            var currentProcess = new IntPtr(-1);
            var count = MemoryService.WriteMemoryBatchCoalesced(currentProcess, writes);
            Assert.Equal(10, count);

            // Verify samples on each page
            Assert.Equal(0x11, Marshal.ReadByte((IntPtr)(baseAddr + 0x10)));
            Assert.Equal(0xAA, Marshal.ReadByte((IntPtr)(p1 + 0x00)));
            Assert.Equal(0x01, Marshal.ReadByte((IntPtr)(p2 + 0x10)));
        }
        finally
        {
            VirtualFree(memoryBlock, IntPtr.Zero, MEM_RELEASE);
        }
    }

    [Fact]
    public async Task WaitForBootstrapReadinessAsync_DeadProcess_ReturnsFalsePromptly()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);
        var backup = new BackupService(log);
        var roblox = new RobloxService(log, memory, backup);

        // Spawn a process that exits immediately
        var psi = new ProcessStartInfo("cmd.exe", "/c exit 0")
        {
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        using var proc = Process.Start(psi);
        Assert.NotNull(proc);
        proc.WaitForExit();
        var deadPid = proc.Id;

        var sw = Stopwatch.StartNew();
        var ready = await roblox.WaitForBootstrapReadinessAsync(deadPid, safetyTimeoutMs: 3000);
        sw.Stop();

        Assert.False(ready);
        Assert.True(sw.ElapsedMilliseconds < 500, "Dead process must return false promptly without awaiting full safety timeout");
    }

    [Fact]
    public void WriteMemoryBatchCoalesced_WithSuccessfulAddresses_TracksOnlySuccessfulWrites()
    {
        var pageSize = (IntPtr)4096;
        var page = VirtualAlloc(IntPtr.Zero, pageSize, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        Assert.NotEqual(IntPtr.Zero, page);

        try
        {
            var baseAddr = (ulong)page.ToInt64();
            var successfulAddrs = new HashSet<ulong>();
            var writes = new List<(ulong Address, byte[] Data)>
            {
                (baseAddr + 0x20, new byte[] { 0x55 }),
                (baseAddr + 0x60, new byte[] { 0x77 })
            };

            var currentProcess = new IntPtr(-1);
            var written = MemoryService.WriteMemoryBatchCoalesced(currentProcess, writes, successfulAddrs);

            Assert.Equal(2, written);
            Assert.Equal(2, successfulAddrs.Count);
            Assert.Contains(baseAddr + 0x20, successfulAddrs);
            Assert.Contains(baseAddr + 0x60, successfulAddrs);
            Assert.Equal(0x55, Marshal.ReadByte((IntPtr)(page.ToInt64() + 0x20)));
            Assert.Equal(0x77, Marshal.ReadByte((IntPtr)(page.ToInt64() + 0x60)));
        }
        finally
        {
            VirtualFree(page, IntPtr.Zero, MEM_RELEASE);
        }
    }

    [Fact]
    public void WriteMemoryBatchCoalesced_NullOrEmptyData_HandledGracefullyWithoutExceptions()
    {
        var currentProcess = new IntPtr(-1);
        var writes = new List<(ulong Address, byte[] Data)>
        {
            (0x10000, Array.Empty<byte>())
        };

        var successfulAddrs = new HashSet<ulong>();
        var written = MemoryService.WriteMemoryBatchCoalesced(currentProcess, writes, successfulAddrs);
        Assert.Equal(0, written);
        Assert.Empty(successfulAddrs);
    }

    [Fact]
    public void LocalizedWindowScanning_MultipleClusteredFlagsAndExhaustiveFallback_100PercentCovered()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);

        var currentPid = Process.GetCurrentProcess().Id;
        var attached = memory.Attach(currentPid);
        if (!attached) return;

        // Allocate 10 MB buffer
        // Flag 1 at 1.0 MB
        // Flag 2 at 1.5 MB (inside 4 MB cluster around Flag 1)
        // Flag 3 at 7.0 MB (strictly outside 4 MB cluster, resolved via Stage 3 fallback)
        const int allocSize = 10 * 1024 * 1024;
        var memoryBlock = VirtualAlloc(IntPtr.Zero, (IntPtr)allocSize, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        if (memoryBlock == IntPtr.Zero) return;

        try
        {
            var baseAddr = (ulong)memoryBlock.ToInt64();
            ulong targetPtr1 = 0x00007FF650001000;
            ulong targetPtr2 = 0x00007FF650002000;
            ulong targetPtr3 = 0x00007FF650003000;

            ulong flag1PtrAddr = baseAddr + 1 * 1024 * 1024;
            ulong flag1AttrAddr = flag1PtrAddr - 0x10;

            ulong flag2PtrAddr = baseAddr + 1 * 1024 * 1024 + 512 * 1024;
            ulong flag2AttrAddr = flag2PtrAddr - 0x10;

            ulong flag3PtrAddr = baseAddr + 7 * 1024 * 1024;
            ulong flag3AttrAddr = flag3PtrAddr - 0x10;

            Marshal.WriteByte((IntPtr)flag1AttrAddr, 0xA1);
            Marshal.WriteByte((IntPtr)flag2AttrAddr, 0xB2);
            Marshal.WriteByte((IntPtr)flag3AttrAddr, 0xC3);

            Marshal.WriteInt64((IntPtr)flag1PtrAddr, (long)targetPtr1);
            Marshal.WriteInt64((IntPtr)flag2PtrAddr, (long)targetPtr2);
            Marshal.WriteInt64((IntPtr)flag3PtrAddr, (long)targetPtr3);

            var targets = new List<ulong> { targetPtr1, targetPtr2, targetPtr3 };
            var locked = memory.LockDynamicFlags(targets, startAddr: baseAddr, maxAddr: baseAddr + allocSize);

            // All 3 flags must be locked (cluster + fallback)
            Assert.Equal(3, locked);
            Assert.Equal(3, memory.ShadowTableCount);
            Assert.Equal(0x01, Marshal.ReadByte((IntPtr)flag1AttrAddr));
            Assert.Equal(0x01, Marshal.ReadByte((IntPtr)flag2AttrAddr));
            Assert.Equal(0x01, Marshal.ReadByte((IntPtr)flag3AttrAddr));

            // Clean unpatch must restore all 3 flags to pre-patch bytes
            var unpatched = memory.UnpatchDynamicFlags();
            Assert.Equal(3, unpatched);
            Assert.Equal(0, memory.ShadowTableCount);
            Assert.Equal(0xA1, Marshal.ReadByte((IntPtr)flag1AttrAddr));
            Assert.Equal(0xB2, Marshal.ReadByte((IntPtr)flag2AttrAddr));
            Assert.Equal(0xC3, Marshal.ReadByte((IntPtr)flag3AttrAddr));
        }
        finally
        {
            VirtualFree(memoryBlock, IntPtr.Zero, MEM_RELEASE);
        }
    }

    [Fact]
    public async Task ShadowTableCount_ThreadSafety_ConcurrentReadsDoNotThrow()
    {
        using var log = new LogService();
        using var memory = new MemoryService(log);

        var tasks = new List<Task>();
        for (int i = 0; i < 10; i++)
        {
            tasks.Add(Task.Run(() =>
            {
                for (int j = 0; j < 1000; j++)
                {
                    _ = memory.ShadowTableCount;
                }
            }));
        }

        await Task.WhenAll(tasks);
        Assert.Equal(0, memory.ShadowTableCount);
    }
}
