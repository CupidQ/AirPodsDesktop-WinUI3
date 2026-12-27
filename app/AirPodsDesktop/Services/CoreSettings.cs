namespace AirPodsDesktop.Services;

// Device views only need the values held by the Rust core. Windows owns
// startup registration, so only a full settings read should touch HKCU.
internal readonly record struct RadioSettings(
    short RssiMin, ulong BoundDeviceAddress, bool AutomaticEarDetection,
    bool LowAudioLatency, bool ShowPopupOnConnect)
{
    public static RadioSettings From(in Native.ApdSettings s) => new(
        s.RssiMin, s.BoundDeviceAddress, s.AutomaticEarDetection != 0,
        s.LowAudioLatency != 0, s.ShowPopupOnConnect != 0);

    public AppSettings WithStartup(bool enabled) => new(
        RssiMin, BoundDeviceAddress, AutomaticEarDetection,
        LowAudioLatency, enabled, ShowPopupOnConnect);
}

internal static class CoreSettings
{
    public static string Message(int issue) => issue switch
    {
        -10 => "无法访问设备设置，请检查文件权限与可用空间。",
        -11 => "设备设置格式异常。已保留原文件，请检查设置。",
        -12 => "其他窗口已更改设备设置，请重新载入。",
        -13 => "另一处正在保存设备设置，请稍后再试。",
        -14 => "设备设置来自更高版本，请升级应用。",
        -15 => "设备设置已超过 1 MB，请检查文件。",
        -2 => "主题无效，请重新选择。",
        0 => "",
        _ => "无法保存设备设置。"
    };

    public static void Check(int code)
    {
        if (code != 0) throw new IOException(Message(code));
    }

    internal static void Commit(bool previousLogin, bool nextLogin, Func<bool, Action> setLogin, Func<int> save)
    {
        Action? rollback = null;
        try
        {
            if (previousLogin != nextLogin) rollback = setLogin(nextLogin);
            Check(save());
        }
        catch (Exception error)
        {
            try { rollback?.Invoke(); }
            catch (Exception restore)
            {
                throw new IOException("设备设置未保存，登录启动项无法还原。请在 Windows 启动应用中确认。",
                    new AggregateException(error, restore));
            }
            if (error is UnauthorizedAccessException or System.Security.SecurityException)
                throw new IOException("Windows 拒绝了登录启动设置，请检查账户权限。", error);
            throw;
        }
    }
}
