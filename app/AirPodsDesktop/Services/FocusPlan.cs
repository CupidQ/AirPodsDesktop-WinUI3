namespace AirPodsDesktop.Services;

internal readonly record struct FocusPlan(int Work, int Rounds, int Rest)
{
    public static FocusPlan Create(int minutes, int rounds, int rest) =>
        new(Math.Clamp(minutes, 1, 180), Math.Clamp(rounds, 1, 12), Math.Clamp(rest, 0, 60));

    public int WorkTotal => Work * Rounds;
    public int RestTotal => Rest * (Rounds - 1);
    public int Minutes => WorkTotal + RestTotal;

    public static bool TryRead(double work, double rounds, double rest, out FocusPlan plan)
    {
        plan = default;
        if (work is not (>= 1 and <= 180) || rounds is not (>= 1 and <= 12) || rest is not (>= 0 and <= 60) ||
            work != Math.Truncate(work) || rounds != Math.Truncate(rounds) || rest != Math.Truncate(rest)) return false;
        plan = new((int)work, (int)rounds, (int)rest);
        return true;
    }

    public static string LocalEnd(DateTimeOffset start, long milliseconds)
    {
        var end = start.AddMilliseconds(milliseconds).ToLocalTime();
        return end.Date == start.ToLocalTime().Date ? end.ToString("HH:mm") : end.ToString("MM-dd HH:mm");
    }

    internal readonly record struct Slot(int Round, DateTimeOffset From, DateTimeOffset Until);

    public IEnumerable<Slot> Upcoming(DateTimeOffset now, ListeningTimer? timer = null)
    {
        if (timer is { Active: true, Paused: true } or { Active: true, Waiting: true }) yield break;
        bool live = timer?.Active == true;
        int first = live ? timer!.Round + (timer.Resting ? 1 : 0) : 1;
        var from = live && timer!.Resting ? now.AddMilliseconds(timer.Left) : now;
        for (int number = first; number <= Rounds; number++)
        {
            var until = live && number == timer!.Round && !timer.Resting
                ? from.AddMilliseconds(timer.Left) : from.AddMinutes(Work);
            yield return new(number, from, until);
            from = until.AddMinutes(Rest);
        }
    }
}
