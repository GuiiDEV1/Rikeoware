using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Rikeoware.Models;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class AccountLoginWindow : Window
{
    private readonly RobloxAuthService _authService;
    private readonly AccountService _accountService;
    private readonly LogService _log;
    private readonly DispatcherTimer _cookieTimer;
    private bool _isProcessing;

    public AccountProfile? ResultAccount { get; private set; }

    private readonly bool _startWithCookieDrawer;

    public AccountLoginWindow(RobloxAuthService authService, AccountService accountService, LogService log, bool startWithCookieDrawer = false)
    {
        _authService = authService;
        _accountService = accountService;
        _log = log;
        _startWithCookieDrawer = startWithCookieDrawer;

        InitializeComponent();

        if (_startWithCookieDrawer)
        {
            CookieDrawer.Visibility = Visibility.Visible;
        }

        _cookieTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(1000)
        };
        _cookieTimer.Tick += CookieTimer_Tick;

        Loaded += AccountLoginWindow_Loaded;
        Unloaded += AccountLoginWindow_Unloaded;
    }

    private async void AccountLoginWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var dataFolder = Path.Combine(AppPaths.DataDirectory, "WebViewData", "login_session");
            Directory.CreateDirectory(dataFolder);

            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: dataFolder);
            await LoginBrowser.EnsureCoreWebView2Async(env);

            // Configure browser settings
            LoginBrowser.CoreWebView2.Settings.IsStatusBarEnabled = false;
            LoginBrowser.CoreWebView2.Settings.AreDevToolsEnabled = false;

            // Clear previous cookies for a fresh login
            LoginBrowser.CoreWebView2.CookieManager.DeleteAllCookies();

            LoginBrowser.NavigationCompleted += LoginBrowser_NavigationCompleted;
            LoginBrowser.CoreWebView2.Navigate("https://www.roblox.com/login");

            _cookieTimer.Start();
        }
        catch (Exception ex)
        {
            _log.Warning($"AccountLoginWindow: falha ao inicializar WebView2 ({ex.Message})");
            HeaderStatusText.Text = "Não foi possível carregar o Chromium. Use a opção de colar cookie abaixo.";
            CookieDrawer.Visibility = Visibility.Visible;
        }
    }

    private void AccountLoginWindow_Unloaded(object sender, RoutedEventArgs e)
    {
        _cookieTimer.Stop();
    }

    private async void CookieTimer_Tick(object? sender, EventArgs e)
    {
        if (_isProcessing || LoginBrowser.CoreWebView2 is null) return;

        try
        {
            var cookies = await LoginBrowser.CoreWebView2.CookieManager.GetCookiesAsync("https://www.roblox.com");
            var secCookie = cookies.FirstOrDefault(c => string.Equals(c.Name, ".ROBLOSECURITY", StringComparison.OrdinalIgnoreCase));

            if (secCookie is not null && !string.IsNullOrWhiteSpace(secCookie.Value))
            {
                await ProcessCookieAsync(secCookie.Value);
            }
        }
        catch (Exception ex)
        {
            _log.Warning($"AccountLoginWindow: erro na checagem de cookies ({ex.Message})");
        }
    }

    private async void LoginBrowser_NavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_isProcessing || LoginBrowser.CoreWebView2 is null) return;

        try
        {
            var currentUrl = LoginBrowser.CoreWebView2.Source;
            if (currentUrl.Contains("roblox.com/home") || currentUrl.Contains("roblox.com/discover"))
            {
                // User was redirected to home, meaning login is definitely complete
                var cookies = await LoginBrowser.CoreWebView2.CookieManager.GetCookiesAsync("https://www.roblox.com");
                var secCookie = cookies.FirstOrDefault(c => string.Equals(c.Name, ".ROBLOSECURITY", StringComparison.OrdinalIgnoreCase));
                if (secCookie is not null && !string.IsNullOrWhiteSpace(secCookie.Value))
                {
                    await ProcessCookieAsync(secCookie.Value);
                }
            }
        }
        catch (Exception ex)
        {
            _log.Warning($"AccountLoginWindow: navegação completada com erro ({ex.Message})");
        }
    }

    private async Task ProcessCookieAsync(string cookie)
    {
        if (_isProcessing) return;
        _isProcessing = true;
        _cookieTimer.Stop();

        LoadingOverlay.Visibility = Visibility.Visible;
        OverlayMessage.Text = "Login detectado! Validando perfil e avatar...";
        HeaderStatusText.Text = "Autenticando conta no Roblox...";

        try
        {
            var validation = await _authService.ValidateSessionAsync(cookie);
            if (!validation.Success)
            {
                _isProcessing = false;
                LoadingOverlay.Visibility = Visibility.Collapsed;
                HeaderStatusText.Text = $"Falha ao validar conta: {validation.Error}";
                _cookieTimer.Start();
                return;
            }

            OverlayMessage.Text = $"Conta @{validation.Username} identificada! Salvando...";
            var avatarUrl = await _authService.GetAvatarHeadshotAsync(validation.UserId);

            var account = _accountService.CreateOrUpdate(
                cookie: cookie,
                userId: validation.UserId,
                username: validation.Username,
                displayName: validation.DisplayName,
                avatarUrl: avatarUrl
            );

            ResultAccount = account;
            _log.Info($"Conta adicionada com sucesso: @{account.Username} (ID {account.UserId}) via Chromium.");

            await Task.Delay(600);
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            _isProcessing = false;
            LoadingOverlay.Visibility = Visibility.Collapsed;
            _log.Warning($"AccountLoginWindow: erro ao processar cookie ({ex.Message})");
            MessageBox.Show($"Ocorreu um erro ao validar a conta: {ex.Message}", "Rikeoware", MessageBoxButton.OK, MessageBoxImage.Warning);
            _cookieTimer.Start();
        }
    }

    private void ToggleCookie_Click(object sender, RoutedEventArgs e)
    {
        CookieDrawer.Visibility = CookieDrawer.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        if (CookieDrawer.Visibility == Visibility.Visible)
        {
            ManualCookieInput.Focus();
        }
    }

    private async void SubmitManualCookie_Click(object sender, RoutedEventArgs e)
    {
        var cookie = ManualCookieInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(cookie))
        {
            MessageBox.Show("Cole o valor do cookie .ROBLOSECURITY antes de prosseguir.", "Rikeoware", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // Clean common prefixes if pasted with key name
        if (cookie.StartsWith(".ROBLOSECURITY=", StringComparison.OrdinalIgnoreCase))
        {
            cookie = cookie[".ROBLOSECURITY=".Length..].Trim();
        }

        await ProcessCookieAsync(cookie);
    }

    private void Reload_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            LoginBrowser.CoreWebView2?.Reload();
        }
        catch { }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
