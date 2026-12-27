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

    private SampleBuffer.PlotSnapshot? _plot;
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
    private void ClearPlot()
    {
        _plot = null;
        _points = [];
        _anchor = null;
        Readout.Text = TrendInfo.Text = Comparison.Text = "";
        TrendPlot.Children.Clear();
    }

    private void ReadTrend(bool opening = false, bool automatic = false)
    {
        if (!IsLoaded || !Studio.Catalog.Enabled("trend")) return;
        if (!TrendCard.IsExpanded && !opening) { ClearPlot(); return; }
        _lastTrendRefresh = Environment.TickCount64;
        _plot ??= new(App.History.Samples);
        if (!_plot.Refresh() && automatic) return;
        PlotTrend();
        MotionFx.Arrive(TrendPlot, y: 6);
    }

    private void TrendRefresh_Click(object sender, RoutedEventArgs e) => ReadTrend();
    private void TrendChoice_Changed(object sender, SelectionChangedEventArgs e) { if (IsLoaded) { PlotTrend(); MotionFx.Fade(TrendPlot); } }
    private void TrendPlot_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsLoaded && e.NewSize.Width != e.PreviousSize.Width) PlotTrend(preserve: true);
    }

    private void PlotTrend(bool preserve = false)
    {
        DateTimeOffset? selected = preserve && _points.Length > 0 ? SelectedPoint.At : null;
        var anchor = preserve ? _anchor : null;
        _anchor = null;
        Comparison.Text = "";
        double width = Math.Max(1, TrendPlot.ActualWidth - 20);
        TrendPlot.Children.Clear();
        _points = TrendSeries.Build(_plot == null ? [] : _plot.Rows, (MetricKind)Math.Max(0, Metric.SelectedIndex), WindowSeconds, (int)(width / 3));
        TrendInfo.Text = _points.Length == 0 ? "等待可用采样" :
            $"{_points[0].FirstAt:HH:mm:ss} — {_points[^1].At:HH:mm:ss}  ·  {_points.Sum(p => p.Count)} 个采样";
        TrendCursor.IsEnabled = _points.Length > 1;
        if (_points.Length > 0 && _points[^1].Segment > 1)
            TrendInfo.Text += $"  ·  {_points[^1].Segment - 1} 处中断";
        TrendCursor.Maximum = Math.Max(1, _points.Length - 1);
        if (anchor.HasValue && _points.Length > 0)
            _anchor = _points[Closest(anchor.Value.At)];
        TrendCursor.Value = selected.HasValue && _points.Length > 0
            ? Closest(selected.Value) : Math.Max(0, _points.Length - 1);
        if (_points.Length == 0) { Inspect(); return; }
        var (low, high, unit) = Domain;
        if (ScaleTrend.IsChecked == true)
        {
            int min = _points.Min(p => p.Low), max = _points.Max(p => p.High);
            low = Math.Max(low, min - 1);
            high = Math.Max(low + 1, Math.Min(high, max + 1));
        }
        TrendInfo.Text += $"  ·  最低 {_points.Min(p => p.Low)}{unit}  ·  最高 {_points.Max(p => p.High)}{unit}";
        TrendInfo.Text += $"  ·  纵轴 {low} 至 {high}{unit}";
        TrendRenderer.Draw(TrendPlot, _points, Range, low, high, TrendPlot.ActualWidth, TrendPlot.Height,
            TrendSeries.Discrete((MetricKind)Metric.SelectedIndex));
        Inspect();
    }

    private TrendBucket SelectedPoint => _points[Math.Clamp((int)TrendCursor.Value, 0, _points.Length - 1)];
    private int Closest(DateTimeOffset at) => Enumerable.Range(0, _points.Length).MinBy(i =>
        at >= _points[i].FirstAt && at <= _points[i].At ? TimeSpan.Zero : (_points[i].At - at).Duration());

    private PlotRange Range
    {
        get
        {
            var end = _plot!.Rows[^1].At;
            return new(end.AddSeconds(-WindowSeconds), end);
        }
    }

    private void ScaleTrend_Click(object sender, RoutedEventArgs e) => PlotTrend(preserve: true);

    private void Cursor_Changed(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs args)
    {
        if (IsLoaded) Inspect();
    }

    private readonly Line _needle = new() { Y1 = 6, Y2 = 134, StrokeThickness = 1.5, Opacity = .65 };
    private void Inspect()
    {
        CompareSelection.IsEnabled = _points.Length > 1;
        CompareSelection.Content = _anchor.HasValue ? "取消比较" : "设为比较基准";
        if (_points.Length == 0) { Readout.Text = ""; return; }
        var p = SelectedPoint;
        _needle.Style ??= (Style)Application.Current.Resources["PlotCursorStyle"];
        var x = TrendRenderer.Padding + TrendRenderer.Extent(TrendPlot.ActualWidth) * Range.Fraction(p.At);
        _needle.X1 = _needle.X2 = x;
        if (!TrendPlot.Children.Contains(_needle)) TrendPlot.Children.Add(_needle);
        Readout.Text = $"{p.At:HH:mm:ss}   ·   平均 {p.Mean:0.#}{Domain.Unit}  ·  {p.Count} 点  ·  最低 {p.Low}{Domain.Unit}（{p.LowAt:HH:mm:ss}）  ·  最高 {p.High}{Domain.Unit}（{p.HighAt:HH:mm:ss}）";
        if (TrendSeries.Discrete((MetricKind)Metric.SelectedIndex))
        {
            Readout.Text = $"{p.FirstAt:HH:mm:ss} – {p.At:HH:mm:ss}  ·  {p.Mean:0} 只  ·  {p.Count} 点";
        }
        else if (p.Count == 1)
            Readout.Text = $"{p.At:HH:mm:ss}  ·  {p.Mean:0.#}{Domain.Unit}";
        if (_anchor is TrendBucket reference) Comparison.Text = p.Segment != reference.Segment ? "无法跨中断区间比较" :
            $"相对 {reference.At:HH:mm:ss} 的变化 {p.Mean - reference.Mean:+0.#;-0.#;0}{Domain.Unit}  ·  间隔 {Math.Abs((p.At-reference.At).TotalSeconds):0} 秒";
    }

    private void TrendPlot_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        if (_points.Length == 0) return;
        var offset = (e.GetPosition(TrendPlot).X - 10) / Math.Max(1, TrendPlot.ActualWidth - 20);
        var at = Range.At(offset);
        TrendCursor.Value = Closest(at);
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
        _anchor = _anchor == null ? SelectedPoint : null;
        if (_anchor.HasValue) TrendFollow.IsOn = false;
        Comparison.Text = "";
        Inspect();
    }

    internal void OpenBatteryTrend(MetricKind kind)
    {
        if (!Catalog.Enabled("trend") || kind is not (MetricKind.Left or MetricKind.Right or MetricKind.Case)) return;
        Metric.SelectedIndex = (int)kind;
        TrendCard.IsExpanded = true;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (!IsLoaded) return;
            ReadTrend();
            TrendCard.StartBringIntoView();
            Metric.Focus(FocusState.Keyboard);
        });
    }
}
