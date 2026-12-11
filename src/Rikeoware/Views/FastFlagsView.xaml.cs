using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using System.Windows.Media;
using Microsoft.Win32;
using Rikeoware.Models;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class FastFlagsView : UserControl
{
    private readonly AppServices _services;
    private readonly Action<string> _status;
    private ICollectionView? _view;
    private bool _operationRunning;
    private bool _catalogBusy;
    private bool _suppressCollectionRefresh;
    private bool _suppressProfileSelectionChange;
    private GameProfile? _currentEditingProfile;
    private readonly DispatcherTimer _filterTimer = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private readonly DispatcherTimer _ramStatusTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private string? _coverageSignature;
    private static readonly Brush ReadyBrush = new SolidColorBrush(Color.FromRgb(0x8B, 0xE0, 0xA0));
    private static readonly Brush WarnBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xC1, 0x6B));
    private static readonly Brush NeutralBrush = new SolidColorBrush(Color.FromRgb(0xC8, 0xBD, 0xF4));

    private sealed class ProfileComboItem
    {
        public string Id { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public GameProfile? Profile { get; set; }
        public override string ToString() => DisplayName;
    }

    public FastFlagsView(AppServices services, Action<string> status)
    {
        _services = services;
        _status = status;
        InitializeComponent();
        SizeChanged += FastFlagsView_SizeChanged;

        _view = CollectionViewSource.GetDefaultView(_services.FastFlags.Flags);
        _view.Filter = MatchesFilter;
        FlagsGrid.ItemsSource = _view;

        _filterTimer.Tick += (_, _) => { _filterTimer.Stop(); RefreshView(); };
        _ramStatusTimer.Tick += (_, _) => UpdateRamStatus();
        Loaded += (_, _) => { UpdateRamStatus(); _ramStatusTimer.Start(); InitializeStudioToggle(); _ = EnsureCatalogAsync(); };
        Unloaded += (_, _) => _ramStatusTimer.Stop();
        _services.FastFlags.Flags.CollectionChanged += (_, _) =>
        {
            if (!_suppressCollectionRefresh) RefreshView();
            if (_services.Catalog.IsReady) { ApplyCatalogVerdicts(); UpdateCatalogBanner(); }
        };

        _services.GameProfiles.ProfileChanged += OnServiceProfileChanged;
        PopulateProfiles();
        RefreshView();
    }

    private void OnServiceProfileChanged(GameProfile? profile)
    {
        Dispatcher.Invoke(() =>
        {
            if (_currentEditingProfile == null && profile == null) return;
            PopulateProfiles(profile?.Id);
        });
    }

    public void PopulateProfiles(string? selectProfileId = null)
    {
        _suppressProfileSelectionChange = true;
        try
        {
            var items = new List<ProfileComboItem>
            {
                new() { Id = "global", DisplayName = "Global (Padrão para todos os jogos)", Profile = null }
            };

            foreach (var p in _services.GameProfiles.LoadAll())
            {
                items.Add(new ProfileComboItem
                {
                    Id = p.Id,
                    DisplayName = $"{p.Name} ({p.ScopeLabel})",
                    Profile = p
                });
            }

            ProfileSelector.ItemsSource = items;

            ProfileComboItem? target = null;
            if (!string.IsNullOrWhiteSpace(selectProfileId))
            {
                target = items.FirstOrDefault(x => string.Equals(x.Id, selectProfileId, StringComparison.OrdinalIgnoreCase));
            }

            if (target is null && _currentEditingProfile is not null)
            {
                target = items.FirstOrDefault(x => string.Equals(x.Id, _currentEditingProfile.Id, StringComparison.OrdinalIgnoreCase));
            }

            target ??= items[0];
            ProfileSelector.SelectedItem = target;
            ApplySelectedProfile(target.Profile);
        }
        finally
        {
            _suppressProfileSelectionChange = false;
        }
    }

    private void ProfileSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressProfileSelectionChange) return;
        if (ProfileSelector.SelectedItem is ProfileComboItem item)
        {
            ApplySelectedProfile(item.Profile);
        }
    }

    private void ApplySelectedProfile(GameProfile? profile)
    {
        _currentEditingProfile = profile;
        DeleteProfileButton.Visibility = profile != null ? Visibility.Visible : Visibility.Collapsed;

        _suppressCollectionRefresh = true;
        try
        {
            if (profile is null)
            {
                // Carrega flags globais do arquivo padrão
                _services.FastFlags.Load();
            }
            else
            {
                // Carrega as flags do perfil de jogo selecionado
                _services.FastFlags.Replace(profile.Flags);
            }
        }
        finally
        {
            _suppressCollectionRefresh = false;
        }

        RefreshView();
    }

    public void SelectProfileById(string profileId)
    {
        PopulateProfiles(profileId);
    }

    public void SelectProfileByPlaceId(string placeId)
    {
        var match = _services.GameProfiles.GetByPlaceId(placeId);
        if (match != null)
        {
            SelectProfileById(match.Id);
        }
        else
        {
            // Abre o painel de novo perfil com o Place ID preenchido
            NewProfilePanel.Visibility = Visibility.Visible;
            NewProfilePlaceInput.Text = placeId;
            NewProfileNameInput.Text = $"Place {placeId}";
            NewProfileNameInput.Focus();
        }
    }

    private async void DetectActiveGame_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var state = await _services.RobloxLogs.ReadLatestAsync().ConfigureAwait(true);
            if (!state.IsActive || string.IsNullOrWhiteSpace(state.PlaceId))
            {
                _status("Nenhum jogo ativo detectado no momento. Abra uma experiência no Roblox.");
                return;
            }

            var match = _services.GameProfiles.FindMatch(state);
            if (match != null)
            {
                SelectProfileById(match.Id);
                _status($"Perfil '{match.Name}' selecionado para o jogo ativo (Place {state.PlaceId}).");
                return;
            }

            // Não existe perfil ainda: sugere o nome oficial e cria
            var gameName = "Place " + state.PlaceId;
            if (!string.IsNullOrWhiteSpace(state.UniverseId))
            {
                var resolvedName = await _services.RobloxLogs.ResolveGameNameAsync(state.UniverseId).ConfigureAwait(true);
                if (!string.IsNullOrWhiteSpace(resolvedName) && resolvedName != "Roblox")
                {
                    gameName = resolvedName;
                }
            }

            NewProfilePanel.Visibility = Visibility.Visible;
            NewProfileNameInput.Text = gameName;
            NewProfilePlaceInput.Text = state.PlaceId;
            NewProfileNameInput.Focus();
            _status($"Jogo ativo detectado: {gameName}. Clique em 'Salvar Perfil' para criar.");
        }
        catch (Exception ex)
        {
            _status($"Erro ao detectar jogo: {ex.Message}");
        }
    }

    private void NewProfile_Click(object sender, RoutedEventArgs e)
    {
        NewProfilePanel.Visibility = NewProfilePanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        if (NewProfilePanel.Visibility == Visibility.Visible)
        {
            NewProfileNameInput.Clear();
            NewProfilePlaceInput.Clear();
            NewProfileNameInput.Focus();
        }
    }

    private void CancelNewProfile_Click(object sender, RoutedEventArgs e)
    {
        NewProfilePanel.Visibility = Visibility.Collapsed;
        NewProfileNameInput.Clear();
        NewProfilePlaceInput.Clear();
    }

    private void SaveNewProfile_Click(object sender, RoutedEventArgs e)
    {
        var name = NewProfileNameInput.Text.Trim();
        var placeInput = NewProfilePlaceInput.Text.Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            _status("Informe um nome para o perfil.");
            NewProfileNameInput.Focus();
            return;
        }

        var normalizedPlaceId = GameHubService.NormalizePlaceId(placeInput);
        if (string.IsNullOrWhiteSpace(normalizedPlaceId))
        {
            _status("Informe um Place ID ou link válido do Roblox.");
            NewProfilePlaceInput.Focus();
            return;
        }

        var currentFlags = _services.FastFlags.Flags
            .Where(f => f.Enabled)
            .ToDictionary(f => f.Name, f => f.Value, StringComparer.OrdinalIgnoreCase);

        var newProfile = new GameProfile
        {
            Name = name,
            PlaceId = normalizedPlaceId,
            Flags = currentFlags,
            TargetFps = _services.Settings.Current.TargetFps
        };

        _services.GameProfiles.Save(newProfile);
        NewProfilePanel.Visibility = Visibility.Collapsed;
        PopulateProfiles(newProfile.Id);
        _status($"Perfil '{name}' criado com sucesso para Place {normalizedPlaceId}.");
    }

    private void DeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (_currentEditingProfile == null) return;
        var answer = MessageBox.Show(
            $"Deseja excluir o perfil de jogo '{_currentEditingProfile.Name}'?",
            "Excluir Perfil de Jogo",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (answer != MessageBoxResult.Yes) return;

        var name = _currentEditingProfile.Name;
        _services.GameProfiles.Delete(_currentEditingProfile);
        PopulateProfiles("global");
        _status($"Perfil '{name}' excluído.");
    }

    private void FastFlagsView_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var stacked = ActualWidth > 0 && ActualWidth < 900;
        Grid.SetRow(MainActions, 0);
        Grid.SetColumn(MainActions, 0);
        Grid.SetColumnSpan(MainActions, stacked ? 2 : 1);
        MainActions.HorizontalAlignment = HorizontalAlignment.Left;

        Grid.SetRow(DangerActions, stacked ? 1 : 0);
        Grid.SetColumn(DangerActions, stacked ? 0 : 1);
        Grid.SetColumnSpan(DangerActions, stacked ? 2 : 1);
        DangerActions.Margin = stacked ? new Thickness(0, 8, 0, 0) : new Thickness(0);
        DangerActions.HorizontalAlignment = HorizontalAlignment.Left;
    }

    private bool MatchesFilter(object item)
    {
        if (item is not FastFlag flag) return false;
        var search = SearchInput?.Text?.Trim() ?? string.Empty;
        var selectedItem = TypeFilter?.SelectedItem as ComboBoxItem;
        var tag = selectedItem?.Tag?.ToString();
        var content = selectedItem?.Content?.ToString();

        var isAll = TypeFilter == null ||
                    TypeFilter.SelectedIndex <= 0 ||
                    string.IsNullOrWhiteSpace(tag) ||
                    tag.Equals("All", StringComparison.OrdinalIgnoreCase) ||
                    tag.Equals("Todos", StringComparison.OrdinalIgnoreCase) ||
                    (content != null && (content.Equals("Todos", StringComparison.OrdinalIgnoreCase) ||
                                         content.Equals("All", StringComparison.OrdinalIgnoreCase) ||
                                         content.Equals("Todas", StringComparison.OrdinalIgnoreCase)));

        var matchesType = isAll;
        if (!isAll)
        {
            var filterType = !string.IsNullOrWhiteSpace(tag) ? tag : content ?? string.Empty;
            matchesType = flag.Type.Equals(filterType, StringComparison.OrdinalIgnoreCase) ||
                          (filterType.Equals("Bool", StringComparison.OrdinalIgnoreCase) && (flag.Type.Equals("Boolean", StringComparison.OrdinalIgnoreCase) || flag.Type.Equals("Bool", StringComparison.OrdinalIgnoreCase))) ||
                          (filterType.Equals("Int", StringComparison.OrdinalIgnoreCase) && (flag.Type.Equals("Integer", StringComparison.OrdinalIgnoreCase) || flag.Type.Equals("Int", StringComparison.OrdinalIgnoreCase))) ||
                          (filterType.Equals("Float", StringComparison.OrdinalIgnoreCase) && (flag.Type.Equals("Double", StringComparison.OrdinalIgnoreCase) || flag.Type.Equals("Float", StringComparison.OrdinalIgnoreCase))) ||
                          (filterType.Equals("String", StringComparison.OrdinalIgnoreCase) && flag.Type.Equals("String", StringComparison.OrdinalIgnoreCase));
        }

        return matchesType &&
               (string.IsNullOrEmpty(search) || flag.Name.Contains(search, StringComparison.OrdinalIgnoreCase) || flag.Value.Contains(search, StringComparison.OrdinalIgnoreCase));
    }

    private void RefreshView()
    {
        if (_view is null || CountText is null) return;
        _view.Refresh();
        CountText.Text = $"{_view.Cast<object>().Count()} / {_services.FastFlags.Flags.Count} FastFlags";
        EmptyState.Visibility = _services.FastFlags.Flags.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateRamStatus();
    }

    private void UpdateRamStatus()
    {
        if (RamStatusText is null || RamStatusBanner is null) return;

        var memory = _services.Memory;
        var running = _services.Roblox.IsRunning;
        var targetVersion = memory.RunningRobloxVersion ?? _services.Roblox.GetActivePlayerVersion();
        var ramReady = OffsetsApplyToActiveBuild();
        var enabled = _services.FastFlags.Flags.Where(flag => flag.Enabled).ToArray();
        var covered = ramReady ? enabled.Count(flag => _services.Memory.HasRva(flag.Name)) : 0;

        var signature = $"{memory.OffsetsVersion}|{memory.OffsetCount}|{targetVersion}|{running}|{enabled.Length}|{covered}|{_services.Catalog.IsReady}|{_services.FastFlags.Flags.Count(flag => flag.IsCatalogMissing)}";
        if (_coverageSignature != signature)
        {
            _coverageSignature = signature;
            ApplyCatalogVerdicts();
            UpdateCatalogBanner();
        }

        if (ScanInlineButton is not null)
        {
            ScanInlineButton.IsEnabled = running && !_operationRunning;
            ScanInlineButton.ToolTip = running
                ? "Varre a memória do Roblox aberto e resolve os endereços RVAs desta build"
                : "Abra o Roblox para escanear a memória desta build";
        }

        if (string.IsNullOrWhiteSpace(targetVersion))
        {
            RamStatusText.Text = "RAM OFF — nenhuma instalação do Roblox foi encontrada. Instale o jogo pela aba Versões para ativar a injeção em memória.";
            RamStatusText.Foreground = NeutralBrush;
        }
        else if (!ramReady)
        {
            var loaded = string.IsNullOrWhiteSpace(memory.OffsetsVersion)
                ? "nenhuma tabela de offsets reconhecida"
                : $"os offsets carregados são de {memory.OffsetsVersion}";
            RamStatusText.Text = running
                ? $"RAM OFF — {loaded}, mas o jogo aberto é {targetVersion}. Clique em Escanear Offsets: a varredura local resolve os RVAs desta build e reaplica as flags na hora."
                : $"RAM OFF — {loaded} e a build instalada é {targetVersion}. Abra o jogo e use Escanear Offsets, ou carregue os offsets dela pela aba Versões.";
            RamStatusText.Foreground = WarnBrush;
        }
        else
        {
            var build = memory.OffsetsVersion ?? "varredura local";
            var injection = running ? "Injeção disponível agora." : "Abra o jogo para injetar.";
            if (enabled.Length == 0)
            {
                RamStatusText.Text = $"RAM pronta para {targetVersion} ({memory.OffsetCount} RVAs, {build}), mas nenhuma flag está ativa.";
                RamStatusText.Foreground = NeutralBrush;
            }
            else if (covered < enabled.Length)
            {
                var jsonOnly = enabled.Length - covered;
                var dead = enabled.Count(flag => flag.IsCatalogMissing);
                var tail = dead switch
                {
                    0 => $"as outras {jsonOnly} vão apenas no arquivo JSON",
                    _ when dead >= jsonOnly => $"as outras {jsonOnly} não existem nesta build (veja o aviso do catálogo)",
                    _ => $"as outras {jsonOnly} vão apenas no arquivo JSON — {dead} delas não existem nesta build"
                };
                RamStatusText.Text = $"RAM parcial — {covered} de {enabled.Length} flags ativas têm endereço nesta build ({memory.OffsetCount} RVAs, {build}); {tail}. {injection}";
                if (running)
                    RamStatusText.Text += " Se o jogo já passou do menu, use Atualizar mapa vivo para capturar flags registradas tarde.";
                RamStatusText.Foreground = WarnBrush;
            }
            else
            {
                RamStatusText.Text = $"RAM pronta — todas as {enabled.Length} flags ativas têm endereço nesta build ({memory.OffsetCount} RVAs, {build}). {injection}";
                RamStatusText.Foreground = ReadyBrush;
            }
        }
        RamStatusBanner.Visibility = Visibility.Visible;
    }

    private bool OffsetsApplyToActiveBuild()
    {
        var memory = _services.Memory;
        if (memory.OffsetCount == 0) return false;
        var target = memory.RunningRobloxVersion ?? _services.Roblox.GetActivePlayerVersion();
        if (string.IsNullOrWhiteSpace(target)) return false;
        // Unlabeled tables come from a live scan, so they describe the attached build.
        if (string.IsNullOrWhiteSpace(memory.OffsetsVersion)) return _services.Roblox.IsRunning;
        return MemoryService.VersionKeyMatches(memory.OffsetsVersion, target);
    }

    private void InitializeStudioToggle()
    {
        if (StudioToggle is null) return;
        StudioToggle.IsChecked = _services.Settings.Current.ApplyFlagsToStudio;
    }

    private async void StudioToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || StudioToggle is null) return;
        var enabled = StudioToggle.IsChecked == true;
        if (_services.Settings.Current.ApplyFlagsToStudio == enabled) return;
        _services.Settings.Current.ApplyFlagsToStudio = enabled;
        _services.Settings.Save();

        if (!enabled)
        {
            var cleared = await Task.Run(() => _services.Roblox.ClearStudioFastFlags());
            _status(cleared.Message);
            return;
        }

        var values = _services.FastFlags.ActiveValues(_services.Settings.Current.BlockTelemetry);
        var autoBackup = _services.Settings.Current.AutoBackup;
        var written = await Task.Run(() => _services.Roblox.PersistFastFlags(values, autoBackup));
        _status(written.Message);
    }

    private async Task EnsureCatalogAsync()
    {
        TryLoadCachedCatalog();
        if (_services.Catalog.IsReady) return;
        await RefreshCatalogAsync(force: false);
    }

    private void TryLoadCachedCatalog()
    {
        if (_services.Catalog.IsReady) { ApplyCatalogVerdicts(); UpdateCatalogBanner(); return; }
        if (_services.Catalog.TryLoadCached(null) is null) { UpdateCatalogBanner(); return; }
        ApplyCatalogVerdicts();
        UpdateCatalogBanner();
    }

    private async void RefreshCatalog_Click(object sender, RoutedEventArgs e)
    {
        await RefreshCatalogAsync(force: true);
        if (!_services.Catalog.IsReady)
            _status($"Catálogo indisponível: {_services.Catalog.LastError ?? "sem resposta da rede"}.");
    }

    private void RemoveMissing_Click(object sender, RoutedEventArgs e)
    {
        var dead = _services.FastFlags.Flags.Where(flag => flag.IsCatalogMissing).ToList();
        if (dead.Count == 0)
        {
            _status("Nenhuma flag inexistente para remover.");
            return;
        }

        var preview = string.Join(Environment.NewLine, dead.Take(8).Select(flag => "• " + flag.Name));
        if (dead.Count > 8) preview += $"{Environment.NewLine}… e mais {dead.Count - 8}";
        var owner = Window.GetWindow(this);
        var answer = owner is null
            ? MessageBox.Show($"Remover {dead.Count} flag(s) que não existem nesta build?\n\n{preview}", "Remover flags inexistentes", MessageBoxButton.YesNo, MessageBoxImage.Warning)
            : MessageBox.Show(owner, $"Remover {dead.Count} flag(s) que não existem nesta build?\n\n{preview}", "Remover flags inexistentes", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;

        foreach (var flag in dead)
        {
            _services.FastFlags.Flags.Remove(flag);
        }
        _services.FastFlags.Save();
        _services.Log.Info($"FastFlags: {dead.Count} flag(s) inexistente(s) removida(s) pelo usuário.");
        _coverageSignature = null;
        RefreshView();
        _status($"{dead.Count} flag(s) inexistente(s) removida(s).");
    }

    private async Task RefreshCatalogAsync(bool force)
    {
        if (_catalogBusy) return;
        _catalogBusy = true;
        if (CatalogRefreshButton is not null) CatalogRefreshButton.IsEnabled = false;
        try
        {
            UpdateCatalogBanner(fetching: true);
            await _services.Catalog.RefreshAsync(null, force);
            ApplyCatalogVerdicts();
            UpdateCatalogBanner();
        }
        finally
        {
            _catalogBusy = false;
            if (CatalogRefreshButton is not null) CatalogRefreshButton.IsEnabled = true;
        }
    }

    private void ApplyCatalogVerdicts()
    {
        // A flag that has an RVA in the offsets table of the active build is
        // injectable even when FVariables.txt does not list it: dynamic
        // DF-registered flags never appear there.
        var ramApplies = OffsetsApplyToActiveBuild();
        var catalogReady = _services.Catalog.IsReady;
        foreach (var flag in _services.FastFlags.Flags)
        {
            if (ramApplies && _services.Memory.HasRva(flag.Name))
            {
                flag.CatalogLabel = "RAM";
                flag.IsCatalogMissing = false;
                continue;
            }

            if (!catalogReady)
            {
                flag.CatalogLabel = "—";
                flag.IsCatalogMissing = false;
                continue;
            }

            switch (_services.Catalog.Classify(flag.Name))
            {
                case FlagCatalogState.Known:
                    flag.CatalogLabel = "OK";
                    flag.IsCatalogMissing = false;
                    break;
                default:
                    flag.CatalogLabel = "Ausente";
                    flag.IsCatalogMissing = true;
                    break;
            }
        }
    }

    private void UpdateCatalogBanner(bool fetching = false)
    {
        if (CatalogBanner is null || CatalogText is null) return;
        if (fetching)
        {
            CatalogText.Text = "Consultando o catálogo de FastFlags da build atual…";
            if (RemoveMissingButton is not null) RemoveMissingButton.Visibility = Visibility.Collapsed;
            CatalogBanner.Visibility = Visibility.Visible;
            return;
        }

        var catalog = _services.Catalog.Current;
        var ramCount = _services.FastFlags.Flags.Count(flag => flag.CatalogLabel == "RAM");
        if (catalog is null)
        {
            if (RemoveMissingButton is not null) RemoveMissingButton.Visibility = Visibility.Collapsed;
            CatalogText.Text = string.IsNullOrWhiteSpace(_services.Catalog.LastError)
                ? "Catálogo ainda não consultado. Atualize para conferir quais flags existem nesta build do Roblox."
                : $"Catálogo offline ({_services.Catalog.LastError}). As {ramCount} flags com endereço RAM continuam sendo injetadas; as demais não podem ser verificadas agora.";
            CatalogBanner.Visibility = Visibility.Visible;
            return;
        }

        var missing = _services.FastFlags.Flags.Count(flag => flag.IsCatalogMissing);
        if (RemoveMissingButton is not null)
        {
            RemoveMissingButton.Visibility = missing > 0 ? Visibility.Visible : Visibility.Collapsed;
            RemoveMissingButton.IsEnabled = missing > 0 && !_catalogBusy;
        }
        CatalogText.Text = missing > 0
            ? $"{missing} FastFlag(s) não existem nesta build — nem na RAM nem na lista de variáveis do Roblox. O jogo ignora esses nomes; remova ou substitua."
            : $"Todas as {_services.FastFlags.Flags.Count} flags salvas existem nesta build ({ramCount} com endereço RAM, o resto via lista de variáveis).";
        CatalogBanner.Visibility = Visibility.Visible;
    }

    private void ScheduleFilterRefresh()
    {
        _filterTimer.Stop();
        _filterTimer.Start();
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e) => ScheduleFilterRefresh();
    private void TypeFilter_SelectionChanged(object sender, SelectionChangedEventArgs e) => ScheduleFilterRefresh();
    private void Selection_Changed(object sender, SelectionChangedEventArgs e) => AdvancedBindButton.IsEnabled = FlagsGrid.SelectedItems.Count == 1;

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var selectedTypeItem = TypeInput.SelectedItem as ComboBoxItem;
            var flagType = selectedTypeItem?.Tag?.ToString() ?? selectedTypeItem?.Content?.ToString() ?? "String";
            _services.FastFlags.Add(NameInput.Text, ValueInput.Text, flagType);
            NameInput.Clear();
            ValueInput.Clear();

            if (_currentEditingProfile != null)
            {
                _currentEditingProfile.Flags = _services.FastFlags.Flags.Where(f => f.Enabled).ToDictionary(f => f.Name, f => f.Value, StringComparer.OrdinalIgnoreCase);
                _services.GameProfiles.Save(_currentEditingProfile);
            }

            _status("FastFlag adicionada.");
            RefreshView();
        }
        catch (ArgumentException ex) { _status(ex.Message); }
    }

    private void PickFromCatalog_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _status("Abrindo catálogo de FastFlags...");
            var browser = new FlagBrowserWindow(_services) { Owner = Window.GetWindow(this) };
            if (browser.ShowDialog() != true || string.IsNullOrWhiteSpace(browser.SelectedFlagName)) return;

            NameInput.Text = browser.SelectedFlagName;
            var typeTag = browser.SelectedFlagType ?? "String";
            foreach (var item in TypeInput.Items.OfType<ComboBoxItem>())
            {
                if (string.Equals(item.Tag?.ToString(), typeTag, StringComparison.OrdinalIgnoreCase))
                {
                    TypeInput.SelectedItem = item;
                    break;
                }
            }

            if (string.IsNullOrWhiteSpace(ValueInput.Text))
                ValueInput.Text = typeTag switch { "Bool" => "True", "Int" => "60", "Float" => "1.0", _ => string.Empty };

            NameInput.Focus();
            _status($"'{browser.SelectedFlagName}' selecionada do catálogo. Ajuste o valor e clique em Adicionar.");
        }
        catch (Exception ex)
        {
            _status($"Erro ao abrir o catálogo: {ex.Message}");
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_currentEditingProfile != null)
        {
            _currentEditingProfile.Flags = _services.FastFlags.Flags
                .Where(f => f.Enabled)
                .ToDictionary(f => f.Name, f => f.Value, StringComparer.OrdinalIgnoreCase);
            _services.GameProfiles.Save(_currentEditingProfile);
            _status($"Perfil de jogo '{_currentEditingProfile.Name}' salvo com {_currentEditingProfile.Flags.Count} flags.");
        }
        else
        {
            _services.FastFlags.Save();
            _status("FastFlags salvas em user_flags.json.");
        }
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (_operationRunning) return;
        Save_Click(sender, e);
        _operationRunning = true;
        try
        {
            var values = _services.FastFlags.ActiveValues(_services.Settings.Current.BlockTelemetry);
            var models = _services.FastFlags.Flags.ToArray();
            var dfLock = _services.Settings.Current.DfLock;
            var autoBackup = _services.Settings.Current.AutoBackup;
            var safeMode = _services.Settings.Current.SafeMode;
            var result = await Task.Run(() => _services.Roblox.ApplyFastFlags(values, models, dfLock, autoBackup, safeMode));
            _status(result.Message);
            UpdateRamStatus();
        }
        finally { _operationRunning = false; }
    }

    private async void AutoFix_Click(object sender, RoutedEventArgs e)
    {
        if (_operationRunning) return;
        _operationRunning = true;
        AutoFixButton.IsEnabled = false;
        _status("Analisando FastFlags e diagnosticando compatibilidade com o Roblox...");
        try
        {
            var result = await Task.Run(() => ConflictResolutionService.AnalyzeAndAutoFix(_services.FastFlags.Flags, _services, killDanglingRoblox: true));
            _services.FastFlags.Save();
            RefreshView();

            if (result.ConflictsFound > 0 || result.CleanedDanglingInstances)
            {
                var summary = $"Diagnóstico concluído: {result.ConflictsFound} conflito(s) corrigido(s). Arquivo ClientAppSettings sincronizado do zero! Abra o jogo agora.";
                _status(summary);
                MessageBox.Show(
                    $"{summary}\n\nAções realizadas:\n" + string.Join("\n• ", result.FixedActions),
                    "Rikeoware - Diagnóstico e Reparo Concluído",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            else
            {
                _status("Diagnóstico: nenhuma inconsistência encontrada. As flags estão saudáveis e sincronizadas.");
                MessageBox.Show(
                    "Nenhum conflito crítico foi detectado nas suas flags.\nO arquivo ClientAppSettings.json foi regravado limpo para garantir que o Roblox aplique as flags na inicialização.",
                    "Rikeoware - Diagnóstico Concluído",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            _status($"Erro no diagnóstico: {ex.Message}");
        }
        finally
        {
            AutoFixButton.IsEnabled = true;
            _operationRunning = false;
        }
    }

    private async void ScanOffsets_Click(object sender, RoutedEventArgs e)
    {
        if (_operationRunning) return;
        _operationRunning = true;
        ScanOffsetsButton.IsEnabled = false;
        if (ScanInlineButton is not null) ScanInlineButton.IsEnabled = false;
        _status("Executando varredura AOB na memória do Roblox...");
        try
        {
            var result = await _services.Memory.ForceAobScanAsync();
            if (result.Success && _services.Roblox.IsRunning)
            {
                _status($"{result.Message} Reaplicando flags na RAM...");
                var values = _services.FastFlags.ActiveValues(_services.Settings.Current.BlockTelemetry);
                var models = _services.FastFlags.Flags.ToArray();
                var apply = await Task.Run(() => _services.Roblox.ApplyFastFlags(
                    values,
                    models,
                    _services.Settings.Current.DfLock,
                    _services.Settings.Current.AutoBackup,
                    _services.Settings.Current.SafeMode));
                _status($"{result.Message} {apply.Message}");
            }
            else
            {
                _status(result.Message);
            }
        }
        catch (Exception ex)
        {
            _status($"Erro na varredura AOB: {ex.Message}");
        }
        finally
        {
            ScanOffsetsButton.IsEnabled = true;
            _operationRunning = false;
            _coverageSignature = null;
            RefreshView();
        }
    }

    private async void RefreshLiveMap_Click(object sender, RoutedEventArgs e)
    {
        if (_operationRunning) return;
        if (!_services.Roblox.IsRunning)
        {
            _status("Abra o Roblox primeiro: o mapa vivo só existe com o jogo em execução.");
            return;
        }

        _operationRunning = true;
        RefreshLiveMapButton.IsEnabled = false;
        _status("Reenumerando o mapa vivo de flags do Roblox...");
        try
        {
            var refresh = await Task.Run(() => _services.Memory.RefreshLiveFlagMap());
            if (!refresh.Success)
            {
                _status(refresh.Message);
                return;
            }

            var resolved = refresh.NewRvas > 0
                ? $" {refresh.NewRvas} RVA(s) novos incorporados. Reaplicando flags na RAM..."
                : " Nenhuma flag nova registrada desde a última leitura.";
            _status(refresh.Message + resolved);

            if (refresh.NewRvas > 0)
            {
                var values = _services.FastFlags.ActiveValues(_services.Settings.Current.BlockTelemetry);
                var models = _services.FastFlags.Flags.ToArray();
                var apply = await Task.Run(() => _services.Roblox.ApplyFastFlags(
                    values,
                    models,
                    _services.Settings.Current.DfLock,
                    _services.Settings.Current.AutoBackup,
                    _services.Settings.Current.SafeMode));
                _status($"{refresh.Message} {apply.Message}");
            }
        }
        catch (Exception ex)
        {
            _status($"Erro ao atualizar o mapa vivo: {ex.Message}");
        }
        finally
        {
            RefreshLiveMapButton.IsEnabled = true;
            _operationRunning = false;
            _coverageSignature = null;
            RefreshView();
        }
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        if (_services.FastFlags.Flags.Count == 0) return;
        FlagsGrid.SelectAll();
        _status($"{FlagsGrid.SelectedItems.Count} FastFlags selecionadas.");
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        var selected = FlagsGrid.SelectedItems.OfType<FastFlag>().ToList();
        if (selected.Count == 0 && FlagsGrid.SelectedItem is FastFlag single) selected.Add(single);
        if (selected.Count == 0) { _status("Selecione ao menos uma FastFlag para remover."); return; }
        _suppressCollectionRefresh = true;
        try { foreach (var flag in selected) _services.FastFlags.Flags.Remove(flag); }
        finally { _suppressCollectionRefresh = false; }

        if (_currentEditingProfile != null)
        {
            _currentEditingProfile.Flags = _services.FastFlags.Flags.Where(f => f.Enabled).ToDictionary(f => f.Name, f => f.Value, StringComparer.OrdinalIgnoreCase);
            _services.GameProfiles.Save(_currentEditingProfile);
        }
        else
        {
            _services.FastFlags.Save();
        }

        _status($"{selected.Count} FastFlag(s) removida(s).");
        RefreshView();
    }

    private void AdvancedBind_Click(object sender, RoutedEventArgs e)
    {
        if (FlagsGrid.SelectedItems.Count != 1 || FlagsGrid.SelectedItem is not FastFlag flag) return;
        var dialog = new HotkeyEditorWindow(flag, _services.Hotkeys) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true)
        {
            _services.FastFlags.Save();
            _status($"Atalho de '{flag.Name}' salvo.");
            RefreshView();
        }
    }

    private async void ClearAll_Click(object sender, RoutedEventArgs e)
    {
        if (_operationRunning) return;
        if (_services.FastFlags.Flags.Count == 0) { _status("Não há FastFlags salvas para excluir."); return; }
        var answer = MessageBox.Show(
            $"Excluir todas as {_services.FastFlags.Flags.Count} FastFlags salvas?\n\nIsso também remove o ClientAppSettings.json das versões do Roblox.",
            "Excluir todas as FastFlags",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;

        var flagsSnapshot = _services.FastFlags.Flags.ToList();
        _services.FastFlags.Clear();
        _services.FastFlags.Save();
        _operationRunning = true;
        try
        {
            var result = await Task.Run(() => _services.Roblox.ClearFastFlags(flagsSnapshot));
            FlagsGrid.UnselectAll();
            RefreshView();
            _status($"Todas as FastFlags foram excluídas. {result.Message}");
        }
        finally { _operationRunning = false; }
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new JsonImportWindow { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true) return;
        try
        {
            _services.FastFlags.ImportJson(dialog.JsonText);
            Save_Click(sender, e);
            if (SearchInput != null) SearchInput.Text = string.Empty;
            if (TypeFilter != null) TypeFilter.SelectedIndex = 0;
            _status("FastFlags importadas com sucesso.");
            RefreshView();
        }
        catch (Exception ex) { _status($"Importação falhou: {ex.Message}"); }
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Title = "Exportar FastFlags", Filter = "JSON (*.json)|*.json", FileName = "fastflags.json" };
        if (dialog.ShowDialog() != true) return;
        try { _services.FastFlags.Export(dialog.FileName); _status("FastFlags exportadas."); }
        catch (Exception ex) { _status($"Exportação falhou: {ex.Message}"); }
    }

    private void OpenAiAssistant_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow mainWindow)
        {
            mainWindow.OpenNoozyAiWithPrompt("Analise meu computador e minhas flags atuais e recomende a melhor configuração para o meu jogo.");
        }
        else
        {
            _status("Abra a aba Noozy AI no menu lateral para conversar com o assistente.");
        }
    }

    private void PresetBlueLock_Click(object sender, RoutedEventArgs e)
    {
        if (GameProfilesRepository.ApplyPreset("bluelock", _services.FastFlags, _services.Roblox, _services.Audio))
        {
            RefreshView();
            _status("Preset Blue Lock Rivals aplicado com sucesso: Giro 360, zero delay e 240 FPS.");
        }
    }

    private void PresetRivals_Click(object sender, RoutedEventArgs e)
    {
        if (GameProfilesRepository.ApplyPreset("rivals", _services.FastFlags, _services.Roblox, _services.Audio))
        {
            RefreshView();
            _status("Preset Rivals (FPS) aplicado com sucesso: mira limpa, texturas nítidas e 240 FPS.");
        }
    }

    private void PresetBloxFruits_Click(object sender, RoutedEventArgs e)
    {
        if (GameProfilesRepository.ApplyPreset("bloxfruits", _services.FastFlags, _services.Roblox, _services.Audio))
        {
            RefreshView();
            _status("Preset Blox Fruits aplicado com sucesso: otimização máxima para farm contínuo e PvP.");
        }
    }

    private void PresetDaHood_Click(object sender, RoutedEventArgs e)
    {
        if (GameProfilesRepository.ApplyPreset("dahood", _services.FastFlags, _services.Roblox, _services.Audio))
        {
            RefreshView();
            _status("Preset Da Hood aplicado com sucesso: latência mínima de input e sem sombras pesadas.");
        }
    }
}
