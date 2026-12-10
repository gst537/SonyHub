using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Xunit;

namespace SonyHub.Tests;

/// <summary>Reads the XAML as plain XML (no WinUI needed): every control a screen reader lands on must have a name.</summary>
public class AccessibilityTests
{
    private const string Ui = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    private static XDocument Load(string file, [CallerFilePath] string here = "") =>
        XDocument.Load(Path.Combine(Path.GetDirectoryName(here)!, "..", "SonyHub.WinUI", "Views", file));

    private static string Describe(XElement e) =>
        (string?)e.Attribute("{http://schemas.microsoft.com/winfx/2006/xaml}Name") ?? e.Name.LocalName;

    private static bool HasName(XElement e) =>
        new[] { "AutomationProperties.Name", "Header", "Content", "Text" }.Any(a => !string.IsNullOrWhiteSpace((string?)e.Attribute(a)));

    private static bool IsDecorative(XElement e) => (string?)e.Attribute("AutomationProperties.AccessibilityView") == "Raw";

    [Theory]
    [InlineData("MainWindow.xaml")]
    [InlineData("TrayFlyoutWindow.xaml")]
    public void EveryInputControl_HasAnAccessibleName(string file)
    {
        string[] inputs = { "Button", "Slider", "ComboBox", "TextBox", "ToggleSwitch", "ToggleButton", "CheckBox" };
        var unnamed = Load(file).Descendants()
            .Where(e => e.Name.Namespace == Ui && inputs.Contains(e.Name.LocalName) && !HasName(e) && !IsDecorative(e))
            .Select(Describe).ToList();

        Assert.True(unnamed.Count == 0, $"{file}: no accessible name on: {string.Join(", ", unnamed)}");
    }

    [Theory]
    [InlineData("MainWindow.xaml")]
    [InlineData("TrayFlyoutWindow.xaml")]
    public void EveryImage_IsNamedOrMarkedDecorative(string file)
    {
        var bad = Load(file).Descendants()
            .Where(e => e.Name.Namespace == Ui && e.Name.LocalName == "Image"
                        && string.IsNullOrWhiteSpace((string?)e.Attribute("AutomationProperties.Name")) && !IsDecorative(e))
            .Select(Describe).ToList();

        Assert.True(bad.Count == 0, $"{file}: image neither named nor decorative: {string.Join(", ", bad)}");
    }
}
