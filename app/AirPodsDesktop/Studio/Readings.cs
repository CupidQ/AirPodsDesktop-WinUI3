using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;

internal readonly record struct Reading(DateTimeOffset At, DeviceInfo Device, int Segment)
{
    public int Signal => Device.Rssi;
    public int Wear => (Device.Left.IsInEar ? 1 : 0) + (Device.Right.IsInEar ? 2 : 0);
    public string Side => Wear switch { 1 => "左耳", 2 => "右耳", 3 => "双耳", _ => "未佩戴" };
    public int L => Device.Left.Percent;
    public int R => Device.Right.Percent;
    public int C => Device.Case.Percent;
    public bool Known => L >= 0 && R >= 0;
    public int Gap => Math.Abs(L - R);
    public int Weak => Math.Min(L, R);
    public bool Charging => Device.Left.IsCharging || Device.Right.IsCharging;
    public int Charge => (Device.Left.IsCharging ? 1 : 0) | (Device.Right.IsCharging ? 2 : 0);
    public bool Power => Device.Case.IsCharging;
    public bool Docked => Device.Case.IsBothPodsInCase;
    public string ChargeLabel => Charge switch { 1 => "只充左耳", 2 => "只充右耳", 3 => "双耳充电", _ => "未报告耳机充电" };
}

internal static class Readings
{
    public static bool Continuous(DateTimeOffset before, DateTimeOffset after) =>
        after.UtcTicks - before.UtcTicks is > 0 and <= 3 * TimeSpan.TicksPerSecond;

    public static bool Adjacent(Reading a, Reading b) =>
        a.Segment == b.Segment && a.Device.Model == b.Device.Model && Continuous(a.At, b.At);

    public static IEnumerable<(Reading A, Reading B)> Pairs(Reading[] rows)
    {
        for (int i = 1; i < rows.Length; i++)
            if (Adjacent(rows[i - 1], rows[i])) yield return (rows[i - 1], rows[i]);
    }

    // Some reports display only the most recent changes. Count every
    // transition but retain only the few indices needed to render the tail.
    public static (int Count, IEnumerable<(Reading A, Reading B)> Latest) RecentChanges(
        Reading[] rows, int limit, Func<Reading, Reading, bool> match)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        var latest = new Queue<int>(limit);
        int count = 0;
        for (int i = 1; i < rows.Length; i++)
        {
            if (!Adjacent(rows[i - 1], rows[i]) || !match(rows[i - 1], rows[i])) continue;
            if (latest.Count == limit) latest.Dequeue();
            latest.Enqueue(i);
            count++;
        }
        return (count, latest.Select(i => (rows[i - 1], rows[i])));
    }

    public static IEnumerable<KeyValuePair<int, int>> Histogram(Reading[] rows, Func<Reading, int?> bin)
    {
        var counts = new Dictionary<int, int>();
        foreach (var row in rows)
            if (bin(row) is { } key) counts[key] = counts.GetValueOrDefault(key) + 1;
        return counts.OrderByDescending(entry => entry.Key);
    }

    internal sealed class SignalStats(DateTimeOffset first)
    {
        private long _sum;
        public DateTimeOffset First { get; } = first;
        public int Min { get; private set; } = int.MaxValue;
        public int Max { get; private set; } = int.MinValue;
        public int Count { get; private set; }
        public double Average => _sum / (double)Count;

        public void Add(int signal)
        {
            Count++;
            _sum += signal;
            Min = Math.Min(Min, signal);
            Max = Math.Max(Max, signal);
        }
    }

    // Summaries keep first-seen order and the time zone of each group's
    // first sample. No group needs to hold the original sequence of devices.
    public static Dictionary<TKey, SignalStats> SignalBy<TKey>(Reading[] rows, Func<Reading, TKey> key)
        where TKey : notnull
    {
        var groups = new Dictionary<TKey, SignalStats>();
        foreach (var row in rows)
        {
            var k = key(row);
            if (!groups.TryGetValue(k, out var stats)) groups.Add(k, stats = new(row.At));
            stats.Add(row.Signal);
        }
        return groups;
    }

    public static int Longest(Reading[] rows, Func<Reading, bool> include)
    {
        int longest = 0, count = 0;
        for (var i = 0; i < rows.Length; i++)
        {
            if (i > 0 && !Adjacent(rows[i - 1], rows[i])) count = 0;
            count = include(rows[i]) ? count + 1 : 0;
            longest = Math.Max(longest, count);
        }
        return longest;
    }

    internal readonly record struct Channel(int First, int Last, int Min, int Max, int Count);

    public static string Channels(Reading[] rows, Func<Channel, string> render)
    {
        string Summarize(Func<Reading, int> get)
        {
            int count = 0, first = 0, last = 0, min = int.MaxValue, max = int.MinValue;
            foreach (var row in rows)
            {
                int value = get(row);
                if (value < 0) continue;
                if (count++ == 0) first = value;
                last = value;
                min = Math.Min(min, value);
                max = Math.Max(max, value);
            }
            return count == 0 ? "未报告" : render(new(first, last, min, max, count));
        }
        return $"左耳 {Summarize(r => r.L)}\n右耳 {Summarize(r => r.R)}\n充电盒 {Summarize(r => r.C)}";
    }

    // A run is a range within the immutable analysis snapshot. Keep indices
    // rather than allocating a new object for every side or charger change.
    internal readonly struct Run(Reading[] rows, int start, int count, DateTimeOffset until)
    {
        public int Count { get; } = count;
        public Reading First => rows[start];
        public Reading Last => rows[start + Count - 1];
        // Include time to an observed transition, never a gap or unseen time.
        public double Seconds => (until - First.At).TotalSeconds;
    }

    public static IEnumerable<Run> Runs(Reading[] rows, Func<Reading, int> key)
    {
        if (rows.Length == 0) yield break;
        int first = 0, current = key(rows[0]);
        for (int i = 1; i < rows.Length; i++)
        {
            int next = key(rows[i]);
            bool continuous = Adjacent(rows[i - 1], rows[i]);
            if (next == current && continuous) continue;
            var last = rows[i - 1];
            yield return new(rows, first, i - first, continuous ? rows[i].At : last.At);
            first = i;
            current = next;
        }
        yield return new(rows, first, rows.Length - first, rows[^1].At);
    }

    public static string Durations(Reading[] rows, Func<Reading, string> key)
    {
        var totals = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (a, b) in Pairs(rows))
        {
            var category = key(a);
            totals[category] = totals.GetValueOrDefault(category) + (b.At - a.At).TotalSeconds;
        }
        return totals.Count == 0 ? "缺少连续采样" : string.Join("\n",
            totals.Select(kv => $"{kv.Key} · {kv.Value:0.#} 秒"));
    }

    public static string Timeline(IEnumerable<Run> spans)
    {
        var list = spans.TakeLast(8).Select(s => $"{s.First.At:HH:mm:ss}  {s.First.Side}  ·  {s.Count} 点").ToArray();
        return list.Length > 0 ? string.Join("\n", list) : "没有匹配时段";
    }

    public static string ChargeEvents(Reading[] data, Func<Reading, Reading,bool> condition)
    {
        var (count, latest) = RecentChanges(data, 6, condition);
        return count == 0 ? "没有匹配的变化" : $"共 {count} 次，最近记录\n" + string.Join("\n",
            latest.Select(p => $"{p.B.At:HH:mm:ss}  {p.B.ChargeLabel}  ·  盒 {p.B.Device.Case.Display}"));
    }

    public static ReadOnlySpan<Reading> Latest(ReadOnlySpan<Reading> rows)
    {
        if (rows.IsEmpty) return [];
        int start = rows.Length - 1;
        while (start > 0 && Adjacent(rows[start - 1], rows[start])) start--;
        return rows[start..];
    }

    // Runs at the boundaries of a trace are incomplete. Check both neighbors before
    // inferring a brief removal, a switch, or a possible resume opportunity.
    public static IEnumerable<Run> CompleteRuns(Reading[] rows, Func<Reading, int> key)
    {
        Run current = default;
        bool startObserved = false;
        foreach (var next in Runs(rows, key))
        {
            bool endObserved = current.Count > 0 && Adjacent(current.Last, next.First);
            if (startObserved && endObserved) yield return current;
            startObserved = endObserved;
            current = next;
        }
    }

    // Search backward to the last transition. Remember the nearest gap
    // so no later, disconnected reading can be attributed to that event.
    public static ReadOnlySpan<Reading> LatestEvent(ReadOnlySpan<Reading> rows,
        Func<Reading, Reading, bool> match)
    {
        int end = rows.Length;
        for (int i = rows.Length - 1; i > 0; i--)
        {
            if (!Adjacent(rows[i - 1], rows[i])) end = i;
            else if (match(rows[i - 1], rows[i])) return rows[i..end];
        }
        return [];
    }

    public static string Plateaus(Reading[] rows)
    {
        string Describe(Func<Reading, int> channel)
        {
            int i = rows.Length - 1;
            int value = channel(rows[i]);
            if (value < 0) return "最后采样未报告";
            while (i > 0 && channel(rows[i - 1]) == value && Adjacent(rows[i - 1], rows[i])) i--;
            return $"{value}% · 连续 {rows.Length - i} 点未变";
        }

        return $"左耳 {Describe(r => r.L)}\n右耳 {Describe(r => r.R)}\n充电盒 {Describe(r => r.C)}";
    }

    public static bool CanCompare(BatteryInfo before, BatteryInfo after) =>
        before.IsAvailable && after.IsAvailable && !before.IsCharging && !after.IsCharging;

    public static int? LowerValid(int a, int b) =>
        a < 0 ? b < 0 ? null : b : b < 0 ? a : Math.Min(a, b);
}
