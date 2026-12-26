namespace AirPodsDesktop.Studio;

internal enum MetricKind
{
    Left, Right, Case, Gap, LowerBattery, Signal, WearCount, ChargeCount, WearSide, ChargeSide
}

internal readonly record struct TrendBucket(DateTimeOffset At, int Segment, int Low, int High, double Mean, int Count);

internal static class TrendSeries
{
    public static int? Value(Reading row, MetricKind metric) => metric switch
    {
        MetricKind.Left => row.L >= 0 ? row.L : null,
        MetricKind.Right => row.R >= 0 ? row.R : null,
        MetricKind.Case => row.C >= 0 ? row.C : null,
        MetricKind.Gap => row.Known ? row.Gap : null,
        MetricKind.LowerBattery => row.Known ? row.Weak : null,
        MetricKind.Signal => row.Signal,
        MetricKind.WearCount => row.Wear == 3 ? 2 : row.Wear == 0 ? 0 : 1,
        MetricKind.ChargeCount => row.Charge == 3 ? 2 : row.Charge == 0 ? 0 : 1,
        MetricKind.WearSide => row.Wear,
        MetricKind.ChargeSide => row.Charge,
        _ => null
    };

    public static TrendBucket[] Build(IReadOnlyList<Reading> source, MetricKind metric, int seconds, int width)
    {
        if (source.Count == 0) return [];
        var end = source[^1].At;
        var start = end.AddSeconds(-Math.Clamp(seconds, 1, 7200));
        // A wall-clock reset can create overlapping but unrelated ranges.
        int first = source.Count - 1;
        while (first > 0 && source[first - 1].At < source[first].At && source[first - 1].At >= start) first--;
        var capacity = Math.Clamp(width, 2, 360);
        var result = new List<TrendBucket>();
        var previous = default(Reading?);
        var segment = 0;
        var lastColumn = -1;
        for (var i = first; i < source.Count; i++)
        {
            var row = source[i];
            var value = Value(row, metric);
            if (!value.HasValue) { previous = null; continue; }
            if (previous == null || !Readings.Adjacent(previous.Value, row)) segment++;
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
