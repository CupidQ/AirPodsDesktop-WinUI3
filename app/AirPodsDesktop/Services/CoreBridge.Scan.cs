using Microsoft.UI.Dispatching;
using Serilog;

namespace AirPodsDesktop.Services;

public sealed unsafe partial class CoreBridge
{
    private readonly ScanCycle _scan = new();
    public bool IsScannerRunning => _scan.Active;
    internal bool ScanWanted => _scan.Requested;
    internal bool ScanBusy => _scan.Pending;
    internal event Action? ScanTransition;

    public void StartScanner()
    {
        if (!_started) return;
        var issue = SettingsIssue;
        if (issue != 0)
        {
            ScanStatus = new(issue);
            SettingsAvailabilityChanged?.Invoke();
            return;
        }
        if (!_scan.RequestStart()) { ScanTransition?.Invoke(); return; }
        ScanRequested?.Invoke();
        ScanTransition?.Invoke();
        var id = _scan.Serial;
        var result = Native.apd_start_scanner();
        if (result != 0) CompleteScan(id, result);
        Log.Information("start_scanner → {Result}", result);
    }

    public void StopScanner()
    {
        if (!_scan.RequestStop()) { ScanTransition?.Invoke(); return; }
        ScanTransition?.Invoke();
        var id = _scan.Serial;
        var result = Native.apd_stop_scanner();
        Log.Information("stop_scanner → {Result}", result);
        if (result != 0 && _started) CompleteScan(id, -4);
    }

    private void StartedScan(int serial)
    {
        if (!_scan.Started(serial)) return;
        ScanStatus = default;
        ScannerStatusChanged?.Invoke(this, true);
    }

    private void CompleteScan(int serial, int error)
    {
        if (!_scan.Complete(serial)) return;
        SelectSource(false);
        ScanStatus = new(error);
        ScannerStatusChanged?.Invoke(this, false);
        if (error != 0) ScannerFailed?.Invoke(this, EventArgs.Empty);
        if (_scan.CanResume(serial)) _dispatcher?.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (_started && _scan.CanResume(serial)) StartScanner();
        });
    }
}
