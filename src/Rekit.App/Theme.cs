using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Rekit.App;

/// <summary>Light and dark colours. Follows Windows, also when it changes while Rekit is open (a restore does that).</summary>
internal static partial class Theme
{
    public static bool Dark { get; private set; }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    //                                   key         light      dark
    private static readonly (string, string, string)[] Colors =
    [
        ("Page", "#FFFFFF", "#16191C"),
        ("Card", "#F3F2EF", "#22272C"),
        ("Line", "#DAD7D0", "#363D44"),
        ("Ink", "#1D2126", "#F1F2F2"),
        ("Dim", "#5B646C", "#A7B0B7"),
        ("Field", "#FFFFFF", "#1B1F23"),
        ("FieldLine", "#8B9298", "#69737B"),
        ("Hover", "#E9E6E0", "#2C3238"),
        ("Pick", "#FFE3D1", "#4A3022"),
        ("Warn", "#FFF4D6", "#3D3420"),
        ("Bad", "#FDE7E3", "#452723"),
        ("BadInk", "#B3261E", "#FF8A78"),
        ("GoodInk", "#1C7A48", "#6FDC9A"),
        ("WarnInk", "#8A5200", "#FFC266"),
        ("Hot", "#FF6A13", "#FF6A13"),
        ("HotHover", "#FF8238", "#FF8238"),
        ("HotInk", "#1D2126", "#1D2126"),
        ("Band", "#1D2126", "#1D2126"),
        ("BandCard", "#2C3238", "#2C3238"),
        ("BandLine", "#69737B", "#69737B"),
        ("BandInk", "#FFFFFF", "#FFFFFF"),
        ("BandDim", "#B6BEC4", "#B6BEC4"),
        ("BandWarn", "#FFB27A", "#FFB27A"),
    ];

    public static void Start(Application app)
    {
        Apply(app.Resources);
        SystemEvents.UserPreferenceChanged += (_, _) => app.Dispatcher.BeginInvoke(() =>
        {
            Apply(app.Resources);
            foreach (Window w in app.Windows) TitleBar(w);
        });
    }

    private static bool WindowsIsDark()
    {
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0; }
        catch (Exception) { return false; }
    }

    public static void Apply(ResourceDictionary r, bool? dark = null)
    {
        Dark = dark ?? WindowsIsDark();
        var contrast = SystemParameters.HighContrast;
        foreach (var (key, light, night) in Colors)
        {
            var c = contrast ? Contrast(key) : (Color)ColorConverter.ConvertFromString(Dark ? night : light);
            var b = new SolidColorBrush(c);
            b.Freeze();
            r[key] = b;
        }
    }

    private static Color Contrast(string key) => key switch
    {
        "Page" or "Card" or "Field" or "Warn" or "Bad" or "Band" or "BandCard" => SystemColors.WindowColor,
        "Pick" or "Hot" or "HotHover" or "Hover" => SystemColors.HighlightColor,
        "HotInk" => SystemColors.HighlightTextColor,
        _ => SystemColors.WindowTextColor,
    };

    /// <summary>Dark title bar to match. Older Windows ignores it.</summary>
    public static void TitleBar(Window w)
    {
        var h = new WindowInteropHelper(w).Handle;
        var on = Dark ? 1 : 0;
        if (h != IntPtr.Zero) _ = DwmSetWindowAttribute(h, 20, ref on, sizeof(int));
    }

    /// <summary>Colours, font and a size that fits the screen, for every Rekit window.</summary>
    public static void Dress(Window w)
    {
        w.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "Page");
        w.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "Ink");
        w.FontFamily = new FontFamily("Segoe UI");
        w.FontSize = 13;
        w.UseLayoutRounding = true;
        var area = SystemParameters.WorkArea;
        if (!double.IsNaN(w.Width)) w.Width = Math.Min(w.Width, area.Width);
        if (!double.IsNaN(w.Height)) w.Height = Math.Min(w.Height, area.Height);
        w.SourceInitialized += (_, _) => TitleBar(w);
    }
}
