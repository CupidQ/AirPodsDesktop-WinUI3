using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class HistoryPage : Page
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _revision = -1;

    public HistoryPage()
    {
        InitializeComponent();
        TrendCard.Visibility = Studio.Catalog.Enabled("trend") ? Visibility.Visible : Visibility.Collapsed;
        TrendCard.Expanding += (_, _) => ReadTrend(true);
        TrendCard.Collapsed += (_, _) => ClearPlot();
        Loaded += (_, _) => { Record.IsOn = App.History.Recording; UpdateView(); _timer.Start(); };
        Unloaded += (_, _) =>
        {
            _timer.Stop();
            ClearPlot();
        };
        _timer.Tick += (_, _) => UpdateView();
    }

    private void UpdateView()
    {
        var history = App.History;
        if (TrendCard.IsExpanded && TrendFollow.IsOn && Environment.TickCount64 - _lastTrendRefresh >= 10000)
            ReadTrend();
        var worn = history.Worn;
        WornTime.Text = $"{(int)worn.TotalHours} 小时 {worn.Minutes:D2} 分 {worn.Seconds:D2} 秒";
        var share = worn.Ticks == 0 ? 0 : 100.0 * history.Dual.Ticks / worn.Ticks;
        DualShare.Value = share;
        WearSplit.Text = $"双耳 {history.Dual.TotalMinutes:0.#} 分钟  ·  单耳 {(worn - history.Dual).TotalMinutes:0.#} 分钟";
        DrawSignal(history.Signal);
        if (Frozen.IsOn) return;
        if (_revision == history.Revision) return;
        _revision = history.Revision;
        var category = (Filter.SelectedItem as ComboBoxItem)?.Content as string;
        var text = string.Join(Environment.NewLine, history.Events.Where(e => Filter.SelectedIndex <= 0 || e.Category == category));
        Activity.Text = text.Length == 0 ? "暂无记录，打开充电盒后再看看。" : text;
    }

    private void DrawSignal(IReadOnlyCollection<short> signal)
    {
        SignalCaption.Text = signal.Count == 0 ? "等待信号采样" : $"{(App.History.Current == null ? "已断开，最后记录" : "每秒采样")} · {signal.Count} 点 · 最弱 {signal.Min()} / 平均 {signal.Average(v => (double)v):0} / 最强 {signal.Max()} dBm";
        var points = new Microsoft.UI.Xaml.Media.PointCollection();
        var width = Math.Max(0, Plot.ActualWidth - 16);
        var index = 0;
        foreach (var sample in signal)
            points.Add(new Windows.Foundation.Point(8 + width * index++ / Math.Max(1, signal.Count - 1),
                8 + 66 * Math.Clamp((-sample - 30) / 70.0, 0, 1)));
        Trace.Points = points;
    }

    private void Filter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        Frozen.IsOn = false;
        _revision = -1;
        UpdateView();
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
            data.SetText(Activity.Text);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
            CopyResult.Text = "已复制当前筛选的记录";
        }
        catch { CopyResult.Text = "无法访问剪贴板"; }
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        App.History.Clear();
        ClearPlot();
        ReadTrend();
        Frozen.IsOn = false;
        CopyResult.Text = "";
        ClearButton.Flyout.Hide();
        UpdateView();
    }

    private void Record_Toggled(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || Record.IsOn == App.History.Recording) return;
        App.History.SetRecording(Record.IsOn);
        if (Record.IsOn && App.Core.IsScannerRunning) App.History.Observe(App.Core.GetState(), DateTimeOffset.Now);
        UpdateView();
    }
}
