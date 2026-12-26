using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class BatteryPage
{
    private StackPanel[] _sections = [];
    internal bool ShowingQuiet => _selected == 2;
    private int _selected = -1;
    private bool _switchingArea;
    private readonly double[] _offsets = new double[4];

    private void SetupSections()
    {
        _sections = [PlaybackPanel, PowerPanel, QuietPanel, DesktopPanel];
        SmallTabs.ItemsSource = AreaTabs.Items.Select(item => item.Text).ToArray();
        SmallTabs.SelectionChanged += (_, _) => SelectArea(SmallTabs.SelectedIndex);
        AreaTabs.SelectionChanged += (sender, _) =>
        {
            if (sender.SelectedItem != null) SelectArea(sender.Items.IndexOf(sender.SelectedItem));
        };
        SmallTabs.KeyDown += (_, args) =>
        {
            if (args.Key != Windows.System.VirtualKey.Enter || SmallTabs.IsDropDownOpen) return;
            FirstEditor().Focus(FocusState.Keyboard);
            args.Handled = true;
        };
        SelectArea(0);
    }

    internal void SelectArea(int index)
    {
        if (_switchingArea || index == _selected || index < 0 || index >= _sections.Length) return;
        if (_selected >= 0)
        {
            _offsets[_selected] = PageScroll.VerticalOffset;
            _sections[_selected].Visibility = Visibility.Collapsed;
        }
        _selected = index;
        _switchingArea = true;
        try
        {
            AreaTabs.SelectedItem = AreaTabs.Items[index];
            SmallTabs.SelectedIndex = index;
        }
        finally { _switchingArea = false; }
        _sections[index].Visibility = Visibility.Visible;
        if (IsLoaded) ShowFeedback("");
        if (IsLoaded && _selected == 1) ShowGoal(App.Core.GetState());
        if (IsLoaded && ShowingQuiet) RefreshQuietStatus();
        if (IsLoaded && _selected == 3) ShowSignal(App.Core.GetState());
        if (!IsLoaded) return;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (!IsLoaded || index != _selected) return;
            PageScroll.ChangeView(null, _offsets[index], null, true);
            MotionFx.Arrive(_sections[index], y: 7, alpha: .65f);
        });
    }

    private void ShowPlaybackPolicy()
    {
        StartupSummary.Text = !AutoStartSwitch.IsOn ? "Windows 登录时不启动，仍可手动打开。" :
            App.Options.StartHidden ? "登录后从系统托盘访问，手动启动仍会打开窗口。" :
            "Windows 登录后显示主窗口。";
        if (!EarDetectionSwitch.IsOn)
        {
            PlaybackRule.Text = "入耳检测已关闭，下面的选择会保留到下次开启。";
            return;
        }
        var p = App.Options;
        string trigger = p.SingleEar ? "摘下最后一只" : "摘下任意一只";
        string resume = p.PauseOnly ? "戴回后手动播放" : "两分钟内戴回可恢复本程序暂停的内容，切歌或手动操作后取消";
        PlaybackRule.Text = $"{trigger} {p.DelayMs} 毫秒后暂停。{resume}。";
    }

    private void QuietArea_Click(object sender, RoutedEventArgs e)
    {
        SelectArea(2);
        QuietNight.Focus(FocusState.Keyboard);
    }

    private void ShowSignal(DeviceInfo? info)
    {
        int minimum = (int)RssiMinBox.Value;
        bool measured = info?.Rssi is >= -100 and < 0;
        string advice = !measured ? "等待耳机信号，减少门槛有助于发现较远的设备。" :
            $"当前 {info!.Rssi} dBm  ·  距过滤线 {info.Rssi - minimum} dBm";
        if (minimum > -20) advice = "当前过滤线可能排除几乎所有蓝牙广播。";
        if (SignalAdvice.Text != advice) SignalAdvice.Text = advice;
        RelaxSignal.Visibility = minimum > -80 ? Visibility.Visible : Visibility.Collapsed;
        IncludeDetected.Visibility = measured && minimum > Math.Max(-100, info!.Rssi - 10)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void IncludeDetected_Click(object sender, RoutedEventArgs e)
    {
        if (App.Core.GetState() is not { Rssi: >= -100 and < 0 } info) return;
        double target = Math.Max(-100, info.Rssi - 10);
        if (target < RssiMinBox.Value) RssiMinBox.Value = target;
    }

    private void InspectLink_Click(object sender, RoutedEventArgs e) =>
        (App.MainWindow as MainWindow)?.SelectPage("Device");

    private void Customize_Click(object sender, RoutedEventArgs e) =>
        (App.MainWindow as MainWindow)?.SelectPage("Style");

    private void RelaxSignal_Click(object sender, RoutedEventArgs e) => RssiMinBox.Value = -80;

    private Control FirstEditor() => _selected switch
    {
        0 => EarDetectionSwitch,
        1 => PopupSwitch,
        2 => QuietNight,
        _ => AutoStartSwitch
    };

    private int _feedbackRevision;
    private async void ReportSaved()
    {
        int revision = ++_feedbackRevision;
        const string message = "已保存";
        ShowFeedback(message);
        await Task.Delay(2200);
        if (revision == _feedbackRevision && IsLoaded && SettingsStatus.Text == message)
            ShowFeedback("");
    }

    private void ShowFeedback(string message)
    {
        SettingsStatus.Text = message;
        bool show = message.Length != 0;
        SettingsStatus.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ToolTipService.SetToolTip(SettingsStatus, show ? message : null);
        if (show && message != "已保存") MotionFx.Arrive(SettingsStatus, y: 4);
    }
}
