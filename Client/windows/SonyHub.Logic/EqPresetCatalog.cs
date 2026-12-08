namespace SonyHub.Logic;

public static class EqPresetCatalog
{
    public const int ManualPresetByte = 0xA0;

    public static readonly string[] TenBandLabels =
    {
        "31", "63", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"
    };

    public static readonly string[] FiveBandLabels =
    {
        "400", "1k", "2.5k", "6.3k", "16k"
    };

    public static readonly (int PresetByte, string Label)[] HardwarePresets =
    {
        (0x00, "Off"),
        (0x10, "Bright"),
        (0x11, "Excited"),
        (0x12, "Mellow"),
        (0x13, "Relaxed"),
        (0x14, "Vocal"),
        (0x15, "Treble Boost"),
        (0x16, "Bass Boost"),
        (0x17, "Speech"),
        (0xA0, "Manual"),
    };

    public static readonly string[] VptPresets =
    {
        "Off", "Outdoor Festival", "Arena", "Concert Hall", "Club"
    };

    public static readonly string[] AutoPowerOffOptions =
    {
        "Off", "5 minutes", "30 minutes", "1 hour", "3 hours", "When taken off"
    };

    public static readonly EqProfile[] DefaultTenBandProfiles =
    {
        new("Flat", new[] { 6, 6, 6, 6, 6, 6, 6, 6, 6, 6 }, true, 0),
        new("Cinema", new[] { 10, 9, 8, 6, 6, 7, 8, 8, 7, 7 }, true, 4),
        new("BGM Focus", new[] { 6, 6, 7, 7, 6, 6, 5, 5, 4, 3 }, true, 0),
        new("Concert Hall", new[] { 7, 7, 8, 6, 6, 6, 7, 8, 9, 8 }, true, 3),
        new("Voice & Speech", new[] { 3, 4, 5, 6, 8, 9, 9, 8, 6, 5 }, true, -2),
        new("Bass Boost", new[] { 10, 9, 8, 7, 6, 6, 6, 7, 7, 7 }, true, 6),
        new("Excited", new[] { 9, 8, 7, 6, 5, 5, 6, 8, 9, 10 }, true, 4),
        new("Vocal", new[] { 4, 5, 5, 6, 8, 9, 8, 7, 6, 5 }, true, -1),
        new("Treble", new[] { 5, 5, 6, 6, 6, 7, 8, 9, 10, 10 }, true, -2),
        new("Warm", new[] { 8, 8, 7, 6, 6, 6, 5, 5, 4, 4 }, true, 2),
    };

    /// <summary>
    /// For 10-band WH-1000XM6 hardware, Clear Bass layers onto the 31Hz (0.6x) and 63Hz (0.4x) bands, clamped to [0, 12].
    /// </summary>
    public static int[] ComputeEffectiveTenBandValues(IReadOnlyList<int> bands, int clearBass)
    {
        int[] result = bands.Count == 10
            ? bands.ToArray()
            : Enumerable.Repeat(6, 10).ToArray();

        int subBassOffset = (int)Math.Round(clearBass * 0.6, MidpointRounding.AwayFromZero);
        int midBassOffset = (int)Math.Round(clearBass * 0.4, MidpointRounding.AwayFromZero);
        result[0] = Math.Clamp(result[0] + subBassOffset, 0, 12);
        result[1] = Math.Clamp(result[1] + midBassOffset, 0, 12);
        return result;
    }

    public static List<EqProfile> MergeProfiles(IReadOnlyList<EqProfile>? saved)
    {
        var merged = saved is not null ? new List<EqProfile>(saved) : new List<EqProfile>();
        foreach (var def in DefaultTenBandProfiles)
        {
            if (!merged.Any(p => string.Equals(p.Name, def.Name, StringComparison.OrdinalIgnoreCase)))
            {
                merged.Add(def);
            }
        }
        return merged;
    }
}
