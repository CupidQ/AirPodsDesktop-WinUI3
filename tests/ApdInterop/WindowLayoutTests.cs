using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class WindowLayoutTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Rescuing a window from a missing display accounts for the taskbar", () =>
        {
            var saved = new WindowRect(-2050, -300, 1600, 920);
            Equal(new WindowRect(56, 0, 1224, 720), saved.Inside(new(56, 0, 1224, 720)));
            Equal(new WindowRect(120, 80, 640, 480), new WindowRect(120, 80, 640, 480).Inside(new(0, 0, 1200, 720)));
            Equal(saved, saved.Inside(default));
        });
        check("Odd-width monitors have neither a gap nor an overlap between the two halves", () =>
        {
            var area = new WindowRect(-1921, -120, 1921, 1040);
            Equal(new WindowRect(-1921, -120, 960, 1040), area.Arrange(area, "Left", 1));
            Equal(new WindowRect(-961, -120, 961, 1040), area.Arrange(area, "Right", 1));
            Equal(new WindowRect(-560, -120, 560, 1040), area.Arrange(area, "Sidebar", 1.25));
        });
        check("Four corners use equal margins at 150 percent and shrink safely in a tight space", () =>
        {
            var area = new WindowRect(-1000, -640, 1000, 640);
            var small = new WindowRect(20, 20, 400, 200);
            Equal(new WindowRect(-424, -224, 400, 200), small.Dock(area, "RB", 1.5));
            Equal(new WindowRect(-976, -616, 400, 200), small.Dock(area, "LT", 1.5));
            Equal(new WindowRect(1, 0, 400, 200), small.Dock(new(0, 0, 402, 200), "RT", 1.5));
            Equal(area, new WindowRect(0, 0, 2000, 1300).Dock(area, "LB", 2));
        });
        check("A manual drag releases docking, fractional rounding does not", () =>
        {
            var start = new WindowRect(-1600, 410, 300, 220);
            Equal(true, start.Near(start with { X = -1602, Y = 412 }));
            Equal(false, start.Near(start with { X = -1603 }));
            Equal(false, start.Near(start with { Y = int.MinValue }));
        });
        check("Tray rescue leaves intentionally overhanging windows alone if the title is usable", () =>
        {
            var area = new WindowRect(0, 48, 1280, 720);
            Equal(false, new WindowRect(40, 12, 980, 760).TitleVisible(area));
            Equal(false, new WindowRect(1190, 200, 660, 520).TitleVisible(area));
            Equal(true, new WindowRect(730, 80, 660, 700).TitleVisible(area));
        });
        check("All placements stay inside portrait, landscape and offset work areas", () =>
        {
            var original = new WindowRect(2134, -1400, 1326, 800);
            foreach (var area in new WindowRect[] { new(-1824, -1080, 1824, 1032), new(0, 1200, 720, 1280), new(80, 0, 4095, 2160) })
            foreach (string mode in new[] { "Left", "Right", "Center", "Sidebar" })
            foreach (double scale in new[] { 1, 1.25, 1.5, 2.5, 4 })
            {
                var next = original.Arrange(area, mode, scale);
                Equal(next, next.Inside(area));
                Equal(true, next.TitleVisible(area));
                foreach (string anchor in new[] { "LT", "RT", "LB", "RB" })
                {
                    var docked = original.Dock(area, anchor, scale);
                    Equal(docked, docked.Inside(area));
                    Equal(docked, docked.Dock(area, anchor, scale));
                }
            }
        });
    }
}
