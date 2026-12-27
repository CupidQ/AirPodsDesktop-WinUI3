using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Serilog;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private void WireScanner()
    {
        App.Core.ScanTransition += UpdateScanButton;
        App.Core.ScanRequested += () =>
        {
            if (!_retrying) _retry.Cancel();
            ShowRetry();
            _scanPause.Cancel();
            ScanProblem.Visibility = Visibility.Collapsed;
            UpdateTrayTooltip(null, force: true);
        };
        App.Core.ScannerFailed += (_, _) =>
        {
            ScanError.Text = App.Core.ScanStatus.Message;
            Log.Warning("Bluetooth scanner stopped with code {Code}", App.Core.ScanStatus.Code);
            UpdateTrayTooltip(null, force: true);
            var issue = App.Core.ScanStatus;
            if (_retry.Exhausted) ScanError.Text = "自动恢复未成功。" + issue.Message;
            ScanRepair.Content = issue.Code == 8 ? "检查权限" : issue.SettingsPage != null ? "蓝牙设置" : "重试";
            if (_retry.Waiting) ScanRepair.Content = "立即重试";
            ScanRepair.Visibility = issue.CanRetry ? Visibility.Visible : Visibility.Collapsed;
            ScanProblem.Visibility = Visibility.Visible;
        };
        App.Core.ScannerStatusChanged += (_, started) =>
        {
            UpdateRetry(started);
            if (started)
            {
                _scanPause.Cancel();
                ScanProblem.Visibility = Visibility.Collapsed;
            }
            if (!started)
            {
                App.Playback.Reset();
                App.History.Suspend(DateTimeOffset.Now);
            }
            UpdateScanButton();
            UpdateTrayTooltip(App.Core.GetState(), force: true);
            if (!started && App.Core.ScanStatus.Code == 0) ScanProblem.Visibility = Visibility.Collapsed;
            Log.Information("Scanner {State}", started ? "started" : "stopped");
        };
    }

    private void DismissScanner_Click(object sender, RoutedEventArgs e)
    {
        if (CloseScanProblem.FocusState == FocusState.Keyboard || ScanRepair.FocusState == FocusState.Keyboard)
            ReturnToScanControl();
        CancelRetry();
        ScanProblem.Visibility = Visibility.Collapsed;
    }

    private async void Bluetooth_Click(object sender, RoutedEventArgs e)
    {
        try { await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:bluetooth")); }
        catch (Exception ex) { Log.Warning(ex, "Cannot open Bluetooth settings"); }
    }

    private void UpdateScanButton()
    {
        var running = App.Core.ScanWanted;
        if (_scanPause.Active) _tray.SetTooltip($"AirPodsDesktop — 将在 {DateTimeOffset.Now.Add(_scanPause.Remaining(Environment.TickCount64)):HH:mm} 恢复扫描");
        var label = !running && _scanPause.Active && !App.Core.ScanBusy ? "提前恢复扫描" : App.Core.ScanAction;
        _tray.ScanAction = label;
        MoreScan.Text = label;
        ScanGlyph.Glyph = running ? "\uE769" : "\uE768";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(ScanToggle, label);
        ToolTipService.SetToolTip(ScanToggle, label + "  Ctrl+B");
    }

    private void ToggleScan_Click(object sender, RoutedEventArgs e) => ToggleScanning();

    private void ToggleScanning()
    {
        if (App.Core.ScanWanted) App.Core.StopScanner();
        else if (App.Core.SettingsIssue != 0) ReviewDeviceFile();
        else App.Core.StartScanner();
    }

    private async void Retry_Click(object sender, RoutedEventArgs e)
    {
        if (App.Core.SettingsIssue != 0) { ReviewDeviceFile(); return; }
        if (_retry.Waiting) { App.Core.StartScanner(); return; }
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
        ScanError.Text = "无法打开设置，请手动打开 Windows 设置，检查蓝牙与应用权限。";
    }

    internal DateTimeOffset? ScheduledResume => _scanPause.Active
        ? DateTimeOffset.Now.Add(_scanPause.Remaining(Environment.TickCount64)) : null;

    private readonly ScanPause _scanPause = new();
    private void SnoozeScan_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: string value } ||
            !int.TryParse(value, out int minutes) || minutes is < 1 or > 60) return;
        CancelRetry();
        _scanPause.Schedule(Environment.TickCount64, minutes);
        UpdateScanButton();
        if (!App.Core.IsScannerRunning && ContentFrame.Content is Views.DevicePage home) home.RefreshPrompt();
        App.Core.StopScanner();
        UpdateTrayTooltip(null, force: true);
    }

    private void CancelResume_Click(object sender, RoutedEventArgs e)
    {
        _scanPause.Cancel();
        if (ContentFrame.Content is Views.DevicePage home) home.RefreshPrompt();
        UpdateScanButton();
        UpdateTrayTooltip(App.Core.GetState(), force: true);
    }

    private void CheckResume()
    {
        if (!_scanPause.Active || _exiting) return;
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
}
