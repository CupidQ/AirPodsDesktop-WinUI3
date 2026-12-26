namespace AirPodsDesktop.Services;

internal enum NoticeKind { LowBattery, Charge, Lid, Lost, Break, Focus }
internal sealed record Notice(NoticeKind Kind, string Title, string Detail, long Tick);

// UI thread. Only retain a current notice and the latest undelivered notice of each kind.
internal sealed class NoticeQueue
{
    private readonly List<Notice> _pending = [];
    public int Count => _pending.Count;
    public Notice? Current { get; private set; }

    public void Offer(Notice message)
    {
        int index = _pending.FindIndex(item => item.Kind == message.Kind);
        if (index < 0) _pending.Add(message);
        else _pending[index] = message;
    }

    public Notice? Take(long now)
    {
        if (Current != null || _pending.Count == 0) return null;
        Current = _pending[0];
        _pending.RemoveAt(0);
        return Current;
    }

    public void Dismiss() => Current = null;

    public void Clear()
    {
        _pending.Clear();
        Dismiss();
    }
}
