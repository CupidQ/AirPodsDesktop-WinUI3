using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;

internal static class AnalysisWindow
{
    public static Reading[] Recent(IEnumerable<Reading> source, int seconds)
    {
        var last = source.LastOrDefault();
        if (last.Device == null || seconds < 1) return [];
        return source.Where(r => r.Segment == last.Segment && r.Device.Model == last.Device.Model &&
            r.At <= last.At && (last.At - r.At).TotalSeconds < seconds).ToArray();
    }

    public static string Describe(Reading[] rows, bool live, Func<Reading[], string> metric)
    {
        if (rows.Length < 2) return "打开充电盒并等待至少两个采样点。";
        var last = rows[^1];
        var label = live ? "当前记录" : "历史快照";
        return $"{label} · {last.Device.ModelName} · {rows[0].At:HH:mm:ss} – {last.At:HH:mm:ss} · {rows.Length} 点\n" +
            metric(rows);
    }
}
