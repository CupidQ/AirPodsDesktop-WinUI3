using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class LogPerformanceTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Header scanner preserves mixed endings, partial first record and multiline exceptions", () =>
        {
            const string prefix = "  tail of exception\nline 2";
            const string first = "2026-12-27 12:34:56.007 +08:00 [ERR] first\n  [INF] continuation";
            const string next = "2026-12-27 12:34:57.007 +08:00 [INF] second";
            string[] entries = LogExplorer.Parse(prefix + "\r\n\r\n" + first + " \r\n" + next + "\t\n");
            Equal(true, entries.SequenceEqual([prefix, first, next]));
            Equal((0, 1), LogExplorer.CountLevels(entries));
            Equal(0, LogExplorer.Parse("   \t\n").Length);
            Equal(1, LogExplorer.Parse(first + "\r" + next).Length);
            Equal(2, LogExplorer.Parse(first + "\n" + next).Length);
        });
        check("Grouping compares exact case and stack content without losing the first time", () =>
        {
            const string a = "2026-12-27 12:34:56.007 +08:00 [WRN] check\ntrace";
            const string b = "2026-12-27 14:04:00.007 -10:00 [WRN] check\ntrace";
            string[] rows = [a, "partial", b, b.ToUpperInvariant(), a + "2", "partial"];
            var grouped = LogExplorer.Group(rows).ToArray();
            Equal(true, grouped.SequenceEqual(["×2  " + a, "×2  partial", b.ToUpperInvariant(), a + "2"]));
            var presentation = LogExplorer.SelectRows(rows, "", 0, "", 0);
            Array.Reverse(presentation);
            Equal(a, rows[0]);
            Equal(true, LogExplorer.SelectRows(rows, "", 0, "", -1).SequenceEqual(rows));
            Equal(true, LogExplorer.SelectRows(rows, "", 0, "", 99).SequenceEqual(rows));
        });
        check("Masking starts at the earliest path or field and never crosses a line boundary", () =>
        {
            foreach (string entry in new[] { @"C:\Users\Name\dir username: user", @"username: A C:\Users\Name",
                "https://example.test/path?bearer=1", @"BluetoothLEDevice#token=xxx", "/home/user/a@test.invalid" })
            {
                var masked = LogExplorer.Redact("seen " + entry + "\r\nnext AA-BB-CC-DD-EE-FF\nmail@example.test");
                Equal("seen [已隐藏]\r\nnext [已隐藏]\n[已隐藏]", masked);
                Equal(masked, LogExplorer.Redact(masked));
            }
            Equal("[已隐藏] | [已隐藏]", LogExplorer.Redact("aa:bb:cc:dd:ee:ff | addr_123456abcdef"));
            Equal("No data", LogExplorer.Redact("No data"));
        });
    }
}
