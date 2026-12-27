using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class PreviewTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Preview captions are bounded, single line and do not split a surrogate pair", () =>
        {
            Equal("未提供标题", MediaCaption.From("\n ", "").Title);
            Equal("a b", MediaCaption.From(" a\nb", null).Title);
            var longTitle = MediaCaption.From(new string('t', 511) + "🎧", "");
            Equal(true, longTitle.Title.EndsWith("…"));
            Equal(false, char.IsHighSurrogate(longTitle.Title[^2]));
        });
        check("One immutable preview carries the selected metadata, clock and rate", () =>
        {
            var frame = new MediaFrame(MediaCaption.From("test", "artist"),
                new(default, TimeSpan.FromHours(2), TimeSpan.FromMinutes(30), default, default, 1.5), "playing", true);
            Equal(25d, frame.Progress);
            Equal("30:00 / 2:00:00", frame.Clock);
            Equal(true, frame.Rate.EndsWith("×"));
            Equal("", MediaFrame.Missing.Clock);
            Equal(0d, MediaFrame.Failed.Progress);
        });
        check("Unchanged previews reuse titles; changed songs or sessions never share data", () =>
        {
            var preview = new MediaPreview();
            var a = new object();
            var caption = MediaCaption.From("one", "artist");
            preview.Remember(a, 1, 20, caption);
            Equal(caption, preview.Cached(a, 1, true, 30019)!);
            Equal(true, preview.Cached(a, 1, true, 30020) == null);
            Equal(true, preview.Cached(new object(), 1, true, 30) == null);
            Equal(true, preview.Cached(a, 2, true, 30) == null);
            Equal(true, preview.Cached(a, 1, false, 3020) == null);
            Equal(true, preview.Cached(a, 1, false, 19) == null);
            preview.Clear();
            Equal(true, preview.Cached(a, 1, true, 31) == null);
        });
        check("Closing a preview cancels outstanding work and permits immediate reopen", () =>
        {
            var cache = new MediaPreview();
            var source = new object();
            var pending = new TaskCompletionSource<MediaCaption>(TaskCreationOptions.RunContinuationsAsynchronously);
            var first = cache.ReadAsync(source, 1, true, _ => pending.Task, () => true);
            cache.Clear();
            var current = MediaCaption.From("second", "artist");
            Equal(current, cache.ReadAsync(source, 2, true, _ => Task.FromResult(current), () => true).Result!);
            pending.TrySetResult(MediaCaption.From("first", ""));
            Equal(true, first.Result == null);
            Equal(current, cache.Cached(source, 2, true, Environment.TickCount64)!);
        });
        check("Thirty visible progress updates reuse one observed title and no calls after shielding", () =>
        {
            var preview = new MediaPreview();
            var source = new object();
            int calls = 0;
            Task<MediaCaption> Load(CancellationToken _) { calls++; return Task.FromResult(new MediaCaption("a", "b")); }
            for (int i = 0; i < 30; i++)
                Equal("a", preview.ReadAsync(source, 4, true, Load, () => true).Result!.Title);
            Equal(1, calls);
            Equal(true, preview.ReadAsync(source, 4, true, Load, () => false).Result == null);
            Equal(1, calls);
            Equal("a", preview.ReadAsync(source, 5, true, Load, () => true).Result!.Title);
            Equal(2, calls);
        });
        check("Metadata completing after the OS changes sessions is dropped and never cached", () =>
        {
            var preview = new MediaPreview();
            var source = new object();
            bool current = true;
            var value = new TaskCompletionSource<MediaCaption>();
            var request = preview.ReadAsync(source, 10, true, _ => value.Task, () => current);
            current = false;
            value.SetResult(new MediaCaption("stale", ""));
            Equal(true, request.Result == null);
            Equal(true, preview.Cached(source, 10, true, Environment.TickCount64) == null);
        });
    }
}
