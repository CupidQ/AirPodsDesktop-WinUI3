using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class HistoryPerformanceTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Paged trace wraps at two hours and returns independent ordered snapshots", () =>
        {
            var h = new SessionHistory();
            var now = DateTimeOffset.UnixEpoch;
            h.Observe(new(1, "X", default, default, default, -52), now);
            for (int i = 0; i < 7200; ++i) h.Sample(now.AddSeconds(i));
            var frozen = h.Samples.ToArray();
            for (int i = 7200; i < 14711; ++i) h.Sample(now.AddSeconds(i));
            Equal(7200, h.Samples.Count);
            var live = h.Samples.ToArray();
            for (int i = 0; i < live.Length; ++i)
            {
                Equal(now.AddSeconds(i), frozen[i].At);
                Equal(now.AddSeconds(i + 7511), live[i].At);
                Equal(live[i], h.Samples[i]);
            }
            foreach (int n in new[] { -1, 0, 1, 60, 240, 241, 311, 7200, int.MaxValue })
                Equal(true, AnalysisWindow.Recent(live, n).SequenceEqual(AnalysisWindow.Recent(h.Samples, n)));
            h.Clear();
            Equal(0, h.Samples.Count);
            Equal(0, h.Samples.Recent(15).Length);
            Equal(0, h.Samples.ToArray().Length);
            h.Sample(now);
            Equal(now, h.Samples[0].At);
            Equal(now.AddSeconds(14710), live[^1].At);
        });
        check("Recent search isolates the latest segment through clock changes and observation gaps", () =>
        {
            var h = new SessionHistory();
            var start = DateTimeOffset.MinValue;
            var device = new DeviceInfo(1, "A", default, default, default, -52);
            h.Observe(device, start);
            h.Sample(start.AddDays(3));
            h.Sample(start.AddDays(4));
            h.Sample(start);
            h.Sample(start.AddTicks(1));
            h.Sample(start.AddSeconds(1));
            Equal(2, h.Samples.Recent(1).Length);
            Equal(3, h.Samples.Recent(7200).Length);
            h.Observe(null, start.AddSeconds(2));
            h.Observe(device, start.AddSeconds(2));
            h.Sample(start.AddSeconds(2));
            Equal(1, h.Samples.Recent(7200).Length);
            h.Observe(device with { Model = 2 }, start.AddSeconds(3));
            h.Sample(start.AddSeconds(3));
            Equal(1, h.Samples.Recent(7200).Length);
            Equal(2u, h.Samples.Recent(7200)[0].Device.Model);
            h.Sample(start.AddSeconds(4), false);
            h.Sample(start.AddSeconds(5));
            Equal(1, h.Samples.Recent(7200).Length);
        });
        check("Coverage excludes gaps and clock reversals at precise UTC tick boundaries", () =>
        {
            var at = DateTimeOffset.UnixEpoch;
            var d = new DeviceInfo(1, "X", default, default, default, -60);
            Reading[] rows = [new(at, d, 1), new(at.AddSeconds(3).ToOffset(TimeSpan.FromHours(8)), d, 1),
                new(at.AddSeconds(6).AddTicks(1), d, 1), new(at.AddSeconds(1), d, 2), new(at.AddSeconds(2), d, 2)];
            Equal(2, Readings.Pairs(rows).Count());
            Equal(true, AnalysisWindow.Describe(rows, true, _ => "").Contains("有效观察 4 秒 · 中断 2 次"));
        });
        check("Trend capacity is a display budget, never a cap on reported transitions", () =>
        {
            var d = new DeviceInfo(1, "test", new(80, false, false), default, default, -50);
            var rows = Enumerable.Range(0, 7200).Select(i => new Reading(DateTimeOffset.MinValue.AddSeconds(i),
                d with { Left = d.Left with { IsInEar = (i & 1) != 0 } }, i / 20)).ToArray();
            var points = TrendSeries.Build(rows, MetricKind.WearSide, 7200, 1);
            Equal(7200, points.Length);
            for (int i = 0; i < rows.Length; i++)
            {
                Equal(1, points[i].Count);
                Equal(i & 1, points[i].High);
                Equal(i / 20 + 1, points[i].Segment);
                Equal(rows[i].At, points[i].FirstAt);
            }
            Equal(0, TrendSeries.Build(rows, (MetricKind)(-1), 7200, 120).Length);
            Equal(0, TrendSeries.Build([], MetricKind.Signal, 60, 0).Length);
        });
        check("Signal columns preserve means and the first occurrence of tied extremes", () =>
        {
            var d = new DeviceInfo(1, "X", default, default, default, -60);
            var start = DateTimeOffset.UnixEpoch;
            var rows = new short[] { -55, -80, -20, -80, -20, -50, -40 }.Select((level, i) =>
                new Reading(start.AddMilliseconds(250 * i), d with { Rssi = level }, 1)).ToArray();
            var points = TrendSeries.Build(rows, MetricKind.Signal, 60, 2);
            Equal(2, points.Length);
            Equal(6, points[0].Count);
            Equal(-80, points[0].Low);
            Equal(-20, points[0].High);
            Equal(rows[1].At, points[0].LowAt);
            Equal(rows[2].At, points[0].HighAt);
            Equal(true, Math.Abs(-305d / 6 - points[0].Mean) < 1e-10);
            Equal(rows[5].At, points[0].At);
            Equal(rows[6].At, points[1].FirstAt);
        });
        check("A paused chart keeps its exact rows through rollover, refresh and clear", () =>
        {
            var source = new SampleBuffer();
            var live = new SampleBuffer.PlotSnapshot(source);
            var paused = new SampleBuffer.PlotSnapshot(source);
            var start = DateTimeOffset.UnixEpoch;
            var device = new DeviceInfo(1, "test", default, default, default, -40);
            Equal(true, live.Refresh());
            Equal(0, live.Rows.Length);
            for (int i = 0; i < 7521; i++)
            {
                source.Append(new(start.AddSeconds(i), device, 1));
                if (i == 310) paused.Refresh();
                if (i % 53 != 0) continue;
                Equal(true, live.Refresh());
                Equal(false, live.Refresh());
                Equal(true, live.Rows.SequenceEqual(source.ToArray()));
            }
            live.Refresh();
            Equal(7200, live.Rows.Length);
            Equal(start.AddSeconds(321), live.Rows[0].At);
            Equal(311, paused.Rows.Length);
            Equal(start, paused.Rows[0].At);
            Equal(start.AddSeconds(310), paused.Rows[^1].At);
            source.Clear();
            Equal(true, live.Refresh());
            Equal(0, live.Rows.Length);
            Equal(311, paused.Rows.Length);
            source.Append(new(start.AddDays(3), device, 2));
            Equal(true, paused.Refresh());
            Equal(1, paused.Rows.Length);
            Equal(2, paused.Rows[0].Segment);
        });
        check("Tools share one read-only snapshot until the history changes or capture stops", () =>
        {
            var h = new SessionHistory();
            var now = DateTimeOffset.UnixEpoch;
            var pod = new DeviceInfo(1, "X", default, default, default, -45);
            h.Observe(pod, now);
            h.Sample(now);
            h.Sample(now.AddSeconds(1));
            var window = new AnalysisWindow(h, 300);
            var snapshot = window.Rows;
            var metric = new Tool("信号分析", new AnalysisMetric("测试", "", rows =>
            {
                Equal(true, ReferenceEquals(snapshot, rows));
                return "完整";
            }));
            Equal(true, metric.UsesSamples);
            Equal(AnalysisWindow.Describe(snapshot, true, _ => "完整"), metric.Run(window).GetAwaiter().GetResult());
            h.Observe(null, now.AddSeconds(2));
            Equal(AnalysisWindow.Describe(snapshot, false, _ => "完整"), metric.Run(window).GetAwaiter().GetResult());
            h.Observe(pod, now.AddSeconds(3));
            h.Sample(now.AddSeconds(3));
            Equal(1, window.Rows.Length);
            Equal(2, snapshot.Length);
            h.SetRecording(false);
            Equal(0, window.Rows.Length);
            Equal(true, metric.Run(window).Result.Contains("记录已停止"));
            h.Clear();
            h.SetRecording(true);
            Equal(true, metric.Run(window).Result.Contains("尚无采样"));
            var action = new Tool("设备", "操作", "", () => Task.FromResult("手动"));
            Equal(false, action.UsesSamples);
            Equal("手动", action.Run(window).Result);
        });
        check("Jump history counts every adjacent change while retaining the last five in time order", () =>
        {
            var device = new DeviceInfo(9, "A", default, default, default, -45);
            var start = DateTimeOffset.UnixEpoch;
            var rows = Enumerable.Range(0, 28).Select(i => new Reading(start.AddSeconds(i),
                device with { Rssi = (short)(i % 2 == 0 ? -89 : -50) }, i / 7)).ToArray();
            var (count, tail) = Readings.RecentChanges(rows, 5, (a, b) => Math.Abs(a.Signal - b.Signal) >= 10);
            Equal(24, count);
            Equal(true, rows.TakeLast(5).SequenceEqual(tail.Select(p => p.B)));
            Equal(true, Readings.RecentChanges(rows, 1, (_, _) => false).Latest.Count() == 0);
            var report = MetricChecks.RunMetric("异常跳变", rows);
            Equal(true, report.Contains("突变 24 次") && report.Contains("00:00:23") && !report.Contains("00:00:22"));
            Equal(true, MetricChecks.RunMetric("信号突降定位", rows).Contains("00:00:02"));
        });
        check("Signal statistics keep negative floor bins and restart drift after a gap", () =>
        {
            var device = new DeviceInfo(9, "A", default, default, default, -45);
            var start = DateTimeOffset.UnixEpoch;
            var data = new short[] { -66, -60, -61, -54, -80, -59, -70 };
            var rows = data.Select((level, i) => new Reading(start.AddSeconds(i + (i > 1 ? 6 : 0)),
                device with { Rssi = level }, 1)).ToArray();
            var report = MetricChecks.RunMetric("强弱分布", rows);
            Equal(true, report.Contains("-70…-61") && report.Contains("-60…-51") && report.Contains("-80…-71"));
            Equal(5, Readings.Latest(rows).Length);
            Equal(true, MetricChecks.RunMetric("移动趋势", rows).Contains("不足 6 点"));
        });
        check("Signal groups keep first-seen order, time offset, extrema and a fractional mean", () =>
        {
            var d = new DeviceInfo(9, "A", default, default, default, -45);
            var start = DateTimeOffset.UnixEpoch.ToOffset(TimeSpan.FromHours(8));
            Reading[] rows = [new(start, d, 1), new(start.AddMinutes(1), d with { Rssi = -70 }, 1),
                new(start.AddSeconds(1).ToUniversalTime(), d with { Rssi = -62 }, 1)];
            var groups = Readings.SignalBy(rows, r => r.At.ToUnixTimeSeconds() / 60);
            Equal(true, groups.Keys.SequenceEqual([0L, 1L]));
            Equal(start.Offset, groups[0].First.Offset);
            Equal(-53.5, groups[0].Average);
            Equal(-62, groups[0].Min);
            Equal(-45, groups[0].Max);
            Equal(2, groups[0].Count);
        });
        check("Power channels exclude missing readings without skipping usable zeros or connecting gaps", () =>
        {
            var start = DateTimeOffset.UnixEpoch;
            var device = new DeviceInfo(9, "X", new(-1, false, true), new(50, false, true), new(-1, false, false, false), -60);
            var rows = new[] { -1, 0, 10, -1, 40, 40 }.Select((v, i) => new Reading(start.AddSeconds(i),
                device with { Left = device.Left with { Percent = v } }, i == 5 ? 2 : 1)).ToArray();
            var summary = Readings.Channels(rows, v => $"{v.First}/{v.Last}/{v.Min}/{v.Max}/{v.Count}");
            Equal(true, summary.Contains("左耳 0/40/0/40/4") && summary.Contains("充电盒 未报告"));
            Equal(true, Readings.Plateaus(rows).Contains("左耳 40% · 连续 1 点未变"));
        });
        check("Charge history includes transitions but excludes unobserved time and missing channels", () =>
        {
            var at = DateTimeOffset.UnixEpoch;
            var d = new DeviceInfo(9, "X", new(10, true, false), new(20, false, false), new(-1, false, true, true), -50);
            Reading[] rows = [new(at, d, 1), new(at.AddSeconds(1), d, 1),
                new(at.AddSeconds(3), d with { Left = new(30, false, true) }, 1),
                new(at.AddSeconds(8), d, 2), new(at.AddSeconds(9), d, 2)];
            Equal("只充左耳 · 4 秒", Readings.Durations(rows, r => r.ChargeLabel));
            Equal("缺少连续采样", Readings.Durations([rows[2], rows[3]], r => r.ChargeLabel));
            var spans = Readings.Runs(rows, r => r.Charge).ToArray();
            Equal(3, spans.Length);
            Equal(3d, spans[0].Seconds);
            Equal(0d, spans[1].Seconds);
            Equal(1d, spans[2].Seconds);
            Equal(true, MetricChecks.RunMetric("充电触点自检", rows).Contains("再观察"));
        });
        check("Wear reports preserve left versus right transitions, full pauses and split matches at gaps", () =>
        {
            var start = DateTimeOffset.UnixEpoch;
            var d = new DeviceInfo(9, "X", default, default, default, -65);
            var rows = new[] { 3, 2, 3, 1, 0, 3, 0, 3, 2 }.Select((state, i) => new Reading(start.AddSeconds(i),
                d with { Left = new(90, false, (state & 1) != 0), Right = new(70, false, (state & 2) != 0) },
                i == 8 ? 2 : 1)).ToArray();
            var side = MetricChecks.RunMetric("先摘哪一侧", rows);
            Equal(true, side.Contains("先摘左耳 1 次 · 先摘右耳 1 次 · 同时摘下 1 次"));
            Equal(true, MetricChecks.RunMetric("双耳就绪用时", rows).Contains("1 次转换"));
            Equal(true, MetricChecks.RunMetric("自动恢复窗口", rows).Contains("中途摘下 2 次"));
            Equal(true, MetricChecks.RunMetric("自动暂停模拟", rows).Contains("摘下任一只 3 次"));
        });
        check("Event lookups return only the newest continuous suffix and never include a later reconnection", () =>
        {
            var at = DateTimeOffset.UnixEpoch;
            var d = new DeviceInfo(9, "X", default, default, default, -65);
            var on = d with { Left = new(50, false, true) };
            var docked = d with { Case = new(80, false, true, true) };
            Reading[] rows = [new(at, on, 1), new(at.AddSeconds(1), d, 1), new(at.AddSeconds(2), docked, 1),
                new(at.AddSeconds(4), on, 1), new(at.AddSeconds(5), d, 1), new(at.AddSeconds(9), docked, 1)];
            Equal(1, Readings.LatestEvent(rows, (a, b) => a.Wear != 0 && b.Wear == 0).Length);
            Equal(0, Readings.LatestEvent(rows, (a, b) => a.Charging && !b.Charging).Length);
            Equal(true, MetricChecks.RunMetric("摘下后归盒", rows).Contains("未收到双耳在盒标志"));
            Equal(true, MetricChecks.RunMetric("摘下后归盒", rows[..4]).Contains("摘下约 1 秒"));
            Equal(true, MetricChecks.RunMetric("开盒后佩戴", rows).Contains("开盒后约 2 秒"));
        });
        check("Complete runs require both observed boundaries even with a switch every second", () =>
        {
            var at = DateTimeOffset.UnixEpoch;
            var d = new DeviceInfo(9, "X", default, default, default, -65);
            var trace = Enumerable.Range(0, 7200).Select(i => new Reading(at.AddSeconds(i),
                d with { Left = new(50, false, (i & 1) == 0) }, i / 100)).ToArray();
            Equal(7200, Readings.Runs(trace, r => r.Wear).Count());
            Equal(98 * 72, Readings.CompleteRuns(trace, r => r.Wear).Count());
            Equal(0, Readings.CompleteRuns(trace[..2], r => r.Wear).Count());
            Equal(0, Readings.Runs([], r => r.Wear).Count());
            Equal(true, MetricChecks.RunMetric("连续佩戴纪录", trace[..2]).Contains("00:00:00"));
            Equal(true, MetricChecks.RunMetric("连续佩戴纪录", trace[1], trace[3]).Contains("没有佩戴记录"));
        });
    }
}
