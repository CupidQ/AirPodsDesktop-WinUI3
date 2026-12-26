using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;

internal sealed record Tool(string Group, string Name, string Hint, Func<Task<string>> Run, bool ReadOnly = true)
{
    public string Key => $"{Group} · {Name}";
    public override string ToString() => Key;
}

internal static partial class Catalog
{
    internal static readonly IReadOnlyList<Tool> Items = Build().ToArray();
    private static IEnumerable<Tool> Build()
    {
        const string group = "设备";
        yield return new(group, "连接检查", "核对蓝牙扫描、信号过滤与绑定状态", () =>
        {
            var state = App.Core.GetState();
            var settings = App.Core.GetSettings();
            return Task.FromResult(string.Join(Environment.NewLine,
                App.Core.IsScannerRunning ? "扫描中" : "扫描已暂停",
                state == null ? "尚未发现设备" : $"{state.ModelName}  ·  {state.Rssi} dBm",
                $"信号门槛 {settings.RssiMin} dBm",
                settings.BoundDeviceAddress == 0 ? "未限制地址" : "地址已锁定，换址时请解除"));
        });
        yield return new(group, "佩戴检查", "查看两侧佩戴传感器的当前读数", () =>
        {
            var state = App.Core.GetState();
            static string Ear(BatteryInfo ear) => ear.IsCharging ? "正在充电" :
                ear.IsInEar ? "佩戴" : ear.IsAvailable ? "未佩戴" : "无读数";
            return Task.FromResult(state == null ? "未收到广播" :
                $"左耳 {Ear(state.Left)}  ·  右耳 {Ear(state.Right)}\n" +
                (App.Core.GetSettings().AutomaticEarDetection ? "已启用自动媒体控制" : "自动媒体控制未启用"));
        });
        yield return new("播放", "媒体联动检查", "显示自动控制的有效策略和响应时间", () =>
            Task.FromResult(!App.Core.GetSettings().AutomaticEarDetection ? "自动控制已关闭" :
                $"{(App.Options.SingleEar ? "摘下最后一只" : "摘下任意一只")}后暂停 · 稳定时间 {App.Options.DelayMs} ms\n" +
                (App.Options.PauseOnly ? "不会自动恢复" : "两分钟内戴回可继续原会话")));
        yield return new("设备", "驱动可用性", "只枚举兼容接口，不连接或写入耳机", async () =>
        {
            var result = await App.Controls.ListDevicesAsync();
            return result.Error ?? (result.Devices.Length == 0 ? "未发现兼容控制接口" :
                string.Join(Environment.NewLine, result.Devices.Select(device => device.Name)));
        });
    }
}
