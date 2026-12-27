using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private readonly ScanRetry _retry = new();
    private bool _retrying;
    private void RetryWindowClosed()
    {
        _retry.Cancel();
        _tray.WaitingToRetry = false;
    }


    private void UpdateRetry(bool started)
    {
        var now = Environment.TickCount64;
        if (_exiting) { RetryWindowClosed(); return; }
        if (started) _retry.Started(now);
        else _retry.Stopped(now, App.Core.ScanStatus, App.Options.RetryScanning && !_scanPause.Active,
            App.Core.LastStopRequested);
        ShowRetry();
    }

    private void CheckRetry()
    {
        if (!_retry.Waiting) return;
        if (!App.Options.RetryScanning || App.Core.SettingsIssue != 0 || _scanPause.Active ||
            App.Core.ScanWanted || App.Core.ScanBusy || _exiting)
        {
            CancelRetry();
            return;
        }
        if (!_retry.TakeDue(Environment.TickCount64)) { ShowRetry(); return; }
        ShowRetry();
        _retrying = true;
        try { App.Core.StartScanner(); }
        finally { _retrying = false; }
    }

    private void ShowRetry()
    {
        bool changed = _tray.WaitingToRetry != _retry.Waiting;
        _tray.WaitingToRetry = _retry.Waiting;
        if (changed)
        {
            string action = _retry.Waiting ? "取消自动重试并关闭提示" : "关闭蓝牙提示";
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(CloseScanProblem, action);
            ToolTipService.SetToolTip(CloseScanProblem, action);
            if (!_retry.Waiting) ScanRepair.Content = App.Core.ScanStatus.SettingsPage != null ? "蓝牙设置" : "重试";
            if (!_retry.Waiting && !_exiting) UpdateTrayTooltip(App.Core.GetState(), force: true);
        }
        var description = _retry.Describe(Environment.TickCount64);
        if (RetrySchedule.Text != description) RetrySchedule.Text = description;
        RetrySchedule.Visibility = description.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_restoreBounds.HasValue && _miniMode == 0 && _stripInfo == null) MiniReadings();
    }

    private void CancelRetry()
    {
        if (!_retry.Waiting && !_retry.Exhausted) return;
        _retry.Cancel();
        ShowRetry();
    }
}
