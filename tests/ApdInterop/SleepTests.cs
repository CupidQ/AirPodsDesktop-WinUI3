using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class SleepTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Monotonic sleep countdown rounds up without showing zero too early", () =>
        {
            var plan = SleepPlan.Start(2, 1507, null);
            Equal("2:00", plan.Clock(1508));
            Equal("0:01", plan.Clock(121506));
            Equal("0:00", plan.Clock(121507));
            Equal(TimeSpan.FromMinutes(180), SleepPlan.Start(181, 100, null).Remaining(100));
        });
        check("Extensions retain the original player and fractional seconds and cannot revive an elapsed timer", () =>
        {
            var target = new object();
            var plan = SleepPlan.Start(4, 0, target);
            Equal(TimeSpan.FromMilliseconds(539650), plan.Adjust(5, 350).Remaining(350));
            Equal(TimeSpan.FromSeconds(1), plan.Adjust(-5, 350).Remaining(350));
            Equal(target, plan.Adjust(5, 350).Target!);
            Equal(plan, plan.Adjust(1, 240000));
        });
        check("A changed playback source is never paused by a timer pinned to the old player", () =>
        {
            var original = new FakePlayer { Playing = true };
            var next = new FakePlayer { Playing = true };
            var plan = SleepPlan.Start(1, 0, original);
            bool reset = false;
            var text = plan.FinishAsync(61000, () => Task.FromResult<IPlayer?>(next), () => true, new(), () => reset = true).GetAwaiter().GetResult();
            Equal(true, text.Contains("切换"));
            Equal(false, reset);
            Equal(0, next.Commands.Count);
        });
        check("A sleeping machine never sends a stale command and a cancelled request stops before sending", () =>
        {
            var player = new FakePlayer { Playing = true };
            var plan = SleepPlan.Start(1, 0, player);
            var active = true;
            Task<IPlayer?> Lookup() { active = false; return Task.FromResult<IPlayer?>(player); }
            string Run(long now) => plan.FinishAsync(now, Lookup, () => active, new(), () => { }).GetAwaiter().GetResult();
            Equal(true, Run(120000).Contains("已过"));
            Equal(true, active);
            Equal("", Run(60000));
            Equal(false, active);
            Equal(0, player.Commands.Count);
        });
        check("An ear pause cannot resume playback after the sleep timer expires", () =>
        {
            var player = new FakePlayer();
            bool reset = false;
            var plan = SleepPlan.Start(1, 0, player);
            var text = plan.FinishAsync(60000, () => Task.FromResult<IPlayer?>(player), () => true, new(), () => reset = true).GetAwaiter().GetResult();
            Equal("", text);
            Equal(true, reset);
            Equal(0, player.Commands.Count);
        });
        check("The explicit follow mode sends only Pause and handles rejection without toggle fallback", () =>
        {
            var player = new FakePlayer { Playing = true, Accept = false };
            var plan = SleepPlan.Start(1, 0, null);
            string Run() => plan.FinishAsync(60001, () => Task.FromResult<IPlayer?>(player), () => true, new(), () => { }).GetAwaiter().GetResult();
            Equal(true, Run().Contains("未接受"));
            Equal(PlayerCommand.Pause, player.Commands.Single());
            player.Accept = true;
            Equal("", Run());
            Equal(false, player.Playing);
        });
        check("A pending transport command prevents an automatic sleep pause from queuing behind it", () =>
        {
            var player = new FakePlayer { Playing = true };
            var gate = new MediaCommandGate();
            var slow = new TaskCompletionSource<bool>();
            var pending = gate.RunAsync(player, () => slow.Task);
            var plan = SleepPlan.Start(3, 0, player);
            var notice = plan.FinishAsync(180050, () => Task.FromResult<IPlayer?>(player), () => true, gate, () => { }).GetAwaiter().GetResult();
            Equal(0, player.Commands.Count);
            Equal(MediaCommandGate.Describe(MediaResult.Busy), notice);
            slow.SetResult(true);
            Equal(MediaResult.Accepted, pending.GetAwaiter().GetResult());
        });
        check("An out-of-order lookup never replaces an explicit manual cancellation", () =>
        {
            var player = new FakePlayer { Playing = true };
            var source = new TaskCompletionSource<IPlayer?>();
            var plan = SleepPlan.Start(1, 0, player);
            bool valid = true;
            var result = plan.FinishAsync(60700, () => source.Task, () => valid, new(), () => { });
            valid = false;
            source.SetResult(player);
            Equal("", result.GetAwaiter().GetResult());
            Equal(0, player.Commands.Count);
        });
    }
}
