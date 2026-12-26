using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class DevicePage
{

    private DispatcherTimer? _sourceTimer;
    private readonly Dictionary<ulong, SourceView> _sources = [];
    private sealed record SourceView(Button Button, TextBlock Name, TextBlock Detail, int Number);
    private int _nextNumber;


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
        _sources.Clear();
        _nextNumber = 0;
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
        if (data.Items.Length == 0) SourceTime.Text += "   ·   请靠近电脑并打开盒盖";
        foreach (var token in _sources.Keys.Where(t => !data.Items.Any(item => item.Token == t)).ToArray())
        {
            SourceRows.Children.Remove(_sources[token].Button);
            _sources.Remove(token);
        }
        foreach (var item in data.Items)
        {
            if (!_sources.TryGetValue(item.Token, out var row))
            {
                var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
                var detail = new TextBlock { TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["SecondaryTextStyle"] };
                var button = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Content = new StackPanel { Spacing = 4, Children = { text, detail } }
                };
                _sources[item.Token] = row = new(button, text, detail, ++_nextNumber);
                SourceRows.Children.Add(button);
                MotionFx.Arrive(button, y: 5);
            }
            row.Name.Text = $"{CoreBridge.ModelName(item.Model)}   ·   来源 {row.Number}";
            row.Detail.Text = item.Clue;
            row.Button.Tag = item;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(row.Button,
                $"{row.Name.Text}，{item.Clue}，{(item.Ready ? "查看锁定选项" : "等待下一次广播")}");
            row.Button.IsEnabled = item.Ready;
        }
    }
}
