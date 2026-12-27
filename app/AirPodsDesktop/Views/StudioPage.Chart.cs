using AirPodsDesktop.Studio;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class StudioPage
{
    private Reading[] _chartRows = [];

    private void DrawChart(Reading[] rows)
    {
        if (rows.Length < 2 || !App.History.Recording)
        {
            _chartRows = [];
            PlotLayer.Children.Clear();
            Chart.Visibility = Visibility.Collapsed;
            return;
        }
        var time = Stay.IsChecked == true && _chartRows.Length != 0 ?
            _chartRows[Math.Clamp((int)CursorPoint.Value, 0, _chartRows.Length - 1)].At : (DateTimeOffset?)null;
        _chartRows = rows;
        CursorPoint.Maximum = rows.Length - 1;
        CursorPoint.Value = time.HasValue ? PlotRange.Nearest(rows, time.Value) : rows.Length - 1;
        ShowPoint();
        Chart.Visibility = Visibility.Visible;
        var width = Math.Max(1, Graph.ActualWidth > 0 ? Graph.ActualWidth : Heading.ActualWidth);
        var metric = SelectedMetric;
        Extremes.Visibility = TrendSeries.Discrete(metric) ? Visibility.Collapsed : Visibility.Visible;
        var points = TrendSeries.Build(rows, metric, Catalog.WindowSeconds, (int)(width / 3));
        if (points.Length == 0)
        {
            PlotLayer.Children.Clear();
            Extremes.Visibility = Visibility.Collapsed;
            Legend.Text = "该通道没有有效数据，请选择其他指标。";
            return;
        }

        bool stepped = TrendSeries.Discrete(metric);
        int low = stepped ? 0 : points.Min(p => p.Low);
        int high = stepped ? 3 : points.Max(p => p.High);
        TrendRenderer.Draw(PlotLayer, points, GraphRange, low, high, width, Graph.Height, stepped);
        Legend.Text = metric switch
        {
            MetricKind.Gap => $"左右差距 {low}–{high} 个百分点",
            MetricKind.WearSide => "佩戴状态由低至高为未佩戴、左耳、右耳、双耳",
            MetricKind.ChargeSide => "充电状态由低至高为未充、左耳、右耳、双耳",
            MetricKind.LowerBattery => $"双耳较低电量 {low}–{high}%",
            MetricKind.Left => $"左耳电量 {low}–{high}%",
            MetricKind.Right => $"右耳电量 {low}–{high}%",
            MetricKind.Case => $"充电盒电量 {low}–{high}%",
            _ => $"信号 {low} 至 {high} dBm"
        };
        var available = points.Sum(p => p.Count);
        var gaps = points[^1].Segment - 1;
        Legend.Text += $"  ·  {available}/{rows.Length} 点有效" + (gaps > 0 ? $"  ·  {gaps} 处中断" : "");
    }

    private PlotRange GraphRange => new(_chartRows[0].At, _chartRows[^1].At);

    private MetricKind SelectedMetric => PlotType.SelectedIndex switch
    {
        1 => MetricKind.Signal, 2 => MetricKind.LowerBattery, 3 => MetricKind.WearSide,
        4 => MetricKind.ChargeSide, 5 => MetricKind.Gap,
        6 => MetricKind.Left, 7 => MetricKind.Right, 8 => MetricKind.Case,
        _ => (Library.SelectedItem as Tool)?.Group switch
        {
            "续航分析" => MetricKind.LowerBattery,
            "佩戴节奏" => MetricKind.WearSide,
            "充电检查" => MetricKind.ChargeSide,
            _ => MetricKind.Signal
        }
    };

    private void Cursor_Changed(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs args) => ShowPoint();
    private void ShowPoint()
    {
        if (_chartRows.Length == 0) return;
        var row = _chartRows[Math.Clamp((int)CursorPoint.Value, 0, _chartRows.Length - 1)];
        Crosshair.Margin = new Thickness(TrendRenderer.Padding + TrendRenderer.Extent(Graph.ActualWidth) * GraphRange.Fraction(row.At), 0, 0, 0);
        PointLabel.Text = $"{row.At:HH:mm:ss}  ·  {row.Signal} dBm  ·  {row.Side}  ·  {row.ChargeLabel}\n左 {row.Device.Left.Display}    右 {row.Device.Right.Display}    盒 {row.Device.Case.Display}";
        if (TrendSeries.Value(row, SelectedMetric) == null) PointLabel.Text += "  ·  该通道未报告";
    }

    private void Graph_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        if (_chartRows.Length == 0) return;
        var position = (e.GetPosition(Graph).X - TrendRenderer.Padding) / TrendRenderer.Extent(Graph.ActualWidth);
        CursorPoint.Value = PlotRange.Nearest(_chartRows, GraphRange.At(position));
    }

    private void PlotType_Changed(object sender, SelectionChangedEventArgs args)
    {
        if (IsLoaded && _chartRows.Length > 1) DrawChart(_chartRows);
    }

    private void CopyPoint_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
            data.SetText(PointLabel.Text);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
            Hint.Text = "已复制当前采样";
        }
        catch { Hint.Text = "无法访问剪贴板"; }
    }

    private void Extreme_Click(object sender, RoutedEventArgs e)
    {
        var index = TrendSeries.Extreme(_chartRows, SelectedMetric, sender is Button { Tag: "High" });
        if (index >= 0) CursorPoint.Value = index;
    }

    private void Weak_Click(object sender, RoutedEventArgs e)
    {
        if (_chartRows.Length > 0) CursorPoint.Value = Array.IndexOf(_chartRows, _chartRows.MinBy(x => x.Signal));
    }

    private void Edge_Click(object sender, RoutedEventArgs e)
    {
        bool back = sender is Button { Tag: "Back" };
        int next = TrendSeries.FindChange(_chartRows, (int)CursorPoint.Value, back ? -1 : 1);
        if (next < 0)
        {
            Hint.Text = back ? "没有更早的有效切换。" : "没有更晚的有效切换。";
            return;
        }
        CursorPoint.Value = next;
    }

    private void NextGap_Click(object sender, RoutedEventArgs e)
    {
        int next = TrendSeries.NextGap(_chartRows, SelectedMetric, (int)CursorPoint.Value);
        if (next < 0) next = TrendSeries.NextGap(_chartRows, SelectedMetric, 0);
        if (next < 0) { Hint.Text = "未发现中断或读数缺失。"; return; }
        CursorPoint.Value = next;
        var previous = _chartRows[next - 1];
        var row = _chartRows[next];
        Hint.Text = Readings.Adjacent(previous, row) ? "该通道从此处开始缺失。" :
            $"此处采样中断，前后间隔 {(row.At - previous.At).TotalSeconds:0.#} 秒。";
    }
}
