using System.Diagnostics;
using System.Windows;
using Microsoft.Win32;
using Rikeoware.Models;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class SessionsWindow : Window
{
    private readonly SessionService _sessions;
    private readonly AppServices _services;
    public SessionsWindow(AppServices services)
    {
        _services = services;
        _sessions = services.Sessions;
        InitializeComponent();
        LocalizationService.Apply(this, _services.Settings.Current.Language);
        Loaded += (_, _) => Refresh();
    }

    private void Refresh()
    {
        var sessions = _sessions.GetRecent();
        SessionList.ItemsSource = sessions.Select(session => new VisibleSession(session, _services.Settings.Current.StreamingModeEnabled)).ToArray();
        EmptyState.Visibility = sessions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SummaryText.Text = sessions.Count == 0 ? "" : $"{sessions.Count} {LocalizationService.Text("sessões registradas", _services.Settings.Current.Language)}";
    }

    private void Rejoin_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: PlaySession session } || string.IsNullOrWhiteSpace(session.PlaceId)) return;
        var url = $"https://www.roblox.com/games/start?placeId={Uri.EscapeDataString(session.PlaceId)}";
        if (!string.IsNullOrWhiteSpace(session.JobId)) url += $"&gameInstanceId={Uri.EscapeDataString(session.JobId)}";
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Limpar todas as sessões registradas?", "Central de sessões", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        _sessions.Clear(); Refresh();
    }

    private void ExportReport_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "Relatório Markdown (*.md)|*.md|Arquivo de texto (*.txt)|*.txt", FileName = $"rikeoware-sessoes-{DateTime.Now:yyyyMMdd}.md", Title = "Exportar relatório de sessões" };
        if (dialog.ShowDialog(this) != true) return;
        try { _sessions.ExportReport(dialog.FileName, _services.Settings.Current.StreamingModeEnabled); MessageBox.Show(this, "Relatório exportado com sucesso.", "Central de sessões", MessageBoxButton.OK, MessageBoxImage.Information); }
        catch (Exception ex) { MessageBox.Show(this, $"Não foi possível exportar o relatório.\n\n{ex.Message}", "Central de sessões", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private sealed class VisibleSession
    {
        public PlaySession Session { get; }
        public string GameName => Session.GameName;
        public string DurationLabel => Session.DurationLabel;
        public string DateLabel => Session.DateLabel;
        public string ServerDisplay { get; }
        public string PlaceId { get; }

        public VisibleSession(PlaySession session, bool streamingModeEnabled)
        {
            Session = session;
            ServerDisplay = streamingModeEnabled ? "Servidor protegido" : session.ServerDisplay;
            PlaceId = streamingModeEnabled ? "••••" : session.PlaceId ?? "—";
        }
    }
}
