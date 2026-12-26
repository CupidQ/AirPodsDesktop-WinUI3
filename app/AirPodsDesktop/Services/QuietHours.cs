namespace AirPodsDesktop.Services;

internal sealed class QuietHours
{
    public static bool Scheduled(DesktopPreferences p, DateTime local)
    {
        if (!p.QuietNight) return false;
        int time = local.Hour * 60 + local.Minute;
        int day = (int)local.DayOfWeek;
        if (p.QuietFrom < p.QuietUntil)
        {
            if (time < p.QuietFrom || time >= p.QuietUntil) return false;
        }
        else if (time < p.QuietUntil)
        {
            // The early-morning tail belongs to the previous start day.
            day = (day + 6) % 7;
        }
        else if (time < p.QuietFrom) return false;
        return (p.QuietDays & (1 << day)) != 0;
    }
}
