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
        check("Fade contrast respects partially dimmed XAML states instead of forcing opaque icons", () =>
        {
            var quiet = new MotionPlan(new() { FadeLevel = 1 });
            Equal(.25f, quiet.Opacity(0, .5f));
            Equal(.75f, quiet.Opacity(1, .5f));
            Equal(.5f, new MotionPlan(new() { FadeLevel = 2 }).Opacity(0, .5f));
            Equal(0f, new MotionPlan(new()).Opacity(-1, .6f));
        });
        check("The same requested spring amplitude holds at every speed on expansion and contraction", () =>
        {
            foreach (var speed in new[] { 0, 1, 2 })
            foreach (float peak in new[] { .96f, 1.06f })
            {
                var plan = new MotionPlan(new() { MotionSpeed = speed });
                double w = Math.Tau / plan.SpringPeriod.TotalSeconds;
                double a = MotionPlan.Damping * w;
                double f = Math.Sqrt(w * w - a * a);
                double v = plan.SpringVelocity(peak);
                var offsets = Enumerable.Range(0, 500).Select(i => v / f * Math.Exp(-a * i / 1000) * Math.Sin(f * i / 1000));
                double amplitude = peak > 1 ? offsets.Max() : offsets.Min();
                Equal(true, Math.Abs(amplitude - (peak - 1)) < .0001);
            }
        });
        check("Page navigation reverses correctly for history and alternate reading directions", () =>
        {
            var p = new MotionPlan(new() { Motion = 3 });
            Equal((18f, 0f), p.PageEntry(false, false));
            Equal((-18f, 0f), p.PageEntry(true, false));
            Equal((-18f, 0f), p.PageEntry(false, true));
            Equal((0f, -12f), new MotionPlan(new()).PageEntry(true, false));
            Equal((0f, 0f), new MotionPlan(new() { Motion = 1 }).PageEntry(false, true));
        });
    }
}
