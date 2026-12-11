using System.Windows;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class HistoryWindow : Window
{
    private readonly ChangeHistoryService _history;
    private readonly Action<string>? _status;

    public HistoryWindow(AppServices services, Action<string>? status = null)
    {
        InitializeComponent();
        LocalizationService.Apply(this, services.Settings.Current.Language);
        _history = services.History;
        _status = status;
        Loaded += (_, _) => Refresh();
    }

    private void Refresh()
    {
        var entries = _history.GetRecent();
        HistoryList.ItemsSource = entries;
        EmptyState.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (_history.GetRecent(1).Count == 0) return;
        if (MessageBox.Show(this, "Limpar todo o histórico de alterações?", "Histórico", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        _history.Clear();
        Refresh();
        _status?.Invoke("Histórico de alterações limpo.");
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
