namespace AirPodsDesktop.Services;

internal enum SearchAction { Start, Bluetooth, Permissions, Address, Range, Settings, None }

internal sealed record ScanPrompt(string Badge, string Headline, string Hint, SearchAction Action)
{
    public static ScanPrompt For(bool running, ScanStatus status, bool bound = false, int threshold = -80)
    {
        if (running && bound)
            return new("已限定设备", "检查广播地址锁定", "只接收锁定的广播地址。地址可能轮换，可查看锁定设置。", SearchAction.Address);
        if (running && threshold > -80)
            return new("正在寻找", "当前只显示较近的耳机", $"只接收至少 {threshold} dBm 的广播。靠近电脑或查看扫描范围。", SearchAction.Range);
        if (running)
            return new("正在寻找", "打开充电盒，靠近电脑", "电量通过蓝牙广播更新，无需播放声音。", SearchAction.Bluetooth);
        if (status.SettingsBlocked)
            return new("扫描已暂停", "先检查设备设置", "未能确认锁定范围。恢复设置后可手动开始扫描。", SearchAction.Settings);
        if (status.Code == 0)
            return new("已暂停", "开始接收电量", "只在扫描开启时接收耳机广播。", SearchAction.Start);
        var action = status.Code == 8 ? SearchAction.Permissions :
            status.SettingsPage != null ? SearchAction.Bluetooth : status.CanRetry ? SearchAction.Start : SearchAction.None;
        return new("扫描中断", "检查蓝牙环境", status.Message, action);
    }
}
