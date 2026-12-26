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
        var rate = playbackRate is { } value && double.IsFinite(value) ? value : 1;
        if (playing && updated != default && now > updated && rate != 0)
        {
            double drift = (now - updated).Ticks * rate;
            if (drift >= (duration - elapsed).Ticks) elapsed = duration;
            else if (drift <= -elapsed.Ticks) elapsed = TimeSpan.Zero;
            else elapsed += TimeSpan.FromTicks((long)drift);
        }
        TimeSpan Relative(TimeSpan time) => TimeSpan.FromTicks(Math.Clamp(time.Ticks, start.Ticks, end.Ticks)) - start;
        return new(start, duration, elapsed, Relative(minSeek), Relative(maxSeek), rate);
    }

    public long? SeekTo(TimeSpan target) => Seekable
        ? Start.Ticks + Math.Clamp(target.Ticks, Minimum.Ticks, Maximum.Ticks) : null;

    public long? SeekBy(TimeSpan delta)
    {
        if (delta >= Duration - Position) return SeekTo(Duration);
        if (delta <= -Position) return SeekTo(TimeSpan.Zero);
        return SeekTo(Position + delta);
    }

    public TimeSpan AtPercent(double value)
    {
        if (!double.IsFinite(value) || value <= 0) return TimeSpan.Zero;
        if (value >= 100) return Duration;
        var ticks = Math.Round(Duration.Ticks * (value / 100));
        return ticks >= Duration.Ticks ? Duration : TimeSpan.FromTicks((long)ticks);
    }

    public TimeSpan? UntilEnd()
    {
        if (!Available || Rate <= 0) return null;
        var ticks = (Duration - Position).Ticks / Rate;
        return ticks >= long.MaxValue ? null : TimeSpan.FromTicks((long)ticks);
    }

    public double Step(double seconds) => Available ? Math.Min(100, 100 * seconds / Duration.TotalSeconds) : 1;
}
