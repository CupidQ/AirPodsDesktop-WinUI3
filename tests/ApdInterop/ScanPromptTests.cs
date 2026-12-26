using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class ScanPromptTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Unavailable, paused and denied radio states choose appropriate remediation", () =>
        {
            Equal(SearchAction.Start, ScanPrompt.For(false, new(0)).Action);
            Equal(SearchAction.Permissions, ScanPrompt.For(false, new(8)).Action);
            Equal(SearchAction.Start, ScanPrompt.For(false, new(2)).Action);
            Equal(SearchAction.Bluetooth, ScanPrompt.For(false, new(7)).Action);
            Equal(SearchAction.None, ScanPrompt.For(false, new(5)).Action);
            Equal(SearchAction.None, ScanPrompt.For(false, new(6)).Action);
            Equal("正在寻找", ScanPrompt.For(true, new(8)).Badge);
        });
        check("A locked filter is diagnosed before range, never above permissions", () =>
        {
            Equal(SearchAction.Address, ScanPrompt.For(true, new(0), true, -50).Action);
            Equal(SearchAction.Range, ScanPrompt.For(true, new(0), false, -55).Action);
            Equal(SearchAction.Bluetooth, ScanPrompt.For(true, new(0), false, -80).Action);
            Equal(SearchAction.Permissions, ScanPrompt.For(false, new(8), true, -55).Action);
        });
    }
}
