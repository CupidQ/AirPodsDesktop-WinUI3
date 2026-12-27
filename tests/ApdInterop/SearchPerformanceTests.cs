using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class SearchPerformanceTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Same-name ties preserve pinned ordering, previous run ordering and safety filters", () =>
        {
            Tool Entry(string group, bool safe = true) =>
                new(group, "电量", "趋势", () => throw new Exception("Unexpected invocation"), safe);
            var a = Entry("设备");
            var b = Entry("续航分析");
            var c = Entry("充电检查", false);
            Tool[] entries = [a, b, c];
            Tool[] Find(string section, bool alphabetical) => ToolIndex.Filter(entries, section,
                " 电量  趋势 ", [b.Key, c.Key], [a.Key, c.Key, b.Key], true, alphabetical);
            Equal(true, Find(ToolIndex.All, true).SequenceEqual([b, a]));
            Equal(true, Find(ToolIndex.All, false).SequenceEqual([b, a]));
            Equal(true, Find(ToolIndex.Recent, true).SequenceEqual([a, b]));
            Equal(true, Find(ToolIndex.Recent, false).SequenceEqual([b, a]));
            Equal(true, Find(ToolIndex.Pinned, false).SequenceEqual([b]));
            Equal(true, Find(ToolIndex.Common, true).SequenceEqual([a, b]));
            Equal(a.Key, (a with { Manual = true }).Key);
        });
        check("Command ranking keeps group, separator, help, multi-token and stable blank searches", () =>
        {
            QuickCommand[] commands = [new("操作", "通知", "提醒 BATTERY", () => throw new Exception()),
                new("工具", "通知", "低电量", () => throw new Exception())];
            Equal(true, QuickCommand.Match(commands, "   ").SequenceEqual(commands));
            Equal(commands[0], QuickCommand.Match(commands, " · 通知 battery 操作").Single());
            Equal(commands[1], QuickCommand.Match(commands, "通知 低").Single());
            Equal(true, QuickCommand.Match(commands, "通知").SequenceEqual(commands));
            Equal(false, QuickCommand.Match(commands, "知提").Any());
        });
    }
}
