using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class MiniTests
{
    public static void Run(Action<string, Action> check)
    {
        check("View-specific mini sizing survives fractional DPI and small work areas", () =>
        {
            var p = new DesktopPreferences();
            var plan = MiniLayout.For(0, p, true);
            Equal((488, 348), plan.AtScale(1.25, 1024, 640));
            Equal((320, 260), plan.AtScale(2, 320, 260));
            Equal((390, 278), plan.AtScale(double.NaN, 1024, 640));
            Equal(332, MiniLayout.For(3, p with { MiniSize = 1 }, false).Width);
            Equal(540, MiniLayout.For(1, p with { MiniSize = 2 }, false).Width);
            Equal(true, plan.Height > MiniLayout.For(1, p, true).Height);
        });
    }
}
