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
    }
}
