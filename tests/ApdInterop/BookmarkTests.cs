using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class BookmarkTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Same timestamp and note still produce independent rows", () =>
        {
            var b = new BookmarkBook();
            var a = b.Add(TimeSpan.FromSeconds(10), "one")!;
            var c = b.Add(TimeSpan.FromSeconds(10), "one")!;
            b.Add(TimeSpan.Zero, "intro");
            Equal(false, a == c);
            Equal(a, b.Rows[1]);
            Equal(c, b.Rows[2]);
        });
        check("Editing the second duplicate never changes the first", () =>
        {
            var b = new BookmarkBook();
            var a = b.Add(default, "same")!;
            var c = b.Add(default, "same")!;
            var next = b.Rename(c, "  new  ")!;
            Equal(a, b.Rows[0]);
            Equal("new", b.Rows[1].Note);
            Equal(c.Id, next.Id);
            Equal(true, b.Rename(c, "stale") == null);
        });
    }
}
