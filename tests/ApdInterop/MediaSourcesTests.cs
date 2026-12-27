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
        check("Manual selection survives changes to the system session", () =>
        {
            var after = new MediaSources<object>();
            var current = new object();
            var selected = new object();
            after.Reconcile([current, selected]);
            Equal(selected, after.Select(selected, current, false));
            Equal(current, after.Select(selected, current, true));
            Equal(true, after.Select(selected, null, true) == null);
            after.Reconcile([current]);
            Equal(current, after.Select(selected, null, false));
        });
        check("Same-name sessions have stable suffixes without retaining old sessions", () =>
        {
            var list = new MediaSources<object>();
            var first = new object();
            var second = new object();
            var third = new object();
            list.Reconcile([first, second]);
            Equal("Music", list.Label(first, "Music"));
            Equal("Music  ·  2", list.Label(second, "Music"));
            list.Reconcile([second, third]);
            Equal("Music  ·  2", list.Label(second, "Music"));
            Equal("Music", list.Label(third, "Music"));
        });
        check("Names omit executable paths and package suffixes", () =>
        {
            Equal("应用", MediaSources<object>.Readable(" 应用 ", "anything"));
            Equal("Player", MediaSources<object>.Readable(null, @"C:\Users\test\Player.exe"));
            Equal("Contoso.Radio", MediaSources<object>.Readable("", "Contoso.Radio_123!Radio"));
            Equal("媒体应用", MediaSources<object>.Readable(null, ""));
            Equal(false, MediaSources<object>.Readable(new string('X', 95) + "🎧", null).Contains("�"));
        });
        check("Source matching uses identity even for equal names and a stale system session", () =>
        {
            var list = new MediaSources<string>();
            var one = new string('A', 3);
            var two = new string('A', 3);
            var stale = new string('A', 3);
            Equal(2, list.Reconcile([one, two]).Count);
            Equal(true, ReferenceEquals(two, list.Select(two, one, false)));
            Equal(true, ReferenceEquals(one, list.Select(two, one, true)));
            Equal(true, list.Select(two, stale, true) == null);
            list.Reconcile([]);
            Equal(true, list.Select(one, two, false) == null);
        });
    }
}
