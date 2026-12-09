using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace SonyHub.Tests;

/// <summary>The look stays crisp only if every size comes from one scale: type 12/14/16/20, spacing on a 4px grid, radii 4/8 (999 for circles).</summary>
public class UiScaleTests
{
    private static readonly double[] TypeScale = { 12, 14, 16, 20 };
    private static readonly double[] Radii = { 0, 4, 8, 999 };

    private static string WinUi([CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "..", "SonyHub.WinUI");

    public static IEnumerable<object[]> Files() => new[]
    {
        "Views/MainWindow.xaml", "Views/TrayFlyoutWindow.xaml", "Themes/MidnightBlueTheme.xaml",
        "Views/MainWindow.xaml.cs", "Views/TrayFlyoutWindow.xaml.cs", "Views/EqualizerCurveControl.cs",
    }.Select(f => new object[] { f });

    /// <summary>Every (property, numbers) pair written in the file, from XAML attributes, XAML Setters and C# initialisers.</summary>
    private static IEnumerable<(string Prop, double[] Values)> Sizes(string file)
    {
        string text = File.ReadAllText(Path.Combine(WinUi(), file));
        const string props = "FontSize|Spacing|ColumnSpacing|RowSpacing|Padding|Margin|CornerRadius";
        var found = new List<(string, string)>();
        foreach (Match m in Regex.Matches(text, $"\\b({props})=\"([^\"{{]+)\"")) found.Add((m.Groups[1].Value, m.Groups[2].Value));
        foreach (Match m in Regex.Matches(text, $"Property=\"({props})\" Value=\"([^\"{{]+)\"")) found.Add((m.Groups[1].Value, m.Groups[2].Value));
        foreach (Match m in Regex.Matches(text, $"\\b({props}) = (-?[0-9.]+)\\b")) found.Add((m.Groups[1].Value, m.Groups[2].Value));
        foreach (Match m in Regex.Matches(text, @"CornerRadius\(([0-9.]+)\)")) found.Add(("CornerRadius", m.Groups[1].Value));
        foreach (var (p, v) in found)
            yield return (p, v.Split(',').Select(s => double.Parse(s.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray());
    }

    [Theory, MemberData(nameof(Files))]
    public void FontSizes_AreOnTheTypeScale(string file)
    {
        var bad = Sizes(file).Where(s => s.Prop == "FontSize" && !TypeScale.Contains(s.Values[0])).Select(s => s.Values[0]).ToList();
        Assert.True(bad.Count == 0, $"{file}: font sizes off the 12/14/16/20 scale: {string.Join(", ", bad.Distinct())}");
    }

    [Theory, MemberData(nameof(Files))]
    public void Spacing_IsOnTheFourPixelGrid(string file)
    {
        var bad = Sizes(file).Where(s => s.Prop is "Spacing" or "ColumnSpacing" or "RowSpacing" or "Padding" or "Margin")
            .SelectMany(s => s.Values).Where(v => Math.Abs(v) % 4 != 0).ToList();
        Assert.True(bad.Count == 0, $"{file}: spacing off the 4px grid: {string.Join(", ", bad.Distinct())}");
    }

    [Theory, MemberData(nameof(Files))]
    public void CornerRadii_AreFromTheSet(string file)
    {
        var bad = Sizes(file).Where(s => s.Prop == "CornerRadius").SelectMany(s => s.Values).Where(v => !Radii.Contains(v)).ToList();
        Assert.True(bad.Count == 0, $"{file}: corner radii outside 4/8/999: {string.Join(", ", bad.Distinct())}");
    }
}
