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
    }
}
