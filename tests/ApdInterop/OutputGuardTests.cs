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
        check("Invalid parent relationships are rejected before any real Windows call", () =>
        {
            var app = new OutputStamp("test", .19f, true, "session");
            var master = new OutputStamp("different", .61f, false);
            Equal(true, Native.Output(new(0, app, Level: 20, Master: master)).Error?.Contains("不匹配") == true);
            Equal(true, Native.Output(new(0, app, Level: 20, Master: app)).Error?.Contains("不匹配") == true);
            Equal(true, Native.Output(new(0, master, Mute: true, Master: master)).Error?.Contains("不匹配") == true);
        });
        check("Without a matching master a session can be silenced but cannot become louder", () =>
        {
            var a = new OutputStamp("id", .43f, true, "s");
            Equal(false, VolumeSafety.NeedsMaster(a, 42, false));
            Equal(true, VolumeSafety.NeedsMaster(a, 44, false));
            Equal(true, VolumeSafety.NeedsMaster(a, 43, true));
            Equal(true, VolumeSafety.MatchesMaster(a with { Session = null }, a));
            Equal(false, VolumeSafety.MatchesMaster(a, a));
            Equal(false, VolumeSafety.MatchesMaster(null, a));
        });
        check("Readback belongs to exactly the intended endpoint and session", () =>
        {
            var a = new OutputStamp("buds", .75f, false, "one");
            Equal(true, VolumeSafety.SameTarget(a, a with { Scalar = .79f }));
            Equal(false, VolumeSafety.SameTarget(a, a with { Session = "two" }));
            Equal(false, VolumeSafety.SameTarget(a, a with { Id = "speakers" }));
            Equal(false, VolumeSafety.SameTarget(a, a with { Scalar = float.NaN }));
            Equal(false, VolumeSafety.SameTarget(null, a));
            Equal(false, VolumeSafety.SameTarget(a, null));
        });
        check("The active duplicate wins and invalid audio observations are not offered", () =>
        {
            var s = new OutputStamp("ep", .31f, false, "session");
            MixerEntry Row(string title, bool active, OutputStamp stamp) => new(new(stamp, "ep"), title, active, false, 0);
            var items = SessionMixer.Choices([Row("old",false,s), Row("live",true,s),
                Row("blank",true,s with { Session = " " }), Row("invalid",true,s with { Scalar = float.NaN })], _ => null);
            Equal(1, items.Length);
            Equal("live", items[0].Name);
        });
    }
}
