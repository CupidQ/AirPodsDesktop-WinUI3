using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class AppearanceTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Theme preview, timed undo and user confirmation are distinct", () =>
        {
            var t = new ThemeTrial();
            Equal(true, t.Preview("system", "dark", 400));
            Equal("dark", t.Pending);
            Equal(20, t.Remaining(400));
            Equal(1, t.Remaining(20399));
            Equal(null, t.Finish("system", 20400, true));
            Equal(false, t.Active);
            t.Preview("system", "light", 100);
            Equal("light", t.Finish("system", 200, true));
            Equal(null, t.Finish("system", 200, true));
            t.Preview("system", "dark", 220);
            Equal(null, t.Finish("system", 222, false));
        });
    }
}
