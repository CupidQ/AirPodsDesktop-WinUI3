using System.Runtime.InteropServices;
using System.Text;
using static Verify;
using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;

if (args is ["--measure"])
{
    Performance.Run();
    return;
}

if (args.Length != 1) throw new ArgumentException("Pass the path to the built apd_core library.");
var libraryPath = Path.GetFullPath(args[0]);
NativeLibrary.SetDllImportResolver(typeof(Native).Assembly,
    (name, assembly, path) => name == "apd_core" ? NativeLibrary.Load(libraryPath) : IntPtr.Zero);
var directory = Path.Combine(Path.GetTempPath(), "apd-interop-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
var passed = 0;
static Reading At(double second, int wear = 0, int signal = -50, int left = 80,
    bool docked = false, bool charging = false, bool open = false, int segment = 1, int right = 70)
{
    var d = new DeviceInfo(1, "X", new(left, charging, (wear & 1) != 0), new(right, charging, (wear & 2) != 0),
        new(70, false, docked, open), (short)signal);
    return new Reading(DateTimeOffset.UnixEpoch.AddSeconds(second), d, segment);
}

static Tool TestTool(string name, bool readOnly = true, string group = "设备", string hint = "") =>
    new(group, name, hint, () => throw new InvalidOperationException("search executed a tool"), readOnly);

try
{
    Check("Session clock, gaps and single ear", () =>
    {
        var h = new SessionHistory();
        var now = DateTimeOffset.UnixEpoch;
        var pod = new BatteryInfo(80, false, true);
        var d = new DeviceInfo(1, "AirPods", pod, pod, default, -45);
        h.Observe(d, now);
        h.Observe(d with { Left = pod with { IsInEar = false } }, now.AddSeconds(2));
        h.Sample(now.AddSeconds(5));
        h.Sample(now.AddHours(1));
        Equal(5.0, h.Worn.TotalSeconds);
        Equal(2.0, h.Dual.TotalSeconds);
        h.Observe(null, now.AddHours(1));
        h.Sample(now.AddHours(1).AddSeconds(1));
        Equal(5.0, h.Worn.TotalSeconds);
    });
    Check("Bounded session, deduplication, privacy and clear", () =>
    {
        var h = new SessionHistory();
        var now = DateTimeOffset.UnixEpoch;
        var d = new DeviceInfo(1, "AirPods", default, default, default, -50);
        h.Observe(d, now);
        var revision = h.Revision;
        h.Observe(d with { Rssi = -60 }, now);
        Equal(revision, h.Revision);
        for (var i = 0; i < 150; i++)
        {
            h.Observe(d with { Left = new BatteryInfo(i % 2 * 10, false, false) }, now);
            h.Sample(now.AddSeconds(i));
        }
        Equal(120, h.Events.Count());
        Equal(120, h.Signal.Count);
        h.SetRecording(false);
        h.Clear();
        h.Observe(d, now);
        h.Sample(now);
        Equal(0, h.Events.Count());
        Equal(0, h.Signal.Count);
    });
    Check("No unsolicited playback on discovery, rejection or session switch", () =>
    {
        var policy = new EarPlayback();
        var p = new FakePlayer();
        void Wear(bool worn, FakePlayer player) => policy.ApplyAsync(worn, player).GetAwaiter().GetResult();
        Wear(true, p);
        Wear(false, p);
        Equal(0, p.Commands.Count);
        p.Playing = true;
        Wear(false, p);
        var other = new FakePlayer();
        Wear(true, other);
        Equal(0, other.Commands.Count);
        p.Playing = true;
        p.Accept = false;
        Wear(false, p);
        p.Playing = false;
        Wear(true, p);
        Equal(2, p.Commands.Count);
        p.Accept = true;
        p.Playing = true;
        Wear(false, p);
        Wear(true, p);
        Equal(PlayerCommand.Play, p.Commands.Last());
        Wear(false, p);
        policy.Reset();
        Wear(true, p);
        Equal(PlayerCommand.Pause, p.Commands.Last());
    });
    Check("Independent warning thresholds and unknown readings", () =>
    {
        var a = new BatteryAlerts();
        var o = new DesktopPreferences();
        var d = new DeviceInfo(1, "AirPods", new(20, false, false), new(80, false, false), new(80, false, false, false), -55);
        Equal(true, a.Check(d, o) != null);
        Equal<string?>(null, a.Check(d with { Left = new(-1, false, false) }, o));
        Equal<string?>(null, a.Check(d, o));
        Equal(true, a.Check(d with { Case = new(10, false, false, true) }, o) != null);
        Equal<string?>(null, a.Check(d with { Left = new(20, true, false) }, o));
        Equal(true, a.Check(d, o) != null);
        Equal<string?>(null, a.Check(d with { Right = new(0, false, false) }, o with { LowThreshold = 0 }));
    });
    Check("Charge completion and uninterrupted wear", () =>
    {
        var a = new BatteryAlerts();
        var full = new DeviceInfo(1, "AirPods", new(100, true, false), new(100, true, false), default, -50);
        Equal(false, a.FullyCharged(full));
        Equal(false, a.FullyCharged(full with { Left = new(90, true, false) }));
        Equal(true, a.FullyCharged(full));
        Equal(false, a.FullyCharged(full));
        for (var t = 0; t < 3600; t++) Equal(false, a.RestDue(true, t * 1000));
        Equal(true, a.RestDue(true, 3_600_000));
        Equal(false, a.RestDue(true, 7_200_000));
    });
    Check("Diagnostic event grouping, severity and privacy", () =>
    {
        var lines = LogExplorer.Parse("2026-01-01 12:00:00.000 +08:00 [WRN] test\ntrace\n2026-01-01 12:00:01.000 +08:00 [ERR] Test");
        Equal(2, lines.Length);
        Equal(1, LogExplorer.Filter(lines, "test", 2).Count());
        Equal(1, LogExplorer.Filter(lines, "trace", 1).Count());
        Equal(1, LogExplorer.Group([lines[0], lines[0]]).Count());
        Equal(@"[已隐藏] [已隐藏] [已隐藏]", LogExplorer.Redact(@"AA:BB:CC:DD:EE:FF abc@example.com C:\Users\test\file"));
    });
    Check("Signal analysis excludes gaps and reconnects", () =>
    {
        var time = DateTimeOffset.UnixEpoch;
        var d = new DeviceInfo(1, "A", default, default, default, -50);
        AirPodsDesktop.Studio.Reading[] samples = [new(time, d, 1), new(time.AddSeconds(1), d, 1),
            new(time.AddSeconds(8), d, 1), new(time.AddSeconds(9), d, 2)];
        Equal(1, AirPodsDesktop.Studio.Readings.Pairs(samples).Count());
        Equal(2, AirPodsDesktop.Studio.Readings.Longest(samples, r => r.Signal > -60));
        Equal(0, AirPodsDesktop.Studio.Readings.Longest(samples, r => r.Signal < -80));
    });
    Check("Run analytical tools on synthetic sessions", MetricChecks.Exercise);
    Check("Optional collectors stop independently", () =>
    {
        var h = new SessionHistory { CaptureDuration = false, CaptureEvents = false, CaptureSignal = false };
        var d = new DeviceInfo(1, "A", new(80, false, true), default, default, -60);
        h.Observe(d, DateTimeOffset.UnixEpoch);
        h.Sample(DateTimeOffset.UnixEpoch.AddSeconds(1), false);
        Equal(d, h.Current);
        Equal(0, h.Samples.Count());
        Equal(0, h.Signal.Count);
        Equal(0, h.Events.Count());
        Equal(TimeSpan.Zero, h.Worn);
        h.CaptureDuration = true;
        h.Sample(DateTimeOffset.UnixEpoch.AddSeconds(2));
        Equal(1, h.Samples.Count());
        Equal(1d, h.Worn.TotalSeconds);
    });
    Check("Listening timer boundaries, rest and resume", () =>
    {
        var timer = new ListeningTimer { WearOnly = true };
        int ended = 0;
        timer.Finished += _ => ended++;
        timer.Start(1, 0, 2, 1);
        timer.Tick(5000, false);
        Equal(60_000L, timer.Left);
        for (int i = 1; i <= 6; i++) timer.Tick(5000 + i * 10000, true);
        Equal(1, ended);
        Equal(true, timer.Resting);
        timer.Tick(66000, false);
        Equal(59000L, timer.Left);
        timer.SkipRest(67000);
        Equal(2, timer.Round);
        timer.Tick(90000, true);
        Equal(true, timer.Paused);
        timer.Pause(100000);
        timer.Adjust(-5);
        timer.Tick(101000, true);
        Equal(false, timer.Active);
        Equal(2, timer.CompletedRounds);
        Equal(61000L, timer.CompletedMs);
        timer.Stop();
        timer.Tick(102000, true);
        Equal(2, ended);
    });
    Check("Journal is bounded, opt-out clears tasks and totals are independent", () =>
    {
        var timer = new ListeningTimer { Subject = "example" };
        for (var i = 0; i < 65; i++)
        {
            timer.Start(1, 0);
            timer.Adjust(-5);
            timer.Tick(1000, true);
        }
        Equal(60, timer.Log.Count);
        Equal("example", timer.Log.Last().Subject);
        timer.Remove(timer.Log[0]);
        Equal(59, timer.Log.Count);
        timer.Record(false);
        Equal("", timer.Subject);
        timer.Start(1, 0);
        timer.Adjust(-5);
        timer.Tick(1000, true);
        Equal(0, timer.Log.Count);
        Equal(66, timer.CompletedRounds);
        timer.ResetTotals();
        Equal(0, timer.CompletedRounds);
    });
    Check("Layout scopes keep privacy and login preferences", () =>
    {
        var target = new DesktopPreferences { Material = 3, NoArt = true, StartPage = 2, MiniSize = 2 };
        var current = new DesktopPreferences { StartHidden = true, CloseToTray = true, DisabledModules = ["indicator"] };
        var snapshot = AppearanceProfile.Capture("layout", target);
        var subset = snapshot.Apply(current, useLaunch: false, useBar: false);
        Equal(3, subset.Material);
        Equal(true, subset.NoArt);
        Equal(0, subset.StartPage);
        Equal(0, subset.MiniSize);
        Equal(true, subset.StartHidden);
        Equal(true, subset.CloseToTray);
        Equal("indicator", subset.DisabledModules.Single());
        Equal(2, snapshot.Differences(subset).Count());
    });
    Check("Chart tracks extrema and never draws across a missing ear or a gap", () =>
    {
        var source = new List<AirPodsDesktop.Studio.Reading>();
        var d = new DeviceInfo(1, "A", new(40,false,true), default, default, -55);
        var origin = DateTimeOffset.UnixEpoch;
        foreach (var item in new [] { (0,40), (1,80), (2,-1), (3,65), (15,70) })
            source.Add(new(origin.AddSeconds(item.Item1), d with { Left = new(item.Item2, false, true) }, 1));
        var values = AirPodsDesktop.Studio.TrendSeries.Build(source.ToArray(), MetricKind.Left, 60, 2);
        Equal(3, values.Length);
        Equal(80, values[0].High);
        Equal(40, values[0].Low);
        Equal(60d, values[0].Mean);
        Equal(4, values.Sum(x => x.Count));
        Equal(3, values.Select(x => x.Segment).Distinct().Count());
    });
    Check("Command search matches all words, prefers names and never executes", () =>
    {
        var calls = 0;
        QuickCommand[] entries = [new("工具", "电量趋势", "battery", () => calls++),
            new("页面", "电量", "battery power", () => calls++)];
        Equal("电量", QuickCommand.Match(entries, "电量").First().Name);
        Equal("电量趋势", QuickCommand.Match(entries, "BATTERY 趋势").Single().Name);
        Equal(0, QuickCommand.Match(entries, "absent").Count());
        Equal(0, calls);
    });
    Check("Time, device and recording boundaries must agree across views", () =>
    {
        var d = new DeviceInfo(1, "test", default, default, default, -60);
        var r = new Reading(DateTimeOffset.UnixEpoch, d, 2);
        var next = r with { At = r.At.AddSeconds(3) };
        Equal(true, Readings.Adjacent(r, next));
        Equal(false, Readings.Adjacent(r, next with { Device = d with { Model = 2 } }));
        Equal(false, Readings.Adjacent(r, next with { Segment = 3 }));
        Equal(false, Readings.Adjacent(r, r));
        Equal(false, Readings.Adjacent(next, r));
        Equal(false, Readings.Adjacent(r, next with { At = next.At.AddTicks(1) }));
    });
    Check("Listening clock ignores a four-second gap", () =>
    {
        var history = new SessionHistory();
        var t = DateTimeOffset.UnixEpoch;
        history.Observe(new(1, "X", new(80, false, true), default, default, -55), t);
        history.Sample(t.AddSeconds(4));
        history.Sample(t.AddSeconds(5));
        Equal(1d, history.Worn.TotalSeconds);
    });
    Check("Scanner pause ends a session exactly once", () =>
    {
        var h = new SessionHistory();
        var t = DateTimeOffset.UnixEpoch;
        var device = new DeviceInfo(1, "X", new(80, false, true), default, default, -55);
        h.Observe(device, t);
        h.Sample(t.AddSeconds(1));
        h.Suspend(t.AddSeconds(2));
        h.Suspend(t.AddSeconds(3));
        h.Sample(t.AddSeconds(3));
        Equal(1, h.Samples.Count());
        Equal(2d, h.Worn.TotalSeconds);
        Equal(1, h.Events.Count(e => e.Detail == "扫描暂停"));
        h.Observe(device, t.AddSeconds(3));
        h.Sample(t.AddSeconds(4));
        Equal(0, Readings.Pairs(h.Samples.ToArray()).Count());
    });
    Check("Duplicate samples, toggling capture and rollback", () =>
    {
        var h = new SessionHistory();
        var t = DateTimeOffset.UnixEpoch;
        h.Observe(new(1, "X", default, default, default, -55), t);
        h.Sample(t);
        h.Sample(t);
        h.Sample(t.AddSeconds(1), false);
        h.Sample(t.AddSeconds(2));
        h.Sample(t.AddSeconds(-1));
        Equal(3, h.Samples.Count());
        Equal(3, h.Samples.Select(s => s.Segment).Distinct().Count());
    });
    Check("Short signal display only represents one contiguous trace", () =>
    {
        var h = new SessionHistory();
        var t = DateTimeOffset.UnixEpoch;
        h.Observe(new(1, "X", default, default, default, -55), t);
        h.Sample(t);
        h.Sample(t.AddSeconds(1));
        h.Sample(t.AddSeconds(1));
        Equal(2, h.Signal.Count);
        h.Sample(t.AddSeconds(9));
        Equal(1, h.Signal.Count);
    });
    Check("Analysis selects the latest device and exact time window, even with timer jitter", () =>
    {
        var r = new Reading(DateTimeOffset.UnixEpoch, new(1, "X", default, default, default, -60), 3);
        Reading[] trace = [r with { At = r.At.AddSeconds(-300) }, r with { At = r.At.AddSeconds(-299.5) },
            r with { Segment = 2 }, r with { At = r.At.AddSeconds(1) }, r];
        Equal(2, AnalysisWindow.Recent(trace, 300).Length);
        Equal(0, AnalysisWindow.Recent([], 300).Length);
    });
    Check("Historical traces are never presented as live measurements", () =>
    {
        var h = new SessionHistory();
        var t = DateTimeOffset.UnixEpoch;
        h.Observe(new(1, "X", default, default, default, -55), t);
        h.Sample(t);
        h.Sample(t.AddSeconds(1));
        Equal(true, h.HasLiveSample);
        h.Observe(null, t.AddSeconds(1));
        Equal(false, h.HasLiveSample);
        Equal(true, AnalysisWindow.Describe(h.Samples.ToArray(), h.HasLiveSample, _ => "ok").Contains("历史快照"));
    });
    Check("Coverage excludes the missing time between samples", () =>
    {
        var r = new Reading(DateTimeOffset.UnixEpoch, new(1, "X", default, default, default, -55), 1);
        var summary = AnalysisWindow.Describe([r, r with { At = r.At.AddSeconds(1) },
            r with { At = r.At.AddSeconds(50) }], true, _ => "test");
        Equal(true, summary.Contains("有效观察 1 秒 · 中断 1 次"));
    });
    Check("Steady RSSI cannot span two devices", () =>
    {
        Equal(true, MetricChecks.RunMetric("平稳时段", At(0), At(1, segment: 2)).Contains("连续 1 个点"));
    });
    Check("Signal recovery after suspension is unknown", () =>
    {
        Equal(true, MetricChecks.RunMetric("实测恢复速度", At(0, signal: -90), At(8)).Contains("完整恢复 0 次"));
    });
    Check("Complete signal recovery remains measurable", () =>
    {
        Equal(true, MetricChecks.RunMetric("实测恢复速度", At(0, signal: -90), At(1)).Contains("完整恢复 1 次"));
    });
    Check("Smoothing restarts after a gap", () =>
    {
        Equal(true, MetricChecks.RunMetric("平滑信号", At(0, signal: -95), At(5)).Contains("平滑值 -50"));
    });
    Check("Do not infer a short removal at a gap", () =>
    {
        Equal(true, MetricChecks.RunMetric("短摘戴排查", At(0, 3), At(7, 0), At(8, 3)).Contains("没有匹配时段"));
    });
    Check("A missing interval cannot imply a resume", () =>
    {
        Equal(true, MetricChecks.RunMetric("自动恢复窗口", At(0, 3), At(1), At(9, 3)).Contains("中途摘下 0 次"));
    });
    Check("Short removal between adjacent samples is measurable", () =>
    {
        Equal(true, MetricChecks.RunMetric("自动恢复窗口", At(0, 3), At(1), At(2, 3)).Contains("中途摘下 1 次"));
    });
    Check("Dual wear transition must be observed on one device", () =>
    {
        Equal(true, MetricChecks.RunMetric("双耳就绪用时", At(0, 1), At(1, 3, segment: 2)).Contains("未观察到单耳转双耳"));
    });
    Check("Open-to-wear latency needs continuous samples", () =>
    {
        Equal(true, MetricChecks.RunMetric("开盒后佩戴", At(0), At(1, open: true), At(8, 3)).Contains("未观察到佩戴"));
    });
    Check("Dock event after an outage must not count", () =>
    {
        Equal(true, MetricChecks.RunMetric("摘下后归盒", At(0, 3), At(1), At(9, docked: true)).Contains("未收到双耳在盒标志"));
    });
    Check("Charging after an outage is not a measured delay", () =>
    {
        Equal(true, MetricChecks.RunMetric("归盒启动延迟", At(0), At(1, docked: true), At(10, docked: true, charging: true)).Contains("归盒后未报告充电"));
    });
    Check("Charging after one measured second is retained", () =>
    {
        Equal(true, MetricChecks.RunMetric("归盒启动延迟", At(0), At(1, docked: true), At(2, docked: true, charging: true)).Contains("约 1 秒开始补电"));
    });
    Check("Contact guidance requires five consecutive valid readings", () =>
    {
        Equal(true, MetricChecks.RunMetric("充电触点自检", At(0, docked: true), At(1, docked: true), At(2, docked: true), At(3, docked: true), At(9, docked: true)).Contains("再观察 5 秒"));
    });
    Check("Battery plateaus cannot bridge unavailable readings", () =>
    {
        Equal(true, MetricChecks.RunMetric("电量平台期", At(0), At(1, left: -1), At(2)).Contains("左耳 80% · 连续 1 点"));
    });
    Check("Missing final point is not a live battery plateau", () =>
    {
        Equal(true, MetricChecks.RunMetric("电量平台期", At(0), At(1, left: -1)).Contains("左耳 最后采样未报告"));
    });
    Check("Valid 20-minute discharge interval after a gap is independently usable", () =>
    {
        var samples = Enumerable.Range(0, 1201).Select(i => At(i, 3, left: 70 - (i / 600) * 10))
            .Prepend(At(-80, 3)).ToArray();
        Equal(true, MetricChecks.RunMetric("放电速率", samples).Contains("每小时下降约 60 个百分点"));
        Equal(true, MetricChecks.RunMetric("放电速率", samples[..^1]).Contains("至少 20 分钟"));
    });
    Check("Windows radio failures yield specific recovery guidance", () =>
    {
        Equal(true, new ScanStatus(5).Message.Contains("策略"));
        Equal(true, new ScanStatus(7).Message.Contains("已关闭"));
        Equal(true, new ScanStatus(8).Message.Contains("授权"));
        Equal(true, new ScanStatus(-1).Message.Contains("驱动"));
        Equal(true, new ScanStatus(42).Message.Contains("意外中断"));
    });
    Check("Policy and unsupported radio errors do not offer pointless retries", () =>
    {
        Equal(false, new ScanStatus(5).CanRetry);
        Equal(false, new ScanStatus(9).CanRetry);
        Equal(true, new ScanStatus(2).CanRetry);
        Equal("ms-settings:privacy-radios", new ScanStatus(8).SettingsPage);
        Equal("ms-settings:bluetooth", new ScanStatus(7).SettingsPage);
    });
    Check("Scan snooze uses uptime, replaces old schedules and fires only once", () =>
    {
        var pause = new ScanPause();
        pause.Schedule(1000, 10);
        pause.Schedule(2000, 5);
        Equal(1d, pause.Remaining(301000).TotalSeconds);
        Equal(false, pause.TakeDue(301999));
        Equal(true, pause.TakeDue(302000));
        Equal(false, pause.TakeDue(302001));
        pause.Schedule(0, 60);
        pause.Cancel();
        Equal(false, pause.TakeDue(3600000));
    });
    Check("Curated shelf stays short and preserves rare tools in global search", () =>
    {
        var common = TestTool("连接检查");
        var tools = Enumerable.Range(0, 30).Select(i => TestTool($"测试 {i}")).Append(common).ToArray();
        Equal(common, ToolIndex.Filter(tools, ToolIndex.Common, "", [], [], false, false).Single());
        Equal(8, ToolIndex.Filter(tools, ToolIndex.Common, "", tools.Select(t => t.Key).ToArray(), [], false, false).Length);
        Equal(31, ToolIndex.Filter(tools, ToolIndex.All, "", [], [], false, false).Length);
        Equal("测试 27", ToolIndex.Filter(tools, ToolIndex.Common, "27", [], [], false, false).Single().Name);
    });
    Check("Favorites and recently used tools ignore missing and duplicate keys", () =>
    {
        Tool a = TestTool("A"), b = TestTool("B"), c = TestTool("C");
        var result = ToolIndex.Filter([a, b, c], ToolIndex.Pinned, "", [b.Key, "missing", b.Key, a.Key], [], false, false);
        Equal(2, result.Length);
        Equal(b, result.First());
        Equal(a, result.Last());
        Equal(c, ToolIndex.Filter([a, b, c], ToolIndex.Recent, "", [b.Key], [c.Key, a.Key], false, false).First());
        Equal(b, ToolIndex.Filter([a, b, c], "设备", "", [b.Key], [], false, false).First());
    });
    Check("Exact tool title beats hint only and labels support multiple terms", () =>
    {
        var a = TestTool("连接排查", hint: "检查电量");
        var b = TestTool("电量");
        var c = TestTool("电量区间");
        var result = ToolIndex.Filter([a, c, b], ToolIndex.Common, "电量", [a.Key], [], false, false);
        Equal(b, result[0]);
        Equal(c, result[1]);
        Equal(a, result[2]);
        Equal(a, ToolIndex.Filter([a, b, c], ToolIndex.Common, "设备  检查", [], [], false, false).Single());
    });
    Check("User vocabulary and English terms match category plus tool", () =>
    {
        var sound = TestTool("当前声音去向", group: "音频路由");
        var scan = TestTool("平稳时段", group: "信号分析");
        Equal(sound, ToolIndex.Filter([scan, sound], ToolIndex.Common, "没声音", [], [], false, false).Single());
        Equal(scan, ToolIndex.Filter([scan, sound], ToolIndex.Common, "rssi 平稳", [], [], false, false).Single());
    });
    Check("Automatic batches avoid settings, manual snapshots and duplicates", () =>
    {
        var ok = TestTool("ok");
        var items = ToolIndex.Batch([TestTool("launch", false), TestTool("snapshot") with { Manual = true }, ok, ok]);
        Equal(ok, items.Single());
        Equal(8, ToolIndex.Batch(Enumerable.Range(0, 10).Select(i => TestTool(i.ToString()))).Length);
    });
    Check("Compare actual results, ignoring only generated sample headers", () =>
    {
        var before = "当前记录 · 01\n有效观察 3 秒\n60%";
        var after = "当前记录 · 02\n有效观察 4 秒\n60%";
        Equal("与固定基准一致", ToolComparison.Compare(before, after, true, true));
        var changed = ToolComparison.Compare(before, after.Replace("60%", "70%"), true, false);
        Equal(true, changed.Contains("－ 60%"));
        Equal(true, changed.Contains("＋ 70%"));
        Equal(false, ToolComparison.Compare(before, after, false, false).Contains("一致"));
        Equal(true, ToolComparison.Compare("佩戴", "未佩戴", true, false).Contains("－ 佩戴"));
    });
    Check("Partial battery, charging and left/right states have independent chart values", () =>
    {
        var item = At(0, 2, left: -1);
        Equal(null, TrendSeries.Value(item, MetricKind.LowerBattery));
        Equal(70, TrendSeries.Value(item, MetricKind.Right));
        Equal(1, TrendSeries.Value(item, MetricKind.WearCount));
        Equal(2, TrendSeries.Value(item, MetricKind.WearSide));
        Equal(3, TrendSeries.Value(At(0, charging: true), MetricKind.ChargeSide));
    });
    Check("Chart shows only the monotone suffix after a clock reset", () =>
    {
        var points = TrendSeries.Build([At(3), At(5), At(2), At(3)], MetricKind.Signal, 60, 240);
        Equal(2, points.Sum(p => p.Count));
        Equal(At(2).At, points[0].At);
    });
    Check("Downsampling retains the exact times of spikes and the last sample", () =>
    {
        var rows = Enumerable.Range(0, 7200).Select(i => At(i, signal: i == 134 ? -99 : i == 135 ? -10 : -70)).ToArray();
        var points = TrendSeries.Build(rows, MetricKind.Signal, 7200, 4);
        Equal(7200, points.Sum(b => b.Count));
        Equal(At(134).At, points.First().LowAt);
        Equal(At(135).At, points.First().HighAt);
        Equal(rows[^1].At, points.Last().At);
    });
    Check("Categorical series preserve even one-sample side transitions", () =>
    {
        var points = TrendSeries.Build([At(0, 1), At(1, 2), At(2, 1), At(3, 3)], MetricKind.WearSide, 7200, 2);
        Equal(4, points.Length);
        Equal(true, points.All(p => p.Mean == p.Low && p.Low == p.High));
    });
    Check("Pinned chart selection clamps to nearest actual time", () =>
    {
        Reading[] data = [At(3), At(5), At(30)];
        Equal(1, PlotRange.Nearest(data, At(9).At));
        Equal(2, PlotRange.Nearest(data, At(75).At));
        Equal(0, PlotRange.Nearest(data, At(0).At));
        Equal(-1, PlotRange.Nearest([], At(0).At));
        Equal(.25, new PlotRange(At(0).At, At(8).At).Fraction(At(2).At));
    });
    Check("Jump to channel extrema skips missing values and keeps first ties", () =>
    {
        Reading[] data = [At(0, left: -1), At(1, left: 90), At(2, left: 60), At(3, left: 60)];
        Equal(2, TrendSeries.Extreme(data, MetricKind.Left, false));
        Equal(1, TrendSeries.Extreme(data, MetricKind.Left, true));
        Equal(-1, TrendSeries.Extreme([data[0]], MetricKind.Left, false));
    });
    Check("Status change navigation ignores radio strength and discontinuities", () =>
    {
        Reading[] rows = [At(0), At(1, 1), At(2, 1, signal: -91), At(30, 2), At(31, 3)];
        Equal(4, TrendSeries.FindChange(rows, 1, 1));
        Equal(1, TrendSeries.FindChange(rows, 4, -1));
        Equal(-1, TrendSeries.FindChange(rows, 1, -1));
    });
    Check("Jump to the next missing channel or collection gap", () =>
    {
        Reading[] samples = [At(0), At(1, left: -1), At(2, left: -1), At(8)];
        Equal(1, TrendSeries.NextGap(samples, MetricKind.Left, 0));
        Equal(3, TrendSeries.NextGap(samples, MetricKind.Right, 0));
        Equal(3, TrendSeries.NextGap(samples, MetricKind.Left, 1));
    });
    Check("Signal plot invalidates after clear and only for new data", () =>
    {
        var history = new SessionHistory();
        history.Observe(At(0).Device, At(0).At);
        history.Sample(At(1).At);
        var version = history.SignalRevision;
        history.Sample(At(1).At);
        Equal(version, history.SignalRevision);
        history.Clear();
        Equal(true, history.SignalRevision != version);
    });
    Check("Metrics distinguish no readings from incomplete current and past traces", () =>
    {
        Equal(true, MetricChecks.RunMetric("平稳时段").Contains("尚无采样"));
        Equal(true, MetricChecks.RunMetric("平稳时段", At(0)).Contains("首个采样"));
        Equal(true, AnalysisWindow.Describe([At(0)], false, _ => "").Contains("历史只有一个"));
    });
    Check("Median and quartiles interpolate even traces", () =>
    {
        int[] samples = [-90, -70, -60, -40];
        Equal(-65d, SignalTools.Quantile(samples, .5));
        Equal(-75d, SignalTools.Quantile(samples, .25));
        Equal(-55d, SignalTools.Quantile(samples, .75));
        Equal(-90d, SignalTools.Quantile([-90], .75));
    });
    Check("Lid baseline uses the actual middle of the distribution", () =>
    {
        Equal(true, MetricChecks.RunMetric("开盖信号对照", At(0, signal: -80), At(1, signal: -50)).Contains("中位 -65 dBm"));
    });
    Check("Signal strength trend cannot cross an outage", () =>
    {
        Equal(true, MetricChecks.RunMetric("移动趋势", At(0), At(1), At(2), At(5), At(6), At(10)).Contains("不足 6 点"));
    });
    Check("Filter recommendations show projected retention", () =>
    {
        Equal(true, MetricChecks.RunMetric("推荐过滤门槛", Enumerable.Range(0, 30).Select(i => At(i, signal: -62)).ToArray()).Contains("-67 dBm · 将保留 30/30"));
    });
    Check("Four isolated jumps in a long stable session are not frequent", () =>
    {
        Equal(true, MetricChecks.RunMetric("波动根因建议", Enumerable.Range(0, 7200).Select(i => At(i, signal: i is 2 or 10 ? -75 : -55)).ToArray()).Contains("未见频繁跳变"));
    });
    Check("Compare left discharge when right is missing", () =>
    {
        Equal(true, MetricChecks.RunMetric("放电分账", At(0, right: -1), At(1, left: 70, right: -1)).Contains("左耳 累计下降 10 个百分点"));
    });
    Check("Unused depleted ear cannot lower active-side battery", () =>
    {
        Equal(true, MetricChecks.RunMetric("低电量暴露", At(0, 2, left: 0), At(1, 2, left: 0)).Contains("低电量 0/2"));
    });
    Check("Single worn side with an absent partner is measurable", () =>
    {
        Equal(true, MetricChecks.RunMetric("低电量暴露", At(0, 1, left: 10, right: -1), At(1, 1, left: 10, right: -1)).Contains("低电量 2/2"));
    });
    Check("First low identifies specific ear without requiring its partner", () =>
    {
        Equal(true, MetricChecks.RunMetric("低电量首达时间", At(0, left: -1), At(1, left: -1, right: 20)).Contains("右耳"));
    });
    Check("Departure guidance retains a known low ear alongside a missing reading", () =>
    {
        Equal(true, MetricChecks.RunMetric("行前检查", At(0), At(1, left: -1, right: 20)).Contains("建议补电"));
    });
    Check("Rebounds exclude unavailable and charging sides independently", () =>
    {
        Equal(true, MetricChecks.RunMetric("未充电回弹", At(0, left: -1, right: 20), At(1, left: 80, right: 30)).Contains("左耳回弹 0 次 · 右耳回弹 1 次"));
    });
    Check("Independent jump detector retains known sides", () =>
    {
        Equal(true, MetricChecks.RunMetric("电量跳变排查", At(0, right: -1), At(1, left: 40, right: -1)).Contains("左耳 80→40%"));
    });
    Check("One charging side can independently report a drop", () =>
    {
        Equal(true, MetricChecks.RunMetric("充电期间意外下跌", At(0, right: -1, charging: true), At(1, left: 40, right: -1, charging: true)).Contains("共 1 次"));
    });
    Check("A single side ceasing charge before 100% is distinguishable from reaching full", () =>
    {
        var start = At(0, docked: true, charging: true);
        var end = At(1, docked: true, charging: true);
        Reading StopLeft(int value) => end with { Device = end.Device with { Left = new(value, false, false) } };
        Equal(true, MetricChecks.RunMetric("充电中断", start, StopLeft(90)).Contains("共 1 次"));
        Equal(true, MetricChecks.RunMetric("充电中断", start, StopLeft(100)).Contains("没有匹配"));
        Equal(true, MetricChecks.RunMetric("充电中断", start, StopLeft(-1)).Contains("没有匹配"));
    });
    Check("Charge changes at full do not suggest poor contact", () =>
    {
        Equal(true, MetricChecks.RunMetric("接触波动", At(0, left: 100, right: 100, docked: true, charging: true), At(1, left: 100, right: 100, docked: true)).Contains("切换 0 次"));
    });
    Check("Wear intervals end at the observed transition, not the previous sample", () =>
    {
        Reading[] rows = [At(0, 3), At(2, 3), At(3), At(4, 3), At(12)];
        var spans = Readings.Runs(rows, r => r.Wear).ToArray();
        Equal(3d, spans[0].Seconds);
        Equal(1d, spans[1].Seconds);
        Equal(0d, spans[2].Seconds);
        Equal(4d, spans.Sum(s => s.Seconds));
    });
    Check("Resume simulation matches the inclusive 120 second playback policy", () =>
    {
        Reading[] Trace(int excluded) => Enumerable.Range(0, excluded + 2)
            .Select(i => At(i, i == 0 || i == excluded + 1 ? 3 : 0)).ToArray();
        Equal(true, MetricChecks.RunMetric("自动恢复窗口", Trace(120)).Contains("约 1 次"));
        Equal(true, MetricChecks.RunMetric("自动恢复窗口", Trace(121)).Contains("约 0 次"));
    });
    Check("Solo use is weighted by time rather than number of samples", () =>
    {
        Equal(true, MetricChecks.RunMetric("单耳习惯", At(0, 1), At(3, 2), At(4)).Contains("左耳 3 秒"));
    });
    Check("Sitting unused on the desk is not a break", () =>
    {
        Equal(true, MetricChecks.RunMetric("休息区间", At(0), At(1), At(2)).Contains("暂未观察到完整休息"));
    });
    Check("An observed removal between uses is a break", () =>
    {
        Equal(true, MetricChecks.RunMetric("休息区间", At(0, 1), At(1), At(4, 1)).Contains("共 3 秒"));
    });
    Check("Summary uses real duration for the stereo record", () =>
    {
        Equal(true, MetricChecks.RunMetric("使用节奏摘要", At(0, 3), At(3, 3), At(5, 1), At(6, 2)).Contains("最长双耳连续 5 秒"));
    });
    Check("Native output rejects invalid requests before accessing default render device", () =>
    {
        Equal(true, Native.Output(new OutputRequest(7)).Error != null);
        Equal(true, Native.Output(new OutputRequest(0, Level: 60)).Error != null);
        Equal(true, Native.Output(new OutputRequest(1, new("fake", .25f, false), Level: 130)).Error != null);
    });
    Check("Output stamp on the wire carries no derived display value", () =>
    {
        var request = new OutputRequest(0, new OutputStamp("测试", .42f, true), Level: 45);
        using var data = System.Text.Json.JsonDocument.Parse(Native.OutputPayload(request));
        var value = data.RootElement;
        Equal(45, value.GetProperty("level").GetInt32());
        Equal("测试", value.GetProperty("expected").GetProperty("id").GetString());
        Equal(false, value.GetProperty("expected").TryGetProperty("level", out _));
        Equal(true, value.GetProperty("expected").GetProperty("muted").GetBoolean());
    });
    Check("Volume confirmation is limited to large rises and high unmute", () =>
    {
        var s = new OutputStamp("test", .30f, false);
        Equal(false, VolumeSafety.NeedsConfirmation(s, 49));
        Equal(true, VolumeSafety.NeedsConfirmation(s, 50));
        var high = new OutputStamp("test", .85f, true);
        Equal(false, VolumeSafety.NeedsConfirmation(high, 77));
        Equal(true, VolumeSafety.NeedsConfirmation(high, 85, true));
        Equal(true, VolumeSafety.NeedsConfirmation(high, 86));
    });
    Check("Output undo expires when an endpoint or its current state changes", () =>
    {
        var stamp = new OutputStamp("test", .4f, false);
        var undo = new VolumeUndo(0, stamp, 45);
        Equal(true, undo.ValidFor(0, stamp));
        Equal(false, undo.ValidFor(1, stamp));
        Equal(false, undo.ValidFor(0, stamp with { Id = "other" }));
        Equal(false, undo.ValidFor(0, stamp with { Muted = true }));
    });
    Check("Hide unavailable driver properties instead of inferring stereo", () =>
    {
        var sample = new OutputStamp("test", .5f, false);
        Equal("", new OutputDevice(sample, "test").Capabilities);
        Equal("双声道 · 设备支持 51 档音量", new OutputDevice(sample, "test", 2, 51).Capabilities);
    });
    Check("Closing a panel cancels its queued write without touching an endpoint", () =>
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var canceled = new CancellationTokenSource();
        int calls = 0;
        var service = new OutputVolume(request =>
        {
            Interlocked.Increment(ref calls);
            entered.Set();
            if (!release.Wait(TimeSpan.FromSeconds(4))) throw new TimeoutException();
            return new(new(new("mock", .5f, false), "Test"), null);
        });
        var read = service.ExecuteAsync(new(0));
        if (!entered.Wait(TimeSpan.FromSeconds(4))) throw new TimeoutException();
        var write = service.ExecuteAsync(new(0, new("mock", .5f, false), 30), canceled.Token);
        canceled.Cancel();
        release.Set();
        Equal(50, read.GetAwaiter().GetResult().Device!.Stamp.Level);
        try { write.GetAwaiter().GetResult(); throw new InvalidOperationException("Write escaped cancellation"); }
        catch (OperationCanceledException) { }
        Equal(1, calls);
    });
    Check("Session targeting is explicit and a missing session never becomes an endpoint edit", () =>
    {
        var stamp = new OutputStamp("endpoint", .3f, false, "private-app-instance");
        var change = new OutputRequest(1, stamp, Mute: true);
        Equal(true, change.Application);
        Equal(false, new OutputRequest(1).Application);
        Equal(false, stamp.ToString().Contains("private-app-instance"));
        Equal(true, Native.OutputPayload(change).Contains("\"application\":true"));
        Equal(true, Native.Sessions(12).Error != null);
        Equal(true, Native.Output(new(0, stamp with { Session = "" }, Mute: true)).Error != null);
    });
    Check("Mixer choices prioritize active sessions and disambiguate equal application names", () =>
    {
        MixerEntry Item(string session, string name, bool active = false, bool system = false) =>
            new(new(new("endpoint", .35f, false, session), "Headset"), name, active, system, 5);
        var entries = new[] { Item("a", "Music"), Item("b", "Music", true),
            Item("c", @"C:\local\file"), Item("b", "Music"), Item("d", "hidden", system: true) };
        var choices = SessionMixer.Choices(entries, id => "fallback");
        Equal(4, choices.Length);
        Equal("b", choices[0].Device.Stamp.Session);
        Equal("Music（2）", choices[1].Name);
        Equal("fallback", choices[2].Name);
        Equal("系统声音", choices[3].Name);
    });
    Check("Session listing is optional, lazy and independent of master volume", () =>
    {
        var reads = 0;
        var volume = new OutputVolume(_ => throw new InvalidOperationException(), role =>
        {
            reads++;
            return new([], null);
        });
        Equal(0, reads);
        var result = volume.ListAsync(0, CancellationToken.None).GetAwaiter().GetResult();
        Equal(1, reads);
        Equal(0, result.Items.Length);
        Equal(null, result.Error);
    });
    Check("A disappearing session is never replaced by a same-name application", () =>
    {
        var stamp = new OutputStamp("headset", .1f, false, "first");
        var changed = stamp with { Scalar = .3f };
        var entry = new MixerChoice(new(changed, "headset"), "Music", true);
        Equal(entry, SessionMixer.Restore([entry], stamp));
        Equal(null, SessionMixer.Restore([entry], stamp with { Session = "new" }));
        Equal(null, SessionMixer.Restore([entry], stamp with { Id = "speakers" }));
        Equal(null, SessionMixer.Restore([entry], null));
    });
    Check("Mixer distinguishes session mute from silent master without extrapolating an output level", () =>
    {
        var app = new OutputStamp("headset", .4f, false, "session");
        Equal(true, SessionMixer.MasterNotice(new("headset", 0, false), app).Contains("为零"));
        Equal(true, SessionMixer.MasterNotice(new("headset", .5f, true), app).Contains("静音"));
        Equal(true, SessionMixer.MasterNotice(new("speakers", .9f, false), app).Contains("核对"));
        Equal(true, SessionMixer.MasterNotice(new("headset", .5f, false), app).Contains("50%"));
    });
    Check("Application undo cannot cross-session even with identical endpoint, mute and level", () =>
    {
        var a = new OutputStamp("endpoint", .52f, false, "a");
        var undo = new VolumeUndo(0, a, 64);
        Equal(false, undo.ValidFor(0, a with { Session = "b" }));
        Equal(false, undo.ValidFor(0, a with { Session = null }));
    });
    Check("Child choices survive temporary suspension of their parent", () =>
    {
        string[] off = ["volume", "journal"];
        Equal(false, ModulePolicy.Active("mixer", off));
        Equal(false, ModulePolicy.Active("journal", off));
        Equal(true, ModulePolicy.Active("mixer", []));
        Equal(false, ModulePolicy.Active("bookmarks", ["player"]));
        Equal(false, ModulePolicy.Active("bookmarks", ["mediaInfo"]));
        Equal(true, ModulePolicy.Active("player", ["mediaInfo"]));
    });
    Check("Group changes preserve user choices outside the targeted category", () =>
    {
        string[] before = ["mixer", "player", "other"];
        var changed = ModulePolicy.ChangeGroup(before, ["mixer", "volume"], true);
        Equal("other,player", string.Join(",", changed));
        Equal("mixer,other,player,volume", string.Join(",", ModulePolicy.ChangeGroup(before, ["volume"], false)));
    });
    Check("Module previews separate direct changes from suspended dependent features", () =>
    {
        Equal("暂停  ·  M", ModulePolicy.Describe("mixer", "M", [], ["volume"])!);
        Equal("自动恢复  ·  M", ModulePolicy.Describe("mixer", "M", ["volume"], [])!);
        Equal("已选中，等待依赖  ·  M", ModulePolicy.Describe("mixer", "M", ["mixer", "volume"], ["volume"])!);
        Equal(true, ModulePolicy.Describe("mixer", "M", ["volume"], ["volume"]) == null);
    });
    Check("Component undo is bounded and redo is invalidated by a new choice", () =>
    {
        var history = new ModuleHistory();
        for (int i = 0; i < 28; i++) history.Saved([i.ToString()], ModuleHistory.Operation.Change);
        for (int i = 27; i >= 8; i--)
        {
            Equal(i.ToString(), history.Undo!.Single());
            history.Saved([(i + 1).ToString()], ModuleHistory.Operation.Back);
        }
        Equal(true, history.Undo == null);
        Equal("9", history.Redo!.Single());
        history.Saved(["8"], ModuleHistory.Operation.Forward);
        Equal("8", history.Undo!.Single());
        history.Saved(["9"], ModuleHistory.Operation.Change);
        Equal(true, history.Redo == null);
    });
    Check("Unsafe reminder and timer choices reset independently of other preferences", () =>
    {
        var clean = (new DesktopPreferences
        {
            LowThreshold = 37, DelayMs = -1, FocusWork = int.MaxValue,
            FocusRest = 0, FocusCycles = 99, PauseOnly = true
        }).Validated();
        Equal(20, clean.LowThreshold);
        Equal(650, clean.DelayMs);
        Equal(25, clean.FocusWork);
        Equal(1, clean.FocusCycles);
        Equal(0, clean.FocusRest);
        Equal(true, clean.PauseOnly);
    });
    Check("Window bounds and unknown motion choices never propagate to XAML", () =>
    {
        var clean = (new DesktopPreferences
        {
            Width = int.MaxValue, Height = 4096, Motion = -1, Material = 9, MiniView = 3, StartPage = 5
        }).Validated();
        Equal(0, clean.Width);
        Equal(4096, clean.Height);
        Equal(0, clean.Material);
        Equal(0, clean.Motion);
        Equal(3, clean.MiniView);
        Equal(5, clean.StartPage);
    });
    Check("Nested layout profiles and optional lists tolerate nulls, unknown entries and duplicates", () =>
    {
        var p = AppearanceProfile.Capture(" Study ", new() { WindowSize = -20, NoArt = true });
        var clean = (new DesktopPreferences
        {
            Profiles = [null!, p, p with { Name = "study" }, p with { Name = "bad\nname" }],
            DisabledModules = ["future", null!, "future", " journal "], PinnedTools = null!
        }).Validated();
        Equal("Study", clean.Profiles.Single().Name);
        Equal(0, clean.Profiles.Single().Apply(new()).WindowSize);
        Equal(true, clean.Profiles.Single().Apply(new()).NoArt);
        Equal("future,journal", string.Join(",", clean.DisabledModules));
        Equal(0, clean.PinnedTools.Length);
    });
    Check("Unversioned UTF8 preferences load, version upgrades stay read only", () =>
    {
        var path = Path.Combine(directory, "versions.json");
        var store = new PreferenceStore(path);
        File.WriteAllText(path, "{\"StartHidden\":true}", new UTF8Encoding(true));
        Equal(true, store.Load().StartHidden);
        const string newer = "{\"Schema\":9,\"Unknown\":1}";
        File.WriteAllText(path, newer);
        store.Load();
        Equal(true, store.Status == PreferenceStore.State.Newer);
        try { store.Save(new()); throw new Exception("overwrote newer settings"); }
        catch (IOException) { }
        Equal(newer, File.ReadAllText(path));
    });
    Check("Oversize preferences and malformed data remain intact after recovery starts", () =>
    {
        var path = Path.Combine(directory, "oversize.json");
        var store = new PreferenceStore(path);
        using (var file = File.Create(path)) file.SetLength(1_048_577);
        store.Load();
        Equal(true, store.Status == PreferenceStore.State.Oversized);
        Equal(1_048_577L, new FileInfo(path).Length);
        File.WriteAllText(path, "null");
        store.Load();
        Equal(true, store.Status == PreferenceStore.State.Invalid);
    });
    Check("Unreadable choices do not silently resume tracking or media metadata", () =>
    {
        var path = Path.Combine(directory, "truncated.json");
        var store = new PreferenceStore(path);
        Equal(false, store.Load().ConcealTracks);
        File.WriteAllText(path, "{");
        var fallback = store.Load();
        Equal(true, fallback.NoCovers && fallback.ConcealTracks && fallback.PauseOnly);
        Equal(false, ModulePolicy.Active("journal", fallback.DisabledModules));
        Equal(false, ModulePolicy.Active("mediaInfo", fallback.DisabledModules));
        Equal(false, ModulePolicy.Active("events", fallback.DisabledModules));
    });
    Check("Preferences create missing directories and commit complete snapshots without temporary files", () =>
    {
        var path = Path.Combine(directory, "prefs", "desktop.json");
        var store = new PreferenceStore(path);
        var options = store.Load() with { CloseToTray = true, PinnedTools = ["设备 · 信号"] };
        store.Save(options);
        store.Save(options with { NoArt = true });
        var copy = new PreferenceStore(path).Load();
        Equal(true, copy.NoArt && copy.CloseToTray);
        Equal("设备 · 信号", copy.PinnedTools.Single());
        Equal(1, Directory.GetFiles(Path.GetDirectoryName(path)!).Length);
    });
    Check("Stale app instances refuse to clobber newly created, edited or removed settings", () =>
    {
        var path = Path.Combine(directory, "several.json");
        var a = new PreferenceStore(path);
        var b = new PreferenceStore(path);
        a.Load();
        b.Load();
        void Refused()
        {
            try { b.Save(new()); throw new Exception("stale write"); }
            catch (IOException) { }
            Equal(true, b.Status == PreferenceStore.State.Changed);
        }
        a.Save(new() { CloseToTray = true });
        Refused();
        Equal(true, b.Load().CloseToTray);
        a.Save(new() { NoSignal = true });
        Refused();
        Equal(true, b.Load().NoSignal);
        File.Delete(path);
        Refused();
        Equal(false, File.Exists(path));
    });
    Check("Explicit damaged preference reset preserves the exact original alongside a valid document", () =>
    {
        var path = Path.Combine(directory, "damaged.json");
        var store = new PreferenceStore(path);
        File.WriteAllText(path, "broken fragments");
        store.Load();
        try { store.Save(new()); throw new Exception("damaged file replaced"); }
        catch (IOException) { }
        Equal("broken fragments", File.ReadAllText(path));
        store.ResetCorruptFile();
        Equal("broken fragments", File.ReadAllText(Directory.GetFiles(directory, "damaged.json.*.invalid").Single()));
        Equal(false, store.Load().NoCovers);
        Equal(true, store.Status == PreferenceStore.State.Ready);
    });
    Check("Manual recovery is independent of current settings and can be deleted", () =>
    {
        var path = Path.Combine(directory, "recovery.json");
        var store = new PreferenceStore(path);
        var original = store.Load() with { LowThreshold = 30, ConcealTracks = true };
        store.Save(original);
        Equal(true, store.RecoveryDate == null);
        store.CreateRecovery(original);
        store.Save(original with { LowThreshold = 10 });
        Equal(30, store.ReadRecovery().LowThreshold);
        Equal(true, store.ReadRecovery().ConcealTracks);
        Equal(10, store.Load().LowThreshold);
        store.RemoveRecovery();
        Equal(true, store.RecoveryDate == null);
        Equal(10, store.Load().LowThreshold);
    });
    Check("Recovery can bypass defaults on damage and refuses a changed original", () =>
    {
        var path = Path.Combine(directory, "rescue.json");
        var store = new PreferenceStore(path);
        store.CreateRecovery(store.Load() with { ConcealTracks = true, DisabledModules = ["journal"] });
        File.WriteAllText(path, "broken");
        store.Load();
        var restore = store.ReadRecovery();
        File.WriteAllText(path, "someone changed the file");
        try { store.ResetCorruptFile(restore); throw new Exception("stale restore"); }
        catch (IOException) { }
        Equal("someone changed the file", File.ReadAllText(path));
        store.Load();
        store.ResetCorruptFile(restore);
        Equal(true, store.Load().ConcealTracks);
        Equal("journal", store.Load().DisabledModules.Single());
    });
    Check("A malformed recovery point never displaces current settings or changes write access", () =>
    {
        var path = Path.Combine(directory, "bad-backup.json");
        var store = new PreferenceStore(path);
        store.Save(store.Load() with { PauseOnly = true });
        File.WriteAllText(path + ".restore", "{");
        try { store.ReadRecovery(); throw new Exception("unexpected restore"); }
        catch (IOException) { }
        Equal(true, store.Status == PreferenceStore.State.Ready);
        Equal(true, store.Load().PauseOnly);
        store.Save(new() { DefaultPin = true });
        Equal(true, store.Load().DefaultPin);
    });
    Check("Every appearance editor reads and writes just its own field and round trips all supported choices", () =>
    {
        var p = new DesktopPreferences { LowThreshold = 30, StartHidden = true, DisabledModules = ["mixer"] };
        var fields = StyleOption.All;
        Equal(fields.Count, fields.Select(f => f.Key).Distinct().Count());
        Equal(fields.Count, fields.Select(f => f.Title).Distinct().Count());
        foreach (var option in fields)
        {
            for (int i = 0; i < (option.Choices?.Length ?? 2); i++)
            {
                var next = option.Change(p, i);
                Equal(i, option.Read(next.Validated()));
                Equal(true, option.Change(next, option.Read(p)) == p);
                Equal(true, fields.All(f => f == option || f.Read(p) == f.Read(next)));
            }
        }
    });
    Check("Search includes values and categories across multiple terms", () =>
    {
        var match = StyleOption.All.Single(f => f.Matches(["窗口", "云母"]));
        Equal("窗口背景", match.Title);
        Equal(false, match.Modified(new()));
        Equal(true, match.Modified(new() { Material = 2 }));
        Equal("桌面亚克力", match.Label(new() { Material = 2 }));
    });
    Check("Resetting visual preferences covers all sections without enabling media or overwriting unrelated choices", () =>
    {
        var original = new DesktopPreferences
        {
            ConcealTracks = true, NoCovers = true, StaticSignal = true, SystemTitle = true, MiniView = 3,
            PauseOnly = true, StartHidden = true, DisabledModules = ["motion"]
        };
        var changed = StyleOption.Restore(original, new());
        Equal(true, changed == (original with { StaticSignal = false, SystemTitle = false, MiniView = 0 }));
        var partial = StyleOption.Restore(original, new(), StyleOption.All.Where(f => f.Section == "动画"));
        Equal(true, partial == (original with { StaticSignal = false }));
    });
    Check("New layouts capture motion, chrome, mini and meter settings, never privacy or device controls", () =>
    {
        var p = new DesktopPreferences
        {
            SystemTitle = true, NativeMeter = true, MotionSpeed = 2, ConcealTracks = true, MiniView = 3,
            StaticBattery = true, NoCovers = true, LowThreshold = 10, StartHidden = true
        };
        var profile = AppearanceProfile.Capture("look", p);
        var result = profile.Apply(new());
        Equal(true, result.SystemTitle && result.NativeMeter && result.StaticBattery);
        Equal(2, result.MotionSpeed);
        Equal(3, result.MiniView);
        Equal(false, result.NoCovers || result.ConcealTracks || result.StartHidden);
        Equal(20, result.LowThreshold);
        Equal(StyleOption.All.Count(o => !o.Private), profile.Values.Count);
    });
    Check("Old layouts keep newly introduced settings and discard untrusted actions even after resaving", () =>
    {
        var path = Path.Combine(directory, "legacy-layout.json");
        File.WriteAllText(path, """
            {"Profiles":[{"Name":"legacy","NoArt":true,"Motion":2,"CloseToTray":true,
            "ConcealTracks":false,"MiniSize":88,"DisabledModules":["events"]}]}
            """);
        var store = new PreferenceStore(path);
        var p = store.Load();
        var existing = new DesktopPreferences { ConcealTracks = true, MiniSize = 1, MotionSpeed = 2, SystemTitle = true };
        Equal(true, p.Profiles.Single().Apply(existing) == (existing with { NoArt = true, Motion = 2 }));
        Equal(2, p.Profiles.Single().Values.Count);
        store.Save(p);
        Equal(true, store.Load().Profiles.Single().Apply(existing) == (existing with { NoArt = true, Motion = 2 }));
    });
    Check("Separate motion and mini scopes can be applied without altering the window or transport", () =>
    {
        var layout = AppearanceProfile.Capture("fine", new()
            { NoPulse = true, Material = 2, HideScan = true, MiniSize = 2 });
        var result = layout.Apply(new(), useWindow: false, useBar: false, useMotion: true, useMini: true);
        Equal(true, result.NoPulse);
        Equal(2, result.MiniSize);
        Equal(0, result.Material);
        Equal(false, result.HideScan);
    });
    Check("Layout export omits the original name by default and rejects all personal non-appearance fields", () =>
    {
        var profile = AppearanceProfile.Capture("private-name", new()
        {
            PinnedTools = ["sensitive"], DisabledModules = ["events"], NoCovers = true, LowThreshold = 30
        });
        profile.Values["Device"] = System.Text.Json.JsonSerializer.SerializeToElement("sensitive", PreferenceJson.Default.String);
        var data = Encoding.UTF8.GetString(LayoutTransfer.Export(profile));
        foreach (var name in new[] { "sensitive", "Device\"", "private-name", "LowThreshold", "NoCovers", "PinnedTools", "DisabledModules" })
            Equal(false, data.Contains(name));
        Equal(true, Encoding.UTF8.GetString(LayoutTransfer.Export(profile, true)).Contains("private-name"));
    });
    Check("Layout transfer checks the document type, version, shape and exact supported values", () =>
    {
        var p = AppearanceProfile.Capture("Work", new() { NoSignal = true, MiniView = 2 });
        var copy = LayoutTransfer.Import(LayoutTransfer.Export(p));
        Equal("导入布局", copy.Name);
        Equal(true, copy.Apply(new()).NoSignal);
        Equal(2, copy.Apply(new()).MiniView);
        Equal("Work", LayoutTransfer.Import(LayoutTransfer.Export(p, true)).Name);
        var body = Encoding.UTF8.GetString(LayoutTransfer.Export(p));
        void Reject(string text)
        {
            try { LayoutTransfer.Import(Encoding.UTF8.GetBytes(text)); throw new Exception("unexpected layout"); }
            catch (InvalidDataException) { }
        }
        Reject("{}");
        Reject(body.Replace("AirPodsDesktop.Layout", "other"));
        Reject(body.Replace("\"Version\": 1", "\"Version\": 2"));
        Reject(body.Replace("\"MiniView\": 2", "\"MiniView\": 40"));
        Reject(body.Replace("NoSignal", "NoCovers"));
        Reject(body.Replace("\"MiniView\": 2", "\"MiniView\": 1, \"MiniView\": 2"));
        Reject(body.Replace("\"Version\": 1", "\"Version\": 0, \"Version\": 1"));
        Reject(new string(' ', 32769));
    });
    Check("Import chooses a new nonconflicting name without splitting UTF16 surrogate pairs", () =>
    {
        var p = new AppearanceProfile("Work");
        Equal("work (3)", LayoutTransfer.AvailableName("work", [p, new("Work (2)")]));
        var full = new string('名', 31) + "🎧123";
        var candidate = LayoutTransfer.AvailableName(full, [new(full)]);
        Equal(true, candidate.Length <= 36);
        Equal(false, candidate.Any(char.IsSurrogate));
        Equal("Solo", LayoutTransfer.AvailableName("Solo", [p]));
    });
    Check("Import bounds the file before allocating and also understands UTF8 BOM", () =>
    {
        var file = LayoutTransfer.Export(AppearanceProfile.Capture("desk", new()), true);
        using var input = new MemoryStream([0xef, 0xbb, 0xbf, .. file]);
        Equal("desk", LayoutTransfer.ReadAsync(input).GetAwaiter().GetResult().Name);
        using var oversize = new MemoryStream(new byte[40000]);
        try { LayoutTransfer.ReadAsync(oversize).GetAwaiter().GetResult(); throw new Exception("oversized import"); }
        catch (InvalidDataException) { }
        Equal(0L, oversize.Position);
    });
    Check("Separate alert thresholds support inherited, disabled and customized channels", () =>
    {
        var p = new DesktopPreferences { LeftThreshold = 0, RightThreshold = 30, BoxThreshold = 40 };
        Equal((0, 30, 40), BatteryAlerts.Limits(p));
        Equal((0, 30, 0), BatteryAlerts.Limits(p with { CaseAlert = false }));
        Equal((20, 20, 20), BatteryAlerts.Limits(new()));
        Equal((20, 30, 40), BatteryAlerts.Limits((p with { LeftThreshold = 119 }).Validated()));
    });
    Check("Battery alerts name only newly low parts, including the case when earbuds are charging", () =>
    {
        var alerts = new BatteryAlerts();
        var p = new DesktopPreferences();
        var d = new DeviceInfo(1, "test", new(10, false, true), new(20, false, true), new(80, false, false, false), -45);
        Equal("左耳 10%   右耳 20%", alerts.Check(d, p)!);
        Equal("充电盒 10%", alerts.Check(d with { Case = new(10, false, true, true) }, p)!);
        Equal<string?>(null, alerts.Check(d, p));
    });
    Check("Single-step BLE jitter cannot repeatedly warn, a new threshold or real recovery can rearm", () =>
    {
        var alerts = new BatteryAlerts();
        var p = new DesktopPreferences();
        bool Low(int percent) => alerts.Check(new(1, "test", new(percent, false, true), new(70, false, true),
            new(-1, false, false, false), -45), p) != null;
        Equal(true, Low(20));
        foreach (var x in new[] { 30, 20, -1, 20, 255, 10, 30, 20 }) Equal(false, Low(x));
        Equal(false, Low(40));
        Equal(true, Low(20));
        p = p with { LeftThreshold = 30 };
        Equal(true, Low(20));
    });
    Check("Optional second reminder occurs once when an already-low cell falls to ten percent", () =>
    {
        var alerts = new BatteryAlerts();
        var p = new DesktopPreferences { CriticalReminder = true };
        bool Low(int percent) => alerts.Check(new(1, "test", new(percent, false, true), new(70, false, true),
            new(-1, false, false, false), -45), p) != null;
        Equal(true, Low(20));
        Equal(true, Low(10));
        Equal(false, Low(0));
        Equal(false, Low(20));
        Equal(false, Low(10));
    });
    Check("Wear gating never consumes an unworn low cell or masks the case", () =>
    {
        var alerts = new BatteryAlerts();
        var p = new DesktopPreferences { WornAlertsOnly = true };
        var d = new DeviceInfo(1, "test", new(10, false, false), new(70, false, true), new(10, false, false, true), -45);
        Equal("充电盒 10%", alerts.Check(d, p)!);
        Equal("左耳 10%", alerts.Check(d with { Left = d.Left with { IsInEar = true } }, p)!);
        Equal<string?>(null, alerts.Check(d with { Left = new(80, true, false) }, p));
        Equal("左耳 10%", alerts.Check(d with { Left = d.Left with { IsInEar = true } }, p)!);
    });
    Check("Custom charge target requires a prior charge below the target, first discovery never fires", () =>
    {
        var a = new BatteryAlerts();
        var d = new DeviceInfo(1, "test", new(80, true, false), new(90, true, false), default, -50);
        Equal(false, a.FullyCharged(d, 80));
        Equal(false, a.FullyCharged(d with { Left = new(70, true, false) }, 80));
        Equal(true, a.FullyCharged(d, 80));
        Equal(false, a.FullyCharged(d, 80));
        Equal(false, a.FullyCharged(d, 70));
    });
    Check("A hidden ear or charging on the already-full side cannot arm the goal notification", () =>
    {
        var a = new BatteryAlerts();
        var d = new DeviceInfo(1, "test", new(100, true, false), new(100, true, false), default, -50);
        Equal(false, a.FullyCharged(d with { Left = new(-1, true, false) }));
        Equal(false, a.FullyCharged(d));
        Equal(false, a.FullyCharged(d with { Left = new(20, false, false) }));
        Equal(false, a.FullyCharged(d));
        Equal(false, a.FullyCharged(d with { Left = new(30, true, false) }));
        Equal(false, a.FullyCharged(d with { Left = new(100, false, true) }));
        Equal(false, a.FullyCharged(d));
    });
    Check("Charging and low thresholds do not cross model or binding changes", () =>
    {
        var a = new BatteryAlerts();
        var d = new DeviceInfo(1, "test", new(70, true, false), new(100, true, false), default, -50);
        Equal(false, a.FullyCharged(d));
        Equal(false, a.FullyCharged(d with { Model = 2, Left = new(100, true, false) }));
        var low = d with { Left = new(10, false, false), Case = new(-1, false, false, false) };
        Equal(true, a.Check(low, new()) != null);
        Equal<string?>(null, a.Check(low, new()));
        a.Reset();
        Equal(true, a.Check(low, new()) != null);
    });
    Check("Charge progress distinguishes missing cells, already reached and percentage points remaining", () =>
    {
        var d = new DeviceInfo(1, "test", new(70, true, false), new(90, true, false), default, -54);
        Equal("左耳还差 10 个百分点   ·   右耳已达标", BatteryAlerts.Progress(d, 80));
        Equal("等待双耳电量", BatteryAlerts.Progress(d with { Left = new(-1, false, false) }, 80));
        Equal("双耳已达标", BatteryAlerts.Progress(d, 70));
    });
    QuietHoursTests.Run(Check);
    NoticeQueueTests.Run(Check);
    MotionTests.Run(Check);
    ScanPromptTests.Run(Check);
    BatteryReadingTests.Run(Check);
    ScanTests.Run(Check);
    CoreSettingsTests.Run(Check);
    NearbyTests.Run(Check);
    ThemeTests.Run(Check);
    LayoutTests.Run(Check);
    AppearanceTests.Run(Check);
    PlayerStageTests.Run(Check);
    MediaSourcesTests.Run(Check);
    TimelineTests.Run(Check);
    MediaGateTests.Run(Check);
    MediaPrivacyTests.Run(Check);
    ArtworkTests.Run(Check);
    BookmarkTests.Run(Check);
    ChapterTests.Run(Check);
    PreviewTests.Run(Check);
    MiniTests.Run(Check);
    WindowLayoutTests.Run(Check);
    SleepTests.Run(Check);
    FocusTests.Run(Check);
    PlatformViewTests.Run(Check);
    JournalTests.Run(Check);
    OutputGuardTests.Run(Check);
    ControlIntentTests.Run(Check);
    LogTests.Run(Check);
    HistoryPerformanceTests.Run(Check);
    SearchPerformanceTests.Run(Check);
    JsonContractsTests.Run(Check);
    LogPerformanceTests.Run(Check);
    Check("FFI layouts", () =>
    {
        Equal(56, Marshal.SizeOf<Native.ApdDeviceState>());
        Equal(24, Marshal.SizeOf<Native.ApdSettings>());
        Equal(new IntPtr(4), Marshal.OffsetOf<Native.ApdDeviceState>(nameof(Native.ApdDeviceState.Left)));
        Equal(new IntPtr(20), Marshal.OffsetOf<Native.ApdDeviceState>(nameof(Native.ApdDeviceState.Right)));
        Equal(new IntPtr(36), Marshal.OffsetOf<Native.ApdDeviceState>(nameof(Native.ApdDeviceState.Case)));
    });
    Check("Immutable managed snapshot", () =>
    {
        Native.ApdDeviceState raw = default;
        raw.Model = 10;
        raw.Rssi = -50;
        raw.Left.Battery.Percent = 80;
        raw.Left.IsInEar = 1;
        raw.Right.Battery.Percent = -1;
        raw.Case.Battery.Percent = 60;
        raw.Case.Battery.IsCharging = 1;
        raw.Case.IsLidOpened = 1;
        var first = Native.ConvertState(raw, "AirPods Pro 3");
        Equal(new BatteryInfo(80, false, true), first.Left);
        Equal(false, first.Right.IsAvailable);
        Equal(new CaseInfo(60, true, false, true), first.Case);
        raw.Left.Battery.Percent = 20;
        var second = Native.ConvertState(raw, "AirPods Pro 3");
        Equal(80, first.Left.Percent);
        Equal(20, second.Left.Percent);
        Equal(true, second.HasLowBattery);
    });
    Check("Control JSON preserves unknown settings and validates commands", () =>
    {
        var state = Native.ControlState();
        Equal(0UL, state.ConnectionId);
        Equal(0UL, state.Revision);
        Equal("disconnected", state.Phase);
        Equal<int?>(null, state.ListeningMode);
        Equal<bool?>(null, state.ConversationAwareness);
        Equal<bool?>(null, state.OneEarAnc);
        Equal(false, Native.ControlSet(999, 1).Ok);
        Equal(false, Native.ControlSet(0, 3).Ok);
        Equal(false, Native.ControlSetChecked(0, 3, ulong.MaxValue).Ok);
    });
    Check("Unavailable control interface is not opened", () =>
    {
        var devices = Native.ControlListDevices();
        Equal(true, devices.Devices != null);
        var result = Native.ControlConnect(@"\\.\apd-nonexistent-control-test");
        Equal(false, result.Ok);
        Equal(true, !string.IsNullOrWhiteSpace(result.Error));
        Equal("disconnected", Native.ControlState().Phase);
    });
    Check("Control disconnect clears local conversation ducking", () =>
    {
        Equal(true, Native.ControlSetDuck(true).Ok);
        Equal(false, Native.ControlEnableDuck(0).Ok);
        Equal(true, Native.ControlState().DuckEnabled);
        Equal(true, Native.ControlDisconnect().Ok);
        Equal(false, Native.ControlState().DuckEnabled);
        Equal<int?>(null, Native.ControlState().ListeningMode);
    });
    foreach (var separator in new[] { "\n", "\r\n", "\r" })
    {
        Check("UTF-8/BOM tail with " + separator.Replace("\r", "CR").Replace("\n", "LF"), () =>
        {
            var path = Path.Combine(directory, "中文-日志.log");
            var lines = Enumerable.Range(0, 400).Select(i => $"中文🙂 {i}").ToArray();
            File.WriteAllText(path, string.Join(separator, lines) + separator, new UTF8Encoding(true));
            var expected = string.Join(Environment.NewLine, File.ReadLines(path).TakeLast(200));
            Equal(expected, Native.ReadLogTail(path));
        });
    }
    Check("Read while writer holds file open", () =>
    {
        var path = Path.Combine(directory, "active.log");
        using var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        writer.Write(Encoding.UTF8.GetBytes("live 日志\n"));
        writer.Flush();
        Equal("live 日志", Native.ReadLogTail(path));
    });
    Check("Empty and missing files", () =>
    {
        var path = Path.Combine(directory, "empty.log");
        File.WriteAllText(path, "");
        Equal("", Native.ReadLogTail(path));
        Equal(true, Native.ReadLogTail(path + ".missing").StartsWith("读取日志失败:"));
    });
    Check("Byte cap marks an oversized final line", () =>
    {
        var path = Path.Combine(directory, "huge.log");
        File.WriteAllText(path, new string('x', 1_000_000) + "🙂END");
        var result = Native.ReadLogTail(path);
        Equal(true, result.StartsWith("（日志内容过长，仅显示末尾片段）"));
        Equal(true, result.EndsWith("🙂END"));
        Equal(true, result.Length < 270_000);
    });
    Console.WriteLine($"{passed} managed/native checks passed.");
}
finally { Directory.Delete(directory, recursive: true); }

void Check(string name, Action action)
{
    action();
    ++passed;
    Console.WriteLine("PASS " + name);
}

internal sealed class FakePlayer : IPlayer
{
    public object Identity => this;
    public bool Playing { get; set; }
    public bool Paused => !Playing;
    public bool Accept { get; set; } = true;
    public List<PlayerCommand> Commands { get; } = new();
    public Task<bool> SendAsync(PlayerCommand command)
    {
        Commands.Add(command);
        if (Accept) Playing = command == PlayerCommand.Play;
        return Task.FromResult(Accept);
    }
}
