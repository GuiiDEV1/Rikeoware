using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rikeoware.Core.Abstractions;
using Rikeoware.Core.Models;
using Rikeoware.Core.Services;

namespace Rikeoware.Platform.Linux;

public sealed class LinuxMemoryService : IMemoryPlatform
{
    #region Native Linux P/Invoke
    [StructLayout(LayoutKind.Sequential)]
    private struct IOVec
    {
        public IntPtr Base;
        public IntPtr Length;
    }

    [DllImport("libc.so.6", SetLastError = true)]
    private static extern IntPtr process_vm_readv(
        int pid,
        in IOVec localIov,
        ulong liovcnt,
        in IOVec remoteIov,
        ulong riovcnt,
        ulong flags);

    [DllImport("libc.so.6", SetLastError = true)]
    private static extern IntPtr process_vm_writev(
        int pid,
        in IOVec localIov,
        ulong liovcnt,
        in IOVec remoteIov,
        ulong riovcnt,
        ulong flags);
    #endregion

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private readonly LogService _log;
    private readonly Dictionary<string, ulong> _rvaOffsets = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<ulong> _lockedAttrs = [];
    private readonly HashSet<ulong> _lockedValuePtrs = [];
    private readonly Dictionary<ulong, byte> _shadowTable = new();

    private int _attachedPid;
    private ulong _baseAddress;
    private bool _disposed;

    public bool IsAttached => _attachedPid > 0 && _baseAddress > 0;
    public int AttachedPid => _attachedPid;
    public ulong BaseAddress => _baseAddress;
    public IReadOnlyDictionary<ulong, byte> ShadowTable => _shadowTable;

    public LinuxMemoryService(LogService log)
    {
        _log = log;
        LoadCachedOffsets();
    }

    public bool Attach(int pid)
    {
        if (pid <= 0) return false;
        if (_attachedPid == pid && _baseAddress > 0) return true;

        _attachedPid = pid;
        _baseAddress = ResolveBaseAddress(pid);

        if (_baseAddress > 0)
        {
            _log.Info($"Memória Linux: Conectado ao processo Sober (PID {_attachedPid}, Base: 0x{_baseAddress:X})");
            return true;
        }

        _log.Warning($"Memória Linux: Não foi possível obter o endereço base do PID {pid}");
        return false;
    }

    public void Detach()
    {
        _attachedPid = 0;
        _baseAddress = 0;
        _lockedAttrs.Clear();
        _lockedValuePtrs.Clear();
    }

    private ulong ResolveBaseAddress(int pid)
    {
        var mapsPath = $"/proc/{pid}/maps";
        if (!File.Exists(mapsPath)) return 0;

        try
        {
            ulong fallback = 0;
            foreach (var line in File.ReadLines(mapsPath))
            {
                var lower = line.ToLowerInvariant();
                if (fallback == 0 && (lower.Contains(" r-xp ") || lower.Contains(" r--p ")))
                {
                    var range = line.Split(' ')[0];
                    ulong.TryParse(range.Split('-')[0], System.Globalization.NumberStyles.HexNumber, null, out fallback);
                }

                if (lower.Contains("libroblox.so") || lower.Contains("sober") || lower.Contains("roblox"))
                {
                    var range = line.Split(' ')[0];
                    if (ulong.TryParse(range.Split('-')[0], System.Globalization.NumberStyles.HexNumber, null, out var addr))
                        return addr;
                }
            }
            return fallback;
        }
        catch { return 0; }
    }

    public unsafe byte[]? ReadMemory(ulong address, int size)
    {
        if (_attachedPid <= 0 || size <= 0) return null;

        var buffer = new byte[size];

        // Strategy 1: process_vm_readv
        try
        {
            fixed (byte* pBuf = buffer)
            {
                var local = new IOVec { Base = (IntPtr)pBuf, Length = (IntPtr)size };
                var remote = new IOVec { Base = (IntPtr)address, Length = (IntPtr)size };
                var res = process_vm_readv(_attachedPid, in local, 1, in remote, 1, 0);
                if (res.ToInt64() == size) return buffer;
            }
        }
        catch { }

        // Strategy 2: /proc/<pid>/mem
        try
        {
            var memPath = $"/proc/{_attachedPid}/mem";
            using var fs = new FileStream(memPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            fs.Seek((long)address, SeekOrigin.Begin);
            var read = fs.Read(buffer, 0, size);
            if (read == size) return buffer;
        }
        catch { }

        return null;
    }

    public unsafe bool WriteMemory(ulong address, byte[] data)
    {
        if (_attachedPid <= 0 || data == null || data.Length == 0) return false;

        var size = data.Length;

        // Strategy 1: process_vm_writev
        try
        {
            fixed (byte* pBuf = data)
            {
                var local = new IOVec { Base = (IntPtr)pBuf, Length = (IntPtr)size };
                var remote = new IOVec { Base = (IntPtr)address, Length = (IntPtr)size };
                var res = process_vm_writev(_attachedPid, in local, 1, in remote, 1, 0);
                if (res.ToInt64() == size) return true;
            }
        }
        catch { }

        // Strategy 2: /proc/<pid>/mem
        try
        {
            var memPath = $"/proc/{_attachedPid}/mem";
            using var fs = new FileStream(memPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            fs.Seek((long)address, SeekOrigin.Begin);
            fs.Write(data, 0, size);
            return true;
        }
        catch { }

        return false;
    }

    public bool WriteFlag(string name, string type, string value, ulong absAddr)
    {
        var resolvedType = type.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(resolvedType) || resolvedType == "string")
        {
            if (name.StartsWith("FFlag", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("DFFlag", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("SFFlag", StringComparison.OrdinalIgnoreCase))
            {
                resolvedType = "bool";
            }
            else if (name.StartsWith("FInt", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("DFInt", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("SFInt", StringComparison.OrdinalIgnoreCase))
            {
                resolvedType = "int";
            }
            else if (name.StartsWith("FFloat", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("DFFloat", StringComparison.OrdinalIgnoreCase))
            {
                resolvedType = "float";
            }
        }

        byte[]? bytes = resolvedType switch
        {
            "bool" => [(value.Equals("true", StringComparison.OrdinalIgnoreCase) || value == "1" || (bool.TryParse(value, out var b) && b)) ? (byte)1 : (byte)0],
            "int" => BitConverter.GetBytes(int.TryParse(value, out var i) ? i : 0),
            "float" => BitConverter.GetBytes(float.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : 0f),
            _ => null
        };

        if (bytes is null) return false;
        return WriteMemory(absAddr, bytes);
    }

    public (int Written, int Skipped, int Locked) ApplyLiveFlags(IEnumerable<FastFlag> flags, bool dflockEnabled)
    {
        if (_attachedPid <= 0 || _baseAddress == 0) return (0, 0, 0);

        var written = 0;
        var skipped = 0;
        var lockTargets = new List<ulong>();

        foreach (var flag in flags)
        {
            if (!flag.Enabled) continue;
            var clean = CleanFlagName(flag.Name);

            if (_rvaOffsets.TryGetValue(clean, out var rva) || _rvaOffsets.TryGetValue(flag.Name, out rva))
            {
                var absAddr = _baseAddress + rva;
                if (WriteFlag(flag.Name, flag.Type, flag.Value, absAddr))
                {
                    written++;
                    lockTargets.Add(absAddr);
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

        var locked = 0;
        if (dflockEnabled && lockTargets.Count > 0)
        {
            locked = LockDynamicFlags(lockTargets);
        }

        return (written, skipped, locked);
    }

    public int LockDynamicFlags(IReadOnlyList<ulong> targetAddrs)
    {
        if (_attachedPid <= 0 || targetAddrs.Count == 0) return 0;

        var mapsPath = $"/proc/{_attachedPid}/maps";
        if (!File.Exists(mapsPath)) return 0;

        var targetSet = new HashSet<ulong>(targetAddrs);
        ulong minTarget = ulong.MaxValue;
        ulong maxTarget = 0;
        foreach (var addr in targetAddrs)
        {
            if (addr < minTarget) minTarget = addr;
            if (addr > maxTarget) maxTarget = addr;
        }

        var locked = 0;

        try
        {
            foreach (var line in File.ReadLines(mapsPath))
            {
                var lower = line.ToLowerInvariant();
                if (lower.Contains("[heap]") || (lower.Contains("rw-p") && !lower.Contains(".so")))
                {
                    var range = line.Split(' ')[0];
                    var parts = range.Split('-');
                    if (ulong.TryParse(parts[0], System.Globalization.NumberStyles.HexNumber, null, out var start) &&
                        ulong.TryParse(parts[1], System.Globalization.NumberStyles.HexNumber, null, out var end))
                    {
                        var regionSize = (int)Math.Min((long)end - (long)start, 8 * 1024 * 1024);
                        if (regionSize <= 0) continue;

                        var buf = ReadMemory(start, regionSize);
                        if (buf is not null && buf.Length >= 8)
                        {
                            var count = buf.Length / 8;
                            for (int i = 0; i < count; i++)
                            {
                                var ptr = BitConverter.ToUInt64(buf, i * 8);
                                if (ptr < minTarget || ptr > maxTarget) continue;

                                if (targetSet.Contains(ptr))
                                {
                                    var attrAddr = start + (ulong)(i * 8) - 0x10;
                                    if (attrAddr > 0x1000)
                                    {
                                        if (!_shadowTable.ContainsKey(attrAddr))
                                        {
                                            var orig = ReadMemory(attrAddr, 1);
                                            if (orig is not null && orig.Length > 0)
                                            {
                                                _shadowTable[attrAddr] = orig[0];
                                            }
                                        }

                                        if (WriteMemory(attrAddr, [0x01]))
                                        {
                                            locked++;
                                            _lockedAttrs.Add(attrAddr);
                                            _lockedValuePtrs.Add(ptr);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
        catch { }

        if (locked > 0)
        {
            _log.Info($"DF-Lock Linux: {locked} flags travadas no heap com sucesso (0x01 Patch e Shadow Table).");
        }
        return locked;
    }

    public void RevertAndClearAll(IEnumerable<FastFlag> flags)
    {
        if (_attachedPid > 0)
        {
            // 1. Revert 0x01 patch back to original byte using Shadow Table
            var unpatched = 0;
            foreach (var (attrAddr, origByte) in _shadowTable)
            {
                if (WriteMemory(attrAddr, [origByte]))
                {
                    unpatched++;
                }
            }
            if (unpatched > 0)
            {
                _log.Info($"DF-Lock Linux: {unpatched} atributo(s) restaurados do Shadow Table (0x01 revertido).");
            }
            _shadowTable.Clear();

            // 2. Revert static flag values in .data
            if (_baseAddress != 0)
            {
                var reverted = 0;
                foreach (var flag in flags)
                {
                    var clean = CleanFlagName(flag.Name);
                    if (_rvaOffsets.TryGetValue(clean, out var rva) || _rvaOffsets.TryGetValue(flag.Name, out rva))
                    {
                        var absAddr = _baseAddress + rva;
                        var defaultVal = (flag.Type.Equals("Bool", StringComparison.OrdinalIgnoreCase) ||
                                          flag.Name.StartsWith("FFlag", StringComparison.OrdinalIgnoreCase) ||
                                          flag.Name.StartsWith("DFFlag", StringComparison.OrdinalIgnoreCase)) ? "false" : "0";
                        if (WriteFlag(flag.Name, flag.Type, defaultVal, absAddr))
                        {
                            reverted++;
                        }
                    }
                }
                if (reverted > 0)
                {
                    _log.Info($"Memória Linux: {reverted} flag(s) restauradas para os padrões na RAM.");
                }
            }
        }

        _lockedAttrs.Clear();
        _lockedValuePtrs.Clear();
        _shadowTable.Clear();
    }

    public async Task LoadOffsetsAsync()
    {
        var urls = new[]
        {
            "https://noozy.app/api/offsets/FFlags.hpp",
            "https://noozy.app/api/offsets/hpp",
            "https://offsets.imtheo.lol/FFlags.hpp",
            "https://offsets.ntgetwritewatch.workers.dev/FFlags.hpp",
            "https://raw.githubusercontent.com/4anti/Roblox-Fastflag-Manager/main/data/FFlags.hpp"
        };

        foreach (var url in urls)
        {
            try
            {
                var body = await _http.GetStringAsync(url);
                if (!string.IsNullOrWhiteSpace(body) && body.Length > 10000 && !body.Contains("<!doctype html>", StringComparison.OrdinalIgnoreCase))
                {
                    var tempMap = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
                    var regex = new Regex(@"(?:inline\s+constexpr\s+)?uintptr_t\s+([A-Za-z0-9_]+)\s*=\s*0x([0-9a-fA-F]+)", RegexOptions.Compiled);
                    foreach (Match match in regex.Matches(body))
                    {
                        var name = match.Groups[1].Value;
                        var rvaHex = match.Groups[2].Value;
                        if (ulong.TryParse(rvaHex, System.Globalization.NumberStyles.HexNumber, null, out var rva))
                        {
                            var clean = CleanFlagName(name);
                            tempMap[clean] = rva;
                            tempMap[name] = rva;
                        }
                    }

                    if (tempMap.Count > 1000)
                    {
                        foreach (var (k, v) in tempMap) _rvaOffsets[k] = v;
                        _log.Info($"Memória Linux: {_rvaOffsets.Count / 2} offsets RVA sincronizados de {new Uri(url).Host}.");
                        return;
                    }
                }
            }
            catch { }
        }
    }

    private void LoadCachedOffsets()
    {
        try
        {
            if (File.Exists(AppPaths.OffsetsCacheFile))
            {
                var jsonText = File.ReadAllText(AppPaths.OffsetsCacheFile);
                using var doc = JsonDocument.Parse(jsonText);
                var target = doc.RootElement;
                if (target.ValueKind == JsonValueKind.Object)
                {
                    var count = 0;
                    foreach (var prop in target.EnumerateObject())
                    {
                        var s = prop.Value.GetString()?.TrimStart('0', 'x', 'X') ?? "";
                        if (ulong.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out var rva))
                        {
                            var clean = CleanFlagName(prop.Name);
                            _rvaOffsets[clean] = rva;
                            _rvaOffsets[prop.Name] = rva;
                            count++;
                        }
                    }
                    if (count > 100)
                    {
                        _log.Info($"Memória Linux: {count} RVAs carregados do cache local.");
                        return;
                    }
                }
            }

            var candidatePaths = new[]
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "src", "data", "FFlags_baseline.hpp"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "website", "data", "FFlags.hpp"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "FFlags.hpp"),
                Path.Combine(Directory.GetCurrentDirectory(), "website", "data", "FFlags.hpp"),
                Path.Combine(Directory.GetCurrentDirectory(), "src", "data", "FFlags_baseline.hpp")
            };

            foreach (var path in candidatePaths)
            {
                if (File.Exists(path))
                {
                    var content = File.ReadAllText(path);
                    var regex = new Regex(@"(?:inline\s+constexpr\s+)?uintptr_t\s+([A-Za-z0-9_]+)\s*=\s*0x([0-9a-fA-F]+)", RegexOptions.Compiled);
                    var count = 0;
                    foreach (Match match in regex.Matches(content))
                    {
                        var name = match.Groups[1].Value;
                        var rvaHex = match.Groups[2].Value;
                        if (ulong.TryParse(rvaHex, System.Globalization.NumberStyles.HexNumber, null, out var rva))
                        {
                            var clean = CleanFlagName(name);
                            _rvaOffsets[clean] = rva;
                            _rvaOffsets[name] = rva;
                            count++;
                        }
                    }
                    if (count > 100)
                    {
                        _log.Info($"Memória Linux: {count} RVAs carregados da baseline embutida ({Path.GetFileName(path)}).");
                        return;
                    }
                }
            }
        }
        catch { }
    }

    private static string CleanFlagName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;
        string[] prefixes = ["DFInt", "DFLog", "DFString", "DFFlag", "FInt", "FLog", "FString", "FFlag", "SFFlag", "SFInt", "SFString"];
        foreach (var p in prefixes)
        {
            if (name.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                return name[p.Length..];
        }
        return name;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _http.Dispose();
    }
}
