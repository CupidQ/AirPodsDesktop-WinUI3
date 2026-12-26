using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class ChapterTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Nearby marks form a shared hit target and retain every note", () =>
        {
            var b = new BookmarkBook();
            foreach (var at in new[] { 0, 1, 2, 30, 31, 99, 100 }) b.Add(TimeSpan.FromSeconds(at), "n");
            var groups = ChapterLayout.Arrange(b.Rows, TimeSpan.FromSeconds(100), 240);
            Equal(3, groups.Count);
            Equal(3, groups[0].Items.Count);
            Equal(2, groups[^1].Items.Count);
            Equal(true, groups.SelectMany(g => g.Items).SequenceEqual(b.Rows));
        });
    }
}
