using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;

internal static partial class Catalog
{
    private static IEnumerable<Tool> WearTools()
    {
        const string group = "佩戴节奏";
        yield return new(group, "佩戴状态图", "可视化左右与双耳切换时间线", () => Measure(rows => Readings.Timeline(Readings.Runs(rows, r=>r.Wear))));
    }
}
