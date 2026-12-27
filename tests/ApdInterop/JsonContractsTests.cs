using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class JsonContractsTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Control wire names, large revisions and Unicode survive UTF-8 deserialization", () =>
        {
            var json = """{"Phase":"在线","device":{"path":"实例","name":"小林的耳机","product_id":20},"connection_id":18446744073709551615,"one_ear_anc":true,"revision":8844290251}"""u8;
            var data = System.Text.Json.JsonSerializer.Deserialize(json, ControlJson.Default.ControlSnapshot)!;
            Equal("在线", data.Phase);
            Equal(ulong.MaxValue, data.ConnectionId);
            Equal(8844290251UL, data.Revision);
            Equal<int?>(20, data.Device!.ProductId);
            Equal("小林的耳机", data.Device.Name);
            Equal<bool?>(true, data.OneEarAnc);
        });
        check("Discovery stays case-sensitive and distinct from the control contract", () =>
        {
            var data = System.Text.Json.JsonSerializer.Deserialize(
                """{"remaining":12,"Remaining":3,"Items":[{"Token":7,"LidChanged":true,"Seen":2}]}"""u8, DeviceJson.Default.SourceList)!;
            Equal(3, data.Remaining);
            Equal(true, data.Items.Single().LidChanged);
            Equal(true, data.Items.Single().Ready);
        });
    }
}
