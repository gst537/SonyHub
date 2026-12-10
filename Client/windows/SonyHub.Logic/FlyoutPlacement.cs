namespace SonyHub.Logic;

/// <summary>Where the tray flyout goes. Windows sizes windows in physical pixels, XAML measures in scale-independent units.</summary>
public static class FlyoutPlacement
{
    public const double Width = 368;
    private const double Margin = 12;

    public static (int Width, int Height) ClientSize(double scale, double contentHeight, int workAreaHeight)
    {
        int margin = (int)Math.Round(Margin * scale);
        return ((int)Math.Round(Width * scale), Math.Min((int)Math.Ceiling(contentHeight * scale), workAreaHeight - 2 * margin));
    }

    public static (int X, int Y) Position(int workX, int workY, int workWidth, int workHeight, int outerWidth, int outerHeight, double scale)
    {
        int margin = (int)Math.Round(Margin * scale);
        return (workX + workWidth - outerWidth - margin, workY + workHeight - outerHeight - margin);
    }
}
