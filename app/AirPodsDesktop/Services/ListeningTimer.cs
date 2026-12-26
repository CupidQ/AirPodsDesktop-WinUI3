namespace AirPodsDesktop.Services;

internal sealed class ListeningTimer
{
    private long _last;
    public int Interruptions { get; private set; }
    public string Subject { get; set; } = "";
    public sealed record Entry(DateTimeOffset End, long Milliseconds, string Subject, int Interruptions)
    {
        public override string ToString() => $"{End:HH:mm}   ·   {Milliseconds / 60_000d:0.#} 分钟  ·  手动暂停 {Interruptions} 次  {Subject}";
    }
    private readonly List<Entry> _log = [];
    public IReadOnlyList<Entry> Log => _log;
    public bool Journal { get; private set; } = true;
    public void Record(bool on)
    {
        Journal = on;
        if (!on) Subject = "";
        if (!on) _log.Clear();
    }

    public long CompletedMs { get; private set; }
    public int CompletedRounds { get; private set; }
    public bool Quiet { get; set; }
    public bool PauseMedia { get; set; }
    public bool Waiting { get; private set; }
    public bool WearOnly { get; set; }
    private int _work;
    private int _rest;
    public int RestMinutes => _rest;
    public int WorkMinutes => _work;
    public bool Resting { get; private set; }
    public int Round { get; private set; }
    public int Rounds { get; private set; }
    public bool Paused { get; private set; }
    public void Pause(long now) { _last = now; Paused = !Paused; if (Paused && !Resting) Interruptions++; Changed?.Invoke(); }
    public bool Active => Left > 0;
    public long Left { get; private set; }
    public long Duration { get; private set; }
    public event Action? Changed;
    public event Action? Finished;
    public void Start(int minutes, long now, int rounds = 1, int rest = 0)
    {
        _last = now;
        Paused = false;
        _work = minutes;
        Waiting = false;
        _rest = Math.Clamp(rest, 0, 60);
        Resting = false;
        Round = 1;
        Interruptions = 0;
        Rounds = Math.Clamp(rounds, 1, 12);
        Left = Duration = Math.Clamp(minutes, 1, 180) * 60_000L;
        Changed?.Invoke();
    }

    public void Tick(long now, bool worn)
    {
        if (!Active) return;
        var delta = Math.Max(0, now - _last);
        if (Paused) return;
        _last = now;
        if (delta > 10_000) { Paused = true; Changed?.Invoke(); return; }
        var waiting = WearOnly && !worn && !Resting;
        if (waiting != Waiting) { Waiting = waiting; Changed?.Invoke(); }
        if (waiting) return;
        Left = Math.Max(0, Left - delta);
        if (!Active && !Resting) { CompletedRounds++; CompletedMs += Duration; }
        if (!Active && !Resting && Journal)
        {
            if (_log.Count == 60) _log.RemoveAt(0);
            _log.Add(new Entry(DateTimeOffset.Now, Duration, Subject, Interruptions));
        }
        if (!Active) Finished?.Invoke();
        if (Left == 0 && Round < Rounds)
        {
            Next();
        }
        Changed?.Invoke();
    }

    private void Next()
    {
        Interruptions = 0;
            Resting = !Resting && _rest > 0;
            if (!Resting) Round++;
            Left = Duration = (Resting ? _rest : Math.Clamp(_work, 1, 180)) * 60_000L;
    }

    public void SkipRest(long now)
    {
        if (!Resting || !Active) return;
        Next();
        _last = now;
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

    public void Remove(Entry entry) => _log.Remove(entry);

    public void ResetTotals()
    {
        CompletedRounds = 0;
        CompletedMs = 0;
        Changed?.Invoke();
    }
}
