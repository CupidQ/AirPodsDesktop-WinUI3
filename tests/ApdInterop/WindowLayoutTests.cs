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
    }
}
