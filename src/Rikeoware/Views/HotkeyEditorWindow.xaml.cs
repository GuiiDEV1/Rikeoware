using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Rikeoware.Models;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class HotkeyEditorWindow : Window
{
    private readonly FastFlag _flag;
    private readonly HotkeyService _hotkeys;

    public HotkeyEditorWindow(FastFlag flag, HotkeyService hotkeys)
    {
        _flag = flag;
        _hotkeys = hotkeys;
        InitializeComponent();
        FlagTitle.Text = flag.Name;
        PrimaryBind.Text = flag.Bind ?? string.Empty;
        UnapplyBind.Text = flag.UnapplyBind ?? string.Empty;
        CycleStates.Text = string.Join(", ", flag.CycleStates);
        PulseEnabled.IsChecked = flag.PulseEnabled;
        PulseInterval.Text = flag.PulseIntervalMs.ToString(System.Globalization.CultureInfo.InvariantCulture);
        PulseReturnInterval.Text = flag.PulseReturnIntervalMs.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _hotkeys.SetInhibited(true);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!TryNormalizeBinding(PrimaryBind.Text, out var primary) || !TryNormalizeBinding(UnapplyBind.Text, out var unapply))
        {
            MessageBox.Show(this, "Use uma tecla ou combinação válida, como F6 ou Ctrl+Shift+F.", "Atalho inválido", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _flag.Bind = primary;
        _flag.UnapplyBind = unapply;
        _flag.CycleStates.Clear();
        _flag.CycleStates.AddRange(CycleStates.Text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Take(12));
        if (!int.TryParse(PulseInterval.Text, out var interval) || !int.TryParse(PulseReturnInterval.Text, out var returnInterval))
        {
            MessageBox.Show(this, "Informe um intervalo válido entre 1 e 5000 ms.", "Pulso automático", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _flag.PulseEnabled = PulseEnabled.IsChecked == true;
        _flag.PulseIntervalMs = Math.Clamp(interval, 1, 5000);
        _flag.PulseReturnIntervalMs = Math.Clamp(returnInterval, 1, 5000);
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) { DialogResult = false; Close(); }

    protected override void OnClosed(EventArgs e)
    {
        _hotkeys.SetInhibited(false);
        base.OnClosed(e);
    }

    private void CaptureBind_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag })
        {
            var box = BindBox(tag);
            box.Focus();
            Keyboard.Focus(box);
        }
    }

    private void ClearBind_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag }) BindBox(tag).Clear();
    }

    private void Bind_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox box) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
        {
            e.Handled = true;
            return;
        }

        var parts = new List<string>();
        var modifiers = Keyboard.Modifiers;
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(DisplayKey(key));
        var binding = string.Join("+", parts);
        if (HotkeyService.TryParseBinding(binding, out var canonical)) box.Text = canonical;
        e.Handled = true;
    }

    private TextBox BindBox(string tag) => tag.Equals("unapply", StringComparison.OrdinalIgnoreCase) ? UnapplyBind : PrimaryBind;

    private static bool TryNormalizeBinding(string? value, out string? normalized)
    {
        if (string.IsNullOrWhiteSpace(value)) { normalized = null; return true; }
        if (HotkeyService.TryParseBinding(value, out var canonical)) { normalized = canonical; return true; }
        normalized = null;
        return false;
    }

    private static string DisplayKey(Key key) => key switch
    {
        Key.D0 => "0", Key.D1 => "1", Key.D2 => "2", Key.D3 => "3", Key.D4 => "4",
        Key.D5 => "5", Key.D6 => "6", Key.D7 => "7", Key.D8 => "8", Key.D9 => "9",
        Key.OemPlus => "OemPlus", Key.OemMinus => "OemMinus", _ => key.ToString()
    };
}
