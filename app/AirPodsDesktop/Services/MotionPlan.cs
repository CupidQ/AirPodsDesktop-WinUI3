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
}
