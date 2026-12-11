using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class DiagnosticsWindow : Window
{
    private readonly DiagnosticsService _diagnostics;
    private readonly AppServices _services;
    private readonly Action<string>? _status;
    private IReadOnlyList<DiagnosticResult> _lastResults = [];

    public DiagnosticsWindow(AppServices services, Action<string>? status = null)
    {
        _services = services;
        _status = status;
        InitializeComponent();
        LocalizationService.Apply(this, _services.Settings.Current.Language);
        _diagnostics = new DiagnosticsService(services);
        Loaded += async (_, _) => await RunAsync();
    }

    private async void Run_Click(object sender, RoutedEventArgs e) => await RunAsync();

    private async Task RunAsync()
    {
        var lang = _services.Settings.Current.Language;
        RunButton.IsEnabled = false;
        SummaryText.Text = LocalizationService.Text("Verificando componentes…", lang);
        ResultsPanel.Children.Clear();
        var results = await _diagnostics.RunAsync();
        _lastResults = results;
        foreach (var result in results) ResultsPanel.Children.Add(CreateResultRow(result));
        var passed = results.Count(x => x.Status == DiagnosticStatus.Passed);
        var failed = results.Count(x => x.Status == DiagnosticStatus.Failed);
        SummaryText.Text = failed > 0
            ? $"{passed} {LocalizationService.Text("verificações concluídas", lang)} · {failed} {LocalizationService.Text("problema(s) encontrado(s)", lang)}"
            : $"{passed} {LocalizationService.Text("verificações concluídas", lang)} · {LocalizationService.Text("Nenhum problema crítico encontrado", lang)}";
        RunButton.IsEnabled = true;
    }

    private Border CreateResultRow(DiagnosticResult result)
    {
        var (color, glyph) = result.Status switch
        {
            DiagnosticStatus.Passed => ("#FF35C98A", "✓"),
            DiagnosticStatus.Failed => ("#FFE16A7A", "!"),
            _ => ("#FFF0B45B", "·")
        };
        var icon = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)!), VerticalAlignment = VerticalAlignment.Top };
        icon.Child = new TextBlock { Text = glyph, Foreground = Brushes.White, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var title = new TextBlock { Text = result.Name, FontSize = 13, FontWeight = FontWeights.SemiBold };
        var detail = new TextBlock { Text = result.Detail, FontSize = 11, Foreground = (Brush)FindResource("TextSecondaryBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
        var text = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        text.Children.Add(title); text.Children.Add(detail);
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(icon); Grid.SetColumn(text, 1); grid.Children.Add(text);
        return new Border { Background = new SolidColorBrush(Color.FromRgb(37, 41, 51)), BorderBrush = new SolidColorBrush(Color.FromRgb(51, 57, 71)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(13, 11, 13, 11), Margin = new Thickness(0, 0, 0, 8), Child = grid };
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        var outcome = await Task.Run(_services.Roblox.RestoreLatestFastFlags);
        _status?.Invoke(outcome.Message);
    }

    private async void Repair_Click(object sender, RoutedEventArgs e)
    {
        var buttonRef = sender as Button;
        if (buttonRef is not null) buttonRef.IsEnabled = false;
        try
        {
            var result = await _services.Repair.RepairAsync();
            _status?.Invoke(result.Message);
            await RunAsync();
        }
        finally
        {
            if (buttonRef is not null) buttonRef.IsEnabled = true;
        }
    }

    private void CopyReport_Click(object sender, RoutedEventArgs e)
    {
        var report = string.Join(Environment.NewLine, _lastResults.Select(x => $"[{x.Status}] {x.Name}: {x.Detail}"));
        if (string.IsNullOrWhiteSpace(report)) return;
        try { Clipboard.SetText($"Rikeoware - Diagnóstico{Environment.NewLine}{report}"); _status?.Invoke("Relatório de diagnóstico copiado."); }
        catch (Exception ex) { _services.Log.Warning($"Diagnóstico: não foi possível copiar o relatório ({ex.Message})."); }
    }
}
