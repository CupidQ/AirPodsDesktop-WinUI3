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
        check("Every mark remains reachable as the viewport changes from tiny to desktop", () =>
        {
            var notes = new BookmarkBook();
            for (int i = 0; i < 80; i++) notes.Add(TimeSpan.FromSeconds(i * i), "a");
            foreach (int width in new[] { 32, 45, 60, 110, 280, 470, 1320 })
            {
                var g = ChapterLayout.Arrange(notes.Rows, TimeSpan.FromSeconds(6000), width);
                Equal(true, g.SelectMany(x => x.Items).SequenceEqual(notes.Rows));
                for (int i = 0; i < g.Count; i++)
                {
                    Equal(true, g[i].Left >= 0 && g[i].Left + ChapterLayout.Target <= width);
                    if (i != 0) Equal(true, g[i].Left - g[i-1].Left >= ChapterLayout.Target);
                }
            }
            Equal(0, ChapterLayout.Arrange(notes.Rows, default, 600).Count);
            Equal(0, ChapterLayout.Arrange(notes.Rows, TimeSpan.FromHours(1), double.NaN).Count);
        });
        check("Very close future marks are not skipped; reverse ignores current playback jitter", () =>
        {
            var b = new BookmarkBook();
            var a = b.Add(TimeSpan.FromSeconds(3), "a")!;
            b.Add(TimeSpan.FromSeconds(3.9), "b");
            var c = b.Add(TimeSpan.FromSeconds(4.1), "c")!;
            var at = TimeSpan.FromSeconds(4);
            Equal(a, ChapterLayout.Adjacent(b.Rows, at, false)!);
            Equal(c, ChapterLayout.Adjacent(b.Rows, at, true)!);
            Equal(true, ChapterLayout.Adjacent(b.Filter("b"), at, true) == null);
            Equal(true, ChapterLayout.Adjacent(b.Rows, TimeSpan.MaxValue, true) == null);
        });
    }
}
