using System.IO;
using SonyHub.Logic;
using Xunit;

namespace SonyHub.Tests;

public class UiCraftTests
{
    private static string FindWinUiDir()
    {
        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8; i++)
        {
            string candidate = Path.Combine(dir, "SonyHub.WinUI");
            if (Directory.Exists(candidate)) return candidate;
            string? parent = Path.GetDirectoryName(dir);
            if (parent is null) break;
            dir = parent;
        }
        throw new DirectoryNotFoundException("Could not locate SonyHub.WinUI directory from " + AppContext.BaseDirectory);
    }

    [Fact]
    public void MidnightBlueTheme_OverridesWinUiFocusAndHoverBrushes()
    {
        string themePath = Path.Combine(FindWinUiDir(), "Themes", "MidnightBlueTheme.xaml");
        string xaml = File.ReadAllText(themePath);

        string[] requiredKeys =
        {
            "FocusVisualPrimaryBrush",
            "FocusVisualSecondaryBrush",
            "ButtonBackgroundPointerOver",
            "ButtonBorderBrushPointerOver",
            "ButtonBackgroundPressed",
            "ComboBoxBackground",
            "ComboBoxBorderBrush",
            "TextControlBackground",
            "TextControlBorderBrush",
            "ExpanderHeaderBackground",
            "ExpanderContentBackground",
        };

        foreach (string key in requiredKeys)
        {
            Assert.Contains($"x:Key=\"{key}\"", xaml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void XamlViews_UseSentenceCaseAndNoEmoji()
    {
        string winUiDir = FindWinUiDir();
        string mainXaml = File.ReadAllText(Path.Combine(winUiDir, "Views", "MainWindow.xaml"));
        string flyoutXaml = File.ReadAllText(Path.Combine(winUiDir, "Views", "TrayFlyoutWindow.xaml"));
        string mainCs = File.ReadAllText(Path.Combine(winUiDir, "Views", "MainWindow.xaml.cs"));

        string[] forbidden =
        {
            "NOISE CONTROL",
            "LISTENING MODE",
            "EQUALIZER",
            "MULTIPOINT &amp; DEVICES",
            "GLOBAL HOTKEYS",
            "PAIRED DEVICES",
            "AMBIENT SOUND CONTROL",
            "SONY HUB",
        };

        foreach (string term in forbidden)
        {
            Assert.DoesNotContain(term, mainXaml, StringComparison.Ordinal);
            Assert.DoesNotContain(term, flyoutXaml, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("⚡", mainCs, StringComparison.Ordinal);
        Assert.DoesNotContain("⚡", mainXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void UiFormatting_FormatsBatteryWithoutEmoji()
    {
        Assert.Equal("Battery 84% · Charging", UiFormatting.FormatSingleBattery(84, charging: true));
        Assert.Equal("Battery 84%", UiFormatting.FormatSingleBattery(84, charging: false));
        Assert.Equal("Battery --", UiFormatting.FormatSingleBattery(-1, charging: false));
    }

    [Fact]
    public void UiFormatting_DetectsIdenticalEqBands()
    {
        int[] a = { 6, 6, 8, 6, 6, 6, 7, 6, 6, 6 };
        int[] b = { 6, 6, 8, 6, 6, 6, 7, 6, 6, 6 };
        int[] c = { 6, 6, 9, 6, 6, 6, 7, 6, 6, 6 };

        Assert.True(UiFormatting.AreBandsEqual(a, b));
        Assert.False(UiFormatting.AreBandsEqual(a, c));
        Assert.False(UiFormatting.AreBandsEqual(a, new[] { 6, 6 }));
    }
}
