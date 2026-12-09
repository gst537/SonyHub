using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using SonyHub.Logic;
using Xunit;

namespace SonyHub.Tests;

/// <summary>Guards the theming scheme: colours are swapped by value at launch, so a stray literal or unknown colour would not follow the theme.</summary>
public class ThemeResourceTests
{
    private static string WinUi([CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "..", "SonyHub.WinUI");

    private static string Read(string rel) => File.ReadAllText(Path.Combine(WinUi(), rel));

    [Theory]
    [InlineData("Views/MainWindow.xaml")]
    [InlineData("Views/TrayFlyoutWindow.xaml")]
    public void ViewsUseThemeBrushes_NotColourLiterals(string file)
    {
        var literals = Regex.Matches(Read(file), "=\"(#[0-9A-Fa-f]{6,8})\"").Select(m => m.Groups[1].Value).ToList();
        Assert.True(literals.Count == 0, $"{file} has hard-coded colours that ignore the theme: {string.Join(", ", literals)}");
    }

    [Fact]
    public void EveryColourInTheThemeFile_IsAMidnightSlotOrWhite()
    {
        var known = Palette.Midnight.Slots.Append(Palette.White).ToHashSet();
        var unknown = new List<string>();
        foreach (Match m in Regex.Matches(Read("Themes/MidnightBlueTheme.xaml"), "(?:Color|Value)=\"#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})\""))
        {
            string hex = m.Groups[1].Value;
            uint rgb = Convert.ToUInt32(hex[^6..], 16); // alpha, if any, is preserved by the remap
            if (!known.Contains(rgb)) unknown.Add("#" + hex);
        }
        Assert.True(unknown.Count == 0, "Colours with no palette slot (they would stay Midnight in every theme): " + string.Join(", ", unknown.Distinct()));
    }

    [Fact]
    public void EveryStaticResourceReference_ExistsInTheThemeFile()
    {
        string theme = Read("Themes/MidnightBlueTheme.xaml");
        var defined = Regex.Matches(theme, "x:Key=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToHashSet();
        var missing = new List<string>();
        foreach (string file in new[] { "Views/MainWindow.xaml", "Views/TrayFlyoutWindow.xaml", "Themes/MidnightBlueTheme.xaml" })
            foreach (Match m in Regex.Matches(Read(file), @"\{StaticResource ([A-Za-z0-9_]+)\}"))
                if (!defined.Contains(m.Groups[1].Value)) missing.Add($"{file}: {m.Groups[1].Value}");
        Assert.True(missing.Count == 0, "Unresolved StaticResource (would crash at startup): " + string.Join("; ", missing));
    }
}
