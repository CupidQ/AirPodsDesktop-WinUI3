using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class MediaPrivacyTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Privacy exclusion survives section title changes and localization", () =>
        {
            var renamed = StyleOption.All.Select(option => option with { Section = "Personalization" }).ToArray();
            Equal(true, renamed.Single(o => o.Key == "ConcealTracks").Private);
            Equal(true, renamed.Single(o => o.Key == "NoCovers").Private);
            Equal(false, renamed.Single(o => o.Key == "MiniView").Private);
        });
        check("Temporary privacy wins over local reveal and invalidates delayed results", () =>
        {
            var media = new MediaVisibility();
            Equal(false, media.CanReveal);
            media.Configure(true, true, false);
            int old = media.Version;
            Equal(false, media.ShowByDefault);
            Equal(true, media.CanShow(old, true));
            media.Configure(true, false, true);
            Equal(false, media.CanShow(media.Version, true));
            media.Configure(true, false, false);
            Equal(false, media.CanShow(old, true));
            Equal(true, media.ShowByDefault);
            media.Configure(false, false, false);
            Equal(false, media.CanShow(media.Version, true));
        });
        check("All privacy and feature combinations constrain panel reveal", () =>
        {
            var media = new MediaVisibility();
            foreach (var enabled in new[] { true, false })
            foreach (var concealed in new[] { true, false })
            foreach (var shield in new[] { true, false })
            {
                int prior = media.Version;
                if (media.Configure(enabled, concealed, shield)) Equal(false, media.CanShow(prior, true));
                int live = media.Version;
                Equal(enabled && !shield && !concealed, media.CanShow(live));
                Equal(enabled && !shield, media.CanShow(live, true));
                Equal(false, media.Configure(enabled, concealed, shield));
                Equal(live, media.Version);
            }
        });
    }
}
