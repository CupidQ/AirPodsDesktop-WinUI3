namespace AirPodsDesktop.Services;

/// <summary>One-shot pause, measured on the monotonic clock. A null target explicitly follows Windows.</summary>
internal sealed record SleepPlan(long Deadline, object? Target)
{
    public const int MaxMinutes = 180;
    public static SleepPlan Start(int minutes, long now, object? target) =>
        new(now + Math.Clamp(minutes, 1, MaxMinutes) * 60_000L, target);

    public TimeSpan Remaining(long now) => TimeSpan.FromMilliseconds(Math.Max(0, Deadline - now));

    public string Clock(long now) => MediaTime.Format(TimeSpan.FromSeconds(Math.Ceiling(Remaining(now).TotalSeconds)));
}
