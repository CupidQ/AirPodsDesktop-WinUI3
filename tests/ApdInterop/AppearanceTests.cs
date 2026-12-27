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
        check("Later preview and changes elsewhere supersede the trial", () =>
        {
            var t = new ThemeTrial();
            Equal(false, t.Preview("dark", "unknown", 0));
            t.Preview("light", "dark", 0);
            t.Preview("light", "system", 19000);
            Equal(19, t.Remaining(20000));
            Equal(null, t.Finish("dark", 20000, true));
            t.Preview("light", "system", 10);
            t.Preview("light", "light", 11);
            Equal(false, t.Active);
        });
        check("Unrelated preferences cannot terminate a theme trial", () =>
        {
            var t = new ThemeTrial();
            t.Preview("system", "light", 100);
            Equal(false, t.IsOutdated("system"));
            Equal(true, t.IsOutdated("dark"));
            Equal(null, t.Finish("dark", 1100, true));
        });
    }
}
