using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;
internal static class PowerTools
{
    public const string Group = "续航分析";
    public static IEnumerable<AnalysisMetric> Create()
    {
        yield return new("双耳续航曲线", "按较低电量画图并标注三路初末读数", Change);
        yield return new("电量区间", "识别使用期间各部件上下限", Range);
        yield return new("读数可信度", "统计缺失比例，防止把无数据当成耗尽", Coverage);
        yield return new("放电分账", "排除充电和跳时，分别累计左右耳下降的百分点", Drain);
        yield return new("不平衡持续度", "量化左右耳差距达到 20 个百分点的持续性", Imbalance);
        yield return new("耗电偏侧", "按双耳佩戴且没有充电时的电量比较较低的一侧", WeakSide);
        yield return new("差距峰值定位", "定位最大不平衡和当时佩戴状态", WidestGap);
        yield return new("电量跳变排查", "捕捉突然变化至少 30 个百分点的异常读数", Jumps);
        yield return new("未充电回弹", "定位未显示充电却出现电量上涨的时刻", Rebounds);
        yield return new("低电量暴露", "统计未充电且电量低于或等于 20% 的使用样本", LowExposure);
        yield return new("提醒阈值回放", "比较三档阈值下可能触发的双耳合计次数", AlertReplay);
        yield return new("低电量首达时间", "标出首次到达 30%、20%、10% 的本地时刻", FirstLow);
        yield return new("电量平台期", "查看三路最近一次稳定读数持续的采样数", Plateau);
        yield return new("耗电档位分布", "比较双耳较低电量所在区间的频率", Distribution);
        yield return new("充电盒读数断档", "计算最长连续未知区间并给出恢复建议", MissingCase);
        yield return new("左右耳落差变化", "对比首末两组完整读数判断是否趋于均衡", GapChange);
        yield return new("放电速率", "仅计算连续双耳使用至少 20 分钟且下降两档的区间", DischargeRate);
        yield return new("补电优先级", "综合三路余量、充电状态与左右差距排序", Priority);
        yield return new("单耳接力建议", "按剩余电量和当前充电状态推荐可用一侧", Relay);
        yield return new("行前检查", "按三路读数生成是否需要补电和核对的清单", Departure);
    }

    private static string Change(Reading[] rows) => Readings.Channels(rows,
        v => $"{v.First}% → {v.Last}%  ({v.Last - v.First:+0;-0;0} 个百分点)");

    private static string Range(Reading[] rows) => Readings.Channels(rows,
        v => $"最低 {v.Min}%   最高 {v.Max}%   振幅 {v.Max - v.Min} 个百分点");

    private static string Coverage(Reading[] rows) => Readings.Channels(rows,
        v => $"有效 {v.Count / (double)rows.Length:P1} · 缺失 {rows.Length - v.Count} 点");

    private static string Drain(Reading[] rows)
    {
        static string Side(Reading[] source, Func<DeviceInfo, BatteryInfo> get)
        {
            int count = 0, drop = 0;
            foreach (var (a, b) in Readings.Pairs(source))
            {
                var before = get(a.Device);
                var after = get(b.Device);
                if (!Readings.CanCompare(before, after)) continue;
                count++;
                drop += Math.Max(0, before.Percent - after.Percent);
            }
            return count == 0 ? "暂无连续读数" : $"累计下降 {drop} 个百分点 · {count} 对";
        }
        return $"左耳 {Side(rows, d => d.Left)}\n右耳 {Side(rows, d => d.Right)}";
    }

    private static string Imbalance(Reading[] rows)
    {
        int known = 0, wide = 0;
        foreach (var row in rows)
        {
            if (!row.Known) continue;
            known++;
            if (row.Gap >= 20) wide++;
        }
        if (known == 0) return "暂无双耳读数";
        return $"不平衡占比 {wide / (double)known:P1} · 最长连续 {Readings.Longest(rows, r => r.Known && r.Gap >= 20)} 点";
    }

    private static string WeakSide(Reading[] rows)
    {
        int left = 0, right = 0, equal = 0;
        foreach (var row in rows)
        {
            if (!row.Known || row.Charging || !row.Device.IsBothInEar) continue;
            if (row.L < row.R) left++;
            else if (row.R < row.L) right++;
            else equal++;
        }
        return left + right + equal == 0 ? "没有双耳使用样本" :
            $"左耳更低 {left} 点 · 右耳更低 {right} 点 · 一致 {equal} 点";
    }

    private static string WidestGap(Reading[] rows)
    {
        var max = rows.Where(r => r.Known).OrderByDescending(r => r.Gap).FirstOrDefault();
        return max.Device == null ? "暂无双耳读数" : $"{max.At:HH:mm:ss}  左 {max.L}%  右 {max.R}% · {(max.Device.IsBothInEar ? "双耳佩戴" : "未同时佩戴")}";
    }

    private static string Jumps(Reading[] rows)
    {
        static bool Large(int a, int b) => a >= 0 && b >= 0 && Math.Abs(a - b) >= 30;
        var (count, changes) = Readings.RecentChanges(rows, 4, (a, b) =>
            Large(a.L, b.L) || Large(a.R, b.R) || Large(a.C, b.C));
        var latest = changes.Select(p =>
        {
            var parts = new List<string>();
            if (Large(p.A.L, p.B.L)) parts.Add($"左耳 {p.A.L}→{p.B.L}%");
            if (Large(p.A.R, p.B.R)) parts.Add($"右耳 {p.A.R}→{p.B.R}%");
            if (Large(p.A.C, p.B.C)) parts.Add($"盒 {p.A.C}→{p.B.C}%");
            return $"{p.B.At:HH:mm:ss}  {string.Join("  ", parts)}";
        });
        return $"跳变 {count} 次。若附近有多个设备，可核对地址。\n" + string.Join("\n", latest);
    }

    private static string Rebounds(Reading[] rows)
    {
        static bool Rose(BatteryInfo a, BatteryInfo b) => Readings.CanCompare(a, b) && b.Percent > a.Percent;
        int left = 0, right = 0;
        foreach (var (a, b) in Readings.Pairs(rows))
        {
            if (Rose(a.Device.Left, b.Device.Left)) left++;
            if (Rose(a.Device.Right, b.Device.Right)) right++;
        }
        return left + right == 0 ? "没有检测到回弹" :
            $"左耳回弹 {left} 次 · 右耳回弹 {right} 次，读数波动也可能造成短时回弹。";
    }

    private static string LowExposure(Reading[] rows)
    {
        static int Active(BatteryInfo side) => side.IsInEar && !side.IsCharging ? side.Percent : -1;
        int count = 0, low = 0, critical = 0;
        foreach (var row in rows)
        {
            if (Readings.LowerValid(Active(row.Device.Left), Active(row.Device.Right)) is not int level) continue;
            count++;
            if (level <= 20) low++;
            if (level <= 10) critical++;
        }
        return count == 0 ? "暂无有效佩戴样本" :
            $"佩戴侧低电量 {low}/{count} 点 · 其中 ≤10% 有 {critical} 点";
    }

    private static string AlertReplay(Reading[] rows) => string.Join("\n", new[] { 10, 20, 30 }.Select(t =>
    {
        var alert = new BatteryAlerts();
        var options = new DesktopPreferences
        {
            LowThreshold = t,
            CaseAlert = false
        };
        return $"{t}% · {rows.Count(r => alert.Check(r.Device, options) != null)} 次";
    }));

    private static string FirstLow(Reading[] rows)
    {
        static int Available(BatteryInfo side) => side.IsCharging ? -1 : side.Percent;
        return string.Join("\n", new[] { 30, 20, 10 }.Select(limit =>
        {
            var first = rows.FirstOrDefault(r =>
                Readings.LowerValid(Available(r.Device.Left), Available(r.Device.Right)) <= limit);
            if (first.Device == null) return $"≤ {limit}%  未观察到";
            int l = Available(first.Device.Left), r = Available(first.Device.Right);
            var left = l >= 0 && l <= limit;
            var right = r >= 0 && r <= limit;
            var name = left && right ? "双耳" : left ? "左耳" : "右耳";
            return $"≤ {limit}%  {first.At:HH:mm:ss}  {name}";
        }));
    }

    private static string Plateau(Reading[] rows) => Readings.Plateaus(rows);

    private static string Distribution(Reading[] rows)
    {
        var levels = Readings.Histogram(rows, r => r.Known ? r.Weak : null);
        var result = string.Join("\n", levels.Select(g => $"{g.Key}%   {g.Value} 点"));
        return result.Length == 0 ? "暂无读数" : result;
    }

    private static string MissingCase(Reading[] rows)
    {
        var missing = Readings.Longest(rows, r => r.C < 0);
        return missing == 0 ? "盒电量读数连续" : $"最长 {missing} 个点无读数，请开盖并放入一只耳机复测。";
    }

    private static string GapChange(Reading[] rows)
    {
        int first = Array.FindIndex(rows, r => r.Known);
        int last = Array.FindLastIndex(rows, r => r.Known);
        if (last <= first) return "需要两个完整读数";
        int delta = rows[last].Gap - rows[first].Gap;
        return $"差距 {rows[first].Gap} → {rows[last].Gap} 个百分点 · {(delta == 0 ? "持平" : delta > 0 ? "扩大" : "缩小")}";
    }

    private static string DischargeRate(Reading[] rows)
    {
        var run = Readings.Latest(rows);
        int start = run.Length;
        while (start > 0 && run[start - 1] is { Known: true, Device.IsBothInEar: true, Charging: false })
            start--;
        var n = run[start..];
        if (n.Length < 2) return "需要连续双耳使用样本";
        double hours = (n[^1].At - n[0].At).TotalHours;
        int drop = n[0].Weak - n[^1].Weak;
        const string longer = "选择更长区间，需至少 20 分钟、下降两档且没有回弹或突降。";
        if (hours < 1d / 3 || drop < 20) return longer;
        for (int i = 1; i < n.Length; i++)
            if (n[i - 1].Weak - n[i].Weak is < 0 or > 10) return longer;
        return $"较低一侧电量每小时下降约 {drop / hours:0} 个百分点。粗粒度估算，不代表电池健康度。";
    }

    private static string Priority(Reading[] rows)
    {
        var r = rows[^1];
        var list = new[]
        {
            ("左耳", r.L, r.Device.Left.IsCharging),
            ("右耳", r.R, r.Device.Right.IsCharging),
            ("充电盒", r.C, r.Device.Case.IsCharging)
        }.Where(x => x.Item2 is >= 0 and < 100 && !x.Item3).OrderBy(x => x.Item2);
        return list.Any() ? string.Join(" → ", list.Select(x => $"{x.Item1} {x.Item2}%")) : "没有可排序的待充设备";
    }

    private static string Relay(Reading[] rows)
    {
        var r = rows[^1];
        if (!r.Known)
            return "等待双耳电量";
        if (r.Device.Left.IsCharging && r.Device.Right.IsCharging)
            return "双耳均在充电";
        if (r.Gap == 0 && !r.Charging)
            return "双耳均衡，可以任选一侧";
        bool left = !r.Device.Left.IsCharging && (r.Device.Right.IsCharging || r.L > r.R);
        return (left ? r.L : r.R) == 0 ? "请先补电" : left ? $"可使用左耳 {r.L}%" : $"可使用右耳 {r.R}%";
    }

    private static string Departure(Reading[] rows)
    {
        var r = rows[^1];
        var result = new List<string>();
        if (!r.Known || r.C < 0)
            result.Add("读数不完整，请开盖核实。");
        if (Readings.LowerValid(r.L, r.R) <= 30)
            result.Add("至少一只耳机余量不足或等于 30%，建议补电。");
        if (r.C is >= 0 and <= 20)
            result.Add("充电盒电量低，建议携带充电线。");
        if (r.Known && r.Gap >= 20)
            result.Add("左右电量差异较大，请确认较低一侧接触充电触点。");
        return result.Count == 0 ? "三项读数都在检查线以上。实际可用时长取决于音量和模式。" : string.Join("\n", result);
    }
}
