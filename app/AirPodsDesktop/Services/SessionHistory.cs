using AirPodsDesktop.Studio;

namespace AirPodsDesktop.Services;

// UI thread only. Session data never includes addresses, raw packets or media titles.
internal sealed class SessionHistory
{
    internal readonly record struct Entry(DateTimeOffset At, string Category, string Detail)
    {
        public override string ToString() => $"{At:HH:mm:ss}    {Category}    {Detail}";
    }

    private readonly Queue<Entry> _events = new();
    public IEnumerable<Entry> Events => _events.Reverse();
    public int Revision { get; private set; }
    public DeviceInfo? Current { get; private set; }

    public TimeSpan Worn { get; private set; }
    public TimeSpan Dual { get; private set; }
    private DateTimeOffset? _since;

    public void Advance(DateTimeOffset now)
    {
        if (CaptureDuration && _since is { } previous && Current?.IsAnyInEar == true)
        {
            var elapsed = now - previous;
            // Do not count suspension, clock adjustments, or long gaps as listening.
            if (Readings.Continuous(previous, now))
            {
                Worn += elapsed;
                if (Current.IsBothInEar) Dual += elapsed;
            }
        }
        _since = now;
    }

    private readonly Queue<Reading> _samples = new();
    private int _segment;
    private DateTimeOffset? _lastSample;
    private bool _sampling;
    public bool HasLiveSample => Recording && Current != null && _sampling;
    public IEnumerable<Reading> Samples => _samples;

    private readonly Queue<short> _signal = new();
    private DateTimeOffset? _lastSignal;
    public int SignalRevision { get; private set; }
    public IReadOnlyCollection<short> Signal => _signal;
    public void Sample(DateTimeOffset now, bool capture = true)
    {
        Advance(now);
        if (Current == null) return;
        if (CaptureSignal && _lastSignal != now)
        {
            if (_lastSignal is not { } last || !Readings.Continuous(last, now)) _signal.Clear();
            _lastSignal = now;
            if (_signal.Count >= 120) _signal.Dequeue();
            _signal.Enqueue(Current.Rssi);
            SignalRevision++;
        }
        if (!capture)
        {
            _sampling = false;
            return;
        }
        if (!_sampling || now < _lastSample) _segment++;
        if (_sampling && now == _lastSample) return;
        _sampling = true;
        _lastSample = now;
        if (_samples.Count == 7200) _samples.Dequeue();
        _samples.Enqueue(new Reading(now, Current, _segment));
    }

    internal bool CaptureEvents { get; set; } = true;
    internal bool CaptureSignal { get; set; } = true;
    internal bool CaptureDuration { get; set; } = true;
    private void Add(DateTimeOffset now, string category, string text)
    {
        if (!CaptureEvents) return;
        if (_events.Count >= 120) _events.Dequeue();
        _events.Enqueue(new Entry(now, category, text));
        Revision++;
    }

    public bool Recording { get; private set; } = true;
    public void SetRecording(bool enabled)
    {
        Recording = enabled;
        _since = null;
        Current = null;
    }

    public void Suspend(DateTimeOffset now)
    {
        if (Current == null) return;
        Advance(now);
        Current = null;
        _since = null;
        Add(now, "连接", "扫描暂停");
    }

    public void Observe(DeviceInfo? next, DateTimeOffset now)
    {
        if (!Recording) return;
        Advance(now);
        var old = Current;
        Current = next;
        if (next == null)
        {
            if (old != null) Add(now, "连接", "未收到设备广播");
            return;
        }
        if (old?.Model != next.Model)
        {
            _sampling = false;
            _signal.Clear();
            _lastSignal = null;
            SignalRevision++;
            Add(now, "连接", $"发现 {next.ModelName}");
            old = null;
        }
        if (old?.Left.Percent != next.Left.Percent || old?.Right.Percent != next.Right.Percent ||
            old?.Case.Percent != next.Case.Percent || old.Left.IsCharging != next.Left.IsCharging ||
            old.Right.IsCharging != next.Right.IsCharging || old.Case.IsCharging != next.Case.IsCharging)
            Add(now, "电量", $"左 {next.Left.Display}   右 {next.Right.Display}   盒 {next.Case.Display}");
        if (old?.Left.IsInEar != next.Left.IsInEar || old?.Right.IsInEar != next.Right.IsInEar)
            Add(now, "佩戴", next.IsBothInEar ? "双耳" : next.Left.IsInEar ? "左耳" : next.Right.IsInEar ? "右耳" : "未佩戴");
        if (old?.Case.IsLidOpened != next.Case.IsLidOpened)
            Add(now, "盒盖", next.Case.IsLidOpened ? "已打开" : "已合上");
    }

    public void Clear()
    {
        _samples.Clear();
        _sampling = false;
        _lastSample = null;
        _events.Clear();
        SignalRevision++;
        _lastSignal = null;
        _signal.Clear();
        Worn = Dual = TimeSpan.Zero;
        _since = null;
        Revision++;
    }
}
