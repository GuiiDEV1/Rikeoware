using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;

namespace Rikeoware.Views;

public partial class SplashWindow : Window
{
    private const uint DwmwaWindowCornerPreference = 33;
    private const int DwmwcpRound = 2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, uint attribute, ref int value, uint valueSize);

    public SplashWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            // Straight DWM composition instead of AllowsTransparency keeps the
            // first window hardware-accelerated; Win11 still rounds the corners.
            var handle = new WindowInteropHelper(this).Handle;
            var preference = DwmwcpRound;
            DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref preference, sizeof(int));
        };
        Loaded += (_, _) =>
        {
            Opacity = 0;
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
        };
    }

    public void SetProgress(double value, string status, string detail)
    {
        LoadingStatus.Text = status;
        LoadingDetail.Text = detail;
        var target = Math.Clamp(value, 0, 1);
        var width = Math.Max(0, ActualWidth - 58);
        ProgressFill.BeginAnimation(WidthProperty, new DoubleAnimation(ProgressFill.Width, width * target, TimeSpan.FromMilliseconds(260))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });
    }

    public async Task CloseAnimatedAsync()
    {
        var fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
        };
        var completion = new TaskCompletionSource<bool>();
        fade.Completed += (_, _) => completion.TrySetResult(true);
        BeginAnimation(OpacityProperty, fade);
        await completion.Task;
        Close();
    }
}
