using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class DevicePage : Page
{
    private readonly DispatcherTimer _rssiTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private DeviceInfo? _renderedState;
    private bool? _renderedScannerRunning;
    private short? _pendingRssi;
    private bool _wasSearching;
    private short? _displayedRssi;
    private long _lastBand;

    public DevicePage()
    {
        InitializeComponent();
        InitializeSearch();
        StepJump.ItemsSource = GuideSteps.Select(x => x.Title).ToArray();
        Guide.Visibility = Studio.Catalog.Enabled("setup") ? Visibility.Visible : Visibility.Collapsed;
        Guide.Expanding += (_, _) => GuideAt(_guideStep);
        Guide.Collapsed += (_, _) => { _guideEpoch++; SetupDetail.Text = ""; };
        _rssiTimer.Tick += (_, _) => FlushRssi();
        Loaded += (_, _) =>
        {
            ApplyDeviceLayout();
            Shortcuts.Children.Clear();
            foreach (var key in App.Options.PinnedTools.Where(Studio.Catalog.Available).Take(3))
            {
                var shortcut = new HyperlinkButton { Content = key, HorizontalAlignment = HorizontalAlignment.Left };
                shortcut.Click += (_, _) =>
                {
                    (App.MainWindow as MainWindow)?.OpenTool(new(Key: key));
                };
                Shortcuts.Children.Add(shortcut);
                var delay = Shortcuts.Children.Count * 42;
                shortcut.Loaded += (_, _) => MotionFx.Arrive(shortcut, delay, y: 4);
            }
            Shortcuts.Visibility = Shortcuts.Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            App.Core.StateUpdated += OnState;
            App.Core.Lost += OnLost;
            App.Core.ScannerStatusChanged += OnScannerStatus;
            App.Core.ScannerFailed += OnScanFailure;
            App.Core.SettingsChanged += OnSettings;
            UpdateActions();
            Render(App.Core.GetState());
            if (_renderedState == null || MotionFx.PageInMotion)
            {
                MotionFx.Fade(DeviceHero, .76f, 35);
                return;
            }
            MotionFx.Arrive(DeviceHero, y: 14);
            var first = App.Options.InvertEars ? RightTile : LeftTile;
            var second = App.Options.InvertEars ? LeftTile : RightTile;
            MotionFx.Arrive(first, 50);
            MotionFx.Arrive(second, 88);
            MotionFx.Arrive(CaseTile, 126);
        };
        Unloaded += (_, _) =>
        {
            _guideEpoch++;
            Array.Clear(_checks);
            _waitTimer.Stop();
            App.Core.StateUpdated -= OnState;
            App.Core.Lost -= OnLost;
            App.Core.ScannerStatusChanged -= OnScannerStatus;
            App.Core.ScannerFailed -= OnScanFailure;
            App.Core.SettingsChanged -= OnSettings;
            ClearRenderedState();
        };
    }

    private void OnState(object? sender, DeviceInfo? info) => Render(info);
    private void OnLost(object? sender, EventArgs e) => Render(null);
    private void OnScannerStatus(object? sender, bool running)
    {
        if (Guide.IsExpanded && _guideStep == 2) GuideAt(2);
        if (ScanPanel.IsExpanded) MotionFx.Fade(ScanActions);
        UpdateActions();
        Render(App.Core.GetState());
    }
    private void OnScanFailure(object? sender, EventArgs e)
    {
        UpdateActions();
        StatusText.Text = App.Core.ScanStatus.Message;
        Render(null);
    }

    private void OnSettings(object? sender, AppSettings settings)
    {
        UpdateActions();
        if (_renderedState == null) ShowReadings(false);
    }

    private void ClearRenderedState()
    {
        _rssiTimer.Stop();
        _pendingRssi = null;
        _displayedRssi = null;
        _renderedState = null;
        _renderedScannerRunning = null;
    }

    private void Render(DeviceInfo? info)
    {
        if (!DispatcherQueue.HasThreadAccess)
        {
            _ = DispatcherQueue.TryEnqueue(() => Render(info));
            return;
        }
        if (info == null || _renderedState == null) ShowReadings(info != null);
        if (info is null)
        {
            if (_renderedState != null)
            {
                MotionFx.Fade(ModelText);
                MotionFx.Arrive(SearchCard, y: -6);
                MotionFx.Arrive(StatusBadgeText, y: -4);
            }
            _wasSearching = true;
            ClearRenderedState();
            UpdateArtwork();
            SetNotice(ChargeTip, false);
            ChargeSummary.Text = "";
            LeftMeter.Visibility = RightMeter.Visibility = CaseMeter.Visibility = Visibility.Collapsed;
            foreach (var tile in new[] { LeftTile, RightTile, CaseTile }) ToolTipService.SetToolTip(tile, "等待电量广播");
            SetNotice(BalanceTip, false);
            LeftBolt.Visibility = RightBolt.Visibility = CaseBolt.Visibility = Visibility.Collapsed;
            LeftBud.Opacity = RightBud.Opacity = 1;
            ModelText.Text = "你的 AirPods";
            DeviceHintText.Text = App.Core.IsScannerRunning
                ? "收到广播后会显示左右耳与充电盒的电量。"
                : "仍可使用播放控制和偏好设置。";
            Signal.Value = -100;
            RssiText.Text = "尚未收到设备信号";
            StatusText.Text = App.Core.IsScannerRunning
                ? "正在接收附近的广播，发现设备后会自动更新。"
                : App.Core.ScanStatus.Code == 0 ? "开始扫描，查看附近 AirPods 的电量。" : App.Core.ScanStatus.Message;
            LeftBatteryBar.Value = RightBatteryBar.Value = CaseBatteryBar.Value = 0;
            LeftBatteryText.Text = RightBatteryText.Text = CaseBatteryText.Text = "—";
            LeftInEarText.Text = RightInEarText.Text = LidText.Text = "等待电量";
            BindDeviceButton.IsEnabled = false;
            return;
        }

        if (_renderedState == null && Guide.IsExpanded && _guideStep == 2)
        {
            SetupDetail.Text = $"刚刚收到 {info.ModelName} 广播，可以继续。";
            MotionFx.Pop(GuideNext);
        }
        var previous = _renderedState;
        _renderedState = info;
        if (previous?.Model != info.Model)
        {
            UpdateArtwork();
            if (previous != null || _wasSearching)
            {
                if (previous == null)
                {
                    MotionFx.Arrive(LeftTile, App.Options.InvertEars ? 64 : 24, y: 9);
                    MotionFx.Arrive(RightTile, App.Options.InvertEars ? 24 : 64, y: 9);
                    MotionFx.Arrive(CaseTile, 104, y: 9);
                }
                MotionFx.Arrive(ModelText, y: 7);
                MotionFx.Pop(EarbudsArtwork, 1.065f);
                MotionFx.Pop(MaxArtwork, 1.065f);
            }
        }
        _wasSearching = false;
        var running = App.Core.IsScannerRunning;
        if (previous is null || _renderedScannerRunning != running)
        {
            StatusBadgeText.Text = running ? "设备已发现" : "扫描已暂停";
            StatusText.Text = running ? "正在接收设备广播，电量会自动更新。" : "扫描已暂停，显示最后收到的电量。";
            BindDeviceButton.IsEnabled = running && !UnbindDeviceButton.IsEnabled;
        }
        _renderedScannerRunning = running;
        if (previous?.Left != info.Left || previous?.Right != info.Right || previous?.Case != info.Case)
        {
            int charging = (info.Left.IsCharging ? 1 : 0) + (info.Right.IsCharging ? 1 : 0) + (info.Case.IsCharging ? 1 : 0);
            ChargeSummary.Text = charging > 0 ? $"{charging} 项充电中" :
                info.Left.Percent == 100 && info.Right.Percent == 100 ? "双耳已满" : "";
        }
        if (previous?.Left.IsCharging != info.Left.IsCharging) Charging(LeftBolt, info.Left.IsCharging);
        if (previous?.Right.IsCharging != info.Right.IsCharging) Charging(RightBolt, info.Right.IsCharging);
        if (previous?.Case.IsCharging != info.Case.IsCharging) Charging(CaseBolt, info.Case.IsCharging);
        if (previous != null && previous.Model == info.Model)
        {
            AnimateLevel(previous.Left.Percent, info.Left.Percent, LeftBatteryText, App.Options.NativeMeter ? LeftBatteryBar : LeftMeter);
            AnimateLevel(previous.Right.Percent, info.Right.Percent, RightBatteryText, App.Options.NativeMeter ? RightBatteryBar : RightMeter);
            AnimateLevel(previous.Case.Percent, info.Case.Percent, CaseBatteryText, App.Options.NativeMeter ? CaseBatteryBar : CaseMeter);
        }
        if (previous != null && previous.Case.IsLidOpened != info.Case.IsLidOpened)
        {
            MotionFx.Arrive(LidText, y: info.Case.IsLidOpened ? 6 : -6);
            MotionFx.Pop(CaseTile, info.Case.IsLidOpened ? 1.035f : .976f);
        }
        if (previous?.ModelName != info.ModelName) ModelText.Text = info.ModelName;

        if (previous?.Left.Percent != info.Left.Percent || previous?.Left.IsCharging != info.Left.IsCharging)
        {
            LeftBatteryBar.Value = info.Left.IsAvailable ? info.Left.Percent : 0;
            DrawMeter(LeftMeter, LeftBatteryBar, info.Left.Percent, "左耳", info.Left.IsCharging);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(LeftTile, BatteryReading.Left(info).AccessibleLabel);
            ToolTipService.SetToolTip(LeftTile, info.Left.IsAvailable ? $"左耳剩余 {info.Left.Display}" : "耳机没有报告此项电量");
        }
        if (previous?.Right.Percent != info.Right.Percent || previous?.Right.IsCharging != info.Right.IsCharging)
        {
            RightBatteryBar.Value = info.Right.IsAvailable ? info.Right.Percent : 0;
            DrawMeter(RightMeter, RightBatteryBar, info.Right.Percent, "右耳", info.Right.IsCharging);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(RightTile, BatteryReading.Right(info).AccessibleLabel);
            ToolTipService.SetToolTip(RightTile, info.Right.IsAvailable ? $"右耳剩余 {info.Right.Display}" : "耳机没有报告此项电量");
        }
        if (previous?.Case.Percent != info.Case.Percent || previous?.Case.IsCharging != info.Case.IsCharging)
        {
            CaseBatteryBar.Value = info.Case.IsAvailable ? info.Case.Percent : 0;
            DrawMeter(CaseMeter, CaseBatteryBar, info.Case.Percent, "充电盒", info.Case.IsCharging);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(CaseTile, BatteryReading.Case(info).AccessibleLabel);
            ToolTipService.SetToolTip(CaseTile, info.Case.IsAvailable ? $"充电盒剩余 {info.Case.Display}" : "耳机没有报告此项电量");
        }

        if (previous?.Left.Percent != info.Left.Percent || previous?.Left.IsCharging != info.Left.IsCharging)
            LeftBatteryText.Text = info.Left.IsAvailable ? $"{info.Left.Percent}%" : "—";
        if (previous?.Right.Percent != info.Right.Percent || previous?.Right.IsCharging != info.Right.IsCharging)
            RightBatteryText.Text = info.Right.IsAvailable ? $"{info.Right.Percent}%" : "—";
        if (previous?.Case.Percent != info.Case.Percent || previous?.Case.IsCharging != info.Case.IsCharging)
            CaseBatteryText.Text = info.Case.IsAvailable ? $"{info.Case.Percent}%" : "—";

        if (previous?.Left != info.Left) LeftInEarText.Text = BatteryReading.Left(info).State;
        if (previous?.Right != info.Right) RightInEarText.Text = BatteryReading.Right(info).State;
        if (previous?.Case != info.Case) LidText.Text = BatteryReading.Case(info).State;

        if (previous?.Left.IsInEar != info.Left.IsInEar || previous?.Right.IsInEar != info.Right.IsInEar)
        {
            var leftBefore = (float)LeftBud.Opacity;
            var rightBefore = (float)RightBud.Opacity;
            LeftBud.Opacity = info.IsAnyInEar && !info.Left.IsInEar ? 0.36 : 1;
            RightBud.Opacity = info.IsAnyInEar && !info.Right.IsInEar ? 0.36 : 1;
            if (previous != null && EarbudsArtwork.Visibility == Visibility.Visible)
            {
                if (leftBefore != (float)LeftBud.Opacity) MotionFx.Fade(LeftBud, leftBefore);
                if (rightBefore != (float)RightBud.Opacity) MotionFx.Fade(RightBud, rightBefore);
            }
            if (previous != null)
            {
                MotionFx.Arrive(DeviceHintText, y: info.IsAnyInEar ? 5 : -5);
                if (previous.Left.IsInEar != info.Left.IsInEar) MotionFx.Pop(LeftTile, info.Left.IsInEar ? 1.026f : .98f);
                if (previous.Right.IsInEar != info.Right.IsInEar) MotionFx.Pop(RightTile, info.Right.IsInEar ? 1.026f : .98f);
            }
            DeviceHintText.Text = info.IsBothInEar ? "双耳佩戴中" : info.Left.IsInEar ? "正在使用左耳" :
                info.Right.IsInEar ? "正在使用右耳" : "当前未佩戴";
        }

        if (previous?.Left != info.Left || previous?.Right != info.Right)
        {
            var gap = info.Left.Percent - info.Right.Percent;
            var earlier = BalanceTip.IsOpen;
            SetNotice(BalanceTip, !App.Options.NoImbalance && info.Left.IsAvailable && info.Right.IsAvailable && Math.Abs(gap) >= 20 &&
                !info.Left.IsCharging && !info.Right.IsCharging);
            if (!earlier && BalanceTip.IsOpen)
            {
                BringNotice(BalanceTip);
                MotionFx.Pop(gap > 0 ? RightTile : LeftTile, 1.025f);
            }
            if (BalanceTip.IsOpen) BalanceTip.Title = $"{(gap > 0 ? "右耳" : "左耳")}电量低 {Math.Abs(gap)} 个百分点，可先放回盒中充电";
        }

        if (previous?.Case != info.Case || previous?.HasLowBattery != info.HasLowBattery)
        {
            var lowCase = info.Case.Percent is >= 0 and <= 20 && !info.Case.IsCharging;
            if (!ChargeTip.IsOpen && (info.HasLowBattery || lowCase)) BringNotice(ChargeTip);
            SetNotice(ChargeTip, info.HasLowBattery || lowCase);
            ChargeTip.Title = lowCase ? (info.HasLowBattery ? "耳机和充电盒电量偏低" : "记得为充电盒充电") : "耳机电量偏低";
        }

        // Only RSSI display is throttled; battery, lid and ear state stay immediate.
        _pendingRssi = info.Rssi;
        if (previous is null || previous.Model != info.Model) FlushRssi();
        else if (_displayedRssi == info.Rssi)
        {
            _rssiTimer.Stop();
            _pendingRssi = null;
        }
        else if (!_rssiTimer.IsEnabled) _rssiTimer.Start();
    }

    private void FlushRssi()
    {
        _rssiTimer.Stop();
        if (_renderedState != null && _pendingRssi is short rssi && _displayedRssi != rssi)
        {
            static int Band(short value) => value >= -55 ? 2 : value >= -75 ? 1 : 0;
            if (!App.Options.StaticSignal && _displayedRssi is short old && Band(old) != Band(rssi) && Environment.TickCount64 - _lastBand > 4_000)
            {
                _lastBand = Environment.TickCount64;
                MotionFx.Fade(RssiText, .58f);
            }
            Signal.Value = Math.Clamp((int)rssi, -100, -30);
            RssiText.Text = $"{(rssi >= -55 ? "信号强" : rssi >= -75 ? "信号一般" : "信号弱，请靠近电脑")}  ·  {rssi} dBm";
            _displayedRssi = rssi;
        }
        _pendingRssi = null;
    }

    private void UpdateActions()
    {
        // A radio can abort within milliseconds of starting. Do not expand and
        // collapse the native Expander during its first layout or steal focus.
        StartScanButton.IsEnabled = !App.Core.IsScannerRunning && App.Core.ScanStatus.CanRetry;
        StartScanButton.Content = App.Core.ScanStatus.Code == 0 ? "开始扫描" : "重试扫描";
        ScanPanel.Header = App.Core.IsScannerRunning ? "正在扫描附近的耳机" :
            App.Core.ScanStatus.Code == 0 ? "扫描已暂停" : "扫描中断";
        StopScanButton.IsEnabled = App.Core.IsScannerRunning;
        var settings = App.Core.GetSettings();
        Advice.Text = !App.Core.IsScannerRunning
            ? App.Core.ScanStatus.Code != 0 ? App.Core.ScanStatus.Message : "扫描已暂停，请先开始扫描。" :
            settings.BoundDeviceAddress != 0 ? "耳机地址可能已更换。解除锁定后重新打开充电盒。" :
            settings.RssiMin > -80 ? "当前只接收较强信号，可以调低门槛或靠近电脑。" :
            "请在 Windows 蓝牙设置中完成配对，再打开充电盒。附近有其他耳机时请先移开。";
        string address = settings.BoundDeviceAddress != 0 ? "仅锁定设备" : "所有匹配设备";
        ScanDetails.Text = $"{address}   ·   ≥ {settings.RssiMin} dBm";
        FilterStatus.Text = settings.BoundDeviceAddress == 0 ? "当前接收所有匹配的广播" : "只接收已锁定的广播";
        UnbindDeviceButton.IsEnabled = settings.BoundDeviceAddress != 0;
        BindDeviceButton.IsEnabled = !UnbindDeviceButton.IsEnabled && App.Core.IsScannerRunning && _renderedState != null;
        if (!BoundNotice.IsOpen && UnbindDeviceButton.IsEnabled) BringNotice(BoundNotice);
        SetNotice(BoundNotice, UnbindDeviceButton.IsEnabled);
        BoundNotice.Title = "已开启广播地址锁定";
        ResetRange.IsEnabled = settings.RssiMin != -80;
        RestoreAll.IsEnabled = App.Core.ScanStatus.CanRetry;
        FilterText.Text = $"只接收 ≥ {settings.RssiMin} dBm 的广播。信号强度不能精确代表距离。";
        RangePreset.SelectedItem = RangePreset.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(item => item.Tag?.ToString() == settings.RssiMin.ToString());
    }

    private void DeviceHero_SizeChanged(object sender, SizeChangedEventArgs e)
        => UpdateArtwork();

    private void UpdateArtwork()
    {
        var wide = Studio.Catalog.Enabled("art") && !App.Options.NoArt && DeviceHero.ActualWidth >= 490;
        var max = _renderedState?.Model is 11 or 12;
        bool wasHidden = EarbudsArtwork.Visibility == Visibility.Collapsed && MaxArtwork.Visibility == Visibility.Collapsed;
        EarbudsArtwork.Visibility = wide && !max ? Visibility.Visible : Visibility.Collapsed;
        MaxArtwork.Visibility = wide && max ? Visibility.Visible : Visibility.Collapsed;
        if (wasHidden && wide) MotionFx.Arrive(max ? MaxArtwork : EarbudsArtwork, y: 0, x: 14);
    }

    private void BatteryTiles_SizeChanged(object sender, SizeChangedEventArgs e)
        => ArrangeTiles(e.NewSize.Width);

    private int _lastColumns;
    private void ArrangeTiles(double width)
    {
        var columns = !App.Options.VerticalTiles && width >= 480 ? 3 : 1;
        if (columns == _lastColumns) return;
        if (_lastColumns != 0 && _lastColumns != columns)
        {
            MotionFx.Arrive(BatteryTiles, y: columns == 3 ? 5 : -5, alpha: .72f);
        }
        _lastColumns = columns;
        Border[] tiles = App.Options.InvertEars ? [RightTile, LeftTile, CaseTile] : [LeftTile, RightTile, CaseTile];
        for (var i = 0; i < tiles.Length; i++)
        {
            Grid.SetRow(tiles[i], i / columns);
            Grid.SetColumn(tiles[i], i % columns);
            Grid.SetColumnSpan(tiles[i], 3 / columns);
        }
    }

    private void StartScan_Click(object sender, RoutedEventArgs e) => App.Core.StartScanner();
    private void StopScan_Click(object sender, RoutedEventArgs e) => App.Core.StopScanner();

    private void ScanActions_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var columns = e.NewSize.Width >= 360 ? 2 : 1;
        Button[] buttons = [StartScanButton, StopScanButton];
        for (var i = 0; i < buttons.Length; i++)
        {
            Grid.SetRow(buttons[i], i / columns);
            Grid.SetColumn(buttons[i], i % columns);
            Grid.SetColumnSpan(buttons[i], 2 / columns);
        }
    }

    private void BindDevice_Click(object sender, RoutedEventArgs e)
    {
        var s = App.Core.GetSettings();
        var address = Native.apd_get_device_address();
        if (!App.Core.IsScannerRunning || _renderedState == null || address == 0)
        {
            FilterStatus.Text = "尚未发现可锁定的耳机。";
            return;
        }
        App.Core.SetSettings(s with { BoundDeviceAddress = address });
        FilterStatus.Text = "已锁定当前广播地址，地址变化后请解除锁定。";
    }

    private void UnbindDevice_Click(object sender, RoutedEventArgs e)
    {
        App.Core.SetSettings(App.Core.GetSettings() with { BoundDeviceAddress = 0 });
        FilterStatus.Text = App.Core.IsScannerRunning ? "已解除锁定，正接收附近的耳机。" : "已解除锁定。扫描仍处于暂停状态。";
    }

    private void Range_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (RangePreset.SelectedItem is not ComboBoxItem item || !short.TryParse(item.Tag?.ToString(), out var threshold)) return;
        var settings = App.Core.GetSettings();
        if (settings.RssiMin != threshold) App.Core.SetSettings(settings with { RssiMin = threshold });
    }

    private void RestoreScan_Click(object sender, RoutedEventArgs e)
    {
        RestoreConfirm.Hide();
        App.Core.SetSettings(App.Core.GetSettings() with { RssiMin = -80, BoundDeviceAddress = 0 });
        if (!App.Core.IsScannerRunning && App.Core.ScanStatus.CanRetry) App.Core.StartScanner();
    }

    private void Control_Click(object sender, RoutedEventArgs e) => (App.MainWindow as MainWindow)?.SelectPage("Control");

    private void ApplyDeviceLayout()
    {
        var p = App.Options;
        PageBody.Spacing = p.DeviceDensity switch { 1 => 8, 2 => 24, _ => 16 };
        UpdateArtwork();
        Signal.Visibility = RssiText.Visibility = p.NoSignal ? Visibility.Collapsed : Visibility.Visible;
        LeftBatteryText.FontSize = RightBatteryText.FontSize = CaseBatteryText.FontSize = p.LargeNumbers ? 26 : 20;
        _lastColumns = 0;
        ArrangeTiles(BatteryTiles.ActualWidth);
        // Apply more
    }

    private static void AnimateLevel(int old, int next, TextBlock caption, FrameworkElement ring)
    {
        if (App.Options.StaticBattery) return;
        if (old == next) return;
        if (next == 100) MotionFx.Pop(ring, 1.075f, 65);
        if (next < 0 || old < 0) { MotionFx.Fade(caption); return; }
        MotionFx.Arrive(caption, y: next > old ? 7 : -7);
    }

    private static void Charging(Border bolt, bool on)
    {
        bolt.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on) MotionFx.Arrive(bolt, y: 7, alpha: 0);
    }

    private static void SetNotice(InfoBar notice, bool show)
    {
        if (show) notice.Visibility = Visibility.Visible;
        notice.IsOpen = show;
        if (!show) notice.Visibility = Visibility.Collapsed;
    }

    private void BringNotice(InfoBar notice)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (notice.IsOpen && IsLoaded) MotionFx.Arrive(notice, y: -8);
        });
    }

    private void OpenGuide_Click(object sender, RoutedEventArgs e)
    {
        Reveal(Guide);
    }
}
