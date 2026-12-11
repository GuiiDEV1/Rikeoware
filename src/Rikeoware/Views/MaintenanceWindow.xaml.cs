using System.Windows;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class MaintenanceWindow : Window
{
    private readonly AppServices _services;
    private readonly CleanupService _cleanup;
    private CleanupReport _report = new([]);

    public MaintenanceWindow(AppServices services)
    {
        _services = services;
        _cleanup = services.Cleanup;
        InitializeComponent();
        LocalizationService.Apply(this, _services.Settings.Current.Language);
        Loaded += async (_, _) => await ScanAsync();
    }

    private async void Scan_Click(object sender, RoutedEventArgs e) => await ScanAsync();

    private async Task ScanAsync()
    {
        ScanButton.IsEnabled = false; CleanButton.IsEnabled = false; SummaryText.Text = LocalizationService.Text("Analisando…", _services.Settings.Current.Language);
        _report = await _cleanup.ScanAsync();
        foreach (var item in _report.Items)
        {
            var label = FormatSize(item.Bytes);
            if (item.Name == "Logs do Roblox") RobloxLogsSize.Text = label;
            else if (item.Name == "Cache temporário") CacheSize.Text = label;
            else if (item.Name == "Logs do Rikeoware") NoozyLogsSize.Text = label;
            else if (item.Name == "Backups antigos") BackupsSize.Text = label;
        }
        SummaryText.Text = $"{_report.TotalFiles} {LocalizationService.Text("arquivos antigos encontrados", _services.Settings.Current.Language)}"; SizeText.Text = _report.SizeLabel;
        ScanButton.IsEnabled = true; CleanButton.IsEnabled = _report.TotalFiles > 0;
    }

    private async void Clean_Click(object sender, RoutedEventArgs e)
    {
        CleanButton.IsEnabled = false; ScanButton.IsEnabled = false;
        var days = int.TryParse((RetentionBox.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString(), out var value) ? value : 30;
        var result = await _cleanup.CleanAsync(new CleanupOptions { RetentionDays = days, RobloxLogs = RobloxLogsToggle.IsChecked == true, RobloxCache = CacheToggle.IsChecked == true, NoozyLogs = NoozyLogsToggle.IsChecked == true, Backups = BackupsToggle.IsChecked == true });
        SummaryText.Text = $"{result.TotalFiles} {LocalizationService.Text("arquivos removidos", _services.Settings.Current.Language)}"; SizeText.Text = FormatSize(result.TotalBytes);
        await ScanAsync();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private static string FormatSize(long bytes) => bytes >= 1024 * 1024 * 1024 ? $"{bytes / 1024d / 1024d / 1024d:0.0} GB" : bytes >= 1024 * 1024 ? $"{bytes / 1024d / 1024d:0.0} MB" : $"{bytes / 1024d:0} KB";
}
