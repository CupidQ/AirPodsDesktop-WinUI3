using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private readonly ScanRetry _retry = new();
    private bool _retrying;

    private void UpdateRetry(bool started)
    {
        var now = Environment.TickCount64;
        if (started) _retry.Started(now);
        else _retry.Stopped(now, App.Core.ScanStatus, App.Options.RetryScanning && !_scanPause.Active,
            App.Core.LastStopRequested);
    }

    private void CheckRetry()
    {
        if (!_retry.Waiting) return;
        if (!App.Options.RetryScanning || App.Core.SettingsIssue != 0 || _scanPause.Active ||
            App.Core.ScanWanted || App.Core.ScanBusy || _exiting)
        {
            _retry.Cancel();
            return;
        }
        if (!_retry.TakeDue(Environment.TickCount64)) return;
        _retrying = true;
        try { App.Core.StartScanner(); }
        finally { _retrying = false; }
    }
}
