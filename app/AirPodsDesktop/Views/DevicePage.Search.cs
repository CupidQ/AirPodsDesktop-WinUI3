using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class DevicePage
{
    private void ShowReadings(bool found)
    {
        if (found && BatteryTiles == null)
        {
            _ = FindName(nameof(BatteryTiles));
            ArrangeTiles(PageBody.ActualWidth);
        }
        PowerHeading.Visibility = found ? Visibility.Visible : Visibility.Collapsed;
        if (BatteryTiles != null) BatteryTiles.Visibility = PowerHeading.Visibility;
        SearchCard.Visibility = found ? Visibility.Collapsed : Visibility.Visible;
        if (found || !App.Core.IsScannerRunning)
        {
            _waitTimer.Stop();
            SearchWait.Visibility = Visibility.Collapsed;
            TroubleLink.Visibility = Visibility.Collapsed;
        }
        else if (!_waitTimer.IsEnabled && SearchWait.Visibility != Visibility.Visible) _waitTimer.Start();
        if (!found)
        {
            var settings = App.Core.GetRadioSettings();
            var prompt = ScanPrompt.For(App.Core.IsScannerRunning, App.Core.ScanStatus,
                settings.BoundDeviceAddress != 0, settings.RssiMin);
            StatusBadgeText.Text = prompt.Badge;
            SearchHeadline.Text = prompt.Headline;
            SearchHint.Text = prompt.Hint;
            if (App.Core.ScanStatus.Code == 0 && !App.Core.IsScannerRunning &&
                App.MainWindow is MainWindow { ScheduledResume: { } resume })
            {
                SearchHeadline.Text = $"{resume:HH:mm} 自动恢复";
                SearchHint.Text = "已安排恢复扫描，也可以现在就开始。";
            }
            _action = prompt.Action;
            SearchPrimary.Visibility = prompt.Action == SearchAction.None ? Visibility.Collapsed : Visibility.Visible;
            SearchPrimary.Content = prompt.Action switch
            {
                SearchAction.Settings => "检查设备设置",
                SearchAction.Address => "查看锁定",
                SearchAction.Range => "查看范围",
                SearchAction.Bluetooth => "蓝牙设置",
                SearchAction.Permissions => "检查权限",
                _ => App.Core.ScanStatus.Code == 0 ? "开始扫描" : "重试扫描"
            };
            SearchIcon.Glyph = prompt.Action switch
            {
                SearchAction.Start => "\uE768", SearchAction.Permissions => "\uE72E",
                SearchAction.None => "\uE7BA", _ => "\uE702"
            };
        }
        Signal.Visibility = RssiText.Visibility = found && !App.Options.NoSignal ? Visibility.Visible : Visibility.Collapsed;
        SetupLink.Visibility = !found && Studio.Catalog.Enabled("setup") ? Visibility.Visible : Visibility.Collapsed;
        if (!found) ArrangeSearch(SearchButtons.ActualWidth);
    }

    private SearchAction _action;

    private async void SearchPrimary_Click(object sender, RoutedEventArgs e)
    {
        if (_action == SearchAction.Settings) { (App.MainWindow as MainWindow)?.ReviewDeviceFile(); return; }
        if (_action == SearchAction.Start) { App.Core.StartScanner(); return; }
        if (_action is SearchAction.Address or SearchAction.Range)
        {
            var panel = _action == SearchAction.Range ? RangeDetails : AddressDetails;
            Reveal(panel);
            return;
        }
        if (_action == SearchAction.None) return;
        string link = _action == SearchAction.Permissions ? "ms-settings:privacy-radios" : "ms-settings:bluetooth";
        try
        {
            if (await Windows.System.Launcher.LaunchUriAsync(new Uri(link))) return;
        }
        catch (System.Runtime.InteropServices.COMException) { }
        SearchHint.Text = "无法打开系统设置，可按 Win+I 手动检查蓝牙和无线设备权限。";
    }

    private void SearchButtons_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        ArrangeSearch(e.NewSize.Width);
    }

    private void ArrangeSearch(double width)
    {
        bool primary = SearchPrimary.Visibility == Visibility.Visible;
        bool guide = SetupLink.Visibility == Visibility.Visible;
        SearchButtons.Visibility = primary || guide ? Visibility.Visible : Visibility.Collapsed;
        bool narrow = width < 380 || !primary || !guide;
        Grid.SetColumn(SetupLink, narrow ? 0 : 1);
        Grid.SetRow(SetupLink, narrow && primary ? 1 : 0);
        Grid.SetColumnSpan(SetupLink, narrow ? 2 : 1);
        Grid.SetColumnSpan(SearchPrimary, narrow ? 2 : 1);
    }

    internal void RefreshPrompt()
    {
        if (_renderedState == null) ShowReadings(false);
    }

    private readonly DispatcherTimer _waitTimer = new() { Interval = TimeSpan.FromSeconds(15) };

    private void InitializeSearch()
    {
        _waitTimer.Tick += (_, _) =>
        {
            _waitTimer.Stop();
            if (!IsLoaded || _renderedState != null || !App.Core.IsScannerRunning) return;
            SearchWait.Text = "还没有收到符合条件的耳机广播。可检查 30 秒，看看是否被扫描范围或地址锁定挡住了。";
            SearchWait.Visibility = Visibility.Visible;
            TroubleLink.Visibility = Visibility.Visible;
            MotionFx.Arrive(SearchWait, y: 5);
        };
    }

    private void DefaultRange_Click(object sender, RoutedEventArgs e)
    {
        var s = App.Core.GetSettings();
        if (s.RssiMin != -80) SaveFilters(s with { RssiMin = -80 });
    }

    private void Trouble_Click(object sender, RoutedEventArgs e) => Reveal(Troubleshooting);

    private void Reveal(Expander panel)
    {
        panel.IsExpanded = true;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (!IsLoaded || !panel.IsExpanded || panel.Visibility != Visibility.Visible) return;
            panel.Focus(FocusState.Keyboard);
            panel.StartBringIntoView();
        });
    }

    private void CustomRange_Click(object sender, RoutedEventArgs e) =>
        (App.MainWindow as MainWindow)?.ShowPreferences(3);

    private void UpdateRetryToggle() => AutoRetry.IsOn = App.Options.RetryScanning;

    private void AutoRetry_Toggled(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || AutoRetry.IsOn == App.Options.RetryScanning) return;
        try
        {
            App.SaveOptions(App.Options with { RetryScanning = AutoRetry.IsOn });
            RetrySaveIssue.Visibility = Visibility.Collapsed;
        }
        catch (Exception error)
        {
            AutoRetry.IsOn = App.Options.RetryScanning;
            RetrySaveIssue.Text = error.Message;
            RetrySaveIssue.Visibility = Visibility.Visible;
        }
    }
}
