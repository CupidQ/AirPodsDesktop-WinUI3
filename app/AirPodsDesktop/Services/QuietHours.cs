namespace AirPodsDesktop.Services;

internal sealed class QuietHours
{
    public static bool Scheduled(DesktopPreferences p, DateTime local)
    {
        if (!p.QuietNight) return false;
        int time = local.Hour * 60 + local.Minute;
        if (p.QuietFrom < p.QuietUntil) return time >= p.QuietFrom && time < p.QuietUntil;
        return time >= p.QuietFrom || time < p.QuietUntil;
    }
}
