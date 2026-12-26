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
    private int _searchEpoch;


    private void Discover_Click(object sender, RoutedEventArgs e)
    {
        if (App.Core.Picking) { EndSearch(); return; }
        if (!App.Core.IsScannerRunning) return;
        App.Core.SelectSource(true);
        Discover.Content = "结束查找";
        BindDeviceButton.Visibility = UnbindDeviceButton.Visibility = Visibility.Collapsed;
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
        _searchEpoch++;
        _sourceTimer?.Stop();
        App.Core.SelectSource(false);
        SourceRows.Children.Clear();
        _sources.Clear();
        _nextNumber = 0;
        ChoiceArea.Visibility = Visibility.Collapsed;
        BindDeviceButton.Visibility = UnbindDeviceButton.Visibility = Visibility.Visible;
        SourceTime.Text = "";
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
                button.Click += ChooseSource_Click;
                MotionFx.Arrive(button, y: 5);
            }
            if (row.Button.Tag is RadioSource previous && previous.Model == item.Model &&
                previous.Ready == item.Ready && previous.Clue == item.Clue) continue;
            row.Name.Text = $"{CoreBridge.ModelName(item.Model)}   ·   来源 {row.Number}";
            row.Detail.Text = item.Clue;
            row.Button.Tag = item;
            ToolTipService.SetToolTip(row.Button, item.Ready ? "确认前会再次检查这个来源" : "等待重复广播");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(row.Button,
                $"{row.Name.Text}，{item.Clue}，{(item.Ready ? "查看锁定选项" : "等待下一次广播")}");
            row.Button.IsEnabled = item.Ready;
        }
    }

    private bool _confirming;
    private async void ChooseSource_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: RadioSource { Ready: true } source } ||
            !_sources.TryGetValue(source.Token, out var row)) return;
        await ConfirmSource(row.Name.Text + "\n" + source.Clue, () => Native.apd_resolve_candidate(source.Token));
    }

    private async Task ConfirmSource(string description, Func<ulong> resolve)
    {
        if (_confirming || !IsLoaded || !App.Core.IsScannerRunning) return;
        _confirming = true;
        int epoch = _searchEpoch;
        try
        {
            var settings = App.Core.GetSettings();
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot, Title = settings.BoundDeviceAddress == 0 ? "锁定此广播来源？" : "更换锁定的广播来源？",
                Content = new TextBlock
                {
                    Text = description + "\n\n只接收该地址的广播，地址会保存在本机。地址轮换或切换耳机后可解除锁定。Windows 配对和声音输出保持原样。",
                    TextWrapping = TextWrapping.Wrap
                },
                PrimaryButtonText = "锁定此来源", CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Close
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || !IsLoaded) return;
            var address = resolve();
            if (epoch != _searchEpoch || !App.Core.IsScannerRunning || address == 0 || App.Core.GetSettings() != settings)
            {
                FilterStatus.Text = "来源已过期或筛选有更改，请重新选择。";
                return;
            }
            if (!SaveFilters(settings with { BoundDeviceAddress = address })) return;
            EndSearch();
            FilterStatus.Text = "已锁定所选广播。若地址轮换，请解除后重新选择。";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            if (IsLoaded) FilterStatus.Text = "暂时无法显示确认框，请关闭其他对话框再试。";
        }
        finally { _confirming = false; }
    }
}
