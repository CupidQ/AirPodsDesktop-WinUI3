namespace AirPodsDesktop.Studio;

internal enum MetricKind
{
    Left, Right, Case, Gap, LowerBattery, Signal, WearCount, ChargeCount, WearSide, ChargeSide
}

internal record struct TrendBucket(DateTimeOffset At, int Segment, int Low, int High, double Mean, int Count,
    DateTimeOffset FirstAt, DateTimeOffset LowAt, DateTimeOffset HighAt)
{
    public static TrendBucket Single(Reading row, int segment, int value) =>
        new(row.At, segment, value, value, value, 1, row.At, row.At, row.At);

    // Mutate the array slot while building so a full bucket is copied only
    // when it is created, not for each reading in the same column.
    public void Add(DateTimeOffset at, int sample)
    {
        At = at;
        if (sample < Low) { Low = sample; LowAt = at; }
        if (sample > High) { High = sample; HighAt = at; }
        Count++;
        Mean += (sample - Mean) / Count;
    }
}

internal readonly record struct PlotRange(DateTimeOffset Start, DateTimeOffset End)
{
    public double Fraction(DateTimeOffset time) =>
        End <= Start ? .5 : Math.Clamp((time - Start) / (End - Start), 0, 1);

    public DateTimeOffset At(double fraction) =>
        End <= Start ? Start : Start + (End - Start) * Math.Clamp(fraction, 0, 1);

    public static int Nearest(Reading[] rows, DateTimeOffset time)
    {
        if (rows.Length == 0) return -1;
        int low = 0, high = rows.Length - 1;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (rows[middle].At < time) low = middle + 1;
            else high = middle;
        }
        return low > 0 && time - rows[low - 1].At <= rows[low].At - time ? low - 1 : low;
    }
}

internal static class TrendSeries
{
    public static int NextGap(Reading[] rows, MetricKind metric, int index)
    {
        for (int i = Math.Max(1, index + 1); i < rows.Length; i++)
        {
            if (!Readings.Adjacent(rows[i - 1], rows[i])) return i;
            if (Value(rows[i - 1], metric) != null && Value(rows[i], metric) == null) return i;
        }
        return -1;
    }

    public static int FindChange(Reading[] rows, int index, int direction)
    {
        if (direction is not (1 or -1)) return -1;
        for (int i = index + direction; i >= 0 && i < rows.Length; i += direction)
        {
            if (i == 0 || !Readings.Adjacent(rows[i - 1], rows[i])) continue;
            var a = rows[i - 1].Device;
            var b = rows[i].Device;
            if (a.Left != b.Left || a.Right != b.Right || a.Case != b.Case) return i;
        }
        return -1;
    }

    public static int Extreme(Reading[] rows, MetricKind metric, bool highest)
    {
        int best = -1;
        int? value = null;
        for (int i = 0; i < rows.Length; i++)
        {
            var candidate = Value(rows[i], metric);
            if (candidate == null) continue;
            if (value == null || (highest ? candidate > value : candidate < value))
            {
                value = candidate;
                best = i;
            }
        }
        return best;
    }

    public static bool Discrete(MetricKind metric) =>
        metric is MetricKind.WearCount or MetricKind.ChargeCount or MetricKind.WearSide or MetricKind.ChargeSide;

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

    public static TrendBucket[] Build(ReadOnlySpan<Reading> source, MetricKind metric, int seconds, int width)
    {
        if (source.IsEmpty) return [];
        long duration = Math.Clamp(seconds, 1, 7200) * TimeSpan.TicksPerSecond;
        long start = source[^1].At.UtcTicks - duration;
        // A wall-clock reset can create overlapping but unrelated ranges.
        int first = source.Length - 1;
        while (first > 0 && source[first - 1].At < source[first].At && source[first - 1].At.UtcTicks >= start) first--;
        int columns = Math.Clamp(width, 2, 360);
        bool discrete = Discrete(metric);
        int count = 0, segment = 0, lastColumn = -1;
        bool connected = false;
        var result = new TrendBucket[Math.Min(columns, source.Length - first)];
        for (int i = first; i < source.Length; i++)
        {
            ref readonly var row = ref source[i];
            if (Value(row, metric) is not int sample) { connected = false; continue; }
            if (!connected || !Readings.Adjacent(source[i - 1], row)) segment++;
            connected = true;
            int column = (int)((row.At.UtcTicks - start) / (double)duration * (columns - 1));
            if (count > 0 && lastColumn == column && result[count - 1].Segment == segment &&
                (!discrete || result[count - 1].High == sample))
            {
                result[count - 1].Add(row.At, sample);
                continue;
            }
            // Preserve gaps and one-sample state transitions, even when
            // multiple runs share a single pixel.
            if (count == result.Length) Array.Resize(ref result, Math.Min(count * 2, source.Length - first));
            result[count++] = TrendBucket.Single(row, segment, sample);
            lastColumn = column;
        }
        if (count == 0) return [];
        if (count != result.Length) Array.Resize(ref result, count);
        return result;
    }
}
