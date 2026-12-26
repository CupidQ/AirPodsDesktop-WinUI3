using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class QuietHoursTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Day and overnight windows have inclusive starts and exclusive ends", () =>
        {
            var day = new DateTime(2026, 12, 25);
            var p = new DesktopPreferences { QuietNight = true };
            Equal(false, QuietHours.Scheduled(p, day.AddHours(21).AddMinutes(59)));
            Equal(true, QuietHours.Scheduled(p, day.AddHours(22)));
            Equal(true, QuietHours.Scheduled(p, day.AddMinutes(479)));
            Equal(false, QuietHours.Scheduled(p, day.AddHours(8)));
            p = p with { QuietFrom = 600, QuietUntil = 675 };
            Equal(false, QuietHours.Scheduled(p, day));
            Equal(true, QuietHours.Scheduled(p, day.AddMinutes(600)));
            Equal(false, QuietHours.Scheduled(p, day.AddMinutes(675)));
        });
    }
}
