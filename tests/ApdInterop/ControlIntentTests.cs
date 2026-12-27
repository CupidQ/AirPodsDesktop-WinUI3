using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class ControlIntentTests
{
    public static void Run(Action<string, Action> check)
    {
        check("cancelled device requests never enter the native worker", () =>
        {
            var service = new AirPodsControlService();
            try
            {
                service.StateAsync(new CancellationToken(true)).GetAwaiter().GetResult();
                throw new InvalidOperationException("Cancelled operation was accepted");
            }
            catch (OperationCanceledException) { }
            Equal("disconnected", service.StateAsync().GetAwaiter().GetResult().Phase);
        });
        check("shutdown closes admission before teardown and is idempotent", () =>
        {
            var service = new AirPodsControlService();
            service.Shutdown();
            service.Shutdown();
            try
            {
                service.StateAsync().GetAwaiter().GetResult();
                throw new InvalidOperationException("Closed service was reused");
            }
            catch (ObjectDisposedException) { }
        });
    }
}
