using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using Rikeoware.Models;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class PresetsView : UserControl
{
    private readonly AppServices _services; private readonly Action<string> _status;
    private bool _suppressVisibilityChange;
    private bool _operationRunning;
    public PresetsView(AppServices services, Action<string> status)
    {
        _services = services; _status = status; InitializeComponent();
        ReloadPresets();
    }

    private void PresetsLayout_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var stacked = ActualWidth > 0 && ActualWidth < 900;
        Grid.SetRow(PresetListPanel, 0);
        Grid.SetColumn(PresetListPanel, 0);
        Grid.SetColumnSpan(PresetListPanel, stacked ? 2 : 1);
        PresetListPanel.Margin = stacked ? new Thickness(0, 0, 0, 12) : new Thickness(0, 0, 12, 0);

        Grid.SetRow(PresetDetailsPanel, stacked ? 1 : 0);
        Grid.SetColumn(PresetDetailsPanel, stacked ? 0 : 1);
        Grid.SetColumnSpan(PresetDetailsPanel, stacked ? 2 : 1);
    }

    private void ReloadPresets(Preset? select = null)
    {
        var presets = _services.Presets.LoadAll().OrderByDescending(x => x.IsFavorite).ThenBy(x => x.Name).ToList();
        PresetList.ItemsSource = presets;
        if (select is not null)
            PresetList.SelectedItem = presets.FirstOrDefault(x => x.IsCustom && x.Name.Equals(select.Name, StringComparison.OrdinalIgnoreCase));
    }

    private void PresetList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PresetList.SelectedItem is not Preset preset)
        {
            DetailsTitle.Text = "Selecione um preset";
            DetailsText.Text = "Os FastFlags do preset podem ser ajustados depois na aba FastFlags.";
            FlagTotal.Text = string.Empty;
            DeleteCustomButton.IsEnabled = false;
            EditPresetButton.IsEnabled = false;
            SharePresetButton.IsEnabled = false;
            // No selected preset means the form is ready to create one.
            VisibilityBox.IsEnabled = true;
            return;
        }
        DetailsTitle.Text = preset.Name;
        DetailsText.Text = string.IsNullOrWhiteSpace(preset.Description) ? "Preset salvo pelo usuário." : preset.Description;
        FlagTotal.Text = $"{preset.Flags.Count} FastFlags serão adicionadas";
        DeleteCustomButton.IsEnabled = preset.IsCustom;
        EditPresetButton.IsEnabled = true;
        SharePresetButton.IsEnabled = true;
        _suppressVisibilityChange = true;
        // Built-in presets can still be shared explicitly, but a copy created from one
        // starts private so nothing is published without the user's choice.
        VisibilityBox.SelectedIndex = preset.IsCustom && preset.IsPublic ? 1 : 0;
        VisibilityBox.IsEnabled = preset.IsCustom;
        _suppressVisibilityChange = false;
        if (preset.IsCustom)
        {
            PresetNameInput.Text = preset.Name;
            PresetDescriptionInput.Text = preset.Description;
        }
        else
        {
            PresetNameInput.Clear();
            PresetDescriptionInput.Clear();
        }
    }

    private void Visibility_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressVisibilityChange || PresetList.SelectedItem is not Preset preset || !preset.IsCustom || !VisibilityBox.IsEnabled) return;
        if (VisibilityBox.SelectedItem is not ComboBoxItem item) return;
        var isPublic = string.Equals(item.Tag?.ToString(), "public", StringComparison.OrdinalIgnoreCase);
        if (preset.IsPublic == isPublic) return;
        if (_services.Presets.SetVisibility(preset, isPublic))
            _status(isPublic ? "Preset agora é público e pode gerar um link." : "Preset privado: ele fica somente neste PC.");
    }

    private void Favorite_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: Preset preset }) return;
        _services.Presets.ToggleFavorite(preset);
        ReloadPresets(preset);
        _status(preset.IsFavorite ? $"'{preset.Name}' adicionado aos favoritos." : $"'{preset.Name}' removido dos favoritos.");
    }
    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (_operationRunning) return;
        if (PresetList.SelectedItem is not Preset preset) { _status("Selecione um preset para aplicar."); return; }
        _services.FastFlags.Replace(preset.Flags);
        _services.FastFlags.Save();
        _operationRunning = true;
        try
        {
            var values = _services.FastFlags.ActiveValues(_services.Settings.Current.BlockTelemetry);
            var models = _services.FastFlags.Flags.ToArray();
            var dfLock = _services.Settings.Current.DfLock;
            var autoBackup = _services.Settings.Current.AutoBackup;
            var safeMode = _services.Settings.Current.SafeMode;
            var result = await Task.Run(() => _services.Roblox.ApplyFastFlags(values, models, dfLock, autoBackup, safeMode));
            _status($"{preset.Name}: {result.Message}");
        }
        finally { _operationRunning = false; }
    }

    private void SaveCustom_Click(object sender, RoutedEventArgs e)
    {
        var name = PresetNameInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(name)) { _status("Dê um nome ao preset antes de salvar."); PresetNameInput.Focus(); return; }
        var flags = _services.FastFlags.Flags
            .Where(flag => flag.Enabled && !string.IsNullOrWhiteSpace(flag.Name))
            .GroupBy(flag => flag.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.First().Name, group => group.First().Value, StringComparer.OrdinalIgnoreCase);
        if (flags.Count == 0) { _status("Não há FastFlags ativas para salvar neste preset."); return; }

        var existing = _services.Presets.LoadAll().FirstOrDefault(x => x.IsCustom && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var preset = new Preset
        {
            Id = existing?.Id,
            Name = name,
            Description = PresetDescriptionInput.Text.Trim(),
            Flags = flags,
            IsCustom = true,
            IsPublic = VisibilityBox.SelectedItem is ComboBoxItem item && string.Equals(item.Tag?.ToString(), "public", StringComparison.OrdinalIgnoreCase),
            Icon = "✦"
        };
        _services.Presets.SaveCustom(preset);
        ReloadPresets(preset);
        _status($"Preset '{name}' salvo com {flags.Count} FastFlags.");
    }

    private void EditPreset_Click(object sender, RoutedEventArgs e)
    {
        if (PresetList.SelectedItem is not Preset preset) { _status("Selecione um preset para editar."); return; }
        _services.FastFlags.Replace(preset.Flags);
        _services.FastFlags.Save();
        PresetNameInput.Text = preset.IsCustom ? preset.Name : $"{preset.Name} (Personalizado)";
        PresetDescriptionInput.Text = preset.Description;
        DeleteCustomButton.IsEnabled = preset.IsCustom;
        _status($"'{preset.Name}' carregado na aba FastFlags. Ajuste os valores e volte aqui para salvar.");
    }

    private void GameProfiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new GameProfilesWindow(_services) { Owner = Window.GetWindow(this) };
        dialog.ShowDialog();
    }

    private async void SharePreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button) button.IsEnabled = false;
        try
        {
            if (PresetList.SelectedItem is not Preset preset) { _status("Selecione um preset para compartilhar."); return; }
            if (preset.IsCustom && !preset.IsPublic)
            {
                _status("Este preset está privado. Altere a visibilidade para Público antes de compartilhar.");
                return;
            }
            var result = await _services.PresetShare.UploadAsync(preset);
            if (!result.Success || string.IsNullOrWhiteSpace(result.Link)) { _status(result.Message); return; }
            try { Clipboard.SetText(result.Link); } catch { }
            _status(result.Message);
            MessageBox.Show(Window.GetWindow(this), $"Link copiado para a área de transferência:\n\n{result.Link}", "Preset compartilhado", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        finally
        {
            if (PresetList.SelectedItem is Preset) SharePresetButton.IsEnabled = true;
        }
    }

    private void DeleteCustom_Click(object sender, RoutedEventArgs e)
    {
        if (PresetList.SelectedItem is not Preset preset || !preset.IsCustom) { _status("Selecione um preset pessoal para excluir."); return; }
        var answer = MessageBox.Show($"Excluir o preset pessoal '{preset.Name}'?", "Excluir preset", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;
        if (_services.Presets.DeleteCustom(preset))
        {
            ReloadPresets();
            DetailsTitle.Text = "Selecione um preset";
            DetailsText.Text = "Os FastFlags do preset podem ser ajustados depois na aba FastFlags.";
            FlagTotal.Text = string.Empty;
            PresetNameInput.Clear(); PresetDescriptionInput.Clear(); DeleteCustomButton.IsEnabled = false; EditPresetButton.IsEnabled = false;
            SharePresetButton.IsEnabled = false; VisibilityBox.SelectedIndex = 0; VisibilityBox.IsEnabled = true;
            _status($"Preset '{preset.Name}' excluído.");
        }
    }
}
