using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;
internal static class WearTools
{
    public const string Group = "佩戴节奏";
    public static IEnumerable<AnalysisMetric> Create()
    {
        yield return new("佩戴状态图", "可视化左右与双耳切换时间线", Timeline);
        yield return new("时长分摊", "剔除时钟缺口，按四种状态累计秒数", Duration);
        yield return new("连续佩戴纪录", "跨单耳和双耳切换合并佩戴区间", Longest);
        yield return new("短摘戴排查", "列出持续三个采样点以内的短暂状态", BriefRemovals);
        yield return new("双耳中断", "记录从双耳变成单耳或完全摘下的次数", StereoInterruptions);
        yield return new("先摘哪一侧", "比较双耳改为左耳和右耳的频率", FirstRemoved);
        yield return new("单耳习惯", "对比左右单耳独立使用的比例", SoloShare);
        yield return new("直接换耳", "找出相邻采样由左换右或由右换左的时刻", Swap);
        yield return new("双耳就绪用时", "计算从先戴一侧到两侧就位的平均间隔", StereoDelay);
        yield return new("休息区间", "区分短暂摘下与超过一分钟的间歇", Breaks);
        yield return new("当前连续状态", "显示本次佩戴方式从何时开始", Latest);
        yield return new("自动暂停模拟", "比较双耳和单耳策略的潜在触发次数，不发送命令", PauseReplay);
        yield return new("自动恢复窗口", "比较两分钟内戴回与长时间摘下", ResumeReplay);
        yield return new("防误触策略推荐", "检查是否有孤立的单点状态", Debounce);
        yield return new("佩戴与充电冲突", "检测同一侧同时报告佩戴和充电", SensorConflict);
        yield return new("开盒后佩戴", "找出打开盒盖后首次佩戴的间隔", LidToWear);
        yield return new("摘下后归盒", "检查最近一次完全摘下后是否收到入盒信号", RemovalToDock);
        yield return new("佩戴侧信号对照", "查看不同佩戴方式下的信号稳定范围", SignalBySide);
        yield return new("佩戴中电量缺失", "定位实际使用一侧没有返回电量的样本", MissingDuringWear);
        yield return new("使用节奏摘要", "汇总有效状态切换、佩戴时长与最长双耳时段", Summary);
    }

    private static string Timeline(Reading[] rows) => Readings.Timeline(Readings.Runs(rows, r => r.Wear));

    private static string Duration(Reading[] rows) => Readings.Durations(rows, r => r.Side);

    private static string Longest(Reading[] rows)
    {
        var best = Readings.Runs(rows, r => r.Wear == 0 ? 0 : 1).Where(x => x.First.Wear != 0).MaxBy(x => x.Seconds);
        return best == null ? "没有佩戴记录" : $"{best.First.At:HH:mm:ss} 开始，连续约 {best.Seconds:0} 秒";
    }

    private static string BriefRemovals(Reading[] rows) => Readings.Timeline(Readings.CompleteRuns(rows, r => r.Wear).Where(s => s.Count <= 3));

    private static string StereoInterruptions(Reading[] rows) => $"共 {Readings.Pairs(rows).Count(p => p.A.Wear == 3 && p.B.Wear != 3)} 次离开双耳状态";

    private static string FirstRemoved(Reading[] rows)
    {
        var p = Readings.Pairs(rows).Where(p => p.A.Wear == 3).ToArray();
        return $"先摘左耳 {p.Count(x => x.B.Wear == 2)} 次 · 先摘右耳 {p.Count(x => x.B.Wear == 1)} 次 · 同时摘下 {p.Count(x => x.B.Wear == 0)} 次";
    }

    private static string SoloShare(Reading[] rows)
    {
        var spans = Readings.Pairs(rows).Where(p => p.A.Wear is 1 or 2).ToArray();
        if (spans.Length == 0) return "暂无可确认的单耳使用时长";
        double Seconds(int ear) => spans.Where(p => p.A.Wear == ear).Sum(p => (p.B.At - p.A.At).TotalSeconds);
        double left = Seconds(1), right = Seconds(2);
        return $"左耳 {left:0.#} 秒（{left / (left + right):P0}） · 右耳 {right:0.#} 秒（{right / (left + right):P0}）";
    }

    private static string Swap(Reading[] rows)
    {
        var v = Readings.Pairs(rows).Where(p => p.A.Wear is 1 or 2 && p.B.Wear == 3 - p.A.Wear).ToArray();
        return $"直接切换 {v.Length} 次\n" + string.Join("\n", v.TakeLast(4).Select(p => $"{p.B.At:HH:mm:ss} {p.A.Side} → {p.B.Side}"));
    }

    private static string StereoDelay(Reading[] rows)
    {
        var v = Readings.Runs(rows, r => r.Wear).ToArray();
        var t = v.Zip(v.Skip(1)).Where(p => p.First.First.Wear is 1 or 2 && p.Second.First.Wear == 3 && Readings.Adjacent(p.First.Last, p.Second.First)).Select(p => (p.Second.First.At - p.First.First.At).TotalSeconds).ToArray();
        return t.Length == 0 ? "未观察到单耳转双耳" : $"{t.Length} 次转换，平均 {t.Average():0.0} 秒";
    }

    private static string Breaks(Reading[] rows)
    {
        var pauses = Readings.CompleteRuns(rows, r => r.Wear == 0 ? 0 : 1)
            .Where(s => s.First.Wear == 0).ToArray();
        if (pauses.Length == 0) return "暂未观察到完整休息区间";
        return $"完整休息 {pauses.Length} 次 · 短于 1 分钟 {pauses.Count(s => s.Seconds < 60)} 段 · " +
            $"达到 1 分钟 {pauses.Count(s => s.Seconds >= 60)} 段 · 共 {pauses.Sum(s => s.Seconds):0.#} 秒";
    }

    private static string Latest(Reading[] rows)
    {
        var v = Readings.Runs(rows, r => r.Wear).Last();
        return $"{v.First.Side} · 从 {v.First.At:HH:mm:ss} 到最后采样约 {v.Seconds:0} 秒（选定窗口内）";
    }

    private static string PauseReplay(Reading[] rows)
    {
        var p = Readings.Pairs(rows).ToArray();
        return $"摘下任一只 {p.Count(x => x.A.Wear == 3 && x.B.Wear != 3)} 次\n摘下最后一只 {p.Count(x => x.A.Wear != 0 && x.B.Wear == 0)} 次\n未考虑播放器状态及防抖";
    }

    private static string ResumeReplay(Reading[] rows)
    {
        var v = Readings.CompleteRuns(rows, r => r.Wear == 0 ? 0 : 1).Where(s => s.First.Wear == 0).ToArray();
        return $"中途摘下 {v.Length} 次，约 {v.Count(s => s.Seconds <= 120)} 次可能在恢复窗口内";
    }

    private static string Debounce(Reading[] rows)
    {
        var n = Readings.CompleteRuns(rows, r => r.Wear).Count(s => s.Count == 1);
        return n >= 3 ? $"发现 {n} 次单点切换，建议试用 1.5 秒防误触。" : "暂未观察到频繁单点切换，亚秒变化无法评估。";
    }

    private static string SensorConflict(Reading[] rows) => $"矛盾读数 {rows.Count(r => r.Device.Left.IsCharging && r.Device.Left.IsInEar || r.Device.Right.IsCharging && r.Device.Right.IsInEar)} 点 · 解析器会优先处理充电状态";

    private static string LidToWear(Reading[] rows)
    {
        var open = Readings.Pairs(rows).LastOrDefault(p => !p.A.Device.Case.IsLidOpened && p.B.Device.Case.IsLidOpened && p.B.Wear == 0);
        if (open.B.Device == null)
            return "没有匹配的开盒事件";
        var wear = Readings.Following(rows, open.B).FirstOrDefault(r => r.Wear != 0);
        return wear.Device == null ? "开盒后的连续样本中未观察到佩戴" : $"最近一次开盒后约 {(wear.At - open.B.At).TotalSeconds:0} 秒开始佩戴";
    }

    private static string RemovalToDock(Reading[] rows)
    {
        var p = Readings.Pairs(rows).LastOrDefault(x => x.A.Wear != 0 && x.B.Wear == 0);
        if (p.B.Device == null)
            return "无完整摘下事件";
        var box = Readings.Following(rows, p.B).TakeWhile(r => r.Wear == 0).FirstOrDefault(r => r.Device.Case.IsBothPodsInCase);
        return box.Device == null ? "未收到双耳在盒标志" : $"摘下约 {(box.At - p.B.At).TotalSeconds:0} 秒后确认归盒";
    }

    private static string SignalBySide(Reading[] rows) => string.Join("\n",
        Readings.SignalBy(rows, r => r.Side).Select(g => $"{g.Key} · {g.Value.Min} 到 {g.Value.Max} dBm"));

    private static string MissingDuringWear(Reading[] rows) => $"左耳缺失 {rows.Count(r => r.Device.Left.IsInEar && r.L < 0)} 点 · 右耳缺失 {rows.Count(r => r.Device.Right.IsInEar && r.R < 0)} 点";

    private static string Summary(Reading[] rows)
    {
        var pairs = Readings.Pairs(rows).ToArray();
        double seconds = pairs.Where(p => p.A.Wear != 0).Sum(p => (p.B.At - p.A.At).TotalSeconds);
        double stereo = Readings.Runs(rows, r => r.Wear).Where(s => s.First.Wear == 3)
            .Select(s => s.Seconds).DefaultIfEmpty().Max();
        return $"佩戴 {seconds:0.#} 秒 · 切换 {pairs.Count(p => p.A.Wear != p.B.Wear)} 次\n" +
            $"最长双耳连续 {stereo:0.#} 秒 · 佩戴时长不代表播放时长";
    }

}
