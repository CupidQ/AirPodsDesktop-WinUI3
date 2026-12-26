using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class NearbyTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Native discovery requires explicit opt-in and supports immediate cancellation", () =>
        {
            Equal(true, Native.ReadNearby() == null);
            Native.apd_find_nearby(1);
            try
            {
                var list = Native.ReadNearby()!;
                Equal(0, list.Items.Length);
                Equal(true, list.Remaining is > 0 and <= 30);
                Equal(0UL, Native.apd_resolve_candidate(0));
            }
            finally { Native.apd_find_nearby(0); }
            Equal(true, Native.ReadNearby() == null);
        });
    }
}
