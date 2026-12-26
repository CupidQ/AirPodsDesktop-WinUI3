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
    internal static int WindowSeconds { get; set; } = 300;
    internal static Reading[] Window()
    {
        var all = App.History.Samples;
        var last = all.LastOrDefault();
        if (last.Device == null) return [];
        return all.Where(r => r.Segment == last.Segment && r.At >= last.At.AddSeconds(1 - WindowSeconds)).ToArray();
    }

    private static Task<string> Measure(Func<Reading[], string> metric)
    {
        if (!App.History.Recording) return Task.FromResult("本次使用记录已停止。请在「本次使用」中手动开启。");
        var rows = Window();
        if (rows.Length < 2) return Task.FromResult("打开充电盒并等待至少两个采样点。");
        return Task.FromResult($"{rows[0].At:HH:mm:ss} – {rows[^1].At:HH:mm:ss}  ·  {rows.Length} 点 · {rows[^1].Device.ModelName}\n" + metric(rows));
    }

    private static IEnumerable<Tool> Build()
    {
        foreach (var item in SignalTools()) yield return item;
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
        yield return new("设备", "完整电量检查", "列出有效读数、充电与缺失数据", () =>
        {
            if (App.Core.GetState() is not { } d) return Task.FromResult("没有可用的广播");
            var values = new[] { d.Left.Percent, d.Right.Percent, d.Case.Percent };
            return Task.FromResult($"已收到 {values.Count(v => v >= 0)}/3 路读数\n左 {d.Left.Display}   右 {d.Right.Display}   盒 {d.Case.Display}\n" +
                (values.Any(v => v < 0) ? "缺失数据并非零电量。请打开盒盖或将耳机放回盒中。" : "三路读数均可用"));
        });
        yield return new("播放", "联动冲突检查", "核对入耳、对话感知、音量与单耳降噪", async () =>
        {
            var state = await App.Controls.StateAsync();
            var notes = new List<string>();
            if (!App.Core.GetSettings().AutomaticEarDetection) notes.Add("入耳检测关闭，摘戴策略不会执行。");
            if (state.DuckEnabled && state.ConversationAwareness != true) notes.Add("请先开启对话感知才能联动音量。");
            if (App.Options.SingleEar && state.OneEarAnc == false) notes.Add("单耳播放已开启，但单耳降噪未启用。");
            if (state.Phase != "connected") notes.Add("未连接控制通道，无法核对降噪和对话设置。");
            return notes.Count == 0 ? "当前未发现冲突" : string.Join(Environment.NewLine, notes);
        });
    }
}
