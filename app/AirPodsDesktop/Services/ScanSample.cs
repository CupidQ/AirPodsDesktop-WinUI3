using System.Runtime.InteropServices;

namespace AirPodsDesktop.Services;

[StructLayout(LayoutKind.Sequential)]
internal struct ScanSample
{
    public uint Elapsed, Other, Outside, Weak, Repeated, Changed;
    public int StrongestWeak, SinceMatch;
}

public static unsafe partial class Native
{
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void apd_sample_broadcasts(byte enable);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int apd_get_sample(out ScanSample snapshot);
}
