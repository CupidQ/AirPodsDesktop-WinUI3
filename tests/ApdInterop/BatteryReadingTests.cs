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
        check("Accessible names include the position, battery availability and state without repeating charging", () =>
        {
            var d = new DeviceInfo(1, "test", new(0, false, true), new(70, true, false), new(-1, false, false, true), -55);
            Equal("左耳，电量 0%，正在佩戴", BatteryReading.Left(d).AccessibleLabel);
            Equal("右耳，电量 70%，充电中", BatteryReading.Right(d).AccessibleLabel);
            Equal("充电盒，尚未报告电量，已开盖", BatteryReading.Case(d).AccessibleLabel);
        });
        check("The dashboard and warning gate agree for customized thresholds and wear-only mode", () =>
        {
            var p = new DesktopPreferences { LeftThreshold = 40, RightThreshold = 0, BoxThreshold = 30, WornAlertsOnly = true };
            var d = new DeviceInfo(1, "test", new(30, false, true), new(10, false, true), new(20, false, false, true), -55);
            Equal(true, BatteryReading.Left(d).Low(p));
            Equal(false, BatteryReading.Right(d).Low(p));
            Equal(true, BatteryReading.Case(d).Low(p));
            Equal(false, (BatteryReading.Left(d) with { Worn = false }).Low(p));
            Equal(false, (BatteryReading.Left(d) with { Charging = true }).Low(p));
            Equal(false, BatteryReading.Case(d).Low(p with { CaseAlert = false }));
        });
        check("Cell rules expose percentage points and never turn unavailable values into a low warning", () =>
        {
            var d = new DeviceInfo(1, "test", new(30, false, true), new(0, true, false), new(-1, false, false, true), -55);
            Equal(true, BatteryReading.Left(d).WarningRule(new()).Contains("10 个百分点"));
            Equal(true, BatteryReading.Right(d).WarningRule(new()).Contains("充电期间"));
            Equal(true, BatteryReading.Case(d).WarningRule(new()).Contains("等"));
            Equal(true, BatteryReading.Left(d).WarningRule(new() { LeftThreshold = 0 }).Contains("已关闭"));
        });
    }
}
