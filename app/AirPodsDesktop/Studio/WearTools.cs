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
        Readings.Run best = default;
        foreach (var run in Readings.Runs(rows, r => r.Wear == 0 ? 0 : 1))
            if (run.First.Wear != 0 && (best.Count == 0 || run.Seconds > best.Seconds)) best = run;
        return best.Count == 0 ? "没有佩戴记录" : $"{best.First.At:HH:mm:ss} 开始，连续约 {best.Seconds:0} 秒";
    }

    private static string BriefRemovals(Reading[] rows) => Readings.Timeline(Readings.CompleteRuns(rows, r => r.Wear).Where(s => s.Count <= 3));

    private static string StereoInterruptions(Reading[] rows) => $"共 {Readings.Pairs(rows).Count(p => p.A.Wear == 3 && p.B.Wear != 3)} 次离开双耳状态";

    private static string FirstRemoved(Reading[] rows)
    {
        int left = 0, right = 0, both = 0;
        foreach (var (a, b) in Readings.Pairs(rows))
        {
            if (a.Wear != 3) continue;
            switch (b.Wear)
            {
                case 2: left++; break;
                case 1: right++; break;
                case 0: both++; break;
            }
        }
        return $"先摘左耳 {left} 次 · 先摘右耳 {right} 次 · 同时摘下 {both} 次";
    }

    private static string SoloShare(Reading[] rows)
    {
        double left = 0, right = 0;
        foreach (var (a, b) in Readings.Pairs(rows))
        {
            if (a.Wear == 1) left += (b.At - a.At).TotalSeconds;
            if (a.Wear == 2) right += (b.At - a.At).TotalSeconds;
        }
        if (left + right == 0) return "暂无可确认的单耳使用时长";
        return $"左耳 {left:0.#} 秒（{left / (left + right):P0}） · 右耳 {right:0.#} 秒（{right / (left + right):P0}）";
    }

    private static string Swap(Reading[] rows)
    {
        var (count, swaps) = Readings.RecentChanges(rows, 4, (a, b) => a.Wear is 1 or 2 && b.Wear == 3 - a.Wear);
        return $"直接切换 {count} 次\n" + string.Join("\n", swaps.Select(p => $"{p.B.At:HH:mm:ss} {p.A.Side} → {p.B.Side}"));
    }

    private static string StereoDelay(Reading[] rows)
    {
        int count = 0;
        double seconds = 0;
        Readings.Run previous = default;
        foreach (var run in Readings.Runs(rows, r => r.Wear))
        {
            if (previous.Count > 0 && previous.First.Wear is 1 or 2 && run.First.Wear == 3 &&
                Readings.Adjacent(previous.Last, run.First))
            {
                count++;
                seconds += (run.First.At - previous.First.At).TotalSeconds;
            }
            previous = run;
        }
        return count == 0 ? "未观察到单耳转双耳" : $"{count} 次转换，平均 {seconds / count:0.0} 秒";
    }

    private static IEnumerable<Readings.Run> Pauses(Reading[] rows) =>
        Readings.CompleteRuns(rows, r => r.Wear == 0 ? 0 : 1).Where(run => run.First.Wear == 0);

    private static string Breaks(Reading[] rows)
    {
        int count = 0, brief = 0;
        double seconds = 0;
        foreach (var pause in Pauses(rows))
        {
            count++;
            seconds += pause.Seconds;
            if (pause.Seconds < 60) brief++;
        }
        if (count == 0) return "暂未观察到完整休息区间";
        return $"完整休息 {count} 次 · 短于 1 分钟 {brief} 段 · " +
            $"达到 1 分钟 {count - brief} 段 · 共 {seconds:0.#} 秒";
    }

    private static string Latest(Reading[] rows)
    {
        int first = rows.Length - 1;
        while (first > 0 && rows[first - 1].Wear == rows[^1].Wear &&
            Readings.Adjacent(rows[first - 1], rows[first])) first--;
        var start = rows[first];
        return $"{start.Side} · 从 {start.At:HH:mm:ss} 到最后采样约 {(rows[^1].At - start.At).TotalSeconds:0} 秒（选定窗口内）";
    }

    private static string PauseReplay(Reading[] rows)
    {
        int either = 0, last = 0;
        foreach (var (a, b) in Readings.Pairs(rows))
        {
            if (a.Wear == 3 && b.Wear != 3) either++;
            if (a.Wear != 0 && b.Wear == 0) last++;
        }
        return $"摘下任一只 {either} 次\n摘下最后一只 {last} 次\n未考虑播放器状态及防抖";
    }

    private static string ResumeReplay(Reading[] rows)
    {
        int count = 0, eligible = 0;
        foreach (var pause in Pauses(rows))
        {
            count++;
            if (pause.Seconds <= 120) eligible++;
        }
        return $"中途摘下 {count} 次，约 {eligible} 次可能在恢复窗口内";
    }

    private static string Debounce(Reading[] rows)
    {
        var n = Readings.CompleteRuns(rows, r => r.Wear).Count(s => s.Count == 1);
        return n >= 3 ? $"发现 {n} 次单点切换，建议试用 1.5 秒防误触。" : "暂未观察到频繁单点切换，亚秒变化无法评估。";
    }

    private static string SensorConflict(Reading[] rows) => $"矛盾读数 {rows.Count(r => r.Device.Left.IsCharging && r.Device.Left.IsInEar || r.Device.Right.IsCharging && r.Device.Right.IsInEar)} 点 · 解析器会优先处理充电状态";

    private static string LidToWear(Reading[] rows)
    {
        var opened = Readings.LatestEvent(rows, (a, b) =>
            !a.Device.Case.IsLidOpened && b.Device.Case.IsLidOpened && b.Wear == 0);
        if (opened.IsEmpty) return "没有匹配的开盒事件";
        foreach (var row in opened)
            if (row.Wear != 0) return $"最近一次开盒后约 {(row.At - opened[0].At).TotalSeconds:0} 秒开始佩戴";
        return "开盒后的连续样本中未观察到佩戴";
    }

    private static string RemovalToDock(Reading[] rows)
    {
        var removed = Readings.LatestEvent(rows, (a, b) => a.Wear != 0 && b.Wear == 0);
        if (removed.IsEmpty) return "无完整摘下事件";
        foreach (var row in removed)
        {
            if (row.Wear != 0) break;
            if (row.Docked) return $"摘下约 {(row.At - removed[0].At).TotalSeconds:0} 秒后确认归盒";
        }
        return "未收到双耳在盒标志";
    }

    private static string SignalBySide(Reading[] rows) => string.Join("\n",
        Readings.SignalBy(rows, r => r.Side).Select(g => $"{g.Key} · {g.Value.Min} 到 {g.Value.Max} dBm"));

    private static string MissingDuringWear(Reading[] rows) => $"左耳缺失 {rows.Count(r => r.Device.Left.IsInEar && r.L < 0)} 点 · 右耳缺失 {rows.Count(r => r.Device.Right.IsInEar && r.R < 0)} 点";

    private static string Summary(Reading[] rows)
    {
        int changes = 0;
        double seconds = 0;
        foreach (var (a, b) in Readings.Pairs(rows))
        {
            if (a.Wear != 0) seconds += (b.At - a.At).TotalSeconds;
            if (a.Wear != b.Wear) changes++;
        }
        double stereo = Readings.Runs(rows, r => r.Wear).Where(s => s.First.Wear == 3)
            .Select(s => s.Seconds).DefaultIfEmpty().Max();
        return $"佩戴 {seconds:0.#} 秒 · 切换 {changes} 次\n" +
            $"最长双耳连续 {stereo:0.#} 秒 · 佩戴时长不代表播放时长";
    }

}
