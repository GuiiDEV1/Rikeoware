using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Rikeoware.Services;

/// <summary>
/// Interface de leitura de memoria para desacoplar operacoes nativas e permitir testes unitarios deterministas.
/// </summary>
public interface IMemoryAccessor
{
    ulong BaseAddress { get; }
    byte[]? ReadBytes(ulong address, int size);
    ulong ReadUInt64(ulong address);
    uint ReadUInt32(ulong address);
    int ReadInt32(ulong address);
}

/// <summary>
/// Adaptador de leitura baseado em delegado.
/// </summary>
public sealed class DelegateMemoryAccessor : IMemoryAccessor
{
    private readonly ulong _baseAddress;
    private readonly Func<ulong, int, byte[]?> _readFunc;

    public ulong BaseAddress => _baseAddress;

    public DelegateMemoryAccessor(ulong baseAddress, Func<ulong, int, byte[]?> readFunc)
    {
        _baseAddress = baseAddress;
        _readFunc = readFunc;
    }

    public byte[]? ReadBytes(ulong address, int size) => _readFunc(address, size);

    public ulong ReadUInt64(ulong address)
    {
        var b = _readFunc(address, 8);
        return (b != null && b.Length == 8) ? BitConverter.ToUInt64(b, 0) : 0;
    }

    public uint ReadUInt32(ulong address)
    {
        var b = _readFunc(address, 4);
        return (b != null && b.Length == 4) ? BitConverter.ToUInt32(b, 0) : 0;
    }

    public int ReadInt32(ulong address)
    {
        var b = _readFunc(address, 4);
        return (b != null && b.Length == 4) ? BitConverter.ToInt32(b, 0) : 0;
    }
}

/// <summary>
/// Resultado estruturado do escaneamento AOB / memoria da tabela FFlagList do Roblox.
/// </summary>
public sealed class AobScanResult
{
    public bool Success { get; init; }
    public string Version { get; init; } = string.Empty;
    public ulong FFlagListRva { get; init; }
    public ulong ValueGetSetOffset { get; init; } = 0x30;
    public ulong FlagToValueOffset { get; init; } = AobScanService.DefaultToValueOffset;
    public Dictionary<string, ulong> Offsets { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public int NeighborRecovered { get; init; }
    public int UniqueFlagCount => Offsets.Count / 2;
    public double ElapsedMilliseconds { get; init; }
    public string ErrorMessage { get; init; } = string.Empty;
}

/// <summary>
/// Servico de escaneamento de memoria e extracao autonoma de offsets (RVAs) de FastFlags do Roblox.
/// Utiliza a assinatura estrutural do std::unordered_map da MSVC (Load Factor 0x3F800000 = 1.0f)
/// para resolver 100% dos offsets diretamente da memoria do processo no Day 0 de atualizacoes.
/// </summary>
public sealed class AobScanService
{
    private readonly LogService? _log;

    public const uint MsvcLoadFactorMarker = 0x3F800000; // float 1.0f
    public const ulong DefaultToFlagOffset = 0x30;
    public const ulong DefaultToValueOffset = 0x20;
    public const int DefaultScanChunkSize = 0x10000; // 64 KB

    /// <summary>
    /// Candidate offsets from the node's valueGetSet object to the static slot
    /// holding the flag value. The layout moved between client builds (0xC0 in
    /// older builds, 0x20 in current ones), so it is measured per process.
    /// </summary>
    public static readonly ulong[] ToValueCandidates = [0x20, 0xC0, 0x28, 0x18, 0x38, 0x48, 0x58, 0x68];

    public AobScanService(LogService? log = null)
    {
        _log = log;
    }

    /// <summary>
    /// Measures which candidate offset makes the sampled nodes resolve to
    /// pointers inside the executable image, and returns it. A stale fixed
    /// offset silently yields heap pointers, so this is the difference between
    /// resolving real RVAs and writing into random memory.
    /// </summary>
    public static ulong ResolveFlagToValueOffset(IMemoryAccessor mem, ulong mapContainerAddress, ulong fallback, int sampleNodes = 256)
    {
        var listHead = mem.ReadUInt64(mapContainerAddress + 0x8);
        if (listHead < 0x10000 || listHead > 0x00007FFFFFFFFFFF) return fallback;
        var listEnd = mem.ReadUInt64(listHead + 0x8);
        var node = mem.ReadUInt64(listHead);
        if (node == 0 || node < 0x10000) return fallback;

        var exeStart = mem.BaseAddress;
        var exeEnd = mem.BaseAddress + 0x30000000;
        var hits = new int[ToValueCandidates.Length];
        var samples = 0;

        while (node != 0 && node != listEnd && samples < sampleNodes)
        {
            samples++;
            var nodeBytes = mem.ReadBytes(node, 0x38);
            if (nodeBytes == null || nodeBytes.Length < 0x38) break;
            var next = BitConverter.ToUInt64(nodeBytes, 0);

            var valueGetSet = BitConverter.ToUInt64(nodeBytes, (int)DefaultToFlagOffset);
            if (valueGetSet > 0x10000 && valueGetSet < 0x00007FFFFFFFFFFF)
            {
                var block = mem.ReadBytes(valueGetSet, 0xD0);
                if (block != null && block.Length >= 0xD0)
                {
                    for (int c = 0; c < ToValueCandidates.Length; c++)
                    {
                        var ptr = BitConverter.ToUInt64(block, (int)ToValueCandidates[c]);
                        if (ptr >= exeStart && ptr < exeEnd) hits[c]++;
                    }
                }
            }

            if (next == 0 || next == node) break;
            node = next;
        }

        var best = -1;
        var bestIndex = -1;
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i] > best) { best = hits[i]; bestIndex = i; }
        }
        // Require a clear majority of sampled nodes to agree; a weak winner
        // means the map shape is unknown and a wrong offset would corrupt RAM.
        if (samples == 0 || bestIndex < 0 || best * 3 < samples) return fallback;
        return ToValueCandidates[bestIndex];
    }

    /// <summary>
    /// Escaneia o espaco de memoria de RobloxPlayerBeta.exe em busca da tabela FFlagList
    /// e extrai os RVAs de todas as flags registradas na engine.
    /// </summary>
    public AobScanResult ScanFastFlags(
        IMemoryAccessor mem,
        string version,
        ulong scanStartRva = 0x5000000,
        ulong scanEndRva = 0xB000000,
        int chunkSize = DefaultScanChunkSize,
        int minExpectedFlags = 50)
    {
        var sw = Stopwatch.StartNew();
        if (mem.BaseAddress == 0)
        {
            return new AobScanResult
            {
                Success = false,
                Version = version,
                ErrorMessage = "Endereco base do processo e nulo ou invalido."
            };
        }

        ulong fflagListRva = 0;
        ulong mapContainerAddress = 0;
        ulong detectedFlagToValue = DefaultToValueOffset;
        bool foundMap = false;

        var startAddr = mem.BaseAddress + scanStartRva;
        var endAddr = mem.BaseAddress + scanEndRva;

        // Fase 1: Varredura da secao de ponteiros buscando cabecalho de std::unordered_map
        for (ulong curr = startAddr; curr < endAddr; curr += (ulong)chunkSize)
        {
            if (foundMap) break;

            int bytesToRead = (int)Math.Min((ulong)chunkSize, endAddr - curr);
            var chunk = mem.ReadBytes(curr, bytesToRead);
            if (chunk == null || chunk.Length < 8) continue;

            int ptrCount = chunk.Length / 8;
            for (int i = 0; i < ptrCount; i++)
            {
                ulong maybeMap = BitConverter.ToUInt64(chunk, i * 8);
                if (maybeMap < 0x100000 || maybeMap > 0x00007FFFFFFFFFFF) continue;

                // O primeiro membro do std::unordered_map da MSVC e float _Max_load_factor = 1.0f (0x3F800000)
                uint marker = mem.ReadUInt32(maybeMap);
                if (marker != MsvcLoadFactorMarker) continue;

                // Offset +0x8 e o objeto std::list interno
                ulong mapStart = mem.ReadUInt64(maybeMap + 0x8);
                if (mapStart < 0x10000 || mapStart > 0x00007FFFFFFFFFFF) continue;

                ulong mapEnd = mem.ReadUInt64(mapStart + 0x8);
                ulong firstNode = mem.ReadUInt64(mapStart);
                if (firstNode < 0x10000 || firstNode > 0x00007FFFFFFFFFFF) continue;

                // Verificacao heuristica de sentinela: percorre primeiros nos buscando flag conhecida
                ulong probeNode = firstNode;
                int probeCount = 0;
                bool looksLegit = false;

                while (probeNode != 0 && probeNode != mapEnd && probeCount < 200)
                {
                    probeCount++;
                    var probeBytes = mem.ReadBytes(probeNode, 64);
                    if (probeBytes == null || probeBytes.Length < 64) break;

                    string? flagName = ParseStdStringFromBuffer(probeBytes, 0x10, mem);
                    if (!string.IsNullOrEmpty(flagName) && IsPlausibleFlagName(flagName))
                    {
                        looksLegit = true;

                        // Se encontrar BatchThumbnailMinWaitMs, descobre flagToValue dinamicamente
                        if (string.Equals(flagName, "BatchThumbnailMinWaitMs", StringComparison.OrdinalIgnoreCase))
                        {
                            ulong valueGetSet = BitConverter.ToUInt64(probeBytes, (int)DefaultToFlagOffset);
                            if (valueGetSet > 0x10000 && valueGetSet < 0x00007FFFFFFFFFFF)
                            {
                                for (ulong offset = 0; offset <= 0x300; offset += 8)
                                {
                                    ulong ptrVal = mem.ReadUInt64(valueGetSet + offset);
                                    if (ptrVal > 0x10000 && ptrVal < 0x00007FFFFFFFFFFF)
                                    {
                                        int intVal = mem.ReadInt32(ptrVal);
                                        if (intVal == 15)
                                        {
                                            detectedFlagToValue = offset;
                                            break;
                                        }
                                    }
                                }
                            }
                            foundMap = true;
                            break;
                        }
                    }

                    probeNode = BitConverter.ToUInt64(probeBytes, 0x00);
                }

                if (foundMap || (looksLegit && probeCount >= 10))
                {
                    foundMap = true;
                    mapContainerAddress = maybeMap;
                    fflagListRva = (curr + (ulong)(i * 8)) - mem.BaseAddress;
                    break;
                }
            }
        }

        if (!foundMap || mapContainerAddress == 0)
        {
            sw.Stop();
            return new AobScanResult
            {
                Success = false,
                Version = version,
                ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                ErrorMessage = "Tabela mestre FFlagList nao foi localizada no intervalo de memoria escaneado."
            };
        }

        detectedFlagToValue = ResolveFlagToValueOffset(mem, mapContainerAddress, detectedFlagToValue);

        // Fase 2: Extracao completa da lista encadeada de nos
        var (offsets, _) = EnumerateFlagMap(mem, mapContainerAddress, detectedFlagToValue, 60000, out var neighborRecovered);

        sw.Stop();
        bool success = minExpectedFlags <= 0 ? (offsets.Count > 0) : (offsets.Count >= (minExpectedFlags * 2));

        if (_log != null)
        {
            if (success)
            {
                var recoveredText = neighborRecovered > 0 ? $", {neighborRecovered} RVA(s) recuperados por vizinhanca" : string.Empty;
                _log.Info($"[AOB Scanner] Sucesso: {offsets.Count} flags extraidas em {sw.Elapsed.TotalMilliseconds:F1}ms (FFlagList RVA: 0x{fflagListRva:X}, ToValue: 0x{detectedFlagToValue:X}{recoveredText}).");
            }
            else
            {
                _log.Warning($"[AOB Scanner] Concluido com apenas {offsets.Count} flags identificadas (abaixo do limiar esperado).");
            }
        }

        return new AobScanResult
        {
            Success = success,
            Version = version,
            FFlagListRva = fflagListRva,
            ValueGetSetOffset = DefaultToFlagOffset,
            FlagToValueOffset = detectedFlagToValue,
            Offsets = offsets,
            NeighborRecovered = neighborRecovered,
            ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds
        };
    }

    public static (Dictionary<string, ulong> Offsets, int VisitedNodes) EnumerateFlagMap(
        IMemoryAccessor mem,
        ulong mapContainerAddress,
        ulong flagToValueOffset,
        int maxNodesToVisit = 60000) =>
        EnumerateFlagMap(mem, mapContainerAddress, flagToValueOffset, maxNodesToVisit, out _);

    /// <summary>
    /// Enumerates the live FFlagList map without the signature scan, using a
    /// previously resolved map container. Cheap enough to re-read whenever the
    /// engine registers flags lazily (e.g. after a place loads). Nodes whose
    /// static value pointer fails validation get a second chance through the
    /// neighborhood fallback (see <see cref="TryRecoverNeighborRva"/>).
    /// </summary>
    public static (Dictionary<string, ulong> Offsets, int VisitedNodes) EnumerateFlagMap(
        IMemoryAccessor mem,
        ulong mapContainerAddress,
        ulong flagToValueOffset,
        int maxNodesToVisit,
        out int neighborRecovered)
    {
        neighborRecovered = 0;
        var offsets = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
        ulong listHead = mem.ReadUInt64(mapContainerAddress + 0x8);
        if (listHead < 0x10000 || listHead > 0x00007FFFFFFFFFFF) return (offsets, 0);

        ulong listEnd = mem.ReadUInt64(listHead + 0x8);
        ulong currentNode = mem.ReadUInt64(listHead);
        if (currentNode == 0 || currentNode < 0x10000) currentNode = listHead;
        int visitedNodes = 0;
        int nodeIndex = 0;
        var anchors = new List<(int Index, ulong Rva)>();
        var unresolved = new List<(int Index, ulong ValueGetSet, string Name)>();

        while (currentNode != 0 && currentNode != listEnd && visitedNodes < maxNodesToVisit)
        {
            visitedNodes++;
            nodeIndex++;
            var nodeBytes = mem.ReadBytes(currentNode, 64);
            if (nodeBytes == null || nodeBytes.Length < 64)
            {
                currentNode = mem.ReadUInt64(currentNode);
                continue;
            }

            ulong nextNode = BitConverter.ToUInt64(nodeBytes, 0x00);
            string? name = ParseStdStringFromBuffer(nodeBytes, 0x10, mem);

            if (!string.IsNullOrEmpty(name) && IsPlausibleFlagName(name))
            {
                ulong valueGetSet = BitConverter.ToUInt64(nodeBytes, (int)DefaultToFlagOffset);
                if (valueGetSet > 0x10000 && valueGetSet < 0x00007FFFFFFFFFFF)
                {
                    ulong staticAddr = mem.ReadUInt64(valueGetSet + flagToValueOffset);
                    if (staticAddr > mem.BaseAddress && staticAddr < mem.BaseAddress + 0x30000000)
                    {
                        ulong rva = staticAddr - mem.BaseAddress;
                        if (rva > 0)
                        {
                            var clean = MemoryService.CleanFlagName(name);
                            offsets[clean] = rva;
                            offsets[name] = rva;
                            anchors.Add((nodeIndex, rva));
                        }
                        else
                        {
                            unresolved.Add((nodeIndex, valueGetSet, name));
                        }
                    }
                    else
                    {
                        unresolved.Add((nodeIndex, valueGetSet, name));
                    }
                }
            }

            if (nextNode == currentNode || nextNode == 0) break;
            currentNode = nextNode;
        }

        if (unresolved.Count > 0 && anchors.Count > 0)
        {
            foreach (var (index, valueGetSet, name) in unresolved)
            {
                if (TryRecoverNeighborRva(mem, valueGetSet, index, anchors, out var rva))
                {
                    var clean = MemoryService.CleanFlagName(name);
                    offsets[clean] = rva;
                    offsets[name] = rva;
                    neighborRecovered++;
                }
            }
        }

        return (offsets, visitedNodes);
    }

    /// <summary>
    /// Fallback for nodes whose value pointer does not validate with the
    /// measured offset: tries every candidate slot and keeps the pointer whose
    /// RVA is closest to the anchor RVAs of the surrounding nodes. Flags are
    /// registered together, so a recovered slot should land in the same
    /// neighborhood as its resolved neighbors; anything farther than 256MB is
    /// rejected instead of guessed.
    /// </summary>
    private static bool TryRecoverNeighborRva(
        IMemoryAccessor mem,
        ulong valueGetSet,
        int nodeIndex,
        List<(int Index, ulong Rva)> anchors,
        out ulong rva)
    {
        rva = 0;
        var block = mem.ReadBytes(valueGetSet, 0xD0);
        if (block == null || block.Length < 0xD0) return false;

        var anchorRva = FindNearestAnchorRva(anchors, nodeIndex);
        ulong bestRva = 0;
        ulong bestDistance = ulong.MaxValue;
        var inRange = 0;

        foreach (var candidate in ToValueCandidates)
        {
            if ((int)candidate + 8 > block.Length) continue;
            var ptr = BitConverter.ToUInt64(block, (int)candidate);
            if (ptr <= mem.BaseAddress || ptr >= mem.BaseAddress + 0x30000000) continue;
            var candidateRva = ptr - mem.BaseAddress;
            if (candidateRva == 0) continue;

            inRange++;
            var distance = anchorRva == 0
                ? 0UL
                : (candidateRva > anchorRva ? candidateRva - anchorRva : anchorRva - candidateRva);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestRva = candidateRva;
            }
        }

        if (inRange == 0) return false;
        if (anchorRva == 0 && inRange > 1) return false;
        const ulong maxNeighborDistance = 0x10000000; // 256 MB
        if (anchorRva != 0 && bestDistance > maxNeighborDistance) return false;

        rva = bestRva;
        return rva > 0;
    }

    private static ulong FindNearestAnchorRva(List<(int Index, ulong Rva)> anchors, int nodeIndex)
    {
        var lo = 0;
        var hi = anchors.Count - 1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (anchors[mid].Index < nodeIndex) lo = mid + 1;
            else if (anchors[mid].Index > nodeIndex) hi = mid - 1;
            else return anchors[mid].Rva;
        }

        // hi is the anchor before the node, lo the one after.
        var beforeIndex = hi >= 0 ? anchors[hi].Index : int.MinValue;
        var beforeRva = hi >= 0 ? anchors[hi].Rva : 0UL;
        var afterIndex = lo < anchors.Count ? anchors[lo].Index : int.MaxValue;
        var afterRva = lo < anchors.Count ? anchors[lo].Rva : 0UL;

        if (beforeRva == 0) return afterRva;
        if (afterRva == 0) return beforeRva;
        return (nodeIndex - beforeIndex) <= (afterIndex - nodeIndex) ? beforeRva : afterRva;
    }

    /// <summary>
    /// Extrai uma string C++ no layout da MSVC x64 a partir de um buffer lido de um no.
    /// Em MSVC x64 std::string:
    /// - 0x00..0x0F: Buffer de caracteres inline (SSO) ou ponteiro para heap (se Mysize >= 16)
    /// - 0x10..0x17: size_t Mysize (comprimento)
    /// - 0x18..0x1F: size_t Myres (capacidade)
    /// </summary>
    public static string? ParseStdStringFromBuffer(byte[] buffer, int offsetInNode, IMemoryAccessor mem)
    {
        if (buffer == null || buffer.Length < offsetInNode + 24) return null;

        int length = BitConverter.ToInt32(buffer, offsetInNode + 16);
        if (length <= 0 || length > 300) return null;

        if (length < 16)
        {
            // Small String Optimization: caracteres diretamente no buffer local
            int actualLen = 0;
            while (actualLen < length && actualLen < 16 && buffer[offsetInNode + actualLen] != 0)
            {
                actualLen++;
            }
            return Encoding.ASCII.GetString(buffer, offsetInNode, actualLen);
        }
        else
        {
            // String alocada no heap: ler ponteiro
            ulong strPtr = BitConverter.ToUInt64(buffer, offsetInNode);
            if (strPtr < 0x10000 || strPtr > 0x00007FFFFFFFFFFF) return null;

            var heapBytes = mem.ReadBytes(strPtr, length);
            if (heapBytes == null || heapBytes.Length == 0) return null;

            int actualLen = 0;
            while (actualLen < heapBytes.Length && heapBytes[actualLen] != 0)
            {
                actualLen++;
            }
            return Encoding.ASCII.GetString(heapBytes, 0, actualLen);
        }
    }

    /// <summary>
    /// Verifica se o identificador e um nome plausivel de flag da engine do Roblox.
    /// </summary>
    public static bool IsPlausibleFlagName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length < 3 || name.Length > 200)
            return false;

        foreach (char c in name)
        {
            if (!char.IsLetterOrDigit(c) && c != '_')
                return false;
        }

        return true;
    }

    /// <summary>
    /// Exporta o mapa de RVAs no formato cabecalho C++ FFlags.hpp para compatibilidade com o servidor web e RBXDumper.
    /// </summary>
    public static string ExportToHpp(string version, IReadOnlyDictionary<string, ulong> offsets, ulong fflagListRva = 0, ulong toValue = DefaultToValueOffset)
    {
        var sb = new StringBuilder();
        sb.AppendLine("#pragma once");
        sb.AppendLine("/* =============================================================");
        sb.AppendLine("/*                   Rikeoware Engine Offsets                  ");
        sb.AppendLine("/*                     https://noozy.app/api                    ");
        sb.AppendLine("/* -------------------------------------------------------------");
        sb.AppendLine("/*  Engine          : NoozyEngine Direct Memory Scanner         ");
        sb.AppendLine($"/*  Roblox Version  : {version}");
        sb.AppendLine($"/*  Total Offsets   : {offsets.Count}");
        sb.AppendLine($"/*  Generated At    : {DateTime.UtcNow:yyyy-MM-dd HH:mm UTC}");
        sb.AppendLine("/*  Platform        : Windows / x86_64");
        sb.AppendLine("/* =============================================================");
        sb.AppendLine("*/");
        sb.AppendLine();
        sb.AppendLine("#include <cstdint>");
        sb.AppendLine("#include <string>");
        sb.AppendLine("namespace FFlagOffsets {");
        sb.AppendLine($"    inline std::string ClientVersion = \"{version}\";");
        sb.AppendLine();
        sb.AppendLine("    namespace FFlagList {");
        sb.AppendLine($"         inline constexpr uintptr_t Pointer = 0x{fflagListRva:x};");
        sb.AppendLine("         inline constexpr uintptr_t ToFlag = 0x30;");
        sb.AppendLine($"         inline constexpr uintptr_t ToValue = 0x{toValue:x};");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    namespace FFlags {");

        var sortedKeys = new List<string>(offsets.Keys);
        sortedKeys.Sort(StringComparer.OrdinalIgnoreCase);

        var seenValues = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in sortedKeys)
        {
            if (seenValues.Add(key))
            {
                sb.AppendLine($"         inline constexpr uintptr_t {key} = 0x{offsets[key]:x};");
            }
        }

        sb.AppendLine("    }");
        sb.AppendLine("}");
        return sb.ToString();
    }
}
