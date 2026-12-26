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
    }
}
