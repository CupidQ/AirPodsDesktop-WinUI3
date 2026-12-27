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
        check("Old preference documents retain all defaults and unknown future fields are ignored", () =>
        {
            var json = """{"StartHidden":true,"FutureField":420}"""u8;
            var value = System.Text.Json.JsonSerializer.Deserialize(json, PreferenceJson.Default.DesktopPreferences)!;
            var expected = new DesktopPreferences { StartHidden = true };
            var actual = System.Text.Json.JsonSerializer.Serialize(value, PreferenceJson.Default.DesktopPreferences);
            Equal(System.Text.Json.JsonSerializer.Serialize(expected, PreferenceJson.Default.DesktopPreferences), actual);
            Equal(true, value.CaseAlert);
            Equal(1, value.Schema);
            Equal(20, value.LowThreshold);
        });
        check("Inline layout extension keys survive a settings round trip", () =>
        {
            var layout = AppearanceProfile.Capture("原型", new DesktopPreferences { Material = 1 });
            var options = new DesktopPreferences { Profiles = [layout] };
            var schema = PreferenceJson.Default.DesktopPreferences;
            var data = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(options, schema);
            var loaded = System.Text.Json.JsonSerializer.Deserialize(data, schema)!.Profiles.Single();
            Equal(layout.Name, loaded.Name);
            Equal(layout.Values.Count, loaded.Values.Count);
            Equal(1, loaded.Apply(new()).Material);
        });
    }
}
