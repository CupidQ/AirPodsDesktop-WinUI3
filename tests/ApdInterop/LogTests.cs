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
        check("private fields and query strings are removed without crossing line boundaries", () =>
        {
            foreach (string field in new[] { "DeviceName = Alice 的 AirPods", "设备名: 小明",
                "username: alex", "Authorization: Bearer sample", "https://local.test/x?q=private", "address=123456" })
                Equal("[已隐藏]\n[INF] next", LogExplorer.Redact(field + "\n[INF] next"));
            var text = LogExplorer.Redact("C:\\Users\\me\\x\nmail@test.com\nDevice=示例");
            Equal(text, LogExplorer.Redact(text));
        });
        check("rolling comparisons preserve repeats and reject disjoint windows", () =>
        {
            Equal("b|b", string.Join("|", LogExplorer.Added(["a","b"], ["b","b","b"])!));
            Equal("a", string.Join("|", LogExplorer.Added(["a","a","b"], ["a","b","a"])!));
            Equal(0, LogExplorer.Added(["a","b"], ["a","b"])!.Length);
            Equal(1, LogExplorer.Added([], ["new"])!.Length);
            Equal<string[]?>(null, LogExplorer.Added(["a"], ["b"]));
        });
        check("file selector accepts daily and size-rolled parts inside its own folder", () =>
        {
            foreach (var file in new[] { "apd-20261001.log", "apd-20261001_001.log", "apd-20261001_1000.log" })
                Equal(true, LogFileSet.IsPart(file));
            foreach (var file in new[] { "../apd-20261001.log", @"..\apd-20261001.log", "apd-personal.log",
                "apd-20261001_.log", "apd-20261001.log.bak", "apd-20261001_1234A.log", "apd-.log" })
                Equal(false, LogFileSet.IsPart(file));
        });
        check("read selects the latest part, keeps older files selectable and skips missing logs", () =>
        {
            var directory = Directory.CreateTempSubdirectory("apd-log-");
            try
            {
                string original = Path.Combine(directory.FullName, "apd-20260428.log");
                File.WriteAllText(original, "[WRN] first");
                File.SetLastWriteTimeUtc(original, DateTime.UtcNow.AddDays(-1));
                File.WriteAllText(Path.Combine(directory.FullName, "apd-20260428_001.log"), "[INF] new\ntrace");
                File.WriteAllText(Path.Combine(directory.FullName, "apd-other.log"), "ignore");
                Equal(2, LogFileSet.Recent(directory.FullName, default).Length);
                var window = LogFileSet.Read(directory.FullName, null, default);
                Equal("apd-20260428_001.log", window.Source);
                Equal("[INF] new" + Environment.NewLine + "trace", window.Entries.Single());
                Equal("[WRN] first", LogFileSet.Read(directory.FullName, Path.GetFileName(original), default).Entries.Single());
                Equal(true, LogFileSet.Read(directory.FullName, "apd-20260401.log", default).Error != null);
            }
            finally { directory.Delete(true); }
        });
        check("topic and exclusion predicates include the whole exception", () =>
        {
            string[] entries = ["[WRN] 输出失败\nAudio unavailable", "[ERR] MagicAAP unavailable",
                "[WRN] 对话感知\nignored", "[INF] volume"];
            Equal("[ERR] MagicAAP unavailable", LogExplorer.SelectRows(entries, "", 1, " IgNored ", 4).Single());
            Equal(entries[0], LogExplorer.SelectRows(entries, "UNAVAILABLE", 1, "", 5).Single());
            Equal(0, LogExplorer.SelectRows(entries, "Audio", 2, "", 5).Length);
        });
        check("statistics export never copies arbitrary message text", () =>
        {
            var summary = LogExplorer.Totals(["[WRN] Zhang", "[ERR] user information", "[FTL] user", "[INF] private"]);
            Equal("日志尾部共 4 条记录\n警告 1 条\n错误及严重错误 2 条", summary);
        });
    }
}
