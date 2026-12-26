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
    }
}
