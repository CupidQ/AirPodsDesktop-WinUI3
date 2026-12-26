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
    }
}
