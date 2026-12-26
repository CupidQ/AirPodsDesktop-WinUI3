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

    private void Add(DateTimeOffset now, string category, string text)
    {
        if (_events.Count >= 120) _events.Dequeue();
        _events.Enqueue(new Entry(now, category, text));
        Revision++;
    }

    public void Observe(DeviceInfo? next, DateTimeOffset now)
    {
        var old = Current;
        Current = next;
        if (next == null)
        {
            if (old != null) Add(now, "连接", "未收到设备广播");
            return;
        }
        if (old?.Model != next.Model)
        {
            Add(now, "连接", $"发现 {next.ModelName}");
            old = null;
        }
        if (old?.Left.Percent != next.Left.Percent || old?.Right.Percent != next.Right.Percent ||
            old?.Case.Percent != next.Case.Percent || old.Left.IsCharging != next.Left.IsCharging ||
            old.Right.IsCharging != next.Right.IsCharging || old.Case.IsCharging != next.Case.IsCharging)
            Add(now, "电量", $"左 {next.Left.Display}   右 {next.Right.Display}   盒 {next.Case.Display}");
    }
}
