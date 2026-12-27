using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;

internal sealed record AnalysisMetric(string Name, string Hint, Func<Reading[], string> Evaluate);

internal static class AnalysisWindow
{
    public static Reading[] Recent(IEnumerable<Reading> source, int seconds)
    {
        if (seconds < 1) return [];
        return source is SampleBuffer history ? history.Recent(seconds) : SelectUnordered(source, seconds);
    }

    private static Reading[] SelectUnordered(IEnumerable<Reading> source, int seconds)
    {
        var last = source.LastOrDefault();
        if (last.Device == null) return [];
        return source.Where(r => r.Segment == last.Segment && r.Device.Model == last.Device.Model &&
            r.At <= last.At && (last.At - r.At).TotalSeconds < seconds).ToArray();
    }

    public static string Describe(Reading[] rows, bool live, Func<Reading[], string> metric)
    {
        if (rows.Length == 0) return "尚无采样。请确认已开始扫描，打开充电盒让耳机靠近电脑。";
        if (rows.Length == 1) return live ? "已收到首个采样，等待下一个读数。" :
            "这段历史只有一个采样点，无法判断变化。";
        var last = rows[^1];
        var label = live ? "当前记录" : "历史快照";
        long ticks = 0;
        int breaks = 0;
        for (int i = 1; i < rows.Length; i++)
        {
            if (Readings.Adjacent(rows[i - 1], rows[i]))
                ticks += rows[i].At.UtcTicks - rows[i - 1].At.UtcTicks;
            else breaks++;
        }
        double observed = ticks / (double)TimeSpan.TicksPerSecond;
        var coverage = $"有效观察 {observed:0.#} 秒" + (breaks == 0 ? "" : $" · 中断 {breaks} 次");
        return $"{label} · {last.Device.ModelName} · {rows[0].At:HH:mm:ss} – {last.At:HH:mm:ss} · {rows.Length} 点\n{coverage}\n" +
            metric(rows);
    }
}
