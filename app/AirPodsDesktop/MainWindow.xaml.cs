using AirPodsDesktop.Services;
using AirPodsDesktop.Views;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Serilog;
using Windows.Graphics;

namespace AirPodsDesktop;

public sealed partial class MainWindow : Window
{
    private readonly BatteryAlerts _alerts = new();
    private bool _exiting;
    private bool _detect;
    private DispatcherTimer? _tickTimer;
    private readonly TrayIconService _tray = new();

    public MainWindow()
    {
        InitializeComponent();
        MotionFx.Connect(DispatcherQueue);
        MotionFx.AvailabilityChanged += AccessibilityChanged;
        SyncChrome();
        RootGrid.ActualThemeChanged += (_, _) => UpdateTitleColors();
        RootGrid.Loaded += (_, _) =>
        {
            var scale = RootGrid.XamlRoot.RasterizationScale;
            RootGrid.XamlRoot.Changed += (root, _) =>
            {
                UpdateCaptionInsets();
                if (root.RasterizationScale == scale) return;
                scale = root.RasterizationScale;
                if (_restoreBounds.HasValue) ScheduleMiniResize();
            };
        };
        Activated += (_, args) =>
        {
            WindowLabel.Opacity = args.WindowActivationState == WindowActivationState.Deactivated ? .65 : 1;
        };
        ApplyAppearance();
        MiniHeading.RegisterPropertyChangedCallback(TextBlock.TextProperty, (_, _) =>
            ToolTipService.SetToolTip(MiniHeading, MiniHeading.Text));
        App.OptionsChanged += ApplyAppearance;
        AppWindow.Changed += (_, args) =>
        {
            if ((args.DidVisibilityChange || args.DidPresenterChange) && AppWindow.IsVisible && _sleep != null)
                UpdateSleepControls();
            if ((args.DidVisibilityChange || args.DidPresenterChange || args.DidSizeChange) &&
                ContentFrame.Content is PlayerPage page)
                page.SetPlayerVisible(AppWindow.IsVisible && !_restoreBounds.HasValue &&
                    AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized });
            if ((args.DidSizeChange || args.DidPresenterChange) &&
                AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } &&
                NowPlayingPanel.IsOpen) NowPlayingPanel.Hide();
            if (args.DidVisibilityChange && !AppWindow.IsVisible && ContentFrame.Content is StylePage style)
                style.CancelThemePreview();
            if (args.DidVisibilityChange && !AppWindow.IsVisible)
            {
                if (NowPlayingPanel.IsOpen) NowPlayingPanel.Hide();
                MotionFx.Finish();
                _sleepEditor?.Hide();
            }
        };
        AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        RootGrid.Loaded += RootGrid_Loaded;
        AppWindow.Changed += (window, change) =>
        {
            if ((change.DidVisibilityChange || change.DidPresenterChange || change.DidSizeChange) &&
                _restoreBounds.HasValue && _miniMode == 3 && _miniExposed != MiniExposed)
            {
                _miniExposed = MiniExposed;
                _miniMedia.Clear();
                _miniVersion++;
                if (_miniExposed) _ = RefreshMiniAsync();
                else
                {
                    MiniTitle.Text = MiniByline.Text = MiniMediaTime.Text = "";
                    ToolTipService.SetToolTip(MiniMediaTime, null);
                    MiniPosition.Visibility = MiniSeekControls.Visibility = Visibility.Collapsed;
                }
            }
        };
        _mediaClock.Tick += async (_, _) => await RefreshMediaAsync();
        App.Playback.TrackInvalidated += OnTrackInvalidated;
        RootGrid.SizeChanged += (_, e) =>
        {
            UpdateTracks(e.NewSize.Width);
            BrandPanel.Visibility = e.NewSize.Height < 650 ? Visibility.Collapsed : Visibility.Visible;
            UpdateCaptionInsets();
        };
        Shortcut(Windows.System.VirtualKey.K, () =>
        {
            NavView.IsPaneOpen = true;
            DispatcherQueue.TryEnqueue(() => Search.Focus(FocusState.Keyboard));
        });
        Shortcut(Windows.System.VirtualKey.Number1, () => SelectPage("Device"));
        Shortcut(Windows.System.VirtualKey.Number2, () => SelectPage("Battery"));
        Shortcut(Windows.System.VirtualKey.Number3, () => SelectPage("Control"));
        Shortcut(Windows.System.VirtualKey.Number4, () => SelectPage("Logs"));
        Shortcut(Windows.System.VirtualKey.Number5, () => SelectPage("History"));
        Shortcut(Windows.System.VirtualKey.Number6, () => SelectPage("Studio"));
        Shortcut(Windows.System.VirtualKey.Number7, () => SelectPage("Style"));
        Shortcut(Windows.System.VirtualKey.Left, GoBack, Windows.System.VirtualKeyModifiers.Menu);
        Shortcut(Windows.System.VirtualKey.Right, GoForward, Windows.System.VirtualKeyModifiers.Menu);
        NavView.DisplayModeChanged += (_, _) => UpdatePageInsets();

        App.Core.StateUpdated += OnStateUpdated;
        App.Core.LidToggled += OnLidToggled;
        _detect = App.Core.GetSettings().AutomaticEarDetection;
        App.Core.LowBattery += OnLowBattery;
        App.Core.Lost += (_, _) => OnStateUpdated(this, null);
        WireScanner();
        App.Core.SettingsAvailabilityChanged += UpdateSettingsIssue;
        App.Playback.Notice += message =>
        {
            MediaError.Message = message;
            MediaError.IsOpen = message.Length != 0;
        };
        // Wire tray
        _tray.Initialize();
        _tray.OpenRequested += (_, _) => RestoreWindow();
        _tray.ScanRequested += (_, _) => ToggleScanning();
        _tray.RetryCancelled += (_, _) => CancelRetry();
        _tray.PreviousRequested += (_, _) => _ = App.Playback.SendAsync(PlayerCommand.Previous);
        _tray.NextRequested += (_, _) => _ = App.Playback.SendAsync(PlayerCommand.Next);
        _tray.MiniRequested += (_, _) => { RestoreWindow(); ToggleMini(); };
        _tray.ControlsRequested += (_, _) => { RestoreWindow(); SelectPage("Control"); };
        _tray.SettingsRequested += (_, _) => { RestoreWindow(); SelectPage("Battery"); };
        _tray.ExitRequested += (_, _) => { _exiting = true; Close(); };
        AppWindow.Closing += (_, args) =>
        {
            if (App.Options.WindowSize == 3 && RootGrid.XamlRoot is { } root &&
                (_restoreBounds.HasValue || AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored }))
            {
                try
                {
                    var saved = _restoreBounds ?? CurrentBounds;
                    var scale = _restoreBounds.HasValue ? _restoreScale : root.RasterizationScale;
                    var updated = App.Options with
                    {
                        Width = (int)Math.Round(saved.Width / scale),
                        Height = (int)Math.Round(saved.Height / scale)
                    };
                    if (updated != App.Options) App.SaveOptions(updated);
                }
                catch (Exception ex) { Log.Warning(ex, "Failed to save window size"); }
            }
            if (!_exiting && App.Options.CloseToTray && _tray.IsAvailable)
            {
                args.Cancel = true;
                AppWindow.Hide();
            }
        };
        Closed += (_, _) =>
        {
            App.OptionsChanged -= ApplyAppearance;
            MotionFx.AvailabilityChanged -= AccessibilityChanged;
            MotionFx.Disconnect();
            RetryWindowClosed();
            _tickTimer?.Stop();
            _sleepGeneration++;
            _sleep = null;
            App.Timer.Finished -= TimerFinished;
            App.Timer.Changed -= TimerChanged;
            _mediaClock.Stop();
            App.Playback.TrackInvalidated -= OnTrackInvalidated;
            _miniMedia.Clear();
            _panelMedia.Clear();
            App.Playback.StopListening();
            App.Playback.Reset();
            App.Core.Dispose();
            _tray.Dispose();
            Log.CloseAndFlush();
        };
        _tray.PauseRequested += (_, _) => App.Core.MediaPause();
        _tray.PlayRequested += (_, _) => App.Core.MediaPlay();
        _tray.EarDetectionToggled += (_, on) =>
        {
            var s = App.Core.GetSettings();
            try { App.Core.SetSettings(s with { AutomaticEarDetection = on }); }
            catch (IOException error)
            {
                _tray.EarDetectionChecked = s.AutomaticEarDetection;
                if (AppWindow.IsVisible || !_tray.Notify("入耳检测未更改", error.Message))
                    ShowSettingsError(error.Message);
            }
        };
        _tray.EarDetectionChecked = App.Core.GetSettings().AutomaticEarDetection;
        App.Core.SettingsChanged += (_, settings) =>
        {
            if (_detect != settings.AutomaticEarDetection) App.Playback.Reset();
            _detect = _tray.EarDetectionChecked = settings.AutomaticEarDetection;
            UpdatePlaybackObserver();
        };

        UpdateScanButton();
        Shortcut(Windows.System.VirtualKey.V, OpenVolume, Windows.System.VirtualKeyModifiers.Control | Windows.System.VirtualKeyModifiers.Menu);
        Shortcut(Windows.System.VirtualKey.B, ToggleScanning);
        Shortcut(Windows.System.VirtualKey.P, OpenCommands, Windows.System.VirtualKeyModifiers.Control | Windows.System.VirtualKeyModifiers.Shift);
        Shortcut(Windows.System.VirtualKey.T, OpenSleepEditor, Windows.System.VirtualKeyModifiers.Control | Windows.System.VirtualKeyModifiers.Shift);
        Shortcut(Windows.System.VirtualKey.J, () => SelectPage("Focus"));
        Shortcut(Windows.System.VirtualKey.H, HideMedia,
            Windows.System.VirtualKeyModifiers.Control | Windows.System.VirtualKeyModifiers.Shift);
        Shortcut(Windows.System.VirtualKey.H, HideToTray);
        Shortcut(Windows.System.VirtualKey.M, ToggleMini);
        Shortcut(Windows.System.VirtualKey.M, CycleMini, Windows.System.VirtualKeyModifiers.Control | Windows.System.VirtualKeyModifiers.Shift);
        var escape = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = Windows.System.VirtualKey.Escape };
        escape.Invoked += (_, args) =>
        {
            if (_restoreBounds == null || Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(RootGrid.XamlRoot).Count > 0) return;
            args.Handled = true;
            ToggleMini();
        };
        RootGrid.KeyboardAccelerators.Add(escape);
        Shortcut(Windows.System.VirtualKey.I, () => NowPlaying_Click(this, new RoutedEventArgs()));
        Shortcut(Windows.System.VirtualKey.P, () => _ = App.Playback.SendAsync(PlayerCommand.Toggle));
        Shortcut(Windows.System.VirtualKey.F1, ShowHelp, Windows.System.VirtualKeyModifiers.None);
        SelectPage(App.Options.StartPage switch
        {
            1 => "Battery", 2 => "Control", 3 => "History", 4 => "Studio", 5 => "Logs", _ => "Device"
        });
        ContentFrame.Navigated += (_, args) =>
        {
            UpdateHistoryButtons();
            MotionFx.PageEntry(ContentFrame, args.NavigationMode == Microsoft.UI.Xaml.Navigation.NavigationMode.Back);
        };
        UpdateHistoryButtons();

        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tickTimer.Tick += OnSecond;
        App.Timer.Finished += TimerFinished;
        App.Timer.Changed += TimerChanged;
        _tickTimer.Start();

        UpdateTrayTooltip(App.Core.GetState());

    }

    internal bool FocusWorn => _stripInfo?.IsAnyInEar == true && App.Core.IsScannerRunning;

    private void OnSecond(object? sender, object e)
    {
        if (_exiting) return;
        App.Core.Tick();
        App.History.Sample(DateTimeOffset.Now, Studio.Catalog.NeedsSamples);
        CheckRetry();
        CheckResume();
        CheckSleep();
        if (_miniMode == 3 && _restoreBounds.HasValue) _ = RefreshMiniAsync();
        App.Timer.Tick(Environment.TickCount64, FocusWorn);
        if (!_restoreBounds.HasValue && AppWindow.IsVisible && ContentFrame.Content is FocusPage focus)
            focus.RefreshReviewTime();
        ExpireNotice();
    }

    /// <summary>Forward Win32 tray messages if a message window is used.</summary>
    public void OnTrayMessage(uint msg, IntPtr lParam) => _tray.HandleCallback(msg, lParam);

    private void RootGrid_Loaded(object sender, RoutedEventArgs e)
    {
        RootGrid.Loaded -= RootGrid_Loaded;
        UpdatePlaybackObserver();
        // XAML uses effective pixels; AppWindow sizes use physical pixels.
        var scale = RootGrid.XamlRoot.RasterizationScale;
        var workArea = WorkArea(CurrentScreen);
        var (width, height) = App.Options.WindowSize switch
        {
            1 => (760, 560), 2 => (1180, 800),
            3 when App.Options.Width >= 400 && App.Options.Height >= 320 => (App.Options.Width, App.Options.Height),
            _ => (1032, 732)
        };
        var initial = CurrentBounds with
        {
            Width = (int)Math.Round(width * scale),
            Height = (int)Math.Round(height * scale)
        };
        Place(initial.Inside(workArea));
        if (App.Options.DefaultPin && AppWindow.Presenter is OverlappedPresenter presenter)
            presenter.IsAlwaysOnTop = PinWindow.IsChecked = true;
        UpdatePageInsets();
    }

    private void UpdatePageInsets()
    {
        // Minimal navigation overlays its menu button above the page.
        ContentFrame.Margin = new Thickness(0,
            NavView.DisplayMode == NavigationViewDisplayMode.Minimal ? 32 : 0, 0, 0);
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem item)
        {
            var tag = item.Tag as string;
            var label = item.Content?.ToString() ?? "";
            WindowLabel.Text = "AirPods Desktop   /   " + label;
            Title = label + " · AirPods Desktop";
            MotionFx.Fade(WindowLabel, .65f);
            var page = tag switch
            {
                "Device" => typeof(DevicePage),
                "Battery" => typeof(BatteryPage),
                "Control" => typeof(ControlPage),
                "History" => typeof(HistoryPage),
                "Studio" => typeof(StudioPage),
                "Style" => typeof(StylePage),
                "Components" => typeof(ComponentsPage),
                "Player" => typeof(PlayerPage),
                "Focus" => typeof(FocusPage),
                "Logs" => typeof(LogsPage),
                _ => typeof(DevicePage),
            };
            if (ContentFrame.CurrentSourcePageType != page)
            {
                ContentFrame.Navigate(page, null, new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo());
                if (ContentFrame.BackStack.Count > 24) ContentFrame.BackStack.RemoveAt(0);
            }
        }
    }

    private void NavView_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (sender.DisplayMode != NavigationViewDisplayMode.Expanded)
        {
            sender.IsPaneOpen = false;
        }
    }

    private void OnStateUpdated(object? sender, DeviceInfo? info)
    {
        if (info != null)
        {
            CancelNotice(NoticeKind.Lost);
            if (!info.IsAnyInEar) CancelNotice(NoticeKind.Break);
        }
        else
        {
            CancelNotice(NoticeKind.LowBattery);
            CancelNotice(NoticeKind.Charge);
            CancelNotice(NoticeKind.Lid);
            CancelNotice(NoticeKind.Break);
        }
        if (App.Core.Rebinding) _alerts.Reset();
        else if (info == null) _alerts.StopCharging();
        if (info == null && !App.Core.Rebinding && App.Options.LostAlert && _stripInfo?.IsAnyInEar == true && App.Core.IsScannerRunning)
            Notify(NoticeKind.Lost, "暂时失去耳机信号", "已停止接收电量广播，请检查蓝牙和扫描范围。");
        App.Playback.Observe(info, _detect && !App.Core.Picking && App.Core.IsScannerRunning);
        if (info != null && Studio.Catalog.Enabled("notices") && _alerts.Check(info, App.Options) is { } warning)
            Notify(NoticeKind.LowBattery, "电量偏低", warning);
        if (info != null && Studio.Catalog.Enabled("notices") && App.Options.FullAlert && _alerts.FullyCharged(info, App.Options.ChargeGoal))
            Notify(NoticeKind.Charge, App.Options.ChargeGoal == 100 ? "双耳已充满" : "已达到目标电量",
                $"左耳和右耳均已达到 {App.Options.ChargeGoal}%。");
        App.History.Observe(info, DateTimeOffset.Now);
        UpdateTrayTooltip(info);
    }

    private void UpdateTrayTooltip(DeviceInfo? info, bool force = false)
    {
        if (!force && _stripInfo is { } last && info is not null && last.Model == info.Model &&
            last.Left == info.Left && last.Right == info.Right && last.Case == info.Case &&
            _stripScanning == App.Core.IsScannerRunning) return;
        _stripInfo = info;
        App.Timer.ObserveWear(Environment.TickCount64, FocusWorn);
        CancelResume.Visibility = _scanPause.Active ? Visibility.Visible : Visibility.Collapsed;
        MiniReadings();
        _stripScanning = App.Core.IsScannerRunning;
        var label = info?.ModelName ?? (App.Core.IsScannerRunning ? "正在寻找耳机" :
            App.Core.ScanStatus.Code != 0 ? "扫描中断" : "扫描已暂停");
        if (NavStatus.Text != label) NavStatus.Text = label;
        StripName.Text = label;
        DeviceGlyph.Glyph = info == null ? App.Core.IsScannerRunning ? "\uE702" : "\uE769" :
            info.Left.IsCharging || info.Right.IsCharging || info.Case.IsCharging ? "\uE945" : "\uE7F6";
        StripStatus.Text = _scanPause.Active ? $"将在 {DateTimeOffset.Now.Add(_scanPause.Remaining(Environment.TickCount64)):HH:mm} 恢复扫描" : info is null ? App.Core.ScanStatus.Code != 0 ? App.Core.ScanStatus.Message :
            App.Core.IsScannerRunning ? "打开充电盒或戴上耳机" : "按 Ctrl+B 开始扫描" :
            App.Options.StripDetail switch
            {
                1 => info.IsBothInEar ? "双耳佩戴" : info.Left.IsInEar ? "左耳佩戴" : info.Right.IsInEar ? "右耳佩戴" : "未佩戴",
                2 when info.Left.IsAvailable && info.Right.IsAvailable => $"较低电量 {Math.Min(info.Left.Percent, info.Right.Percent)}%",
                _ => $"左 {info.Left.Display}    右 {info.Right.Display}    盒 {info.Case.Display}"
            };
        var deviceSummary = StripStatus.Visibility == Visibility.Visible ? $"{label}，{StripStatus.Text}" : label;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(StripDevice, $"查看设备，{deviceSummary}");
        ToolTipService.SetToolTip(StripDevice, deviceSummary);
        if (info is null)
        {
            if (_scanPause.Active) UpdateScanButton();
            else if (_retry.Waiting)
                _tray.SetTooltip($"AirPodsDesktop — 扫描中断，将自动重试（{_retry.Attempts + 1}/3）");
            else _tray.SetTooltip("AirPodsDesktop — " + (App.Core.ScanStatus.Code != 0 ? App.Core.ScanStatus.Message : label));
            return;
        }
        _tray.SetTooltip(
            $"{info.ModelName}  左 {info.Left.Display}  右 {info.Right.Display}  盒 {info.Case.Display}");
    }

    private void OnLidToggled(object? sender, bool opened)
    {
        if (!opened) CancelNotice(NoticeKind.Lid);
        Log.Information("Lid {State}", opened ? "opened" : "closed");
        if (opened)
        {
            var settings = App.Core.GetSettings();
            if (settings.ShowPopupOnConnect)
            {
                _ = DispatcherQueue.TryEnqueue(() =>
                {
                    if (!_exiting && App.Core.IsScannerRunning && App.Core.GetState() is { Case.IsLidOpened: true } info)
                        Notify(NoticeKind.Lid, info.ModelName, $"左 {info.Left.Display}   右 {info.Right.Display}   盒 {info.Case.Display}");
                });
            }
        }
    }

    private void OnLowBattery(object? sender, DeviceInfo? info)
    {
        if (info is null) return;
        Log.Warning("Low battery: L={L} R={R}", info.Left.Display, info.Right.Display);
    }

    private void Battery_Click(object sender, RoutedEventArgs e) => ShowBatteryPopup();

    private async void ShowBatteryPopup()
    {
        try
        {
            var dialog = new BatteryPopup { RequestedTheme = RootGrid.ActualTheme };
            dialog.XamlRoot = ContentFrame.XamlRoot;
            await dialog.ShowAsync();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to show battery popup");
        }
    }

    private void NavView_BackRequested(NavigationView sender, NavigationViewBackRequestedEventArgs args)
        => GoBack();

    private void GoBack()
    {
        if (!ContentFrame.CanGoBack) return;
        ContentFrame.GoBack(new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo());
        SelectPage(ContentFrame.CurrentSourcePageType.Name.Replace("Page", ""));
    }

    internal void SelectPage(string tag)
    {
        if (tag == "Focus" && !Studio.Catalog.Enabled("focus")) tag = "Components";
        if (tag == "Player" && !Studio.Catalog.Enabled("player")) tag = "Components";
        if (_restoreBounds != null) ToggleMini();
        var item = NavView.MenuItems.Concat(NavView.FooterMenuItems)
            .OfType<NavigationViewItem>().FirstOrDefault(i => i.Tag as string == tag);
        if (item != null) NavView.SelectedItem = item;
        if (NavView.DisplayMode != NavigationViewDisplayMode.Expanded) NavView.IsPaneOpen = false;
    }

    private void Shortcut(Windows.System.VirtualKey key, Action run,
        Windows.System.VirtualKeyModifiers modifiers = Windows.System.VirtualKeyModifiers.Control)
    {
        var shortcut = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = key, Modifiers = modifiers };
        shortcut.Invoked += (_, args) => { args.Handled = true; run(); };
        RootGrid.KeyboardAccelerators.Add(shortcut);
    }

    private readonly Dictionary<string, string> _destinations = new()
    {
        ["个性化 · 外观与布局"] = "Style",
        ["组件 · 管理功能"] = "Components",
        ["播放器"] = "Player",
        ["专注聆听"] = "Focus",
        ["记录 · 本次使用"] = "History",
        ["设备 · 电量与信号"] = "Device", ["扫描 · 广播地址"] = "Device",
        ["偏好 · 主题与自启动"] = "Battery", ["偏好 · 入耳检测"] = "Battery",
        ["偏好 · 开盖提醒"] = "Battery", ["控制 · 降噪与通透"] = "Control",
        ["控制 · 对话感知"] = "Control", ["诊断 · 运行日志"] = "Logs"
    };

    internal void OpenTool(Studio.ToolTarget target)
    {
        SelectPage("Studio");
        if (ContentFrame.Content is StudioPage page) page.Open(target);
        else DispatcherQueue.TryEnqueue(() => (ContentFrame.Content as StudioPage)?.Open(target));
    }

    private IEnumerable<string> Targets(string input)
    {
        var query = input.Trim();
        if (query.Length == 0) return [];
        var pages = _destinations.Keys.Where(k => k.Contains(query, StringComparison.OrdinalIgnoreCase));
        var tools = Studio.ToolIndex.Filter(Studio.Catalog.Items, Studio.ToolIndex.All, query,
            App.Options.PinnedTools, [], false, false);
        return pages.Concat(tools.Select(t => t.Key));
    }

    private void Search_Changed(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            sender.ItemsSource = Targets(sender.Text).Take(12).ToArray();
    }

    private void Search_Submitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (string.IsNullOrWhiteSpace(args.QueryText)) return;
        var match = args.ChosenSuggestion as string ?? Targets(args.QueryText).FirstOrDefault();
        if (match == null) return;
        sender.Text = "";
        if (!_destinations.TryGetValue(match, out var tag))
        {
            OpenTool(new(Key: match));
            return;
        }
        SelectPage(tag);
    }

    private DeviceInfo? _stripInfo;
    private bool _stripScanning;
    private void Home_Click(object sender, RoutedEventArgs e) => SelectPage("Device");

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter)
            presenter.IsAlwaysOnTop = PinWindow.IsChecked;
        MiniPin.IsChecked = PinWindow.IsChecked;
    }

    private double _restoreScale;
    private bool _wasMaximized;
    private WindowRect? _restoreBounds;
    private void Compact_Click(object sender, RoutedEventArgs e) => ToggleMini();
    private void ToggleMini()
    {
        if (AppWindow.Presenter is not OverlappedPresenter presenter) return;
        if (_restoreBounds is { } saved)
        {
            _restoreBounds = null;
            _lastDocked = null;
            _dockCorner = null;
            SyncMiniTabs();
            if (Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(RootGrid.XamlRoot) is Control focused &&
                focused.FocusState == FocusState.Keyboard && IsInMiniHeaderOrBody(focused))
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (!_restoreBounds.HasValue && !_exiting) Transport.Focus(FocusState.Keyboard);
                });
            HeaderMessages.MaxHeight = double.PositiveInfinity;
            _miniMedia.Clear();
            _miniVersion++;
            MiniTitle.Text = MiniByline.Text = MiniMediaTime.Text = "";
            ToolTipService.SetToolTip(MiniMediaTime, null);
            ClearMiniCells();
            MiniPanel.Visibility = Visibility.Collapsed;
            NavView.Visibility = Visibility.Visible;
            if (ContentFrame.Content is PlayerPage page) page.SetPlayerVisible(true);
            UpdateCaptionInsets();
            RestoreBounds(saved);
            if (_wasMaximized) presenter.Maximize();
            if (!App.Options.StaticMini) MotionFx.Arrive(NavView, y: 10);
            return;
        }
        _wasMaximized = presenter.State == OverlappedPresenterState.Maximized;
        if (_wasMaximized) presenter.Restore();
        _miniMode = _nextMiniMode ?? Math.Clamp(App.Options.MiniView, 0, 3);
        _nextMiniMode = null;
        _restoreBounds = CurrentBounds;
        _restoreScale = RootGrid.XamlRoot.RasterizationScale;
        NavView.Visibility = Visibility.Collapsed;
        OpenMini();
    }

    private void Help_Click(object sender, RoutedEventArgs e) => ShowHelp();

    private async void ShowHelp()
    {
        if (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(RootGrid.XamlRoot)
            .Any(p => p.Child is ContentDialog)) return;
        try
        {
            await new ContentDialog
            {
                XamlRoot = RootGrid.XamlRoot,
                RequestedTheme = RootGrid.ActualTheme,
                Title = "键盘快捷键",
                Content = "Ctrl+Shift+P    快速命令\nCtrl+K    搜索功能\nCtrl+Shift+T    睡眠定时\nCtrl+J    专注聆听\nCtrl+1    我的设备\nCtrl+2    电量与偏好\nCtrl+3    耳机控制\nCtrl+4    诊断日志\nCtrl+5    本次使用\nCtrl+6    工具库\nCtrl+7    个性化\nAlt+←    返回上一页\nAlt+→    前进\nCtrl+B    切换扫描\nCtrl+H    隐藏到托盘\nCtrl+Shift+H    本次隐藏所有曲目\nCtrl+M    迷你窗口\nCtrl+Shift+M    切换迷你视图\nEsc    还原主界面\nCtrl+P    播放或暂停\nCtrl+I    正在播放\nF1           显示此帮助",
                CloseButtonText = "关闭"
            }.ShowAsync();
        }
        catch (Exception ex) { Log.Warning(ex, "Shortcut dialog unavailable"); }
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: string theme }) return;
        try { App.Core.SetTheme(theme); }
        catch (IOException error) { ShowSettingsError(error.Message); }
    }

    private async void Copy_Click(object sender, RoutedEventArgs e)
    {
        var summary = _stripInfo is null ? "暂时没有设备数据" : $"{StripName.Text} · {StripStatus.Text}";
        try
        {
            if (_stripInfo != null)
            {
                var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
                data.SetText(summary);
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
                summary = "已复制电量摘要";
            }
        }
        catch (Exception ex) { Log.Warning(ex, "Clipboard unavailable"); summary = "无法访问剪贴板"; }

        var tip = new Flyout { Content = new TextBlock { Text = summary } };
        tip.ShowAt(MoreButton);
        await Task.Delay(1800);
        tip.Hide();
    }

    private void RestoreWindow()
    {
        AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
            presenter.Restore();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
        {
            var current = CurrentBounds;
            var area = WorkArea(CurrentScreen);
            if (!current.TitleVisible(area)) Place(current.Inside(area));
        }
        Activate();
    }

    private void Hide_Click(object sender, RoutedEventArgs e) => HideToTray();
    internal void HideToTray()
    {
        if (_tray.IsAvailable) AppWindow.Hide();
        else
        {
            MediaError.Message = "系统托盘不可用，窗口仍保持打开。";
            MediaError.IsOpen = true;
        }
    }

    private void TimerFinished(ListeningTimer.Boundary finished)
    {
        if (finished.WasResting)
        {
            if (!App.Timer.Quiet) Notify(NoticeKind.Focus, "休息结束",
                App.Timer.Waiting ? "戴上耳机后开始下一轮专注。" : "下一轮专注已开始。");
            return;
        }
        if (App.Timer.PauseMedia) _ = App.Playback.SendAsync(PlayerCommand.Pause);
        if (App.Timer.Quiet) return;
        if (finished.Complete)
            Notify(NoticeKind.Focus, "专注计划完成", $"已完成 {finished.Rounds} 轮，休息一下吧。");
        else if (App.Timer.Resting)
            Notify(NoticeKind.Focus, $"第 {finished.Round} 轮完成", $"现在休息 {App.Timer.RestMinutes} 分钟。");
        else Notify(NoticeKind.Focus, $"第 {finished.Round} 轮完成", "下一轮专注已开始。");
    }

    private void TimerChanged()
    {
        MiniFocusTick();
        var t = App.Timer;
        FocusNav.Content = !t.Active ? "专注聆听" :
            (t.Paused ? "暂停  " : t.Waiting ? "等待  " : t.Resting ? "休息  " : "专注  ") + t.Clock;
    }

    private void ShowSettingsError(string message)
    {
        MediaError.Message = message;
        MediaError.IsOpen = true;
    }
}
