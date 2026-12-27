namespace AirPodsDesktop.Services;

/// <summary>Policy for a temporary scanner failure. Uses the window clock, never runs its own timer.</summary>
internal sealed class ScanRetry
{
    private static readonly int[] Delays = [3, 10, 30];
    private long? _due;
    private long? _runningSince;
    private bool _attempting;
    internal int Attempts { get; private set; }
    public bool Waiting => _due.HasValue;
    public bool Exhausted { get; private set; }

    public void Cancel()
    {
        _due = _runningSince = null;
        _attempting = Exhausted = false;
        Attempts = 0;
    }

    public void Started(long now)
    {
        _due = null;
        _runningSince = now;
        _attempting = false;
    }

    public void Stopped(long now, ScanStatus reason, bool enabled, bool userStopped)
    {
        if (!enabled || userStopped || reason.Code is not (2 or 3 or 4 or -3))
        {
            Cancel();
            return;
        }
        if (_due.HasValue || (!_runningSince.HasValue && !_attempting)) return;
        if (_runningSince is long start && now - start >= 60_000) Attempts = 0;
        _runningSince = null;
        _attempting = false;
        if (Attempts >= Delays.Length) { Exhausted = true; return; }
        _due = now + 1000L * Delays[Attempts];
    }

    public string Describe(long now)
    {
        if (Exhausted) return "已尝试 3 次，请手动检查蓝牙。";
        if (_due is not long due) return "";
        long seconds = Math.Max(0, (due - now + 999) / 1000);
        return $"将在 {seconds} 秒后重试   ·   第 {Attempts + 1} / {Delays.Length} 次";
    }

    public bool TakeDue(long now)
    {
        // A sleep/resume gap should not silently act on an old decision.
        if (_due is long deadline && now - deadline > 60_000)
        {
            Cancel();
            return false;
        }
        if (!_due.HasValue || now < _due.Value) return false;
        _due = null;
        _attempting = true;
        Attempts++;
        return true;
    }
}
