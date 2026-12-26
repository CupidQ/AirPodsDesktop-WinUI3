using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace AirPodsDesktop.Views;

public sealed partial class BatteryPage : Page
{
    private bool _loading = true;
    private (int Left, bool LeftCharging, int Right, bool RightCharging,
        int Case, bool CaseCharging)? _renderedBattery;
    public BatteryPage()
    {
        InitializeComponent();
        SetupSections();
        SetupThresholds();
        SetupDays();
        QuietStart.TimeChanged += QuietTime_Changed;
        QuietEnd.TimeChanged += QuietTime_Changed;
        Loaded += (_, _) =>
        {
            App.Core.StateUpdated += OnState;
            App.Core.Lost += OnLost;
            App.Core.SettingsChanged += OnSettings;
            App.Core.SettingsAvailabilityChanged += FileAvailability;
            App.Core.ScannerStatusChanged += ScanStateChanged;
            LoadSettings();
            Render(App.Core.GetState());
        };
        Unloaded += (_, _) =>
        {
            App.Core.StateUpdated -= OnState;
            App.Core.Lost -= OnLost;
            App.Core.SettingsChanged -= OnSettings;
            App.Core.SettingsAvailabilityChanged -= FileAvailability;
            App.Core.ScannerStatusChanged -= ScanStateChanged;
        };
    }

    private void OnState(object? sender, DeviceInfo? info) => Render(info);
    private void ScanStateChanged(object? sender, bool running) => Render(running ? App.Core.GetState() : null);
    private void OnLost(object? sender, EventArgs args) => Render(null);
    private void OnSettings(object? sender, AppSettings settings) => LoadSettings();

    private void LoadSettings()
    {
        _loading = true;
        var s = App.Core.GetSettings();
        PauseOnly.IsOn = App.Options.PauseOnly;
        Sensitivity.SelectedIndex = App.Options.DelayMs switch { 250 => 0, 1500 => 2, _ => 1 };
        KeepRunning.IsOn = App.Options.CloseToTray;
        QuietLogin.IsOn = App.Options.StartHidden;
        QuietLogin.IsEnabled = s.AutoStart;
        CaseAlert.IsOn = App.Options.CaseAlert;
        Critical.IsOn = App.Options.CriticalReminder;
        WornOnly.IsOn = App.Options.WornAlertsOnly;
        FullAlert.IsOn = App.Options.FullAlert;
        QuietNight.IsOn = App.Options.QuietNight;
        DuringFocus.IsOn = App.Options.QuietFocus;
        DuringFocus.IsEnabled = Studio.Catalog.Enabled("focus");
        BreakReminder.IsOn = App.Options.BreakReminder;
        LostAlert.IsOn = App.Options.LostAlert;
        LowLevel.SelectedIndex = Math.Clamp(App.Options.LowThreshold / 10, 0, 3);
        ShowAlertOptions();
        SingleEar.IsOn = App.Options.SingleEar;
        EarDetectionSwitch.IsOn = s.AutomaticEarDetection;
        SingleEar.IsEnabled = PauseOnly.IsEnabled = Sensitivity.IsEnabled = s.AutomaticEarDetection;
        AutoStartSwitch.IsOn = s.AutoStart;
        PopupSwitch.IsOn = s.ShowPopupOnConnect;
        RssiMinBox.Value = s.RssiMin;

        var theme = App.Core.GetTheme();
        foreach (var item in ThemeCombo.Items.OfType<ComboBoxItem>())
        {
            if ((item.Tag as string) == theme)
            {
                ThemeCombo.SelectedItem = item;
                break;
            }
        }
        _loading = false;
        ShowDeviceFile(App.Core.SettingsIssue);
        ShowSignal(App.Core.GetState());
        ShowPlaybackPolicy();
    }

    private void SaveSettings(AppSettings settings)
    {
        try
        {
            App.Core.SetSettings(settings);
            ReportSaved();
        }
        catch (Exception error)
        {
            LoadSettings();
            ShowFeedback($"设置未保存：{error.Message}");
        }
    }

    private void Render(DeviceInfo? info)
    {
        if (_selected == 3) ShowSignal(info);
        if (_selected == 1) ShowGoal(info);
        BatteryEmptyText.Visibility = info == null ? Visibility.Visible : Visibility.Collapsed;
        Levels.Visibility = info != null ? Visibility.Visible : Visibility.Collapsed;
        if (info == null)
        {
            _renderedBattery = null;
            BatteryEmptyText.Text = App.Core.IsScannerRunning ? "等待耳机电量，试试打开充电盒。" :
                App.Core.ScanStatus.Code != 0 ? App.Core.ScanStatus.Message : "扫描已暂停，仍可调整偏好。";
            return;
        }
        var battery = (info.Left.Percent, info.Left.IsCharging, info.Right.Percent, info.Right.IsCharging,
            info.Case.Percent, info.Case.IsCharging);
        if (_renderedBattery == battery) return;
        _renderedBattery = battery;
        Meter(LeftCaption, LeftMeter, "左耳", info.Left.Percent, info.Left.IsCharging);
        Meter(RightCaption, RightMeter, "右耳", info.Right.Percent, info.Right.IsCharging);
        Meter(BoxCaption, BoxMeter, "充电盒", info.Case.Percent, info.Case.IsCharging);
    }

    private static void Meter(TextBlock text, ProgressBar bar, string name, int percent, bool charging)
    {
        bool available = percent is >= 0 and <= 100;
        text.Text = name + (available ? $"  {percent}%" + (charging ? " ⚡" : "") : "  暂无");
        bar.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        string label = text.Text.Replace("⚡", "充电中");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(text, label);
        ToolTipService.SetToolTip(text, label);
        bar.Value = Math.Clamp(percent, 0, 100);
    }

    private void PreferencesContent_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        // Stack controls under their labels when the content area is narrow.
        var compact = e.NewSize.Width < 540;
        bool shortWindow = e.NewSize.Height < 430;
        BatterySummary.Visibility = shortWindow ? Visibility.Collapsed : Visibility.Visible;
        PreferenceTitle.FontSize = compact || shortWindow ? 23 : 30;
        PreferencesContent.Padding = compact ? new Thickness(14, 12, 12, 8) : new Thickness(24, 18, 24, 12);
        Levels.ColumnSpacing = compact ? 8 : 20;
        AreaTabs.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        SmallTabs.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        Grid[] rows = [PreferenceRow0, PreferenceRow1, PreferenceRow2, PreferenceRow3, PreferenceRow4];
        StackPanel[] controls = [PreferenceControl0, PreferenceControl1, PreferenceControl2, PreferenceControl3, PreferenceControl4];
        for (var i = 0; i < rows.Length; i++)
        {
            Grid.SetColumnSpan((FrameworkElement)rows[i].Children[0], compact ? 2 : 1);
            Grid.SetRow(controls[i], compact ? 1 : 0);
            Grid.SetColumn(controls[i], compact ? 0 : 1);
            Grid.SetColumnSpan(controls[i], compact ? 2 : 1);
        }
    }

    private void EarDetection_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = App.Core.GetSettings();
        SaveSettings(s with { AutomaticEarDetection = EarDetectionSwitch.IsOn });
    }

    private void AutoStart_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = App.Core.GetSettings();
        SaveSettings(s with { AutoStart = AutoStartSwitch.IsOn });
    }

    private void Popup_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = App.Core.GetSettings();
        SaveSettings(s with { ShowPopupOnConnect = PopupSwitch.IsOn });
    }

    private void RssiMin_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_loading) return;
        var s = App.Core.GetSettings();
        if (!double.IsFinite(args.NewValue))
        {
            RssiMinBox.Value = s.RssiMin;
            ShowFeedback("信号强度不能为空，已恢复原值。");
            return;
        }
        var minimum = (short)Math.Clamp(Math.Round(args.NewValue), -100, 0);
        if (minimum != s.RssiMin) SaveSettings(s with { RssiMin = minimum });
        if (RssiMinBox.Value != minimum && minimum == s.RssiMin) RssiMinBox.Value = minimum;
    }

    private void Theme_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (ThemeCombo.SelectedItem is ComboBoxItem item && item.Tag is string tag)
        {
            try { App.Core.SetTheme(tag); }
            catch (Exception error)
            {
                LoadSettings();
                ShowFeedback($"主题未保存，{error.Message}");
            }
        }
    }

    private void Playback_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        SaveDesktop(App.Options with { SingleEar = SingleEar.IsOn, PauseOnly = PauseOnly.IsOn });
    }

    private void SaveDesktop(DesktopPreferences options)
    {
        try
        {
            App.SaveOptions(options);
            ShowPlaybackPolicy();
            ShowAlertOptions();
            ReportSaved();
        }
        catch (Exception error)
        {
            LoadSettings();
            ShowFeedback($"设置未保存：{error.Message}");
        }
    }

    private void Delay_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && Sensitivity.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out var delay))
            SaveDesktop(App.Options with { DelayMs = delay });
    }

    private void Tray_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (QuietLogin.IsOn && !App.Options.StartHidden && App.Core.GetSettings().AutoStart)
        {
            try { StartupService.SetEnabled(true); }
            catch (Exception error) { LoadSettings(); ShowFeedback(error.Message); return; }
        }
        SaveDesktop(App.Options with { CloseToTray = KeepRunning.IsOn, StartHidden = QuietLogin.IsOn });
    }

    private void Level_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && LowLevel.SelectedIndex >= 0)
            SaveDesktop(App.Options with { LowThreshold = LowLevel.SelectedIndex * 10 });
    }

    private void Alerts_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loading) SaveDesktop(App.Options with
        {
            LostAlert = LostAlert.IsOn,
            BreakReminder = BreakReminder.IsOn,
            QuietNight = QuietNight.IsOn,
            QuietFocus = DuringFocus.IsOn,
            FullAlert = FullAlert.IsOn,
            CaseAlert = CaseAlert.IsOn,
            WornAlertsOnly = WornOnly.IsOn,
            CriticalReminder = Critical.IsOn,
        });
    }
}
