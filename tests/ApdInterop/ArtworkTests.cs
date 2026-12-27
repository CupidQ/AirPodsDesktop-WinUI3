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
        check("Ambient color ignores transparent and grayscale pixels", () =>
        {
            Equal(SleeveTint.Sunset, SleeveTint.FromPixels([]));
            Equal(SleeveTint.Sunset, SleeveTint.FromPixels([208, 206, 214, 255, 230, 5, 10, 9]));
            Equal(new SleeveTint(12, 125, 240), SleeveTint.FromPixels([240, 125, 12, 255, 0, 0, 0, 255, 255, 255]));
            Equal(new SleeveTint(125, 0, 125), SleeveTint.FromPixels([250, 0, 0, 255, 0, 0, 250, 255]));
        });
        check("Scaled image plans cannot round beyond either source or the edge ceiling", () =>
        {
            var rng = new Random(842);
            for (int i = 0; i < 1024; i++)
            {
                uint width = (uint)rng.Next(1, 50000), height = (uint)rng.Next(1, 50000);
                var size = CoverPlan.For(width, height, rng.NextDouble() * 3000);
                Equal(true, size.Width > 0 && size.Width <= width && size.Width <= CoverPlan.MaxEdge);
                Equal(true, size.Height > 0 && size.Height <= height && size.Height <= CoverPlan.MaxEdge);
            }
        });
    }
}
