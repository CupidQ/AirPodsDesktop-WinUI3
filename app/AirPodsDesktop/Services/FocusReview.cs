using Entry = AirPodsDesktop.Services.ListeningTimer.Entry;

namespace AirPodsDesktop.Services;

internal sealed record FocusQuery(string Search, int Period, int Sort, bool Continuous)
{
    public Entry[] Apply(IReadOnlyList<Entry> log, DateTimeOffset now)
    {
        var words = Search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var start = now.AddHours(-1);
        var midnight = now.LocalDateTime.Date;
        var rows = log.Reverse().Where(row =>
            (!Continuous || row.Interruptions == 0) &&
            words.All(word => row.Subject.Contains(word, StringComparison.OrdinalIgnoreCase)) &&
            (Period switch
            {
                1 => row.End.LocalDateTime.Date == midnight,
                2 => row.End >= start && row.End <= now,
                _ => true
            }));
        return (Sort switch
        {
            1 => rows.OrderByDescending(row => row.Milliseconds),
            2 => rows.OrderBy(row => row.Subject, StringComparer.CurrentCultureIgnoreCase),
            _ => rows
        }).ToArray();
    }
}

internal static class FocusReview
{
    public static string Elapsed(long ms) => ms < 60_000 ? $"{Math.Ceiling(ms / 1000d)} 秒" :
        ms % 60_000 == 0 ? $"{ms / 60_000} 分钟" : $"{ms / 60_000} 分 {ms / 1000 % 60} 秒";

    public static string Line(Entry row, bool anonymous)
    {
        string subject = anonymous || row.Subject.Length == 0 ? "" : $"  ·  {row.Subject}";
        return $"{row.End.ToLocalTime():MM-dd HH:mm}  ·  {Elapsed(row.Milliseconds)}  ·  手动暂停 {row.Interruptions} 次{subject}";
    }

    public static string Summary(IReadOnlyList<Entry> rows)
    {
        if (rows.Count == 0) return "没有符合条件的专注记录";
        long total = rows.Sum(row => row.Milliseconds);
        long average = (long)Math.Round(total / (1000d * rows.Count)) * 1000;
        return $"{rows.Count} 轮  ·  共 {Elapsed(total)}  ·  平均 {Elapsed(average)}";
    }

    public static string Export(IReadOnlyList<Entry> rows, bool anonymous)
    {
        if (rows.Count == 0) return "";
        return Summary(rows) + Environment.NewLine +
            string.Join(Environment.NewLine, rows.Select(row => Line(row, anonymous)));
    }

    public readonly record struct TaskTotal(string Subject, long Milliseconds, int Count);

    public static TaskTotal[] Tasks(IEnumerable<Entry> rows) => rows
        .GroupBy(r => r.Subject.Trim(), StringComparer.OrdinalIgnoreCase)
        .Select(g => new TaskTotal(g.Key, g.Sum(r => r.Milliseconds), g.Count()))
        .OrderByDescending(t => t.Milliseconds)
        .ThenBy(t => t.Subject, StringComparer.CurrentCultureIgnoreCase)
        .ToArray();
}
