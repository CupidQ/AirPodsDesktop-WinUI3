namespace AirPodsDesktop.Services;

// Geometry and timing are resolved before touching a compositor. Computed
// plans are cheap value types, so a preference change takes effect immediately.
internal readonly record struct MotionPlan(DesktopPreferences Options)
{
    public double Rate => Options.MotionSpeed switch { 1 => .68, 2 => 1.36, _ => 1 };
    public TimeSpan Duration(int milliseconds) =>
        TimeSpan.FromMilliseconds(Math.Clamp(milliseconds * Rate, 50, 540));
    public TimeSpan Delay(int milliseconds) => TimeSpan.FromMilliseconds(
        Options.NoDelay ? 0 : Math.Clamp(milliseconds * Rate, 0, 165));

    public float Travel => Options.Travel switch { 1 => .4f, 2 => 0f, _ => 1f };
    public float Peak(float requested)
    {
        if (Options.NoPulse || Travel == 0f || !float.IsFinite(requested)) return 1;
        return 1 + Math.Clamp(requested - 1, -.08f, .08f) * Travel;
    }

    public float Opacity(float from, float final)
    {
        if (Options.FadeLevel == 2 || !float.IsFinite(from)) return final;
        float start = Math.Clamp(from, 0, 1);
        return Options.FadeLevel == 1 ? (start + final) / 2 : start;
    }

    public TimeSpan SpringPeriod => TimeSpan.FromMilliseconds(285 * Rate);
    public const float Damping = .68f;

    public float SpringVelocity(float peak)
    {
        // Solve x(t) = v0/wd exp(-z*w*t) sin(wd*t) at its first extremum.
        // Adjust for the chosen period so slower springs do not grow larger.
        double w = 2 * Math.PI / SpringPeriod.TotalSeconds;
        double first = Math.Acos(Damping) / Math.Sqrt(1 - Damping * Damping);
        return (float)((peak - 1) * w * Math.Exp(first * Damping));
    }

    public (float X, float Y) PageEntry(bool back, bool rtl)
    {
        float direction = back ? -1 : 1;
        return Options.Motion switch
        {
            3 => (direction * (rtl ? -18 : 18), 0),
            0 => (0, direction * 12),
            _ => (0, 0)
        };
    }
}
