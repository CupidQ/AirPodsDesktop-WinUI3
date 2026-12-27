using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using System.Diagnostics;
using System.Globalization;

internal static class Performance
{
    private static void Measure(string label, int count, Func<int> work)
    {
        int expected = work();
        for (int i = 0; i < 8; ++i) Verify.Equal(expected, work());
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        long sum = 0;
        for (int i = 0; i < count; ++i) sum += work();
        var elapsed = Stopwatch.GetElapsedTime(start);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Verify.Equal((long)expected * count, sum);
        Console.WriteLine($"APD_BENCH {label} n={count} ns_per_op={elapsed.TotalNanoseconds / count:F2} bytes_per_op={(double)bytes / count:F2} result={expected}");
    }

    public static void Run()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var history = new SessionHistory();
        var item = new DeviceInfo(9, "AirPods Pro 2", new(80, false, true),
            new(70, false, true), new(60, false, false, true), -55);
        var origin = DateTimeOffset.UnixEpoch;
        for (int i = 0; i < 7200; ++i)
        {
            var at = origin.AddSeconds(i);
            history.Observe(item with { Rssi = (short)(-60 + i % 9) }, at);
            history.Sample(at);
        }
        var rows = history.Samples.ToArray();
        Verify.Equal(7200, rows.Length);
        var tools = SignalTools.Create(() => -80).Select(m => (SignalTools.Group, m))
            .Concat(PowerTools.Create().Select(m => (PowerTools.Group, m)))
            .Concat(ChargeTools.Create().Select(m => (ChargeTools.Group, m)))
            .Concat(WearTools.Create().Select(m => (WearTools.Group, m)))
            .Select(row => new Tool(row.Item1, row.m.Name, row.m.Hint,
                () => throw new InvalidOperationException("Filtering executed a tool"))).ToArray();
        var commands = tools.Select(t => new QuickCommand("工具", t.Key, t.Hint, () => { })).ToArray();
        string[] pins = [tools[3].Key, tools[8].Key];
        Measure("tool-search", 2400, () => ToolIndex.Filter(tools, ToolIndex.All, "信号", pins, [], true, false).Length);
        Measure("commands", 4000, () => QuickCommand.Match(commands, "信号").Count());
        Measure("signal-analysis", 160, () => AnalysisWindow.Describe(rows, true, r => r.Length.ToString()).Length);
        var text = string.Join("\n", Enumerable.Range(0, 100).Select(i =>
            $"2026-10-01 10:{i / 60:00}:{i % 60:00}.000 +00:00 [WRN] Bluetooth scanner stopped with code {i % 3}\n" +
            "System.IO.IOException in C:\\Users\\sample\\AppData\\local.txt"));
        var entries = LogExplorer.Parse(text);
        Verify.Equal(100, entries.Length);
        Measure("diagnostics-parse", 220, () => LogExplorer.Parse(text).Length);
        Measure("diagnostics-mask", 120, () => LogExplorer.Redact(text).Length);
        Measure("diagnostics-group", 500, () => LogExplorer.Group(entries).Count());
        Measure("history-window-60s", 800, () => AnalysisWindow.Recent(history.Samples, 60).Length);
        Measure("trend-signal-2h", 160, () => TrendSeries.Build(rows, MetricKind.Signal, 7200, 740).Length);
        Measure("trend-nearest", 20000, () => PlotRange.Nearest(rows, origin.AddMilliseconds(5321300)));
        Measure("charge-history", 800, () => BatteryReading.Recent(MetricKind.Left, history.Samples, rows[^1].At).Length);
    }
}
