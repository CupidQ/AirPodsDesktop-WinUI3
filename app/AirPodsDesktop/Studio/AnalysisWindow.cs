using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;

internal sealed record AnalysisMetric(string Name, string Hint, Func<Reading[], string> Evaluate);

// One instance per tool invocation or batch. UI dispatch can resume a batch
// after another sample or a clear. Only share data within a single revision.
internal sealed class AnalysisWindow(SessionHistory history, int seconds)
{
    private long _revision = -1;
    private Reading[] _rows = [];
    private (double Seconds, int Breaks) _coverage;

    public Reading[] Rows
    {
        get
        {
            if (!history.Recording) return [];
            if (_revision != history.Samples.Revision)
            {
                _rows = history.Samples.Recent(seconds);
                _coverage = Observe(_rows);
                _revision = history.Samples.Revision;
            }
            return _rows;
        }
    }

    public string Measure(AnalysisMetric metric)
    {
        if (!history.Recording) return "本次使用记录已停止。请在「本次使用」中手动开启。";
        var rows = Rows;
        return Describe(rows, history.HasLiveSample, metric.Evaluate, _coverage);
    }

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

    private static (double Seconds, int Breaks) Observe(Reading[] rows)
    {
        long ticks = 0;
        int breaks = 0;
        for (int i = 1; i < rows.Length; i++)
        {
            if (Readings.Adjacent(rows[i - 1], rows[i]))
                ticks += rows[i].At.UtcTicks - rows[i - 1].At.UtcTicks;
            else breaks++;
        }
        return (ticks / (double)TimeSpan.TicksPerSecond, breaks);
    }

    public static string Describe(Reading[] rows, bool live, Func<Reading[], string> metric) =>
        Describe(rows, live, metric, Observe(rows));

    private static string Describe(Reading[] rows, bool live, Func<Reading[], string> metric,
        (double Seconds, int Breaks) summary)
    {
        if (rows.Length == 0) return "尚无采样。请确认已开始扫描，打开充电盒让耳机靠近电脑。";
        if (rows.Length == 1) return live ? "已收到首个采样，等待下一个读数。" :
            "这段历史只有一个采样点，无法判断变化。";
        var last = rows[^1];
        var label = live ? "当前记录" : "历史快照";
        var (observed, breaks) = summary;
        var coverage = $"有效观察 {observed:0.#} 秒" + (breaks == 0 ? "" : $" · 中断 {breaks} 次");
        return $"{label} · {last.Device.ModelName} · {rows[0].At:HH:mm:ss} – {last.At:HH:mm:ss} · {rows.Length} 点\n{coverage}\n" +
            metric(rows);
    }
}
