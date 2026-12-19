using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using Sohbet.Models;

namespace Sohbet.UI;

/// <summary>
/// Schaltet zur Laufzeit zwischen Dunkel- und Hell-Design um und passt die native
/// Windows-11-Titelleiste (Dark Mode + Farbe) an.
/// </summary>
public static class ThemeManager
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;
    private const int DwmwcpRound = 2;

    public static bool IsDark { get; private set; } = true;

    public static event EventHandler? ThemeChanged;

    public static void Apply(AppTheme theme)
    {
        var dark = theme switch
        {
            AppTheme.Light => false,
            AppTheme.System => !IsSystemLightTheme(),
            _ => true
        };

        var app = System.Windows.Application.Current;
        if (app is null)
        {
            return;
        }

        var dictionaries = app.Resources.MergedDictionaries;
        var palette = new ResourceDictionary
        {
            Source = new Uri(dark
                ? "pack://application:,,,/Themes/Colors.Dark.xaml"
                : "pack://application:,,,/Themes/Colors.Light.xaml", UriKind.Absolute)
        };

        if (dictionaries.Count > 0)
        {
            dictionaries[0] = palette;
        }
        else
        {
            dictionaries.Insert(0, palette);
        }

        var changed = IsDark != dark;
        IsDark = dark;

        foreach (Window window in app.Windows)
        {
            ApplyTitleBar(window);
        }

        if (changed)
        {
            ThemeChanged?.Invoke(null, EventArgs.Empty);
        }
    }

    /// <summary>Färbt die native Titelleiste passend zum Fensterhintergrund (Windows 11; unter Windows 10 nur Dark Mode).</summary>
    public static void ApplyTitleBar(Window window)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
            {
                return;
            }

            var darkFlag = IsDark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref darkFlag, sizeof(int));

            var corner = DwmwcpRound;
            DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref corner, sizeof(int));

            if (System.Windows.Application.Current?.TryFindResource("WindowBackgroundColor") is System.Windows.Media.Color bg)
            {
                var caption = ToColorRef(bg);
                DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref caption, sizeof(int));
            }

            var text = ToColorRef(IsDark ? Colors.White : System.Windows.Media.Color.FromRgb(26, 29, 35));
            DwmSetWindowAttribute(hwnd, DwmwaTextColor, ref text, sizeof(int));
        }
        catch
        {
            // Ältere Windows-Versionen unterstützen nicht alle Attribute – rein kosmetisch
        }
    }

    public static bool IsSystemLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 1;
        }
        catch
        {
            return false;
        }
    }

    private static int ToColorRef(System.Windows.Media.Color c) => c.R | (c.G << 8) | (c.B << 16);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
