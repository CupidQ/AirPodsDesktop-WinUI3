using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class TimelineTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Non-zero start and out-of-range positions are localized to the track", () =>
        {
            var start = TimeSpan.FromSeconds(91);
            var duration = TimeSpan.FromSeconds(100);
            MediaTimeline Read(TimeSpan t) => MediaTimeline.Read(start, start + duration, t, start, start + duration, false, null, default, default);
            Equal(TimeSpan.Zero, Read(TimeSpan.Zero).Position);
            Equal(TimeSpan.FromSeconds(9), Read(duration).Position);
            Equal(duration, Read(TimeSpan.MaxValue).Position);
            Equal(false, MediaTimeline.Read(TimeSpan.MinValue, TimeSpan.MaxValue, default, default, default, true, 2, default, default).Available);
            Equal(false, MediaTimeline.Read(start, start, default, default, default, false, 1, default, default).Available);
        });
        check("Paused, stale, fast, reversed and future timestamps are projected safely", () =>
        {
            var now = DateTimeOffset.UnixEpoch.AddDays(3);
            MediaTimeline Read(double? rate, double age, bool playing = true) => MediaTimeline.Read(default, TimeSpan.FromMinutes(1),
                TimeSpan.FromSeconds(6), default, default, playing, rate, now.AddSeconds(-age), now);
            Equal(9.0, Read(1.5, 2).Position.TotalSeconds);
            Equal(6.0, Read(2, -40).Position.TotalSeconds);
            Equal(6.0, Read(2, 200, false).Position.TotalSeconds);
            Equal(6.0, Read(0, 55).Position.TotalSeconds);
            Equal(60.0, Read(double.MaxValue, 10).Position.TotalSeconds);
            Equal(0.0, Read(-2, 7).Position.TotalSeconds);
            Equal(8.0, Read(double.NaN, 2).Position.TotalSeconds);
            Equal(9.0, Read(null, 3).Position.TotalSeconds);
        });
        check("Seek is bounded by both the media duration and app-provided seek window", () =>
        {
            var t = MediaTimeline.Read(TimeSpan.FromTicks(20), TimeSpan.FromTicks(50), default,
                TimeSpan.FromTicks(26), TimeSpan.FromTicks(100), false, null, default, default);
            Equal(26L, t.SeekTo(TimeSpan.MinValue)!.Value);
            Equal(32L, t.SeekTo(TimeSpan.FromTicks(12))!.Value);
            Equal(50L, t.SeekTo(TimeSpan.MaxValue)!.Value);
            Equal(false, (t with { Maximum = TimeSpan.Zero }).Seekable);
            Equal(false, default(MediaTimeline).SeekTo(default).HasValue);
        });
        check("Relative and percent seeks saturate at media limits even for very long sessions", () =>
        {
            var item = MediaTimeline.Read(default, TimeSpan.MaxValue, TimeSpan.FromMinutes(1), default,
                TimeSpan.MaxValue, true, 1, default, default);
            Equal(long.MaxValue, item.SeekBy(TimeSpan.MaxValue)!.Value);
            Equal(0L, item.SeekBy(TimeSpan.MinValue)!.Value);
            Equal(TimeSpan.MaxValue, item.AtPercent(100));
            Equal(TimeSpan.Zero, item.AtPercent(double.NaN));
            Equal(450000000L, item.SeekBy(TimeSpan.FromSeconds(-15))!.Value);
        });
        check("Completion estimates require forward, finite playback", () =>
        {
            var t = MediaTimeline.Read(default, TimeSpan.FromMinutes(6), TimeSpan.FromMinutes(2), default, default,
                true, 2, default, default);
            Equal(TimeSpan.FromMinutes(2), t.UntilEnd()!.Value);
            Equal(false, (t with { Rate = 0 }).UntilEnd().HasValue);
            Equal(false, (t with { Rate = double.Epsilon }).UntilEnd().HasValue);
            Equal(false, default(MediaTimeline).UntilEnd().HasValue);
        });
        check("A single arrow step is a second on short tracks and long podcasts", () =>
        {
            foreach (var length in new[] { 13.5, 60.0, 245.25, 6901, 96000 })
            {
                var t = MediaTimeline.Read(default, TimeSpan.FromSeconds(length), default, default, default, false, null, default, default);
                Equal(TimeSpan.FromSeconds(1), t.AtPercent(t.Step(1)));
                Equal(TimeSpan.FromSeconds(Math.Min(15, length)), t.AtPercent(t.Step(15)));
            }
        });
        check("Randomly generated provider limits never produce unsafe absolute targets", () =>
        {
            var rng = new Random(901);
            for (int i = 0; i < 3000; i++)
            {
                TimeSpan Any() => TimeSpan.FromTicks(rng.NextInt64(long.MinValue, long.MaxValue));
                var start = Any();
                var end = Any();
                var min = Any();
                var max = Any();
                var t = MediaTimeline.Read(start, end, Any(), min, max, true, rng.NextDouble() * 8 - 2,
                    DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(3));
                Equal(true, t.Position >= TimeSpan.Zero && t.Position <= t.Duration);
                if (t.SeekBy(Any()) is { } result)
                {
                    Equal(true, start.Ticks <= result && result <= end.Ticks);
                    Equal(true, min.Ticks <= result && result <= max.Ticks);
                }
            }
        });
    }
}
