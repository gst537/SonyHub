namespace SonyHub.Logic;

public sealed record ColorwayOption(
    string Id,
    string DisplayName,
    uint SwatchRgb,
    string AssetName);

public sealed record SonyHeadphoneSpec(
    string AssetPrefix,
    string DefaultColor,
    IReadOnlyList<string> AvailableColors,
    IReadOnlyList<string> MatchTokens);

public static class HeadphoneColorwayCatalog
{
    private static readonly SonyHeadphoneSpec[] Models =
    {
        new("wf-1000xm6", "black", new[] { "black", "silver" }, new[] { "wf-1000xm6", "wf1000xm6" }),
        new("wf-1000xm5", "black", new[] { "black", "silver", "pink" }, new[] { "wf-1000xm5", "wf1000xm5" }),
        new("wf-1000xm4", "black", new[] { "black", "silver" }, new[] { "wf-1000xm4", "wf1000xm4" }),
        new("wh-1000xm4c", "black", new[] { "black", "silver", "lavender" }, new[] { "wh-1000xm4c", "wh1000xm4c" }),
        new("wh-1000xm6", "blue", new[] { "blue", "black", "silver", "pink", "sandstone", "olive-gray" }, new[] { "wh-1000xm6", "wh1000xm6", "1000xm6", "xm6" }),
        new("wh-1000xm5", "black", new[] { "black", "silver", "blue", "pink" }, new[] { "wh-1000xm5", "wh1000xm5", "1000xm5", "xm5" }),
        new("wh-1000xm4", "black", new[] { "black", "silver", "blue" }, new[] { "wh-1000xm4", "wh1000xm4", "1000xm4", "xm4" }),
        new("wh-1000xm3", "black", new[] { "black", "silver" }, new[] { "wh-1000xm3", "wh1000xm3", "1000xm3", "xm3" }),
        new("wh-1000xm2", "black", new[] { "black", "gold" }, new[] { "wh-1000xm2", "wh1000xm2", "1000xm2", "xm2" }),
        new("wh-ch730n", "black", new[] { "black", "blue", "white", "beige", "pink" }, new[] { "wh-ch730n", "whch730n", "ch730" }),
        new("wh-ch720n", "black", new[] { "black", "blue", "white", "pink" }, new[] { "wh-ch720n", "whch720n", "ch720" }),
        new("wh-ch530", "black", new[] { "black", "cobalt", "white", "coral", "mint", "pink" }, new[] { "wh-ch530", "whch530", "ch530" }),
        new("wh-ch520", "black", new[] { "black", "blue", "white", "cappuccino", "pink", "yellow" }, new[] { "wh-ch520", "whch520", "ch520" }),
        new("wh-ult900n", "black", new[] { "black", "forest-gray", "white" }, new[] { "wh-ult900n", "whult900n", "ult wear", "ultwear" }),
        new("wh-xb910n", "black", new[] { "black", "blue" }, new[] { "wh-xb910n", "whxb910n", "xb910" }),
        new("wh-xb900n", "black", new[] { "black", "blue" }, new[] { "wh-xb900n", "whxb900n", "xb900" }),
        new("mdr-xb950bt", "black", new[] { "black", "gray" }, new[] { "mdr-xb950", "xb950bt", "xb950b1", "xb950" }),
        new("linkbuds-s", "black", new[] { "black", "white", "blue", "ecru" }, new[] { "linkbuds s", "linkbuds-s", "wf-ls900", "wfls900" }),
        new("linkbuds-open", "black", new[] { "black", "white" }, new[] { "linkbuds open", "linkbuds-open", "wf-l910", "wfl910" }),
        new("linkbuds-fit", "black", new[] { "black", "white", "green", "pink" }, new[] { "linkbuds fit", "linkbuds-fit", "wf-ls910", "wfls910" }),
        new("linkbuds-clip", "black", new[] { "black", "greige", "green", "lavender" }, new[] { "linkbuds clip", "linkbuds-clip", "wf-lc900", "wflc900" }),
        new("linkbuds", "white", new[] { "white", "gray" }, new[] { "linkbuds", "wf-l900", "wfl900" }),
        new("wf-c710n", "black", new[] { "black", "blue", "white", "pink" }, new[] { "wf-c710n", "wfc710n", "c710" }),
        new("wf-c700n", "black", new[] { "black", "white", "lavender", "sage-green" }, new[] { "wf-c700n", "wfc700n", "c700" }),
    };

    public static SonyHeadphoneSpec? ResolveModel(string? deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName)) return null;
        string lower = deviceName.ToLowerInvariant().Replace('_', ' ').Trim();
        foreach (var spec in Models)
        {
            foreach (var token in spec.MatchTokens)
            {
                if (lower.Contains(token, StringComparison.Ordinal)) return spec;
            }
        }
        return null;
    }

    public static IReadOnlyList<ColorwayOption> GetColorways(string? deviceName)
    {
        var spec = ResolveModel(deviceName);
        if (spec is null)
        {
            return new[] { new ColorwayOption("black", "Black", 0x212028, "wh-1000xm6-black.png") };
        }

        return spec.AvailableColors
            .Select(c => new ColorwayOption(
                c,
                GetDisplayName(spec.AssetPrefix, c),
                GetSwatchRgb(spec.AssetPrefix, c),
                $"{spec.AssetPrefix}-{c}.png"))
            .ToArray();
    }

    public static string DefaultColorFor(string? deviceName)
        => ResolveModel(deviceName)?.DefaultColor ?? "black";

    public static string ResolveAssetFileName(string? deviceName, string? colorId)
    {
        var spec = ResolveModel(deviceName);
        if (spec is null) return "wh-1000xm6-blue.png";
        string chosen = !string.IsNullOrEmpty(colorId) && spec.AvailableColors.Contains(colorId)
            ? colorId
            : spec.DefaultColor;
        return $"{spec.AssetPrefix}-{chosen}.png";
    }

    private static string GetDisplayName(string prefix, string color) => color switch
    {
        "black" => "Black",
        "silver" => prefix is "wh-1000xm5" or "wh-1000xm4" or "wf-1000xm5" or "wf-1000xm4" ? "Silver" : "Platinum Silver",
        "white" => prefix == "wh-ult900n" ? "Off-White" : "White",
        "blue" => prefix switch
        {
            "wh-1000xm6" or "wh-1000xm5" or "wh-1000xm4" => "Midnight Blue",
            "linkbuds-s" => "Earth Blue",
            "wf-c710n" => "Glass Blue",
            _ => "Blue",
        },
        "cobalt" => "Cobalt",
        "pink" => prefix switch
        {
            "wh-1000xm6" => "Sand Pink",
            "wh-1000xm5" or "wf-1000xm5" => "Smoky Pink",
            _ => "Pink",
        },
        "coral" => "Coral",
        "sandstone" => "Sandstone",
        "olive-gray" => "Olive Gray",
        "forest-gray" => "Forest Gray",
        "gold" => "Champagne Gold",
        "beige" => "Beige",
        "cappuccino" => "Cappuccino",
        "greige" => "Greige",
        "ecru" => "Ecru",
        "yellow" => "Butter Yellow",
        "green" => "Green",
        "sage-green" => "Sage Green",
        "mint" => "Mint",
        "lavender" => "Lavender",
        "gray" => "Gray",
        _ => color,
    };

    private static uint GetSwatchRgb(string prefix, string color) => color switch
    {
        "black" => 0x212028,
        "silver" => 0xD3CCC1,
        "white" => 0xF5F5F7,
        "blue" => prefix switch
        {
            "wh-ch520" => 0x33BBD5,
            "linkbuds-s" => 0x4276AF,
            "wh-xb910n" or "wh-xb900n" or "wh-ch720n" or "wh-ch730n" => 0x344A66,
            _ => 0x404E62,
        },
        "cobalt" => 0x5065AC,
        "pink" => 0xDFC0C8,
        "coral" => 0xD85F67,
        "sandstone" => 0x958A81,
        "olive-gray" => 0x8A967E,
        "forest-gray" => 0x5E716A,
        "gold" => 0xDDB178,
        "beige" => 0xBCA9A0,
        "cappuccino" => 0xDBC6B6,
        "greige" => 0xD2CBC0,
        "ecru" => 0xE0D0B6,
        "yellow" => 0xF5ECA0,
        "green" => 0x8DA099,
        "sage-green" => 0xB6D48A,
        "mint" => 0xABC4C0,
        "lavender" => 0xAEA1BC,
        "gray" => 0x7A7A7D,
        _ => 0x404E62,
    };
}
