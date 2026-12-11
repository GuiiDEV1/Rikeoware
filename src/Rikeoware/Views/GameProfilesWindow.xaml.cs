using System.Windows;
using System.Windows.Controls;
using Rikeoware.Models;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class GameProfilesWindow : Window
{
    private readonly AppServices _services;
    private RobloxLogState _state = new();
    private bool _operationRunning;
    public GameProfilesWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();
        LocalizationService.Apply(this, _services.Settings.Current.Language);
        Loaded += async (_, _) => await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        _state = await _services.RobloxLogs.ReadLatestAsync();
        SaveCurrentButton.IsEnabled = _state.IsActive && !string.IsNullOrWhiteSpace(_state.PlaceId);
        CurrentGameText.Text = SaveCurrentButton.IsEnabled ? $"Place {_state.PlaceId}" : "Nenhum jogo detectado";
        CurrentScopeText.Text = SaveCurrentButton.IsEnabled ? $"Universe {_state.UniverseId ?? "desconhecido"} · {_services.FastFlags.Flags.Count(x => x.Enabled)} flags ativas" : "Entre em uma experiência para criar um perfil.";
        ProfileList.ItemsSource = _services.GameProfiles.LoadAll();
    }

    private void Profile_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var profile = ProfileList.SelectedItem as GameProfile;
        SelectedName.Text = profile?.Name ?? "Selecione um perfil";
        SelectedDetails.Text = profile is null ? "" : $"{profile.ScopeLabel}\n{profile.Flags.Count} flags · atualizado {profile.UpdatedAt.ToLocalTime():dd/MM/yyyy HH:mm}";
        ApplyButton.IsEnabled = profile is not null;
        DeleteButton.IsEnabled = profile is not null;
        if (profile is not null) { NameBox.Text = profile.Name; DescriptionBox.Text = profile.Description; }
    }

    private void SaveCurrent_Click(object sender, RoutedEventArgs e)
    {
        NameBox.Text = string.IsNullOrWhiteSpace(NameBox.Text) ? $"Place {_state.PlaceId}" : NameBox.Text;
        CreateProfile();
    }

    private void Create_Click(object sender, RoutedEventArgs e) => CreateProfile();
    private void CreateProfile()
    {
        if (!_state.IsActive || string.IsNullOrWhiteSpace(_state.PlaceId)) { StatusText.Text = "Entre em um jogo antes de criar um perfil."; return; }
        var name = NameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name)) { StatusText.Text = "Informe um nome para o perfil."; NameBox.Focus(); return; }
        var existing = _services.GameProfiles.LoadAll().FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && (x.UniverseId == _state.UniverseId || x.PlaceId == _state.PlaceId));
        var profile = new GameProfile { Id = existing?.Id ?? Guid.NewGuid().ToString("N"), Name = name, Description = DescriptionBox.Text.Trim(), PlaceId = _state.PlaceId, UniverseId = _state.UniverseId, TargetFps = _services.Settings.Current.TargetFps, Flags = _services.FastFlags.Flags.Where(x => x.Enabled).ToDictionary(x => x.Name, x => x.Value, StringComparer.OrdinalIgnoreCase) };
        _services.GameProfiles.Save(profile); StatusText.Text = $"Perfil '{name}' salvo."; _ = RefreshAsync();
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (_operationRunning) return;
        if (ProfileList.SelectedItem is not GameProfile profile) return;
        _services.FastFlags.Replace(profile.Flags); _services.FastFlags.Save();
        _operationRunning = true;
        try
        {
            var values = _services.FastFlags.ActiveValues(_services.Settings.Current.BlockTelemetry);
            var models = _services.FastFlags.Flags.ToArray();
            var dfLock = _services.Settings.Current.DfLock;
            var autoBackup = _services.Settings.Current.AutoBackup;
            var safeMode = _services.Settings.Current.SafeMode;
            var result = await Task.Run(() => _services.Roblox.ApplyFastFlags(values, models, dfLock, autoBackup, safeMode));
            _services.GameProfiles.MarkApplied(_state); StatusText.Text = result.Message;
        }
        finally { _operationRunning = false; }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (ProfileList.SelectedItem is not GameProfile profile) return;
        if (MessageBox.Show(this, $"Excluir o perfil '{profile.Name}'?", "Perfis por jogo", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        _services.GameProfiles.Delete(profile); StatusText.Text = "Perfil excluído."; _ = RefreshAsync();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
