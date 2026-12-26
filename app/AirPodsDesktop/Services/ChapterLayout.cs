namespace AirPodsDesktop.Services;

internal readonly record struct ChapterGroup(double Left, IReadOnlyList<Mark> Items);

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
}
