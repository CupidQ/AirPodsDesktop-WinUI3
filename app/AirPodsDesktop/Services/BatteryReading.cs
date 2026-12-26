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
}
