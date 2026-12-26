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
}
