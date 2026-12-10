using System.Runtime.CompilerServices;
using System.Xml.Linq;
using SonyHub.Logic;
using Xunit;

namespace SonyHub.Tests;

public class LayoutTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static XDocument MainWindow([CallerFilePath] string here = "") =>
        XDocument.Load(Path.Combine(Path.GetDirectoryName(here)!, "..", "SonyHub.WinUI", "Views", "MainWindow.xaml"));

    private static XElement Named(XDocument d, string name) =>
        d.Descendants().Single(e => (string?)e.Attribute(X + "Name") == name);

    // 800 is the product decision: the 10-band EQ needs about 380px beside a 360px column.
    [Theory]
    [InlineData(799, false)]
    [InlineData(800, true)]
    [InlineData(1920, true)]
    [InlineData(360, false)]
    public void TwoColumns_OnlyWhenThereIsRoomForTheEqualizerBesideTheControls(double width, bool expected) =>
        Assert.Equal(expected, ConsoleLayout.IsTwoColumn(width));

    [Fact]
    public void MultipointCard_SitsInTheLeftColumn_SoTheColumnsBalance()
    {
        var doc = MainWindow();
        Assert.Contains(Named(doc, "MultipointCard"), Named(doc, "LeftColumn").Descendants());
    }

    [Fact]
    public void HotkeyApply_HasItsOwnRow_AndTheTwoBoxesAreEquallyWide()
    {
        var doc = MainWindow();
        var anc = Named(doc, "HotkeyAncBox");
        var voice = Named(doc, "HotkeyVoiceBox");
        var apply = doc.Descendants().Single(e => (string?)e.Attribute("Click") == "OnApplyHotkeysClick");

        Assert.Same(anc.Parent, apply.Parent);
        int Row(XElement e) => int.Parse((string?)e.Attribute("Grid.Row") ?? "0");
        Assert.NotEqual(Row(anc), Row(apply));
        Assert.Equal(Row(anc), Row(voice));

        var widths = anc.Parent!.Elements().First(e => e.Name.LocalName == "Grid.ColumnDefinitions")
            .Elements().Select(c => (string?)c.Attribute("Width")).ToList();
        Assert.Equal(new[] { "*", "*" }, widths);
    }
}
