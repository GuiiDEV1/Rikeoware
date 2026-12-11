using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using Microsoft.Win32;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class TweaksView : UserControl
{
    private readonly AppServices _services;
    private readonly Action<string> _status;
    private bool _operationRunning;
    private string? _selectedCursorPath;
    private string? _selectedSoundPath;

    public TweaksView(AppServices services, Action<string> status)
    {
        _services = services;
        _status = status;
        InitializeComponent();
        FpsInput.Value = _services.Settings.Current.TargetFps;
    }

    private void ApplyEngine_Click(object sender, RoutedEventArgs e)
    {
        var preset = (GraphicsPresetInput.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Equilibrado";
        var renderer = (RendererInput.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Automático";
        var texture = ReadTag(TextureQualityInput, 2);
        var mesh = ReadTag(MeshQualityInput, 1500);
        var msaa = ReadTag(MsaaInput, 2);
        var fps = (int)Math.Round(FpsInput.Value ?? 240d);
        var result = _services.EngineSettings.Apply(
            preset, texture, mesh, msaa, renderer,
            PreserveDpiInput.IsChecked == true,
            GraySkyInput.IsChecked == true,
            ReducePostFxInput.IsChecked == true,
            fps);
        _status(result.Message);
    }

    private static int ReadTag(ComboBox combo, int fallback) =>
        int.TryParse((combo.SelectedItem as ComboBoxItem)?.Tag?.ToString(), out var value) ? value : fallback;

    private async void Potato_Click(object sender, RoutedEventArgs e) => await RunAssetOperationAsync(_services.Assets.ApplyPotatoTextures);
    private async void RestoreTextures_Click(object sender, RoutedEventArgs e) => await RunAssetOperationAsync(_services.Assets.RestoreTextures);

    private void CursorPresetInput_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ChooseCursorFileBtn == null) return;
        var tag = (CursorPresetInput.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        ChooseCursorFileBtn.Visibility = tag == "Custom" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void DeathSoundPresetInput_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ChooseSoundFileBtn == null) return;
        var tag = (DeathSoundPresetInput.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        ChooseSoundFileBtn.Visibility = tag == "Custom" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ChooseCursor_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Title = "Escolher imagem de cursor", Filter = "Imagens PNG (*.png)|*.png" };
        if (picker.ShowDialog() == true)
        {
            _selectedCursorPath = picker.FileName;
            _status($"Imagem de cursor selecionada: {Path.GetFileName(_selectedCursorPath)}");
        }
    }

    private async void ApplyCursorPreset_Click(object sender, RoutedEventArgs e)
    {
        var presetTag = (CursorPresetInput.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Roblox2013";
        var targetTag = (CursorTargetInput.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Both";

        var preset = presetTag switch
        {
            "Roblox2006" => CursorPreset.Roblox2006,
            "Roblox2013" => CursorPreset.Roblox2013,
            "CleanDot" => CursorPreset.CleanDot,
            "CleanCrosshair" => CursorPreset.CleanCrosshair,
            "Custom" => CursorPreset.Custom,
            _ => CursorPreset.Roblox2013
        };

        var target = targetTag switch
        {
            "Mouse" => CursorTarget.Mouse,
            "ShiftLock" => CursorTarget.ShiftLock,
            _ => CursorTarget.Both
        };

        if (preset == CursorPreset.Custom && (string.IsNullOrWhiteSpace(_selectedCursorPath) || !File.Exists(_selectedCursorPath)))
        {
            var picker = new OpenFileDialog { Title = "Escolher imagem de cursor personalizada", Filter = "Imagens PNG (*.png)|*.png" };
            if (picker.ShowDialog() != true) return;
            _selectedCursorPath = picker.FileName;
        }

        await RunAssetOperationAsync(() => _services.Assets.ApplyCursorPreset(preset, target, _selectedCursorPath));
    }

    private async void RestoreCursor_Click(object sender, RoutedEventArgs e) =>
        await RunAssetOperationAsync(_services.Assets.RestoreCursors);

    private void ChooseCustomSound_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog
        {
            Title = "Escolher som de morte",
            Filter = "Arquivos de áudio (*.ogg;*.wav;*.mp3)|*.ogg;*.wav;*.mp3|OGG Vorbis (*.ogg)|*.ogg|Wave (*.wav)|*.wav|MP3 (*.mp3)|*.mp3"
        };
        if (picker.ShowDialog() == true)
        {
            _selectedSoundPath = picker.FileName;
            _status($"Áudio de morte selecionado: {Path.GetFileName(_selectedSoundPath)}");
        }
    }

    private void PlaySoundPreview_Click(object sender, RoutedEventArgs e)
    {
        var presetTag = (DeathSoundPresetInput.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ClassicOof";
        var preset = presetTag == "Custom" ? DeathSoundPreset.Custom : DeathSoundPreset.ClassicOof;

        if (preset == DeathSoundPreset.Custom && (string.IsNullOrWhiteSpace(_selectedSoundPath) || !File.Exists(_selectedSoundPath)))
        {
            var picker = new OpenFileDialog
            {
                Title = "Escolher áudio para testar",
                Filter = "Arquivos de áudio (*.ogg;*.wav;*.mp3)|*.ogg;*.wav;*.mp3"
            };
            if (picker.ShowDialog() != true) return;
            _selectedSoundPath = picker.FileName;
        }

        _services.Assets.PlayDeathSoundPreview(preset, _selectedSoundPath);
        _status(preset == DeathSoundPreset.ClassicOof ? "Reproduzindo prévia do clássico 'OOF'..." : $"Reproduzindo prévia de {Path.GetFileName(_selectedSoundPath)}...");
    }

    private async void ApplyDeathSound_Click(object sender, RoutedEventArgs e)
    {
        var presetTag = (DeathSoundPresetInput.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ClassicOof";
        var preset = presetTag == "Custom" ? DeathSoundPreset.Custom : DeathSoundPreset.ClassicOof;

        if (preset == DeathSoundPreset.Custom && (string.IsNullOrWhiteSpace(_selectedSoundPath) || !File.Exists(_selectedSoundPath)))
        {
            var picker = new OpenFileDialog
            {
                Title = "Escolher áudio para aplicar como som de morte",
                Filter = "Arquivos de áudio (*.ogg;*.wav;*.mp3)|*.ogg;*.wav;*.mp3"
            };
            if (picker.ShowDialog() != true) return;
            _selectedSoundPath = picker.FileName;
        }

        await RunAssetOperationAsync(() => _services.Assets.ApplyDeathSound(preset, _selectedSoundPath));
    }

    private async void RestoreDeathSound_Click(object sender, RoutedEventArgs e) =>
        await RunAssetOperationAsync(_services.Assets.RestoreDeathSound);

    private async void ChooseFont_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Title = "Escolher fonte do Roblox", Filter = "Fontes (*.ttf;*.otf)|*.ttf;*.otf" };
        if (picker.ShowDialog() == true) await RunAssetOperationAsync(() => _services.Assets.ApplyFont(picker.FileName));
    }

    private async void RestoreFont_Click(object sender, RoutedEventArgs e) =>
        await RunAssetOperationAsync(_services.Assets.RestoreFonts);

    private void ApplyFps_Click(object sender, RoutedEventArgs e)
    {
        var fps = (int)Math.Round(FpsInput.Value ?? 240d);
        _services.Settings.Current.TargetFps = fps;
        _services.Settings.Current.FpsUnlockerEnabled = true;
        _services.Settings.Save();
        Report(_services.Fps.SetCap(fps, true));
    }

    private async void RestoreFps_Click(object sender, RoutedEventArgs e) =>
        await RunAssetOperationAsync(_services.Fps.RestoreWritable);

    private async Task RunAssetOperationAsync(Func<(bool Success, string Message)> operation)
    {
        if (_operationRunning) return;
        _operationRunning = true;
        try { Report(await Task.Run(operation)); }
        finally { _operationRunning = false; }
    }

    private void Report((bool Success, string Message) result) => _status(result.Message);
}
