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
        check("Chapter ends skip duplicates and honor the actual track duration", () =>
        {
            var b = new BookmarkBook();
            var a = b.Add(TimeSpan.FromSeconds(4), "one")!;
            b.Add(TimeSpan.FromSeconds(4), "two");
            b.Add(TimeSpan.FromSeconds(18), "three");
            var at = TimeSpan.FromSeconds(11);
            var segment = ChapterLayout.Current(b.Rows, at, TimeSpan.FromSeconds(30))!.Value;
            Equal(a, segment.Start);
            Equal(50d, segment.PercentAt(at));
            Equal(TimeSpan.FromSeconds(18), segment.End);
            Equal(false, ChapterLayout.Current(b.Rows, default, TimeSpan.FromMinutes(1)).HasValue);
            Equal(TimeSpan.FromSeconds(13), ChapterLayout.Current(b.Rows, at, TimeSpan.FromSeconds(13))!.Value.End);
        });
    }
}
