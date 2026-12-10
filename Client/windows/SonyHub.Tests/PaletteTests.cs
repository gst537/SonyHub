using SonyHub.Logic;
using Xunit;

namespace SonyHub.Tests;

public class PaletteTests
{
    public static IEnumerable<object[]> All => new[] { Palette.Midnight, Palette.Signature, Palette.Graphite, Palette.Light, Palette.FluentDark, Palette.FluentLight, Palette.HighContrast }
        .Select(p => new object[] { p });

    [Fact]
    public void MidnightSlotsAreAllDistinct_SoReplacingByValueIsUnambiguous() =>
        Assert.Equal(Palette.Midnight.Slots.Length, Palette.Midnight.Slots.Distinct().Count());

    [Fact]
    public void Midnight_RemapsToItself()
    {
        foreach (var kv in Palette.Midnight.RemapFromMidnight()) Assert.Equal(kv.Key, kv.Value);
    }

    [Theory, MemberData(nameof(All))]
    public void BodyText_IsReadableOnEverySurfaceItSitsOn(Palette p)
    {
        double need = p.Id == "highcontrast" ? 7 : 4.5;
        foreach (uint surface in new[] { p.AppBg, p.CardTop, p.CardBottom, p.Raised, p.Pressed })
            Assert.True(Palette.Contrast(p.Text, surface) >= need, $"{p.Name}: text on #{surface:X6} = {Palette.Contrast(p.Text, surface):F2}");
    }

    [Theory, MemberData(nameof(All))]
    public void SecondaryText_AndAccentText_AreReadable(Palette p)
    {
        foreach (uint surface in new[] { p.AppBg, p.CardBottom, p.Track })
        {
            Assert.True(Palette.Contrast(p.TextSecondary, surface) >= 4.5, $"{p.Name}: secondary on #{surface:X6} = {Palette.Contrast(p.TextSecondary, surface):F2}");
            Assert.True(Palette.Contrast(p.Accent, surface) >= 4.5, $"{p.Name}: accent on #{surface:X6} = {Palette.Contrast(p.Accent, surface):F2}");
        }
    }

    [Theory, MemberData(nameof(All))]
    public void SliderThumb_IsVisibleAgainstTheCardAndTheTrack_WhenHovered(Palette p)
    {
        Assert.True(Palette.Contrast(p.AccentHover, p.CardTop) >= 3, $"{p.Id}: hovered thumb vs card");
        Assert.True(Palette.Contrast(p.AccentHover, p.Track) >= 3, $"{p.Id}: hovered thumb vs track");
    }

    [Theory, MemberData(nameof(All))]
    public void WhiteOnTheSelectedFill_IsReadable(Palette p)
    {
        Assert.True(Palette.Contrast(Palette.White, p.Selected) >= 4.5, $"{p.Name}: selected = {Palette.Contrast(Palette.White, p.Selected):F2}");
        // SelectedHover is only the toggle-switch fill under a knob (no text), so the non-text bar of 3:1 applies.
        Assert.True(Palette.Contrast(Palette.White, p.SelectedHover) >= 3, $"{p.Name}: selected hover = {Palette.Contrast(Palette.White, p.SelectedHover):F2}");
    }

    [Theory, MemberData(nameof(All))]
    public void BordersAndDanger_AreVisibleAgainstTheBackground(Palette p)
    {
        Assert.True(Palette.Contrast(p.Danger, p.AppBg) >= 3, $"{p.Name}: danger {Palette.Contrast(p.Danger, p.AppBg):F2}");
        if (p.Id == "highcontrast") Assert.True(Palette.Contrast(p.Border, p.AppBg) >= 3, "high contrast borders");
    }

    [Theory, MemberData(nameof(All))]
    public void IsLight_MatchesTheBackground(Palette p) =>
        Assert.Equal(Palette.Contrast(p.AppBg, 0xFFFFFF) < Palette.Contrast(p.AppBg, 0x000000), p.IsLight);

    [Theory]
    [InlineData("light", false, false, "light")]
    [InlineData("SIGNATURE", true, false, "signature")]
    [InlineData("system", true, false, "fluent-light")]
    [InlineData("system", false, false, "fluent-dark")]
    [InlineData("midnight", true, true, "highcontrast")]   // high contrast beats the user's choice
    [InlineData("nonsense", false, false, "fluent-dark")]
    [InlineData(null, true, false, "fluent-light")]
    public void Resolve_PicksTheRightPalette(string? setting, bool windowsLight, bool highContrast, string expectedId) =>
        Assert.Equal(expectedId, Palette.Resolve(setting, windowsLight, highContrast).Id);
}
