using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class ScanTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Scan sample ABI, restart, privacy on discard", () =>
        {
            Equal(32, System.Runtime.InteropServices.Marshal.SizeOf<ScanSample>());
            Equal(0, Native.apd_get_sample(out _));
            try
            {
                Native.apd_sample_broadcasts(1);
                Equal(1, Native.apd_get_sample(out var raw));
                Equal(-1, raw.SinceMatch);
                Equal(int.MinValue, raw.StrongestWeak);
                Native.apd_sample_broadcasts(1);
                Equal(1, Native.apd_get_sample(out var next));
                Equal(0u, next.Changed);
            }
            finally { Native.apd_sample_broadcasts(0); }
            Equal(0, Native.apd_get_sample(out _));
        });
    }
}
