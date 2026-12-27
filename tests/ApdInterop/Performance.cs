using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using System.Diagnostics;
using System.Globalization;

internal static class Performance
{
    // Use a single operation per process to keep earlier allocation-heavy
    // workloads from warming the heap for the operation being compared.
    private static readonly string? Only = Environment.GetEnvironmentVariable("APD_BENCH_ONLY");
    private static int _matches;

    private static void Measure(string label, int count, Func<int> work)
    {
        if (Only == "list") { Console.WriteLine(label); return; }
        if (!string.IsNullOrWhiteSpace(Only) && Only != label) return;
        _matches++;
        int expected = work();
        int batch = Math.Clamp(count / 8, 8, 512);
        long warm = Stopwatch.GetTimestamp();
        do
        {
            for (int i = 0; i < batch; ++i) Verify.Equal(expected, work());
        }
        while (Stopwatch.GetElapsedTime(warm).TotalMilliseconds < 60);

        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        long sum = 0;
        int operations = 0;
        do
        {
            for (int i = 0; i < batch; ++i) sum += work();
            operations += batch;
        }
        while (operations < count || Stopwatch.GetElapsedTime(start).TotalMilliseconds < 100);
        var elapsed = Stopwatch.GetElapsedTime(start);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Verify.Equal((long)expected * operations, sum);
        Console.WriteLine($"APD_BENCH {label} n={operations} ns_per_op={elapsed.TotalNanoseconds / operations:F2} bytes_per_op={(double)bytes / operations:F2} result={expected}");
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
        Measure("commands", 4000, () => QuickCommand.Match(commands, "信号").ToArray().Length);
        Measure("signal-analysis", 160, () => AnalysisWindow.Describe(rows, true, r => r.Length.ToString()).Length);
        var text = string.Join("\n", Enumerable.Range(0, 100).Select(i =>
            $"2026-10-01 10:{i / 60:00}:{i % 60:00}.000 +00:00 [WRN] Bluetooth scanner stopped with code {i % 3}\n" +
            "System.IO.IOException in C:\\Users\\sample\\AppData\\local.txt"));
        var entries = LogExplorer.Parse(text);
        Verify.Equal(100, entries.Length);
        Measure("diagnostics-parse", 220, () => LogExplorer.Parse(text).Length);
        Measure("diagnostics-mask", 120, () => LogExplorer.Redact(text).Length);
        Measure("diagnostics-group", 500, () => LogExplorer.Group(entries).Count());
        Measure("history-snapshot", 120, () => history.Samples.ToArray().Length);
        Measure("history-window-60s", 800, () => AnalysisWindow.Recent(history.Samples, 60).Length);
        Measure("trend-signal-2h", 160, () => TrendSeries.Build(rows, MetricKind.Signal, 7200, 740).Length);
        Measure("trend-nearest", 20000, () => PlotRange.Nearest(rows, origin.AddMilliseconds(5321300)));
        Measure("charge-history", 800, () => BatteryReading.Recent(MetricKind.Left, history.Samples, rows[^1].At).Length);
        var batch = SignalTools.Create(() => -80).Take(8).ToArray();
        Measure("signal-batch", 32, () =>
        {
            var window = new AnalysisWindow(history, 7200);
            int length = 0;
            foreach (var metric in batch) length += window.Measure(metric).Length;
            return length;
        });
        var plot = new SampleBuffer.PlotSnapshot(history.Samples);
        var next = rows[^1].At;
        Measure("history-follow", 400, () =>
        {
            history.Sample(next = next.AddSeconds(1));
            plot.Refresh();
            return plot.Rows.Length;
        });
        var request = new OutputRequest(0, new("音频设备", .71f, true, "session"), 53, false);
        Measure("control-output", 2000, () => Native.OutputPayload(request).Length);
        var profile = AppearanceProfile.Capture("测试", new());
        var encoded = LayoutTransfer.Export(profile);
        Measure("layout-read", 240, () => LayoutTransfer.Import(encoded).Values.Count);
        Measure("layout-write", 240, () => LayoutTransfer.Export(profile).Length);
        if (string.IsNullOrWhiteSpace(Only) || Only == "list" || Only.StartsWith("tools-", StringComparison.Ordinal))
            MeasureTools(origin);
        if (_matches == 0 && Only != "list") throw new ArgumentException($"Unknown benchmark {Only}");
    }

    // Evaluate the same full reports, including human-readable formatting.
    // Alternate sides, charge state, missing readings and connection gaps.
    private static void MeasureTools(DateTimeOffset origin)
    {
        var trace = new Reading[7200];
        for (int i = 0; i < trace.Length; i++)
        {
            int left = (10 - (i / 120) % 11) * 10;
            int right = Math.Max(0, left - (i % 17 == 0 ? 20 : 0));
            int state = i / 41 % 4;
            bool docked = state == 0;
            var device = new DeviceInfo(9, "AirPods Pro 2",
                new(left, docked, (state & 1) != 0), new(right, docked && i % 23 != 0, (state & 2) != 0),
                new(i % 13 == 0 ? -1 : 70, i / 71 % 2 == 0, docked, i % 110 < 10),
                (short)(-47 - (i * 7 % 42)));
            trace[i] = new(origin.AddSeconds(i), device, 1 + i / 590);
        }
        void Group(string label, IEnumerable<AnalysisMetric> metrics)
        {
            var tests = metrics.ToArray();
            Measure(label, 8, () =>
            {
                int length = 0;
                foreach (var test in tests) length += test.Evaluate(trace).Length;
                return length;
            });
        }
        Group("tools-signal", SignalTools.Create(() => -80));
        Group("tools-power", PowerTools.Create());
        Group("tools-charge", ChargeTools.Create());
        Group("tools-wear", WearTools.Create());
    }
}
