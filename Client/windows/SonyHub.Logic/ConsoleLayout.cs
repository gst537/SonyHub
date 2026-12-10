namespace SonyHub.Logic;

/// <summary>When the main window shows the controls and the equalizer side by side.</summary>
public static class ConsoleLayout
{
    public const double TwoColumnMinWidth = 800;
    public const double LeftColumnWidth = 360;

    public static bool IsTwoColumn(double width) => width >= TwoColumnMinWidth;
}
