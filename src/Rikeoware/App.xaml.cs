using System.Windows;
using System.Windows.Threading;
using System.Threading;
using Rikeoware.Services;
using Rikeoware.Views;
using Wpf.Ui.Appearance;

namespace Rikeoware;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;

    protected override async void OnStartup(StartupEventArgs e)
    {
        StartupTrace.Mark("OnStartup begin");
        base.OnStartup(e);

        if (InstallService.IsUninstallRequested(e.Args))
        {
            InstallService.Uninstall(e.Args);
            Shutdown();
            Environment.Exit(0);
            return;
        }

        if (InstallService.ShouldInstall(e.Args))
        {
            if (InstallService.PerformInstallAndRelaunch(e.Args))
            {
                Shutdown();
                Environment.Exit(0);
                return;
            }
        }

        _singleInstanceMutex = new Mutex(true, "Rikeoware_SingleInstance_Mutex", out var createdNew);
        var interceptedLaunch = RobloxLaunchHandler.TryGetLaunchUri(e.Args);
        if (!createdNew)
        {
            if (interceptedLaunch is not null)
            {
                RobloxLaunchHandler.ForwardToRunningInstance(interceptedLaunch);
            }
            else
            {
                try
                {
                    if (EventWaitHandle.TryOpenExisting("Rikeoware_WakeWindow_Event", out var wakeHandle))
                    {
                        wakeHandle.Set();
                        wakeHandle.Dispose();
                    }
                }
                catch { }
            }

            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            Shutdown();
            return;
        }

        EventWaitHandle? wakeEvent = null;
        try
        {
            wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Rikeoware_WakeWindow_Event");
            ThreadPool.RegisterWaitForSingleObject(wakeEvent, (_, _) =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (MainWindow is Window w)
                    {
                        if (!w.IsVisible) w.Show();
                        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
                        w.Activate();
                        w.Focus();
                    }
                }));
            }, null, -1, false);
        }
        catch { }

        EventWaitHandle? launchEvent = null;
        try
        {
            launchEvent = new EventWaitHandle(false, EventResetMode.AutoReset, RobloxLaunchHandler.LaunchEventName);
            ThreadPool.RegisterWaitForSingleObject(launchEvent, (_, _) =>
            {
                var pendingUri = RobloxLaunchHandler.TakePendingUri();
                if (pendingUri is null) return;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (MainWindow is MainWindow main) main.HandleRobloxLaunch(pendingUri);
                    else if (MainWindow is WebShellWindow shell) shell.HandleRobloxLaunch(pendingUri);
                }));
            }, null, -1, false);
        }
        catch { }

        Exit += (_, _) =>
        {
            wakeEvent?.Dispose();
            launchEvent?.Dispose();
            _singleInstanceMutex?.Dispose();
        };
        StartupTrace.Mark("single-instance plumbing ready");
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var splash = new SplashWindow();
        StartupTrace.Mark("splash constructed");
        MainWindow = splash;
        splash.Show();
        StartupTrace.Mark("splash shown");
        // The splash only uses WPF primitives, so it can be on screen before
        // the Fluent dictionaries are loaded for the main window.
        ApplicationThemeManager.Apply(ApplicationTheme.Dark);
        StartupTrace.Mark("fluent theme applied");
        splash.SetProgress(0.12, "Preparando ambiente…", "Verificando diretórios do Rikeoware");

        var messages = new[]
        {
            (0.28, "Carregando configurações…", "Restaurando suas preferências"),
            (0.48, "Preparando FastFlags…", "Carregando presets e configurações salvas"),
            (0.68, "Inicializando integrações…", "Conectando os serviços em segundo plano")
        };
        var messageIndex = 0;
        var progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(520) };
        progressTimer.Tick += (_, _) =>
        {
            if (messageIndex >= messages.Length) return;
            var next = messages[messageIndex++];
            splash.SetProgress(next.Item1, next.Item2, next.Item3);
        };
        progressTimer.Start();

        AppServices services;
        try
        {
            // Services perform file/network/process preparation off the UI thread
            // so the splash animation remains responsive during startup.
            services = await Task.Run(() => new AppServices());
        }
        catch (Exception ex)
        {
            progressTimer.Stop();
            splash.Close();
            MessageBox.Show($"Não foi possível iniciar o Rikeoware.\n\n{ex.Message}", "Rikeoware", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        progressTimer.Stop();
        StartupTrace.Mark("services ready");
        services.Log.Info($"Startup: serviços prontos em {StartupTrace.ElapsedMs} ms.");
        if (Array.Exists(e.Args, a => string.Equals(a, "--installed", StringComparison.OrdinalIgnoreCase)))
        {
            services.Settings.Current.ChristmasOfferShown = false;
            services.Settings.Save();
        }
        splash.SetProgress(1, "Tudo pronto", "Abrindo seu workspace");
        ThemeService.Apply(services.Settings.Current);
        StartupTrace.Mark("theme applied");
        Window window = services.Settings.Current.UseLegacyWpfUi
            ? new MainWindow(services)
            : new WebShellWindow(services);
        StartupTrace.Mark("MainWindow constructed");
        MainWindow = window;
        window.Show();
        StartupTrace.Mark("MainWindow shown");
        services.Log.Info($"Startup: janela principal visível em {StartupTrace.ElapsedMs} ms.");
        // Protocol repair, saved-flag apply and the watchdog loops run after
        // the window is on screen; none of them are needed for the first frame.
        _ = Task.Run(services.InitializeRuntime);
        if (window is MainWindow legacyMain)
        {
            if (services.Protocols.TryParse(e.Args, out var protocolRequest))
                _ = legacyMain.Dispatcher.BeginInvoke(new Action(() => legacyMain.HandleProtocol(protocolRequest)), DispatcherPriority.ApplicationIdle);
            if (interceptedLaunch is not null)
                legacyMain.HandleRobloxLaunch(interceptedLaunch);
        }
        else if (window is WebShellWindow webShell && interceptedLaunch is not null)
        {
            webShell.HandleRobloxLaunch(interceptedLaunch);
        }
        await splash.CloseAnimatedAsync();
        StartupTrace.Mark("splash closed");
        ShutdownMode = ShutdownMode.OnMainWindowClose;
    }
}
