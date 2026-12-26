using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;

internal readonly record struct Reading(DateTimeOffset At, DeviceInfo Device, int Segment)
{
    public int Signal => Device.Rssi;
}

internal static partial class Readings
{
    public static double Mean(IEnumerable<int> values) => values.Average();
    public static IEnumerable<(Reading A, Reading B)> Pairs(Reading[] rows) =>
        rows.Zip(rows.Skip(1), (a, b) => (A: a, B: b))
            .Where(p => p.A.Segment == p.B.Segment && (p.B.At - p.A.At).TotalSeconds is > 0 and <= 3);

    public static int Longest(Reading[] rows, Func<Reading, bool> include)
    {
        int longest = 0, count = 0;
        for (var i = 0; i < rows.Length; i++)
        {
            if (i > 0 && (rows[i].Segment != rows[i - 1].Segment ||
                (rows[i].At - rows[i - 1].At).TotalSeconds is <= 0 or > 3)) count = 0;
            count = include(rows[i]) ? count + 1 : 0;
            longest = Math.Max(longest, count);
        }
        return longest;
    }
}
