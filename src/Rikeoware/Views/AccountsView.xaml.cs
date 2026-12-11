using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Rikeoware.Models;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class AccountsView : UserControl
{
    private static readonly SolidColorBrush StatusValidBrush = new(Color.FromRgb(0x3C, 0xD0, 0x70));
    private static readonly SolidColorBrush StatusRunningBrush = new(Color.FromRgb(0x8B, 0x73, 0xF6));
    private static readonly SolidColorBrush StatusPendingBrush = new(Color.FromRgb(0xE5, 0xA9, 0x3C));
    private static readonly SolidColorBrush StatusInvalidBrush = new(Color.FromRgb(0xE5, 0x48, 0x4D));

    static AccountsView()
    {
        StatusValidBrush.Freeze();
        StatusRunningBrush.Freeze();
        StatusPendingBrush.Freeze();
        StatusInvalidBrush.Freeze();
    }

    private readonly AppServices _services;
    private readonly Action<string> _status;
    private readonly List<AccountRow> _rows = [];

    public AccountsView(AppServices services, Action<string> status)
    {
        _services = services;
        _status = status;
        InitializeComponent();
        Loaded += AccountsView_Loaded;
        Unloaded += AccountsView_Unloaded;
    }

    private void AccountsView_Loaded(object sender, RoutedEventArgs e)
    {
        _services.MultiInstance.InstancesChanged -= InstancesChanged;
        _services.MultiInstance.InstancesChanged += InstancesChanged;
        RefreshRows();
    }

    private void AccountsView_Unloaded(object sender, RoutedEventArgs e) => _services.MultiInstance.InstancesChanged -= InstancesChanged;

    private void AddAccount_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var win = new AccountLoginWindow(_services.RobloxAuth, _services.Accounts, _services.Log)
            {
                Owner = Window.GetWindow(this)
            };
            if (win.ShowDialog() == true && win.ResultAccount is not null)
            {
                RefreshRows();
                SelectAccount(win.ResultAccount.Id);
                _status($"Conta @{win.ResultAccount.Username} adicionada com sucesso.");
            }
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Falha ao abrir tela de login: {ex.Message}");
            _status("Não foi possível abrir o navegador de login interno.");
        }
    }

    private void ImportCookie_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var win = new AccountLoginWindow(_services.RobloxAuth, _services.Accounts, _services.Log, startWithCookieDrawer: true)
            {
                Owner = Window.GetWindow(this)
            };
            if (win.ShowDialog() == true && win.ResultAccount is not null)
            {
                RefreshRows();
                SelectAccount(win.ResultAccount.Id);
                _status($"Conta @{win.ResultAccount.Username} importada com sucesso.");
            }
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Falha ao abrir importação de cookie: {ex.Message}");
            _status("Não foi possível abrir a importação de cookie.");
        }
    }

    private async void Play_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: AccountRow row }) return;
        SetRowStatus(row.Account.Id, "Obtendo autenticação e iniciando Roblox...");
        _status($"Iniciando Roblox para {row.DisplayName}...");

        try
        {
            var result = await _services.AccountLaunch.LaunchAsync(row.Account);
            if (result.Success)
            {
                var pidText = result.PlayerProcessId.HasValue ? $" · PID {result.PlayerProcessId}" : string.Empty;
                SetRowStatus(row.Account.Id, $"Roblox em execução{pidText}");
                _status(result.Message);
            }
            else
            {
                SetRowStatus(row.Account.Id, result.Message);
                _status($"Falha ao iniciar: {result.Message}");
            }
            RefreshRows();
        }
        catch (OperationCanceledException)
        {
            SetRowStatus(row.Account.Id, "Inicialização cancelada.");
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Contas: erro ao iniciar ({ex.Message}).");
            SetRowStatus(row.Account.Id, "Erro ao iniciar o Roblox nesta conta.");
        }
    }

    private async void Validate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: AccountRow row }) return;
        SetRowStatus(row.Account.Id, "Validando sessão com o Roblox...");
        _status($"Validando sessão de @{row.Account.Username}...");

        try
        {
            var cookie = row.Account.GetSecurityToken();
            if (string.IsNullOrWhiteSpace(cookie))
            {
                SetRowStatus(row.Account.Id, "Token de segurança não encontrado.");
                _status("Esta conta não possui token salvo. Adicione-a novamente.");
                return;
            }

            var validation = await _services.RobloxAuth.ValidateSessionAsync(cookie);
            if (validation.Success)
            {
                var avatarUrl = await _services.RobloxAuth.GetAvatarHeadshotAsync(validation.UserId);
                _services.Accounts.CreateOrUpdate(
                    cookie: cookie,
                    userId: validation.UserId,
                    username: validation.Username,
                    displayName: validation.DisplayName,
                    avatarUrl: avatarUrl
                );
                _status($"Conta @{validation.Username} validada com sucesso!");
            }
            else
            {
                row.Account.IsValid = false;
                _services.Accounts.Update(row.Account);
                _status($"Sessão inválida para @{row.Account.Username}: {validation.Error}");
            }
            RefreshRows();
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Contas: falha na validação ({ex.Message}).");
            SetRowStatus(row.Account.Id, "Falha na conexão ao validar.");
        }
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: AccountRow row }) return;
        var instance = _services.MultiInstance.GetTrackedInstances().FirstOrDefault(x => x.AccountId.Equals(row.Account.Id, StringComparison.OrdinalIgnoreCase));
        if (instance is null)
        {
            SetRowStatus(row.Account.Id, "Nenhuma instância rastreada.");
            return;
        }
        var success = _services.MultiInstance.Stop(instance.ProcessId, out var message);
        SetRowStatus(row.Account.Id, success ? "Instância encerrada." : message);
        _status(message);
        RefreshRows();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: AccountRow row }) return;

        if (_services.MultiInstance.GetTrackedInstances().Any(instance => instance.AccountId.Equals(row.Account.Id, StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show("Encerre a instância do Roblox antes de remover esta conta.", "Rikeoware", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var confirm = MessageBox.Show($"Deseja remover a conta @{row.Account.Username} do Rikeoware?", "Remover Conta", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        if (_services.Accounts.Remove(row.Account.Id))
        {
            RefreshRows();
            _status("Conta removida.");
        }
    }

    private void InstancesChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(new Action(RefreshRows));

    private void AccountList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AccountList.SelectedItem is AccountRow row)
            _status($"Conta selecionada: @{row.Account.Username} ({row.DisplayName}).");
    }

    private void RefreshRows()
    {
        var tracked = _services.MultiInstance.GetTrackedInstances();
        var isStreaming = _services.Settings.Current.StreamingModeEnabled;
        _rows.Clear();
        _rows.AddRange(_services.Accounts.GetAll().Select(account =>
        {
            var instance = tracked.FirstOrDefault(x => x.AccountId.Equals(account.Id, StringComparison.OrdinalIgnoreCase));
            return new AccountRow(account, instance, isStreaming);
        }));
        AccountList.ItemsSource = null;
        AccountList.ItemsSource = _rows;
        EmptyState.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SelectAccount(string accountId)
    {
        var row = _rows.FirstOrDefault(value => value.Account.Id.Equals(accountId, StringComparison.OrdinalIgnoreCase));
        if (row is null) return;
        AccountList.SelectedItem = row;
        AccountList.ScrollIntoView(row);
    }

    private void SetRowStatus(string accountId, string status)
    {
        var row = _rows.FirstOrDefault(x => x.Account.Id.Equals(accountId, StringComparison.OrdinalIgnoreCase));
        if (row is null) return;
        row.SetStatus(status);
        AccountList.ItemsSource = null;
        AccountList.ItemsSource = _rows;
    }

    private sealed class AccountRow
    {
        public AccountProfile Account { get; }
        private readonly bool _streamingModeEnabled;
        private string? _customStatus;

        public string DisplayName => _streamingModeEnabled
            ? "Conta protegida"
            : !string.IsNullOrWhiteSpace(Account.DisplayName)
                ? Account.DisplayName
                : !string.IsNullOrWhiteSpace(Account.Username)
                    ? Account.Username
                    : Account.Label;

        public string UsernameTag => _streamingModeEnabled
            ? "@••••"
            : !string.IsNullOrWhiteSpace(Account.Username)
                ? $"@{Account.Username}"
                : "@desconhecido";

        public string UserIdTag => _streamingModeEnabled
            ? "ID: ••••"
            : !string.IsNullOrWhiteSpace(Account.UserId)
                ? $"ID: {Account.UserId}"
                : "ID: N/A";

        public string? AvatarUrl => Account.AvatarUrl;

        public bool IsRunning { get; }
        public int? ProcessId { get; }

        public Visibility StopButtonVisibility => IsRunning ? Visibility.Visible : Visibility.Collapsed;

        public SolidColorBrush StatusColorBrush => IsRunning
            ? StatusRunningBrush
            : Account.IsValid
                ? StatusValidBrush
                : StatusInvalidBrush;

        public string Status => _customStatus ?? (IsRunning
            ? $"Em jogo · PID {ProcessId}"
            : Account.IsValid
                ? "Sessão ativa"
                : "Sessão expirada / inválida");

        public string Detail => _streamingModeEnabled ? "Sessão protegida" : Account.Detail;

        public AccountRow(AccountProfile account, RobloxInstanceInfo? instance, bool streamingModeEnabled)
        {
            Account = account;
            _streamingModeEnabled = streamingModeEnabled;
            IsRunning = instance is not null;
            ProcessId = instance?.ProcessId;
        }

        public void SetStatus(string status)
        {
            _customStatus = PrivacyMaskService.Mask(status, _streamingModeEnabled, new[] { Account.Label, Account.Username, Account.DisplayName, Account.Alias });
        }
    }
}

