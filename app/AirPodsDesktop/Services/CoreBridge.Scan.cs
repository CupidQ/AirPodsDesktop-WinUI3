using Microsoft.UI.Dispatching;
using Serilog;

namespace AirPodsDesktop.Services;

public sealed unsafe partial class CoreBridge
{
    private readonly ScanCycle _scan = new();
    public bool IsScannerRunning => _scan.Active;
    internal bool ScanWanted => _scan.Requested;
    internal bool ScanBusy => _scan.Pending;
    internal bool LastStopRequested { get; private set; }
    internal string ScanAction => _scan.Action;
    internal string? TransitionText => _scan.Transition;
    internal event Action? ScanTransition;

    public void StartScanner()
    {
        if (!_started || _scan.Active || _scan.Starting) return;
        var issue = SettingsIssue;
        if (issue != 0)
        {
            _scan.RequestStop();
            ScanStatus = new(issue);
            ScanTransition?.Invoke();
            SettingsAvailabilityChanged?.Invoke();
            return;
        }
        if (!_scan.RequestStart()) { ScanTransition?.Invoke(); return; }
        ScanRequested?.Invoke();
        ScanTransition?.Invoke();
        var id = _scan.Serial;
        var result = Native.apd_start_scanner();
        // Start may queue a more precise BluetoothError immediately before failing.
        // Let that callback run first. Complete is idempotent for the fallback.
        if (result != 0) FinishIfMissing(id, result, starting: true);
        else _dispatcher?.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (_started && _scan.Starting && _scan.Serial == id) StartedScan(id);
        });
        Log.Information("start_scanner → {Result}", result);
    }

    public void StopScanner()
    {
        if (!_started) return;
        if (!_scan.RequestStop()) { ScanTransition?.Invoke(); return; }
        SelectSource(false);
        App.Playback.Reset();
        ScanTransition?.Invoke();
        var id = _scan.Serial;
        var result = Native.apd_stop_scanner();
        Log.Information("stop_scanner → {Result}", result);
        FinishIfMissing(id, result == 0 ? 0 : -4);
    }

    private void FinishIfMissing(int serial, int error, bool starting = false)
    {
        _dispatcher?.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (_started && serial == _scan.Serial && (starting ? _scan.Starting : _scan.Stopping))
                CompleteScan(serial, error);
        });
    }

    private void StartedScan(int serial)
    {
        if (!_scan.Started(serial)) return;
        ScanStatus = default;
        ScannerStatusChanged?.Invoke(this, true);
    }

    private void CompleteScan(int serial, int error)
    {
        bool userStopped = _scan.Stopping;
        if (!_scan.Complete(serial)) return;
        LastStopRequested = userStopped;
        SelectSource(false);
        if (_scan.Queued && error == 0) ScanTransition?.Invoke();
        ScanStatus = new(error);
        ScannerStatusChanged?.Invoke(this, false);
        if (error != 0) ScannerFailed?.Invoke(this, EventArgs.Empty);
        if (_scan.CanResume(serial)) _dispatcher?.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (_started && _scan.CanResume(serial)) StartScanner();
        });
    }
}
