namespace AirPodsDesktop.Services;

internal sealed record ChapterGroup(double Left, IReadOnlyList<Mark> Items);

internal readonly record struct ChapterSpan(Mark Start, TimeSpan End)
{
    public double PercentAt(TimeSpan position)
    {
        if (position <= Start.At) return 0;
        return End <= Start.At ? 100 : Math.Clamp(100d * ((position - Start.At) / (End - Start.At)), 0, 100);
    }
}

internal static class ChapterLayout
{
    public const int Target = 32;
    public const int Gap = 3;

    /// <summary>Input is the visible, time-ordered subset. One target or a picker, never overlapping buttons.</summary>
    public static IReadOnlyList<ChapterGroup> Arrange(IEnumerable<Mark> rows, TimeSpan length, double width)
    {
        if (length <= TimeSpan.Zero || !double.IsFinite(width) || width < Target) return [];
        List<ChapterGroup> groups = [];
        List<Mark>? group = null;
        double anchor = 0;
        foreach (var row in rows)
        {
            double left = (width - Target) * Math.Clamp(row.At / length, 0, 1);
            if (group == null || left - anchor >= Target + Gap)
            {
                anchor = left;
                group = [];
                groups.Add(new(left, group));
            }
            group.Add(row);
        }
        return groups;
    }

    public static ChapterSpan? Current(IReadOnlyList<Mark> rows, TimeSpan position, TimeSpan length)
    {
        if (rows.Count == 0 || length <= TimeSpan.Zero || position < rows[0].At) return null;
        Mark start = rows[0];
        TimeSpan end = length;
        for (int i = 1; i < rows.Count; i++)
        {
            if (rows[i].At > position)
            {
                if (rows[i].At < end) end = rows[i].At;
                break;
            }
            if (rows[i].At > start.At) start = rows[i];
        }
        return new(start, end);
    }

    public static Mark? Adjacent(IEnumerable<Mark> visible, TimeSpan position, bool forward)
    {
        Mark? before = null;
        foreach (var mark in visible)
        {
            if (mark.At > position) return forward ? mark : before;
            if (mark.At < position && position - mark.At >= TimeSpan.FromSeconds(1)) before = mark;
        }
        return forward ? null : before;
    }
}
