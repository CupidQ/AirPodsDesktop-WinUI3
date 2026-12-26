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
        check("Overnight quiet hours follow the day of the start, including Sunday wraparound", () =>
        {
            var friday = new DateTime(2026, 12, 25, 23, 0, 0);
            var p = new DesktopPreferences { QuietNight = true, QuietDays = 62 };
            Equal(true, QuietHours.Scheduled(p, friday));
            Equal(true, QuietHours.Scheduled(p, friday.AddHours(5)));
            Equal(false, QuietHours.Scheduled(p, friday.AddDays(1)));
            Equal(false, QuietHours.Scheduled(p, friday.AddDays(2).AddHours(5)));
            p = p with { QuietDays = 64 };
            Equal(true, QuietHours.Scheduled(p, friday.AddDays(1).AddHours(5)));
        });
        check("Matching endpoints represent a full day and have a visible unambiguous label", () =>
        {
            var p = new DesktopPreferences { QuietNight = true, QuietFrom = 540, QuietUntil = 540, QuietDays = 2 };
            var monday = new DateTime(2026, 12, 28, 9, 0, 0);
            Equal(false, QuietHours.Scheduled(p, monday.AddSeconds(-1)));
            Equal(true, QuietHours.Scheduled(p, monday.AddDays(1).AddSeconds(-1)));
            Equal(false, QuietHours.Scheduled(p, monday.AddDays(1)));
            Equal("周一 09:00 起 24 小时", QuietHours.Description(p));
            Equal(false, QuietHours.Scheduled(p with { QuietNight = false }, monday));
            Equal(127, (p with { QuietDays = 0 }).Validated().QuietDays);
        });
        check("Temporary mute uses elapsed time, is replaceable and never survives cancellation", () =>
        {
            var q = new QuietHours();
            q.Snooze(60, 1000);
            Equal(true, q.Muted(3600999));
            Equal(false, q.Muted(3601000));
            q.Snooze(30, 5000);
            Equal(29d, q.Remaining(65000).TotalMinutes);
            q.Snooze(0, 65000);
            Equal(TimeSpan.Zero, q.Remaining(65000));
        });
        check("Manual mute supersedes scheduled and focus rules, cancelling one preserves the others", () =>
        {
            var q = new QuietHours();
            var p = new DesktopPreferences { QuietNight = true, QuietFocus = true };
            var midnight = new DateTime(2027, 1, 1);
            q.Snooze(15, 0);
            Equal(QuietHours.Reason.Manual, q.Check(p, midnight, 100, true));
            q.Snooze(0, 100);
            Equal(QuietHours.Reason.Scheduled, q.Check(p, midnight, 100, true));
            Equal(QuietHours.Reason.Focusing, q.Check(p, midnight.AddHours(12), 100, true));
            Equal(QuietHours.Reason.None, q.Check(p, midnight.AddHours(12), 100, false));
        });
        check("Next visible transition crosses midnight, skips weekends and merges contiguous days", () =>
        {
            var p = new DesktopPreferences { QuietNight = true, QuietDays = 62 };
            var friday = new DateTime(2026, 12, 25, 23, 30, 0);
            Equal(friday.Date.AddDays(1).AddHours(8), QuietHours.NextChange(p, friday)!.Value);
            Equal(friday.Date.AddDays(3).AddHours(22), QuietHours.NextChange(p, friday.AddDays(1))!.Value);
            p = p with { QuietFrom = 0, QuietUntil = 0 };
            Equal(friday.Date.AddDays(1), QuietHours.NextChange(p, friday.AddDays(-1))!.Value);
            Equal<DateTime?>(null, QuietHours.NextChange(p with { QuietDays = 127 }, friday));
        });
        check("Every minute of a full week matches independent interval expansion", () =>
        {
            var start = new DateTime(2026, 12, 27);
            foreach (var (days, from, until) in new[] { (62, 1305, 375), (65, 390, 570), (83, 345, 345), (127, 0, 0) })
            {
                var p = new DesktopPreferences { QuietNight = true, QuietDays = days, QuietFrom = from, QuietUntil = until };
                bool[] expected = new bool[7 * 1440];
                for (int day = 0; day < 7; day++)
                {
                    if ((days & (1 << day)) == 0) continue;
                    int length = until - from;
                    if (length <= 0) length += 1440;
                    for (int i = 0; i < length; i++) expected[(day * 1440 + from + i) % expected.Length] = true;
                }
                for (int minute = 0; minute < expected.Length; minute++)
                    Equal(expected[minute], QuietHours.Scheduled(p, start.AddMinutes(minute)));
            }
        });
    }
}
