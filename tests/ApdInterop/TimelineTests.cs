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
    }
}
