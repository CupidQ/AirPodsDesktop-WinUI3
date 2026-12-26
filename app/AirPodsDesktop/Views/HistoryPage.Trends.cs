using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using AirPodsDesktop.Studio;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace AirPodsDesktop.Views;

public sealed partial class HistoryPage
{

    private Reading[] _rows = [];
    private TrendBucket[] _points = [];
    private TrendBucket? _anchor;
    private int WindowSeconds => TrendRange.SelectedIndex switch { 0 => 60, 2 => 1800, 3 => 7200, _ => 300 };
    private (int Low, int High, string Unit) Domain => Metric.SelectedIndex switch
    {
        3 => (0, 100, " 个百分点"),
        5 => (-110, 0, " dBm"),
        6 => (0, 2, " 只"),
        7 => (0, 2, " 只"),
        _ => (0, 100, "%")
    };

    private long _lastTrendRefresh;
    private void ReadTrend(bool opening = false)
    {
        if (!IsLoaded || !Studio.Catalog.Enabled("trend")) return;
        if (!TrendCard.IsExpanded && !opening) { _rows = []; _points = []; TrendPlot.Children.Clear(); return; }
        _lastTrendRefresh = Environment.TickCount64;
        _rows = App.History.Samples.ToArray();
        PlotTrend();
        MotionFx.Arrive(TrendPlot, y: 6);
    }

    private void TrendRefresh_Click(object sender, RoutedEventArgs e) => ReadTrend();
    private void TrendChoice_Changed(object sender, SelectionChangedEventArgs e) { if (IsLoaded) { PlotTrend(); MotionFx.Fade(TrendPlot); } }
    private void TrendPlot_SizeChanged(object sender, SizeChangedEventArgs e) { if (IsLoaded) PlotTrend(); }

    private void PlotTrend()
    {
        _anchor = null;
        Comparison.Text = "";
        double width = Math.Max(1, TrendPlot.ActualWidth - 20);
        TrendPlot.Children.Clear();
        _points = TrendSeries.Build(_rows, (MetricKind)Math.Max(0, Metric.SelectedIndex), WindowSeconds, (int)(width / 3));
        TrendInfo.Text = _points.Length == 0 ? "等待可用采样" :
            $"{_points[0].FirstAt:HH:mm:ss} — {_points[^1].At:HH:mm:ss}  ·  {_points.Sum(p => p.Count)} 个采样";
        TrendCursor.IsEnabled = _points.Length > 1;
        TrendCursor.Maximum = Math.Max(1, _points.Length - 1);
        TrendCursor.Value = Math.Max(0, _points.Length - 1);
        Inspect();
        if (_points.Length == 0) return;
        var (low, high, unit) = Domain;
        if (ScaleTrend.IsChecked == true)
        {
            int min = _points.Min(p => p.Low), max = _points.Max(p => p.High);
            low = Math.Max(low, min - 1);
            high = Math.Max(low + 1, Math.Min(high, max + 1));
        }
        TrendInfo.Text += $"  ·  最低 {_points.Min(p => p.Low)}{unit}  ·  最高 {_points.Max(p => p.High)}{unit}";
        TrendInfo.Text += $"  ·  纵轴 {low} 至 {high}{unit}";
        var end = _rows[^1].At;
        var start = end.AddSeconds(-WindowSeconds);
        var brush = (Brush)Application.Current.Resources["BrandBrush"];
        for (int index = 0; index <= 4; index++)
        {
            var y = 10 + index * 30;
            TrendPlot.Children.Add(new Line { X1 = 8, X2 = width + 12, Y1 = y, Y2 = y,
                Stroke = brush, Opacity = .16, StrokeThickness = 1 });
        }
        foreach (var group in _points.GroupBy(b => b.Segment))
        {
            var line = new Polyline { Stroke = brush, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
            foreach (var p in group)
            {
                double x = 10 + width * ((p.At - start) / (end - start));
                double y = 130 - Math.Clamp((p.Mean - low) / (high - low), 0, 1) * 120;
                if (p.High > p.Low)
                {
                    var y1 = 130 - Math.Clamp((p.High - low) / (double)(high - low), 0, 1) * 120;
                    var y2 = 130 - Math.Clamp((p.Low - low) / (double)(high - low), 0, 1) * 120;
                    TrendPlot.Children.Add(new Line { X1 = x, X2 = x, Y1 = y1, Y2 = y2, Stroke = brush, Opacity = .45, StrokeThickness = 2 });
                }
                line.Points.Add(new Point(x, y));
            }
            if (line.Points.Count == 1)
            {
                var point = line.Points[0];
                line.Points.Add(new Point(point.X + 2, point.Y));
            }
            TrendPlot.Children.Add(line);
        }
    }
    private void ScaleTrend_Click(object sender, RoutedEventArgs e) => PlotTrend();

    private void Cursor_Changed(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs args)
    {
        if (IsLoaded) Inspect();
    }

    private readonly Line _needle = new() { Y1 = 6, Y2 = 134, StrokeThickness = 1.5, Opacity = .65 };
    private void Inspect()
    {
        if (_points.Length == 0) { Readout.Text = ""; return; }
        var p = _points[Math.Clamp((int)TrendCursor.Value, 0, _points.Length - 1)];
        _needle.Stroke = (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"];
        var end = _rows[^1].At;
        var x = 10 + Math.Max(1, TrendPlot.ActualWidth - 20) * (1 - (end - p.At).TotalSeconds / WindowSeconds);
        _needle.X1 = _needle.X2 = x;
        if (!TrendPlot.Children.Contains(_needle)) TrendPlot.Children.Add(_needle);
        Readout.Text = $"{p.At:HH:mm:ss}   ·   平均 {p.Mean:0.#}{Domain.Unit}  ·  {p.Count} 点  ·  最低 {p.Low}{Domain.Unit}（{p.LowAt:HH:mm:ss}）  ·  最高 {p.High}{Domain.Unit}（{p.HighAt:HH:mm:ss}）";
        if (_anchor is TrendBucket reference) Comparison.Text = p.Segment != reference.Segment ? "无法跨中断区间比较" :
            $"相对 {reference.At:HH:mm:ss} 的均值变化 {p.Mean - reference.Mean:+0.#;-0.#;0}{Domain.Unit}  ·  间隔 {Math.Abs((p.At-reference.At).TotalSeconds):0} 秒";
    }

    private void TrendPlot_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        if (_points.Length == 0) return;
        var offset = (e.GetPosition(TrendPlot).X - 10) / Math.Max(1, TrendPlot.ActualWidth - 20);
        var at = _rows[^1].At.AddSeconds((Math.Clamp(offset, 0, 1) - 1) * WindowSeconds);
        TrendCursor.Value = Enumerable.Range(0, _points.Length).MinBy(i => (_points[i].At - at).Duration());
        MotionFx.Fade(Readout);
    }

    private void Minimum_Click(object sender, RoutedEventArgs e)
    {
        if (_points.Length != 0) TrendCursor.Value = Enumerable.Range(0, _points.Length).MinBy(i => _points[i].Low);
    }
    private void Maximum_Click(object sender, RoutedEventArgs e)
    {
        if (_points.Length != 0) TrendCursor.Value = Enumerable.Range(0, _points.Length).MaxBy(i => _points[i].High);
    }

    private void ComparePoint_Click(object sender, RoutedEventArgs e)
    {
        if (_points.Length == 0) return;
        _anchor = _points[(int)TrendCursor.Value];
        Inspect();
    }
}
