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
        check("local paths, UNC names, Windows device instances and address forms are masked", () =>
        {
            foreach (var path in new[] { @"C:\Users\测试 用户\语音.mp3", @"\\server\旅行\私人目录",
                "d:/工作/项目", "file:///C:/app/设备", @"BTHENUM\DEV_001122334455\私人", "/home/alex/music" })
                Equal("error [已隐藏]\nnext", LogExplorer.Redact("error " + path + "\nnext"));
            Equal("[已隐藏] [已隐藏]", LogExplorer.Redact("0x001122334455 AA-BB-CC-DD-EE-FF"));
        });
        check("Windows audio endpoint and account identities stay local", () =>
        {
            var guid = "de305d54-75b4-431b-adb2-eb6b9e546014";
            var sid = "S-1-5-21-100-971-17-42";
            Equal("{[已隐藏]} [已隐藏]", LogExplorer.Redact($"{{{guid}}} {sid}"));
            Equal("2026-10-11 12:30:01.120 +08:00 [WRN]", LogExplorer.Redact("2026-10-11 12:30:01.120 +08:00 [WRN]"));
        });
    }
}
