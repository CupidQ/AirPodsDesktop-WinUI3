using AirPodsDesktop.Studio;

namespace AirPodsDesktop.Services;

internal readonly record struct BatteryReading(
    MetricKind Kind, string Name, int Percent, bool Charging, bool Worn, bool LidOpen)
{
    public bool Known => Percent is >= 0 and <= 100;
    public string Level => Known ? $"{Percent}%" : "—";
    public string State => Kind == MetricKind.Case ?
        (Charging ? "充电中 · " : "") + (LidOpen ? "已开盖" : "已合盖") :
        Worn ? "正在佩戴" : Charging ? "充电中" : Known ? "未佩戴" : "等待电量";

    public static BatteryReading Left(DeviceInfo item) =>
        new(MetricKind.Left, "左耳", item.Left.Percent, item.Left.IsCharging, item.Left.IsInEar, false);

    public static BatteryReading Right(DeviceInfo item) =>
        new(MetricKind.Right, "右耳", item.Right.Percent, item.Right.IsCharging, item.Right.IsInEar, false);

    public static BatteryReading Case(DeviceInfo item) =>
        new(MetricKind.Case, "充电盒", item.Case.Percent, item.Case.IsCharging, false, item.Case.IsLidOpened);

    public string AccessibleLabel
    {
        get
        {
            var power = Known ? $"电量 {Level}" : "尚未报告电量";
            string charging = Charging && !State.Contains("充电") ? "，充电中" : "";
            return $"{Name}，{power}，{State}{charging}";
        }
    }

    public int Threshold(DesktopPreferences p)
    {
        var limits = BatteryAlerts.Limits(p);
        return Kind switch { MetricKind.Left => limits.Left, MetricKind.Right => limits.Right, _ => limits.Case };
    }

    public bool Low(DesktopPreferences p)
    {
        int threshold = Threshold(p);
        return threshold > 0 && Known && !Charging && Percent <= threshold &&
            (!p.WornAlertsOnly || Kind == MetricKind.Case || Worn);
    }

    public string WarningRule(DesktopPreferences p)
    {
        int limit = Threshold(p);
        if (limit <= 0) return "本项低电量提醒已关闭";
        string scope = p.WornAlertsOnly && Kind != MetricKind.Case ? "仅佩戴时" : "未充电时";
        if (!Known) return $"低电量线 {limit}%  ·  等待有效读数";
        if (Charging) return $"低电量线 {limit}%  ·  充电期间不提醒";
        if (Percent <= limit) return $"已到达 {limit}% 提醒线  ·  {scope}";
        return $"距 {limit}% 提醒线还有 {Percent - limit} 个百分点  ·  {scope}";
    }

    // Return the latest uninterrupted period for one part. Require a
    // fresh sample and never infer a time-to-empty from quantized BLE levels.
    public static string Recent(MetricKind kind, IReadOnlyList<Reading> samples, DateTimeOffset now)
    {
        const string waiting = "等待至少 1 分钟连续读数";
        int Value(Reading row) => kind switch
        {
            MetricKind.Left => row.L,
            MetricKind.Right => row.R,
            _ => row.C
        };
        if (samples.Count == 0) return waiting;
        var b = samples[^1];
        if (now < b.At || now.UtcTicks - b.At.UtcTicks > 3 * TimeSpan.TicksPerSecond ||
            Value(b) is < 0 or > 100) return waiting;

        var a = b;
        long cutoff = now.UtcTicks - 15 * TimeSpan.TicksPerMinute;
        for (int i = samples.Count - 2; i >= 0; i--)
        {
            var row = samples[i];
            if (row.At.UtcTicks < cutoff || Value(row) is < 0 or > 100 || !Readings.Adjacent(row, a)) break;
            a = row;
        }
        if (b.At.UtcTicks - a.At.UtcTicks < TimeSpan.TicksPerMinute) return waiting;
        int minutes = (int)(b.At - a.At).TotalMinutes;
        int gap = Value(b) - Value(a);
        string delta = gap == 0 ? "读数未变" : $"{(gap > 0 ? "增加" : "减少")} {Math.Abs(gap)} 个百分点";
        return $"最近约 {minutes} 分钟  ·  {delta}";
    }
}
