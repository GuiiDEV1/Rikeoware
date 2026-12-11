using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class SessionAuditService
{
    private readonly LogService _log;
    private readonly object _gate = new();
    private ActiveSessionContext? _activeSession;

    public bool IsSessionActive
    {
        get { lock (_gate) return _activeSession != null; }
    }

    public string? CurrentSessionFile
    {
        get { lock (_gate) return _activeSession?.FilePath; }
    }

    public SessionAuditService(LogService log)
    {
        _log = log;
    }

    public void StartSession(
        int pid,
        ulong baseAddress,
        string? robloxVersion,
        string? offsetsVersion,
        string persistenceMode,
        IEnumerable<FastFlag> flags,
        IReadOnlyDictionary<string, ulong>? rvaOffsets = null,
        string? initialPlaceId = null,
        string? initialJobId = null,
        string? initialServer = null,
        string? initialAccount = null,
        long? initialUserId = null)
    {
        lock (_gate)
        {
            if (_activeSession != null && _activeSession.Pid == pid)
            {
                return;
            }

            if (_activeSession != null)
            {
                EndSessionInternal(0);
            }

            AppPaths.EnsureCreated();
            var startTime = DateTime.UtcNow;
            var localStart = startTime.ToLocalTime();
            var fileName = $"sessao_{localStart:yyyy-MM-dd_HH-mm-ss}.txt";
            var filePath = Path.Combine(AppPaths.SessionLogsDirectory, fileName);

            var activeFlags = flags.Where(f => f.Enabled).ToList();
            var sb = new StringBuilder();
            sb.AppendLine("================================================================================");
            sb.AppendLine("                    RIKEOWARE - AUDITORIA TECNICA DE SESSAO");
            sb.AppendLine("================================================================================");
            sb.AppendLine();
            sb.AppendLine("[AUDIT:SESSION_START]");
            sb.AppendLine($"Timestamp (UTC): {startTime:yyyy-MM-ddTHH:mm:ss.fffZ}");
            sb.AppendLine($"Timestamp Local: {localStart:dd/MM/yyyy HH:mm:ss.fff}");
            sb.AppendLine($"Processo:        RobloxPlayerBeta.exe (PID: {pid})");
            sb.AppendLine($"Base Address:    0x{baseAddress:X}");
            sb.AppendLine($"Roblox Version:  {(string.IsNullOrWhiteSpace(robloxVersion) ? "Nao identificada" : robloxVersion)}");
            sb.AppendLine($"Offsets Version: {(string.IsNullOrWhiteSpace(offsetsVersion) ? "Nao identificada" : offsetsVersion)} (Offsets carregados: {rvaOffsets?.Count ?? 0})");
            sb.AppendLine($"Modo Injecao:    {persistenceMode}");
            sb.AppendLine($"Account:         {(string.IsNullOrWhiteSpace(initialAccount) ? "Aguardando identificacao..." : initialAccount + (initialUserId.HasValue ? $" (UserId: {initialUserId})" : ""))}");
            sb.AppendLine($"PlaceId:         {(string.IsNullOrWhiteSpace(initialPlaceId) ? "Aguardando conexao..." : initialPlaceId)}");
            sb.AppendLine($"JobId:           {(string.IsNullOrWhiteSpace(initialJobId) ? "Aguardando conexao..." : initialJobId)}");
            sb.AppendLine($"Server Endpoint: {(string.IsNullOrWhiteSpace(initialServer) ? "Aguardando conexao..." : initialServer)}");
            sb.AppendLine();
            sb.AppendLine("--------------------------------------------------------------------------------");
            sb.AppendLine($"[AUDIT:INVENTARIO_FLAGS_ATIVAS] (TOTAL: {activeFlags.Count})");
            sb.AppendLine("--------------------------------------------------------------------------------");

            foreach (var flag in activeFlags)
            {
                var clean = MemoryService.CleanFlagName(flag.Name);
                ulong rva = 0;
                var hasRva = rvaOffsets != null && (rvaOffsets.TryGetValue(clean, out rva) || rvaOffsets.TryGetValue(flag.Name, out rva));
                var rvaFormatted = hasRva ? $"+0x{rva:X8}" : "N/A";
                var absAddr = (hasRva && baseAddress > 0) ? $"0x{baseAddress + rva:X}" : "N/A";

                string mode;
                if (persistenceMode.Equals("JsonOnly", StringComparison.OrdinalIgnoreCase))
                {
                    mode = "JSON";
                }
                else if (hasRva && baseAddress > 0)
                {
                    var isDynamic = MemoryService.IsDynamicFlag(flag.Name);
                    mode = isDynamic && (persistenceMode.Contains("Heap", StringComparison.OrdinalIgnoreCase) || persistenceMode.Contains("Hybrid", StringComparison.OrdinalIgnoreCase))
                        ? "RAM+DFLock"
                        : "RAM";
                }
                else
                {
                    mode = "JSON";
                }

                sb.AppendLine($"[AUDIT:FLAG] {flag.Name} | Tipo: {flag.Type} | Valor: {flag.Value} | Modo: {mode} | RVA: {rvaFormatted} | Endereco: {absAddr}");
            }

            sb.AppendLine();
            sb.AppendLine("--------------------------------------------------------------------------------");
            sb.AppendLine("[AUDIT:RUNTIME_TIMELINE_MUTACOES]");
            sb.AppendLine("--------------------------------------------------------------------------------");
            sb.AppendLine($"{localStart:HH:mm:ss.fff}  [AUDIT:BOOT_APPLY]     {activeFlags.Count} flags ativas processadas para PID {pid}.");

            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
            try { File.Copy(filePath, AppPaths.LatestSessionLogFile, true); } catch { }

            _activeSession = new ActiveSessionContext
            {
                Pid = pid,
                BaseAddress = baseAddress,
                RobloxVersion = robloxVersion,
                OffsetsVersion = offsetsVersion,
                PersistenceMode = persistenceMode,
                StartTimeUtc = startTime,
                FilePath = filePath,
                PlaceId = initialPlaceId,
                JobId = initialJobId,
                ServerEndpoint = initialServer,
                AccountName = initialAccount,
                UserId = initialUserId
            };

            _log.Info($"[AUDIT] Nova sessao iniciada (PID {pid}, Arquivo: {fileName}).");
        }
    }

    public void UpdateConnectionInfo(string? placeId, string? jobId, string? serverEndpoint, string? accountName = null, long? userId = null)
    {
        lock (_gate)
        {
            if (_activeSession == null) return;

            var changed = false;
            var now = DateTime.UtcNow.ToLocalTime();

            if (!string.IsNullOrWhiteSpace(placeId) && !string.Equals(_activeSession.PlaceId, placeId, StringComparison.OrdinalIgnoreCase))
            {
                _activeSession.PlaceId = placeId;
                changed = true;
            }
            if (!string.IsNullOrWhiteSpace(jobId) && !string.Equals(_activeSession.JobId, jobId, StringComparison.OrdinalIgnoreCase))
            {
                _activeSession.JobId = jobId;
                changed = true;
            }
            if (!string.IsNullOrWhiteSpace(serverEndpoint) && !string.Equals(_activeSession.ServerEndpoint, serverEndpoint, StringComparison.OrdinalIgnoreCase))
            {
                _activeSession.ServerEndpoint = serverEndpoint;
                changed = true;
            }
            if (!string.IsNullOrWhiteSpace(accountName) && !string.Equals(_activeSession.AccountName, accountName, StringComparison.OrdinalIgnoreCase))
            {
                _activeSession.AccountName = accountName;
                _activeSession.UserId = userId;
                changed = true;
            }

            if (changed && File.Exists(_activeSession.FilePath))
            {
                var accountDisplay = _activeSession.AccountName ?? "Nao informada";
                if (_activeSession.UserId.HasValue) accountDisplay += $" (UserId: {_activeSession.UserId})";

                var line = $"{now:HH:mm:ss.fff}  [AUDIT:SERVER_CONNECT] PlaceId: {_activeSession.PlaceId ?? "N/A"} | JobId: {_activeSession.JobId ?? "N/A"} | Servidor: {_activeSession.ServerEndpoint ?? "N/A"} | Conta: {accountDisplay}";
                AppendTimelineLine(_activeSession.FilePath, line);
            }
        }
    }

    public void RecordHotkeyMutation(string keyName, int vkCode, string flagName, string oldValue, string newValue, string target)
    {
        lock (_gate)
        {
            if (_activeSession == null || !File.Exists(_activeSession.FilePath)) return;
            var now = DateTime.UtcNow.ToLocalTime();
            var line = $"{now:HH:mm:ss.fff}  [AUDIT:HOTKEY_TRIGGER] Tecla: {keyName} (VK: 0x{vkCode:X2}) | Flag: {flagName} | Mutacao: {oldValue} -> {newValue} | Destino: {target}";
            AppendTimelineLine(_activeSession.FilePath, line);
        }
    }

    public void RecordHotkeyUnapply(string keyName, int vkCode, string flagName)
    {
        lock (_gate)
        {
            if (_activeSession == null || !File.Exists(_activeSession.FilePath)) return;
            var now = DateTime.UtcNow.ToLocalTime();
            var line = $"{now:HH:mm:ss.fff}  [AUDIT:HOTKEY_UNAPPLY] Tecla: {keyName} (VK: 0x{vkCode:X2}) | Flag: {flagName} desativada.";
            AppendTimelineLine(_activeSession.FilePath, line);
        }
    }

    public void RecordHotkeyPulse(string keyName, int vkCode, string flagName, int pulseMs, int returnMs)
    {
        lock (_gate)
        {
            if (_activeSession == null || !File.Exists(_activeSession.FilePath)) return;
            var now = DateTime.UtcNow.ToLocalTime();
            var line = $"{now:HH:mm:ss.fff}  [AUDIT:HOTKEY_PULSE]   Tecla: {keyName} (VK: 0x{vkCode:X2}) | Flag: {flagName} pulso ({pulseMs}ms + retorno {returnMs}ms).";
            AppendTimelineLine(_activeSession.FilePath, line);
        }
    }

    public void RecordWatchdogEnforce(int rewritten, int relocked)
    {
        lock (_gate)
        {
            if (_activeSession == null || !File.Exists(_activeSession.FilePath)) return;
            var now = DateTime.UtcNow.ToLocalTime();
            var line = $"{now:HH:mm:ss.fff}  [AUDIT:WATCHDOG_CHECK] {rewritten} flags reescritas, {relocked} retravadas no Heap.";
            AppendTimelineLine(_activeSession.FilePath, line);
        }
    }

    public void RecordFlagToggled(string flagName, bool enabled, string source = "UI")
    {
        lock (_gate)
        {
            if (_activeSession == null || !File.Exists(_activeSession.FilePath)) return;
            var now = DateTime.UtcNow.ToLocalTime();
            var status = enabled ? "Habilitada" : "Desabilitada";
            var line = $"{now:HH:mm:ss.fff}  [AUDIT:FLAG_TOGGLE]     Flag: {flagName} alterada para {status} | Origem: {source}";
            AppendTimelineLine(_activeSession.FilePath, line);
        }
    }

    public void RecordFlagRemoved(string flagName, string source = "UI")
    {
        lock (_gate)
        {
            if (_activeSession == null || !File.Exists(_activeSession.FilePath)) return;
            var now = DateTime.UtcNow.ToLocalTime();
            var line = $"{now:HH:mm:ss.fff}  [AUDIT:FLAG_REMOVED]    Flag: {flagName} removida da lista ativa | Origem: {source}";
            AppendTimelineLine(_activeSession.FilePath, line);
        }
    }

    public void RecordFlagAdded(string flagName, string value, string type, bool enabled, string source = "UI")
    {
        lock (_gate)
        {
            if (_activeSession == null || !File.Exists(_activeSession.FilePath)) return;
            var now = DateTime.UtcNow.ToLocalTime();
            var status = enabled ? "Habilitada" : "Desabilitada";
            var line = $"{now:HH:mm:ss.fff}  [AUDIT:FLAG_ADDED]      Flag: {flagName} ({type}) = '{value}' adicionada ({status}) | Origem: {source}";
            AppendTimelineLine(_activeSession.FilePath, line);
        }
    }

    public void RecordFlagMutation(string flagName, string newValue, string source = "UI")
    {
        lock (_gate)
        {
            if (_activeSession == null || !File.Exists(_activeSession.FilePath)) return;
            var now = DateTime.UtcNow.ToLocalTime();
            var line = $"{now:HH:mm:ss.fff}  [AUDIT:FLAG_MUTATION]   Flag: {flagName} teve valor alterado para '{newValue}' | Origem: {source}";
            AppendTimelineLine(_activeSession.FilePath, line);
        }
    }

    public void RecordManualApply(int activeCount, string source = "Painel")
    {
        lock (_gate)
        {
            if (_activeSession == null || !File.Exists(_activeSession.FilePath)) return;
            var now = DateTime.UtcNow.ToLocalTime();
            var line = $"{now:HH:mm:ss.fff}  [AUDIT:MANUAL_APPLY]    {activeCount} flags ativas reaplicadas em tempo de execucao | Origem: {source}";
            AppendTimelineLine(_activeSession.FilePath, line);
        }
    }

    public void RecordAllFlagsCleared(string source = "UI")
    {
        lock (_gate)
        {
            if (_activeSession == null || !File.Exists(_activeSession.FilePath)) return;
            var now = DateTime.UtcNow.ToLocalTime();
            var line = $"{now:HH:mm:ss.fff}  [AUDIT:FLAGS_CLEARED]   Todas as FastFlags foram excluidas/limpas | Origem: {source}";
            AppendTimelineLine(_activeSession.FilePath, line);
        }
    }

    public void EndSession(int exitCode = 0)
    {
        lock (_gate)
        {
            EndSessionInternal(exitCode);
        }
    }

    private void EndSessionInternal(int exitCode)
    {
        if (_activeSession == null) return;

        try
        {
            var filePath = _activeSession.FilePath;
            if (File.Exists(filePath))
            {
                var endTime = DateTime.UtcNow;
                var duration = endTime - _activeSession.StartTimeUtc;
                var now = endTime.ToLocalTime();

                var endLine = $"{now:HH:mm:ss.fff}  [AUDIT:SESSION_END]    Roblox encerrado (PID: {_activeSession.Pid}, Duracao: {duration:hh\\:mm\\:ss\\.fff}, ExitCode: {exitCode}).";
                AppendTimelineLine(filePath, endLine);

                // Compute SHA-256 integrity hash of entire log content before sealing
                var currentBytes = File.ReadAllBytes(filePath);
                using var sha = SHA256.Create();
                var hashBytes = sha.ComputeHash(currentBytes);
                var hashHex = Convert.ToHexString(hashBytes).ToLowerInvariant();

                var sealSb = new StringBuilder();
                sealSb.AppendLine();
                sealSb.AppendLine("--------------------------------------------------------------------------------");
                sealSb.AppendLine("[AUDIT:INTEGRIDADE]");
                sealSb.AppendLine("--------------------------------------------------------------------------------");
                sealSb.AppendLine($"Assinatura SHA-256: {hashHex}");
                sealSb.AppendLine("Status:             SESSAO_FINALIZADA_AUTENTICA");
                sealSb.AppendLine("================================================================================");
                sealSb.AppendLine();

                File.AppendAllText(filePath, sealSb.ToString(), Encoding.UTF8);

                // Update latest session mirror
                try
                {
                    File.Copy(filePath, AppPaths.LatestSessionLogFile, true);
                }
                catch { /* Mirroring should never interrupt app operations */ }

                _log.Info($"[AUDIT] Sessao finalizada ({duration:hh\\:mm\\:ss}). Auditoria salva em {Path.GetFileName(filePath)} (SHA-256: {hashHex[..12]}...).");
            }
        }
        catch (Exception ex)
        {
            _log.Warning($"[AUDIT] Falha ao finalizar auditoria de sessao: {ex.Message}");
        }
        finally
        {
            _activeSession = null;
        }
    }

    public string? GetLatestSessionContent()
    {
        try
        {
            if (File.Exists(AppPaths.LatestSessionLogFile))
                return File.ReadAllText(AppPaths.LatestSessionLogFile, Encoding.UTF8);

            var newest = Directory.EnumerateFiles(AppPaths.SessionLogsDirectory, "sessao_*.txt")
                .Select(f => new FileInfo(f))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            if (newest != null && File.Exists(newest.FullName))
                return File.ReadAllText(newest.FullName, Encoding.UTF8);
        }
        catch { }
        return null;
    }

    private static void AppendTimelineLine(string filePath, string line)
    {
        try
        {
            File.AppendAllText(filePath, line + Environment.NewLine, Encoding.UTF8);
            try
            {
                File.Copy(filePath, AppPaths.LatestSessionLogFile, true);
            }
            catch { }
        }
        catch { }
    }

    private sealed class ActiveSessionContext
    {
        public required int Pid { get; init; }
        public required ulong BaseAddress { get; init; }
        public string? RobloxVersion { get; init; }
        public string? OffsetsVersion { get; init; }
        public required string PersistenceMode { get; init; }
        public required DateTime StartTimeUtc { get; init; }
        public required string FilePath { get; init; }
        public string? PlaceId { get; set; }
        public string? JobId { get; set; }
        public string? ServerEndpoint { get; set; }
        public string? AccountName { get; set; }
        public long? UserId { get; set; }
    }
}
