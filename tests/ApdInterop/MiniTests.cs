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
        check("Every layout remains bounded across high-DPI laptops and small work areas", () =>
        {
            foreach (var scale in new double[] { 1, 1.25, 1.5, 2, 2.5, 3.5 })
            foreach (var preset in new[] { 0, 1, 2 })
            foreach (var mode in new[] { 0, 1, 2, 3 })
            {
                var options = new DesktopPreferences { MiniSize = preset };
                var normal = MiniLayout.For(mode, options, false);
                var large = MiniLayout.For(mode, options with { LargeNumbers = true }, true);
                Equal(true, large.Height >= normal.Height + 34);
                var size = large.AtScale(scale, 1024, 720);
                Equal(true, size.Height is > 0 and <= 720 && size.Width is > 0 and <= 1024);
            }
        });
        check("Keyboard cycling covers every enabled view and returns from strip mode", () =>
        {
            Equal(2, MiniLayout.Cycle(0, true));
            Equal(3, MiniLayout.Cycle(0, false));
            Equal(3, MiniLayout.Cycle(2, true));
            Equal(1, MiniLayout.Cycle(3, true));
            Equal(0, MiniLayout.Cycle(1, true));
            Equal(0, MiniLayout.Resolve(2, false));
            Equal(0, MiniLayout.Resolve(9, true));
        });
        check("Strip frames account for bar density and custom title exactly once", () =>
        {
            var p = new DesktopPreferences();
            foreach (var density in new[] { 0, 1, 2 })
            {
                var plain = MiniLayout.For(1, p with { BarDensity = density }, false);
                var custom = MiniLayout.For(1, p with { BarDensity = density }, true);
                Equal(plain.Height + 34, custom.Height);
                Equal(true, plain.Height >= 50 && plain.Height <= 80);
            }
            Equal(true, MiniLayout.For(1, p with { BarDensity = 1 }, false).Height < MiniLayout.For(1, p, false).Height);
        });
        check("Tab navigation wraps only between visible tabs while the strip stays in the explicit shortcut cycle", () =>
        {
            Equal(3, MiniLayout.Neighbor(0, -1, true));
            Equal(0, MiniLayout.Neighbor(3, 1, true));
            Equal(2, MiniLayout.Neighbor(0, 1, true));
            Equal(0, MiniLayout.Neighbor(3, -1, false));
            Equal(3, MiniLayout.Neighbor(0, 1, false));
            Equal(3, MiniLayout.Neighbor(0, 2, true));
            Equal(0, MiniLayout.Neighbor(3, -2, false));
            Equal(1, MiniLayout.Cycle(3, false));
        });
    }
}
