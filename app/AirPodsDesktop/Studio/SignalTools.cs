using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;

internal static partial class Catalog
{
    private static IEnumerable<Tool> SignalTools()
    {
        const string group = "信号分析";
        yield return new(group, "稳定性", "标准差越小，收到的信号越稳定", () => Measure(rows =>
        {
            var mean = rows.Average(r => r.Signal);
            var sigma = Math.Sqrt(rows.Average(r => Math.Pow(r.Signal - mean, 2)));
            return $"平均 {mean:0.0} dBm  ·  标准差 {sigma:0.0} dB";
        }));
        yield return new(group, "抗干扰基线", "用中位数和四分位区间排除偶发尖峰", () => Measure(rows => {
            var v = rows.Select(r => r.Signal).Order().ToArray();
            return $"中位 {v[v.Length/2]} dBm · 中间一半位于 {v[v.Length/4]} 至 {v[3*v.Length/4]} dBm";
        }));
        yield return new(group, "弱信号占比", "低于 −75 dBm 的采样占比和连续长度", () => Measure(rows => $"弱信号 {rows.Count(r => r.Signal < -75) / (double)rows.Length:P1} · 最长连续 {Readings.Longest(rows, r => r.Signal < -75)} 点"));
    }
}
