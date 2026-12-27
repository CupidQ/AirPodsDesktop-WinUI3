namespace AirPodsDesktop.Services;

internal static class MediaTime
{
    public static string Format(TimeSpan value)
    {
        if (value <= TimeSpan.Zero) return "0:00";
        return value.TotalHours < 1 ? $"{value.Minutes}:{value.Seconds:D2}"
            : $"{(long)value.TotalHours}:{value.Minutes:D2}:{value.Seconds:D2}";
    }
}
