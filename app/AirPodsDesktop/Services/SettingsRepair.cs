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
        SettingsPreview.Parse(PtrToUtf8AndFree(apd_preview_settings()));
}

internal sealed record SettingsPreview(ulong Token, bool Repair, bool Missing, short Minimum,
    bool Bound, bool Detection, bool Popup, string? Theme, int Error = 0)
{
    public static SettingsPreview Parse(string? json)
    {
        var preview = JsonSerializer.Deserialize<SettingsPreview>(json ?? "null") ??
            throw new IOException("设备设置预览不可用。");
        CoreSettings.Check(preview.Error);
        if (preview.Token == 0 || preview.Theme is not ("system" or "dark" or "light"))
            throw new IOException("预览不完整，未应用更改。");
        return preview;
    }
}
