using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Linq;
using Rikeoware.Models;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class DashboardView : UserControl
{
    private readonly AppServices _services;
    private readonly Action<string> _status;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _refreshing;
    private bool _robloxOperationRunning;
    private bool _deploymentRefreshing;
    private CancellationTokenSource? _deploymentCts;
    private string? _gameUniverse;
    private string? _gameName;
    private QuickPlayGameRow[] _gameRows = [];
    private string? _lastDashboardLogState;
    private int _lastRecentLogCount = -1;
    private string? _lastRecentLogLatest;

    public DashboardView(AppServices services, Action<string> status)
    {
        _services = services; _status = status; InitializeComponent();
        ApplyPreferences();
        // Lists are filled by UserControl_Loaded; doing it here duplicated the
        // work and delayed the first frame.
        _timer.Tick += (_, _) => _ = RefreshAsync();
    }

    private void DashboardView_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var narrow = ActualWidth > 0 && ActualWidth < 720;
        Grid.SetColumn(RecoveryActions, narrow ? 0 : 1);
        Grid.SetRow(RecoveryActions, narrow ? 1 : 0);
        Grid.SetColumnSpan(RecoveryActions, narrow ? 2 : 1);
        RecoveryActions.Margin = narrow ? new Thickness(0, 10, 0, 0) : new Thickness(0);
        RecoveryActions.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Right;

        Grid.SetColumn(DeploymentActions, narrow ? 0 : 1);
        Grid.SetRow(DeploymentActions, narrow ? 1 : 0);
        Grid.SetColumnSpan(DeploymentActions, narrow ? 2 : 1);
        DeploymentActions.Margin = narrow ? new Thickness(0, 12, 0, 0) : new Thickness(0);
        DeploymentActions.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Right;
    }

    private void StatusCardsGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        StatusCardsGrid.Columns = StatusCardsGrid.ActualWidth >= 900 ? 4 : StatusCardsGrid.ActualWidth >= 600 ? 2 : 1;
    }

    public void ApplyPreferences()
    {
        var settings = _services.Settings.Current;
        _timer.Interval = TimeSpan.FromSeconds(settings.StreamingModeEnabled ? 10 : 2);
        var language = settings.Language;
        RobloxCard.Title = LocalizationService.Text("ROBLOX", language);
        GameCard.Title = LocalizationService.Text("JOGO", language);
        ServerCard.Title = LocalizationService.Text("SERVIDOR", language);
        FlagsCard.Title = LocalizationService.Text("FASTFLAGS ATIVAS", language);
        InstalledLabel.Text = LocalizationService.Text("Instalada", language) + "  ";
        SupportedLabel.Text = "    " + LocalizationService.Text("Suportada", language) + "  ";
        AutoTuneActionText.Text = LocalizationService.Text("Auto-Tune IA", language);
        ApplyFlagsActionText.Text = LocalizationService.Text("Aplicar FastFlags", language);
        SaveActionText.Text = LocalizationService.Text("Salvar alterações", language);
        KillSwitchActionText.Text = LocalizationService.Text("Kill switch", language);
        ApplyStatusBrushes(robloxRunning: false, gameActive: false, serverConnected: false, flagsActive: _services.FastFlags.Flags.Any(flag => flag.Enabled));
    }

    private void RefreshGameHub()
    {
        _gameRows = _services.GameHub.GetGames()
            .Select(game => new QuickPlayGameRow(game, ResolveAccountLabel(game)))
            .ToArray();
        GameHubList.ItemsSource = _gameRows;
        GameHubEmptyState.Visibility = _gameRows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private string ResolveAccountLabel(QuickPlayGame game)
    {
        var account = string.IsNullOrWhiteSpace(game.PreferredAccountId)
            ? _services.Accounts.GetAll().FirstOrDefault()
            : _services.Accounts.GetAll().FirstOrDefault(item => item.Id.Equals(game.PreferredAccountId, StringComparison.OrdinalIgnoreCase));
        if (account is null) return "Conta padrão";
        return _services.Settings.Current.StreamingModeEnabled
            ? "Conta protegida"
            : $"Conta: {account.Label}";
    }

    private void ShowAddGame_Click(object sender, RoutedEventArgs e)
    {
        GameHubAddPanel.Visibility = Visibility.Visible;
        GamePlaceInput.Focus();
    }

    private void CancelAddGame_Click(object sender, RoutedEventArgs e)
    {
        GamePlaceInput.Clear();
        GameHubAddPanel.Visibility = Visibility.Collapsed;
    }

    private async void AddGame_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var input = GamePlaceInput.Text.Trim();
            if (string.IsNullOrWhiteSpace(GameHubService.NormalizePlaceId(input)))
            {
                _status("Informe um Place ID ou link de experiência válido.");
                return;
            }

            var game = await _services.GameHub.AddOrUpdateGameAsync(input);
            GamePlaceInput.Clear();
            GameHubAddPanel.Visibility = Visibility.Collapsed;
            RefreshGameHub();
            _status($"Jogo '{game.Name}' adicionado ao Dashboard.");
        }
        catch (OperationCanceledException) { _status("Adição do jogo cancelada."); }
        catch (Exception ex)
        {
            _services.Log.Warning($"Game Hub: falha ao adicionar jogo ({ex.Message}).");
            _status(ex.Message);
        }
    }

    private QuickPlayGameRow? ResolveRow(object? sender)
    {
        if (sender is null) return null;
        if (sender is QuickPlayGameRow directRow) return directRow;
        if (sender is FrameworkElement fe)
        {
            if (fe.Tag is QuickPlayGameRow rowFromTag) return rowFromTag;
            if (fe.DataContext is QuickPlayGameRow rowFromDc) return rowFromDc;
            if (fe.Tag is AccountChoice choice) return choice.Row;
        }

        if (sender is ContextMenu cm)
        {
            if (cm.DataContext is QuickPlayGameRow cmRow) return cmRow;
            if (cm.PlacementTarget is FrameworkElement pt && pt.DataContext is QuickPlayGameRow ptRow) return ptRow;
        }

        if (sender is DependencyObject d)
        {
            DependencyObject? current = d;
            while (current != null)
            {
                if (current is ContextMenu parentMenu)
                {
                    if (parentMenu.DataContext is QuickPlayGameRow parentCmRow) return parentCmRow;
                    if (parentMenu.PlacementTarget is FrameworkElement pt && pt.DataContext is QuickPlayGameRow ptRow) return ptRow;
                }
                current = LogicalTreeHelper.GetParent(current) ?? System.Windows.Media.VisualTreeHelper.GetParent(current);
            }
        }

        return null;
    }

    private void GameContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        if (sender is not ContextMenu menu) return;
        var row = ResolveRow(menu);
        if (row is null) return;
        menu.DataContext = row;

        var otherAccounts = menu.Items.OfType<MenuItem>().FirstOrDefault(item => Equals(item.Tag, "__other_accounts"));
        if (otherAccounts is null) return;
        otherAccounts.Items.Clear();
        var accounts = _services.Accounts.GetAll();
        if (accounts.Count == 0)
        {
            otherAccounts.Items.Add(new MenuItem { Header = LocalizationService.Text("Nenhuma conta cadastrada", _services.Settings.Current.Language), IsEnabled = false });
            return;
        }

        foreach (var account in accounts)
        {
            var item = new MenuItem
            {
                Header = _services.Settings.Current.StreamingModeEnabled ? LocalizationService.Text("Conta protegida", _services.Settings.Current.Language) : account.Label,
                Tag = new AccountChoice(row, account),
                IsCheckable = false
            };
            item.Click += PlayWithAccount_Click;
            otherAccounts.Items.Add(item);
        }
    }

    private async void GameCard_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.Handled) return;
        if (e.OriginalSource is DependencyObject dep)
        {
            var btn = FindAncestor<Button>(dep);
            if (btn != null) return;
        }
        var row = ResolveRow(sender);
        if (row is null) return;
        await LaunchGameAsync(row, ResolveLaunchAccount(row.Game));
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current != null)
        {
            if (current is T match) return match;
            current = LogicalTreeHelper.GetParent(current) ?? System.Windows.Media.VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private async void PlayGame_Click(object sender, RoutedEventArgs e)
    {
        var row = ResolveRow(sender);
        if (row is null) return;
        await LaunchGameAsync(row, ResolveLaunchAccount(row.Game));
    }

    private async void HopGameServer_Click(object sender, RoutedEventArgs e)
    {
        var row = ResolveRow(sender);
        if (row is null) return;
        _status($"Procurando melhor servidor de São Paulo para {row.Game.Name}...");
        var result = await _services.Servers.HopToBestServerAsync(row.Game.PlaceId, ServerHopMode.SaoPauloLowestPing);
        _status(result.Message);
    }

    private void ConfigureGameFlags_Click(object sender, RoutedEventArgs e)
    {
        var row = ResolveRow(sender);
        if (row is null) return;
        if (Window.GetWindow(this) is MainWindow main)
        {
            main.NavigateToFastFlagsForPlace(row.Game.PlaceId, row.Game.Name);
        }
    }

    private async void QuickHopSp_Click(object sender, RoutedEventArgs e)
    {
        var state = await _services.RobloxLogs.ReadLatestAsync();
        if (!state.IsActive || string.IsNullOrWhiteSpace(state.PlaceId))
        {
            _status("Nenhum jogo ativo detectado no momento para pular de servidor.");
            return;
        }

        _status($"Procurando melhor servidor de São Paulo para Place {state.PlaceId}...");
        var result = await _services.Servers.HopToBestServerAsync(state.PlaceId, ServerHopMode.SaoPauloLowestPing, state.JobId);
        _status(result.Message);
    }

    private async void PlayWithPrimaryAccount_Click(object sender, RoutedEventArgs e)
    {
        var row = ResolveRow(sender);
        if (row is null) return;
        var account = _services.Accounts.GetAll().FirstOrDefault();
        if (account is null) { _status("Cadastre uma conta antes de usar este atalho."); return; }
        await LaunchGameAsync(row, account);
    }

    private async void PlayWithAccount_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: AccountChoice choice }) return;
        await LaunchGameAsync(choice.Row, choice.Account);
    }

    private async Task LaunchGameAsync(QuickPlayGameRow row, AccountProfile? account)
    {
        try
        {
            _services.GameHub.SetPreferredAccount(row.Game.PlaceId, account?.Id);
            await _services.GameHub.LaunchGameAsync(row.Game.PlaceId, account);
            RefreshGameHub();
            _status(account is null ? $"Abrindo {row.Game.Name}…" : $"Abrindo {row.Game.Name} com {account.Label}…");
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Game Hub: falha ao iniciar {row.Game.PlaceId} ({ex.Message}).");
            _status($"Não foi possível iniciar {row.Game.Name}: {ex.Message}");
        }
    }

    private AccountProfile? ResolveLaunchAccount(QuickPlayGame game)
    {
        var accounts = _services.Accounts.GetAll();
        return !string.IsNullOrWhiteSpace(game.PreferredAccountId)
            ? accounts.FirstOrDefault(account => account.Id.Equals(game.PreferredAccountId, StringComparison.OrdinalIgnoreCase)) ?? accounts.FirstOrDefault()
            : accounts.FirstOrDefault();
    }

    private void RemoveGame_Click(object sender, RoutedEventArgs e)
    {
        var row = ResolveRow(sender);
        if (row is null) return;
        _services.GameHub.RemoveGame(row.Game.PlaceId);
        RefreshGameHub();
        _status($"{row.Game.Name} removido dos favoritos.");
    }
    private async Task RefreshAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            var language = _services.Settings.Current.Language;
            var activeFlags = _services.FastFlags.Flags.Count(x => x.Enabled);

            var (pid, logState) = await Task.Run(async () =>
            {
                var p = _services.Roblox.GetRunningProcessId();
                var ls = await _services.RobloxLogs.ReadLatestAsync().ConfigureAwait(false);
                return (p, ls);
            });

            var running = pid is not null;

            var hasActivePlace = running && !string.IsNullOrWhiteSpace(logState.PlaceId);
            string gameName = "Roblox";
            if (hasActivePlace)
            {
                if (_gameUniverse != logState.UniverseId || string.IsNullOrWhiteSpace(_gameName))
                {
                    _gameUniverse = logState.UniverseId;
                    try
                    {
                        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                        _gameName = await _services.RobloxLogs.ResolveGameNameAsync(logState.UniverseId, cts.Token);
                    }
                    catch
                    {
                        _gameName = "Roblox";
                    }
                }
                gameName = string.IsNullOrWhiteSpace(_gameName) ? "Roblox" : _gameName;
            }
            else
            {
                _gameUniverse = null;
                _gameName = null;
            }

            var serverConnected = running && _services.Region.Current.State == "Connected";
            var serverDisplay = _services.Region.Current.Display;
            var serverIp = _services.Region.Current.Ip;

            if (running && !string.IsNullOrWhiteSpace(logState.ServerIp))
            {
                if (!serverConnected || string.IsNullOrWhiteSpace(serverDisplay) || serverDisplay == "Offline" || serverDisplay == "Roblox fechado")
                {
                    if (ServerBrowserService.TryResolveRobloxDatacenter(logState.ServerIp, out var dcCity, out var dcCountry, out _, out _))
                    {
                        serverConnected = true;
                        serverDisplay = string.IsNullOrWhiteSpace(dcCity) ? dcCountry : $"{dcCity}, {dcCountry}";
                        serverIp = logState.ServerIp;
                    }
                    else
                    {
                        serverConnected = true;
                        serverDisplay = LocalizationService.Text("Conectado", language);
                        serverIp = logState.ServerIp;
                    }

                    if (_services.Region.Current.State != "Connected")
                    {
                        _ = _services.Region.ResolveAsync(logState.ServerIp);
                    }
                }
            }
            else if (!running)
            {
                serverConnected = false;
            }

            UpdateUi(running, pid, language, activeFlags, hasActivePlace, gameName, logState, serverConnected, serverDisplay, serverIp);

            if (hasActivePlace)
            {
                await TryAutoApplyGameProfileAsync(logState);
            }
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Dashboard refresh: {ex.Message}");
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void UpdateUi(
        bool running,
        int? pid,
        string language,
        int activeFlags,
        bool hasActivePlace,
        string gameName,
        RobloxLogState logState,
        bool serverConnected,
        string serverDisplay,
        string serverIp)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => UpdateUi(running, pid, language, activeFlags, hasActivePlace, gameName, logState, serverConnected, serverDisplay, serverIp)));
            return;
        }

        RefreshRecentLog();

        RobloxCard.Value = running
            ? (_services.Settings.Current.StreamingModeEnabled ? LocalizationService.Text("Em execução", language) : $"PID {pid}")
            : LocalizationService.Text("Não detectado", language);
        RobloxCard.Description = LocalizationService.Text(running ? "Cliente em execução" : "Aguardando processo", language);

        FlagsCard.Value = activeFlags.ToString();
        FlagsCard.Description = LocalizationService.Text(_services.Settings.Current.EnforceAllFlags ? "Watchdog ativo" : "Watchdog desativado", language);

        if (hasActivePlace)
        {
            GameCard.Value = gameName;
            GameCard.Description = _services.Settings.Current.StreamingModeEnabled
                ? LocalizationService.Text("Sessão Roblox ativa", language)
                : $"{LocalizationService.Text("Lugar", language)} {logState.PlaceId} · {LocalizationService.Text("Sessão ativa", language)}";
            _services.Sessions.Update(logState, gameName, _services.Region.Current);
        }
        else
        {
            GameCard.Value = "Menu";
            GameCard.Description = running
                ? LocalizationService.Text("Nenhum jogo ativo", language)
                : LocalizationService.Text("Nenhum lugar ativo", language);
            _services.Sessions.Update(logState, null, _services.Region.Current);
        }

        UpdateServerCard(serverConnected, serverDisplay, serverIp, language);
        ApplyStatusBrushes(running, hasActivePlace, serverConnected, activeFlags > 0);

        var currentState = $"Jogo='{GameCard.Value}' ({GameCard.Description}), Servidor='{ServerCard.Value}' ({ServerCard.Description})";
        if (!string.Equals(currentState, _lastDashboardLogState, StringComparison.Ordinal))
        {
            _lastDashboardLogState = currentState;
            _services.Log.Info($"Dashboard UI: {currentState}");
        }
    }

    public void ShowRecovery(bool visible) => RecoveryPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    private void RefreshRecentLog()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(RefreshRecentLog));
            return;
        }

        var entries = _services.Log.Entries;
        var count = entries.Count;
        var latest = count > 0 ? entries[^1].Display : null;

        if (count == _lastRecentLogCount && string.Equals(latest, _lastRecentLogLatest, StringComparison.Ordinal))
        {
            return;
        }

        _lastRecentLogCount = count;
        _lastRecentLogLatest = latest;

        var accountNames = _services.Accounts.GetAll().SelectMany(account => new[] { account.Label, account.Username, account.DisplayName });
        var streaming = _services.Settings.Current.StreamingModeEnabled;
        RecentLog.ItemsSource = entries
            .TakeLast(25)
            .Select(entry => new VisibleLogEntry(PrivacyMaskService.Mask(entry.Display, streaming, accountNames)))
            .ToArray();

        if (RecentLog.Items.Count > 0)
        {
            RecentLog.ScrollIntoView(RecentLog.Items[^1]);
        }
    }

    private void ApplyStatusBrushes(bool robloxRunning, bool gameActive, bool serverConnected, bool flagsActive)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => ApplyStatusBrushes(robloxRunning, gameActive, serverConnected, flagsActive)));
            return;
        }
        RobloxCard.StatusBrush = (Brush)FindResource(robloxRunning ? "SuccessBrush" : "WarningBrush");
        GameCard.StatusBrush = (Brush)FindResource(gameActive ? "SuccessBrush" : "TextSecondaryBrush");
        ServerCard.StatusBrush = (Brush)FindResource(serverConnected ? "SuccessBrush" : "TextSecondaryBrush");
        FlagsCard.StatusBrush = (Brush)FindResource(flagsActive ? "AccentBrush" : "TextSecondaryBrush");
    }

    private async void Recover_Click(object sender, RoutedEventArgs e)
    {
        if (_robloxOperationRunning) return;
        _robloxOperationRunning = true;
        try
        {
            var result = await Task.Run(_services.Roblox.RestoreLatestFastFlags);
            _services.Recovery.Dismiss();
            ShowRecovery(false);
            _status(result.Message);
        }
        finally { _robloxOperationRunning = false; }
    }

    private void SafeMode_Click(object sender, RoutedEventArgs e)
    {
        _services.Settings.Current.SafeMode = true;
        _services.Settings.Save();
        _services.Recovery.Dismiss();
        ShowRecovery(false);
        _status("Modo seguro ativado para a próxima aplicação: somente JSON, sem injeção em memória.");
    }

    private void AiDiagnose_Click(object sender, RoutedEventArgs e)
    {
        var streaming = _services.Settings.Current.StreamingModeEnabled;
        var accountNames = _services.Accounts.GetAll().SelectMany(account => new[] { account.Label, account.Username, account.DisplayName });
        var logTail = PrivacyMaskService.Mask(_services.RobloxLogs.GetRecentLogTail(35), streaming, accountNames);
        var prompt = "O Roblox fechou inesperadamente após uma aplicação ou durante o jogo. Analise o registro recente do log do Roblox abaixo, diagnostique a causa da falha (falta de memória, GPU/DirectX, desconexão de rede ou flag instável) e recomende o que ajustar para resolver:\n\n" + (string.IsNullOrWhiteSpace(logTail) ? "(Nenhum registro recente encontrado na pasta de logs do Roblox)" : logTail);
        if (Window.GetWindow(this) is MainWindow main)
        {
            main.OpenNoozyAiWithPrompt(prompt);
        }
    }

    private void AutoTune_Click(object sender, RoutedEventArgs e)
    {
        var prompt = _services.Hardware.BuildAutoTunePrompt();
        if (Window.GetWindow(this) is MainWindow main)
        {
            main.OpenNoozyAiWithPrompt(prompt);
        }
    }

    private async Task TryAutoApplyGameProfileAsync(RobloxLogState state)
    {
        if (_robloxOperationRunning) return;
        if (!_services.Settings.Current.AutoApplyGameProfiles || _services.GameProfiles.WasAppliedFor(state)) return;
        var profile = _services.GameProfiles.FindMatch(state);
        if (profile is null || profile.Flags.Count == 0) return;
        _services.FastFlags.Replace(profile.Flags);
        // Runtime override only: do not persist to user_flags.json
        _robloxOperationRunning = true;
        try
        {
            var values = _services.FastFlags.ActiveValues(_services.Settings.Current.BlockTelemetry);
            var models = _services.FastFlags.Flags.ToArray();
            var dfLock = _services.Settings.Current.DfLock;
            var autoBackup = _services.Settings.Current.AutoBackup;
            var safeMode = _services.Settings.Current.SafeMode;
            var result = await Task.Run(() => _services.Roblox.ApplyFastFlags(values, models, dfLock, autoBackup, safeMode));
            _services.GameProfiles.MarkApplied(state);
            _status($"Perfil automático '{profile.Name}': {result.Message}");
        }
        finally { _robloxOperationRunning = false; }
    }
    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (_robloxOperationRunning) return;
        _services.FastFlags.Save();
        _robloxOperationRunning = true;
        try
        {
            var values = _services.FastFlags.ActiveValues(_services.Settings.Current.BlockTelemetry);
            var models = _services.FastFlags.Flags.ToArray();
            var dfLock = _services.Settings.Current.DfLock;
            var autoBackup = _services.Settings.Current.AutoBackup;
            var safeMode = _services.Settings.Current.SafeMode;
            var result = await Task.Run(() => _services.Roblox.ApplyFastFlags(values, models, dfLock, autoBackup, safeMode));
            _status(result.Message); _ = RefreshAsync();
        }
        finally { _robloxOperationRunning = false; }
    }
    private void Save_Click(object sender, RoutedEventArgs e) { _services.FastFlags.Save(); _services.Settings.Save(); _status("Configurações e FastFlags salvos."); }
    private async void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (_robloxOperationRunning) return;
        var snapshot = _services.FastFlags.Flags.ToList();
        _services.FastFlags.DisableAll();
        _robloxOperationRunning = true;
        try
        {
            var result = await Task.Run(() => _services.Roblox.ClearFastFlags(snapshot));
            _status($"Kill switch acionado. {result.Message}"); _ = RefreshAsync();
        }
        finally { _robloxOperationRunning = false; }
    }

    private async Task RefreshDeploymentStatusAsync()
    {
        if (_deploymentRefreshing) return;
        _deploymentRefreshing = true;
        try
        {
            var status = await _services.Deployment.GetStatusAsync();
            var language = _services.Settings.Current.Language;
            SupportedVersionText.Text = status.SupportedVersion ?? LocalizationService.Text("indisponível", language);
            InstalledVersionText.Text = status.InstalledVersion ?? LocalizationService.Text("não encontrada", language);
            DeploymentStatusText.Text = LocalizationService.Text(status.Message, language);
            SyncVersionButton.IsEnabled = status.SupportedVersion is not null && !status.IsInstalled;
            CleanupVersionsButton.IsEnabled = status.SupportedVersion is not null && status.IsInstalled;
        }
        catch (Exception ex)
        {
            DeploymentStatusText.Text = LocalizationService.Text("Não foi possível consultar a versão suportada agora.", _services.Settings.Current.Language);
            SyncVersionButton.IsEnabled = false;
            CleanupVersionsButton.IsEnabled = false;
            _services.Log.Warning($"Deployment: consulta de status falhou ({ex.Message}).");
        }
        finally { _deploymentRefreshing = false; }
    }

    private async void SyncVersion_Click(object sender, RoutedEventArgs e)
    {
        if (_deploymentRefreshing) return;
        _deploymentRefreshing = true;
        SyncVersionButton.IsEnabled = false;
        DeploymentProgress.Value = 0;
        DeploymentProgress.Visibility = Visibility.Visible;
        _deploymentCts?.Dispose();
        _deploymentCts = new CancellationTokenSource();
        var progress = new Progress<DeploymentProgress>(value =>
        {
            var bytesFraction = value.TotalBytes is > 0 ? (double)value.BytesTransferred / value.TotalBytes.Value : 0;
            DeploymentProgress.Value = value.Total > 0 ? Math.Clamp((value.Completed + bytesFraction) / value.Total, 0, 1) : value.Fraction;
            var language = _services.Settings.Current.Language;
            DeploymentStatusText.Text = value.Stage switch
            {
                "manifest" => LocalizationService.Text("Baixando manifesto de pacotes…", language),
                "download" => $"{LocalizationService.Text("Baixando", language)} {value.PackageName ?? LocalizationService.Text("pacotes", language)}…",
                "extract" => $"{LocalizationService.Text("Extraindo", language)} {value.PackageName ?? LocalizationService.Text("pacotes", language)}…",
                "complete" => LocalizationService.Text("Sincronização concluída.", language),
                _ => LocalizationService.Text("Sincronizando versão compatível…", language)
            };
        });

        try
        {
            var result = await _services.Deployment.SynchronizeAsync(progress, _deploymentCts.Token);
            if (result.Success)
            {
                _services.Roblox.SetPreferredVersion(result.VersionGuid);
                _status(result.Message);
            }
            else _status(result.Message);
            await RefreshDeploymentStatusAsync();
        }
        catch (OperationCanceledException) { _status(LocalizationService.Text("Sincronização cancelada.", _services.Settings.Current.Language)); }
        catch (Exception ex) { _services.Log.Warning($"Deployment: {ex.Message}"); _status(LocalizationService.Text("Falha ao sincronizar a versão compatível.", _services.Settings.Current.Language)); }
        finally
        {
            DeploymentProgress.Visibility = Visibility.Collapsed;
            _deploymentRefreshing = false;
            await RefreshDeploymentStatusAsync();
        }
    }

    private void UserControl_Unloaded(object sender, RoutedEventArgs e)
    {
        _deploymentCts?.Cancel();
        _timer.Stop();
        _services.Region.LocationChanged -= Region_LocationChanged;
    }

    private async void CleanupVersions_Click(object sender, RoutedEventArgs e)
    {
        if (_deploymentRefreshing) return;

        var supportedVersion = SupportedVersionText.Text;
        if (!DeploymentService.IsSafeVersionGuid(supportedVersion) || supportedVersion.Equals("indisponível", StringComparison.OrdinalIgnoreCase))
        {
            _status("A versão compatível ainda não está disponível para limpeza.");
            return;
        }

        var answer = MessageBox.Show(Window.GetWindow(this),
            $"Isso removerá as versões antigas do Roblox e manterá apenas:\n\n{supportedVersion}\n\nFeche o Roblox antes de continuar. Deseja prosseguir?",
            "Limpar versões antigas", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;

        _deploymentRefreshing = true;
        SyncVersionButton.IsEnabled = false;
        CleanupVersionsButton.IsEnabled = false;
        try
        {
            var result = await _services.Deployment.CleanupOldVersionsAsync(supportedVersion);
            _status(result.Message);
            await RefreshDeploymentStatusAsync();
        }
        catch (OperationCanceledException) { _status("Limpeza cancelada."); }
        catch (Exception ex)
        {
            _services.Log.Warning($"Deployment: limpeza falhou ({ex.Message})");
            _status("Falha ao limpar as versões antigas.");
        }
        finally
        {
            _deploymentRefreshing = false;
            await RefreshDeploymentStatusAsync();
        }
    }

    private void UserControl_Loaded(object sender, RoutedEventArgs e)
    {
        _services.Region.LocationChanged -= Region_LocationChanged;
        _services.Region.LocationChanged += Region_LocationChanged;
        ApplyPreferences();
        RefreshGameHub();
        _ = Task.Run(async () =>
        {
            await _services.GameHub.RefreshMissingMetadataAsync();
            _ = Dispatcher.BeginInvoke(new Action(RefreshGameHub));
        });
        _timer.Start();
        _ = RefreshAsync();
        _ = RefreshDeploymentStatusAsync();
    }

    private void Region_LocationChanged(object? sender, ServerLocation location)
    {
        if (location.State != "Connected") return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            var language = _services.Settings.Current.Language;
            UpdateServerCard(true, location.Display, location.Ip, language);
        }));
    }

    private void UpdateServerCard(bool connected, string display, string ip, string language)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => UpdateServerCard(connected, display, ip, language)));
            return;
        }
        ServerCard.Value = connected ? display : LocalizationService.Text("Offline", language);
        ServerCard.Description = connected
            ? (_services.Settings.Current.StreamingModeEnabled ? LocalizationService.Text("IP oculto", language) : (string.IsNullOrWhiteSpace(ip) ? "—" : ip))
            : LocalizationService.Text("Nenhuma região disponível", language);
        ServerCard.StatusBrush = (Brush)FindResource(connected ? "SuccessBrush" : "TextSecondaryBrush");
    }

    private sealed record VisibleLogEntry(string Display);
    private sealed record QuickPlayGameRow(QuickPlayGame Game, string AccountLabel);
    private sealed record AccountChoice(QuickPlayGameRow Row, AccountProfile Account);
}
