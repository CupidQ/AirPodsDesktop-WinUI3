using AirPodsDesktop.Studio;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using ChartPath = Microsoft.UI.Xaml.Shapes.Path;

namespace AirPodsDesktop.Views;

// Reuse one geometry per layer. Even highly fragmented readings stay in a few
// WinUI elements. A figure is never continued across a missing channel.
internal static class TrendRenderer
{
    public const double Padding = 10;

    public static double Extent(double width) => Math.Max(1, width - 2 * Padding);

    public static void Draw(Canvas canvas, IReadOnlyList<TrendBucket> points, PlotRange range,
        double low, double high, double width, double height, bool stepped)
    {
        canvas.Children.Clear();
        if (points.Count == 0) return;
        var plot = (Style)Application.Current.Resources["PlotPathStyle"];
        var lines = new PathGeometry { Figures = new PathFigureCollection() };
        var limits = new PathGeometry { Figures = new PathFigureCollection() };
        var grid = new PathGeometry { Figures = new PathFigureCollection() };
        var plotWidth = Extent(width);
        var plotHeight = Extent(height);

        double X(DateTimeOffset t) => Padding + plotWidth * range.Fraction(t);
        double Y(double value) => Padding + (high == low ? plotHeight / 2 :
            plotHeight * (1 - Math.Clamp((value - low) / (high - low), 0, 1)));

        for (int index = 0; index <= 4; index++)
        {
            double y = Padding + index * plotHeight / 4;
            Line(grid, new(Padding, y), new(Padding + plotWidth, y));
        }
        PolyLineSegment? path = null;
        TrendBucket? previous = null;
        foreach (var p in points)
        {
            double x = X(p.At), y = Y(p.Mean);
            if (previous is not { } prior || prior.Segment != p.Segment || path == null)
            {
                path = Start(lines, new(X(p.FirstAt), y));
                path.Points.Add(new Point(Math.Min(Padding + plotWidth + 1, x + 1), y));
            }
            else
            {
                if (stepped) path.Points.Add(new Point(X(p.FirstAt), Y(prior.Mean)));
                path.Points.Add(new Point(X(p.FirstAt), y));
                if (p.FirstAt != p.At) path.Points.Add(new Point(x, y));
            }
            if (p.High != p.Low)
            {
                Line(limits, new(X(p.LowAt), y), new(X(p.LowAt), Y(p.Low)));
                Line(limits, new(X(p.HighAt), y), new(X(p.HighAt), Y(p.High)));
            }
            previous = p;
        }

        void Layer(PathGeometry geometry, double opacity, double stroke)
        {
            if (geometry.Figures.Count == 0) return;
            canvas.Children.Add(new ChartPath
            {
                Data = geometry, IsHitTestVisible = false, Style = plot,
                StrokeThickness = stroke, StrokeLineJoin = PenLineJoin.Round, Opacity = opacity
            });
        }
        Layer(grid, .14, 1);
        Layer(limits, .55, 1.6);
        Layer(lines, 1, 2);
    }

    private static void Line(PathGeometry geometry, Point a, Point b) => Start(geometry, a).Points.Add(b);

    private static PolyLineSegment Start(PathGeometry geometry, Point first)
    {
        var path = new PolyLineSegment { Points = new PointCollection() };
        var figure = new PathFigure { StartPoint = first, Segments = new PathSegmentCollection(), IsClosed = false };
        figure.Segments.Add(path);
        geometry.Figures.Add(figure);
        return path;
    }
}
