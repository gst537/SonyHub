using SonyHub.Logic;
using Xunit;

namespace SonyHub.Tests;

/// <summary>Window sizes and positions are physical pixels; the XAML content is measured in scale-independent units.</summary>
public class FlyoutPlacementTests
{
    [Theory]
    [InlineData(1.0, 368, 450)]
    [InlineData(1.5, 552, 675)] // a typical laptop: both dimensions must grow, not just the text
    [InlineData(2.0, 736, 900)]
    public void ClientSize_ScalesWithTheDisplay(double scale, int width, int height) =>
        Assert.Equal((width, height), FlyoutPlacement.ClientSize(scale, contentHeight: 450, workAreaHeight: 2000));

    [Fact]
    public void ClientSize_NeverExceedsTheWorkArea() =>
        Assert.Equal((552, 664), FlyoutPlacement.ClientSize(1.5, contentHeight: 900, workAreaHeight: 700));

    // Anchored by the window's real outer size, so a frame never pushes the footer under the taskbar.
    [Fact]
    public void Position_KeepsAMarginFromTheBottomRightCorner() =>
        Assert.Equal((1920 - 372 - 12, 1040 - 454 - 12), FlyoutPlacement.Position(0, 0, 1920, 1040, outerWidth: 372, outerHeight: 454, scale: 1.0));

    [Fact]
    public void Position_RespectsAWorkAreaThatDoesNotStartAtZero() =>
        Assert.Equal((1920 + 1280 - 552 - 18, 40 + 984 - 681 - 18), FlyoutPlacement.Position(1920, 40, 1280, 984, 552, 681, 1.5));
}
