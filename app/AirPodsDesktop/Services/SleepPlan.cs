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

    public bool Missed(long now) => now - Deadline >= 60_000;

    public async Task<string> FinishAsync(long now, Func<Task<IPlayer?>> current, Func<bool> valid,
        MediaCommandGate commands, Action stopResume)
    {
        if (!valid() || now < Deadline) return "";
        if (Missed(now)) return "定时已过，未更改播放状态。";
        try
        {
            var player = await current();
            if (!valid()) return "";
            if (player == null) return "定时结束，播放器已关闭。";
            if (Target != null && !ReferenceEquals(player.Identity, Target))
                return "定时结束，播放源已切换，未暂停其他应用。";
            stopResume();
            if (!player.Playing) return "";
            var result = await commands.RunAsync(player.Identity, () => player.SendAsync(PlayerCommand.Pause));
            return valid() ? MediaCommandGate.Describe(result) : "";
        }
        catch (Exception) { return valid() ? "定时结束，无法读取播放器状态。" : ""; }
    }
}
