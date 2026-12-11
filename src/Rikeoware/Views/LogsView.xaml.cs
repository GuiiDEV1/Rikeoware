using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class LogsView : UserControl
{
    private readonly AppServices _services;
    private readonly DispatcherTimer _privacyRefreshTimer = new();

    public LogsView(AppServices services)
    {
        _services = services;
        InitializeComponent();
        UpdateRefreshInterval();
        _privacyRefreshTimer.Tick += (_, _) => RefreshVisibleEntries();
        RefreshVisibleEntries();
        Loaded += (_, _) => { UpdateRefreshInterval(); RefreshVisibleEntries(); _privacyRefreshTimer.Start(); };
        Unloaded += (_, _) => _privacyRefreshTimer.Stop();
    }

    private IEnumerable<string> AccountNames => _services.Accounts.GetAll().SelectMany(account => new[] { account.Label, account.Username, account.DisplayName });

    private void UpdateRefreshInterval() => _privacyRefreshTimer.Interval = _services.Settings.Current.StreamingModeEnabled
        ? TimeSpan.FromSeconds(10)
        : TimeSpan.FromSeconds(2);

    public void RefreshVisibleEntries() => LogList.ItemsSource = _services.Log.Entries.Select(x => new VisibleLogEntry(PrivacyMaskService.Mask(x.Display, _services.Settings.Current.StreamingModeEnabled, AccountNames))).ToArray();

    private void Clear_Click(object sender, RoutedEventArgs e) => _services.Log.Entries.Clear();

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var lines = _services.Log.Entries.Select(x => PrivacyMaskService.Mask(x.Display, _services.Settings.Current.StreamingModeEnabled, AccountNames));
            var text = string.Join(Environment.NewLine, lines);
            if (string.IsNullOrWhiteSpace(text)) return;

            // Robust retry loop to prevent OpenClipboard 0x800401D0 errors
            for (int i = 0; i < 10; i++)
            {
                try
                {
                    Clipboard.SetDataObject(text, true);
                    _services.Log.Info("Logs copiados com sucesso para a área de transferência!");
                    return;
                }
                catch (COMException)
                {
                    Thread.Sleep(40);
                }
                catch (Exception)
                {
                    Thread.Sleep(40);
                }
            }

            // Fallback
            Clipboard.SetText(text);
            _services.Log.Info("Logs copiados para a área de transferência!");
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Erro ao acessar a área de transferência do Windows: {ex.Message}");
        }
    }

    private void OpenSessionLogs_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            AppPaths.EnsureCreated();
            var dir = AppPaths.SessionLogsDirectory;
            if (Directory.Exists(dir))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = dir,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Falha ao abrir pasta de sessoes: {ex.Message}");
        }
    }

    private void CopyLatestAudit_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var auditContent = _services.SessionAudit.GetLatestSessionContent();
            if (string.IsNullOrWhiteSpace(auditContent))
            {
                _services.Log.Warning("Nenhuma auditoria de sessao encontrada.");
                return;
            }

            for (int i = 0; i < 10; i++)
            {
                try
                {
                    Clipboard.SetDataObject(auditContent, true);
                    _services.Log.Info("Auditoria da sessao copiada para a area de transferencia!");
                    return;
                }
                catch (COMException)
                {
                    Thread.Sleep(40);
                }
                catch (Exception)
                {
                    Thread.Sleep(40);
                }
            }

            Clipboard.SetText(auditContent);
            _services.Log.Info("Auditoria da sessao copiada para a area de transferencia!");
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Erro ao copiar auditoria de sessao: {ex.Message}");
        }
    }

    private void AiDiagnose_Click(object sender, RoutedEventArgs e)
    {
        var privacy = _services.Settings.Current.StreamingModeEnabled;
        var robloxTail = PrivacyMaskService.Mask(_services.RobloxLogs.GetRecentLogTail(35), privacy, AccountNames);
        var sessionTail = string.Join("\n", _services.Log.Entries.TakeLast(25).Select(x => PrivacyMaskService.Mask(x.Display, privacy, AccountNames)));
        var prompt = "Analise os registros recentes do Roblox e da sessão atual para identificar gargalos, causas de crash, erros de conexão ou instabilidades e recomende as correções:\n\n=== LOG DO ROBLOX ===\n" + (string.IsNullOrWhiteSpace(robloxTail) ? "Sem registros recentes do Roblox." : robloxTail) + "\n\n=== EVENTOS DO RIKEOWARE ===\n" + sessionTail;
        if (Window.GetWindow(this) is MainWindow main)
        {
            main.OpenNoozyAiWithPrompt(prompt);
        }
    }

    private sealed record VisibleLogEntry(string Display);
}
