using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using SonyHub.Logic;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace SonyHub.WinUI.Services;

/// <summary>Picks the palette at launch and recolours the Midnight Blue resources in place (no per-theme XAML).</summary>
internal static class ThemeService
{
    public static Palette Current { get; private set; } = Palette.Midnight;

    public static Palette Choose(AppSettingsData settings)
    {
        bool windowsLight = new UISettings().GetColorValue(UIColorType.Background).R > 128;
        bool highContrast = new AccessibilitySettings().HighContrast;
        return Palette.Resolve(settings.Theme, windowsLight, highContrast);
    }

    /// <summary>Call after the app's resources are loaded and before any window exists.</summary>
    public static void Apply(Application app, Palette palette)
    {
        Current = palette;
        if (palette.Id == Palette.Midnight.Id) return;

        var map = palette.RemapFromMidnight();
        // Brushes appear in both the top level and the "Dark" theme dictionary; each object is recoloured once so a
        // value is never remapped twice.
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);

        void Recolour(ResourceDictionary d)
        {
            foreach (var kv in d)
            {
                if (kv.Value is SolidColorBrush b && seen.Add(b)) b.Color = Map(b.Color);
                else if (kv.Value is LinearGradientBrush g && seen.Add(g))
                    foreach (var stop in g.GradientStops) stop.Color = Map(stop.Color);
                else if (kv.Value is RadialGradientBrush r && seen.Add(r))
                    foreach (var stop in r.GradientStops) stop.Color = Map(stop.Color);
            }
            foreach (var t in d.ThemeDictionaries.Values)
                if (t is ResourceDictionary rd) Recolour(rd);
        }

        Color Map(Color c)
        {
            uint rgb = (uint)(c.R << 16 | c.G << 8 | c.B);
            return map.TryGetValue(rgb, out uint n) ? ToColor(n, c.A) : c;
        }

        Recolour(app.Resources);
        // Only our own theme file: the WinUI control resources are large and must stay untouched.
        foreach (var m in app.Resources.MergedDictionaries)
            if (m.Source?.OriginalString.Contains("MidnightBlueTheme", StringComparison.Ordinal) == true) Recolour(m);
    }

    public static Color ToColor(uint rgb, byte alpha = 0xFF) => Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    public static SolidColorBrush Brush(string key) => (SolidColorBrush)Application.Current.Resources[key];

    /// <summary>A copy of a theme brush at partial opacity (for hairlines and fills that must not change the shared brush).</summary>
    public static SolidColorBrush Tint(string key, double opacity) => new(Brush(key).Color) { Opacity = opacity };

    public static ElementTheme ElementTheme => Current.IsLight ? Microsoft.UI.Xaml.ElementTheme.Light : Microsoft.UI.Xaml.ElementTheme.Dark;
}
