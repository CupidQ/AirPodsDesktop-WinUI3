using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class MediaSourcesTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Opening another tab preserves source positions even when Windows reorders tabs", () =>
        {
            var list = new MediaSources<object>();
            var a = new object();
            var b = new object();
            var c = new object();
            list.Reconcile([a, b]);
            var incoming = list.Reconcile([b, c, a, c]);
            Equal(3, incoming.Count);
            Equal(a, incoming[0]);
            Equal(b, incoming[1]);
            Equal(c, incoming[2]);
            Equal(b, list.Reconcile([c, b])[0]);
            Equal(0, list.Reconcile([]).Count);
        });
    }
}
