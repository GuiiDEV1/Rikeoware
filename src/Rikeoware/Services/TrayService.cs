using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Hardcodet.Wpf.TaskbarNotification;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed class TrayActions
{
    public Action? ApplyFastFlags { get; init; }
    public Action? ClearFastFlags { get; init; }
    public Action? UnlockFps { get; init; }
    public Action? OpenPresets { get; init; }
    public Action? OpenSettings { get; init; }
    public Action? OpenHistory { get; init; }
}

/// <summary>
/// WPF-native tray icon. The previous implementation used WinForms
/// NotifyIcon, which forced the whole Windows Forms stack to load during
/// window construction (~600 ms) and shipped ~23 MB of unused runtime.
/// </summary>
public sealed class TrayService : IDisposable
{
    private TaskbarIcon? _icon;
    private MenuItem? _statusItem;
    private MenuItem? _gameItem;
    private MenuItem? _locationItem;
    private Window? _window;
    private TrayActions _actions = new();
    public bool IsExitRequested { get; private set; }

    public void Initialize(Window window, TrayActions? actions = null)
    {
        _window = window;
        _actions = actions ?? new TrayActions();
        _icon = new TaskbarIcon
        {
            ToolTipText = "Rikeoware",
            IconSource = LoadIconSource(),
            ContextMenu = BuildMenu()
        };
        _icon.TrayMouseDoubleClick += (_, _) => ShowWindow();
    }

    public void Configure(TrayActions actions)
    {
        _actions = actions;
        if (_icon is null) return;
        _icon.ContextMenu = BuildMenu();
    }

    private static BitmapImage LoadIconSource()
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri("pack://application:,,,/Assets/rikeoware-logo.png", UriKind.Absolute);
        image.DecodePixelWidth = 64;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();
        var header = new MenuItem { Header = "Rikeoware", IsEnabled = false, FontWeight = FontWeights.Bold };
        _statusItem = new MenuItem { Header = "Roblox: verificando…", IsEnabled = false };
        _gameItem = new MenuItem { Header = "Jogo: aguardando sessão", IsEnabled = false };
        _locationItem = new MenuItem { Header = "Servidor: localização indisponível", IsEnabled = false };
        menu.Items.Add(header);
        menu.Items.Add(new Separator());
        menu.Items.Add(_statusItem);
        menu.Items.Add(_gameItem);
        menu.Items.Add(_locationItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateItem("Abrir", ShowWindow));
        menu.Items.Add(CreateItem("Aplicar FastFlags", () => Invoke(_actions.ApplyFastFlags)));
        menu.Items.Add(CreateItem("Limpar FastFlags", () => Invoke(_actions.ClearFastFlags)));
        menu.Items.Add(CreateItem("Destravar FPS", () => Invoke(_actions.UnlockFps)));
        menu.Items.Add(CreateItem("Abrir presets", () => Invoke(_actions.OpenPresets)));
        menu.Items.Add(CreateItem("Histórico", () => Invoke(_actions.OpenHistory)));
        menu.Items.Add(CreateItem("Configurações", () => Invoke(_actions.OpenSettings)));
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateItem("Sair", RequestExit));
        return menu;
    }

    private static MenuItem CreateItem(string header, Action action) =>
        new() { Header = header, Command = new RelayCommand(action) };

    public void UpdateContext(bool running, string? game, ServerLocation location, bool regionTrackingEnabled)
    {
        if (_statusItem is null) return;
        var dispatcher = _window?.Dispatcher ?? Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            if (dispatcher.HasShutdownStarted) return;
            dispatcher.BeginInvoke(() => UpdateContext(running, game, location, regionTrackingEnabled));
            return;
        }

        _statusItem.Header = running ? "Roblox: em execução" : "Roblox: offline";
        _gameItem!.Header = string.IsNullOrWhiteSpace(game) ? "Jogo: aguardando sessão" : $"Jogo: {Trim(game, 42)}";
        _locationItem!.Header = !regionTrackingEnabled
            ? "Servidor: ative a localização nas configurações"
            : location.State == "Connected" ? $"Servidor: {Trim(location.Display, 42)}" : "Servidor: localização indisponível";
    }

    public void HideToTray() => _window?.Hide();

    public void RequestExit()
    {
        if (IsExitRequested) return;
        IsExitRequested = true;

        // The notify icon still owns the menu callback that called us; queue
        // the shutdown until that callback has unwound.
        var dispatcher = _window?.Dispatcher ?? Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted) return;

        try
        {
            dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                var application = Application.Current;
                if (application is not null && !application.Dispatcher.HasShutdownStarted)
                    application.Shutdown();
            }));
        }
        catch (InvalidOperationException)
        {
            // Dispatcher already shutting down; IsExitRequested still stops a redirect to tray.
        }
    }

    private void ShowWindow()
    {
        if (_window is null) return;
        _window.Show();
        _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private static void Invoke(Action? action)
    {
        try { action?.Invoke(); } catch { }
    }

    private static string Trim(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";

    public void Dispose()
    {
        var icon = _icon;
        _icon = null;
        try { icon?.Dispose(); } catch { }
    }

    private sealed class RelayCommand(Action execute) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }
}
