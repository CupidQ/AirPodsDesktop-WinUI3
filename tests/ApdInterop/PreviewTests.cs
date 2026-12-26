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
    }
}
