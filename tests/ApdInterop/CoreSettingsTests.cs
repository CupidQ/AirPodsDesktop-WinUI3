using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class CoreSettingsTests
{
    public static void Run(Action<string, Action> check)
    {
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
    }
}
