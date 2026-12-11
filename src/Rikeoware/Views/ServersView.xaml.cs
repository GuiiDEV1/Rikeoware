using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Rikeoware.Models;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class ServersView : UserControl
{
    private readonly AppServices _services;
    private readonly Action<string> _status;
    private IReadOnlyList<ServerInfo> _servers = [];
    private string? _placeId;
    private string? _resolvedUniverseId;
    private string? _resolvedGameName;
    private int _requestedServers = 300;
    private bool _refreshing;
    private CancellationTokenSource? _pingCts;

    public ServersView(AppServices services, Action<string> status)
    {
        _services = services;
        _status = status;
        InitializeComponent();
        Loaded += async (_, _) => await RefreshAsync();
        Unloaded += (_, _) => CancelBackgroundPings();
    }

    private void CancelBackgroundPings()
    {
        _pingCts?.Cancel();
        _pingCts?.Dispose();
        _pingCts = null;
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync(true);

    private async void HopSp_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_placeId))
        {
            _status("Nenhum jogo ativo detectado. Entre em um jogo no Roblox antes de pular de servidor.");
            return;
        }

        HopSpButton.IsEnabled = false;
        _status("Procurando o melhor servidor de São Paulo...");
        try
        {
            var result = await _services.Servers.HopToBestServerAsync(_placeId, ServerHopMode.SaoPauloLowestPing);
            _status(result.Message);
        }
        finally
        {
            HopSpButton.IsEnabled = true;
        }
    }

    private async void LoadMore_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_placeId)) return;
        _requestedServers = Math.Min(_requestedServers + 150, 1000);
        await RefreshAsync(false);
    }

    private void ShowAllRegions_Click(object sender, RoutedEventArgs e)
    {
        RegionFilter.SelectedIndex = 0;
    }

    private void RegionFilter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) ApplyFiltersAndSorting();
    }

    private async void SortFilter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        var sortTag = (SortFilter.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "PingAsc";
        if (sortTag == "PlayersDesc")
        {
            await RefreshAsync(forceRefresh: true);
        }
        else
        {
            ApplyFiltersAndSorting();
        }
    }

    private async Task RefreshAsync(bool forceRefresh = false)
    {
        if (_refreshing) return;
        _refreshing = true;
        RefreshButton.IsEnabled = false;
        try
        {
            var state = await _services.RobloxLogs.ReadLatestAsync();
            if (!string.IsNullOrWhiteSpace(state.PlaceId))
            {
                _placeId = state.PlaceId;
            }
            else if (_services.Roblox.GetRunningProcessId() is null)
            {
                _placeId = null;
            }
            var currentLocation = _services.Region.Current;
            SessionRegionText.Text = (state.IsActive || _services.Roblox.GetRunningProcessId() is not null) && currentLocation.State == "Connected"
                ? $"Sessão atual: {currentLocation.RegionLabel} · {currentLocation.RegionSource} · {currentLocation.ConfidenceLabel} · {currentLocation.ResolutionLabel}"
                : "Sessão atual: região não confirmada";
            if (string.IsNullOrWhiteSpace(_placeId))
            {
                GameText.Text = "Nenhum jogo detectado";
                _servers = [];
                ApplyFiltersAndSorting();
                EmptyDetail.Text = "Entre em um jogo para explorar seus servidores.";
                StatusText.Text = "Entre em um jogo para explorar seus servidores.";
                LoadMoreButton.IsEnabled = false;
                return;
            }

            if (!string.Equals(state.UniverseId, _resolvedUniverseId, StringComparison.OrdinalIgnoreCase))
            {
                _resolvedUniverseId = state.UniverseId;
                _resolvedGameName = await _services.RobloxLogs.ResolveGameNameAsync(state.UniverseId);
            }
            GameText.Text = string.IsNullOrWhiteSpace(_resolvedGameName) || _resolvedGameName.Equals("Roblox", StringComparison.OrdinalIgnoreCase)
                ? $"Place {_placeId}" : _resolvedGameName;
            StatusText.Text = "Consultando servidores públicos…";
            LoadMoreButton.IsEnabled = false;

            var sortTag = (SortFilter.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "PingAsc";
            var apiOrder = sortTag == "PlayersDesc" ? "Desc" : "Asc";

            var previous = _servers;
            var loaded = await _services.Servers.GetPublicServersAsync(_placeId, _requestedServers, sortOrder: apiOrder, forceRefresh: forceRefresh);
            if (loaded.Count > 0)
            {
                _servers = loaded;
            }
            else if (previous.Count > 0)
            {
                _servers = previous;
                StatusText.Text = "Limite temporário de requisições da Roblox. Mantendo servidores já carregados.";
            }
            ApplyFiltersAndSorting();
            LoadMoreButton.IsEnabled = _servers.Count >= 50 && _requestedServers < 1000;
        }
        catch (OperationCanceledException) { StatusText.Text = "Consulta cancelada."; }
        catch (Exception ex)
        {
            _services.Log.Warning($"Server Browser: {ex.Message}");
            StatusText.Text = "Não foi possível carregar os servidores.";
        }
        finally
        {
            RefreshButton.IsEnabled = true;
            _refreshing = false;
        }
    }

    private void ApplyFiltersAndSorting()
    {
        var selectedRegion = (RegionFilter.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Todas";
        var selectedSort = (SortFilter.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "PingAsc";

        IEnumerable<ServerInfo> items = _servers;
        if (!string.Equals(selectedRegion, "Todas", StringComparison.OrdinalIgnoreCase))
        {
            items = items.Where(server => string.Equals(server.RegionKey, selectedRegion, StringComparison.OrdinalIgnoreCase));
        }

        items = selectedSort switch
        {
            "PingAsc" => items.OrderBy(s => s.PingMs ?? 9999).ThenBy(s => s.Playing),
            "PlayersAsc" => items.OrderBy(s => s.Playing).ThenBy(s => s.PingMs ?? 9999),
            "PlayersDesc" => items.OrderByDescending(s => s.Playing).ThenBy(s => s.PingMs ?? 9999),
            _ => items
        };

        var filtered = items.ToArray();
        var streaming = _services.Settings.Current.StreamingModeEnabled;
        var visibleItems = filtered.Select(server => new VisibleServer(server, streaming)).ToArray();
        ServerList.ItemsSource = visibleItems;
        if (filtered.Length == 0)
        {
            EmptyState.Visibility = Visibility.Visible;
            if (_servers.Count > 0)
            {
                EmptyTitle.Text = "Nenhum servidor nesta região";
                var regionItem = RegionFilter.SelectedItem as ComboBoxItem;
                var regionLabel = regionItem?.Content?.ToString() ?? selectedRegion;
                EmptyDetail.Text = $"Existem {_servers.Count} servidores carregados em outras regiões (nenhum identificado em {regionLabel}).";
                EmptyAllRegionsButton.Visibility = Visibility.Visible;
            }
            else if (string.IsNullOrWhiteSpace(_placeId))
            {
                EmptyTitle.Text = "Nenhum jogo detectado";
                EmptyDetail.Text = "Entre em um jogo para explorar seus servidores.";
                EmptyAllRegionsButton.Visibility = Visibility.Collapsed;
            }
            else
            {
                EmptyTitle.Text = "Nenhum servidor encontrado";
                EmptyDetail.Text = "A API da Roblox não retornou servidores no momento. Tente clicar em Atualizar em instantes.";
                EmptyAllRegionsButton.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            EmptyState.Visibility = Visibility.Collapsed;
            EmptyAllRegionsButton.Visibility = Visibility.Collapsed;
        }

        if (_servers.Count == 0)
        {
            StatusText.Text = string.IsNullOrWhiteSpace(_placeId) ? "Nenhum jogo ativo." : "Nenhum servidor foi retornado pela API da Roblox.";
        }
        else
        {
            StatusText.Text = filtered.Length == _servers.Count
                ? $"{filtered.Length} servidores encontrados · ordenados por {GetSortLabel(selectedSort)}."
                : $"{filtered.Length} de {_servers.Count} servidores encontrados ({selectedRegion}).";
        }
        TriggerBackgroundPings(visibleItems);
    }

    private void TriggerBackgroundPings(IReadOnlyList<VisibleServer> visibleItems)
    {
        CancelBackgroundPings();
        _pingCts = new CancellationTokenSource();
        var token = _pingCts.Token;

        var targetVisible = visibleItems.Take(25).ToList();
        var targetServers = targetVisible.Select(v => v.Server).ToList();
        if (targetServers.Count == 0) return;

        _ = Task.Run(async () =>
        {
            try
            {
                await _services.Servers.MeasureRealPingsAsync(targetServers, token, updated =>
                {
                    Dispatcher.InvokeAsync(() =>
                    {
                        var match = targetVisible.FirstOrDefault(v => string.Equals(v.Server.Id, updated.Id, StringComparison.OrdinalIgnoreCase));
                        match?.NotifyPingUpdated();
                    });
                }).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                _services.Log.Debug($"Server Browser: ping em segundo plano ({ex.Message}).");
            }
        }, token);
    }

    private static string GetSortLabel(string sortTag) => sortTag switch
    {
        "PlayersAsc" => "menos jogadores (vazios)",
        "PlayersDesc" => "mais jogadores (cheios)",
        _ => "menor ping"
    };

    private void Join_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: VisibleServer visible } || string.IsNullOrWhiteSpace(_placeId)) return;
        var server = visible.Server;
        var robloxProtocolUrl = $"roblox://experiences/start?placeId={Uri.EscapeDataString(_placeId)}&gameInstanceId={Uri.EscapeDataString(server.Id)}";
        var webUrl = $"https://www.roblox.com/games/start?placeId={Uri.EscapeDataString(_placeId)}&gameInstanceId={Uri.EscapeDataString(server.Id)}";

        try
        {
            Process.Start(new ProcessStartInfo(robloxProtocolUrl) { UseShellExecute = true });
            StatusText.Text = "Conectando ao servidor no Roblox...";
            _status("Servidor selecionado; conectando.");
        }
        catch
        {
            try
            {
                Process.Start(new ProcessStartInfo(webUrl) { UseShellExecute = true });
                StatusText.Text = "Abrindo o servidor escolhido...";
                _status("Servidor selecionado; conectando via navegador.");
            }
            catch (Exception ex)
            {
                _services.Log.Warning($"Server Browser: não foi possível abrir o servidor ({ex.Message}).");
                StatusText.Text = "Não foi possível abrir o servidor.";
            }
        }
    }

    private sealed class VisibleServer : INotifyPropertyChanged
    {
        private static readonly SolidColorBrush GreenBrush = CreateFrozenBrush(52, 211, 153);
        private static readonly SolidColorBrush YellowBrush = CreateFrozenBrush(251, 191, 36);
        private static readonly SolidColorBrush RedBrush = CreateFrozenBrush(248, 113, 113);
        private static readonly SolidColorBrush MutedBrush = CreateFrozenBrush(156, 163, 175);

        private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        public ServerInfo Server { get; }
        public string RegionLabel => Server.RegionLabel;
        public string EvidenceLabel => Server.EvidenceLabel;
        public string DisplayId { get; }
        public string PlayerLabel => Server.PlayerLabel;
        public string QualityLabel => Server.QualityLabel;
        public string StabilityLabel => Server.StabilityLabel;
        public Brush QualityBrush => Server.RealPingMeasured
            ? (Server.RealPingMs switch
            {
                <= 60 => GreenBrush,
                <= 140 => YellowBrush,
                _ => RedBrush
            })
            : MutedBrush;

        public VisibleServer(ServerInfo server, bool streamingModeEnabled)
        {
            Server = server;
            DisplayId = streamingModeEnabled ? "ID do servidor protegido" : server.Id;
        }

        public void NotifyPingUpdated()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(QualityLabel)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(QualityBrush)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RegionLabel)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EvidenceLabel)));
        }
    }
}
