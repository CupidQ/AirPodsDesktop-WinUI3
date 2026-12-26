using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class DevicePage
{

    private DispatcherTimer? _sourceTimer;

    private void Discover_Click(object sender, RoutedEventArgs e)
    {
        if (App.Core.Picking) { EndSearch(); return; }
        if (!App.Core.IsScannerRunning) return;
        App.Core.SelectSource(true);
        Discover.Content = "结束查找";
        ChoiceArea.Visibility = Visibility.Visible;
        MotionFx.Arrive(ChoiceArea, y: 6);
        if (_sourceTimer == null)
        {
            _sourceTimer = new() { Interval = TimeSpan.FromSeconds(1) };
            _sourceTimer.Tick += (_, _) => RefreshSources();
        }
        _sourceTimer.Start();
        RefreshSources();
    }

    private void EndSearch()
    {
        _sourceTimer?.Stop();
        App.Core.SelectSource(false);
        SourceRows.Children.Clear();
        ChoiceArea.Visibility = Visibility.Collapsed;
        Discover.Content = "查找附近的耳机";
    }

    private void RefreshSources()
    {
        if (Native.ReadNearby() is not { } data)
        {
            EndSearch();
            FilterStatus.Text = "本次查找已结束，可重新查找。";
            return;
        }
        RenderSources(data);
    }

    private void RenderSources(SourceList data)
    {
        SourceTime.Text = $"还剩 {data.Remaining} 秒   ·   发现 {data.Items.Length} 个广播来源";
    }
}
