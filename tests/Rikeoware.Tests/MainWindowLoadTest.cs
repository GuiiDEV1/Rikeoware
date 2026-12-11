using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class MainWindowLoadTest
{
    [Fact]
    public void MainWindowInitializesWithoutExceptionsOnStaThread()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = Application.Current ?? new Application();
                var colorsUri = new Uri("pack://application:,,,/Rikeoware;component/Resources/Colors.xaml", UriKind.Absolute);
                var spacingUri = new Uri("pack://application:,,,/Rikeoware;component/Resources/Spacing.xaml", UriKind.Absolute);
                var typographyUri = new Uri("pack://application:,,,/Rikeoware;component/Resources/Typography.xaml", UriKind.Absolute);
                var stylesUri = new Uri("pack://application:,,,/Rikeoware;component/Resources/Styles.xaml", UriKind.Absolute);
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = colorsUri });
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = spacingUri });
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = typographyUri });
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = stylesUri });

                var services = new AppServices();
                ThemeService.Apply(services.Settings.Current);
                var window = new MainWindow(services);
                Assert.NotNull(window);
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(15000);

        if (error != null)
        {
            throw new Exception($"MainWindow failed to load: {error.GetType().FullName}: {error.Message}\n{error.StackTrace}", error);
        }
    }

    [Fact]
    public void DashboardViewInitializesWithoutExceptionsOnStaThread()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = Application.Current ?? new Application();
                var colorsUri = new Uri("pack://application:,,,/Rikeoware;component/Resources/Colors.xaml", UriKind.Absolute);
                var spacingUri = new Uri("pack://application:,,,/Rikeoware;component/Resources/Spacing.xaml", UriKind.Absolute);
                var typographyUri = new Uri("pack://application:,,,/Rikeoware;component/Resources/Typography.xaml", UriKind.Absolute);
                var stylesUri = new Uri("pack://application:,,,/Rikeoware;component/Resources/Styles.xaml", UriKind.Absolute);
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = colorsUri });
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = spacingUri });
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = typographyUri });
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = stylesUri });

                var services = new AppServices();
                ThemeService.Apply(services.Settings.Current);
                var dashboard = new Rikeoware.Views.DashboardView(services, _ => { });
                Assert.NotNull(dashboard);
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(15000);

        if (error != null)
        {
            throw new Exception($"DashboardView failed to load: {error.GetType().FullName}: {error.Message}\n{error.StackTrace}", error);
        }
    }
}
