using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class OutputGuardTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Mixer writes include the master stamp from the same endpoint and no application label", () =>
        {
            var app = new OutputStamp("endpoint", .38f, false, "instance");
            var master = new OutputStamp("endpoint", .19f, true);
            var request = new OutputRequest(0, app, Level: 54, Master: master);
            using var json = System.Text.Json.JsonDocument.Parse(Native.OutputPayload(request));
            var parent = json.RootElement.GetProperty("master");
            Equal(.19f, parent.GetProperty("scalar").GetSingle());
            Equal(true, parent.GetProperty("muted").GetBoolean());
            Equal("endpoint", parent.GetProperty("id").GetString());
        });
    }
}
