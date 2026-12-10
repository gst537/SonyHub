namespace SonyHub.Logic;

/// <summary>
/// The 18 distinct colours of the Midnight Blue theme file. Every other palette supplies a replacement for each slot,
/// and the app swaps them in by RGB value (alpha is kept), so the XAML needs no per-theme copy.
/// Order matters: <see cref="Palette.Slots"/> must list the same slots in the same order.
/// </summary>
public sealed record Palette(
    string Id, string Name, bool IsLight,
    uint AppBg, uint CardTop, uint CardBottom, uint Border, uint Raised, uint Pressed, uint DisabledBg,
    uint BorderHover, uint Track, uint Text, uint TextSecondary, uint TextDisabled,
    uint Accent, uint AccentHover, uint Selected, uint SelectedHover, uint StrokeHover, uint Danger)
{
    public const uint White = 0xFFFFFF; // text on the selected fill and the toggle knob: the same in every palette

    public uint[] Slots => new[]
    {
        AppBg, CardTop, CardBottom, Border, Raised, Pressed, DisabledBg, BorderHover, Track,
        Text, TextSecondary, TextDisabled, Accent, AccentHover, Selected, SelectedHover, StrokeHover, Danger,
    };

    public static readonly Palette Midnight = new("midnight", "Midnight Blue", false,
        0x090D16, 0x111827, 0x0C121E, 0x1E293B, 0x162032, 0x0F172A, 0x0E1525,
        0x334155, 0x070B13, 0xF1F5F9, 0x94A3B8, 0x64748B,
        0x38BDF8, 0x60A5FA, 0x2563EB, 0x3B82F6, 0x475569, 0xE5484D);

    public static readonly Palette Signature = new("signature", "Sony Signature", false,
        0x0D0B08, 0x1A1610, 0x120F0A, 0x2E2619, 0x231D14, 0x17130D, 0x15110C,
        0x4A3D27, 0x0A0806, 0xF7F1E6, 0xB3A58B, 0x7A6D57,
        0xFFA032, 0xFFB456, 0xB45309, 0x9A4507, 0x6B5A3A, 0xE5484D);

    public static readonly Palette Graphite = new("graphite", "Studio Graphite", false,
        0x0E0F11, 0x1A1C20, 0x141518, 0x2A2D33, 0x202328, 0x16181C, 0x121316,
        0x3C4048, 0x0B0C0E, 0xF3F4F6, 0x9CA3AF, 0x6B7280,
        0xE5E7EB, 0xFFFFFF, 0x4B5563, 0x6B7280, 0x4B5563, 0xE5484D);

    public static readonly Palette Light = new("light", "Light", true,
        0xF3F5F9, 0xFFFFFF, 0xF8FAFC, 0xD5DBE5, 0xEEF1F6, 0xDDE3EC, 0xE9EDF3,
        0xB6C0CE, 0xE2E7EF, 0x0F172A, 0x475569, 0x94A3B8,
        0x0369A1, 0x0C4A6E, 0x2563EB, 0x1D4ED8, 0x94A3B8, 0xC62828);

    // Windows 11 neutrals with the stock Windows blue. The system accent is not read: an arbitrary accent (yellow, say)
    // could not be guaranteed readable under white text, and the contrast tests need fixed colours.
    public static readonly Palette FluentDark = new("fluent-dark", "Windows (dark)", false,
        0x202020, 0x2B2B2B, 0x252525, 0x3A3A3A, 0x333333, 0x2A2A2A, 0x272727,
        0x4D4D4D, 0x1A1A1A, 0xFFFFFF, 0xC5C5C5, 0x8A8A8A,
        0x60CDFF, 0x99EBFF, 0x0067C0, 0x1975C5, 0x5A5A5A, 0xFF99A4);

    public static readonly Palette FluentLight = new("fluent-light", "Windows (light)", true,
        0xF3F3F3, 0xFFFFFF, 0xFAFAFA, 0xE0E0E0, 0xF5F5F5, 0xEBEBEB, 0xF0F0F0,
        0xC8C8C8, 0xE6E6E6, 0x1A1A1A, 0x5F5F5F, 0x8A8A8A,
        0x005A9E, 0x003E92, 0x0067C0, 0x005A9E, 0xA0A0A0, 0xC42B1C);

    /// <summary>Used automatically when Windows high contrast is on. A fixed approximation: it does not read the user's own contrast-theme colours.</summary>
    public static readonly Palette HighContrast = new("highcontrast", "High contrast", false,
        0x000000, 0x000000, 0x0A0A0A, 0x666666, 0x1A1A1A, 0x333333, 0x111111,
        0x8C8C8C, 0x000000, 0xFFFFFF, 0xD0D0D0, 0x9A9A9A,
        0xFFFF00, 0xFFFF99, 0x0033CC, 0x0044FF, 0x999999, 0xFF6666);

    /// <summary>What the user can pick; high contrast is automatic, not a choice.</summary>
    public static readonly IReadOnlyList<Palette> Choosable = new[] { Midnight, Signature, Graphite, Light };

    public const string FollowWindows = "system";

    public static Palette Resolve(string? setting, bool windowsIsLight, bool highContrast)
    {
        if (highContrast) return HighContrast;
        var chosen = Choosable.FirstOrDefault(p => string.Equals(p.Id, setting, StringComparison.OrdinalIgnoreCase));
        // "Follow Windows" is also what an empty or unknown setting means.
        return chosen ?? (windowsIsLight ? FluentLight : FluentDark);
    }

    /// <summary>Midnight RGB → this palette's RGB, for every slot. Replacing by value is why Midnight's slots must all differ.</summary>
    public Dictionary<uint, uint> RemapFromMidnight()
    {
        var from = Midnight.Slots;
        var to = Slots;
        var map = new Dictionary<uint, uint>();
        for (int i = 0; i < from.Length; i++) map[from[i]] = to[i];
        return map;
    }

    /// <summary>WCAG 2.x contrast ratio between two RGB colours (1 to 21).</summary>
    public static double Contrast(uint a, uint b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(uint rgb)
    {
        static double Lin(uint c8)
        {
            double c = c8 / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin((rgb >> 16) & 0xFF) + 0.7152 * Lin((rgb >> 8) & 0xFF) + 0.0722 * Lin(rgb & 0xFF);
    }
}
