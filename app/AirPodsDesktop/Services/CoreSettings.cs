namespace AirPodsDesktop.Services;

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
}
