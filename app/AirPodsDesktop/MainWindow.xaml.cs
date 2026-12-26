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
        SyncChrome();
        RootGrid.ActualThemeChanged += (_, _) => UpdateTitleColors();
        RootGrid.Loaded += (_, _) => RootGrid.XamlRoot.Changed += (_, _) => UpdateCaptionInsets();
        Activated += (_, args) =>
        {
            WindowLabel.Opacity = args.WindowActivationState == WindowActivationState.Deactivated ? .65 : 1;
        };
        ApplyAppearance();
        App.OptionsChanged += ApplyAppearance;
        AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        RootGrid.Loaded += RootGrid_Loaded;
        AppWindow.Changed += (window, change) =>
        {
            if (change.DidVisibilityChange && _restoreSize.HasValue && _miniMode == 3)
            {
                _miniVersion++;
                if (AppWindow.IsVisible) _ = RefreshMiniAsync();
                else { MiniTitle.Text = MiniByline.Text = ""; MiniPosition.Visibility = Visibility.Collapsed; }
            }
        };
        _mediaClock.Tick += async (_, _) => await RefreshMediaAsync();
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
        App.Core.ScanRequested += () =>
        {
            _scanPause.Cancel();
            UpdateTrayTooltip(null, force: true);
        };
        App.Core.ScannerFailed += (_, _) =>
        {
            ScanError.Message = App.Core.ScanStatus.Message;
            Log.Warning("Bluetooth scanner stopped with code {Code}", App.Core.ScanStatus.Code);
            UpdateTrayTooltip(null, force: true);
            var issue = App.Core.ScanStatus;
            ScanRepair.Content = issue.Code == 8 ? "检查权限" : issue.SettingsPage != null ? "蓝牙设置" : "重试";
            ScanRepair.Visibility = issue.CanRetry ? Visibility.Visible : Visibility.Collapsed;
            ScanError.IsOpen = true;
        };
        App.Playback.Notice += message =>
        {
            MediaError.Message = message;
            MediaError.IsOpen = message.Length != 0;
        };
        App.Core.ScannerStatusChanged += (_, started) =>
        {
            if (started) { _scanPause.Cancel(); ScanError.IsOpen = false; }
            if (!started)
            {
                App.Playback.Reset();
                App.History.Suspend(DateTimeOffset.Now);
            }
            UpdateScanButton();
            UpdateTrayTooltip(App.Core.GetState());
            Log.Information("Scanner {State}", started ? "started" : "stopped");
        };

        // Wire tray
        _tray.Initialize();
        _tray.OpenRequested += (_, _) => RestoreWindow();
        _tray.ScanRequested += (_, _) => ToggleScanning();
        _tray.PreviousRequested += (_, _) => _ = App.Playback.SendAsync(PlayerCommand.Previous);
        _tray.NextRequested += (_, _) => _ = App.Playback.SendAsync(PlayerCommand.Next);
        _tray.MiniRequested += (_, _) => { RestoreWindow(); ToggleMini(); };
        _tray.ControlsRequested += (_, _) => { RestoreWindow(); SelectPage("Control"); };
        _tray.SettingsRequested += (_, _) => { RestoreWindow(); SelectPage("Battery"); };
        _tray.ExitRequested += (_, _) => { _exiting = true; Close(); };
        AppWindow.Closing += (_, args) =>
        {
            if (App.Options.WindowSize == 3 && _restoreSize == null && RootGrid.XamlRoot is { } root &&
                AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
            {
                try
                {
                    App.SaveOptions(App.Options with
                    {
                        Width = (int)(AppWindow.Size.Width / root.RasterizationScale),
                        Height = (int)(AppWindow.Size.Height / root.RasterizationScale)
                    });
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
            _tickTimer?.Stop();
            App.Timer.Finished -= TimerFinished;
            App.Timer.Changed -= TimerChanged;
            _mediaClock.Stop();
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
            App.Core.SetSettings(s with { AutomaticEarDetection = on });
        };
        _tray.EarDetectionChecked = App.Core.GetSettings().AutomaticEarDetection;
        App.Core.SettingsChanged += (_, settings) =>
        {
            if (_detect != settings.AutomaticEarDetection) App.Playback.Reset();
            _detect = _tray.EarDetectionChecked = settings.AutomaticEarDetection;
        };

        UpdateScanButton();
        Shortcut(Windows.System.VirtualKey.B, ToggleScanning);
        Shortcut(Windows.System.VirtualKey.P, OpenCommands, Windows.System.VirtualKeyModifiers.Control | Windows.System.VirtualKeyModifiers.Shift);
        Shortcut(Windows.System.VirtualKey.J, () => SelectPage("Focus"));
        Shortcut(Windows.System.VirtualKey.H, HideToTray);
        Shortcut(Windows.System.VirtualKey.M, ToggleMini);
        Shortcut(Windows.System.VirtualKey.M, CycleMini, Windows.System.VirtualKeyModifiers.Control | Windows.System.VirtualKeyModifiers.Shift);
        var escape = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = Windows.System.VirtualKey.Escape };
        escape.Invoked += (_, args) =>
        {
            if (_restoreSize == null || Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(RootGrid.XamlRoot).Count > 0) return;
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
        ContentFrame.Navigated += (_, _) => UpdateHistoryButtons();
        UpdateHistoryButtons();

        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tickTimer.Tick += (_, _) => { App.Core.Tick(); App.History.Sample(DateTimeOffset.Now, Studio.Catalog.NeedsSamples); CheckResume(); CheckSleep(); if (_miniMode == 3 && _restoreSize.HasValue) _ = RefreshMiniAsync(); App.Timer.Tick(Environment.TickCount64, _stripInfo?.IsAnyInEar == true && App.Core.IsScannerRunning); ExpireNotice(); };
        App.Timer.Finished += TimerFinished;
        App.Timer.Changed += TimerChanged;
        _tickTimer.Start();

        UpdateTrayTooltip(App.Core.GetState());

    }

    /// <summary>Forward Win32 tray messages if a message window is used.</summary>
    public void OnTrayMessage(uint msg, IntPtr lParam) => _tray.HandleCallback(msg, lParam);

    private void RootGrid_Loaded(object sender, RoutedEventArgs e)
    {
        RootGrid.Loaded -= RootGrid_Loaded;
        UpdatePlaybackObserver();
        // XAML uses effective pixels; AppWindow sizes use physical pixels.
        var scale = RootGrid.XamlRoot.RasterizationScale;
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var (width, height) = App.Options.WindowSize switch
        {
            1 => (760, 560), 2 => (1180, 800),
            3 when App.Options.Width >= 400 && App.Options.Height >= 320 => (App.Options.Width, App.Options.Height),
            _ => (1032, 732)
        };
        AppWindow.Resize(new SizeInt32(
            Math.Min((int)Math.Round(width * scale), workArea.Width),
            Math.Min((int)Math.Round(height * scale), workArea.Height)));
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
                Microsoft.UI.Xaml.Media.Animation.NavigationTransitionInfo transition = App.Options.Motion switch
                {
                    3 => new Microsoft.UI.Xaml.Media.Animation.SlideNavigationTransitionInfo
                    { Effect = Microsoft.UI.Xaml.Media.Animation.SlideNavigationTransitionEffect.FromRight },
                    2 => new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo(),
                    1 => new Microsoft.UI.Xaml.Media.Animation.EntranceNavigationTransitionInfo(),
                    _ => new Microsoft.UI.Xaml.Media.Animation.SlideNavigationTransitionInfo
                    { Effect = Microsoft.UI.Xaml.Media.Animation.SlideNavigationTransitionEffect.FromBottom }
                };
                if (!MotionFx.Enabled) transition = new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo();
                ContentFrame.Navigate(page, null, transition);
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
        if (info == null && !App.Core.Rebinding && App.Options.LostAlert && _stripInfo?.IsAnyInEar == true && App.Core.IsScannerRunning)
            Notify("暂时失去耳机信号", "已停止接收电量广播，请检查蓝牙和扫描范围。");
        App.Playback.Observe(info, _detect && App.Core.IsScannerRunning);
        if (info != null && _alerts.Check(info, App.Options) is { } warning)
            Notify("电量偏低", warning);
        if (info != null && App.Options.FullAlert && _alerts.FullyCharged(info))
            Notify("双耳已充满", "左耳和右耳均已达到 100%。");
        App.History.Observe(info, DateTimeOffset.Now);
        UpdateTrayTooltip(info);
    }

    private void UpdateTrayTooltip(DeviceInfo? info, bool force = false)
    {
        if (!force && _stripInfo is { } last && info is not null && last.Model == info.Model &&
            last.Left == info.Left && last.Right == info.Right && last.Case == info.Case &&
            _stripScanning == App.Core.IsScannerRunning) return;
        _stripInfo = info;
        CancelResume.Visibility = _scanPause.Active ? Visibility.Visible : Visibility.Collapsed;
        MiniReadings();
        _stripScanning = App.Core.IsScannerRunning;
        var label = info?.ModelName ?? (App.Core.IsScannerRunning ? "正在寻找耳机" :
            App.Core.ScanStatus.Code != 0 ? "扫描中断" : "扫描已暂停");
        if (NavStatus.Text != label) NavStatus.Text = label;
        StripName.Text = label;
        StripStatus.Text = _scanPause.Active ? $"将在 {DateTimeOffset.Now.Add(_scanPause.Remaining(Environment.TickCount64)):HH:mm} 恢复扫描" : info is null ? App.Core.ScanStatus.Code != 0 ? App.Core.ScanStatus.Message :
            App.Core.IsScannerRunning ? "打开充电盒或戴上耳机" : "按 Ctrl+B 开始扫描" :
            App.Options.StripDetail switch
            {
                1 => info.IsBothInEar ? "双耳佩戴" : info.Left.IsInEar ? "左耳佩戴" : info.Right.IsInEar ? "右耳佩戴" : "未佩戴",
                2 when info.Left.IsAvailable && info.Right.IsAvailable => $"较低电量 {Math.Min(info.Left.Percent, info.Right.Percent)}%",
                _ => $"左 {info.Left.Display}    右 {info.Right.Display}    盒 {info.Case.Display}"
            };
        if (info is null)
        {
            if (_scanPause.Active) UpdateScanButton();
            else _tray.SetTooltip("AirPodsDesktop — " + (App.Core.ScanStatus.Code != 0 ? App.Core.ScanStatus.Message : label));
            return;
        }
        _tray.SetTooltip(
            $"{info.ModelName}  左 {info.Left.Display}  右 {info.Right.Display}  盒 {info.Case.Display}");
    }

    private DateTimeOffset _hideNotice;
    private void Notify(string title, string detail)
    {
        if (!Studio.Catalog.Enabled("notices")) return;
        if (_mutedUntil > DateTimeOffset.Now) return;
        if (App.Options.QuietNight && DateTime.Now.Hour is >= 22 or < 8) return;
        if ((!AppWindow.IsVisible || AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized })
            && _tray.Notify(title, detail)) return;
        BatteryNotice.Title = title;
        BatteryNotice.Message = detail;
        BatteryNotice.IsOpen = true;
        _hideNotice = DateTimeOffset.Now.AddSeconds(8);
    }

    private void ExpireNotice()
    {
        if (!Studio.Catalog.Enabled("notices")) { BatteryNotice.IsOpen = false; return; }
        if (_alerts.RestDue(App.Options.BreakReminder && App.Core.IsScannerRunning && _stripInfo?.IsAnyInEar == true, Environment.TickCount64))
            Notify("休息一下", "已连续佩戴约一小时，可以摘下耳机休息片刻。");
        if (_mutedUntil <= DateTimeOffset.Now)
        {
            _mutedUntil = null;
            MuteNotices.IsChecked = false;
        }
        if (BatteryNotice.IsOpen && DateTimeOffset.Now >= _hideNotice) BatteryNotice.IsOpen = false;
    }

    private void OnLidToggled(object? sender, bool opened)
    {
        Log.Information("Lid {State}", opened ? "opened" : "closed");
        if (opened)
        {
            var settings = App.Core.GetSettings();
            if (settings.ShowPopupOnConnect)
            {
                _ = DispatcherQueue.TryEnqueue(() =>
                {
                    if (!_exiting && App.Core.IsScannerRunning && App.Core.GetState() is { Case.IsLidOpened: true } info)
                        Notify(info.ModelName, $"左 {info.Left.Display}   右 {info.Right.Display}   盒 {info.Case.Display}");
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
        if (MotionFx.Enabled) ContentFrame.GoBack();
        else ContentFrame.GoBack(new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo());
        SelectPage(ContentFrame.CurrentSourcePageType.Name.Replace("Page", ""));
    }

    internal void SelectPage(string tag)
    {
        if (tag == "Focus" && !Studio.Catalog.Enabled("focus")) tag = "Components";
        if (tag == "Player" && !Studio.Catalog.Enabled("player")) tag = "Components";
        if (_restoreSize != null) ToggleMini();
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

    private IEnumerable<string> Targets() => _destinations.Keys.Concat(Studio.Catalog.Items.Select(t => t.Key));

    private void Search_Changed(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            sender.ItemsSource = Targets().Where(k => k.Contains(sender.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    private void Search_Submitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (string.IsNullOrWhiteSpace(args.QueryText)) return;
        var match = args.ChosenSuggestion as string ?? Targets().FirstOrDefault(k =>
            k.Contains(args.QueryText.Trim(), StringComparison.OrdinalIgnoreCase));
        if (match == null) return;
        sender.Text = "";
        if (!_destinations.TryGetValue(match, out var tag))
        {
            StudioPage.Requested = match;
            tag = "Studio";
            if (ContentFrame.Content is StudioPage page) page.OpenRequested();
        }
        SelectPage(tag);
    }

    private DeviceInfo? _stripInfo;
    private bool _stripScanning;
    private void Home_Click(object sender, RoutedEventArgs e) => SelectPage("Device");

    private async void Bluetooth_Click(object sender, RoutedEventArgs e)
    {
        try { await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:bluetooth")); }
        catch (Exception ex) { Log.Warning(ex, "Cannot open Bluetooth settings"); }
    }

    private void UpdateScanButton()
    {
        var running = App.Core.IsScannerRunning;
        _tray.Scanning = running;
        if (_scanPause.Active) _tray.SetTooltip($"AirPodsDesktop — 将在 {DateTimeOffset.Now.Add(_scanPause.Remaining(Environment.TickCount64)):HH:mm} 恢复扫描");
        var label = running ? "暂停扫描" : "开始扫描";
        ScanGlyph.Glyph = running ? "\uE769" : "\uE768";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(ScanToggle, label);
        ToolTipService.SetToolTip(ScanToggle, label + "  Ctrl+B");
    }

    private void ToggleScan_Click(object sender, RoutedEventArgs e) => ToggleScanning();

    private void ToggleScanning()
    {
        if (App.Core.IsScannerRunning) App.Core.StopScanner();
        else App.Core.StartScanner();
    }

    private async void Retry_Click(object sender, RoutedEventArgs e)
    {
        if (App.Core.ScanStatus.SettingsPage is not { } settings)
        {
            App.Core.StartScanner();
            return;
        }
        try
        {
            if (await Windows.System.Launcher.LaunchUriAsync(new Uri(settings))) return;
        }
        catch (Exception error) { Log.Warning(error, "Cannot open scanner settings"); }
        ScanError.Message = "无法打开设置，请手动打开 Windows 设置，检查蓝牙与应用权限。";
    }

    private readonly ScanPause _scanPause = new();
    private void SnoozeScan_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: string value } ||
            !int.TryParse(value, out int minutes) || minutes is < 1 or > 60) return;
        _scanPause.Schedule(Environment.TickCount64, minutes);
        App.Core.StopScanner();
        UpdateTrayTooltip(null);
    }

    private void CancelResume_Click(object sender, RoutedEventArgs e)
    {
        _scanPause.Cancel();
        UpdateTrayTooltip(App.Core.GetState(), force: true);
    }

    private void CheckResume()
    {
        if (!_scanPause.Active) return;
        long now = Environment.TickCount64;
        if (!_scanPause.TakeDue(now))
        {
            var remaining = _scanPause.Remaining(now);
            string text = $"距恢复扫描 {remaining.Minutes + 60 * remaining.Hours:D2}:{remaining.Seconds:D2}";
            if (StripStatus.Text != text) StripStatus.Text = text;
            return;
        }
        App.Core.StartScanner();
    }

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter)
            presenter.IsAlwaysOnTop = PinWindow.IsChecked;
        MiniPin.IsChecked = PinWindow.IsChecked;
    }

    private PointInt32 _restorePosition;
    private bool _wasMaximized;
    private SizeInt32? _restoreSize;
    private void Compact_Click(object sender, RoutedEventArgs e) => ToggleMini();
    private void ToggleMini()
    {
        if (AppWindow.Presenter is not OverlappedPresenter presenter) return;
        if (_restoreSize is { } size)
        {
            _restoreSize = null;
            _miniVersion++;
            MiniTitle.Text = MiniByline.Text = "";
            MiniPanel.Visibility = Visibility.Collapsed;
            NavView.Visibility = Visibility.Visible;
            UpdateCaptionInsets();
            AppWindow.Resize(size);
            AppWindow.Move(_restorePosition);
            if (_wasMaximized) presenter.Maximize();
            if (!App.Options.StaticMini) MotionFx.Arrive(NavView, y: 10);
            return;
        }
        _wasMaximized = presenter.State == OverlappedPresenterState.Maximized;
        if (_wasMaximized) presenter.Restore();
        _miniMode = _nextMiniMode ?? Math.Clamp(App.Options.MiniView, 0, 3);
        _nextMiniMode = null;
        _restorePosition = AppWindow.Position;
        _restoreSize = AppWindow.Size;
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
                Content = "Ctrl+Shift+P    快速命令\nCtrl+K    搜索功能\nCtrl+J    专注聆听\nCtrl+1    我的设备\nCtrl+2    电量与偏好\nCtrl+3    耳机控制\nCtrl+4    诊断日志\nCtrl+5    本次使用\nCtrl+6    工具库\nCtrl+7    个性化\nAlt+←    返回上一页\nAlt+→    前进\nCtrl+B    切换扫描\nCtrl+H    隐藏到托盘\nCtrl+M    迷你窗口\nCtrl+Shift+M    切换迷你视图\nEsc    还原主界面\nCtrl+P    播放或暂停\nCtrl+I    正在播放\nF1           显示此帮助",
                CloseButtonText = "关闭"
            }.ShowAsync();
        }
        catch (Exception ex) { Log.Warning(ex, "Shortcut dialog unavailable"); }
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem { Tag: string theme }) App.Core.SetTheme(theme);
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

    private void Transport_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element && Enum.TryParse<PlayerCommand>(element.Tag?.ToString(), out var command))
            _ = App.Playback.SendAsync(command);
    }

    private async void NowPlaying_Click(object sender, RoutedEventArgs e)
    {
        if (!Studio.Catalog.Enabled("mediaInfo")) { SelectPage("Components"); return; }
        MediaTitle.Text = "正在读取…";
        MediaArtist.Text = "";
        NowPlayingPanel.ShowAt(Transport);
        _mediaClock.Start();
        await RefreshMediaAsync();
    }

    private readonly DispatcherTimer _mediaClock = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _readingMedia;
    private async Task RefreshMediaAsync()
    {
        if (_readingMedia) return;
        _readingMedia = true;
        try
        {
            var info = await App.Playback.DescribeAsync();
            var (position, duration) = await App.Playback.ProgressAsync();
            if (!_mediaClock.IsEnabled) return;
            MediaTitle.Text = info.Title;
            MediaArtist.Text = info.Artist;
            PlaybackProgress.Visibility = duration > TimeSpan.Zero ? Visibility.Visible : Visibility.Collapsed;
            PlaybackProgress.Value = duration > TimeSpan.Zero ? 100 * position.TotalSeconds / duration.TotalSeconds : 0;
            TimeCode.Text = duration == TimeSpan.Zero ? "" : $"{(int)position.TotalMinutes}:{position.Seconds:D2} / {(int)duration.TotalMinutes}:{duration.Seconds:D2}";
        }
        finally { _readingMedia = false; }
    }

    private void NowPlaying_Closed(object? sender, object args)
    {
        _mediaClock.Stop();
        MediaTitle.Text = MediaArtist.Text = TimeCode.Text = "";
    }

    private DateTimeOffset? _sleepAt;
    private void Sleep_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem item || !int.TryParse(item.Tag?.ToString(), out var minutes)) return;
        _sleepAt = minutes == 0 ? null : DateTimeOffset.Now.AddMinutes(minutes);
        SleepStatus.Text = _sleepAt is { } time ? $"{time:HH:mm} 暂停" : "";
        SleepStatus.Visibility = _sleepAt.HasValue ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CheckSleep()
    {
        if (_sleepAt is not { } at || DateTimeOffset.Now < at) return;
        _sleepAt = null;
        SleepStatus.Visibility = Visibility.Collapsed;
        if (DateTimeOffset.Now - at < TimeSpan.FromMinutes(1)) App.Core.MediaPause();
    }

    private void RestoreWindow()
    {
        AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
            presenter.Restore();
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

    private DateTimeOffset? _mutedUntil;
    private void Mute_Click(object sender, RoutedEventArgs e)
    {
        _mutedUntil = MuteNotices.IsChecked ? DateTimeOffset.Now.AddHours(1) : null;
        BatteryNotice.IsOpen = false;
    }

    private void TimerFinished()
    {
        if (App.Timer.Resting) { if (!App.Timer.Quiet) Notify("休息结束", "下一轮专注已开始。"); return; }
        if (App.Timer.PauseMedia) _ = App.Playback.SendAsync(PlayerCommand.Pause);
        if (App.Timer.Quiet) return;
        Notify("专注结束", "让耳朵休息一会儿。");
    }

    private void TimerChanged()
    {
        MiniFocusTick();
        var t = App.Timer;
        FocusNav.Content = !t.Active ? "专注聆听" :
            (t.Paused ? "暂停  " : t.Waiting ? "等待  " : t.Resting ? "休息  " : "专注  ") + t.Clock;
    }
}
