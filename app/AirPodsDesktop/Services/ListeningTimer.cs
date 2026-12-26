namespace AirPodsDesktop.Services;

internal sealed class ListeningTimer
{
    private long _last;
    public bool Paused { get; private set; }
    public void Pause(long now) { _last = now; Paused = !Paused; Changed?.Invoke(); }
    public bool Active => Left > 0;
    public long Left { get; private set; }
    public long Duration { get; private set; }
    public event Action? Changed;
    public event Action? Finished;
    public void Start(int minutes, long now)
    {
        _last = now;
        Paused = false;
        Left = Duration = Math.Clamp(minutes, 1, 180) * 60_000L;
        Changed?.Invoke();
    }

    public void Tick(long now, bool worn)
    {
        if (!Active) return;
        var delta = Math.Max(0, now - _last);
        if (Paused) return;
        _last = now;
        Left = Math.Max(0, Left - delta);
        if (!Active) Finished?.Invoke();
        Changed?.Invoke();
    }

    public void Stop()
    {
        Paused = false;
        Left = Duration = 0;
        Changed?.Invoke();
    }

    public string Clock => $"{(Left + 999) / 60_000:00}:{(Left + 999) / 1000 % 60:00}";

    public void Adjust(int minutes)
    {
        if (!Active) return;
        var delta = Math.Clamp(minutes * 60_000L, Math.Min(0, 1000 - Left), Math.Max(0, 180 * 60_000L - Duration));
        Left += delta;
        Duration += delta;
        Changed?.Invoke();
    }
}
