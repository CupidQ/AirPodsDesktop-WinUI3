namespace AirPodsDesktop.Services;

internal sealed class ListeningTimer
{
    private long _last;
    public int Interruptions { get; private set; }
    public string Subject { get; set; } = "";
    public sealed record Entry(long Id, DateTimeOffset End, long Milliseconds, string Subject, int Interruptions)
    {
        public override string ToString() => $"{End:HH:mm}   ·   {Milliseconds / 60_000d:0.#} 分钟  ·  手动暂停 {Interruptions} 次  {Subject}";
    }
    private readonly List<Entry> _log = [];
    private long _sequence;
    public int JournalVersion { get; private set; }
    public IReadOnlyList<Entry> Log => _log;
    public bool Journal { get; private set; } = true;
    public void Record(bool on)
    {
        if (Journal == on && (on || Subject.Length == 0)) return;
        Journal = on;
        if (!on) ClearJournal();
        else { JournalVersion++; Changed?.Invoke(); }
    }

    public void ClearJournal()
    {
        _removed = null;
        _log.Clear();
        Subject = "";
        JournalVersion++;
        Changed?.Invoke();
    }

    public long CompletedMs { get; private set; }
    public int CompletedRounds { get; private set; }
    public bool Quiet { get; set; }
    public bool PauseMedia { get; set; }
    public bool Waiting { get; private set; }
    public bool WearOnly { get; set; }
    public FocusPlan Plan { get; private set; }
    public int RestMinutes => Plan.Rest;
    public int WorkMinutes => Plan.Work;
    public bool Resting { get; private set; }
    public int Round { get; private set; }
    public int Rounds => Plan.Rounds;
    public bool Paused { get; private set; }
    public bool InterruptedBySleep { get; private set; }

    public void Pause(long now)
    {
        if (!Active) return;
        if (now < _last) return;
        if (!Paused)
        {
            Advance(now, notify: false);
            if (!Active || Paused) { Changed?.Invoke(); return; }
        }
        _last = now;
        Paused = !Paused;
        InterruptedBySleep = false;
        if (Paused && !Resting && !Waiting) Interruptions++;
        Changed?.Invoke();
    }
    public bool Active => Left > 0;
    public long Left { get; private set; }
    public long Duration { get; private set; }
    public event Action? Changed;
    public readonly record struct Boundary(int Round, int Rounds, bool WasResting, bool Complete);
    public event Action<Boundary>? Finished;
    public void Start(int minutes, long now, int rounds = 1, int rest = 0, bool worn = false)
    {
        _last = now;
        InterruptedBySleep = Paused = false;
        Plan = FocusPlan.Create(minutes, rounds, rest);
        _worn = worn;
        Waiting = WearOnly && !worn;
        Resting = false;
        Round = 1;
        Interruptions = 0;
        Left = Duration = WorkMinutes * 60_000L;
        Changed?.Invoke();
    }

    private bool _worn;

    // A periodic tick describes the elapsed interval. A wear event closes that interval first.
    public void Tick(long now, bool worn)
    {
        if (!Active || Paused || now < _last) return;
        _worn = worn;
        Advance(now);
    }

    public void ObserveWear(long now, bool worn)
    {
        if (!Active || !WearOnly || now < _last || _worn == worn) return;
        if (!Paused) Advance(now, notify: false);
        _worn = worn;
        bool waiting = Active && !Resting && !worn;
        Waiting = waiting;
        Changed?.Invoke();
    }

    private void Advance(long now, bool notify = true)
    {
        long delta = now - _last;
        _last = now;
        if (delta > 10_000)
        {
            InterruptedBySleep = Paused = true;
            if (notify) Changed?.Invoke();
            return;
        }
        bool waiting = WearOnly && !_worn && !Resting;
        if (waiting)
        {
            if (!Waiting)
            {
                Waiting = true;
                if (notify) Changed?.Invoke();
            }
            return;
        }
        Waiting = false;
        long overrun = Math.Max(0, delta - Left);
        Left = Math.Max(0, Left - delta);
        if (!Active && !Resting) { CompletedRounds++; CompletedMs += Duration; }
        if (!Active && !Resting && Journal)
        {
            if (_log.Count == 60) _log.RemoveAt(0);
            _log.Add(new Entry(++_sequence, DateTimeOffset.Now, Duration, Subject, Interruptions));
            if (_log.Count == 60) _removed = null;
            JournalVersion++;
        }
        if (!Active)
        {
            var finished = new Boundary(Round, Rounds, Resting, Round == Rounds);
            if (!finished.Complete)
            {
                Next();
                if (!Waiting) Left -= overrun;
            }
            Finished?.Invoke(finished);
        }
        if (notify) Changed?.Invoke();
    }

    private void Next()
    {
        Interruptions = 0;
        Resting = !Resting && RestMinutes > 0;
        if (!Resting) Round++;
        Waiting = WearOnly && !Resting && !_worn;
        Left = Duration = (Resting ? RestMinutes : WorkMinutes) * 60_000L;
    }

    public void SkipRest(long now)
    {
        if (!Resting || !Active || now < _last) return;
        Next();
        _last = now;
        Changed?.Invoke();
    }

    public void Stop()
    {
        Paused = Resting = Waiting = InterruptedBySleep = false;
        Interruptions = Round = 0;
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

    private Entry? _removed;
    public bool CanUndoRemove => Journal && _removed != null && _log.Count < 60;

    public Entry? UndoRemove()
    {
        if (!CanUndoRemove || _removed is not { } row) return null;
        int after = _log.FindIndex(entry => entry.Id > row.Id);
        _log.Insert(after < 0 ? _log.Count : after, row);
        _removed = null;
        JournalVersion++;
        return row;
    }

    public bool Remove(Entry entry)
    {
        int index = _log.FindIndex(e => ReferenceEquals(e, entry));
        if (index < 0) return false;
        _removed = _log[index];
        _log.RemoveAt(index);
        JournalVersion++;
        return true;
    }

    public void ResetTotals()
    {
        CompletedRounds = 0;
        CompletedMs = 0;
        Changed?.Invoke();
    }

    public long WorkLeft => !Active ? 0 : (Resting ? 0 : Left) + (Rounds - Round) * WorkMinutes * 60_000L;
    public long RestLeft => !Active ? 0 : (Resting ? Left : 0) +
        Math.Max(0, Rounds - Round - (Resting ? 1 : 0)) * RestMinutes * 60_000L;
    public long Remaining => WorkLeft + RestLeft;

    public void SetWearRequirement(bool enabled, long now, bool worn)
    {
        if (!Active || now < _last || WearOnly == enabled) return;
        if (!Paused) Advance(now, notify: false);
        if (!Active) { Changed?.Invoke(); return; }
        WearOnly = enabled;
        _worn = worn;
        Waiting = WearOnly && !_worn && !Resting;
        _last = now;
        Changed?.Invoke();
    }
}
