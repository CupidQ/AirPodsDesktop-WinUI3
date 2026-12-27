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
        Measure("history-window-60s", 800, () => AnalysisWindow.Recent(history.Samples, 60).Length);
        Measure("trend-signal-2h", 160, () => TrendSeries.Build(rows, MetricKind.Signal, 7200, 740).Length);
        Measure("trend-nearest", 20000, () => PlotRange.Nearest(rows, origin.AddMilliseconds(5321300)));
        Measure("charge-history", 800, () => BatteryReading.Recent(MetricKind.Left, history.Samples, rows[^1].At).Length);
    }
}
