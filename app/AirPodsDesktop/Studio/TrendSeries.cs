namespace AirPodsDesktop.Studio;

internal readonly record struct TrendBucket(DateTimeOffset At, int Segment, int Low, int High, double Mean, int Count);

internal static class TrendSeries
{
    public static TrendBucket[] Build(IReadOnlyList<Reading> source, int metric, int seconds, int width)
    {
        if (source.Count == 0) return [];
        var end = source[^1].At;
        var start = end.AddSeconds(-Math.Max(1, seconds));
        var capacity = Math.Clamp(width, 2, 360);
        var result = new List<TrendBucket>();
        var previous = default(Reading?);
        var segment = 0;
        var lastColumn = -1;
        foreach (var row in source)
        {
            if (row.At < start || row.At > end) continue;
            int? value = metric switch
            {
                1 => row.R >= 0 ? row.R : null,
                2 => row.C >= 0 ? row.C : null,
                3 => row.Known ? row.Gap : null,
                4 => row.Known ? row.Weak : null,
                5 => row.Signal,
                6 => row.Wear == 3 ? 2 : row.Wear == 0 ? 0 : 1,
                7 => row.Charge == 3 ? 2 : row.Charge == 0 ? 0 : 1,
                _ => row.L >= 0 ? row.L : null
            };
            if (!value.HasValue) { previous = null; continue; }
            if (previous == null || previous.Value.Segment != row.Segment ||
                (row.At - previous.Value.At).TotalSeconds is <= 0 or > 3) segment++;
            var column = (int)((row.At - start) / (end - start) * (capacity - 1));
            previous = row;
            int sample = value.Value;
            if (result.Count != 0 && lastColumn == column && result[^1].Segment == segment)
            {
                var old = result[^1];
                result[^1] = new(row.At, segment, Math.Min(old.Low, sample), Math.Max(old.High, sample),
                    (old.Mean * old.Count + sample) / (old.Count + 1), old.Count + 1);
            }
            else result.Add(new(row.At, segment, sample, sample, sample, 1));
            lastColumn = column;
        }
        return result.ToArray();
    }
}
