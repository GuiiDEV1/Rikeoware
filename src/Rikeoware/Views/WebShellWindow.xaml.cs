using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class WebShellWindow : Window
{
    private const string VirtualHostName = "app.rikeoware.local";
    private readonly AppServices _services;
    private UiBridgeService? _bridge;
    private bool _webReady;
    private bool _windowClosed;
    private bool _suspended;

    public WebShellWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();

        var workArea = SystemParameters.WorkArea;
        if (_services.Settings.Current.RememberWindowLayout)
        {
            Width = Math.Clamp(_services.Settings.Current.WindowWidth, MinWidth, Math.Max(MinWidth, workArea.Width - 16));
            Height = Math.Clamp(_services.Settings.Current.WindowHeight, MinHeight, Math.Max(MinHeight, workArea.Height - 16));
            if (_services.Settings.Current.WindowLeft is { } left && _services.Settings.Current.WindowTop is { } top)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = Math.Clamp(left, workArea.Left, Math.Max(workArea.Left, workArea.Right - Width));
                Top = Math.Clamp(top, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - Height));
            }
        }
        else
        {
            Width = Math.Min(Width, Math.Max(MinWidth, workArea.Width - 24));
            Height = Math.Min(Height, Math.Max(MinHeight, workArea.Height - 24));
        }

        _services.Tray.Initialize(this, new TrayActions
        {
            ApplyFastFlags = () => _ = Task.Run(() =>
            {
                var s = _services.Settings.Current;
                var values = _services.FastFlags.ActiveValues(s.BlockTelemetry, s.MultiInstanceEnabled);
                _services.Roblox.ApplyFastFlags(values, _services.FastFlags.Flags.ToList(), s.DfLock, s.AutoBackup, s.SafeMode);
            }),
            ClearFastFlags = () => _ = Task.Run(() => _services.Roblox.ClearFastFlags(_services.FastFlags.Flags.ToList())),
            UnlockFps = () => _ = Task.Run(() => _services.Fps.SetCap(_services.Settings.Current.TargetFps, true)),
            OpenPresets = () => { ShowAndFocus(); _bridge?.EmitEvent("navigate", "presets"); },
            OpenSettings = () => { ShowAndFocus(); _bridge?.EmitEvent("navigate", "settings"); }
        });

        _services.Monitor.SnapshotChanged += OnSnapshotChanged;
        Loaded += WebShellWindow_Loaded;
        StateChanged += WebShellWindow_StateChanged;
        IsVisibleChanged += WebShellWindow_IsVisibleChanged;
        Activated += (_, _) => ResumeWebViewIfNeeded();
        Closing += WebShellWindow_Closing;
    }

    private async void WebShellWindow_Loaded(object sender, RoutedEventArgs e)
    {
        TryEnableDwmDarkAndCorners();
        await InitializeWebViewAsync();
    }

    private async Task InitializeWebViewAsync()
    {
        try
        {
            var webRoot = Path.Combine(AppContext.BaseDirectory, "WebUi");
            if (!Directory.Exists(webRoot) || !File.Exists(Path.Combine(webRoot, "index.html")))
            {
                FallbackToLegacyWindow("Arquivos WebUi não encontrados.");
                return;
            }

            var userDataFolder = Path.Combine(AppPaths.DataDirectory, "webview2");
            Directory.CreateDirectory(userDataFolder);
            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: userDataFolder);
            await ShellBrowser.EnsureCoreWebView2Async(env);

            var core = ShellBrowser.CoreWebView2;
            ShellBrowser.DefaultBackgroundColor = System.Drawing.Color.Transparent;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsZoomControlEnabled = false;

            core.SetVirtualHostNameToFolderMapping(
                VirtualHostName,
                webRoot,
                CoreWebView2HostResourceAccessKind.Allow);

            _bridge = new UiBridgeService(
                _services,
                json =>
                {
                    core.PostWebMessageAsJson(json);
                    return Task.CompletedTask;
                },
                HandleWindowCommand);

            core.WebMessageReceived += async (_, args) =>
            {
                if (_bridge is null) return;
                await _bridge.HandleMessageAsync(args.WebMessageAsJson);
            };

            core.NavigationCompleted += (_, _) =>
            {
                _webReady = true;
                LoadingOverlay.Visibility = Visibility.Collapsed;
            };

            core.Navigate($"https://{VirtualHostName}/index.html");
            StartupTrace.Mark("WebShellWindow navigated");
        }
        catch (Exception ex)
        {
            FallbackToLegacyWindow($"WebView2 indisponível: {ex.Message}");
        }
    }

    private void FallbackToLegacyWindow(string reason)
    {
        if (_windowClosed) return;
        _services.Log.Warning($"Rikeoware WebShell: {reason} Alternando para interface WPF clássica.");
        var legacy = new MainWindow(_services);
        Application.Current.MainWindow = legacy;
        legacy.Show();
        _windowClosed = true;
        Close();
    }

    private void HandleWindowCommand(string command)
    {
        Dispatcher.Invoke(() =>
        {
            switch (command)
            {
                case "drag":
                    try { if (System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed) DragMove(); } catch { }
                    break;
                case "minimize":
                    WindowState = WindowState.Minimized;
                    break;
                case "maximize":
                    WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                    break;
                case "close":
                    Close();
                    break;
                case "center":
                    WindowState = WindowState.Normal;
                    Left = (SystemParameters.WorkArea.Width - Width) / 2 + SystemParameters.WorkArea.Left;
                    Top = (SystemParameters.WorkArea.Height - Height) / 2 + SystemParameters.WorkArea.Top;
                    break;
                case "exit":
                    _services.Tray.RequestExit();
                    break;
            }
        });
    }

    public void HandleRobloxLaunch(string uri)
    {
        _ = Task.Run(() =>
        {
            var s = _services.Settings.Current;
            var values = _services.FastFlags.ActiveValues(s.BlockTelemetry, s.MultiInstanceEnabled);
            _services.Roblox.ApplyFastFlags(values, _services.FastFlags.Flags.ToList(), s.DfLock, s.AutoBackup, s.SafeMode);
            var outcome = RobloxLaunchHandler.Launch(uri, _services);
            _bridge?.EmitEvent("toast", new { type = outcome.Success ? "success" : "error", message = outcome.Message });
        });
    }

    private void OnSnapshotChanged(RuntimeStatusSnapshot snapshot)
    {
        if (_windowClosed || !_webReady) return;
        if (snapshot.RobloxRunning && _services.Settings.Current.SuspendWebUiOnPlay && !IsActive)
        {
            Dispatcher.BeginInvoke(new Action(() => _ = TrySuspendWebViewAsync()));
        }
    }

    private void WebShellWindow_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized)
        {
            _ = TrySuspendWebViewAsync();
        }
        else
        {
            ResumeWebViewIfNeeded();
        }
    }

    private void WebShellWindow_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsVisible)
        {
            _ = TrySuspendWebViewAsync();
        }
        else
        {
            ResumeWebViewIfNeeded();
        }
    }

    private async Task TrySuspendWebViewAsync()
    {
        if (_suspended || !_webReady || ShellBrowser.CoreWebView2 is null) return;
        try
        {
            _suspended = await ShellBrowser.CoreWebView2.TrySuspendAsync();
        }
        catch { }
    }

    private void ResumeWebViewIfNeeded()
    {
        if (!_suspended || ShellBrowser.CoreWebView2 is null) return;
        try
        {
            ShellBrowser.CoreWebView2.Resume();
            _suspended = false;
        }
        catch { }
    }

    private void ShowAndFocus()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        ResumeWebViewIfNeeded();
        Activate();
        Focus();
    }

    public void CloseForLegacySwitch()
    {
        _windowClosed = true;
        _services.Monitor.SnapshotChanged -= OnSnapshotChanged;
        _bridge?.Dispose();
        Closing -= WebShellWindow_Closing;
        Close();
    }

    private void WebShellWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (!_services.Tray.IsExitRequested && _services.Settings.Current.CloseToTray)
        {
            e.Cancel = true;
            _services.Tray.HideToTray();
            _ = TrySuspendWebViewAsync();
            return;
        }

        _windowClosed = true;
        _services.Monitor.SnapshotChanged -= OnSnapshotChanged;
        _services.Settings.Current.WindowWidth = Width;
        _services.Settings.Current.WindowHeight = Height;
        _services.Settings.Current.WindowLeft = Left;
        _services.Settings.Current.WindowTop = Top;
        _services.Settings.Save();

        _bridge?.Dispose();
        _services.Dispose();
        if (Application.Current is not null)
        {
            Application.Current.Shutdown();
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (PresentationSource.FromVisual(this) is HwndSource source)
        {
            source.CompositionTarget.BackgroundColor = System.Windows.Media.Colors.Transparent;
            source.AddHook(WndProc);
        }
        ApplyBackdropPreference();
    }

    public void ApplyBackdropPreference()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            var lowEnd = _services.Settings.Current.LowEndModeEnabled;
            RootHost.Background = new System.Windows.Media.SolidColorBrush(
                lowEnd
                    ? System.Windows.Media.Color.FromRgb(11, 13, 20)
                    : System.Windows.Media.Color.FromArgb(145, 7, 8, 12));

            // DWMWA_SYSTEMBACKDROP_TYPE (38): 3 = Acrylic (TransientWindow), 1 = None
            var backdrop = lowEnd ? 1 : 3;
            DwmSetWindowAttribute(hwnd, 38, ref backdrop, sizeof(int));
        }
        catch { }
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int wmGetMinMaxInfo = 0x0024;
        if (msg == wmGetMinMaxInfo)
        {
            var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            var monitor = MonitorFromWindow(hwnd, 0x00000002 /* MONITOR_DEFAULTTONEAREST */);
            if (monitor != IntPtr.Zero)
            {
                var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (GetMonitorInfo(monitor, ref info))
                {
                    var work = info.rcWork;
                    var mon = info.rcMonitor;
                    mmi.ptMaxPosition.x = Math.Abs(work.left - mon.left);
                    mmi.ptMaxPosition.y = Math.Abs(work.top - mon.top);
                    mmi.ptMaxSize.x = Math.Abs(work.right - work.left);
                    mmi.ptMaxSize.y = Math.Abs(work.bottom - work.top);
                    Marshal.StructureToPtr(mmi, lParam, true);
                }
            }
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void TryEnableDwmDarkAndCorners()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            var dark = 1;
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
            var round = 2; // DWMWCP_ROUND
            DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
        }
        catch { }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int x; public int y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int left; public int top; public int right; public int bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public int dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}
