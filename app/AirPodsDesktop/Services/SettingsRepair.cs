using System.Runtime.InteropServices;
using System.Text.Json;

namespace AirPodsDesktop.Services;

public static unsafe partial class Native
{
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr apd_preview_settings();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int apd_decide_settings(ulong token, byte apply);

    internal static SettingsPreview PreviewSettings() =>
        SettingsPreview.Validate(ReadJsonAndFree(apd_preview_settings(), DeviceJson.Default.SettingsPreview));
}

internal sealed record SettingsPreview(ulong Token, bool Repair, bool Missing, short Minimum,
    bool Bound, bool Detection, bool Popup, string? Theme, int Error = 0)
{
    public static SettingsPreview Parse(string? json) =>
        Validate(JsonSerializer.Deserialize(json ?? "null", DeviceJson.Default.SettingsPreview));

    internal static SettingsPreview Validate(SettingsPreview? preview)
    {
        if (preview == null) throw new IOException("设备设置预览不可用。");
        CoreSettings.Check(preview.Error);
        if (preview.Token == 0 || preview.Theme is not ("system" or "dark" or "light"))
            throw new IOException("预览不完整，未应用更改。");
        return preview;
    }

    public string Title => Repair ? "保留原件并修复设备设置？" :
        Missing ? "使用初始设备设置？" : "重新载入设备设置？";

    public string Summary
    {
        get
        {
            var header = Repair ? "将在同一目录保留 .invalid 原件，关闭自动播放和开盖提醒。"
                : Missing ? "未找到设备设置文件，将使用初始值。" : "本次操作只读取保存的设备设置。";
            string theme = Theme switch { "system" => "跟随系统", "dark" => "深色", _ => "浅色" };
            string lockState = Bound ? "只接收锁定地址" : "接收附近匹配设备";
            return $"{header}\n\n扫描范围   ≥ {Minimum} dBm\n{lockState}\n" +
                $"入耳检测   {(Detection ? "开启" : "关闭")}\n开盖提醒   {(Popup ? "开启" : "关闭")}\n主题   {theme}\n\n" +
                "不会更改 Windows 登录启动项或桌面布局。";
        }
    }
}
