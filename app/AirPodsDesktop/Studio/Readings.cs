using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;

internal readonly record struct Reading(DateTimeOffset At, DeviceInfo Device, int Segment)
{
    public int Signal => Device.Rssi;
    public int L => Device.Left.Percent;
    public int R => Device.Right.Percent;
    public int C => Device.Case.Percent;
    public bool Known => L >= 0 && R >= 0;
    public int Gap => Math.Abs(L - R);
    public int Weak => Math.Min(L, R);
    public bool Charging => Device.Left.IsCharging || Device.Right.IsCharging;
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

    public static string Channels(Reading[] rows, Func<int[], string> render)
    {
        string Summarize(Func<Reading,int> get)
        {
            var values = rows.Select(get).Where(v => v >= 0).ToArray();
            return values.Length == 0 ? "未报告" : render(values);
        }
        return $"左耳 {Summarize(r => r.L)}\n右耳 {Summarize(r => r.R)}\n充电盒 {Summarize(r => r.C)}";
    }
}
