using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class PlayerStageTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Art size never competes with playback controls", () =>
        {
            for (int width = 0; width < 1200; width++)
            {
                var plan = PlayerLayout.ForWidth(width);
                Equal(true, plan.CoverSize <= width && plan.CoverSize <= 250);
                if (plan.SideBySide) Equal(true, width - plan.CoverSize - 28 >= 284);
            }
            Equal(false, PlayerLayout.ForWidth(double.NaN).SideBySide);
            Equal(true, PlayerLayout.ForWidth(232).Compact);
        });
        check("Long recordings show hours without wrapping at midnight", () =>
        {
            Equal("59:59", MediaTime.Format(TimeSpan.FromSeconds(3599)));
            Equal("1:00:00", MediaTime.Format(TimeSpan.FromHours(1)));
            Equal("26:03:04", MediaTime.Format(new TimeSpan(1, 2, 3, 4)));
            Equal("0:00", MediaTime.Format(TimeSpan.FromTicks(-1)));
        });
    }
}
