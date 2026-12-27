using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace AirPodsDesktop.Services;

public static unsafe partial class Native
{
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr apd_control_devices();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr apd_control_connect(byte* path);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr apd_control_disconnect();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr apd_control_state();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr apd_control_set(uint setting, uint value);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr apd_control_set_checked(uint setting, uint value, ulong revision);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr apd_control_enable_duck(ulong revision);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr apd_control_set_duck(byte enabled);

    // The Rust-owned, NUL-terminated UTF-8 buffer stays alive for the full
    // synchronous parse. No intermediate UTF-16 string or second UTF-8 copy.
    private static T? ReadJsonAndFree<T>(IntPtr pointer, JsonTypeInfo<T> type) where T : class
    {
        if (pointer == IntPtr.Zero) return null;
        try
        {
            var data = MemoryMarshal.CreateReadOnlySpanFromNullTerminated((byte*)pointer);
            return JsonSerializer.Deserialize(data, type);
        }
        finally
        {
            apd_string_free(pointer);
        }
    }

    private static T ControlResponse<T>(IntPtr pointer, JsonTypeInfo<T> type) where T : class
    {
        if (pointer == IntPtr.Zero) throw new InvalidOperationException("耳机控制未返回结果");
        return ReadJsonAndFree(pointer, type) ?? throw new InvalidOperationException("耳机控制返回无效结果");
    }

    public static ControlDevices ControlListDevices() => ControlResponse(apd_control_devices(), ControlJson.Default.ControlDevices);
    public static ControlSnapshot ControlState() => ControlResponse(apd_control_state(), ControlJson.Default.ControlSnapshot);
    public static ControlResult ControlDisconnect() => ControlResponse(apd_control_disconnect(), ControlJson.Default.ControlResult);
    public static ControlResult ControlSet(uint setting, uint value) => ControlResponse(apd_control_set(setting, value), ControlJson.Default.ControlResult);
    public static ControlResult ControlSetChecked(uint setting, uint value, ulong revision)
        => ControlResponse(apd_control_set_checked(setting, value, revision), ControlJson.Default.ControlResult);
    public static ControlResult ControlEnableDuck(ulong revision)
        => ControlResponse(apd_control_enable_duck(revision), ControlJson.Default.ControlResult);
    public static ControlResult ControlSetDuck(bool enabled) => ControlResponse(apd_control_set_duck((byte)(enabled ? 1 : 0)), ControlJson.Default.ControlResult);
    public static ControlResult ControlConnect(string path)
    {
        var bytes = Encoding.UTF8.GetBytes(path + "\0");
        fixed (byte* p = bytes) { return ControlResponse(apd_control_connect(p), ControlJson.Default.ControlResult); }
    }
}

public sealed record ControlEndpoint(string Path, string Name, int? ProductId)
{
    public override string ToString() => Name;
}
public sealed record ControlDevices(ControlEndpoint[] Devices, string? Error);
public sealed record ControlResult(bool Ok, string? Error);
public sealed record ControlSnapshot(string Phase, ControlEndpoint? Device, int? ListeningMode,
    bool? ConversationAwareness, bool? OneEarAnc, bool? Speaking, bool AdaptiveSupported,
    bool DuckEnabled, string? VolumeMessage, string Message, ulong ConnectionId = 0, ulong Revision = 0);
