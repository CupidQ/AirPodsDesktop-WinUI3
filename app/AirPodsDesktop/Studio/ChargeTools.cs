using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;

internal static partial class Catalog
{
    private static IEnumerable<Tool> ChargeTools()
    {
        const string group = "充电检查";
        yield return new(group, "充电过程图", "标出不同充电组合及最近阶段", () => Measure(rows => {var spans=Readings.Runs(rows,r=>r.Charge).ToArray();return $"共 {spans.Length} 段\n"+string.Join("\n",spans.TakeLast(6).Select(s=>$"{s.First.At:HH:mm:ss} · {s.First.ChargeLabel} · {s.Count} 点"));}));
        yield return new(group, "补电时长", "按双耳、单耳和不充电拆分有效时间", () => Measure(rows => Readings.Durations(rows,r=>r.ChargeLabel)));
        yield return new(group, "单侧未充排查", "比较双耳在盒且未满电时只有一侧充电的样本", () => Measure(rows => {var v=rows.Where(r=>r.Docked && r.Known && r.L<100 && r.R<100).ToArray();return v.Length==0?"没有符合条件的在盒读数":$"左侧未充 {v.Count(r=>r.Charge==2)} 点 · 右侧未充 {v.Count(r=>r.Charge==1)} 点。若持续存在请重新放置耳机。";}));
        yield return new(group, "充电中断", "找出未满电且仍在盒内时停止充电的时刻", () => Measure(rows => Readings.ChargeEvents(rows,(a,b)=>a.Charging && !b.Charging && b.Docked && b.Known && b.Weak<100)));
    }
}
