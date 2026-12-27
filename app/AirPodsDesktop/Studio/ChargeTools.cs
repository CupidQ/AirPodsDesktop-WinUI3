using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;
internal static class ChargeTools
{
    public const string Group = "充电检查";
    public static IEnumerable<AnalysisMetric> Create()
    {
        yield return new("充电过程图", "标出不同充电组合及最近阶段", Timeline);
        yield return new("补电时长", "按双耳、单耳和不充电拆分有效时间", Duration);
        yield return new("单侧未充排查", "比较双耳在盒且未满电时只有一侧充电的样本", SingleSide);
        yield return new("充电中断", "找出未满电且仍在盒内时停止充电的时刻", Interrupted);
        yield return new("接触波动", "识别在盒状态下充电标志反复切换", ContactChanges);
        yield return new("归盒启动延迟", "从双耳放回到第一次充电信号的间隔", DockDelay);
        yield return new("充电盒外部供电", "汇总充电盒本身的充电时段", ExternalPower);
        yield return new("同步补电", "找出盒与左右耳同时充电的最长连续区间", Simultaneous);
        yield return new("充电盒净消耗", "仅累计未接电且给耳机充电期间的盒电量下降", CaseDrain);
        yield return new("补电增量", "仅在对应一侧持续充电时累计每路上升值", Gain);
        yield return new("双耳满电节点", "查看双耳从未满到满电的时刻", Full);
        yield return new("外部供电中断", "标记充电盒未满时停止充电的瞬间", Unplugged);
        yield return new("在盒无电量", "筛出已归盒但耳机或盒读数缺失的情况", MissingInCase);
        yield return new("电量收敛", "分析同时充电后左右差距是否缩小", Convergence);
        yield return new("长时间停滞", "识别双耳持续充电却连续二十分钟读数不动的阶段", Plateau);
        yield return new("开盖对比", "统计盒盖打开和合上时的耳机充电比例", ByLid);
        yield return new("取出时电量", "列出最近从盒中取出时左右耳可用电量", Removal);
        yield return new("充电期间意外下跌", "定位持续充电中同一侧电量反向下降的时刻", UnexpectedDrop);
        yield return new("低电量盒供电", "统计充电盒电量偏低时仍在给耳机充电的时段", LowCase);
        yield return new("充电触点自检", "结合当前电量、在盒状态和稳定采样给出检查步骤", Contacts);
    }

    private static string Timeline(Reading[] rows)
    {
        var latest = new Queue<Readings.Span>(6);
        int count = 0;
        foreach (var segment in Readings.Runs(rows, r => r.Charge))
        {
            if (latest.Count == 6) latest.Dequeue();
            latest.Enqueue(segment);
            count++;
        }
        return $"共 {count} 段\n" + string.Join("\n",
            latest.Select(s => $"{s.First.At:HH:mm:ss} · {s.First.ChargeLabel} · {s.Count} 点"));
    }

    private static string Duration(Reading[] rows) => Readings.Durations(rows, r => r.ChargeLabel);

    private static string SingleSide(Reading[] rows)
    {
        int total = 0, left = 0, right = 0;
        foreach (var row in rows)
        {
            if (!row.Docked || !row.Known || row.L >= 100 || row.R >= 100) continue;
            total++;
            if (row.Charge == 2) left++;
            if (row.Charge == 1) right++;
        }
        return total == 0 ? "没有符合条件的在盒读数" :
            $"左侧未充 {left} 点 · 右侧未充 {right} 点。若持续存在请重新放置耳机。";
    }

    private static string Interrupted(Reading[] rows)
    {
        static bool InterruptedSide(BatteryInfo a, BatteryInfo b) =>
            a.IsCharging && !b.IsCharging && b.Percent is >= 0 and < 100;
        return Readings.ChargeEvents(rows, (a, b) => a.Docked && b.Docked &&
            (InterruptedSide(a.Device.Left, b.Device.Left) || InterruptedSide(a.Device.Right, b.Device.Right)));
    }

    private static string ContactChanges(Reading[] rows)
    {
        static bool Changed(BatteryInfo a, BatteryInfo b) => a.Percent is >= 0 and < 100 &&
            b.Percent is >= 0 and < 100 && a.IsCharging != b.IsCharging;
        int count = Readings.Pairs(rows).Count(p => p.A.Docked && p.B.Docked &&
            (Changed(p.A.Device.Left, p.B.Device.Left) || Changed(p.A.Device.Right, p.B.Device.Right)));
        return $"未满电时切换 {count} 次 · " + (count >= 4 ?
            "请检查耳机是否放稳，电量管理策略也会触发切换。" : "未观察到频繁切换");
    }

    private static string DockDelay(Reading[] rows)
    {
        var p = Readings.Pairs(rows).LastOrDefault(p => !p.A.Docked && p.B.Docked);
        if (p.B.Device == null)
            return "未观察到双耳归盒";
        var r = Readings.Following(rows, p.B).TakeWhile(r => r.Docked).FirstOrDefault(r => r.Charging);
        return r.Device == null ? "归盒后未报告充电，满电时可能正常" : $"归盒后约 {(r.At - p.B.At).TotalSeconds:0} 秒开始补电";
    }

    private static string ExternalPower(Reading[] rows) => Readings.Durations(rows, r => r.Power ? "盒正在充电" : "盒未报告充电");

    private static string Simultaneous(Reading[] rows) => $"三路同时充电 {rows.Count(r => r.Power && r.Charge == 3)} 点 · 最长连续 {Readings.Longest(rows, r => r.Power && r.Charge == 3)} 点";

    private static string CaseDrain(Reading[] rows)
    {
        int count = 0, drop = 0;
        foreach (var (a, b) in Readings.Pairs(rows))
        {
            if (a.Power || b.Power || !a.Charging || !b.Charging || a.C < 0 || b.C < 0) continue;
            count++;
            drop += Math.Max(0, a.C - b.C);
        }
        return count == 0 ? "没有可比较的盒电量" :
            $"相邻可比样本 {count} 对 · 盒电量累计下降 {drop} 个百分点，不代表转换效率";
    }

    private static string Gain(Reading[] rows)
    {
        static int Increase(int before, int after, bool charging) =>
            charging && before >= 0 && after > before ? after - before : 0;
        int left = 0, right = 0, box = 0;
        foreach (var (a, b) in Readings.Pairs(rows))
        {
            left += Increase(a.L, b.L, a.Device.Left.IsCharging && b.Device.Left.IsCharging);
            right += Increase(a.R, b.R, a.Device.Right.IsCharging && b.Device.Right.IsCharging);
            box += Increase(a.C, b.C, a.Power && b.Power);
        }
        return $"累计上升（百分点）\n左 {left}  右 {right}  盒 {box}";
    }

    private static string Full(Reading[] rows) => Readings.ChargeEvents(rows, (a, b) => a.Known && a.Weak < 100 && b.Weak == 100);

    private static string Unplugged(Reading[] rows) => Readings.ChargeEvents(rows, (a, b) => a.Power && !b.Power && b.C is >= 0 and < 100);

    private static string MissingInCase(Reading[] rows)
    {
        int total = 0, ears = 0, box = 0;
        foreach (var row in rows)
        {
            if (!row.Docked) continue;
            total++;
            if (!row.Known) ears++;
            if (row.C < 0) box++;
        }
        return total == 0 ? "没有双耳在盒标记" :
            $"在盒 {total} 点 · 耳机读数不全 {ears} 点 · 盒未报告 {box} 点";
    }

    private static string Convergence(Reading[] rows)
    {
        var x = Readings.Runs(rows, r => r.Charge == 3 && r.Known ? 1 : 0).LastOrDefault(s => s.First.Charge == 3 && s.First.Known && s.Count >= 2);
        return x == null ? "缺少连续双耳充电记录" : $"最近双耳补电期间差距从 {x.First.Gap} 变为 {x.Last.Gap} 个百分点";
    }

    private static string Plateau(Reading[] rows)
    {
        static bool Eligible(Reading r) => r.Charge == 3 && r.Known && r.Weak < 100;
        int longRuns = 0;
        double longest = -1;
        foreach (var span in Readings.Runs(rows, r => Eligible(r) ? r.L * 101 + r.R : -1))
        {
            if (!Eligible(span.First)) continue;
            longest = Math.Max(longest, span.Seconds);
            if (span.Seconds >= 1200) longRuns++;
        }
        return longest < 0 ? "暂无双耳充电区间" :
            $"最长不变 {longest / 60:0.0} 分钟 · 达到 20 分钟的有 {longRuns} 段。电量以 10% 档上报。";
    }

    private static string ByLid(Reading[] rows) => string.Join("\n",
        rows.GroupBy(r => r.Device.Case.IsLidOpened, r => r.Charging)
            .Select(g => $"{(g.Key ? "开盖" : "合盖")} · 耳机正在补电 {g.Count(on => on) / (double)g.Count():P0}"));

    private static string Removal(Reading[] rows)
    {
        var v = Readings.Pairs(rows).Where(p => p.A.Docked && !p.B.Docked).Select(p => p.B).TakeLast(5).ToArray();
        return v.Length == 0 ? "未观察到取出事件" : string.Join("\n", v.Select(r => $"{r.At:HH:mm:ss} · 左 {r.Device.Left.Display} 右 {r.Device.Right.Display}"));
    }

    private static string UnexpectedDrop(Reading[] rows)
    {
        static bool Dropped(BatteryInfo a, BatteryInfo b) => a.IsAvailable && b.IsAvailable &&
            a.IsCharging && b.IsCharging && b.Percent < a.Percent;
        return Readings.ChargeEvents(rows, (a, b) => Dropped(a.Device.Left, b.Device.Left) ||
            Dropped(a.Device.Right, b.Device.Right) ||
            (a.Power && b.Power && a.C >= 0 && b.C >= 0 && b.C < a.C));
    }

    private static string LowCase(Reading[] rows) => $"盒电量 ≤20% 且仍供电 {rows.Count(r => r.C is >= 0 and <= 20 && r.Charging && !r.Power)} 点 · 最长连续 {Readings.Longest(rows, r => r.C is >= 0 and <= 20 && r.Charging && !r.Power)} 点";

    private static string Contacts(Reading[] rows)
    {
        var r = rows[^1];
        if (!r.Docked)
            return "先将左右耳放回充电盒，保持盒盖打开。";
        if (!r.Known)
            return "等待两侧电量回传。";
        if (r.Weak == 100)
            return "双耳已满电，不宜用充电状态判断触点。";
        if (r.C == 0 && !r.Power)
            return "请先给充电盒供电。";
        var recent = Readings.Latest(rows.AsSpan(Math.Max(0, rows.Length - 5)));
        const string wait = "保持耳机在盒中，再观察 5 秒。";
        if (recent.Length < 5) return wait;
        foreach (var sample in recent)
            if (!sample.Docked || !sample.Known || sample.Charge != r.Charge) return wait;
        return (r.L < 100 && !r.Device.Left.IsCharging) || (r.R < 100 && !r.Device.Right.IsCharging) ? "有未满电的一侧尚未报告充电，重新放置后复测。" : "未满电的耳机都报告正在充电。";
    }
}
