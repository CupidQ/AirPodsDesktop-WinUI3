using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;
internal static class SignalTools
{
    public const string Group = "信号分析";
    public static IEnumerable<AnalysisMetric> Create(Func<int> limit)
    {
        yield return new("稳定性", "标准差越小，收到的信号越稳定", Spread);
        yield return new("抗干扰基线", "用中位数和四分位区间排除偶发尖峰", Baseline);
        yield return new("弱信号占比", "低于 −75 dBm 的采样占比和连续长度", WeakShare);
        yield return new("信号突降定位", "定位相邻有效采样间的最大衰减", SharpestDrop);
        yield return new("强弱分布", "按信号区间生成分布直方图", Histogram);
        yield return new("过滤余量", "分析信号与当前 RSSI 门槛的距离", rows => FilterMargin(rows, limit()));
        yield return new("模拟近距过滤", "估算 −55 dBm 策略会排除多少已记录样本", ProximityFilter);
        yield return new("推荐过滤门槛", "按已收样本的低十分位预留 5 dB", RecommendedLimit);
        yield return new("移动趋势", "比较前后两半采样均值，判断信号增强或减弱", Drift);
        yield return new("平稳时段", "找出连续波动不超过 3 dB 的最长区间", StablePeriod);
        yield return new("异常跳变", "列出幅度至少 10 dB 的最近五次变化", Jumps);
        yield return new("采样缺口", "找出系统休眠或计时器阻塞产生的间隙", Gaps);
        yield return new("佩戴对信号的影响", "分别比较佩戴和未佩戴时的样本", ByWear);
        yield return new("开盖信号对照", "查看开盖与合盖条件下信号的差别", ByLid);
        yield return new("实测恢复速度", "统计从低于 −75 到回升至 −65 dBm 的采样跨度", Recovery);
        yield return new("分钟摘要", "最近五个分钟桶内的均值和样本量", Minutes);
        yield return new("平滑信号", "按指数移动平均降低瞬时跳动影响", Smoothed);
        yield return new("波动根因建议", "结合样本量、信号低谷与突变模式给出下一步", Guidance);
    }

    private static string Spread(Reading[] rows)
    {
        var mean = rows.Average(r => r.Signal);
        var sigma = Math.Sqrt(rows.Average(r => Math.Pow(r.Signal - mean, 2)));
        return $"平均 {mean:0.0} dBm  ·  标准差 {sigma:0.0} dB";
    }

    private static string Baseline(Reading[] rows)
    {
        var sorted = rows.Select(r => r.Signal).Order().ToArray();
        return $"中位 {Quantile(sorted, .5):0.#} dBm · 中间一半位于 " +
            $"{Quantile(sorted, .25):0.#} 至 {Quantile(sorted, .75):0.#} dBm";
    }

    private static string WeakShare(Reading[] rows) => $"弱信号 {rows.Count(r => r.Signal < -75) / (double)rows.Length:P1} · 最长连续 {Readings.Longest(rows, r => r.Signal < -75)} 点";

    private static string SharpestDrop(Reading[] rows)
    {
        var pair = Readings.Pairs(rows).Where(p => p.A.Signal > p.B.Signal).OrderByDescending(p => p.A.Signal - p.B.Signal).FirstOrDefault();
        return pair.B.Device == null ? "没有突降" : $"{pair.B.At:HH:mm:ss}  下降 {pair.A.Signal - pair.B.Signal} dB，至 {pair.B.Signal} dBm";
    }

    private static string Histogram(Reading[] rows) => string.Join("\n", rows.GroupBy(r => (int)Math.Floor(r.Signal / 10d) * 10).OrderByDescending(g => g.Key).Select(g => $"{g.Key}…{g.Key + 9}  {new string ('▰', Math.Max(1, 16 * g.Count() / rows.Length))}  {g.Count()} 点"));

    private static string FilterMargin(Reading[] rows, int limit)
    {
        var margin = rows.Min(r => r.Signal) - limit;
        return $"当前阈值 {limit} dBm · 最小余量 {margin} dB\n{rows.Count(r => r.Signal <= limit + 5)} 点贴近或低于阈值。已过滤的广播不在记录内。";
    }

    private static string ProximityFilter(Reading[] rows) => $"回放现有样本，将保留 {rows.Count(r => r.Signal >= -55)} 点，排除 {rows.Count(r => r.Signal < -55)} 点。当前设置不变。";

    private static string RecommendedLimit(Reading[] rows)
    {
        var data = Readings.LatestRun(rows).Select(r => r.Signal).Order().ToArray();
        if (data.Length < 30) return "最新连续区间需要至少 30 个采样点。";
        int threshold = Math.Clamp((int)Math.Floor(Quantile(data, .10)) - 5, -100, 0);
        int kept = data.Count(v => v >= threshold);
        return $"建议试用 {threshold} dBm · 将保留 {kept}/{data.Length} 个已接收样本。" +
            "已过滤的广播无法回放，附近有其他设备时请谨慎放宽。";
    }

    private static string Drift(Reading[] rows)
    {
        var recent = Readings.LatestRun(rows).ToArray();
        if (recent.Length < 6) return "最新连续区间不足 6 点，暂不判断移动趋势。";
        var half = recent.Length / 2;
        var change = recent.TakeLast(half).Average(r => r.Signal) - recent.Take(half).Average(r => r.Signal);
        return $"最近连续 {recent.Length} 点，后半段相对前半段 {change:+0.0;-0.0;0} dB · 信号变化不代表实际距离";
    }

    private static string StablePeriod(Reading[] rows)
    {
        int best = 1, run = 1;
        var start = rows[0].At;
        for (int i = 1; i < rows.Length; i++)
        {
            run = Math.Abs(rows[i].Signal - rows[i - 1].Signal) <= 3 && Readings.Adjacent(rows[i - 1], rows[i]) ? run + 1 : 1;
            if (run > best)
            {
                best = run;
                start = rows[i - run + 1].At;
            }
        }

        return $"从 {start:HH:mm:ss} 起连续 {best} 个点，相邻波动不超过 3 dB";
    }

    private static string Jumps(Reading[] rows)
    {
        var jumps = Readings.Pairs(rows).Where(p => Math.Abs(p.B.Signal - p.A.Signal) >= 10).ToArray();
        return $"突变 {jumps.Length} 次\n" + string.Join("\n", jumps.TakeLast(5).Select(p => $"{p.B.At:HH:mm:ss}   {p.A.Signal} → {p.B.Signal} dBm"));
    }

    private static string Gaps(Reading[] rows)
    {
        var gaps = rows.Zip(rows.Skip(1), (a, b) => (b.At - a.At).TotalSeconds).Where(t => t > 3).ToArray();
        return $"间隔超过 3 秒 {gaps.Length} 次 · 最大 {gaps.DefaultIfEmpty().Max():0.0} 秒。不是蓝牙丢包率。";
    }

    private static string ByWear(Reading[] rows) => string.Join("\n", rows.GroupBy(r => r.Device.IsAnyInEar).Select(g => $"{(g.Key ? "佩戴" : "未佩戴")}   {g.Average(r => r.Signal):0.0} dBm · {g.Count()} 点"));

    private static string ByLid(Reading[] rows)
    {
        return string.Join("\n", rows.GroupBy(r => r.Device.Case.IsLidOpened).Select(group =>
        {
            var data = group.Select(r => r.Signal).Order().ToArray();
            return $"{(group.Key ? "开盖" : "合盖")} · {data.Length} 点 · " +
                $"{data[0]} 至 {data[^1]} dBm · 中位 {Quantile(data, .5):0.#} dBm";
        }));
    }

    private static string Recovery(Reading[] rows)
    {
        DateTimeOffset? since = null;
        var times = new List<double>();
        Reading? previous = null;
        foreach (var row in rows)
        {
            if (previous is { } last && !Readings.Adjacent(last, row))
                since = null;
            previous = row;
            if (row.Signal < -75)
                since ??= row.At;
            if (row.Signal >= -65 && since is { } low)
            {
                times.Add((row.At - low).TotalSeconds);
                since = null;
            }
        }

        return $"完整恢复 {times.Count} 次 · " + (times.Count == 0 ? "暂无用时" : $"平均 {times.Average():0.0} 秒");
    }

    private static string Minutes(Reading[] rows) => string.Join("\n", rows.GroupBy(r => r.At.ToUnixTimeSeconds() / 60).TakeLast(5).Select(g => $"{g.First().At:HH:mm}   {g.Average(r => r.Signal):0.0} dBm · {g.Count()} 点"));

    private static string Smoothed(Reading[] rows)
    {
        var ema = Readings.LatestRun(rows).Select(r => (double)r.Signal).Aggregate((value, signal) => value * 0.8 + signal * 0.2);
        return $"平滑值 {ema:0.0} dBm · 最新 {rows[^1].Signal} dBm";
    }

    private static string Guidance(Reading[] rows)
    {
        var valid = Readings.Pairs(rows).ToArray();
        if (valid.Length < 19) return "连续样本对不足，暂不判断信号稳定性。";
        var weak = rows.Count(r => r.Signal < -75);
        if (weak > rows.Length / 3)
            return $"弱信号 {weak}/{rows.Length} 点，请靠近电脑再复测。";
        int jumps = valid.Count(p => Math.Abs(p.B.Signal - p.A.Signal) >= 10);
        if (jumps >= 4 && jumps >= valid.Length * .05)
            return $"突变 {jumps}/{valid.Length} 对，请移开其他耳机并比较锁定地址前后的读数。";
        return $"突变 {jumps}/{valid.Length} 对，未见频繁跳变。可继续检查配对和播放器设置。";
    }


    internal static double Quantile(int[] sorted, double proportion)
    {
        if (sorted.Length == 0) throw new ArgumentException("Need at least one sample.", nameof(sorted));
        double position = Math.Clamp(proportion, 0, 1) * (sorted.Length - 1);
        int below = (int)position;
        return sorted[below] + (sorted[(int)Math.Ceiling(position)] - sorted[below]) * (position - below);
    }
}
