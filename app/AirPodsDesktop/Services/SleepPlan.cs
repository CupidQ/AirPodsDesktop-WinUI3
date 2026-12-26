namespace AirPodsDesktop.Services;

/// <summary>One-shot pause, measured on the monotonic clock. A null target explicitly follows Windows.</summary>
internal sealed record SleepPlan(long Deadline, object? Target)
{
    public const int MaxMinutes = 180;
    public static SleepPlan Start(int minutes, long now, object? target) =>
        new(now + Math.Clamp(minutes, 1, MaxMinutes) * 60_000L, target);

    public TimeSpan Remaining(long now) => TimeSpan.FromMilliseconds(Math.Max(0, Deadline - now));

    public string Clock(long now) => MediaTime.Format(TimeSpan.FromSeconds(Math.Ceiling(Remaining(now).TotalSeconds)));

    public SleepPlan Adjust(int deltaMinutes, long now)
    {
        if (now >= Deadline) return this;
        long remaining = Math.Clamp(Deadline - now + deltaMinutes * 60_000L, 1000, MaxMinutes * 60_000L);
        return this with { Deadline = now + remaining };
    }
}
