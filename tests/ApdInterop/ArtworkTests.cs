using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class ArtworkTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Portrait and landscape media art stay bounded at any display scale", () =>
        {
            Equal(new CoverPlan(250, 250), CoverPlan.For(1200, 1200, 250));
            Equal(new CoverPlan(500, 250), CoverPlan.For(2400, 1200, 250));
            Equal(new CoverPlan(1, 768), CoverPlan.For(1, uint.MaxValue, 390));
            Equal(new CoverPlan(64, 64), CoverPlan.For(64, 64, 810));
            Equal(default(CoverPlan), CoverPlan.For(64, 0, 10));
            Equal(default(CoverPlan), CoverPlan.For(1024, 768, double.NaN));
            Equal(new CoverPlan(768, 768), CoverPlan.For(2400, 2400, 960));
        });
    }
}
