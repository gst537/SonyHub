using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using SonyHub.Logic;
using Windows.Foundation;
using Windows.UI;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace SonyHub.WinUI.Views;

/// <summary>
/// Renders a smooth Catmull-Rom EQ frequency curve, 0 dB reference grid, and active band nodes using pure WinUI shapes.
/// </summary>
public sealed class EqualizerCurveControl : Grid
{
    private readonly Canvas _canvas = new();
    private int[] _bands = { 6, 6, 6, 6, 6, 6, 6, 6, 6, 6 };
    private bool _tenBand = true;
    private double _lastRenderedWidth = -1;

    public EqualizerCurveControl()
    {
        Height = 96;
        Background = new SolidColorBrush(Color.FromArgb(0x59, 0x00, 0x00, 0x00));
        CornerRadius = new CornerRadius(10);
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
        BorderThickness = new Thickness(1);
        Children.Add(_canvas);
        SizeChanged += (_, _) =>
        {
            if (Math.Abs(ActualWidth - _lastRenderedWidth) > 0.5) Redraw();
        };
    }

    public void UpdateCurve(int[] bands, bool tenBand)
    {
        int[] next = bands.Length > 0 ? bands : new[] { 6, 6, 6, 6, 6, 6, 6, 6, 6, 6 };
        if (_tenBand == tenBand && UiFormatting.AreBandsEqual(_bands, next)) return;
        _bands = (int[])next.Clone();
        _tenBand = tenBand;
        Redraw();
    }

    private void Redraw()
    {
        _canvas.Children.Clear();
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 20 || h < 20 || _bands.Length < 2) return;
        _lastRenderedWidth = w;

        const double padX = 14;
        const double padY = 12;
        double plotW = w - padX * 2;
        double plotH = h - padY * 2;
        double midY = padY + plotH / 2.0;

        // 0 dB center reference hairline
        _canvas.Children.Add(new Line
        {
            X1 = padX,
            X2 = w - padX,
            Y1 = midY,
            Y2 = midY,
            Stroke = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 4, 4 },
        });

        double minVal = _tenBand ? 0.0 : -10.0;
        double maxVal = _tenBand ? 12.0 : 10.0;

        var pts = new Point[_bands.Length];
        for (int i = 0; i < _bands.Length; i++)
        {
            double tX = (double)i / (_bands.Length - 1);
            double normY = Math.Clamp((_bands[i] - minVal) / (maxVal - minVal), 0.0, 1.0);
            pts[i] = new Point(padX + tX * plotW, padY + (1.0 - normY) * plotH);
        }

        // Build Catmull-Rom -> cubic Bezier segments.
        var strokeFigure = new PathFigure { StartPoint = pts[0], IsClosed = false };
        var fillFigure = new PathFigure { StartPoint = new Point(pts[0].X, h - padY), IsClosed = true };
        fillFigure.Segments.Add(new LineSegment { Point = pts[0] });

        for (int i = 0; i < pts.Length - 1; i++)
        {
            Point p0 = i > 0 ? pts[i - 1] : pts[i];
            Point p1 = pts[i];
            Point p2 = pts[i + 1];
            Point p3 = i + 2 < pts.Length ? pts[i + 2] : pts[i + 1];

            var c1 = new Point(
                p1.X + (p2.X - p0.X) / 6.0,
                Math.Clamp(p1.Y + (p2.Y - p0.Y) / 6.0, padY - 4, h - padY + 4));
            var c2 = new Point(
                p2.X - (p3.X - p1.X) / 6.0,
                Math.Clamp(p2.Y - (p3.Y - p1.Y) / 6.0, padY - 4, h - padY + 4));

            strokeFigure.Segments.Add(new BezierSegment { Point1 = c1, Point2 = c2, Point3 = p2 });
            fillFigure.Segments.Add(new BezierSegment { Point1 = c1, Point2 = c2, Point3 = p2 });
        }
        fillFigure.Segments.Add(new LineSegment { Point = new Point(pts[^1].X, h - padY) });

        var fillBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
        };
        fillBrush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0x45, 0x38, 0xBD, 0xF8), Offset = 0.0 });
        fillBrush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0x00, 0x38, 0xBD, 0xF8), Offset = 1.0 });

        var fillGeo = new PathGeometry();
        fillGeo.Figures.Add(fillFigure);
        _canvas.Children.Add(new Path { Data = fillGeo, Fill = fillBrush });

        var strokeGeo = new PathGeometry();
        strokeGeo.Figures.Add(strokeFigure);
        _canvas.Children.Add(new Path
        {
            Data = strokeGeo,
            Stroke = new SolidColorBrush(Color.FromArgb(0xFF, 0x38, 0xBD, 0xF8)),
            StrokeThickness = 2.2,
            StrokeLineJoin = PenLineJoin.Round,
        });

        var dotBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0x38, 0xBD, 0xF8));
        var dotCenter = new SolidColorBrush(Colors.White);
        foreach (var pt in pts)
        {
            var dot = new Ellipse { Width = 6, Height = 6, Fill = dotCenter, Stroke = dotBrush, StrokeThickness = 1.5 };
            Canvas.SetLeft(dot, pt.X - 3);
            Canvas.SetTop(dot, pt.Y - 3);
            _canvas.Children.Add(dot);
        }
    }
}
