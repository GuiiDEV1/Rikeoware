using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed record AccentPalette(
    string Name,
    string DisplayName,
    Color Accent,
    Color NavigationSelected,
    Color GlassSelected
);

public sealed class ThemeService
{
    private const uint DwmwaSystemBackdropType = 38;
    private const uint DwmwaMicaEffect = 1029;
    private const int BackdropMica = 2;
    private const int BackdropAcrylic = 3;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, uint attribute, ref int value, uint valueSize);

    private readonly SettingsService? _settings;
    private readonly LogService? _log;

    public static IReadOnlyDictionary<string, AccentPalette> AvailablePalettes { get; } = new Dictionary<string, AccentPalette>(StringComparer.OrdinalIgnoreCase)
    {
        ["Violet"] = new(
            "Violet",
            "Roxo Neon (Padrao)",
            (Color)ColorConverter.ConvertFromString("#FF8B73F6"),
            (Color)ColorConverter.ConvertFromString("#FF302C40"),
            (Color)ColorConverter.ConvertFromString("#4A8B73F6")
        ),
        ["Indigo"] = new(
            "Indigo",
            "Indigo Classico",
            (Color)ColorConverter.ConvertFromString("#FF8B73F6"),
            (Color)ColorConverter.ConvertFromString("#FF302C40"),
            (Color)ColorConverter.ConvertFromString("#4A8B73F6")
        ),
        ["Emerald"] = new(
            "Emerald",
            "Verde Esmeralda (FPS)",
            (Color)ColorConverter.ConvertFromString("#FF10B981"),
            (Color)ColorConverter.ConvertFromString("#FF1A382E"),
            (Color)ColorConverter.ConvertFromString("#4A10B981")
        ),
        ["Green"] = new(
            "Green",
            "Verde Competitivo",
            (Color)ColorConverter.ConvertFromString("#FF10B981"),
            (Color)ColorConverter.ConvertFromString("#FF1A382E"),
            (Color)ColorConverter.ConvertFromString("#4A10B981")
        ),
        ["Cyan"] = new(
            "Cyan",
            "Azul Ciano (Cyberpunk)",
            (Color)ColorConverter.ConvertFromString("#FF38BDF8"),
            (Color)ColorConverter.ConvertFromString("#FF1E334D"),
            (Color)ColorConverter.ConvertFromString("#4A38BDF8")
        ),
        ["Blue"] = new(
            "Blue",
            "Azul Classico",
            (Color)ColorConverter.ConvertFromString("#FF38BDF8"),
            (Color)ColorConverter.ConvertFromString("#FF1E334D"),
            (Color)ColorConverter.ConvertFromString("#4A38BDF8")
        ),
        ["Crimson"] = new(
            "Crimson",
            "Laranja Carmim (Sunset)",
            (Color)ColorConverter.ConvertFromString("#FFF97316"),
            (Color)ColorConverter.ConvertFromString("#FF3D271D"),
            (Color)ColorConverter.ConvertFromString("#4AF97316")
        ),
        ["Rose"] = new(
            "Rose",
            "Rosa Vibrante",
            (Color)ColorConverter.ConvertFromString("#FFF43F5E"),
            (Color)ColorConverter.ConvertFromString("#FF381D28"),
            (Color)ColorConverter.ConvertFromString("#4AF43F5E")
        ),
        ["Purple"] = new(
            "Purple",
            "Purpura Profundo",
            (Color)ColorConverter.ConvertFromString("#FFA855F7"),
            (Color)ColorConverter.ConvertFromString("#FF2F1C45"),
            (Color)ColorConverter.ConvertFromString("#4AA855F7")
        )
    };

    public event Action<string>? ThemeChanged;

    public ThemeService(SettingsService settings, LogService log)
    {
        _settings = settings;
        _log = log;
    }

    public void InitializeTheme()
    {
        if (_settings != null)
        {
            Apply(_settings.Current);
        }
    }

    public bool ApplyAccentTheme(string themeName, bool save = true)
    {
        if (!AvailablePalettes.TryGetValue(themeName, out var palette)) return false;

        try
        {
            ApplyPalette(palette);

            if (save && _settings != null)
            {
                _settings.Current.Accent = palette.Name;
                _settings.Save();
            }

            ThemeChanged?.Invoke(palette.Name);
            _log?.Info($"Tema visual atualizado para '{palette.DisplayName}'.");
            return true;
        }
        catch (Exception ex)
        {
            _log?.Warning($"Falha ao aplicar tema visual: {ex.Message}");
            return false;
        }
    }

    public static void Apply(AppSettings settings, ResourceDictionary? target = null)
    {
        if (settings == null) return;

        Action applyAction = () =>
        {
            var dict = target ?? Application.Current?.Resources;
            if (dict == null) return;

            // 0. Superfícies moderadas para wallpaper e vidro
            var wallpaperActive = settings.BackgroundMode is not ("None" or "" or null);
            var glassSurfaceHex = wallpaperActive ? "B020242D" : "CC20242D";
            var glassMenuSurfaceHex = wallpaperActive ? "8820242D" : "A020242D";
            var surfaceHex = wallpaperActive ? "A51E2024" : "FF1E2024";
            var surfaceRaisedHex = wallpaperActive ? "A8282B30" : "FF282B30";

            dict["GlassSurfaceBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + glassSurfaceHex));
            dict["GlassMenuSurfaceBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + glassMenuSurfaceHex));
            dict["SurfaceBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + surfaceHex));
            dict["SurfaceRaisedBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + surfaceRaisedHex));

            // 1. Alto Contraste
            if (settings.HighContrastMode)
            {
                dict["AppBackgroundBrush"] = new SolidColorBrush(Color.FromArgb(0xFF, 0, 0, 0));
                dict["SurfaceBrush"] = new SolidColorBrush(Color.FromArgb(0xFF, 0, 0, 0));
                dict["SurfaceRaisedBrush"] = new SolidColorBrush(Color.FromArgb(0xFF, 0, 0, 0));
                dict["BorderBrush"] = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
                dict["BorderSubtleBrush"] = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
                dict["TextPrimaryBrush"] = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
                dict["TextSecondaryBrush"] = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
            }

            // 2. Cores de Acento e Filtros de Daltonismo
            Color accentColor;
            if (!string.IsNullOrWhiteSpace(settings.ColorFilterMode) && !settings.ColorFilterMode.Equals("None", StringComparison.OrdinalIgnoreCase))
            {
                accentColor = settings.ColorFilterMode.ToLowerInvariant() switch
                {
                    "protanopia" => Color.FromArgb(0xFF, 0x3A, 0x86, 0xFF),
                    "deuteranopia" => Color.FromArgb(0xFF, 0x43, 0x61, 0xEE),
                    "tritanopia" => Color.FromArgb(0xFF, 0x06, 0xD6, 0xA0),
                    _ => (Color)ColorConverter.ConvertFromString("#FF8B73F6")
                };
            }
            else if (!string.IsNullOrWhiteSpace(settings.CustomAccentColor) && ColorConverter.ConvertFromString(settings.CustomAccentColor) is Color customAccent)
            {
                accentColor = customAccent;
            }
            else
            {
                var key = !string.IsNullOrWhiteSpace(settings.Accent) ? settings.Accent : "Indigo";

                if (!AvailablePalettes.TryGetValue(key, out var palette))
                {
                    palette = AvailablePalettes["Violet"];
                }
                accentColor = palette.Accent;
                dict["NavigationSelectedColor"] = palette.NavigationSelected;
                dict["NavigationSelectedBrush"] = new SolidColorBrush(palette.NavigationSelected);
                dict["GlassSelectedColor"] = palette.GlassSelected;
                dict["GlassSelectedBrush"] = new SolidColorBrush(palette.GlassSelected);
            }

            dict["AccentColor"] = accentColor;
            dict["AccentBrush"] = new SolidColorBrush(accentColor);

            // 3. Textos Customizados
            if (!string.IsNullOrWhiteSpace(settings.CustomTextPrimaryColor) && ColorConverter.ConvertFromString(settings.CustomTextPrimaryColor) is Color customPrimary)
            {
                dict["TextPrimaryColor"] = customPrimary;
                dict["TextPrimaryBrush"] = new SolidColorBrush(customPrimary);
            }

            if (!string.IsNullOrWhiteSpace(settings.CustomTextSecondaryColor) && ColorConverter.ConvertFromString(settings.CustomTextSecondaryColor) is Color customSecondary)
            {
                dict["TextSecondaryColor"] = customSecondary;
                dict["TextSecondaryBrush"] = new SolidColorBrush(customSecondary);
            }

            // 4. Escala de Fonte
            if (settings.TextScalePercent > 0)
            {
                var scale = settings.TextScalePercent / 100.0;
                dict["DefaultFontSize"] = 12.0 * scale;
                dict["PageTitleFontSize"] = Math.Round(21.0 * scale, 1);
                dict["PageSubtitleFontSize"] = Math.Round(13.0 * scale, 1);
            }

            // 5. Tooltips Acessíveis
            dict["ToolTipInitialShowDelay"] = settings.AccessibleTooltips ? 250 : 500;
            dict["ToolTipShowDuration"] = settings.AccessibleTooltips ? 20000 : 5000;

            // 6. Indicador de Foco Aprimorado
            var focusThickness = settings.EnhancedFocusIndicator ? 2.0 : 1.0;
            dict["FocusVisualThickness"] = new Thickness(focusThickness);
            dict["FocusVisualBrush"] = new SolidColorBrush(accentColor);
        };

        if (target != null || Application.Current == null)
        {
            applyAction();
        }
        else
        {
            Application.Current.Dispatcher.Invoke(applyAction);
        }
    }

    private static void ApplyPalette(AccentPalette palette)
    {
        if (Application.Current == null) return;

        Application.Current.Dispatcher.Invoke(() =>
        {
            Application.Current.Resources["AccentColor"] = palette.Accent;
            Application.Current.Resources["AccentBrush"] = new SolidColorBrush(palette.Accent);
            Application.Current.Resources["NavigationSelectedColor"] = palette.NavigationSelected;
            Application.Current.Resources["NavigationSelectedBrush"] = new SolidColorBrush(palette.NavigationSelected);
            Application.Current.Resources["GlassSelectedColor"] = palette.GlassSelected;
            Application.Current.Resources["GlassSelectedBrush"] = new SolidColorBrush(palette.GlassSelected);
        });
    }

    public bool ApplyMicaBackdrop(Window window)
    {
        if (window == null) return false;
        if (_settings != null && !_settings.Current.MicaBackdropEnabled) return false;

        try
        {
            var os = Environment.OSVersion.Version;
            if (os.Major < 10 || (os.Major == 10 && os.Build < 22000))
            {
                return false;
            }

            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return false;

            if (os.Build >= 22621)
            {
                int backdropType = BackdropMica;
                var res = DwmSetWindowAttribute(handle, DwmwaSystemBackdropType, ref backdropType, sizeof(int));
                if (res == 0)
                {
                    _log?.Info("Efeito Mica ativado nativamente via DWM.");
                    return true;
                }
            }
            else if (os.Build >= 22000)
            {
                int micaTrue = 1;
                var res = DwmSetWindowAttribute(handle, DwmwaMicaEffect, ref micaTrue, sizeof(int));
                if (res == 0)
                {
                    _log?.Info("Efeito Mica ativado (Win11 21H2).");
                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            _log?.Debug($"Nao foi possivel ativar backdrop Mica: {ex.Message}");
        }

        return false;
    }
}
