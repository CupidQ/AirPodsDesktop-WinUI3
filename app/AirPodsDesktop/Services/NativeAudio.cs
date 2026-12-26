using System.Runtime.InteropServices;
using System.Text.Json;

namespace AirPodsDesktop.Services;

public static unsafe partial class Native
{
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr apd_output([MarshalAs(UnmanagedType.LPUTF8Str)] string request);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr apd_output_sessions(byte role);

    internal static MixerReply Sessions(byte role) =>
        ControlResponse<MixerReply>(apd_output_sessions(role));

    internal static OutputReply Output(OutputRequest request) =>
        ControlResponse<OutputReply>(apd_output(OutputPayload(request)));

    internal static string OutputPayload(OutputRequest request) => JsonSerializer.Serialize(request, ControlJson);
}
