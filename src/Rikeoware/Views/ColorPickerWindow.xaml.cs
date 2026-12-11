using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Rikeoware.Views;

public partial class ColorPickerWindow : Window
{
    private bool _ready;
    private string _editingTag = "accent";
    public string AccentColor { get; private set; }
    public string PrimaryColor { get; private set; }
    public string SecondaryColor { get; private set; }

    public ColorPickerWindow(string accent, string primary, string secondary)
    {
        AccentColor = accent; PrimaryColor = primary; SecondaryColor = secondary;
        InitializeComponent();
        TargetColorCombo.SelectedIndex = 0;
        _ready = true;
        _editingTag = CurrentTargetTag();
        UpdateEditor();
        if (Application.Current?.Resources["AccentBrush"] is Brush accentBrush) ApplyButton.Background = accentBrush;
        if (Application.Current?.Resources["AccentForegroundBrush"] is Brush accentForeground) ApplyButton.Foreground = accentForeground;
    }

    private void TargetColor_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;

        // SelectionChanged runs after the new item is selected. Commit the
        // value using the field that was being edited before switching.
        CommitCurrent(_editingTag);
        _editingTag = CurrentTargetTag();
        UpdateEditor();
    }

    private string CurrentTargetTag() =>
        (TargetColorCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "accent";

    private void UpdateEditor()
    {
        var value = (TargetColorCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() switch
        {
            "primary" => PrimaryColor,
            "secondary" => SecondaryColor,
            _ => AccentColor
        };
        HexBox.Text = value;
        UpdateSwatch(value);
        ErrorText.Text = string.Empty;
    }

    private void Hex_TextChanged(object sender, TextChangedEventArgs e) { if (_ready) UpdateSwatch(HexBox.Text); }

    private void Palette_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string color }) HexBox.Text = color;
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        CommitCurrent(_editingTag);
        if (!TryNormalize(AccentColor, out var accent) || !TryNormalize(PrimaryColor, out var primary) || !TryNormalize(SecondaryColor, out var secondary))
        {
            ErrorText.Text = "Uma das cores não é válida. Use o formato #RRGGBB, por exemplo #8B73F6.";
            return;
        }
        AccentColor = accent; PrimaryColor = primary; SecondaryColor = secondary;
        DialogResult = true;
    }

    private void CommitCurrent(string? targetTag = null)
    {
        var value = HexBox.Text.Trim();
        switch (targetTag ?? CurrentTargetTag())
        {
            case "primary": PrimaryColor = value; break;
            case "secondary": SecondaryColor = value; break;
            default: AccentColor = value; break;
        }
    }

    private void UpdateSwatch(string? value)
    {
        if (!TryNormalize(value, out var normalized) || string.IsNullOrWhiteSpace(normalized))
        {
            PreviewSwatch.Background = Brushes.Transparent;
            return;
        }

        PreviewSwatch.Background = ColorConverter.ConvertFromString(normalized) is Color color
            ? new SolidColorBrush(color)
            : Brushes.Transparent;
    }

    private static bool TryNormalize(string? value, out string normalized)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length == 0) { normalized = string.Empty; return true; }
        if (!text.StartsWith('#')) text = "#" + text;
        if (text.Length == 7) text = "#FF" + text[1..];
        if (text.Length != 9 || text.Skip(1).Any(c => !Uri.IsHexDigit(c)) || ColorConverter.ConvertFromString(text) is not Color)
        { normalized = string.Empty; return false; }
        normalized = text.ToUpperInvariant();
        return true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
