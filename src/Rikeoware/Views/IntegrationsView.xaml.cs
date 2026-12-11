using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Rikeoware.Models;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class IntegrationsView : UserControl
{
    private readonly AppServices _services;
    private readonly Action<string> _status;
    private readonly DispatcherTimer _farmTimer;
    private bool _ready;

    public IntegrationsView(AppServices services, Action<string> status)
    {
        _services = services;
        _status = status;
        InitializeComponent();

        var settings = _services.Settings.Current;
        DiscordToggle.IsChecked = settings.DiscordPresenceEnabled;
        RegionToggle.IsChecked = settings.RegionTrackingEnabled;
        MultiInstanceToggle.IsChecked = settings.MultiInstanceEnabled;
        InterceptToggle.IsChecked = settings.InterceptRobloxLaunches;
        RefreshInterceptStatus();

        // Modo Fazenda options
        FarmToggle.IsChecked = settings.FarmModeEnabled;
        FarmAutoRejoinToggle.IsChecked = settings.FarmAutoRejoin;
        FarmExactServerToggle.IsChecked = settings.FarmRejoinExactServer;
        FarmAntiAfkToggle.IsChecked = settings.FarmAntiAfk;
        FarmThrottlingToggle.IsChecked = settings.FarmSmartThrottling;
        FarmPreferLowPingToggle.IsChecked = settings.FarmPreferLowPingServers;
        FarmMaxPingInput.Text = settings.FarmMaxAcceptablePingMs.ToString();

        _services.Region.LocationChanged += RegionChanged;
        _services.FarmMode.StateChanged += FarmStateChanged;

        _farmTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _farmTimer.Tick += (s, e) => RefreshFarmUptime();
        _farmTimer.Start();

        _ready = true;
        _ = RefreshStatusAsync();
        RefreshFarmStatus();
    }

    private void Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _services.Settings.Current.DiscordPresenceEnabled = DiscordToggle.IsChecked == true;
        _services.Settings.Current.RegionTrackingEnabled = RegionToggle.IsChecked == true;
        _services.Settings.Current.MultiInstanceEnabled = MultiInstanceToggle.IsChecked == true;
        _services.MultiInstance.SetEnabled(_services.Settings.Current.MultiInstanceEnabled);
        _services.Settings.Save();
        _status("Preferências de integrações salvas.");
        _ = RefreshStatusAsync();
    }

    private void InterceptChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        var enabled = InterceptToggle.IsChecked == true;
        _services.Settings.Current.InterceptRobloxLaunches = enabled;
        _services.Settings.Save();
        RobloxAuthService.InterceptLaunches = enabled;
        var applied = enabled
            ? RobloxProtocolInterceptor.Apply(_services.Log)
            : RobloxProtocolInterceptor.Restore(_services.Log);
        _status(enabled
            ? (applied ? "Links do Roblox agora abrem pelo Rikeoware com suas FastFlags." : "Não foi possível registrar o interceptador de links.")
            : (applied ? "Links do Roblox voltaram a abrir direto pelo Player." : "Não foi possível restaurar o registro roblox-player."));
        RefreshInterceptStatus();
    }

    private void RefreshInterceptStatus()
    {
        if (InterceptStatus is null) return;
        InterceptStatus.Text = RobloxProtocolInterceptor.IsRikeowareOwned()
            ? "● roblox-player aponta para o Rikeoware"
            : "○ roblox-player aponta para o Roblox Player";
    }

    private void FarmChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        var enabled = FarmToggle.IsChecked == true;
        _services.FarmMode.SetEnabled(enabled);
        _status(enabled ? "Modo Fazenda ativado com sucesso!" : "Modo Fazenda pausado.");
        RefreshFarmStatus();
    }

    private void FarmOptionChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        var settings = _services.Settings.Current;
        settings.FarmAutoRejoin = FarmAutoRejoinToggle.IsChecked == true;
        settings.FarmRejoinExactServer = FarmExactServerToggle.IsChecked == true;
        settings.FarmAntiAfk = FarmAntiAfkToggle.IsChecked == true;
        settings.FarmSmartThrottling = FarmThrottlingToggle.IsChecked == true;
        settings.FarmPreferLowPingServers = FarmPreferLowPingToggle.IsChecked == true;
        settings.FarmMaxAcceptablePingMs = ParseFarmMaxPing(settings.FarmMaxAcceptablePingMs);
        _services.Settings.Save();
        _status("Opções do Modo Fazenda salvas.");
        RefreshFarmStatus();
    }

    private void FarmMaxPing_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        var settings = _services.Settings.Current;
        settings.FarmMaxAcceptablePingMs = ParseFarmMaxPing(settings.FarmMaxAcceptablePingMs);
        FarmMaxPingInput.Text = settings.FarmMaxAcceptablePingMs.ToString();
        _services.Settings.Save();
        _status("Limite de ping do Auto-Hop salvo.");
    }

    private int ParseFarmMaxPing(int fallback)
    {
        return int.TryParse(FarmMaxPingInput.Text, out var value)
            ? Math.Clamp(value, 1, 1000)
            : fallback;
    }

    private void FarmStateChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(RefreshFarmStatus));
    }

    private void RefreshFarmStatus()
    {
        var farm = _services.FarmMode;
        FarmStatusText.Text = farm.StatusMessage;
        FarmRejoinsText.Text = $"Reconexões: {farm.ReconnectCount}";
        RefreshFarmUptime();

        if (farm.IsEnabled)
        {
            FarmStatusText.Foreground = (System.Windows.Media.Brush)FindResource("SuccessBrush");
            FarmSubstatusText.Text = !string.IsNullOrWhiteSpace(farm.CurrentPlaceId)
                ? $"Monitorando ativamente o jogo atual. Em caso de queda ou crash, o Rikeoware entrará de volta automaticamente."
                : "Aguardando você entrar em qualquer jogo no Roblox para iniciar a vigilância contínua.";
        }
        else
        {
            FarmStatusText.Foreground = (System.Windows.Media.Brush)FindResource("TextSecondaryBrush");
            FarmSubstatusText.Text = "O Modo Fazenda está desativado. Ative a chave acima para monitorar e reconectar sem precisar de Remote Desktop.";
        }
    }

    private void RefreshFarmUptime()
    {
        if (_services.FarmMode.IsEnabled)
        {
            var duration = _services.FarmMode.FarmDuration;
            FarmUptimeText.Text = $"Tempo: {duration:hh\\:mm\\:ss}";
        }
        else
        {
            FarmUptimeText.Text = "Tempo: 00:00:00";
        }
    }

    private async void TestRejoin_Click(object sender, RoutedEventArgs e)
    {
        _status("Modo Fazenda: solicitando teste de reconexão...");
        await _services.FarmMode.TriggerManualRejoinAsync();
    }

    private void ResetFarmCounters_Click(object sender, RoutedEventArgs e)
    {
        _services.FarmMode.ResetCounters();
        _status("Contadores do Modo Fazenda zerados com sucesso.");
        RefreshFarmStatus();
    }

    private void RegionChanged(object? sender, ServerLocation location) => Dispatcher.BeginInvoke(new Action(() => _ = RefreshStatusAsync()));

    private async Task RefreshStatusAsync()
    {
        DiscordStatus.Text = _services.Discord.IsConnected ? "● Conectado ao Discord" : "○ Aguardando Discord ou jogo ativo";
        var location = _services.Region.Current;
        RegionStatus.Text = location.State == "Connected"
            ? $"● {location.Display} · {location.RegionLabel} · {location.RegionSource} · {location.ConfidenceLabel}"
            : "○ Aguardando conexão de jogo";
        var session = await _services.RobloxLogs.ReadLatestAsync();
        JoinCurrentButton.IsEnabled = session.IsActive && !string.IsNullOrWhiteSpace(session.PlaceId);
    }

    private void OpenDiscord_Click(object sender, RoutedEventArgs e) => OpenUrl("https://discord.gg/DpJDjRdwMj");

    private async void JoinCurrent_Click(object sender, RoutedEventArgs e)
    {
        var session = await _services.RobloxLogs.ReadLatestAsync();
        if (!session.IsActive || string.IsNullOrWhiteSpace(session.PlaceId))
        {
            _status("Nenhuma sessão de jogo ativa foi encontrada.");
            _ = RefreshStatusAsync();
            return;
        }
        OpenUrl(RobloxLogService.BuildJoinUrl(session));
    }

    private void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Não foi possível abrir o link: {ex.Message}");
            _status("Não foi possível abrir o link no navegador.");
        }
    }
}
