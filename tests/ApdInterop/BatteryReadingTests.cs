using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class BatteryReadingTests
{
    public static void Run(Action<string, Action> check)
    {
        check("A reported zero is not the same as no reading and unknown lid levels can still report charging", () =>
        {
            var d = new DeviceInfo(1, "test", new(0, false, true), new(-1, false, false), new(-1, true, false, true), -55);
            Equal("0%", BatteryReading.Left(d).Level);
            Equal("—", BatteryReading.Right(d).Level);
            Equal("正在佩戴", BatteryReading.Left(d).State);
            Equal("等待电量", BatteryReading.Right(d).State);
            Equal("充电中 · 已开盖", BatteryReading.Case(d).State);
            Equal(false, BatteryReading.Case(d).Known);
        });
    }
}
