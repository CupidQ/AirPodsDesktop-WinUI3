using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class LogTests
{
    public static void Run(Action<string, Action> check)
    {
        check("severity comes from the record header, never its quoted errors", () =>
        {
            Equal(0, LogExplorer.Level("2026-02-01 00:00:00 [INF] previous [ERR]"));
            Equal(1, LogExplorer.Level("[WRN] failed\n[FTL] nested"));
            Equal(2, LogExplorer.Level("[FTL] failed"));
            Equal(0, LogExplorer.Level("[E"));
        });
    }
}
