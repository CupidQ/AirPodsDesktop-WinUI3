using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class SleepTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Monotonic sleep countdown rounds up without showing zero too early", () =>
        {
            var plan = SleepPlan.Start(2, 1507, null);
            Equal("2:00", plan.Clock(1508));
            Equal("0:01", plan.Clock(121506));
            Equal("0:00", plan.Clock(121507));
            Equal(TimeSpan.FromMinutes(180), SleepPlan.Start(181, 100, null).Remaining(100));
        });
        check("Extensions retain the original player and fractional seconds and cannot revive an elapsed timer", () =>
        {
            var target = new object();
            var plan = SleepPlan.Start(4, 0, target);
            Equal(TimeSpan.FromMilliseconds(539650), plan.Adjust(5, 350).Remaining(350));
            Equal(TimeSpan.FromSeconds(1), plan.Adjust(-5, 350).Remaining(350));
            Equal(target, plan.Adjust(5, 350).Target!);
            Equal(plan, plan.Adjust(1, 240000));
        });
        check("A changed playback source is never paused by a timer pinned to the old player", () =>
        {
            var original = new FakePlayer { Playing = true };
            var next = new FakePlayer { Playing = true };
            var plan = SleepPlan.Start(1, 0, original);
            bool reset = false;
            var text = plan.FinishAsync(61000, () => Task.FromResult<IPlayer?>(next), () => true, new(), () => reset = true).GetAwaiter().GetResult();
            Equal(true, text.Contains("切换"));
            Equal(false, reset);
            Equal(0, next.Commands.Count);
        });
    }
}
