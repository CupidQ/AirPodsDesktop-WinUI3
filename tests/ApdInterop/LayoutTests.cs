using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class LayoutTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Transport fits narrow windows and never exposes disabled components", () =>
        {
            for (int w = 170; w <= 1200; w++)
            {
                var plan = BarLayout.Fit(w, new(), true, true, true);
                int consumed = 112 + (plan.Name ? 112 : 0) + (plan.Tracks ? 92 : 0) +
                    (plan.Volume ? 46 : 0) + (plan.Scan ? 46 : 0) + (plan.Sleep ? 96 : 0);
                Equal(true, consumed <= w);
                var quiet = BarLayout.Fit(w, new() { HideTracks = true, HideScan = true }, false, false, false);
                Equal(false, quiet.Volume || quiet.Tracks || quiet.Scan || quiet.NowPlaying || quiet.Sleep);
                Equal(w >= 680, plan.Center);
            }
        });
        check("Audio access survives small mini widths ahead of secondary controls", () =>
        {
            var basic = new DesktopPreferences();
            Equal(true, BarLayout.Fit(302, basic, true, true, false).Volume);
            Equal(false, BarLayout.Fit(302, basic, true, true, false).Scan);
            var wide = BarLayout.Fit(790, basic, true, true, true);
            Equal(true, wide.Center && wide.Tracks && wide.NowPlaying && wide.Sleep && wide.DeviceIcon);
            var tiny = BarLayout.Fit(200, basic, true, true, false);
            Equal(false, tiny.Name || tiny.Sleep || tiny.Volume || tiny.Tracks);
        });
        check("No secondary controls reappear when width drops below the text minimum", () =>
        {
            for (int w = 96; w < 224; w++)
            {
                var row = BarLayout.Fit(w, new(), true, true, true);
                Equal(default(BarLayout), row);
            }
        });
    }
}
