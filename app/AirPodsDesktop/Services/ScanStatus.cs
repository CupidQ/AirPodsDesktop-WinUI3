namespace AirPodsDesktop.Services;

// Positive values are Windows.Devices.Bluetooth.BluetoothError. Negative values
// are local setup/teardown failures. Never request a new scan on a policy error.
internal readonly record struct ScanStatus(int Code)
{
    public bool SettingsBlocked => Code is <= -10 and >= -15;
    public bool CanRetry => !SettingsBlocked && Code is not (5 or 6 or 9 or -100);
    public string? SettingsPage => Code switch
    {
        8 => "ms-settings:privacy-radios",
        1 or 3 or 7 or -1 or -2 or -3 or 4 => "ms-settings:bluetooth",
        _ => null
    };

    public string Message => Code switch
    {
        1 => "当前没有可用的蓝牙适配器，请检查蓝牙开关或重新连接适配器。",
        2 => "蓝牙资源正忙，关闭其他扫描工具后重试。",
        3 => "蓝牙设备未连接，请检查适配器状态。",
        5 => "系统策略禁止使用蓝牙，请联系设备管理员。",
        6 or 9 => "当前适配器不支持所需的低功耗蓝牙扫描。",
        7 => "蓝牙已关闭，请在 Windows 设置中打开蓝牙。",
        8 => "Windows 要求授权，请检查设备访问权限。",
        -1 => "无法创建蓝牙扫描器，请检查适配器和驱动。",
        -2 => "蓝牙扫描启动失败，请检查蓝牙后重试。",
        -4 => "停止扫描时系统返回错误，旧设备数据已清除。",
        <= -10 and >= -15 => CoreSettings.Message(Code),
        -100 => "扫描需要 Windows 低功耗蓝牙支持。",
        0 => "扫描已暂停",
        _ => "扫描意外中断，请确认蓝牙已开启后重试。"
    };
}

internal sealed class ScanPause
{
    private long? _until;
    public bool Active => _until.HasValue;
    public void Schedule(long now, int minutes) => _until = now + Math.Clamp(minutes, 1, 60) * 60_000L;
    public void Cancel() => _until = null;
    public TimeSpan Remaining(long now) => TimeSpan.FromMilliseconds(Math.Max(0, (_until ?? now) - now));

    public bool TakeDue(long now)
    {
        if (!_until.HasValue || now < _until) return false;
        Cancel();
        return true;
    }
}
