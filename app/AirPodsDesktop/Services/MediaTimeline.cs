namespace AirPodsDesktop.Services;

/// <summary>Position and seek limits are relative to the start, even for a non-zero media epoch.</summary>
internal readonly record struct MediaTimeline(TimeSpan Start, TimeSpan Duration, TimeSpan Position,
    TimeSpan Minimum, TimeSpan Maximum, double Rate)
{
    public bool Available => Duration > TimeSpan.Zero;
    public bool Seekable => Available && Maximum > Minimum;

    public static MediaTimeline Read(TimeSpan start, TimeSpan end, TimeSpan position,
        TimeSpan minSeek, TimeSpan maxSeek, bool playing, double? playbackRate, DateTimeOffset updated,
        DateTimeOffset now)
    {
        if (end <= start || (Int128)end.Ticks - start.Ticks > long.MaxValue) return default;
        var duration = end - start;
        var elapsed = TimeSpan.FromTicks(Math.Clamp(position.Ticks, start.Ticks, end.Ticks)) - start;
        return new(start, duration, elapsed, default, default, playbackRate ?? 1);
    }
}
