using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class CoreSettingsTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Radio reads keep native fields, login follows Windows even if the persisted flag differs", () =>
        {
            var native = new Native.ApdSettings
            {
                RssiMin = -72, BoundDeviceAddress = 0xfedcba987654UL, AutomaticEarDetection = 1,
                LowAudioLatency = 0, AutoStart = 1, ShowPopupOnConnect = 1
            };
            var device = RadioSettings.From(in native);
            var expected = new AppSettings(-72, 0xfedcba987654UL, true, false, false, true);
            Equal(expected, device.WithStartup(false));
            native.AutoStart = 0;
            Equal(device, RadioSettings.From(in native));
            Equal(expected with { AutoStart = true }, device.WithStartup(true));
        });
        check("Persisted change rolls back exactly once and preserves the failure", () =>
        {
            bool start = false;
            int writes = 0;
            Action Change(bool value)
            {
                var old = start;
                start = value;
                writes++;
                return () => { start = old; writes++; };
            }
            try
            {
                CoreSettings.Commit(false, true, Change, () => -12);
                throw new Exception("No error");
            }
            catch (IOException e) { Equal(true, e.Message.Contains("其他窗口")); }
            Equal(false, start);
            Equal(2, writes);
            CoreSettings.Commit(false, true, Change, () => 0);
            CoreSettings.Commit(true, true, Change, () => 0);
            Equal(true, start);
            Equal(3, writes);
        });
        check("Busy, rejected and two-stage failures are distinguishable", () =>
        {
            var messages = new[] { -2, -10, -11, -12, -13, -14, -15 }.Select(CoreSettings.Message);
            Equal(7, messages.Distinct().Count());
            try
            {
                CoreSettings.Commit(true, false, _ => () => throw new IOException(), () => -10);
                throw new Exception("No rollback warning");
            }
            catch (IOException e) { Equal(true, e.InnerException is AggregateException); }
            bool called = false;
            try
            {
                CoreSettings.Commit(false, true, _ => throw new UnauthorizedAccessException(), () => { called = true; return 0; });
            }
            catch (IOException e) { Equal(true, e.Message.Contains("权限")); }
            Equal(false, called);
        });
        check("Recovery preview reports effects without revealing device identity", () =>
        {
            var info = SettingsPreview.Parse("""{"Token":4,"Repair":true,"Minimum":-80,"Theme":"system","Bound":false}""");
            Equal(true, info.Summary.Contains("关闭自动播放"));
            Equal(true, info.Summary.Contains("附近匹配"));
            Equal(true, info.Title.Contains("保留原件"));
            Equal(true, (info with { Bound = true }).Summary.Contains("锁定地址"));
            Equal(false, info.Summary.Contains("Token"));
        });
        check("Recovery refuses stale or incomplete operations without touching the registry", () =>
        {
            foreach (var sample in new[] { "null", "{}", """{"Error":-14}""", """{"Token":1,"Theme":"blue"}""" })
            {
                bool rejected = false;
                try { SettingsPreview.Parse(sample); } catch (IOException) { rejected = true; }
                Equal(true, rejected);
            }
            Equal(-12, Native.apd_decide_settings(0, 0));
        });
        check("Unreadable filters pause discovery without directing to radio permissions", () =>
        {
            foreach (int code in new[] { -10, -11, -12, -14, -15 })
            {
                var status = new ScanStatus(code);
                Equal(false, status.CanRetry);
                Equal(true, status.SettingsBlocked);
                Equal(SearchAction.Settings, ScanPrompt.For(false, status).Action);
                Equal(CoreSettings.Message(code), status.Message);
            }
            Equal(false, new ScanStatus(-100).SettingsBlocked);
            Equal(false, new ScanStatus(-2).SettingsBlocked);
        });
    }
}
