namespace AirPodsDesktop.Services;

internal enum SearchAction { Start, Bluetooth, Permissions, None }

internal sealed record ScanPrompt(string Badge, string Headline, string Hint, SearchAction Action)
{
    public static ScanPrompt For(bool running, ScanStatus status)
    {
        if (running)
            return new("正在寻找", "打开充电盒，靠近电脑", "电量通过蓝牙广播更新，无需播放声音。", SearchAction.Bluetooth);
        if (status.Code == 0)
            return new("已暂停", "开始接收电量", "只在扫描开启时接收耳机广播。", SearchAction.Start);
        var action = status.Code == 8 ? SearchAction.Permissions :
            status.SettingsPage != null ? SearchAction.Bluetooth : status.CanRetry ? SearchAction.Start : SearchAction.None;
        return new("扫描中断", "检查蓝牙环境", status.Message, action);
    }
}
