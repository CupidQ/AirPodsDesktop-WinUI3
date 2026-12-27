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
        if (Current is { } active && active.Kind == message.Kind &&
            active.Title == message.Title && active.Detail == message.Detail) return;
        int index = _pending.FindIndex(item => item.Kind == message.Kind);
        if (index < 0) _pending.Add(message);
        else _pending[index] = message;
    }

    public Notice? Take(long now)
    {
        if (_pending.Count > 0) _pending.RemoveAll(item => now - item.Tick > Lifetime(item.Kind));
        if (Current != null || _pending.Count == 0) return null;
        int best = 0;
        for (int i = 1; i < _pending.Count; i++)
            if (Priority(_pending[i].Kind) > Priority(_pending[best].Kind)) best = i;
        Current = _pending[best];
        _pending.RemoveAt(best);
        return Current;
    }

    public void Dismiss() => Current = null;

    public void Clear()
    {
        _pending.Clear();
        Dismiss();
    }

    private static int Priority(NoticeKind kind) => kind switch
    {
        NoticeKind.LowBattery or NoticeKind.Focus => 2,
        NoticeKind.Lost or NoticeKind.Break => 1,
        _ => 0
    };

    private static int Lifetime(NoticeKind kind) => kind switch
    {
        NoticeKind.Lid => 10_000,
        NoticeKind.Lost => 15_000,
        NoticeKind.LowBattery or NoticeKind.Focus => 60_000,
        _ => 30_000
    };

    public void Cancel(NoticeKind kind)
    {
        for (int i = 0; i < _pending.Count; i++)
        {
            if (_pending[i].Kind != kind) continue;
            _pending.RemoveAt(i);
            break;
        }
        if (Current?.Kind == kind) Dismiss();
    }

    public void OnlyTimer()
    {
        _pending.RemoveAll(item => item.Kind != NoticeKind.Focus);
        if (Current?.Kind != NoticeKind.Focus) Dismiss();
    }
}
