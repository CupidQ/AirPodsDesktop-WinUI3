using AirPodsDesktop.Views;
using AirPodsDesktop.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private int _miniMode;
    private int? _nextMiniMode;
    // Resolving the deferred panel once also connects its named children
    // and event handlers. Keep them for future toggles in this window.
    private void EnsureMiniPanel()
    {
        if (MiniPanel != null) return;
        _ = RootGrid.FindName(nameof(MiniPanel));
        MiniHeading.RegisterPropertyChangedCallback(TextBlock.TextProperty, (_, _) =>
            ToolTipService.SetToolTip(MiniHeading, MiniHeading.Text));
        MiniVolume.Visibility = Show(Studio.Catalog.Enabled("volume"));
    }

    private void OpenMini()
    {
        if (ContentFrame.Content is PlayerPage player) player.SetPlayerVisible(false);
        if (ContentFrame.Content is StylePage style) style.CancelThemePreview();
        if (NowPlayingPanel.IsOpen) NowPlayingPanel.Hide();
        _sleepEditor?.Hide();
        UpdateCaptionInsets();
        HeaderMessages.MaxHeight = _miniMode == 1 ? 48 : 102;
        _miniMode = MiniLayout.Resolve(_miniMode, Studio.Catalog.Enabled("focus"));
        SyncMiniTabs();
        if (_miniMode != 0) ClearMiniCells();
        MiniDiscovery.Visibility = Visibility.Collapsed;
        MiniFocus.Visibility = _miniMode == 2 ? Visibility.Visible : Visibility.Collapsed;
        MiniMediaFrame.Visibility = Show(_miniMode == 3);
        MiniOpenPlayer.Visibility = Show(Studio.Catalog.Enabled("player"));
        ClearMiniMedia();
        _miniExposed = MiniExposed;
        if (_miniMode == 3) { MiniHeading.Text = "播放器"; _ = RefreshMiniAsync(); }
        MiniPanel.Visibility = _miniMode == 1 ? Visibility.Collapsed : Visibility.Visible;
        MiniCells.Visibility = _miniMode == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (AppWindow.Presenter is OverlappedPresenter p) MiniPin.IsChecked = PinWindow.IsChecked = p.IsAlwaysOnTop;
        ResizeMini();
        MiniReadings();
        if (!App.Options.StaticMini)
        {
            var surface = _miniMode switch
            {
                2 => (FrameworkElement)MiniFocus,
                3 => MiniMedia,
                _ => _stripInfo == null ? MiniDiscovery : MiniCells
            };
            if (_miniMode != 1) MotionFx.Arrive(surface, y: 6);
            else MotionFx.Fade(BottomBar, .7f);
        }
    }

    private void MiniReadings()
    {
        if (_restoreBounds == null) return;
        if (_miniMode == 3) return;
        if (_miniMode == 1) return;
        if (_miniMode == 2) { MiniFocusTick(); return; }
        MiniHeading.Text = _stripInfo is not { } info ? App.Core.IsScannerRunning ? "正在寻找耳机" : "扫描已暂停"
            : info.IsBothInEar ? "双耳佩戴中" : info.Left.IsInEar ? "左耳佩戴中" : info.Right.IsInEar ? "右耳佩戴中"
            : info.Case.IsLidOpened ? "充电盒已打开" : "电量速览";
        RenderMiniCells();
    }

    private BatteryCell[]? _miniCells;
    private uint? _miniDevice;

    private void ClearMiniCells()
    {
        if (_miniCells == null || _miniDevice == null) return;
        foreach (var tile in _miniCells) tile.Clear();
        _miniDevice = null;
    }

    private void RenderMiniCells()
    {
        if (_miniMode != 0 || !_restoreBounds.HasValue) return;
        MiniCells.Visibility = Show(_stripInfo != null);
        MiniDiscovery.Visibility = Show(_stripInfo == null);
        if (_stripInfo is not { } info)
        {
            ClearMiniCells();
            MiniAdvice.Text = App.Core.IsScannerRunning ? "打开充电盒或戴上耳机，靠近这台电脑。" : "扫描已暂停，不再显示上次的电量。";
            MiniDiscover.Content = App.Core.IsScannerRunning ? "查看查找进度" : "开始扫描";
            MiniRadio.Glyph = App.Core.IsScannerRunning ? "\uE702" : "\uE769";
            if (!App.Core.IsScannerRunning && App.Core.ScanStatus.Code != 0)
            {
                MiniHeading.Text = "扫描中断";
                MiniRadio.Glyph = "\uE7BA";
                MiniAdvice.Text = App.Core.ScanStatus.Message;
                MiniDiscover.Content = "查看解决方法";
            }
            if (_scanPause.Active)
            {
                MiniHeading.Text = "定时暂停";
                MiniAdvice.Text = $"预计在 {DateTimeOffset.Now.Add(_scanPause.Remaining(Environment.TickCount64)):HH:mm} 恢复扫描";
                MiniDiscover.Content = "立即恢复";
            }
            else if (_retry.Waiting)
            {
                MiniHeading.Text = "等待自动重试";
                MiniAdvice.Text = RetrySchedule.Text;
                MiniDiscover.Content = "取消重试";
            }
            MiniDiscover.IsEnabled = !App.Core.ScanBusy;
            if (App.Core.ScanBusy)
            {
                MiniHeading.Text = App.Core.ScanAction;
                MiniAdvice.Text = "正在等待 Windows 蓝牙服务。";
                MiniDiscover.Content = App.Core.ScanAction;
            }
            if (App.Core.SettingsIssue != 0)
            {
                MiniHeading.Text = "请检查设备设置";
                MiniAdvice.Text = CoreSettings.Message(App.Core.SettingsIssue);
                MiniDiscover.Content = "查看恢复选项";
                MiniDiscover.IsEnabled = true;
            }
            ToolTipService.SetToolTip(MiniAdvice, MiniAdvice.Text);
            return;
        }
        if (_miniCells == null)
        {
            _miniCells = [new(), new(), new()];
            for (int i = 0; i < _miniCells.Length; i++)
            {
                var tile = _miniCells[i];
                tile.UseCompactLayout(i);
                Grid.SetColumn(tile, i);
                MiniCells.Children.Add(tile);
            }
        }
        var left = App.Options.InvertEars ? 1 : 0;
        Grid.SetColumn(_miniCells[0], left);
        Grid.SetColumn(_miniCells[1], 1 - left);
        for (int i = 0; i < 3; i++)
            _miniCells[i].SetCompactOrder(Grid.GetColumn(_miniCells[i]));
        bool same = _miniDevice == info.Model;
        _miniDevice = info.Model;
        _miniCells[0].Show(BatteryReading.Left(info), same);
        _miniCells[1].Show(BatteryReading.Right(info), same);
        _miniCells[2].Show(BatteryReading.Case(info), same);
        foreach (var tile in _miniCells) tile.FitCompact(MiniPanel.ActualWidth, MiniPanel.ActualHeight);
        if (!same && !App.Options.StaticMini && !App.Options.StaticBattery)
        {
            MotionFx.Arrive(_miniCells[0], left * 35, y: 6);
            MotionFx.Arrive(_miniCells[1], (1 - left) * 35, y: 6);
            MotionFx.Arrive(_miniCells[2], 70, y: 6);
        }
    }

    private static void ChangeReading(TextBlock text, string next)
    {
        if (text.Text == next) return;
        text.Text = next;
        ToolTipService.SetToolTip(text, next.Length == 0 ? null : next);
        if (!App.Options.StaticMini) MotionFx.Arrive(text, y: 4);
    }

    private void MiniPin_Click(object sender, RoutedEventArgs e)
    {
        PinWindow.IsChecked = MiniPin.IsChecked == true;
        Pin_Click(sender, e);
    }

    private void MiniView_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string id } || !int.TryParse(id, out var mode)) return;
        if (mode == 2 && !Studio.Catalog.Enabled("focus")) return;
        if (_restoreBounds.HasValue && _miniMode == mode)
        {
            SyncMiniTabs();
            return;
        }
        _miniMode = MiniLayout.Resolve(mode, Studio.Catalog.Enabled("focus"));
        if (_restoreBounds == null) { _nextMiniMode = _miniMode; ToggleMini(); }
        else OpenMini();
        if (sender is MenuFlyoutItem { FocusState: FocusState.Keyboard }) FocusMiniMode();
    }

    private void MiniFocusTick()
    {
        if (_restoreBounds == null || _miniMode != 2) return;
        var timer = App.Timer;
        MiniSkipBreak.Visibility = Show(timer.Active && timer.Resting);
        MiniResumeWithoutWear.Visibility = Show(timer.Active && timer.Waiting && !timer.Paused);
        MiniHold.Content = !timer.Active ? "前往专注" : timer.Paused ? "继续计时" : "暂停计时";
        MiniHeading.Text = timer.Active ? $"{(timer.Resting ? "休息" : "专注")}  {timer.Round} / {timer.Rounds}" : "专注聆听";
        MiniPhase.Text = !timer.Active ? "开始一次专注" : timer.InterruptedBySleep ? "系统中断后已暂停" : timer.Paused ? "计时已暂停" :
            timer.Waiting ? "等待佩戴耳机" : timer.Resting ? "让耳朵休息" : "专注剩余";
        MiniClock.Text = timer.Active ? timer.Clock : $"{App.Options.FocusWork} 分钟";
        MiniProgress.Visibility = Show(timer.Active);
        ToolTipService.SetToolTip(MiniClock, timer.Active && !timer.Waiting && !timer.Paused ?
            $"计划预计 {FocusPlan.LocalEnd(DateTimeOffset.Now, timer.Remaining)} 结束" : "打开专注页调整计时");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(MiniClock, MiniPhase.Text + " " + MiniClock.Text);
        MiniProgress.Value = timer.Duration == 0 ? 0 : (timer.Duration - timer.Left) * 100d / timer.Duration;
    }

    private void MiniHold_Click(object sender, RoutedEventArgs e)
    {
        if (!Studio.Catalog.Enabled("focus")) return;
        if (App.Timer.Active) App.Timer.Pause(Environment.TickCount64);
        else SelectPage("Focus");
    }

    private readonly MediaPreview _miniMedia = new();
    private void ClearMiniMedia()
    {
        if (MiniPanel == null) return;
        _miniMedia.Clear();
        _miniVersion++;
        _miniNeedsFrame = false;
        MiniTitle.Text = MiniByline.Text = MiniMediaTime.Text = "";
        ToolTipService.SetToolTip(MiniTitle, null);
        ToolTipService.SetToolTip(MiniByline, null);
        _miniTimeline = default;
        MiniTimeSwitch.Visibility = Visibility.Collapsed;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(MiniTimeSwitch, "");
        ToolTipService.SetToolTip(MiniTimeSwitch, null);
        MiniPosition.Visibility = MiniSeekControls.Visibility = Visibility.Collapsed;
        MiniPosition.Value = 0;
    }

    private bool _miniExposed;
    private bool MiniExposed => _restoreBounds.HasValue && _miniMode == 3 && AppWindow.IsVisible &&
        AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized };
    private bool _miniBusy;
    private bool _miniNeedsFrame;
    private int _miniVersion;
    private async Task RefreshMiniAsync()
    {
        if (!MiniExposed) return;
        if (!App.Media.ShowByDefault)
        {
            if (MiniTitle.Text == "媒体信息已隐藏" && MiniPosition.Visibility == Visibility.Collapsed &&
                MiniByline.Text == "仍可在下方控制播放") return;
            MiniPosition.Visibility = Visibility.Collapsed;
            MiniHeading.Text = "播放器";
            MiniMediaTime.Text = "";
            MiniByline.Visibility = Visibility.Visible;
            MiniSeekControls.Visibility = Visibility.Collapsed;
            MiniTitle.Text = "媒体信息已隐藏";
            MiniByline.Text = "仍可在下方控制播放";
            return;
        }
        if (_miniBusy) { _miniNeedsFrame = true; return; }
        _miniNeedsFrame = false;
        _miniBusy = true;
        var revision = _miniVersion;
        int privacy = App.Media.Version;
        bool Valid() => revision == _miniVersion && App.Media.CanShow(privacy) && MiniExposed;
        try
        {
            var frame = await App.Playback.PreviewAsync(_miniMedia);
            if (!Valid() || frame == null) return;
            MiniPosition.Visibility = Show(frame.Time.Available);
            MiniPosition.Value = frame.Progress;
            _miniTimeline = frame.Time;
            ShowMiniTime();
            MiniSeekControls.Visibility = Show(frame.Time.Seekable);
            MiniByline.Visibility = Show(frame.Caption.Artist.Length != 0);
            MiniHeading.Text = frame.State + frame.Rate;
            ChangeReading(MiniTitle, frame.Caption.Title);
            ChangeReading(MiniByline, frame.Caption.Artist);
        }
        finally
        {
            _miniBusy = false;
            if (_miniNeedsFrame && !_exiting && MiniExposed && App.Media.ShowByDefault)
                DispatcherQueue.TryEnqueue(() => { if (!_exiting && _miniNeedsFrame) _ = RefreshMiniAsync(); });
        }
    }

    private void MiniTransport_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && Enum.TryParse<PlayerCommand>(item.Tag?.ToString(), out var command))
            _ = App.Playback.SendAsync(command);
    }

    private void CycleMini_Click(object sender, RoutedEventArgs e) => CycleMini();

    private void CycleMini()
    {
        if (_restoreBounds == null) return;
        _miniMode = MiniLayout.Cycle(_miniMode, Studio.Catalog.Enabled("focus"));
        OpenMini();
        FocusMiniMode();
    }

    private void FocusMiniMode()
    {
        var target = _miniMode switch
        {
            2 => (Control)MiniFocusTab, 3 => MiniMediaTab, 1 => Transport, _ => MiniPowerTab
        };
        int mode = _miniMode;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_restoreBounds.HasValue && !_exiting && _miniMode == mode) target.Focus(FocusState.Keyboard);
        });
    }

    private void HideMiniTrack_Click(object sender, RoutedEventArgs e)
    {
        _miniMode = 0;
        OpenMini();
    }

    private void MiniVolume_Click(object sender, RoutedEventArgs e) =>
        DispatcherQueue.TryEnqueue(OpenVolume);

    private void MiniDiscover_Click(object sender, RoutedEventArgs e)
    {
        if (App.Core.SettingsIssue != 0) { ReviewDeviceFile(); return; }
        if (App.Core.ScanBusy) return;
        if (_retry.Waiting) { CancelRetry(); MiniReadings(); return; }
        if (App.Core.IsScannerRunning || App.Core.ScanStatus.Code != 0) SelectPage("Device");
        else ToggleScanning();
    }

    private void MessageStack_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_restoreBounds.HasValue || Math.Abs(e.NewSize.Height - e.PreviousSize.Height) < 1) return;
        ScheduleMiniResize();
    }

    private bool _resizePending;
    private void ScheduleMiniResize()
    {
        if (_resizePending) return;
        _resizePending = DispatcherQueue.TryEnqueue(() =>
        {
            _resizePending = false;
            if (!_exiting && _restoreBounds.HasValue &&
                AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
                ResizeMini();
        });
    }

    private void ResizeMini()
    {
        var scale = RootGrid.XamlRoot.RasterizationScale;
        var area = WorkArea(CurrentScreen);
        var layout = MiniLayout.For(_miniMode, App.Options, _customTitle);
        int space = (int)Math.Ceiling(Math.Min(MessageStack.ActualHeight, HeaderMessages.MaxHeight));
        var outer = AppWindow.Size;
        var client = AppWindow.ClientSize;
        var size = (layout with { Height = layout.Height + space }).AtScale(scale,
            area.Width - Math.Max(0, outer.Width - client.Width),
            area.Height - Math.Max(0, outer.Height - client.Height));
        if (_lastDocked is { } previous && !CurrentBounds.Near(previous)) _dockCorner = null;
        if (client.Width != size.Width || client.Height != size.Height)
            AppWindow.ResizeClient(new SizeInt32(size.Width, size.Height));
        PositionMini();
    }

    private void MiniPanel_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        MiniHeading.Visibility = Show(e.NewSize.Width >= 300);
        MiniPanel.Padding = e.NewSize.Width < 320 ? new Thickness(6, 6, 6, 6) : new Thickness(14, 6, 14, 6);
        MiniMediaFrame.Padding = e.NewSize.Width < 320 ? new Thickness(7, 6, 7, 6) : new Thickness(14, 8, 14, 8);
        MiniMedia.Spacing = e.NewSize.Height < 174 ? 3 : 6;
        MiniTitle.FontSize = e.NewSize.Width < 320 || e.NewSize.Height < 174 ? 16 : 18;
        MiniClock.FontSize = e.NewSize.Width < 300 ? 22 : 26;
        MiniPin.Visibility = Show(e.NewSize.Width >= 252);
        MiniTabs.Spacing = e.NewSize.Width < 260 ? 0 : 3;
        MiniHeader.ColumnSpacing = e.NewSize.Width < 342 ? 4 : 8;
        if (_miniCells == null || _miniMode != 0) return;
        foreach (var tile in _miniCells) tile.FitCompact(e.NewSize.Width, e.NewSize.Height);
    }

    private void MiniPinChanged(object sender, RoutedEventArgs args)
    {
        var text = MiniPin.IsChecked == true ? "取消窗口置顶" : "将窗口置顶";
        ToolTipService.SetToolTip(MiniPin, text);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(MiniPin, text);
        if (_restoreBounds.HasValue && !App.Options.StaticMini) MotionFx.Pop(MiniPin, 1.06f);
    }

    private void SyncMiniTabs()
    {
        string mode = _miniMode switch { 1 => "仅播放栏", 2 => "专注倒计时", 3 => "正在播放", _ => "电量速览" };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(MiniMenuButton, mode + "，更多迷你操作");
        ToolTipService.SetToolTip(MiniMenuButton, mode + "  ·  Ctrl+Shift+M 切换");
        MiniFocusTab.Visibility = Show(Studio.Catalog.Enabled("focus"));
        MiniPowerTab.IsChecked = _miniMode == 0;
        MiniFocusTab.IsChecked = _miniMode == 2;
        MiniMediaTab.IsChecked = _miniMode == 3;
        MiniHideMedia.Visibility = Show(_miniMode == 3);
        bool strip = _restoreBounds.HasValue && _miniMode == 1;
        // The OS enforces a minimum frame height. Share any surplus between both sides
        // of the transport rather than leaving the hidden navigation row above it.
        Grid.SetRow(BottomBar, strip ? 1 : 2);
        Grid.SetRowSpan(BottomBar, strip ? 2 : 1);
        MoreToggleMini.Visibility = Show(!strip);
        ExitStrip.Visibility = NextStripMode.Visibility = Show(strip);
        MoreToggleMini.Text = _restoreBounds.HasValue ? "恢复主窗口    Ctrl+M" : "切换迷你窗口    Ctrl+M";
    }

    private void MiniOpenPlayer_Click(object sender, RoutedEventArgs e)
    {
        if (Studio.Catalog.Enabled("player")) SelectPage("Player");
    }

    internal void OpenFocusMini()
    {
        if (!Studio.Catalog.Enabled("focus")) return;
        MiniView_Click(MiniFocusTab, new RoutedEventArgs());
        DispatcherQueue.TryEnqueue(() => { if (_restoreBounds.HasValue && _miniMode == 2) MiniHold.Focus(FocusState.Keyboard); });
    }

    private bool IsInMiniHeaderOrBody(DependencyObject element)
    {
        for (DependencyObject? node = element; node != null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
            if (ReferenceEquals(node, MiniPanel)) return true;
        return false;
    }

    private void MiniTab_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.KeyStatus.IsMenuKeyDown || sender is not FrameworkElement { Tag: string id } || !int.TryParse(id, out int from)) return;
        int mode = MiniLayout.Neighbor(from, e.Key switch
        {
            Windows.System.VirtualKey.Left => -1,
            Windows.System.VirtualKey.Right => 1,
            Windows.System.VirtualKey.Home => -2,
            Windows.System.VirtualKey.End => 2,
            _ => 0
        }, Studio.Catalog.Enabled("focus"));
        if (mode == from) return;
        e.Handled = true;
        _miniMode = mode;
        OpenMini();
        FocusMiniMode();
    }

    private void MiniSkipBreak_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Timer.Resting || !App.Timer.Active) return;
        App.Timer.SkipRest(Environment.TickCount64);
        MiniHold.Focus(FocusState.Keyboard);
    }

    private void MiniResumeWithoutWear_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Timer.Waiting || !App.Timer.Active) return;
        App.Timer.SetWearRequirement(false, Environment.TickCount64, false);
        MiniHold.Focus(FocusState.Keyboard);
    }

    private MediaTimeline _miniTimeline;
    private bool _remainingTime;

    private void MiniTimeSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (!MiniExposed || !App.Media.ShowByDefault || _miniTimeline.UntilEnd() == null) return;
        _remainingTime = !_remainingTime;
        ShowMiniTime();
        if (!App.Options.StaticMini) MotionFx.Arrive(MiniMediaTime, y: 4);
    }

    private void ShowMiniTime()
    {
        var time = _miniTimeline;
        var remaining = time.UntilEnd();
        bool showRemaining = _remainingTime && remaining.HasValue;
        string clock = !time.Available ? "" : showRemaining ? $"还需 {MediaTime.Format(remaining!.Value)}" :
            $"{MediaTime.Format(time.Position)} / {MediaTime.Format(time.Duration)}";
        MiniTimeSwitch.Visibility = Show(time.Available);
        MiniTimeSwitch.IsEnabled = remaining.HasValue;
        if (MiniMediaTime.Text == clock) return;
        MiniMediaTime.Text = clock;
        string help = clock + (!remaining.HasValue ? "" : showRemaining ? "，切换到已播放时间" : "，按当前速度查看剩余时间");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(MiniTimeSwitch, help);
        ToolTipService.SetToolTip(MiniTimeSwitch, clock.Length == 0 ? null : help);
    }
}
