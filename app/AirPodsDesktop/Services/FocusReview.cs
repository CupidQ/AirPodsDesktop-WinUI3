using Entry = AirPodsDesktop.Services.ListeningTimer.Entry;

namespace AirPodsDesktop.Services;

internal readonly record struct FocusQuery(string Search, int Period, int Sort, bool Continuous)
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
