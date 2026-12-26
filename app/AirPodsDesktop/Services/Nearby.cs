using System.Runtime.InteropServices;
using System.Text.Json;

namespace AirPodsDesktop.Services;

public static unsafe partial class Native
{
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void apd_find_nearby(byte enabled);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr apd_nearby();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern ulong apd_resolve_candidate(ulong token);

    internal static SourceList? ReadNearby() =>
        PtrToUtf8AndFree(apd_nearby()) is { } json ? JsonSerializer.Deserialize<SourceList>(json) : null;
}

internal sealed record SourceList(int Remaining, RadioSource[] Items);
internal sealed record RadioSource(ulong Token, uint Model, int Signal, bool Opened, bool LidChanged, uint Seen);
