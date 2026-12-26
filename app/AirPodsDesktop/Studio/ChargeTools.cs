using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;

internal static partial class Catalog
{
    private static IEnumerable<Tool> ChargeTools()
    {
        const string group = "充电检查";
        yield return new(group, "充电过程图", "标出不同充电组合及最近阶段", () => Measure(rows => {var spans=Readings.Runs(rows,r=>r.Charge).ToArray();return $"共 {spans.Length} 段\n"+string.Join("\n",spans.TakeLast(6).Select(s=>$"{s.First.At:HH:mm:ss} · {s.First.ChargeLabel} · {s.Count} 点"));}));
    }
}
