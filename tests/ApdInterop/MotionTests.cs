using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class MotionTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Timing bounds prevent long startup delays and preserve the requested speed order", () =>
        {
            var normal = new MotionPlan(new());
            var fast = new MotionPlan(new() { MotionSpeed = 1 });
            var slow = new MotionPlan(new() { MotionSpeed = 2 });
            Equal(true, fast.Duration(300) < normal.Duration(300));
            Equal(true, slow.Duration(300) > normal.Duration(300));
            Equal(165d, slow.Delay(1000).TotalMilliseconds);
            Equal(540d, slow.Duration(900).TotalMilliseconds);
            Equal(TimeSpan.Zero, new MotionPlan(new() { NoDelay = true }).Delay(200));
        });
        check("Fade-only disables scaling as well as translation and reduced travel attenuates both", () =>
        {
            var fade = new MotionPlan(new() { Travel = 2 });
            Equal(0f, fade.Travel);
            Equal(1f, fade.Peak(1.06f));
            var micro = new MotionPlan(new() { Travel = 1 });
            Equal(true, micro.Peak(.95f) is > .97f and < 1f);
            Equal(1f, new MotionPlan(new() { NoPulse = true }).Peak(1.06f));
            Equal(1f, micro.Peak(float.NaN));
        });
    }
}
