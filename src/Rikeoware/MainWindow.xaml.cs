using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.Text;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingRectangle = System.Drawing.Rectangle;
using DrawingPixelFormat = System.Drawing.Imaging.PixelFormat;
using DrawingImageLockMode = System.Drawing.Imaging.ImageLockMode;
using Rikeoware.Models;
using Rikeoware.Services;
using Rikeoware.Views;

namespace Rikeoware;

public partial class MainWindow : Window
{
    private const double SidebarExpandedWidth = 248;
    private const double SidebarCollapsedWidth = 112;
    private const uint DwmwaUseImmersiveDarkMode = 20;
    private const uint DwmwaBorderColor = 34;
    private const uint DwmwaCaptionColor = 35;
    private const uint DwmwaTextColor = 36;
    private const uint WmGetIcon = 0x007F;
    private const uint WmSetIcon = 0x0080;
    private const int IconSmall = 0;
    private const int IconBig = 1;
    private const int GclHicon = -14;
    private const int GclHiconSmall = -34;
    private const uint SmtoAbortIfHung = 0x0002;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, uint attribute, ref int value, uint valueSize);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW", SetLastError = true)]
    private static extern IntPtr GetClassLongPtr(IntPtr hWnd, int index);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo32
    {
        public int Size;
        public Rect32 Monitor;
        public Rect32 Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo32 info);

    private const uint MonitorDefaultToNearest = 2;

    private static Rect GetMonitorWorkArea(IntPtr hwnd)
    {
        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        if (monitor != IntPtr.Zero)
        {
            var info = new MonitorInfo32 { Size = Marshal.SizeOf<MonitorInfo32>() };
            if (GetMonitorInfo(monitor, ref info))
                return new Rect(info.Work.Left, info.Work.Top, info.Work.Right - info.Work.Left, info.Work.Bottom - info.Work.Top);
        }
        return new Rect(SystemParameters.WorkArea.Left, SystemParameters.WorkArea.Top, SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);
    }

    private const uint SwpNosize = 0x0001;
    private const uint SwpNomove = 0x0002;
    private const uint SwpNozorder = 0x0004;
    private const uint SwpNoactivate = 0x0010;
    private const uint SwpFramechanged = 0x0020;
    private const uint ImageIcon = 1;
    private const uint LrLoadfromfile = 0x0010;
    private const int SmCxIcon = 11;
    private const int SmCyIcon = 12;
    private const int SmCxSmIcon = 49;
    private const int SmCySmIcon = 50;
    private const uint GwOwner = 4;

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PROPERTYKEY
    {
        public Guid fmtid;
        public uint pid;

        public PROPERTYKEY(Guid guid, uint id)
        {
            fmtid = guid;
            pid = id;
        }
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PROPVARIANT : IDisposable
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(2)] public ushort wReserved1;
        [FieldOffset(4)] public ushort wReserved2;
        [FieldOffset(6)] public ushort wReserved3;
        [FieldOffset(8)] public IntPtr pwszVal;

        public static PROPVARIANT FromString(string val)
        {
            return new PROPVARIANT
            {
                vt = 31, // VT_LPWSTR
                pwszVal = Marshal.StringToCoTaskMemUni(val)
            };
        }

        public static PROPVARIANT Empty() => new() { vt = 0 };

        public void Dispose()
        {
            PropVariantClear(ref this);
        }
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PROPVARIANT pvar);

    [ComImport]
    [Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint cProps);
        [PreserveSig] int GetAt(uint iProp, out PROPERTYKEY pkey);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, ref PROPVARIANT pv);
        [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PROPVARIANT pv);
        [PreserveSig] int Commit();
    }

    [DllImport("shell32.dll", PreserveSig = true)]
    private static extern int SHGetPropertyStoreForWindow(
        IntPtr hwnd,
        [In] ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IPropertyStore ppv);

    [ComImport]
    [Guid("56FDF342-FD6D-11d0-958A-006097C9A090")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList
    {
        [PreserveSig] int HrInit();
        [PreserveSig] int AddTab(IntPtr hwnd);
        [PreserveSig] int DeleteTab(IntPtr hwnd);
        [PreserveSig] int ActivateTab(IntPtr hwnd);
        [PreserveSig] int SetActiveAlt(IntPtr hwnd);
    }

    [ComImport]
    [Guid("56FDF344-FD6D-11d0-958A-006097C9A090")]
    private class TaskbarListClass
    {
    }

    private static readonly Guid IidIPropertyStore = new("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99");
    private static readonly PROPERTYKEY PKeyAppUserModelId = new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);
    private static readonly PROPERTYKEY PKeyAppUserModelRelaunchIconResource = new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 2);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern IntPtr LoadImage(IntPtr hinst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    private readonly AppServices _services;
    private Dictionary<string, UserControl> _pages = [];
    private readonly DispatcherTimer _statusTimer;
    private readonly DispatcherTimer _feedbackHideTimer;
    private readonly DispatcherTimer _updateToastHideTimer;
    private readonly DispatcherTimer _animatedGifTimer;
    private readonly UpdateService _updateService = new();
    private readonly TaskbarIconService _taskbarIconService = new();
    private readonly CancellationTokenSource _taskbarIconCancellation = new();
    private readonly List<CommandAction> _commandActions;
    private DashboardView _dashboardView = null!;
    private Dictionary<string, Func<UserControl>> _pageFactories = [];
    private bool _sidebarExpanded;
    private int _sidebarAnimationVersion;
    private int _navigationAnimationVersion;
    private readonly HashSet<Button> _motionButtons = [];
    private string _currentPage = string.Empty;
    private bool _commandPaletteClosing;
    private bool _statusRefreshing;
    private int _robloxOperationRunning;
    private int _onboardingStep;
    private bool _onboardingClosing;
    private UpdateInfo? _pendingUpdate;
    private string? _backgroundImagePath;
    private BitmapImage? _backgroundImageSource;
    private string? _activeAnimatedWallpaperKey;
    private IReadOnlyList<AnimatedGifFrame> _animatedGifFrames = [];
    private int _animatedGifFrameIndex;
    private int _animatedGifLoadVersion;
    private bool _responsiveCompact;
    private bool _wallpaperPausedForInactive;
    private RobloxLogState _lastRobloxLogState = new();
    private int? _lastRobloxProcessId;
    private string? _taskbarIconStateKey;
    private DateTime _taskbarIconRetryAfterUtc = DateTime.MinValue;
    private int _taskbarIconRequestVersion;
    private bool _windowClosed;
    private IntPtr _robloxWindowHandle;
    private IntPtr _originalRobloxBigIcon;
    private IntPtr _originalRobloxSmallIcon;
    private IntPtr _appliedRobloxBigIcon;
    private IntPtr _appliedRobloxSmallIcon;
    private string? _originalAppUserModelId;
    private string? _originalAppUserModelRelaunchIcon;
    private string? _appliedRobloxAppId;
    private string? _appliedRobloxIcoPath;

    public MainWindow(AppServices services)
    {
        _services = services;
        LocalizationService.CurrentLanguage = _services.Settings.Current.Language;
        StartupTrace.Mark("localization touched");
        InitializeComponent();
        StartupTrace.Mark("MainWindow xaml loaded");
        AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(MotionElement_Loaded), true);
        RestoreWindowLayout();
        SetSidebarExpanded(!_services.Settings.Current.SidebarCollapsed, animate: false);
        ApplyNavigationMode(_services.Settings.Current.NavigationMode, animate: false, persist: false);
        SourceInitialized += (_, _) =>
        {
            ApplyNativeChrome();
            EnsureWindowVisibleOnCurrentMonitor();
        };
        _services.Tray.Initialize(this);
        StartupTrace.Mark("tray initialized");
        _services.Tray.Configure(new TrayActions
        {
            ApplyFastFlags = ApplyFastFlagsCommand,
            ClearFastFlags = ClearFastFlagsCommand,
            UnlockFps = UnlockFpsCommand,
            OpenPresets = () => NavigateToPage("presets"),
            OpenSettings = () => NavigateToPage("settings"),
            OpenHistory = OpenHistory
        });
        _services.Region.LocationChanged += Region_LocationChanged;
        _services.Recovery.RecoveryAvailable += Recovery_RecoveryAvailable;
        _services.Recovery.SafeModeSuggested += Recovery_SafeModeSuggested;
        _feedbackHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _feedbackHideTimer.Tick += (_, _) => HideFeedback();
        _updateToastHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(14) };
        _updateToastHideTimer.Tick += (_, _) => HideUpdateToast();
        _animatedGifTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _animatedGifTimer.Tick += AnimatedGifTimer_Tick;
        _dashboardView = new DashboardView(_services, SetStatus);
        StartupTrace.Mark("dashboard constructed");
        _pages = new Dictionary<string, UserControl>
        {
            ["dashboard"] = _dashboardView
        };
        _pageFactories = new Dictionary<string, Func<UserControl>>
        {
            ["fastflags"] = () => new FastFlagsView(_services, SetStatus),
            ["presets"] = () => new PresetsView(_services, SetStatus),
            ["integrations"] = () => new IntegrationsView(_services, SetStatus),
            ["servers"] = () => new ServersView(_services, SetStatus),
            ["versions"] = () => new VersionsView(_services, SetStatus),
            ["accounts"] = () => new AccountsView(_services, SetStatus),
            ["tweaks"] = () => new TweaksView(_services, SetStatus),
            ["logs"] = () => new LogsView(_services),
            ["noozy-ai"] = () => new NoozyAiView(_services, SetStatus),
            ["settings"] = () => new SettingsView(_services, SetStatus, ReplayOnboarding, OpenDiagnostics, OpenHistory, OpenSessions, OpenMaintenance, () => CheckForUpdatesAsync(), TestDiscordRpcAsync, ApplyVisualPreferences, ApplyBackgroundOpacity, ApplyTaskbarIconPreferences, ApplyNavigationModeFromSettings),
            ["accessibility"] = () => new AccessibilityView(_services, SetStatus, ApplyVisualPreferences, ApplyUiScale, ApplyWindowPreset, CenterWindowOnScreen, ResetWindowDimensions)
        };
        _commandActions =
        [
            new("Dashboard", "Visão geral da sessão atual", "\uE80F", () => NavigateToPage("dashboard"), "Navegação"),
            new("FastFlags", "Gerencie e aplique suas flags", "\uE7C1", () => NavigateToPage("fastflags"), "Navegação"),
            new("Aplicar FastFlags", "Grava e aplica as flags ativas no Roblox", "\uE73E", ApplyFastFlagsCommand, "FastFlags"),
            new("Limpar FastFlags", "Remove as flags aplicadas e restaura o estado original", "\uE74D", ClearFastFlagsCommand, "FastFlags", "limpar remover apagar reset kill switch"),
            new("Presets", "Abra seus perfis salvos", "\uE8FD", () => NavigateToPage("presets"), "Navegação"),
            new("Integrações", "Discord e localização do servidor", "\uE7E8", () => NavigateToPage("integrations"), "Navegação"),
            new("Servidores", "Escolha um servidor sem adivinhar a região", "\uE774", () => NavigateToPage("servers"), "Navegação"),
            new("Versões", "Gerencie versões instaladas e reparo oficial", "\uE7F8", () => NavigateToPage("versions"), "Navegação"),
            new("Contas", "Abra o Roblox usando perfis isolados", "\uE77B", () => NavigateToPage("accounts"), "Navegação"),
            new("Tweaks", "Ajustes rápidos do cliente", "\uE90F", () => NavigateToPage("tweaks"), "Navegação"),
            new("Logs", "Consulte a atividade recente", "\uE8A5", () => NavigateToPage("logs"), "Navegação"),
            new("Noozy AI", "Assistente para desempenho e configurações seguras", "\uE8D4", () => NavigateToPage("noozy-ai"), "Navegação"),
            new("Histórico", "Veja as alterações feitas no workspace", "\uE81C", OpenHistory, "Workspace"),
            new("Configurações", "Preferências do Rikeoware", "\uE713", () => NavigateToPage("settings"), "Navegação"),
            new("Acessibilidade", "Zoom da interface, proporções e clareza visual", "\uE776", () => NavigateToPage("accessibility"), "Navegação", "zoom escala contraste acessibilidade tamanho texto fonte"),
            new("Aumentar zoom da interface", "Amplia a interface em 10%", "\uE71E", () => AdjustZoom(10), "Acessibilidade", "zoom escala ampliar maior"),
            new("Diminuir zoom da interface", "Reduz a interface em 10%", "\uE71F", () => AdjustZoom(-10), "Acessibilidade", "zoom escala diminuir menor"),
            new("Alternar modo alto contraste", "Ativa ou desativa o tema de alto contraste", "\uE790", ToggleHighContrast, "Acessibilidade", "alto contraste tema visual"),
            new("Verificar atualizações", "Procure uma versão nova no GitHub", "\uE895", () => _ = CheckForUpdatesAsync(), "Sistema"),
            new("Testar Discord RPC", "Publique uma prévia temporária no seu Discord", "\uE8BD", TestDiscordRpcCommand, "Integrações"),
            new("Destravar FPS", "Ajuste o limite de FPS do Roblox", "\uE768", UnlockFpsCommand, "Roblox", "fps framerate limite desempenho"),
            new("Alternar sidebar", "Expandir ou recolher a navegação", "\uE700", () => SetSidebarExpanded(!_sidebarExpanded, true), "Interface")
        ];
        RefreshCommandList();
        ApplyTaskbarIconPreferences();
        ApplyVisualPreferences();
        ShowPage(_services.Settings.Current.StartPage);
        StartupTrace.Mark("start page shown");
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _statusTimer.Tick += (_, _) => _ = UpdateStatusAsync();
        _statusTimer.Start();
        _ = UpdateStatusAsync();
        Loaded += (_, _) =>
        {
            StartupTrace.Mark("MainWindow loaded");
            System.Windows.Media.CompositionTarget.Rendering += OnFirstFrame;
            if (!string.Equals(_services.Settings.Current.WindowScalePreset, "Default", StringComparison.OrdinalIgnoreCase))
            {
                ApplyWindowPreset(_services.Settings.Current.WindowScalePreset);
            }
            else if (_services.Settings.Current.AutoAdjustWindowSizeOnZoom && _services.Settings.Current.UiScalePercent != 100)
            {
                AdjustWindowSizeForScale(_services.Settings.Current.UiScalePercent / 100.0);
            }
            if (_services.Recovery.HasPending) _dashboardView.ShowRecovery(true);
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                StartupTrace.Mark("UI idle");
                ShowOnboardingIfNeeded();
                if (_services.Settings.Current.HasSeenOnboarding) ShowNavigationChoiceIfNeeded();
            }));
            _ = CheckForUpdatesOnStartupAsync();
            ResumeAnimatedWallpaper();
        };
        UpdateResponsiveLayout();
    }

    private void OnFirstFrame(object? sender, EventArgs e)
    {
        System.Windows.Media.CompositionTarget.Rendering -= OnFirstFrame;
        StartupTrace.Mark("first frame rendered");
    }

    private void MainWindow_SizeChanged(object sender, SizeChangedEventArgs e)
    {        UpdateResponsiveLayout();
        if (WindowState == WindowState.Minimized) PauseAnimatedWallpaper();
        else if (IsActive) ResumeAnimatedWallpaper();
    }

    private void MainWindow_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized) PauseAnimatedWallpaper();
        else if (IsActive) ResumeAnimatedWallpaper();
    }

    private void MainWindow_Activated(object? sender, EventArgs e) => ResumeAnimatedWallpaper();

    private void MainWindow_Deactivated(object? sender, EventArgs e) => PauseAnimatedWallpaper();

    private void UpdateResponsiveLayout()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        var scale = UiScaleTransform?.ScaleX ?? 1.0;
        if (scale <= 0.01) scale = 1.0;
        var logicalWidth = ActualWidth / scale;
        var logicalHeight = ActualHeight / scale;

        var compact = logicalWidth < 1120;
        if (compact != _responsiveCompact)
        {
            _responsiveCompact = compact;
        }
        if (_services.Settings.Current.NavigationMode == NavigationMode.Sidebar)
        {
            var shouldExpand = !compact && !_services.Settings.Current.SidebarCollapsed;
            if (shouldExpand != _sidebarExpanded) SetSidebarExpanded(shouldExpand, animate: false, persist: false);
        }

        var isDockNavigation = _services.Settings.Current.NavigationMode == NavigationMode.Top;
        MainHeaderRow.Height = new GridLength(72);
        PageContent.Margin = isDockNavigation
            ? new Thickness(logicalWidth < 900 ? 16 : 24, 18, logicalWidth < 900 ? 16 : 24, 88)
            : (logicalWidth < 900 ? new Thickness(16, 14, 16, 12) : new Thickness(24, 18, 24, 18));
        CommandPalettePanel.Width = Math.Max(300, Math.Min(570, logicalWidth - 32));
        OnboardingCard.Width = Math.Max(0, Math.Min(680, logicalWidth - 40));
        OnboardingCard.Height = Math.Max(320, Math.Min(470, logicalHeight - 40));
        NavigationChoiceCard.Width = Math.Max(0, Math.Min(560, logicalWidth - 40));
    }

    private void NavigationList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (NavigationList.SelectedItem is ListBoxItem item && item.Tag is string page) ShowPage(page);
        AnimateNavigationSelection(e);
    }

    private void DockNavigationButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string page }) NavigateToPage(page);
    }

    private void DockNavigationPill_MouseEnter(object sender, MouseEventArgs e) => AnimateDockNavigationHover(0.72, 150);

    private void DockNavigationPill_MouseLeave(object sender, MouseEventArgs e) => AnimateDockNavigationHover(0, 120);

    private void AnimateDockNavigationHover(double target, int baseMilliseconds)
    {
        DockNavigationHoverGlow.BeginAnimation(UIElement.OpacityProperty, null);
        if (!AnimationsEnabled)
        {
            DockNavigationHoverGlow.Opacity = target;
            return;
        }

        DockNavigationHoverGlow.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(DockNavigationHoverGlow.Opacity, target, MotionDuration(baseMilliseconds))
            {
                EasingFunction = MotionEasing(EasingMode.EaseOut)
            });
    }

    private Button[] DockNavigationButtons =>
    [
        DockNavDashboardButton, DockNavAccountsButton, DockNavServersButton,
        DockNavFastFlagsButton, DockNavPresetsButton, DockNavTweaksButton, DockNavVersionsButton,
        DockNavIntegrationsButton, DockNavNoozyAiButton, DockNavLogsButton, DockNavSettingsButton, DockNavAccessibilityButton
    ];

    private void UpdateDockNavigationSelection(string page)
    {
        var selectedBrush = (Brush)FindResource("AccentBrush");
        var selectedForeground = (Brush)FindResource("AccentForegroundBrush");
        var normalForeground = (Brush)FindResource("TextSecondaryBrush");
        var transparent = Brushes.Transparent;

        foreach (var button in DockNavigationButtons)
        {
            var isSelected = string.Equals(button.Tag?.ToString(), page, StringComparison.OrdinalIgnoreCase);
            button.Background = isSelected ? selectedBrush : transparent;
            button.Foreground = isSelected ? selectedForeground : normalForeground;
        }
    }

    private void NavigationModeToggle_Click(object sender, RoutedEventArgs e)
    {
        var target = _services.Settings.Current.NavigationMode == NavigationMode.Top
            ? NavigationMode.Sidebar
            : NavigationMode.Top;
        ApplyNavigationMode(target);
    }

    private void SidebarSurfaceModeToggle_Click(object sender, RoutedEventArgs e)
    {
        var settings = _services.Settings.Current;
        settings.SidebarSurfaceMode = settings.SidebarSurfaceMode == SidebarSurfaceMode.Glass
            ? SidebarSurfaceMode.Solid
            : SidebarSurfaceMode.Glass;
        _services.Settings.Save();
        ApplySidebarSurfaceMode(settings.SidebarSurfaceMode);
        SetStatus(settings.SidebarSurfaceMode == SidebarSurfaceMode.Glass
            ? "Aparência glass ativada."
            : "Aparência sólida ativada.");
    }

    private void ApplySidebarSurfaceMode(SidebarSurfaceMode mode)
    {
        if (!Enum.IsDefined(typeof(SidebarSurfaceMode), mode)) mode = SidebarSurfaceMode.Glass;

        var glass = mode == SidebarSurfaceMode.Glass;
        SidebarHost.SetResourceReference(Border.BackgroundProperty, glass ? "GlassSurfaceBrush" : "NavigationSurfaceBrush");
        SidebarBrandCard.SetResourceReference(Border.BackgroundProperty, glass ? "GlassMenuSurfaceBrush" : "SurfaceBrush");
        SidebarStatusPanel.SetResourceReference(Border.BackgroundProperty, glass ? "GlassMenuSurfaceBrush" : "SurfaceRaisedBrush");
        SidebarHost.SetResourceReference(Border.BorderBrushProperty, glass ? "GlassBorderBrush" : "BorderBrush");
        SidebarBrandCard.SetResourceReference(Border.BorderBrushProperty, glass ? "GlassBorderBrush" : "BorderBrush");
        SidebarStatusPanel.SetResourceReference(Border.BorderBrushProperty, glass ? "GlassBorderBrush" : "BorderBrush");
        SidebarSurfaceModeToggleButton.ToolTip = LocalizationService.Text(
            glass ? "Usar aparência sólida" : "Usar aparência glass", _services.Settings.Current.Language);
    }

    private void ApplyNavigationModeFromSettings(NavigationMode mode)
    {
        ApplyNavigationMode(mode);
    }

    private void ApplyNavigationMode(NavigationMode mode, bool animate = true, bool persist = true)
    {
        if (!Enum.IsDefined(typeof(NavigationMode), mode)) mode = NavigationMode.Sidebar;
        if (!AnimationsEnabled) animate = false;

        var settings = _services.Settings.Current;
        settings.NavigationMode = mode;
        if (persist)
        {
            settings.NavigationModeConfigured = true;
            _services.Settings.Save();
        }

        var isDock = mode == NavigationMode.Top;
        _navigationAnimationVersion++;
        var animationVersion = _navigationAnimationVersion;
        MainHeaderRow.Height = new GridLength(72);

        if (isDock)
        {
            SidebarHost.Visibility = Visibility.Collapsed;
            SidebarColumn.BeginAnimation(ColumnDefinition.WidthProperty, null);
            SidebarColumn.Width = new GridLength(0);
            Grid.SetColumn(MainContentGrid, 0);
            Grid.SetColumnSpan(MainContentGrid, 2);
            PageContent.Margin = new Thickness(ActualWidth < 900 ? 16 : 24, 18, ActualWidth < 900 ? 16 : 24, 88);
            DockNavigationHost.Visibility = Visibility.Visible;
            DockNavigationHost.IsHitTestVisible = true;
            UpdateDockNavigationSelection(_currentPage);

            if (!animate || !IsLoaded)
            {
                DockNavigationHost.BeginAnimation(OpacityProperty, null);
                DockNavigationScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                DockNavigationScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                DockNavigationTranslate.BeginAnimation(TranslateTransform.YProperty, null);
                DockNavigationHost.Opacity = 1;
                DockNavigationScale.ScaleX = 1;
                DockNavigationScale.ScaleY = 1;
                DockNavigationTranslate.Y = 0;
                return;
            }

            DockNavigationHost.BeginAnimation(OpacityProperty, null);
            DockNavigationScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            DockNavigationScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            DockNavigationTranslate.BeginAnimation(TranslateTransform.YProperty, null);
            DockNavigationHost.Opacity = 0;
            DockNavigationScale.ScaleX = 0.94;
            DockNavigationScale.ScaleY = 0.94;
            DockNavigationTranslate.Y = 24;
            var easing = MotionEasing(EasingMode.EaseOut);
            DockNavigationHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, MotionDuration(220)) { EasingFunction = easing });
            DockNavigationScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, MotionDuration(260)) { EasingFunction = easing });
            DockNavigationScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, MotionDuration(260)) { EasingFunction = easing });
            DockNavigationTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(24, 0, MotionDuration(260)) { EasingFunction = easing });
            return;
        }

        SidebarHost.Visibility = Visibility.Visible;
        Grid.SetColumn(MainContentGrid, 1);
        Grid.SetColumnSpan(MainContentGrid, 1);
        PageContent.Margin = ActualWidth < 900 ? new Thickness(16, 14, 16, 12) : new Thickness(24, 18, 24, 18);
        SidebarColumn.BeginAnimation(ColumnDefinition.WidthProperty, null);
        SidebarColumn.Width = new GridLength(_sidebarExpanded ? SidebarExpandedWidth : SidebarCollapsedWidth);
        UpdateSidebarNavigationLayout(_sidebarExpanded);
        DockNavigationHost.IsHitTestVisible = false;

        if (!animate || !IsLoaded || DockNavigationHost.Visibility != Visibility.Visible)
        {
            HideDockNavigation();
            return;
        }

        var fade = new DoubleAnimation(DockNavigationHost.Opacity, 0, MotionDuration(170))
        {
            EasingFunction = MotionEasing(EasingMode.EaseIn)
        };
        fade.Completed += (_, _) =>
        {
            if (animationVersion != _navigationAnimationVersion) return;
            HideDockNavigation();
        };
        DockNavigationHost.BeginAnimation(OpacityProperty, fade);
        DockNavigationScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(DockNavigationScale.ScaleX, 0.96, MotionDuration(190)) { EasingFunction = MotionEasing(EasingMode.EaseIn) });
        DockNavigationScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(DockNavigationScale.ScaleY, 0.96, MotionDuration(190)) { EasingFunction = MotionEasing(EasingMode.EaseIn) });
        DockNavigationTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(DockNavigationTranslate.Y, 16, MotionDuration(190)) { EasingFunction = MotionEasing(EasingMode.EaseIn) });
    }

    private void HideDockNavigation()
    {
        DockNavigationHost.BeginAnimation(OpacityProperty, null);
        DockNavigationScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        DockNavigationScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        DockNavigationTranslate.BeginAnimation(TranslateTransform.YProperty, null);
        DockNavigationHost.Visibility = Visibility.Collapsed;
        DockNavigationHost.IsHitTestVisible = false;
        DockNavigationHost.Opacity = 0;
        DockNavigationHoverGlow.BeginAnimation(UIElement.OpacityProperty, null);
        DockNavigationHoverGlow.Opacity = 0;
        DockNavigationScale.ScaleX = 0.94;
        DockNavigationScale.ScaleY = 0.94;
        DockNavigationTranslate.Y = 24;
    }

    private void ShowNavigationChoiceIfNeeded()
    {
        if (_services.Settings.Current.NavigationModeConfigured || !IsVisible || OnboardingOverlay.Visibility == Visibility.Visible || NavigationChoiceOverlay.Visibility == Visibility.Visible)
            return;

        NavigationChoiceOverlay.Visibility = Visibility.Visible;
        NavigationChoiceOverlay.IsHitTestVisible = true;
        NavigationChoiceOverlay.BeginAnimation(OpacityProperty, null);
        NavigationChoiceScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        NavigationChoiceScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        NavigationChoiceOverlay.Opacity = 0;
        NavigationChoiceScale.ScaleX = 0.94;
        NavigationChoiceScale.ScaleY = 0.94;
        if (!AnimationsEnabled)
        {
            NavigationChoiceOverlay.Opacity = 1;
            NavigationChoiceScale.ScaleX = 1;
            NavigationChoiceScale.ScaleY = 1;
            return;
        }

        var easing = MotionEasing(EasingMode.EaseOut);
        NavigationChoiceOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, MotionDuration(170)) { EasingFunction = easing });
        NavigationChoiceScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, MotionDuration(220)) { EasingFunction = easing });
        NavigationChoiceScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, MotionDuration(220)) { EasingFunction = easing });
    }

    private void NavigationChoiceOverlay_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == NavigationChoiceOverlay) ChooseSidebarNavigation_Click(sender, e);
    }

    private void ChooseSidebarNavigation_Click(object sender, RoutedEventArgs e)
    {
        _services.Settings.Current.NavigationModeConfigured = true;
        ApplyNavigationMode(NavigationMode.Sidebar);
        DismissNavigationChoice();
    }

    private void ChooseTopNavigation_Click(object sender, RoutedEventArgs e)
    {
        _services.Settings.Current.NavigationModeConfigured = true;
        ApplyNavigationMode(NavigationMode.Top);
        DismissNavigationChoice();
    }

    private void DismissNavigationChoice()
    {
        _services.Settings.Current.NavigationModeConfigured = true;
        _services.Settings.Save();
        if (!AnimationsEnabled)
        {
            NavigationChoiceOverlay.Visibility = Visibility.Collapsed;
            NavigationChoiceOverlay.IsHitTestVisible = false;
            return;
        }

        var fade = new DoubleAnimation(NavigationChoiceOverlay.Opacity, 0, MotionDuration(140)) { EasingFunction = MotionEasing(EasingMode.EaseIn) };
        fade.Completed += (_, _) =>
        {
            NavigationChoiceOverlay.Visibility = Visibility.Collapsed;
            NavigationChoiceOverlay.IsHitTestVisible = false;
        };
        NavigationChoiceOverlay.BeginAnimation(OpacityProperty, fade);
        NavigationChoiceScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(NavigationChoiceScale.ScaleX, 0.96, MotionDuration(160)) { EasingFunction = MotionEasing(EasingMode.EaseIn) });
        NavigationChoiceScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(NavigationChoiceScale.ScaleY, 0.96, MotionDuration(160)) { EasingFunction = MotionEasing(EasingMode.EaseIn) });
    }

    private void MotionElement_Loaded(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is Button button) AttachButtonMotion(button);
    }

    private void AttachButtonMotion(Button button)
    {
        if (!_motionButtons.Add(button)) return;
        button.MouseEnter += MotionButton_MouseEnter;
        button.MouseLeave += MotionButton_MouseLeave;
        button.PreviewMouseDown += MotionButton_PreviewMouseDown;
        button.PreviewMouseUp += MotionButton_PreviewMouseUp;
    }

    private void MotionButton_MouseEnter(object sender, MouseEventArgs e) => AnimateButtonScale(sender as Button, 1.012, 115);

    private void MotionButton_MouseLeave(object sender, MouseEventArgs e) => AnimateButtonScale(sender as Button, 1, 100);

    private void MotionButton_PreviewMouseDown(object sender, MouseButtonEventArgs e) => AnimateButtonScale(sender as Button, 0.975, 75);

    private void MotionButton_PreviewMouseUp(object sender, MouseButtonEventArgs e) => AnimateButtonScale(sender as Button, 1.012, 105);

    private void AnimateButtonScale(Button? button, double target, int baseMilliseconds)
    {
        if (button is null) return;
        if (button.RenderTransform is RotateTransform or TranslateTransform or TransformGroup) return;
        var transform = button.RenderTransform as ScaleTransform;
        if (transform is null)
        {
            transform = new ScaleTransform(1, 1);
            button.RenderTransform = transform;
            button.RenderTransformOrigin = new Point(0.5, 0.5);
        }

        transform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        transform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        if (!AnimationsEnabled)
        {
            transform.ScaleX = 1;
            transform.ScaleY = 1;
            return;
        }

        var easing = MotionEasing(EasingMode.EaseOut);
        var duration = new Duration(MotionDuration(baseMilliseconds));
        transform.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(transform.ScaleX, target, duration) { EasingFunction = easing });
        transform.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(transform.ScaleY, target, duration) { EasingFunction = easing });
    }

    private static bool IsNavigationSection(ListBoxItem item) =>
        item.Tag is string tag && tag.StartsWith("__section:", StringComparison.Ordinal);

    private bool AnimationsEnabled => !_services.Settings.Current.StreamingModeEnabled && !_services.Settings.Current.ReduceMotion &&
        !_services.Settings.Current.UiAnimationStyle.Equals("Off", StringComparison.OrdinalIgnoreCase);

    private TimeSpan MotionDuration(int baseMilliseconds)
    {
        if (!AnimationsEnabled) return TimeSpan.Zero;
        var speed = Math.Clamp(_services.Settings.Current.UiAnimationSpeedPercent, 50, 200);
        var styleMultiplier = _services.Settings.Current.UiAnimationStyle.Equals("Expressive", StringComparison.OrdinalIgnoreCase) ? 1.25 : 1d;
        var duration = baseMilliseconds * 100d / speed * styleMultiplier;
        return TimeSpan.FromMilliseconds(Math.Clamp(duration, 45d, 650d));
    }

    private double MotionDistance(double baseDistance) =>
        _services.Settings.Current.UiAnimationStyle.Equals("Expressive", StringComparison.OrdinalIgnoreCase) ? baseDistance * 1.35 : baseDistance;

    private IEasingFunction MotionEasing(EasingMode mode) =>
        _services.Settings.Current.UiAnimationStyle.Equals("Expressive", StringComparison.OrdinalIgnoreCase)
            ? new CircleEase { EasingMode = mode }
            : new CubicEase { EasingMode = mode };

    private void AnimateNavigationSelection(SelectionChangedEventArgs args)
    {
        if (!AnimationsEnabled) return;
        var duration = new Duration(MotionDuration(150));
        var easing = MotionEasing(EasingMode.EaseOut);
        foreach (var item in args.RemovedItems.OfType<ListBoxItem>())
        {
            if (item.Template?.FindName("Indicator", item) is Border oldIndicator)
            {
                oldIndicator.BeginAnimation(UIElement.OpacityProperty, null);
                oldIndicator.BeginAnimation(FrameworkElement.HeightProperty, null);
                oldIndicator.Opacity = 0;
                oldIndicator.Height = 18;
            }
            if (item.RenderTransform is TranslateTransform oldTransform)
            {
                oldTransform.BeginAnimation(TranslateTransform.XProperty, null);
                oldTransform.X = 0;
            }
        }
        foreach (var item in args.AddedItems.OfType<ListBoxItem>())
        {
            item.ApplyTemplate();
            if (item.Template?.FindName("Indicator", item) is Border indicator)
            {
                indicator.BeginAnimation(UIElement.OpacityProperty, null);
                indicator.BeginAnimation(FrameworkElement.HeightProperty, null);
                indicator.Opacity = 0;
                indicator.Height = 10;
                indicator.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
                indicator.BeginAnimation(FrameworkElement.HeightProperty, new DoubleAnimation(10, 18, duration) { EasingFunction = easing });
            }
            var transform = item.RenderTransform as TranslateTransform ?? new TranslateTransform();
            item.RenderTransform = transform;
            transform.BeginAnimation(TranslateTransform.XProperty, null);
            transform.X = MotionDistance(5);
            transform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(MotionDistance(5), 0, duration) { EasingFunction = easing });
        }
    }

    private void SidebarToggle_Click(object sender, RoutedEventArgs e) => SetSidebarExpanded(!_sidebarExpanded, animate: true);

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (CommandPaletteOverlay.Visibility == Visibility.Visible && e.Key == Key.Enter)
        {
            ExecuteSelectedCommand();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && CommandPaletteOverlay.Visibility == Visibility.Visible)
        {
            HideCommandPalette();
            e.Handled = true;
            return;
        }
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && (Keyboard.Modifiers & ModifierKeys.Alt) == 0)
        {
            if (e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            {
                if (CommandPaletteOverlay.Visibility == Visibility.Visible) HideCommandPalette();
                else ShowCommandPalette();
                e.Handled = true;
                return;
            }
            if (e.Key is Key.OemPlus or Key.Add)
            {
                AdjustZoom(10);
                e.Handled = true;
                return;
            }
            if (e.Key is Key.OemMinus or Key.Subtract)
            {
                AdjustZoom(-10);
                e.Handled = true;
                return;
            }
            if (e.Key is Key.D0 or Key.NumPad0)
            {
                ResetZoom();
                e.Handled = true;
                return;
            }
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 && e.Key == Key.H)
            {
                ToggleHighContrast();
                e.Handled = true;
                return;
            }
        }
    }

    private void ShowCommandPalette()
    {
        _commandPaletteClosing = false;
        CommandPaletteOverlay.Visibility = Visibility.Visible;
        CommandPaletteOverlay.IsHitTestVisible = true;
        CommandPaletteOverlay.BeginAnimation(OpacityProperty, null);
        CommandPalettePanel.BeginAnimation(OpacityProperty, null);
        CommandPaletteScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        CommandPaletteScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        CommandPaletteOverlay.Opacity = 0;
        CommandPalettePanel.Opacity = 1;
        CommandPaletteScale.ScaleX = 0.97;
        CommandPaletteScale.ScaleY = 0.97;
        CommandSearchBox.Text = string.Empty;
        RefreshCommandList();
        if (!AnimationsEnabled)
        {
            CommandPaletteOverlay.Opacity = 1;
            CommandPaletteScale.ScaleX = 1;
            CommandPaletteScale.ScaleY = 1;
        }
        else
        {
            var easing = MotionEasing(EasingMode.EaseOut);
            CommandPaletteOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, MotionDuration(140)) { EasingFunction = easing });
            CommandPaletteScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.97, 1, MotionDuration(180)) { EasingFunction = easing });
            CommandPaletteScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.97, 1, MotionDuration(180)) { EasingFunction = easing });
        }
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => CommandSearchBox.Focus()));
    }

    private void HideCommandPalette()
    {
        if (CommandPaletteOverlay.Visibility != Visibility.Visible || _commandPaletteClosing) return;
        _commandPaletteClosing = true;
        if (!AnimationsEnabled)
        {
            CommandPaletteOverlay.Visibility = Visibility.Collapsed;
            CommandPaletteOverlay.IsHitTestVisible = false;
            _commandPaletteClosing = false;
            return;
        }
        var easing = MotionEasing(EasingMode.EaseIn);
        var fade = new DoubleAnimation(CommandPaletteOverlay.Opacity, 0, MotionDuration(130)) { EasingFunction = easing };
        fade.Completed += (_, _) =>
        {
            CommandPaletteOverlay.Visibility = Visibility.Collapsed;
            CommandPaletteOverlay.IsHitTestVisible = false;
            _commandPaletteClosing = false;
        };
        CommandPaletteOverlay.BeginAnimation(OpacityProperty, fade);
        CommandPaletteScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(CommandPaletteScale.ScaleX, 0.97, MotionDuration(130)) { EasingFunction = easing });
        CommandPaletteScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(CommandPaletteScale.ScaleY, 0.97, MotionDuration(130)) { EasingFunction = easing });
    }

    private void CommandPaletteOverlay_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource == CommandPaletteOverlay) HideCommandPalette();
    }

    private void CommandSearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshCommandList();

    private void CommandSearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { ExecuteSelectedCommand(); e.Handled = true; }
        else if (e.Key == Key.Down) { CommandList.Focus(); if (CommandList.SelectedIndex < CommandList.Items.Count - 1) CommandList.SelectedIndex++; e.Handled = true; }
        else if (e.Key == Key.Up) { CommandList.Focus(); if (CommandList.SelectedIndex > 0) CommandList.SelectedIndex--; e.Handled = true; }
    }

    private void CommandList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { ExecuteSelectedCommand(); e.Handled = true; }
        else if (e.Key == Key.Escape) { HideCommandPalette(); e.Handled = true; }
    }

    private void CommandList_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        while (source is not null && source is not ListBoxItem)
            source = VisualTreeHelper.GetParent(source);
        if (source is not ListBoxItem) return;
        e.Handled = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(ExecuteSelectedCommand));
    }

    private void RefreshCommandList()
    {
        var query = CommandSearchBox.Text.Trim();
        var actions = _commandActions.Concat(GetPresetActions()).ToList();
        CommandList.ItemsSource = string.IsNullOrWhiteSpace(query)
            ? actions
            : actions.Where(x => x.Title.Contains(query, StringComparison.OrdinalIgnoreCase) || x.Description.Contains(query, StringComparison.OrdinalIgnoreCase) || x.Category.Contains(query, StringComparison.OrdinalIgnoreCase) || x.Keywords.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        if (CommandList.Items.Count > 0) CommandList.SelectedIndex = 0;
        if (CommandEmptyState is not null)
            CommandEmptyState.Visibility = CommandList.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private IEnumerable<CommandAction> GetPresetActions()
    {
        foreach (var preset in _services.Presets.LoadAll())
        {
            var selected = preset;
            yield return new CommandAction($"Aplicar preset · {selected.Name}",
                string.IsNullOrWhiteSpace(selected.Description) ? $"Preset pessoal • {selected.Flags.Count} flags" : $"Preset • {selected.Description}",
                "\uE8FD", () => ApplyPresetCommand(selected), "Presets");
        }
    }

    private async void ApplyPresetCommand(Preset preset)
    {
        if (Volatile.Read(ref _robloxOperationRunning) != 0) return;
        _services.FastFlags.Replace(preset.Flags);
        _services.FastFlags.Save();
        var values = _services.FastFlags.ActiveValues(_services.Settings.Current.BlockTelemetry);
        var models = _services.FastFlags.Flags.ToArray();
        var outcome = await RunRobloxOperationAsync(() => _services.Roblox.ApplyFastFlags(values, models, _services.Settings.Current.DfLock, _services.Settings.Current.AutoBackup, _services.Settings.Current.SafeMode));
        if (outcome is { } result) SetStatus($"{preset.Name}: {result.Message}");
    }

    private async void ApplyFastFlagsCommand()
    {
        if (Volatile.Read(ref _robloxOperationRunning) != 0) return;
        _services.FastFlags.Save();
        var values = _services.FastFlags.ActiveValues(_services.Settings.Current.BlockTelemetry);
        var models = _services.FastFlags.Flags.ToArray();
        var outcome = await RunRobloxOperationAsync(() => _services.Roblox.ApplyFastFlags(values, models, _services.Settings.Current.DfLock, _services.Settings.Current.AutoBackup, _services.Settings.Current.SafeMode));
        if (outcome is { } result) SetStatus(result.Message);
    }

    private async void ClearFastFlagsCommand()
    {
        if (Volatile.Read(ref _robloxOperationRunning) != 0) return;
        var models = _services.FastFlags.Flags.ToArray();
        var outcome = await RunRobloxOperationAsync(() => _services.Roblox.ClearFastFlags(models));
        if (outcome is { } result) SetStatus(result.Message);
    }

    private async Task<(bool Success, string Message)?> RunRobloxOperationAsync(Func<(bool Success, string Message)> operation)
    {
        if (Interlocked.Exchange(ref _robloxOperationRunning, 1) != 0) return null;
        try { return await Task.Run(operation); }
        finally { Volatile.Write(ref _robloxOperationRunning, 0); }
    }

    private void UnlockFpsCommand()
    {
        var outcome = _services.Fps.SetCap(_services.Settings.Current.TargetFps, true);
        SetStatus(outcome.Message);
    }

    private void Region_LocationChanged(object? sender, ServerLocation location)
    {
        if (location.State != "Connected") return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (IsVisible) ShowFeedback($"Servidor conectado · {location.Display}", false);
        }));
    }

    private void Recovery_RecoveryAvailable(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _dashboardView?.ShowRecovery(true);
            if (IsVisible) ShowFeedback("O Roblox fechou após a última aplicação. Um backup seguro está disponível.", true);
        }));
    }

    private void Recovery_SafeModeSuggested(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _services.Settings.Current.SafeMode = true;
            _services.Settings.Save();
            if (IsVisible) ShowFeedback("Modo seguro ativado após duas falhas consecutivas do Roblox.", true);
        }));
    }

    private void TestDiscordRpcCommand() => _ = TestDiscordRpcAsync();

    private async Task TestDiscordRpcAsync()
    {
        SetStatus("Enviando prévia do Discord RPC…");
        var connected = await _services.Discord.TestPreviewAsync();
        SetStatus(connected ? "Prévia do Discord RPC enviada por alguns segundos." : "Abra o Discord para testar o Rich Presence.");
    }

    private void ExecuteSelectedCommand()
    {
        if (CommandList.SelectedItem is not CommandAction action) return;
        HideCommandPalette();
        action.Execute();
    }

    private void NavigateToPage(string page)
    {
        var item = NavigationList.Items.OfType<ListBoxItem>().FirstOrDefault(x => string.Equals(x.Tag?.ToString(), page, StringComparison.OrdinalIgnoreCase));
        if (item is not null) NavigationList.SelectedItem = item;
    }

    public void OpenPage(string page) => NavigateToPage(page);

    public void OpenNoozyAiWithPrompt(string prompt)
    {
        NavigateToPage("noozy-ai");
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (PageContent.Content is NoozyAiView aiView || (_pages.TryGetValue("noozy-ai", out var control) && control is NoozyAiView aiView2 && (aiView = aiView2) != null))
            {
                aiView.AskPrompt(prompt);
            }
        }), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    public void NavigateToFastFlagsForPlace(string placeId, string? gameName = null)
    {
        NavigateToPage("fastflags");
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (PageContent.Content is FastFlagsView flagsView || (_pages.TryGetValue("fastflags", out var control) && control is FastFlagsView flagsView2 && (flagsView = flagsView2) != null))
            {
                flagsView.SelectProfileByPlaceId(placeId);
            }
        }), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    public void HandleProtocol(ProtocolRequest request)
    {
        // Deep links can arrive while the app is minimized to the tray or
        // behind Roblox. Always surface the existing/new window before
        // handling the action so a browser click has an obvious result.
        BringToFront();
        switch (request.Action)
        {
            case ProtocolAction.Join when request.JoinUrl is { } joinUrl:
                try { Process.Start(new ProcessStartInfo(joinUrl) { UseShellExecute = true }); SetStatus("Link Rikeoware: abrindo o jogo…"); }
                catch { SetStatus("Não foi possível abrir o link do jogo."); }
                break;
            case ProtocolAction.ApplyPreset when request.PresetName is { } presetName:
                var normalizedPreset = PresetSlug(presetName);
                var preset = _services.Presets.LoadAll().FirstOrDefault(x => x.Name.Equals(presetName, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(x.Id) && x.Id.Equals(presetName, StringComparison.OrdinalIgnoreCase)) ||
                    PresetSlug(x.Name).Equals(normalizedPreset, StringComparison.OrdinalIgnoreCase));
                if (preset is null) { SetStatus($"Preset não encontrado: {presetName}."); break; }
                ApplyPresetCommand(preset);
                break;
            case ProtocolAction.ImportPreset when request.PresetName is { } token:
                _ = ImportSharedPresetAsync(token);
                break;
            case ProtocolAction.OpenPage when request.Page is { } page:
                NavigateToPage(page);
                SetStatus($"Aberto via link Rikeoware: {page}.");
                break;
        }
    }

    public async void HandleRobloxLaunch(string uri)
    {
        SetStatus("Link do Roblox recebido: aplicando FastFlags antes de abrir o jogo…");
        try
        {
            var settings = _services.Settings.Current;
            var flags = _services.FastFlags.ActiveValues(settings.BlockTelemetry);
            if (settings.AutoApply && flags.Count > 0)
            {
                var models = _services.FastFlags.Flags.ToArray();
                await Task.Run(() => _services.Roblox.ApplyFastFlags(
                    flags, models, settings.DfLock, settings.AutoBackup, settings.SafeMode));
            }

            var result = await Task.Run(() => RobloxLaunchHandler.Launch(uri, _services));
            SetStatus(result.Message);
        }
        catch (Exception ex)
        {
            SetStatus($"Falha ao abrir o Roblox: {ex.Message}");
        }
    }

    private void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        if (!IsVisible) Show();
        Activate();
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            ShowWindow(handle, 5); // SW_SHOW
            SetForegroundWindow(handle);
        }
    }

    private static string PresetSlug(string value) => new(value.Trim().ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    private async Task ImportSharedPresetAsync(string token)
    {
        SetStatus("Baixando preset compartilhado…");
        var result = await _services.PresetShare.DownloadAsync(token);
        if (!result.Success || result.Preset is null) { SetStatus(result.Message); return; }
        var preset = result.Preset;
        var answer = MessageBox.Show(this,
            $"{preset.Name}\n\n{preset.Description}\n\n{preset.Flags.Count} FastFlags serão importadas como preset pessoal.\n\nDeseja continuar?",
            "Preset compartilhado", MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.Yes);
        if (answer != MessageBoxResult.Yes) { SetStatus("Importação do preset cancelada."); return; }
        _services.Presets.SaveCustom(preset);
        SetStatus($"Preset '{preset.Name}' importado com {preset.Flags.Count} FastFlags.");
        NavigateToPage("presets");
    }

    private void ShowOnboardingIfNeeded()
    {
        if (_services.Settings.Current.HasSeenOnboarding || !IsVisible) return;
        ShowOnboarding();
    }

    public void ReplayOnboarding() => ShowOnboarding();

    private void OpenDiagnostics()
    {
        var dialog = new DiagnosticsWindow(_services, SetStatus) { Owner = this };
        dialog.ShowDialog();
    }

    private void OpenHistory()
    {
        var dialog = new HistoryWindow(_services, SetStatus) { Owner = this };
        dialog.ShowDialog();
    }

    private void OpenSessions()
    {
        var dialog = new SessionsWindow(_services) { Owner = this };
        dialog.ShowDialog();
    }

    private void OpenMaintenance()
    {
        var dialog = new MaintenanceWindow(_services) { Owner = this };
        dialog.ShowDialog();
    }

    private async Task CheckForUpdatesOnStartupAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
            if (IsVisible && OnboardingOverlay.Visibility != Visibility.Visible && ShouldCheckForUpdates())
                await CheckForUpdatesAsync(silent: true, force: false);
        }
        catch (OperationCanceledException) { }
    }

    private bool ShouldCheckForUpdates() =>
        !_services.Settings.Current.LastUpdateCheckUtc.HasValue ||
        DateTime.UtcNow - _services.Settings.Current.LastUpdateCheckUtc.Value >= TimeSpan.FromHours(24);

    private async Task CheckForUpdatesAsync(bool silent = false, bool force = true)
    {
        if (!force && !ShouldCheckForUpdates()) return;
        if (!silent) SetStatus("Verificando atualizações…");
        try
        {
            var update = await _updateService.CheckAsync();
            _services.Settings.Current.LastUpdateCheckUtc = DateTime.UtcNow;
            _services.Settings.Save();
            if (update is null)
            {
                // A successful check with no newer version is a normal state,
                // including the startup check. Keep it distinct from network
                // failures while still giving the user visible feedback.
                if (!silent) SetStatus("Nenhuma atualização disponível no momento.");
                return;
            }
            if (silent) { ShowUpdateToast(update); return; }
            OpenUpdateDialog(update);
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Atualizações: {ex.Message}");
            if (!silent) SetStatus("Não foi possível verificar atualizações agora.");
        }
    }

    private void UpdateToast_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_pendingUpdate is null) return;
        var update = _pendingUpdate;
        HideUpdateToast();
        OpenUpdateDialog(update);
    }

    private void ShowUpdateToast(UpdateInfo update)
    {
        if (IsFocusModeActive()) return;
        if (!_services.Settings.Current.ToastsEnabled) return;
        var version = update.Version.ToString();
        if (string.Equals(_services.Settings.Current.LastNotifiedUpdateVersion, version, StringComparison.OrdinalIgnoreCase)) return;
        _services.Settings.Current.LastNotifiedUpdateVersion = version;
        _services.Settings.Save();
        _pendingUpdate = update;
        UpdateToastTitle.Text = $"Rikeoware v{update.Version} disponível";
        UpdateToastMessage.Text = string.IsNullOrWhiteSpace(update.Notes) ? "Uma nova versão está pronta para baixar." : update.Notes.Trim().Replace(Environment.NewLine, " ");
        if (UpdateToastMessage.Text.Length > 115) UpdateToastMessage.Text = UpdateToastMessage.Text[..115] + "…";
        UpdateToast.Visibility = Visibility.Visible;
        UpdateToast.BeginAnimation(UIElement.OpacityProperty, null);
        UpdateToastTransform.BeginAnimation(TranslateTransform.YProperty, null);
        UpdateToast.Opacity = 0;
        UpdateToastTransform.Y = 10;
        if (!AnimationsEnabled)
        {
            UpdateToast.Opacity = 1;
            UpdateToastTransform.Y = 0;
            _updateToastHideTimer.Stop();
            _updateToastHideTimer.Start();
            return;
        }
        var easing = MotionEasing(EasingMode.EaseOut);
        var duration = new Duration(MotionDuration(180));
        UpdateToast.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
        UpdateToastTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, duration) { EasingFunction = easing });
        _updateToastHideTimer.Stop();
        _updateToastHideTimer.Start();
    }

    private void HideUpdateToast()
    {
        _updateToastHideTimer.Stop();
        if (UpdateToast.Visibility != Visibility.Visible) return;
        if (!AnimationsEnabled)
        {
            UpdateToast.Visibility = Visibility.Collapsed;
            _pendingUpdate = null;
            return;
        }
        var duration = MotionDuration(150);
        var fade = new DoubleAnimation(UpdateToast.Opacity, 0, duration);
        fade.Completed += (_, _) => { UpdateToast.Visibility = Visibility.Collapsed; _pendingUpdate = null; };
        UpdateToast.BeginAnimation(UIElement.OpacityProperty, fade);
        UpdateToastTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, MotionDistance(10), duration));
    }

    private void OpenUpdateDialog(UpdateInfo update)
    {
        var dialog = new UpdateWindow(update, _updateService) { Owner = this };
        dialog.ShowDialog();
        SetStatus(dialog.ReleasePageOpened
            ? "Página oficial da atualização aberta no navegador."
            : "Atualização disponível para quando você quiser.");
    }

    private void ShowOnboarding()
    {
        if (OnboardingOverlay.Visibility == Visibility.Visible) return;
        _onboardingStep = 0;
        _onboardingClosing = false;
        OnboardingOverlay.Visibility = Visibility.Visible;
        OnboardingOverlay.IsHitTestVisible = true;
        OnboardingOverlay.BeginAnimation(OpacityProperty, null);
        OnboardingScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        OnboardingScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        OnboardingOverlay.Opacity = 0;
        OnboardingScale.ScaleX = 0.96;
        OnboardingScale.ScaleY = 0.96;
        UpdateOnboardingStep(false);
        if (!AnimationsEnabled)
        {
            OnboardingOverlay.Opacity = 1;
            OnboardingScale.ScaleX = 1;
            OnboardingScale.ScaleY = 1;
            return;
        }
        var easing = MotionEasing(EasingMode.EaseOut);
        OnboardingOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, MotionDuration(160)) { EasingFunction = easing });
        OnboardingScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1, MotionDuration(220)) { EasingFunction = easing });
        OnboardingScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1, MotionDuration(220)) { EasingFunction = easing });
    }

    private void UpdateOnboardingStep(bool animate)
    {
        var panels = new[] { OnboardingStep1, OnboardingStep2, OnboardingStep3, OnboardingStep4 };
        for (var index = 0; index < panels.Length; index++) panels[index].Visibility = index == _onboardingStep ? Visibility.Visible : Visibility.Collapsed;
        OnboardingStepCounter.Text = $"PASSO {_onboardingStep + 1} DE {panels.Length}";
        OnboardingBackButton.IsEnabled = _onboardingStep > 0;
        OnboardingNextButton.Content = _onboardingStep == panels.Length - 1 ? "Concluir" : "Próximo";
        var active = (Brush)FindResource("AccentBrush");
        var inactive = new SolidColorBrush(Color.FromRgb(72, 77, 91));
        OnboardingDot1.Fill = _onboardingStep == 0 ? active : inactive;
        OnboardingDot2.Fill = _onboardingStep == 1 ? active : inactive;
        OnboardingDot3.Fill = _onboardingStep == 2 ? active : inactive;
        OnboardingDot4.Fill = _onboardingStep == 3 ? active : inactive;
        if (!animate || !AnimationsEnabled) return;
        OnboardingStepTransform.BeginAnimation(TranslateTransform.XProperty, null);
        OnboardingStepContent.BeginAnimation(OpacityProperty, null);
        OnboardingStepTransform.X = MotionDistance(10);
        OnboardingStepContent.Opacity = 0;
        var duration = new Duration(MotionDuration(180));
        var easing = MotionEasing(EasingMode.EaseOut);
        OnboardingStepTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(MotionDistance(10), 0, duration) { EasingFunction = easing });
        OnboardingStepContent.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
    }

    private void OnboardingNext_Click(object sender, RoutedEventArgs e)
    {
        if (_onboardingStep >= 3) { FinishOnboarding(); return; }
        _onboardingStep++;
        UpdateOnboardingStep(true);
    }

    private void OnboardingBack_Click(object sender, RoutedEventArgs e)
    {
        if (_onboardingStep <= 0) return;
        _onboardingStep--;
        UpdateOnboardingStep(true);
    }

    private void OnboardingSkip_Click(object sender, RoutedEventArgs e) => FinishOnboarding();

    private void OnboardingOverlay_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource == OnboardingOverlay) FinishOnboarding();
    }

    private void FinishOnboarding()
    {
        if (_onboardingClosing) return;
        _onboardingClosing = true;
        if (!AnimationsEnabled)
        {
            OnboardingOverlay.Visibility = Visibility.Collapsed;
            OnboardingOverlay.IsHitTestVisible = false;
            _onboardingClosing = false;
            _services.Settings.Current.HasSeenOnboarding = true;
            _services.Settings.Save();
            SetStatus("Tutorial concluído.");
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(ShowNavigationChoiceIfNeeded));
            return;
        }
        var duration = MotionDuration(150);
        var easing = MotionEasing(EasingMode.EaseIn);
        var fade = new DoubleAnimation(OnboardingOverlay.Opacity, 0, duration) { EasingFunction = easing };
        fade.Completed += (_, _) =>
        {
            OnboardingOverlay.Visibility = Visibility.Collapsed;
            OnboardingOverlay.IsHitTestVisible = false;
            _onboardingClosing = false;
        };
        OnboardingOverlay.BeginAnimation(OpacityProperty, fade);
        OnboardingScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(OnboardingScale.ScaleX, 0.96, duration) { EasingFunction = easing });
        OnboardingScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(OnboardingScale.ScaleY, 0.96, duration) { EasingFunction = easing });
        _services.Settings.Current.HasSeenOnboarding = true;
        _services.Settings.Save();
        SetStatus("Tutorial concluído.");
        fade.Completed += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(ShowNavigationChoiceIfNeeded));
    }

    private sealed record CommandAction(string Title, string Description, string Icon, Action Execute, string Category, string Keywords = "");

    private void SetSidebarExpanded(bool expanded, bool animate = true, bool persist = true)
    {
        if (!AnimationsEnabled) animate = false;
        _sidebarExpanded = expanded;
        // The glyph is rotated below; keeping one source glyph avoids a
        // double inversion when the rail is collapsed.
        SidebarToggleButton.Content = "◀";
        SidebarToggleButton.ToolTip = LocalizationService.Text(expanded ? "Recolher navegação" : "Expandir navegação", _services.Settings.Current.Language);
        var targetArrowAngle = expanded ? 0d : 180d;
        if (!animate || !IsLoaded)
        {
            SidebarToggleRotation.BeginAnimation(RotateTransform.AngleProperty, null);
            SidebarToggleRotation.Angle = targetArrowAngle;
        }
        else
        {
            SidebarToggleRotation.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation
            {
                To = targetArrowAngle,
                Duration = MotionDuration(180),
                EasingFunction = MotionEasing(EasingMode.EaseOut),
                FillBehavior = FillBehavior.HoldEnd
            }, HandoffBehavior.SnapshotAndReplace);
        }
        var labels = new[]
        {
            NavSectionOverviewText, NavSectionPlayText, NavSectionConfigureText,
            NavSectionToolsText, NavSectionSystemText,
            NavDashboardText, NavFastFlagsText, NavPresetsText, NavIntegrationsText,
            NavServersText, NavVersionsText, NavAccountsText, NavTweaksText,
            NavLogsText, NavNoozyAiText, NavSettingsText, NavAccessibilityText
        };
        var targetWidth = new GridLength(expanded ? SidebarExpandedWidth : SidebarCollapsedWidth);
        if (!animate || !IsLoaded)
        {
            _sidebarAnimationVersion++;
            SidebarColumn.BeginAnimation(ColumnDefinition.WidthProperty, null);
            SidebarColumn.Width = targetWidth;
            SetSidebarContentVisibility(expanded, labels);
            SetSidebarContentOpacity(1, labels);
            UpdateSidebarNavigationLayout(expanded);
        }
        else
        {
            var animationVersion = ++_sidebarAnimationVersion;
            var currentWidth = Math.Max(1, SidebarColumn.ActualWidth);
            var transitionDuration = new Duration(MotionDuration(260));
            var easing = MotionEasing(EasingMode.EaseInOut);
            SidebarColumn.BeginAnimation(ColumnDefinition.WidthProperty, null);
            SidebarColumn.Width = new GridLength(currentWidth);

            // Keep the icon tiles on the same visual path as the column. This avoids
            // the old instant jump between a full-width row and the compact rail.
            var targetItemWidth = expanded ? SidebarExpandedItemWidth : SidebarCollapsedItemWidth;
            foreach (var item in NavigationList.Items.OfType<ListBoxItem>().Where(item => !IsNavigationSection(item)))
            {
                var itemWidth = Math.Max(SidebarCollapsedItemWidth, item.ActualWidth);
                item.BeginAnimation(FrameworkElement.WidthProperty, null);
                item.Width = itemWidth;
                item.Height = 38;
                item.HorizontalContentAlignment = HorizontalAlignment.Center;
                item.Padding = new Thickness(0);
                item.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(itemWidth, targetItemWidth, transitionDuration) { EasingFunction = easing, FillBehavior = FillBehavior.HoldEnd });
            }

            if (expanded)
            {
                SetSidebarContentVisibility(false, labels);
                SetSidebarContentOpacity(0, labels);
            }
            else
            {
                SetSidebarContentVisibility(true, labels);
                SetSidebarContentOpacity(1, labels);
                AnimateSidebarContentOpacity(0, MotionDuration(120), labels);
            }
            var animation = new GridLengthAnimation
            {
                From = new GridLength(currentWidth),
                To = targetWidth,
                Duration = transitionDuration,
                EasingFunction = easing,
                FillBehavior = FillBehavior.HoldEnd
            };
            animation.Completed += (_, _) =>
            {
                if (animationVersion != _sidebarAnimationVersion) return;
                SidebarColumn.BeginAnimation(ColumnDefinition.WidthProperty, null);
                SidebarColumn.Width = targetWidth;
                foreach (var item in NavigationList.Items.OfType<ListBoxItem>().Where(item => !IsNavigationSection(item)))
                {
                    item.BeginAnimation(FrameworkElement.WidthProperty, null);
                }
                UpdateSidebarNavigationLayout(expanded);
                if (expanded)
                {
                    SetSidebarContentVisibility(true, labels);
                    SetSidebarContentOpacity(0, labels);
                    AnimateSidebarContentOpacity(1, MotionDuration(140), labels);
                }
                else
                {
                    SetSidebarContentOpacity(0, labels);
                    SetSidebarContentVisibility(false, labels);
                }
            };
            SidebarColumn.BeginAnimation(ColumnDefinition.WidthProperty, animation, HandoffBehavior.SnapshotAndReplace);
        }
        if (persist)
        {
            _services.Settings.Current.SidebarCollapsed = !expanded;
            _services.Settings.Save();
        }
    }

    private void SetSidebarContentVisibility(bool expanded, IEnumerable<System.Windows.Controls.TextBlock> labels)
    {
        SidebarStatusPanel.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        SidebarSurfaceModeToggleButton.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        SidebarModeToggleButton.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        foreach (var item in NavigationList.Items.OfType<ListBoxItem>().Where(IsNavigationSection))
            item.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        foreach (var label in labels) label.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetSidebarContentOpacity(double opacity, IEnumerable<System.Windows.Controls.TextBlock> labels)
    {
        SidebarStatusPanel.Opacity = opacity;
        foreach (var label in labels) label.Opacity = opacity;
    }

    private void AnimateSidebarContentOpacity(double opacity, TimeSpan duration, IEnumerable<System.Windows.Controls.TextBlock> labels)
    {
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        foreach (var element in new UIElement[] { SidebarStatusPanel }.Concat(labels))
            element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(element.Opacity, opacity, duration) { EasingFunction = easing });
    }

    private void UpdateSidebarNavigationLayout(bool expanded)
    {
        // Keep the collapsed rail intentional: compact icon tiles instead of full-width empty rows.
        SidebarHeader.Margin = expanded ? new Thickness(6, 2, 6, 8) : new Thickness(0);
        NavigationList.HorizontalContentAlignment = expanded ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        foreach (var item in NavigationList.Items.OfType<ListBoxItem>())
        {
            if (IsNavigationSection(item))
            {
                item.Width = expanded ? double.NaN : 0;
                item.Height = expanded ? double.NaN : 0;
                item.HorizontalContentAlignment = expanded ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
                item.Padding = expanded ? new Thickness(8, 16, 8, 5) : new Thickness(0);
                item.Margin = expanded ? new Thickness(0, 5, 0, 0) : new Thickness(0);
                continue;
            }
            item.Width = expanded ? double.NaN : 52;
            item.Height = expanded ? double.NaN : 38;
            item.HorizontalContentAlignment = expanded ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
            item.Padding = expanded ? new Thickness(10, 8, 10, 8) : new Thickness(0);
            item.Margin = expanded ? new Thickness(0, 1, 0, 1) : new Thickness(0, 1, 0, 1);
        }
    }

    private const double SidebarExpandedItemWidth = SidebarExpandedWidth - 28;
    private const double SidebarCollapsedItemWidth = 52;
    private sealed class GridLengthAnimation : AnimationTimeline
    {
        public GridLength From { get; set; }
        public GridLength To { get; set; }
        public IEasingFunction? EasingFunction { get; set; }
        public override Type TargetPropertyType => typeof(GridLength);
        protected override Freezable CreateInstanceCore() => new GridLengthAnimation();
        public override object GetCurrentValue(object defaultOriginValue, object defaultDestinationValue, AnimationClock animationClock)
        {
            var progress = animationClock.CurrentProgress ?? 1d;
            progress = EasingFunction?.Ease(progress) ?? progress;
            var from = From.IsAbsolute ? From.Value : ((GridLength)defaultOriginValue).Value;
            var to = To.IsAbsolute ? To.Value : ((GridLength)defaultDestinationValue).Value;
            return new GridLength(from + ((to - from) * progress), GridUnitType.Pixel);
        }
    }

    private void ShowPage(string page)
    {
        if (!_pages.TryGetValue(page, out var control))
        {
            if (!_pageFactories.TryGetValue(page, out var factory)) return;
            control = factory();
            _pages[page] = control;
        }
        var previousPage = _currentPage;
        _currentPage = page;
        _services.Discord.SetCurrentPage(page);
        PageContent.Content = control;
        if (control is AccessibilityView accView)
        {
            accView.RefreshSettings();
        }
        PageTitle.Text = LocalizationService.Text(page switch
        {
            "fastflags" => "FastFlags", "presets" => "Presets", "integrations" => "Integrações", "servers" => "Servidores", "versions" => "Versões", "accounts" => "Contas",
            "tweaks" => "Tweaks", "logs" => "Logs", "noozy-ai" => "Noozy AI", "settings" => "Configurações", "accessibility" => "Acessibilidade", _ => "Dashboard"
        }, _services.Settings.Current.Language);
        UpdateDockNavigationSelection(page);
        LocalizationService.Apply(PageContent, _services.Settings.Current.Language);
        ApplyButtonTheme();
        AnimatePageTitle();
        var direction = PageOrder(page) >= PageOrder(previousPage) ? 1 : -1;
        if (string.IsNullOrWhiteSpace(previousPage)) direction = 1;
        AnimatePageIn(direction);
    }

    private void ApplyButtonTheme()
    {
        var accent = FindResource("AccentBrush") as Brush;
        var foreground = FindResource("AccentForegroundBrush") as Brush;
        if (accent is null || foreground is null) return;
        ApplyButtonTheme(this, accent, foreground);
    }

    private static void ApplyButtonTheme(DependencyObject root, Brush accent, Brush foreground)
    {
        if (root is Button button && IsPrimaryButton(button, accent))
        {
            button.Background = accent;
            button.Foreground = foreground;
        }
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            ApplyButtonTheme(VisualTreeHelper.GetChild(root, index), accent, foreground);
    }

    private static bool IsPrimaryButton(Button button, Brush accent)
    {
        if (button.Content is string content && content is "Aplicar FastFlags" or "Aplicar no Roblox" or "Adicionar" or "Salvar configurações" or "Salvar preset das flags atuais" or "Confirmar cores" or "Baixar atualização" or "Executar novamente" or "Salvar atalho" or "Aplicar") return true;
        if (button.ReadLocalValue(FrameworkElement.StyleProperty) == DependencyProperty.UnsetValue) return true;
        if (button.Background is not SolidColorBrush background || accent is not SolidColorBrush accentBrush) return false;
        var color = background.Color;
        return color == accentBrush.Color;
    }

    public static int PageOrder(string page) => page switch
    {
        "dashboard" => 0,
        "fastflags" => 1,
        "presets" => 2,
        "integrations" => 3,
        "servers" => 4,
        "versions" => 5,
        "accounts" => 6,
        "tweaks" => 7,
        "logs" => 8,
        "noozy-ai" => 9,
        "settings" => 10,
        "accessibility" => 11,
        _ => -1
    };

    private void AnimatePageIn(int direction = 1)
    {
        if (!IsLoaded || !AnimationsEnabled)
        {
            PageContent.Opacity = 1;
            PageTransitionTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            PageTransitionScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            PageTransitionScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            PageTransitionTranslate.X = 0;
            PageTransitionScale.ScaleX = 1;
            PageTransitionScale.ScaleY = 1;
            return;
        }

        PageTransitionTranslate.BeginAnimation(TranslateTransform.XProperty, null);
        PageTransitionScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        PageTransitionScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        PageTransitionTranslate.X = direction >= 0 ? MotionDistance(10) : -MotionDistance(10);
        PageTransitionScale.ScaleX = 0.99;
        PageTransitionScale.ScaleY = 0.99;
        PageContent.Opacity = 0;
        var duration = new Duration(MotionDuration(220));
        var easing = MotionEasing(EasingMode.EaseOut);
        PageContent.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
        PageTransitionTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(PageTransitionTranslate.X, 0, duration) { EasingFunction = easing });
        PageTransitionScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.99, 1, duration) { EasingFunction = easing });
        PageTransitionScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.99, 1, duration) { EasingFunction = easing });
    }

    private void AnimatePageTitle()
    {
        PageTitleTransform.BeginAnimation(TranslateTransform.XProperty, null);
        PageTitle.BeginAnimation(UIElement.OpacityProperty, null);
        if (!AnimationsEnabled)
        {
            PageTitleTransform.X = 0;
            PageTitle.Opacity = 1;
            return;
        }

        var duration = new Duration(MotionDuration(160));
        var easing = MotionEasing(EasingMode.EaseOut);
        PageTitleTransform.X = MotionDistance(5);
        PageTitle.Opacity = 0.65;
        PageTitleTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(MotionDistance(5), 0, duration) { EasingFunction = easing });
        PageTitle.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.65, 1, duration) { EasingFunction = easing });
    }

    private async Task UpdateStatusAsync()
    {
        if (_statusRefreshing || _windowClosed) return;
        _statusRefreshing = true;
        try
        {
            var stateTask = _services.RobloxLogs.ReadLatestAsync();
            var runningTask = Task.Run(_services.Roblox.GetRunningProcessId);
            var runningPid = await runningTask;
            if (_windowClosed) return;

            var running = runningPid is not null;
            SidebarStatusText.Text = LocalizationService.Text(running ? "Roblox em execução" : "Roblox não detectado", _services.Settings.Current.Language);
            SidebarStatusText.Foreground = running ? (System.Windows.Media.Brush)FindResource("SuccessBrush") : (System.Windows.Media.Brush)FindResource("TextSecondaryBrush");
            SidebarStatusDot.Fill = running ? (System.Windows.Media.Brush)FindResource("SuccessBrush") : (System.Windows.Media.Brush)FindResource("WarningBrush");

            var targetInterval = _services.Settings.Current.StreamingModeEnabled
                ? TimeSpan.FromSeconds(10)
                : (running ? TimeSpan.FromSeconds(1) : TimeSpan.FromSeconds(2.5));
            if (_statusTimer is not null && _statusTimer.Interval != targetInterval)
                _statusTimer.Interval = targetInterval;
            ClockText.Text = DateTime.Now.ToString("ddd, dd MMM • HH:mm:ss", new System.Globalization.CultureInfo(_services.Settings.Current.Language));
            var logState = await stateTask;
            if (_windowClosed) return;

            var game = logState.IsActive && !string.IsNullOrWhiteSpace(logState.PlaceId)
                ? (_services.Settings.Current.StreamingModeEnabled ? "Sessão Roblox" : $"Place {logState.PlaceId}")
                : null;
            _services.Sessions.Update(logState, null, _services.Region.Current);
            _services.Tray.UpdateContext(running, game, _services.Region.Current, _services.Settings.Current.RegionTrackingEnabled);
            _lastRobloxLogState = logState;
            _lastRobloxProcessId = runningPid;
            _ = RefreshTaskbarIconAsync(logState, runningPid);
        }
        catch (Exception ex)
        {
            if (!_windowClosed) _services.Log.Warning($"Status: não foi possível atualizar ({ex.Message}).");
        }
        finally { _statusRefreshing = false; }
    }

    public void ApplyTaskbarIconPreferences()
    {
        _taskbarIconStateKey = null;
        _taskbarIconRetryAfterUtc = DateTime.MinValue;
        _ = RefreshTaskbarIconAsync(_lastRobloxLogState, _lastRobloxProcessId, force: true);
    }

    private async Task RefreshTaskbarIconAsync(RobloxLogState state, int? processId, bool force = false)
    {
        var settings = _services.Settings.Current;

        var mode = NormalizeTaskbarIconMode(settings.TaskbarIconMode);
        var robloxWindowHandle = GetRobloxWindowHandle(processId);
        if (robloxWindowHandle == IntPtr.Zero)
        {
            RestoreRobloxWindowIcon();
            _taskbarIconStateKey = null;
            return;
        }

        var activeUniverseId = state.IsActive ? state.UniverseId : null;
        var activePlaceId = state.IsActive ? state.PlaceId : null;
        var key = mode switch
        {
            "Custom" => $"Custom|{processId}|{settings.TaskbarCustomIconPath}",
            "Game" => $"Game|{processId}|{activeUniverseId}|{activePlaceId}",
            _ => $"Roblox|{processId}"
        };
        if (!force && string.Equals(_taskbarIconStateKey, key, StringComparison.Ordinal) && (_taskbarIconRetryAfterUtc == DateTime.MinValue || DateTime.UtcNow < _taskbarIconRetryAfterUtc)) return;
        _taskbarIconStateKey = key;
        var requestVersion = ++_taskbarIconRequestVersion;

        try
        {
            var (iconImage, icoPath) = mode switch
            {
                "Custom" => await Task.Run(() => _taskbarIconService.LoadCustomIcon(settings.TaskbarCustomIconPath), _taskbarIconCancellation.Token),
                "Game" => await _taskbarIconService.LoadGameIconAsync(activeUniverseId, activePlaceId, _taskbarIconCancellation.Token),
                _ => (null, null)
            };

            if (requestVersion != _taskbarIconRequestVersion || _taskbarIconCancellation.IsCancellationRequested || _windowClosed) return;
            _taskbarIconRetryAfterUtc = iconImage is null && (mode is "Game" or "Custom")
                ? DateTime.UtcNow.AddSeconds(30)
                : DateTime.MinValue;
            ApplyRobloxWindowIcon(robloxWindowHandle, iconImage, icoPath, mode, activeUniverseId ?? activePlaceId);
        }
        catch (OperationCanceledException) when (_taskbarIconCancellation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Ícone da taskbar: não foi possível atualizar ({ex.Message}).");
        }
    }

    private static string NormalizeTaskbarIconMode(string? value) => value?.ToLowerInvariant() switch
    {
        "game" or "jogo" or "auto" => "Game",
        "custom" or "personalizado" or "file" or "arquivo" => "Custom",
        "roblox" or "noozy" or "default" => "Roblox",
        _ => "Roblox"
    };

    private static IntPtr GetRobloxWindowHandle(int? processId)
    {
        if (processId is not { } pid || pid <= 0) return IntPtr.Zero;
        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.MainWindowHandle != IntPtr.Zero && IsWindowVisible(process.MainWindowHandle))
            {
                return process.MainWindowHandle;
            }

            IntPtr found = IntPtr.Zero;
            EnumWindows((hWnd, _) =>
            {
                GetWindowThreadProcessId(hWnd, out var wPid);
                if (wPid == (uint)pid && IsWindowVisible(hWnd) && GetWindow(hWnd, GwOwner) == IntPtr.Zero)
                {
                    var sb = new StringBuilder(256);
                    GetClassName(hWnd, sb, sb.Capacity);
                    var cls = sb.ToString();
                    if (string.Equals(cls, "WINDOWSCLIENT", StringComparison.OrdinalIgnoreCase))
                    {
                        found = hWnd;
                        return false;
                    }
                    if (found == IntPtr.Zero)
                    {
                        found = hWnd;
                    }
                }
                return true;
            }, IntPtr.Zero);

            return found;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private void ApplyRobloxWindowIcon(IntPtr windowHandle, BitmapSource? image, string? icoPath, string mode, string? gameId)
    {
        if (_robloxWindowHandle != windowHandle)
        {
            RestoreRobloxWindowIcon();
            _robloxWindowHandle = windowHandle;
            _originalRobloxBigIcon = ReadWindowIcon(windowHandle, IconBig, GclHicon);
            _originalRobloxSmallIcon = ReadWindowIcon(windowHandle, IconSmall, GclHiconSmall);
            ReadOriginalWindowAppUserModelProperties(windowHandle);
        }

        if (image is null || mode == "Roblox")
        {
            RestoreRobloxWindowIcon();
            return;
        }

        var appId = mode == "Game"
            ? $"Rikeoware.Roblox.Game.{gameId ?? "Unknown"}"
            : "Rikeoware.Roblox.Custom";

        IntPtr bigIcon = IntPtr.Zero;
        IntPtr smallIcon = IntPtr.Zero;

        if (!string.IsNullOrWhiteSpace(icoPath) && File.Exists(icoPath))
        {
            var cxBig = GetSystemMetrics(SmCxIcon);
            var cyBig = GetSystemMetrics(SmCyIcon);
            var cxSmall = GetSystemMetrics(SmCxSmIcon);
            var cySmall = GetSystemMetrics(SmCySmIcon);

            bigIcon = LoadImage(IntPtr.Zero, icoPath, ImageIcon, cxBig > 0 ? cxBig : 32, cyBig > 0 ? cyBig : 32, LrLoadfromfile);
            smallIcon = LoadImage(IntPtr.Zero, icoPath, ImageIcon, cxSmall > 0 ? cxSmall : 16, cySmall > 0 ? cySmall : 16, LrLoadfromfile);
        }

        if (bigIcon == IntPtr.Zero) bigIcon = CreateNativeIcon(image);
        if (smallIcon == IntPtr.Zero) smallIcon = CreateNativeIcon(image);

        if (bigIcon == IntPtr.Zero)
        {
            RestoreRobloxWindowIcon();
            return;
        }

        SendIconMessage(windowHandle, WmSetIcon, (IntPtr)IconBig, bigIcon);
        SendIconMessage(windowHandle, WmSetIcon, (IntPtr)IconSmall, smallIcon != IntPtr.Zero ? smallIcon : bigIcon);

        if (_appliedRobloxBigIcon != IntPtr.Zero) DestroyIcon(_appliedRobloxBigIcon);
        if (_appliedRobloxSmallIcon != IntPtr.Zero && _appliedRobloxSmallIcon != _appliedRobloxBigIcon) DestroyIcon(_appliedRobloxSmallIcon);

        _appliedRobloxBigIcon = bigIcon;
        _appliedRobloxSmallIcon = smallIcon;

        if (!string.IsNullOrWhiteSpace(icoPath) && File.Exists(icoPath))
        {
            SetWindowAppUserModelProperties(windowHandle, appId, icoPath);
            _appliedRobloxAppId = appId;
            _appliedRobloxIcoPath = icoPath;
            RefreshTaskbarTab(windowHandle);
        }
    }

    private void RestoreRobloxWindowIcon()
    {
        if (_robloxWindowHandle != IntPtr.Zero)
        {
            SendIconMessage(_robloxWindowHandle, WmSetIcon, (IntPtr)IconBig, _originalRobloxBigIcon);
            SendIconMessage(_robloxWindowHandle, WmSetIcon, (IntPtr)IconSmall, _originalRobloxSmallIcon);
            RestoreWindowAppUserModelProperties(_robloxWindowHandle);
            RefreshTaskbarTab(_robloxWindowHandle);
        }

        if (_appliedRobloxBigIcon != IntPtr.Zero) DestroyIcon(_appliedRobloxBigIcon);
        if (_appliedRobloxSmallIcon != IntPtr.Zero && _appliedRobloxSmallIcon != _appliedRobloxBigIcon) DestroyIcon(_appliedRobloxSmallIcon);

        _appliedRobloxBigIcon = IntPtr.Zero;
        _appliedRobloxSmallIcon = IntPtr.Zero;
        _appliedRobloxAppId = null;
        _appliedRobloxIcoPath = null;
        _robloxWindowHandle = IntPtr.Zero;
        _originalRobloxBigIcon = IntPtr.Zero;
        _originalRobloxSmallIcon = IntPtr.Zero;
        _originalAppUserModelId = null;
        _originalAppUserModelRelaunchIcon = null;
    }

    private void ReadOriginalWindowAppUserModelProperties(IntPtr hwnd)
    {
        _originalAppUserModelId = null;
        _originalAppUserModelRelaunchIcon = null;
        try
        {
            var iid = IidIPropertyStore;
            if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) == 0 && store != null)
            {
                var pkeyId = PKeyAppUserModelId;
                var pvId = new PROPVARIANT();
                if (store.GetValue(ref pkeyId, ref pvId) == 0 && pvId.vt == 31 && pvId.pwszVal != IntPtr.Zero)
                {
                    _originalAppUserModelId = Marshal.PtrToStringUni(pvId.pwszVal);
                }
                pvId.Dispose();

                var pkeyIcon = PKeyAppUserModelRelaunchIconResource;
                var pvIcon = new PROPVARIANT();
                if (store.GetValue(ref pkeyIcon, ref pvIcon) == 0 && pvIcon.vt == 31 && pvIcon.pwszVal != IntPtr.Zero)
                {
                    _originalAppUserModelRelaunchIcon = Marshal.PtrToStringUni(pvIcon.pwszVal);
                }
                pvIcon.Dispose();

            }
        }
        catch { }
    }

    private static void SetWindowAppUserModelProperties(IntPtr hwnd, string appId, string iconResource)
    {
        try
        {
            var iid = IidIPropertyStore;
            if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) == 0 && store != null)
            {
                var pkeyId = PKeyAppUserModelId;
                var pvId = PROPVARIANT.FromString(appId);
                try
                {
                    store.SetValue(ref pkeyId, ref pvId);
                }
                finally
                {
                    pvId.Dispose();
                }

                var pkeyIcon = PKeyAppUserModelRelaunchIconResource;
                var pvIcon = PROPVARIANT.FromString(iconResource);
                try
                {
                    store.SetValue(ref pkeyIcon, ref pvIcon);
                }
                finally
                {
                    pvIcon.Dispose();
                }

                store.Commit();
            }
        }
        catch { }
    }

    private void RestoreWindowAppUserModelProperties(IntPtr hwnd)
    {
        try
        {
            var iid = IidIPropertyStore;
            if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) == 0 && store != null)
            {
                var pkeyId = PKeyAppUserModelId;
                if (!string.IsNullOrEmpty(_originalAppUserModelId))
                {
                    var pvId = PROPVARIANT.FromString(_originalAppUserModelId);
                    try
                    {
                        store.SetValue(ref pkeyId, ref pvId);
                    }
                    finally
                    {
                        pvId.Dispose();
                    }
                }
                else
                {
                    var empty = PROPVARIANT.Empty();
                    try
                    {
                        store.SetValue(ref pkeyId, ref empty);
                    }
                    finally
                    {
                        empty.Dispose();
                    }
                }

                var pkeyIcon = PKeyAppUserModelRelaunchIconResource;
                if (!string.IsNullOrEmpty(_originalAppUserModelRelaunchIcon))
                {
                    var pvIcon = PROPVARIANT.FromString(_originalAppUserModelRelaunchIcon);
                    try
                    {
                        store.SetValue(ref pkeyIcon, ref pvIcon);
                    }
                    finally
                    {
                        pvIcon.Dispose();
                    }
                }
                else
                {
                    var empty = PROPVARIANT.Empty();
                    try
                    {
                        store.SetValue(ref pkeyIcon, ref empty);
                    }
                    finally
                    {
                        empty.Dispose();
                    }
                }

                store.Commit();
            }
        }
        catch { }
    }

    private static void RefreshTaskbarTab(IntPtr hwnd)
    {
        try
        {
            var taskbar = (ITaskbarList)new TaskbarListClass();
            taskbar.HrInit();
            taskbar.DeleteTab(hwnd);
            taskbar.AddTab(hwnd);
        }
        catch { }
        try
        {
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SwpNomove | SwpNosize | SwpNozorder | SwpNoactivate | SwpFramechanged);
        }
        catch { }
    }

    private static IntPtr ReadWindowIcon(IntPtr windowHandle, int iconType, int classIconIndex)
    {
        var icon = SendIconMessage(windowHandle, WmGetIcon, (IntPtr)iconType, IntPtr.Zero);
        return icon != IntPtr.Zero ? icon : GetClassLongPtr(windowHandle, classIconIndex);
    }

    private static IntPtr SendIconMessage(IntPtr windowHandle, uint message, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            return SendMessageTimeout(windowHandle, message, wParam, lParam, SmtoAbortIfHung, 500, out var result) != IntPtr.Zero
                ? result
                : IntPtr.Zero;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private static IntPtr CreateNativeIcon(BitmapSource source)
    {
        try
        {
            const int size = 128;
            var rendered = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            var image = new System.Windows.Controls.Image { Source = source, Width = size, Height = size, Stretch = Stretch.Uniform };
            image.Measure(new Size(size, size));
            image.Arrange(new Rect(0, 0, size, size));
            rendered.Render(image);

            var stride = size * 4;
            var pixels = new byte[stride * size];
            rendered.CopyPixels(pixels, stride, 0);
            using var bitmap = new DrawingBitmap(size, size, DrawingPixelFormat.Format32bppPArgb);
            var area = new DrawingRectangle(0, 0, size, size);
            var data = bitmap.LockBits(area, DrawingImageLockMode.WriteOnly, DrawingPixelFormat.Format32bppPArgb);
            try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
            finally { bitmap.UnlockBits(data); }
            return bitmap.GetHicon();
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private void ApplyNativeChrome()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var dark = 1;
            var chrome = unchecked((int)0x00211E1B); // COLORREF: #1B1E21
            var text = unchecked((int)0x00F2F3F5);
            DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
            DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref chrome, sizeof(int));
            DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref chrome, sizeof(int));
            DwmSetWindowAttribute(hwnd, DwmwaTextColor, ref text, sizeof(int));
            _services.Theme.ApplyMicaBackdrop(this);
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    private void SetStatus(string message)
    {
        var accountNames = _services.Accounts.GetAll().SelectMany(account => new[] { account.Label, account.Username, account.DisplayName });
        var visibleMessage = PrivacyMaskService.Mask(message, _services.Settings.Current.StreamingModeEnabled, accountNames);
        visibleMessage = LocalizationService.Text(visibleMessage, _services.Settings.Current.Language);
        StatusAnnouncer.Text = visibleMessage;
        _services.Log.Info(message);
        ShowFeedback(visibleMessage, IsFailure(message));
        if (_services.Settings.Current.ScreenReaderAnnouncements)
        {
            try
            {
                var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(StatusAnnouncer)
                    ?? System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(StatusAnnouncer);
                peer?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
            }
            catch { }
        }
    }

    private void ShowFeedback(string message, bool failed)
    {
        if (!_services.Settings.Current.ToastsEnabled || (IsFocusModeActive() && !failed)) return;
        FeedbackToastTitle.Text = LocalizationService.Text(FeedbackTitle(message, failed), _services.Settings.Current.Language);
        FeedbackToastMessage.Text = message;
        FeedbackToastIcon.Text = failed ? "\uE783" : "\uE73E";
        FeedbackToastIconSurface.Background = (Brush)FindResource(failed ? "DangerBrush" : "SuccessBrush");
        FeedbackToastIcon.Foreground = Brushes.White;
        FeedbackToast.BorderBrush = (Brush)FindResource(failed ? "DangerBrush" : "SuccessBrush");
        FeedbackToast.Visibility = Visibility.Visible;
        FeedbackToast.IsHitTestVisible = false;
        _feedbackHideTimer.Stop();
        FeedbackToast.BeginAnimation(UIElement.OpacityProperty, null);
        FeedbackToastTransform.BeginAnimation(TranslateTransform.YProperty, null);
        FeedbackToast.Opacity = 0;
        FeedbackToastTransform.Y = 10;
        if (!AnimationsEnabled)
        {
            FeedbackToast.Opacity = 1;
            FeedbackToastTransform.Y = 0;
            _feedbackHideTimer.Interval = TimeSpan.FromSeconds(5);
            _feedbackHideTimer.Start();
            return;
        }
        var duration = new Duration(MotionDuration(180));
        var easing = MotionEasing(EasingMode.EaseOut);
        FeedbackToast.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = easing });
        FeedbackToastTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, duration) { EasingFunction = easing });
        _feedbackHideTimer.Interval = TimeSpan.FromSeconds(5);
        _feedbackHideTimer.Start();
    }

    private bool IsFocusModeActive() => _services.Settings.Current.FocusModeEnabled && _services.Roblox.IsRunning;

    private void HideFeedback()
    {
        _feedbackHideTimer.Stop();
        if (!AnimationsEnabled)
        {
            FeedbackToast.Visibility = Visibility.Collapsed;
            FeedbackToastTransform.Y = 10;
            return;
        }
        var duration = new Duration(MotionDuration(160));
        var easing = MotionEasing(EasingMode.EaseIn);
        var fade = new DoubleAnimation(FeedbackToast.Opacity, 0, duration) { EasingFunction = easing };
        fade.Completed += (_, _) =>
        {
            FeedbackToast.Visibility = Visibility.Collapsed;
            FeedbackToast.IsHitTestVisible = false;
            FeedbackToastTransform.Y = 10;
        };
        FeedbackToast.BeginAnimation(UIElement.OpacityProperty, fade);
        FeedbackToastTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 10, duration) { EasingFunction = easing });
    }

    private static bool IsFailure(string message) =>
        message.Contains("não foi possível", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("falha", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("erro", StringComparison.OrdinalIgnoreCase);

    private static string FeedbackTitle(string message, bool failed)
    {
        if (failed) return "Não foi possível concluir";
        if (message.Contains("nenhuma atualização", StringComparison.OrdinalIgnoreCase)) return "Nenhuma atualização disponível";
        if (message.Contains("servidor conectado", StringComparison.OrdinalIgnoreCase)) return "Servidor conectado";
        if (message.Contains("configurações", StringComparison.OrdinalIgnoreCase) && message.Contains("salv", StringComparison.OrdinalIgnoreCase)) return "Configurações salvas com sucesso!";
        if (message.Contains("preset", StringComparison.OrdinalIgnoreCase) && message.Contains("salv", StringComparison.OrdinalIgnoreCase)) return "Preset salvo com sucesso!";
        if (message.Contains("import", StringComparison.OrdinalIgnoreCase)) return "Importação concluída";
        if (message.Contains("export", StringComparison.OrdinalIgnoreCase)) return "Exportação concluída";
        if (message.Contains("diagnóstico", StringComparison.OrdinalIgnoreCase)) return "Diagnóstico concluído";
        if (message.Contains("backup", StringComparison.OrdinalIgnoreCase) || message.Contains("restaur", StringComparison.OrdinalIgnoreCase)) return "Backup restaurado";
        if (message.Contains("histórico", StringComparison.OrdinalIgnoreCase)) return "Histórico atualizado";
        if (message.Contains("sincroniz", StringComparison.OrdinalIgnoreCase) || message.Contains("versão", StringComparison.OrdinalIgnoreCase)) return "Sincronização concluída";
        if (message.Contains("atualiza", StringComparison.OrdinalIgnoreCase)) return "Atualizações verificadas";
        if (message.Contains("aplic", StringComparison.OrdinalIgnoreCase)) return "Alterações aplicadas";
        if (message.Contains("remov", StringComparison.OrdinalIgnoreCase) || message.Contains("exclu", StringComparison.OrdinalIgnoreCase)) return "Remoção concluída";
        return "Concluído";
    }

    public void ApplyVisualPreferences()
    {
        ThemeService.Apply(_services.Settings.Current);
        Background = (Brush)FindResource("AppBackgroundBrush");
        var settings = _services.Settings.Current;
        ApplySidebarSurfaceMode(settings.SidebarSurfaceMode);
        ApplyNavigationMode(settings.NavigationMode, animate: false, persist: false);
        ApplyUiScale(settings.UiScalePercent, adjustWindow: false);
        if (FindResource("AccentBrush") is SolidColorBrush accent)
        {
            var glow = new RadialGradientBrush
            {
                Center = new Point(0.82, 0.12), RadiusX = 0.9, RadiusY = 0.85
            };
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x46, accent.Color.R, accent.Color.G, accent.Color.B), 0));
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.Color.R, accent.Color.G, accent.Color.B), 1));
            BackgroundGlow.Background = glow;
        }
        BackgroundGlow.Visibility = settings.BackgroundMode.Equals("Aurora", StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
        AppBackgroundImage.Visibility = Visibility.Collapsed;
        AppAnimatedWallpaper.Visibility = Visibility.Collapsed;
        AppAnimatedGifImage.Visibility = Visibility.Collapsed;
        var wallpaperQuality = GetWallpaperQualitySettings();
        RenderOptions.SetBitmapScalingMode(AppAnimatedWallpaper, wallpaperQuality.ScalingMode);
        RenderOptions.SetBitmapScalingMode(AppAnimatedGifImage, wallpaperQuality.ScalingMode);
        if (settings.BackgroundMode.Equals("Image", StringComparison.OrdinalIgnoreCase) && File.Exists(settings.BackgroundPath))
        {
            StopAnimatedWallpaper();
            try
            {
                if (!string.Equals(_backgroundImagePath, settings.BackgroundPath, StringComparison.OrdinalIgnoreCase))
                {
                    _backgroundImageSource = LoadBackgroundImage(settings.BackgroundPath);
                    _backgroundImagePath = settings.BackgroundPath;
                }
                AppBackgroundImage.Source = _backgroundImageSource;
                AppBackgroundImage.Opacity = Math.Clamp(settings.BackgroundOpacity, 0.03, 0.65);
                AppBackgroundImage.Visibility = _backgroundImageSource is null ? Visibility.Collapsed : Visibility.Visible;
            }
            catch { _backgroundImageSource = null; _backgroundImagePath = null; AppBackgroundImage.Source = null; }
        }
        else if (settings.BackgroundMode.Equals("Animated", StringComparison.OrdinalIgnoreCase) && File.Exists(settings.BackgroundPath) && !settings.StreamingModeEnabled)
        {
            ConfigureAnimatedWallpaper(settings.BackgroundPath, Math.Clamp(settings.BackgroundOpacity, 0.03, 0.65));
        }
        else
        {
            StopAnimatedWallpaper();
        }
        _dashboardView?.ApplyPreferences();
        LocalizationService.CurrentLanguage = settings.Language;
        LocalizationService.Apply(this, settings.Language);
        if (PageContent.Content is LogsView logsView)
        {
            logsView.RefreshVisibleEntries();
        }
        if (!AnimationsEnabled)
        {
            foreach (var button in _motionButtons)
            {
                if (button.RenderTransform is ScaleTransform scale)
                {
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                    scale.ScaleX = 1;
                    scale.ScaleY = 1;
                }
            }
        }
        SidebarToggleButton.ToolTip = LocalizationService.Text(
            _sidebarExpanded ? "Recolher navegação" : "Expandir navegação", settings.Language);
        SidebarSurfaceModeToggleButton.ToolTip = LocalizationService.Text(
            settings.SidebarSurfaceMode == SidebarSurfaceMode.Glass ? "Usar aparência sólida" : "Usar aparência glass", settings.Language);
        SidebarModeToggleButton.ToolTip = LocalizationService.Text(
            settings.NavigationMode == NavigationMode.Top ? "Usar navegação lateral" : "Usar dock flutuante", settings.Language);
        DockNavigationModeToggleButton.ToolTip = LocalizationService.Text(
            settings.NavigationMode == NavigationMode.Top ? "Usar navegação lateral" : "Usar dock flutuante", settings.Language);
        UpdateDockNavigationSelection(_currentPage);
        if (!string.IsNullOrWhiteSpace(_currentPage))
        {
            PageTitle.Text = LocalizationService.Text(_currentPage switch
            {
                "fastflags" => "FastFlags", "presets" => "Presets", "integrations" => "Integrações", "servers" => "Servidores", "versions" => "Versões", "accounts" => "Contas",
                "tweaks" => "Tweaks", "logs" => "Logs", "noozy-ai" => "Noozy AI", "settings" => "Configurações", "accessibility" => "Acessibilidade", _ => "Dashboard"
            }, settings.Language);
        }
        _ = UpdateStatusAsync();
        if (_pages.TryGetValue("accessibility", out var acc) && acc is AccessibilityView accPageView)
        {
            accPageView.RefreshSettings();
        }
        ApplyButtonTheme();
    }

    private static BitmapImage? LoadBackgroundImage(string path)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri(path, UriKind.Absolute);
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private void ApplyBackgroundOpacity(double opacity)
    {
        var value = Math.Clamp(opacity, 0.03, 0.65);
        if (AppBackgroundImage.Visibility == Visibility.Visible) AppBackgroundImage.Opacity = value;
        if (AppAnimatedWallpaper.Visibility == Visibility.Visible) AppAnimatedWallpaper.Opacity = value;
        if (AppAnimatedGifImage.Visibility == Visibility.Visible) AppAnimatedGifImage.Opacity = value;
    }

    private void ConfigureAnimatedWallpaper(string path, double opacity)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (!IsAnimatedWallpaperFile(path))
        {
            StopAnimatedWallpaper();
            return;
        }
        var key = $"{extension}:{path}:{_services.Settings.Current.WallpaperQuality}";
        var isGif = extension == ".gif";
        if (!string.Equals(_activeAnimatedWallpaperKey, key, StringComparison.OrdinalIgnoreCase))
        {
            StopAnimatedWallpaper();
            _activeAnimatedWallpaperKey = key;
            if (isGif)
            {
                _ = LoadAnimatedGifAsync(path);
                return;
            }

            try
            {
                AppAnimatedWallpaper.Source = new Uri(path, UriKind.Absolute);
                AppAnimatedWallpaper.Opacity = opacity;
                AppAnimatedWallpaper.Visibility = Visibility.Visible;
                if (CanPlayWallpaper) AppAnimatedWallpaper.Play();
            }
            catch (Exception ex)
            {
                AppAnimatedWallpaper.Visibility = Visibility.Collapsed;
                _services.Log.Warning($"Wallpaper animado: não foi possível abrir o arquivo ({ex.Message}).");
            }
            return;
        }

        if (isGif)
        {
            AppAnimatedGifImage.Opacity = opacity;
            if (_animatedGifFrames.Count > 0)
            {
                AppAnimatedGifImage.Visibility = Visibility.Visible;
                if (CanPlayWallpaper && !_animatedGifTimer.IsEnabled) _animatedGifTimer.Start();
            }
        }
        else if (AppAnimatedWallpaper.Source is not null)
        {
            AppAnimatedWallpaper.Opacity = opacity;
            AppAnimatedWallpaper.Visibility = Visibility.Visible;
            if (CanPlayWallpaper) AppAnimatedWallpaper.Play();
        }
    }

    private async Task LoadAnimatedGifAsync(string path)
    {
        var version = ++_animatedGifLoadVersion;
        try
        {
            var quality = GetWallpaperQualitySettings();
            var frames = await Task.Run(() => LoadGifFrames(path, quality));
            if (version != _animatedGifLoadVersion ||
                !_services.Settings.Current.BackgroundMode.Equals("Animated", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(_services.Settings.Current.BackgroundPath, path, StringComparison.OrdinalIgnoreCase)) return;
            if (frames.Count == 0) throw new InvalidDataException("O GIF não contém quadros válidos.");

            _animatedGifFrames = frames;
            _animatedGifFrameIndex = 0;
            AppAnimatedGifImage.Source = frames[0].Source;
            AppAnimatedGifImage.Opacity = Math.Clamp(_services.Settings.Current.BackgroundOpacity, 0.03, 0.65);
            AppAnimatedGifImage.Visibility = Visibility.Visible;
            _animatedGifTimer.Interval = frames[0].Delay;
            if (CanPlayWallpaper) _animatedGifTimer.Start();
        }
        catch (Exception ex)
        {
            if (version == _animatedGifLoadVersion)
                _services.Log.Warning($"Wallpaper animado: não foi possível carregar o GIF ({ex.Message}).");
        }
    }

    private static IReadOnlyList<AnimatedGifFrame> LoadGifFrames(string path, WallpaperQualitySettings quality)
    {
        using var stream = File.OpenRead(path);
        var decoder = new GifBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        return decoder.Frames.Select(frame =>
        {
            var delay = ReadGifDelay(frame);
            var source = (BitmapSource)frame;
            if (quality.MaxDecodeWidth > 0 && frame.PixelWidth > quality.MaxDecodeWidth)
            {
                var scale = quality.MaxDecodeWidth / (double)frame.PixelWidth;
                var transformed = new TransformedBitmap(source, new ScaleTransform(scale, scale));
                if (transformed.CanFreeze) transformed.Freeze();
                source = transformed;
            }
            if (frame.CanFreeze) frame.Freeze();
            if (quality.MaxFps > 0)
            {
                var minimumDelay = TimeSpan.FromSeconds(1d / quality.MaxFps);
                if (delay < minimumDelay) delay = minimumDelay;
            }
            return new AnimatedGifFrame(source, delay);
        }).ToArray();
    }

    private WallpaperQualitySettings GetWallpaperQualitySettings()
    {
        var quality = _services.Settings.Current.WallpaperQuality;
        return quality.ToLowerInvariant() switch
        {
            "low" => new WallpaperQualitySettings(15, 1280, BitmapScalingMode.LowQuality),
            "medium" => new WallpaperQualitySettings(24, 1920, BitmapScalingMode.Linear),
            "high" => new WallpaperQualitySettings(0, 0, BitmapScalingMode.Fant),
            _ => new WallpaperQualitySettings(30, GetWallpaperDecodeWidth(), BitmapScalingMode.Linear)
        };
    }

    private int GetWallpaperDecodeWidth()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var monitorWidth = SystemParameters.WorkArea.Width * dpi.DpiScaleX;
        return (int)Math.Clamp(Math.Round(monitorWidth), 960, 3840);
    }

    private bool CanPlayWallpaper => !_services.Settings.Current.StreamingModeEnabled && IsLoaded && IsVisible && WindowState != WindowState.Minimized && IsActive;

    private void PauseAnimatedWallpaper()
    {
        if (AppAnimatedWallpaper.Source is null && _animatedGifFrames.Count == 0) return;
        _wallpaperPausedForInactive = true;
        _animatedGifTimer.Stop();
        try { AppAnimatedWallpaper.Pause(); } catch { }
    }

    private void ResumeAnimatedWallpaper()
    {
        if (!CanPlayWallpaper) return;
        var wasPaused = _wallpaperPausedForInactive;
        _wallpaperPausedForInactive = false;
        if (_animatedGifFrames.Count > 0)
        {
            if (!wasPaused && _animatedGifTimer.IsEnabled) return;
            _animatedGifTimer.Interval = _animatedGifFrames[_animatedGifFrameIndex].Delay;
            _animatedGifTimer.Start();
        }
        else if (AppAnimatedWallpaper.Source is not null)
        {
            try { AppAnimatedWallpaper.Play(); } catch { }
        }
    }

    private static TimeSpan ReadGifDelay(BitmapFrame frame)
    {
        try
        {
            if (frame.Metadata is BitmapMetadata metadata)
            {
                var raw = metadata.GetQuery("/grctlext/Delay");
                var hundredths = raw switch
                {
                    byte value => value,
                    ushort value => value,
                    uint value => value,
                    ulong value => (long)Math.Min(value, int.MaxValue),
                    _ => 0
                };
                if (hundredths > 0) return TimeSpan.FromMilliseconds(Math.Clamp(hundredths * 10L, 20L, 2000L));
            }
        }
        catch { }
        return TimeSpan.FromMilliseconds(100);
    }

    private static bool IsAnimatedWallpaperFile(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".gif" or ".mp4" or ".m4v" or ".wmv" or ".avi" or ".mov";

    private void AnimatedGifTimer_Tick(object? sender, EventArgs e)
    {
        if (_animatedGifFrames.Count == 0) return;
        if (!CanPlayWallpaper)
        {
            _animatedGifTimer.Stop();
            return;
        }
        _animatedGifFrameIndex = (_animatedGifFrameIndex + 1) % _animatedGifFrames.Count;
        var frame = _animatedGifFrames[_animatedGifFrameIndex];
        AppAnimatedGifImage.Source = frame.Source;
        _animatedGifTimer.Interval = frame.Delay;
    }

    private void AnimatedWallpaper_MediaOpened(object sender, RoutedEventArgs e)
    {
        if (_services.Settings.Current.BackgroundMode.Equals("Animated", StringComparison.OrdinalIgnoreCase))
        {
            AppAnimatedWallpaper.Visibility = Visibility.Visible;
            if (CanPlayWallpaper) AppAnimatedWallpaper.Play();
        }
    }

    private void AnimatedWallpaper_MediaEnded(object sender, RoutedEventArgs e)
    {
        if (!_services.Settings.Current.BackgroundMode.Equals("Animated", StringComparison.OrdinalIgnoreCase)) return;
        if (!CanPlayWallpaper)
        {
            PauseAnimatedWallpaper();
            return;
        }
        AppAnimatedWallpaper.Position = TimeSpan.Zero;
        AppAnimatedWallpaper.Play();
    }

    private void AnimatedWallpaper_MediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        AppAnimatedWallpaper.Visibility = Visibility.Collapsed;
        _services.Log.Warning($"Wallpaper animado: formato de vídeo não suportado ou arquivo inválido ({e.ErrorException?.Message ?? "erro desconhecido"}).");
    }

    private void StopAnimatedWallpaper()
    {
        _animatedGifLoadVersion++;
        _animatedGifTimer.Stop();
        _animatedGifFrames = [];
        _animatedGifFrameIndex = 0;
        _wallpaperPausedForInactive = false;
        AppAnimatedGifImage.Source = null;
        AppAnimatedGifImage.Visibility = Visibility.Collapsed;
        try { AppAnimatedWallpaper.Stop(); } catch { }
        AppAnimatedWallpaper.Source = null;
        AppAnimatedWallpaper.Visibility = Visibility.Collapsed;
        _activeAnimatedWallpaperKey = null;
    }

    private sealed record WallpaperQualitySettings(int MaxFps, int MaxDecodeWidth, BitmapScalingMode ScalingMode);
    private sealed record AnimatedGifFrame(BitmapSource Source, TimeSpan Delay);

    protected override void OnClosed(EventArgs e)
    {
        _windowClosed = true;
        _statusTimer.Stop();
        _feedbackHideTimer.Stop();
        _updateToastHideTimer.Stop();
        _animatedGifTimer.Stop();
        _services.Region.LocationChanged -= Region_LocationChanged;
        _services.Recovery.RecoveryAvailable -= Recovery_RecoveryAvailable;
        _services.Recovery.SafeModeSuggested -= Recovery_SafeModeSuggested;
        StopAnimatedWallpaper();
        RestoreRobloxWindowIcon();
        _taskbarIconCancellation.Cancel();
        SaveWindowLayout();
        _services.Settings.Save();
        _services.FastFlags.Save();
        _services.Dispose();
        base.OnClosed(e);
    }

    private void RestoreWindowLayout()
    {
        var settings = _services.Settings.Current;
        if (!settings.RememberWindowLayout) return;
        Width = Math.Clamp(settings.WindowWidth, MinWidth, SystemParameters.VirtualScreenWidth);
        Height = Math.Clamp(settings.WindowHeight, MinHeight, SystemParameters.VirtualScreenHeight);
        if (settings.WindowLeft is { } left && settings.WindowTop is { } top &&
            left > SystemParameters.VirtualScreenLeft - Width + 80 && left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 80 &&
            top > SystemParameters.VirtualScreenTop - Height + 80 && top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 80)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left; Top = top;
        }
    }

    private void EnsureWindowVisibleOnCurrentMonitor()
    {
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            var deviceWorkArea = GetMonitorWorkArea(handle);
            var transform = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice;
            Rect workArea;
            if (transform.HasValue)
            {
                var matrix = transform.Value;
                var points = new[]
                {
                    matrix.Transform(new Point(deviceWorkArea.Left, deviceWorkArea.Top)),
                    matrix.Transform(new Point(deviceWorkArea.Right, deviceWorkArea.Top)),
                    matrix.Transform(new Point(deviceWorkArea.Left, deviceWorkArea.Bottom)),
                    matrix.Transform(new Point(deviceWorkArea.Right, deviceWorkArea.Bottom))
                };
                workArea = new Rect(
                    points.Min(point => point.X), points.Min(point => point.Y),
                    points.Max(point => point.X) - points.Min(point => point.X),
                    points.Max(point => point.Y) - points.Min(point => point.Y));
            }
            else
            {
                workArea = new Rect(SystemParameters.WorkArea.Left, SystemParameters.WorkArea.Top, SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);
            }
            var width = Math.Min(Width, workArea.Width);
            var height = Math.Min(Height, workArea.Height);
            Left = Math.Clamp(Left, workArea.Left, workArea.Right - width);
            Top = Math.Clamp(Top, workArea.Top, workArea.Bottom - height);
        }
        catch { }
    }

    private void SaveWindowLayout()
    {
        var settings = _services.Settings.Current;
        if (!settings.RememberWindowLayout || WindowState == WindowState.Minimized) return;
        settings.WindowWidth = Math.Clamp(RestoreBounds.Width > 0 ? RestoreBounds.Width : ActualWidth, MinWidth, 3840);
        settings.WindowHeight = Math.Clamp(RestoreBounds.Height > 0 ? RestoreBounds.Height : ActualHeight, MinHeight, 2160);
        settings.WindowLeft = RestoreBounds.Left is > -100000 and < 100000 ? RestoreBounds.Left : Left;
        settings.WindowTop = RestoreBounds.Top is > -100000 and < 100000 ? RestoreBounds.Top : Top;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_services.Settings.Current.CloseToTray && !_services.Tray.IsExitRequested)
        {
            e.Cancel = true;
            _services.Tray.HideToTray();
            return;
        }
        base.OnClosing(e);
    }

    private Rect GetCurrentWorkArea()
    {
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
            {
                var deviceWorkArea = GetMonitorWorkArea(handle);
                var transform = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice;
                if (transform.HasValue)
                {
                    var matrix = transform.Value;
                    var points = new[]
                    {
                        matrix.Transform(new Point(deviceWorkArea.Left, deviceWorkArea.Top)),
                        matrix.Transform(new Point(deviceWorkArea.Right, deviceWorkArea.Top)),
                        matrix.Transform(new Point(deviceWorkArea.Left, deviceWorkArea.Bottom)),
                        matrix.Transform(new Point(deviceWorkArea.Right, deviceWorkArea.Bottom))
                    };
                    return new Rect(
                        points.Min(point => point.X), points.Min(point => point.Y),
                        points.Max(point => point.X) - points.Min(point => point.X),
                        points.Max(point => point.Y) - points.Min(point => point.Y));
                }
                return deviceWorkArea;
            }
        }
        catch { }
        return new Rect(SystemParameters.WorkArea.Left, SystemParameters.WorkArea.Top, SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);
    }

    public void ApplyUiScale(int percent, bool adjustWindow)
    {
        var scale = Math.Clamp(percent / 100.0, 0.8, 2.0);
        if (UiScaleTransform is not null)
        {
            UiScaleTransform.ScaleX = scale;
            UiScaleTransform.ScaleY = scale;
        }
        if (adjustWindow && WindowState == WindowState.Normal)
        {
            AdjustWindowSizeForScale(scale);
        }
        UpdateResponsiveLayout();
    }

    private void AdjustWindowSizeForScale(double scale)
    {
        if (WindowState != WindowState.Normal) return;
        var workArea = GetCurrentWorkArea();
        var maxWidth = Math.Max(760, workArea.Width - 40);
        var maxHeight = Math.Max(500, workArea.Height - 40);

        var (baseW, baseH) = GetBaseDimensionsForPreset(_services.Settings.Current.WindowScalePreset);
        var targetW = Math.Clamp(baseW * scale, 760, maxWidth);
        var targetH = Math.Clamp(baseH * scale, 500, maxHeight);

        Width = targetW;
        Height = targetH;
        ClampWindowPosition();
    }

    public static (double Width, double Height) GetBaseDimensionsForPreset(string? preset) => preset switch
    {
        "Medium" => (1360, 840),
        "Large" => (1500, 920),
        "Wide" => (1680, 1000),
        "Full" => (1920, 1080),
        _ => (1200, 760)
    };

    public void ApplyWindowPreset(string preset)
    {
        if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
        _services.Settings.Current.WindowScalePreset = preset;
        var (baseW, baseH) = GetBaseDimensionsForPreset(preset);
        var scale = _services.Settings.Current.AutoAdjustWindowSizeOnZoom
            ? Math.Clamp(_services.Settings.Current.UiScalePercent / 100.0, 0.8, 2.0)
            : 1.0;
        var workArea = GetCurrentWorkArea();
        var maxWidth = Math.Max(760, workArea.Width - 40);
        var maxHeight = Math.Max(500, workArea.Height - 40);

        Width = Math.Clamp(baseW * scale, 760, maxWidth);
        Height = Math.Clamp(baseH * scale, 500, maxHeight);
        CenterWindowOnScreen();
    }

    public void CenterWindowOnScreen()
    {
        var workArea = GetCurrentWorkArea();
        Left = Math.Max(workArea.Left, workArea.Left + (workArea.Width - Width) / 2);
        Top = Math.Max(workArea.Top, workArea.Top + (workArea.Height - Height) / 2);
    }

    public void ResetWindowDimensions()
    {
        _services.Settings.Current.WindowScalePreset = "Default";
        _services.Settings.Current.UiScalePercent = 100;
        _services.Settings.Current.TextScalePercent = 100;
        _services.Settings.Save();
        ApplyWindowPreset("Default");
        ApplyVisualPreferences();
    }

    private void ClampWindowPosition()
    {
        var workArea = GetCurrentWorkArea();
        if (Left + Width > workArea.Right) Left = Math.Max(workArea.Left, workArea.Right - Width);
        if (Top + Height > workArea.Bottom) Top = Math.Max(workArea.Top, workArea.Bottom - Height);
        if (Left < workArea.Left) Left = workArea.Left;
        if (Top < workArea.Top) Top = workArea.Top;
    }

    private void AdjustZoom(int delta)
    {
        var current = _services.Settings.Current.UiScalePercent;
        var newScale = Math.Clamp(current + delta, 80, 200);
        if (newScale != current)
        {
            _services.Settings.Current.UiScalePercent = newScale;
            _services.Settings.Save();
            ApplyUiScale(newScale, _services.Settings.Current.AutoAdjustWindowSizeOnZoom);
            ApplyVisualPreferences();
            SetStatus(LocalizationService.Text($"Zoom da interface ajustado para {newScale}%.", _services.Settings.Current.Language));
        }
    }

    private void ResetZoom()
    {
        _services.Settings.Current.UiScalePercent = 100;
        _services.Settings.Save();
        ApplyUiScale(100, _services.Settings.Current.AutoAdjustWindowSizeOnZoom);
        ApplyVisualPreferences();
        SetStatus(LocalizationService.Text("Zoom da interface restaurado para 100%.", _services.Settings.Current.Language));
    }

    private void ToggleHighContrast()
    {
        var newState = !_services.Settings.Current.HighContrastMode;
        _services.Settings.Current.HighContrastMode = newState;
        _services.Settings.Save();
        ApplyVisualPreferences();
        SetStatus(LocalizationService.Text(newState ? "Modo Alto Contraste ativado." : "Modo Alto Contraste desativado.", _services.Settings.Current.Language));
    }
}
