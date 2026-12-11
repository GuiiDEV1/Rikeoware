using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class UpdateWindow : Window
{
    private const uint DwmwaUseImmersiveDarkMode = 20;
    private const uint DwmwaBorderColor = 34;
    private const uint DwmwaCaptionColor = 35;
    private const uint DwmwaTextColor = 36;
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, uint attribute, ref int value, uint valueSize);

    private readonly UpdateInfo _update;
    private readonly UpdateService _service;
    public string? DownloadedPath { get; private set; }
    public bool ReleasePageOpened { get; private set; }

    public UpdateWindow(UpdateInfo update, UpdateService service)
    {
        _update = update;
        _service = service;
        InitializeComponent();
        SourceInitialized += (_, _) => ApplyNativeChrome();
        if (Application.Current?.Resources["AccentBrush"] is System.Windows.Media.Brush accentBrush) DownloadButton.Background = accentBrush;
        if (Application.Current?.Resources["AccentForegroundBrush"] is System.Windows.Media.Brush accentForeground) DownloadButton.Foreground = accentForeground;
        TitleText.Text = string.IsNullOrWhiteSpace(update.Title) ? "Uma nova versão está pronta" : update.Title;
        VersionText.Text = $"Versão atual {_service.CurrentVersion}  ·  disponível {_update.Version}";
        NotesBox.Text = string.IsNullOrWhiteSpace(update.Notes) ? "Confira os detalhes completos desta versão no GitHub." : update.Notes.Trim();
        DownloadButton.Content = "Abrir página oficial";
        DownloadStatus.Text = "O download será feito pela página oficial.";
        DownloadProgress.Visibility = Visibility.Collapsed;
        ProgressPercent.Visibility = Visibility.Collapsed;
    }

    private void Download_Click(object sender, RoutedEventArgs e)
    {
        OpenReleasePage();
        DialogResult = false;
    }

    private void OpenRelease_Click(object sender, RoutedEventArgs e) { OpenReleasePage(); DialogResult = false; }
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
    private void OpenReleasePage()
    {
        ReleasePageOpened = true;
        UpdateService.OpenReleasePage(_update.ReleaseUrl);
    }

    private void ApplyNativeChrome()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var dark = 1;
            var black = unchecked((int)0x00141416);
            var text = unchecked((int)0x00F2F3F5);
            DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
            DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref black, sizeof(int));
            DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref black, sizeof(int));
            DwmSetWindowAttribute(hwnd, DwmwaTextColor, ref text, sizeof(int));
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }
}
