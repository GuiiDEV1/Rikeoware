using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class SessionAuditTests
{
    [Fact]
    public void SessionAuditService_CreatesHeaderAndActiveFlagInventory()
    {
        using var log = new LogService();
        var audit = new SessionAuditService(log);

        var flags = new List<FastFlag>
        {
            new() { Name = "DFIntCanHideGuiGroupId", Value = "32380007", Type = "Int", Enabled = true },
            new() { Name = "FFlagDebugDisplayFPS", Value = "True", Type = "Bool", Enabled = true },
            new() { Name = "DisabledFlagTest", Value = "123", Type = "Int", Enabled = false }
        };

        var offsets = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase)
        {
            ["DFIntCanHideGuiGroupId"] = 0x1A2B3C,
            ["FFlagDebugDisplayFPS"] = 0x4D5E6F
        };

        const int pid = 12345;
        const ulong baseAddr = 0x7FF700000000;

        audit.StartSession(
            pid,
            baseAddr,
            "version-test-guid",
            "offsets-v1.0",
            "HeapImmunity",
            flags,
            offsets,
            initialAccount: "TestUser",
            initialUserId: 987654321
        );

        Assert.True(audit.IsSessionActive);
        var sessionFile = audit.CurrentSessionFile;
        Assert.NotNull(sessionFile);
        Assert.True(File.Exists(sessionFile));

        var content = File.ReadAllText(sessionFile, Encoding.UTF8);

        Assert.Contains("[AUDIT:SESSION_START]", content);
        Assert.Contains("PID: 12345", content);
        Assert.Contains("0x7FF700000000", content);
        Assert.Contains("version-test-guid", content);
        Assert.Contains("offsets-v1.0", content);
        Assert.Contains("HeapImmunity", content);
        Assert.Contains("TestUser (UserId: 987654321)", content);

        Assert.Contains("[AUDIT:INVENTARIO_FLAGS_ATIVAS] (TOTAL: 2)", content);
        Assert.Contains("[AUDIT:FLAG] DFIntCanHideGuiGroupId | Tipo: Int | Valor: 32380007 | Modo: RAM+DFLock | RVA: +0x001A2B3C | Endereco: 0x7FF7001A2B3C", content);
        Assert.Contains("[AUDIT:FLAG] FFlagDebugDisplayFPS | Tipo: Bool | Valor: True | Modo: RAM | RVA: +0x004D5E6F | Endereco: 0x7FF7004D5E6F", content);
        Assert.DoesNotContain("DisabledFlagTest", content);

        audit.EndSession(0);
        Assert.False(audit.IsSessionActive);
    }

    [Fact]
    public void SessionAuditService_RecordsMutationsAndConnectionTimeline()
    {
        using var log = new LogService();
        var audit = new SessionAuditService(log);

        var flags = new List<FastFlag>
        {
            new() { Name = "FFlagSim", Value = "True", Type = "Bool", Enabled = true }
        };

        audit.StartSession(9999, 0x140000000, "v1", "o1", "Watchdog", flags);

        audit.UpdateConnectionInfo("18927149", "job-uuid-abcd-1234", "128.116.45.10:60000", "GamerPro", 112233);
        audit.RecordHotkeyMutation("Numpad1", 0x61, "FFlagSim", "True", "False", "RAM+JSON");
        audit.RecordHotkeyPulse("X", 0x58, "FFlagQuickTurn", 200, 50);
        audit.RecordHotkeyUnapply("F10", 0x79, "FFlagSim");
        audit.RecordWatchdogEnforce(3, 1);

        var sessionFile = audit.CurrentSessionFile!;
        var content = File.ReadAllText(sessionFile, Encoding.UTF8);

        Assert.Contains("[AUDIT:SERVER_CONNECT] PlaceId: 18927149 | JobId: job-uuid-abcd-1234 | Servidor: 128.116.45.10:60000 | Conta: GamerPro (UserId: 112233)", content);
        Assert.Contains("[AUDIT:HOTKEY_TRIGGER] Tecla: Numpad1 (VK: 0x61) | Flag: FFlagSim | Mutacao: True -> False | Destino: RAM+JSON", content);
        Assert.Contains("[AUDIT:HOTKEY_PULSE]   Tecla: X (VK: 0x58) | Flag: FFlagQuickTurn pulso (200ms + retorno 50ms).", content);
        Assert.Contains("[AUDIT:HOTKEY_UNAPPLY] Tecla: F10 (VK: 0x79) | Flag: FFlagSim desativada.", content);
        Assert.Contains("[AUDIT:WATCHDOG_CHECK] 3 flags reescritas, 1 retravadas no Heap.", content);

        audit.EndSession(0);
    }

    [Fact]
    public void SessionAuditService_GeneratesSha256SealAndMirrorsLatest()
    {
        using var log = new LogService();
        var audit = new SessionAuditService(log);

        audit.StartSession(7777, 0x7FF710000000, "vTest", "oTest", "Hybrid", Array.Empty<FastFlag>());

        var sessionFile = audit.CurrentSessionFile!;
        audit.EndSession(0);

        var fileContent = File.ReadAllText(sessionFile, Encoding.UTF8);

        Assert.Contains("[AUDIT:SESSION_END]    Roblox encerrado (PID: 7777", fileContent);
        Assert.Contains("[AUDIT:INTEGRIDADE]", fileContent);
        Assert.Contains("Assinatura SHA-256:", fileContent);
        Assert.Contains("Status:             SESSAO_FINALIZADA_AUTENTICA", fileContent);

        // Verify mirror file
        Assert.True(File.Exists(AppPaths.LatestSessionLogFile));
        var mirrorContent = File.ReadAllText(AppPaths.LatestSessionLogFile, Encoding.UTF8);
        Assert.Equal(fileContent, mirrorContent);

        // Verify service read helper
        var latestText = audit.GetLatestSessionContent();
        Assert.NotNull(latestText);
        Assert.Equal(fileContent, latestText);
    }

    [Fact]
    public void SessionAuditService_RecordsLiveFlagRemovalsAndToggles()
    {
        using var log = new LogService();
        var audit = new SessionAuditService(log);

        audit.StartSession(5555, 0x7FF720000000, "vLive", "oLive", "HeapImmunity", Array.Empty<FastFlag>());

        audit.RecordFlagToggled("DFIntCanHideGuiGroupId", false, "UI/Tabela");
        audit.RecordFlagRemoved("FFlagDebugDisplayFPS", "UI/Gerenciador");
        audit.RecordFlagAdded("DFIntNewTest", "50", "Int", true, "UI/Gerenciador");
        audit.RecordFlagMutation("DFIntNewTest", "100", "UI/Edicao");
        audit.RecordManualApply(5, "Manual/Painel");

        var sessionFile = audit.CurrentSessionFile!;
        var content = File.ReadAllText(sessionFile, Encoding.UTF8);

        Assert.Contains("[AUDIT:FLAG_TOGGLE]     Flag: DFIntCanHideGuiGroupId alterada para Desabilitada | Origem: UI/Tabela", content);
        Assert.Contains("[AUDIT:FLAG_REMOVED]    Flag: FFlagDebugDisplayFPS removida da lista ativa | Origem: UI/Gerenciador", content);
        Assert.Contains("[AUDIT:FLAG_ADDED]      Flag: DFIntNewTest (Int) = '50' adicionada (Habilitada) | Origem: UI/Gerenciador", content);
        Assert.Contains("[AUDIT:FLAG_MUTATION]   Flag: DFIntNewTest teve valor alterado para '100' | Origem: UI/Edicao", content);
        Assert.Contains("[AUDIT:MANUAL_APPLY]    5 flags ativas reaplicadas em tempo de execucao | Origem: Manual/Painel", content);

        // Verify mirror was updated immediately in real time
        var mirror = File.ReadAllText(AppPaths.LatestSessionLogFile, Encoding.UTF8);
        Assert.Contains("[AUDIT:FLAG_REMOVED]", mirror);

        audit.EndSession(0);
    }
}
