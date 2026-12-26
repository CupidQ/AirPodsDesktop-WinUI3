using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;

internal static partial class Catalog
{
    private static IEnumerable<Tool> PowerTools()
    {
        const string group = "续航分析";
        yield return new(group, "双耳续航曲线", "按较低电量画图并标注三路初末读数", () => Measure(rows => Readings.Channels(rows, v => $"{v[0]}% → {v[^1]}%  ({v[^1]-v[0]:+0;-0;0} 个百分点)")));
        yield return new(group, "电量区间", "识别使用期间各部件上下限", () => Measure(rows => Readings.Channels(rows, v => $"最低 {v.Min()}%   最高 {v.Max()}%   振幅 {v.Max()-v.Min()} 个百分点")));
    }
}
