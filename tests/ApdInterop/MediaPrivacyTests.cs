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
    }
}
