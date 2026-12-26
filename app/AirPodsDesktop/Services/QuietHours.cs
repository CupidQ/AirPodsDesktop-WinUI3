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

    public static string Description(DesktopPreferences p)
    {
        if (!p.QuietNight) return "定时免打扰已关闭";
        string days = p.QuietDays switch
        {
            127 => "每天",
            62 => "工作日",
            65 => "周末",
            _ => string.Join("、", Enumerable.Range(1, 7).Select(d => d % 7)
                .Where(d => (p.QuietDays & (1 << d)) != 0).Select(d => "周" + "日一二三四五六"[d]))
        };
        static string Clock(int value) => $"{value / 60:00}:{value % 60:00}";
        if (p.QuietFrom == p.QuietUntil) return $"{days} {Clock(p.QuietFrom)} 起 24 小时";
        string tail = p.QuietFrom > p.QuietUntil ? "次日 " : "";
        return $"{days} {Clock(p.QuietFrom)} 至 {tail}{Clock(p.QuietUntil)}";
    }
}
