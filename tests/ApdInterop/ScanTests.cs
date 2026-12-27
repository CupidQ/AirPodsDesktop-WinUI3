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
        check("Status advice is scoped to the sample without misreporting a connection", () =>
        {
            var s = new ScanSample { Elapsed = 30, SinceMatch = -1 };
            Equal(true, s.Summary.Contains("未收到 Apple"));
            s.Other = 12;
            Equal(true, s.Summary.Contains("其他 Apple"));
            s.Outside = 16;
            Equal(true, s.Summary.Contains("锁定"));
            s.Weak = 2;
            s.StrongestWeak = -75;
            Equal(true, s.Summary.Contains("-75 dBm"));
            s.Repeated = 1;
            s.SinceMatch = 0;
            Equal(true, s.Summary.Contains("保持不变"));
            s.Changed = 1;
            Equal(true, s.Summary.Contains("声音输出"));
            s.SinceMatch = 6;
            Equal(true, s.Summary.Contains("间隔 6 秒"));
        });
        check("Large counts remain readable and do not overflow", () =>
        {
            var s = new ScanSample { Repeated = uint.MaxValue, Changed = uint.MaxValue, Elapsed = 29 };
            Equal(8589934590UL, s.Matched);
            Equal(true, s.Counts.Contains(s.Matched.ToString()));
            Equal(false, s.Finished);
            s.Elapsed++;
            Equal(true, s.Finished);
        });
        check("Start failure, repeated toggles and late callbacks transition only once", () =>
        {
            var c = new ScanCycle();
            Equal(false, c.RequestStop());
            Equal(true, c.RequestStart());
            int first = c.Serial;
            Equal(false, c.RequestStart());
            Equal(true, c.RequestStop());
            Equal(false, c.Started(first));
            Equal(false, c.RequestStop());
            Equal(true, c.Complete(first));
            Equal(false, c.Complete(first));
            Equal(true, c.RequestStart());
            Equal(false, c.Started(first));
            Equal(false, c.Complete(first));
            Equal(true, c.Started(c.Serial));
            Equal(true, c.Active);
            Equal(false, c.Started(c.Serial));
            Equal(true, c.Complete(c.Serial));
            Equal(false, c.Active);
        });
        check("Rapid toggles respect the final intent including a snooze before the restart", () =>
        {
            var c = new ScanCycle();
            for (int i = 1; i <= 50; i++)
            {
                if (!c.Pending) c.RequestStart();
                int id = c.Serial;
                c.RequestStop();
                for (int j = 0; j < i; j++)
                {
                    if (c.Requested) c.RequestStop();
                    else c.RequestStart();
                }
                Equal(true, c.Complete(id));
                Equal(i % 2 == 1, c.CanResume(id));
                c.RequestStop();
                Equal(false, c.CanResume(id));
            }
        });
        check("Abort plus fallback sends one error, an old restart cannot alter the next cycle", () =>
        {
            var c = new ScanCycle();
            c.RequestStart();
            int serial = c.Serial;
            int errors = 0;
            foreach (var code in new[] { 7, -2 }) if (c.Complete(serial)) errors += code;
            Equal(7, errors);
            c.RequestStart();
            Equal(false, c.Complete(serial));
            Equal(true, c.Started(c.Serial));
            c.RequestStop();
            c.RequestStart();
            int old = c.Serial;
            c.Complete(old);
            Equal(true, c.CanResume(old));
            Equal(true, c.RequestStart());
            Equal(false, c.CanResume(old));
            Equal(false, c.Complete(old));
        });
        check("Transition labels match the remaining action in every phase", () =>
        {
            var c = new ScanCycle();
            Equal("开始扫描", c.Action);
            c.RequestStart();
            Equal(true, c.Starting);
            Equal("取消启动", c.Action);
            c.Started(c.Serial);
            Equal("暂停扫描", c.Action);
            c.RequestStop();
            Equal(true, c.Stopping);
            Equal("停止后恢复扫描", c.Action);
            c.RequestStart();
            Equal("取消恢复", c.Action);
            c.RequestStop();
            Equal(false, c.Queued);
            c.Complete(c.Serial);
            Equal(false, c.Pending);
            Equal(null, c.Transition);
        });
        check("Never retry a missing, disabled, unsupported or restricted adapter", () =>
        {
            var policy = new ScanRetry();
            for (int error = -110; error < 20; error++)
            {
                policy.Started(0);
                policy.Stopped(1000, new(error), true, false);
                Equal(error is 2 or 3 or 4 or -3, policy.Waiting);
                policy.Cancel();
            }
            policy.Stopped(0, new(2), true, false);
            Equal(false, policy.Waiting);
        });
        check("One attempt per deadline, increasing delays, finite end", () =>
        {
            var policy = new ScanRetry();
            policy.Started(0);
            long now = 10;
            foreach (var delay in new[] { 3000, 10000, 30000 })
            {
                policy.Stopped(now, new(2), true, false);
                policy.Stopped(now+500, new(2), true, false);
                now += delay;
                Equal(false, policy.TakeDue(now - 1));
                Equal(true, policy.TakeDue(now));
                Equal(false, policy.TakeDue(now));
            }
            policy.Stopped(now, new(-3), true, false);
            Equal(3, policy.Attempts);
            Equal(true, policy.Exhausted);
            Equal(false, policy.TakeDue(now + 100000));
        });
        check("Flapping radio does not replenish budget until a full minute of stability", () =>
        {
            var r = new ScanRetry();
            r.Started(0);
            r.Stopped(1000, new(4), true, false);
            Equal(true, r.TakeDue(4000));
            r.Started(4010);
            r.Stopped(64009, new(3), true, false);
            Equal(false, r.TakeDue(67009));
            Equal(true, r.TakeDue(74009));
            r.Started(75000);
            r.Stopped(135000, new(4), true, false);
            Equal(0, r.Attempts);
            Equal(true, r.TakeDue(138000));
        });
        check("Opt-out, pause, message dismissal and radio permissions take precedence", () =>
        {
            var r = new ScanRetry();
            foreach (var (enabled, stopped) in new[] { (false, false), (true, true), (false, true) })
            {
                r.Started(1);
                r.Stopped(1000, new(2), enabled, stopped);
                Equal(false, r.Waiting);
            }
            r.Started(1);
            r.Stopped(5, new(2), true, false);
            r.Cancel();
            Equal(false, r.TakeDue(80000));
            r.Started(50);
            r.Stopped(400, new(3), true, false);
            r.Stopped(500, new(8), true, false);
            Equal(false, r.Waiting);
        });
        check("Countdown rounds up and is never shown after cancellation", () =>
        {
            var r = new ScanRetry();
            r.Started(0);
            r.Stopped(500, new(2), true, false);
            Equal(true, r.Describe(501).Contains("3 秒"));
            Equal(true, r.Describe(3499).Contains("1 秒"));
            Equal(true, r.Describe(4000).Contains("0 秒"));
            r.Cancel();
            Equal("", r.Describe(4001));
        });
        check("Sleep past a deadline forgets the retry, unlike an explicit scheduled resume", () =>
        {
            var r = new ScanRetry();
            r.Started(0);
            r.Stopped(20, new(2), true, false);
            Equal(false, r.TakeDue(903020));
            Equal(false, r.Waiting);
            var pause = new ScanPause();
            pause.Schedule(0, 5);
            Equal(true, pause.TakeDue(903020));
        });
        check("A manual restart gets a fresh allowance after the cap", () =>
        {
            var r = new ScanRetry();
            r.Started(0);
            for (int i = 0; i < 3; i++)
            {
                r.Stopped(i * 40000, new(2), true, false);
                Equal(true, r.TakeDue(i * 40000 + 30000));
            }
            r.Stopped(150000, new(2), true, false);
            Equal(true, r.Exhausted);
            r.Cancel();
            r.Started(150100);
            r.Stopped(155000, new(2), true, false);
            Equal(false, r.Exhausted);
            Equal(0, r.Attempts);
            Equal(true, r.Waiting);
        });
    }
}
