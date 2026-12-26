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
        Loaded += (_, _) => { UpdateView(); _timer.Start(); };
        Unloaded += (_, _) => _timer.Stop();
        _timer.Tick += (_, _) => UpdateView();
    }

    private void UpdateView()
    {
        var history = App.History;
        var worn = history.Worn;
        WornTime.Text = $"{(int)worn.TotalHours} 小时 {worn.Minutes:D2} 分 {worn.Seconds:D2} 秒";
        if (_revision == history.Revision) return;
        _revision = history.Revision;
        var text = string.Join(Environment.NewLine, history.Events);
        Activity.Text = text.Length == 0 ? "暂无记录，打开充电盒后再看看。" : text;
    }
}
