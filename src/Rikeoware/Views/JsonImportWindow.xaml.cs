using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace Rikeoware.Views;

public partial class JsonImportWindow : Window
{
    public string JsonText { get; private set; } = string.Empty;

    public JsonImportWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => JsonInput.Focus();
    }

    private void SelectFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Selecionar FastFlags", Filter = "JSON (*.json)|*.json|Todos os arquivos (*.*)|*.*" };
        if (dialog.ShowDialog(this) != true) return;
        try { JsonInput.Text = File.ReadAllText(dialog.FileName); JsonInput.CaretIndex = JsonInput.Text.Length; }
        catch (Exception ex) { MessageBox.Show(this, $"Não foi possível ler o arquivo.\n\n{ex.Message}", "Importar FastFlags", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var text = JsonInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(text)) { MessageBox.Show(this, "Cole um JSON ou selecione um arquivo antes de importar.", "Importar FastFlags", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        try { using var _ = JsonDocument.Parse(text); }
        catch (JsonException ex) { MessageBox.Show(this, $"O JSON não é válido.\n\n{ex.Message}", "Importar FastFlags", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        JsonText = text;
        DialogResult = true;
    }
}
