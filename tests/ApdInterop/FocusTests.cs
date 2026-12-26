using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class FocusTests
{
    public static void Run(Action<string, Action> check)
    {
        check("No rest is scheduled after the final round", () =>
        {
            var plan = FocusPlan.Create(25, 4, 5);
            Equal(100, plan.WorkTotal);
            Equal(15, plan.RestTotal);
            Equal(115, plan.Minutes);
            Equal(0, FocusPlan.Create(20, 1, 10).RestTotal);
            Equal(new FocusPlan(180, 1, 60), FocusPlan.Create(200, 0, 65));
        });
        check("Changing one phase leaves subsequent work and breaks intact", () =>
        {
            var t = new ListeningTimer();
            t.Start(25, 0, 4, 5);
            t.Adjust(5);
            Equal(120 * 60_000L, t.Remaining);
            Equal(105 * 60_000L, t.WorkLeft);
            Equal(15 * 60_000L, t.RestLeft);
            t.Stop();
            Equal(0L, t.Remaining);
        });
        check("Stopping and sleeping do not count as manual interruptions", () =>
        {
            var t = new ListeningTimer();
            t.Pause(0);
            Equal(false, t.Paused);
            t.Start(5, 200);
            t.Tick(10201, true);
            Equal(true, t.InterruptedBySleep);
            Equal(0, t.Interruptions);
            t.Stop();
            Equal(false, t.Paused || t.Waiting || t.Resting || t.InterruptedBySleep);
        });
    }
}
