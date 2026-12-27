using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class MediaGateTests
{
    public static void Run(Action<string, Action> check)
    {
        check("An in-flight toggle cannot be replayed; unrelated sessions remain available", () =>
        {
            var gate = new MediaCommandGate();
            var player = new object();
            var held = new TaskCompletionSource<bool>();
            var first = gate.RunAsync(player, () => held.Task);
            Equal(MediaResult.Busy, gate.RunAsync(player, () => throw new Exception("duplicate")).Result);
            Equal(MediaResult.Accepted, gate.RunAsync(new object(), () => Task.FromResult(true)).Result);
            held.SetResult(true);
            Equal(MediaResult.Accepted, first.Result);
            Equal(MediaResult.Rejected, gate.RunAsync(player, () => Task.FromResult(false)).Result);
        });
        check("Timeout never releases a hung player early or submits a duplicate", () =>
        {
            var gate = new MediaCommandGate(TimeSpan.FromMilliseconds(25));
            var player = new object();
            var held = new TaskCompletionSource<bool>();
            Equal(MediaResult.TimedOut, gate.RunAsync(player, () => held.Task).Result);
            Equal(MediaResult.Busy, gate.RunAsync(player, () => throw new Exception("duplicate")).Result);
            held.SetResult(false);
            Equal(MediaResult.Accepted, gate.RunAsync(player, () => Task.FromResult(true)).Result);
            Equal(MediaResult.Unavailable, gate.RunAsync(player, () => throw new IOException()).Result);
            Equal(MediaResult.Accepted, gate.RunAsync(player, () => Task.FromResult(true)).Result);
        });
        check("Every unsuccessful result has user-facing feedback without exception details", () =>
        {
            foreach (var state in Enum.GetValues<MediaResult>())
                Equal(state == MediaResult.Accepted, string.IsNullOrWhiteSpace(MediaCommandGate.Describe(state)));
        });
        check("Resume belongs to one accepted pause for up to two minutes", () =>
        {
            foreach (long age in new[] { -10L, 0L, 119999L, 120000L, 120001L })
            {
                long ms = 10;
                var policy = new EarPlayback(() => ms);
                var p = new FakePlayer { Playing = true };
                policy.ApplyAsync(false, p).Wait();
                ms += age;
                policy.ApplyAsync(true, p).Wait();
                policy.ApplyAsync(true, p).Wait();
                Equal(age >= 0 && age <= 120000 ? 2 : 1, p.Commands.Count);
            }
        });
        check("External playback cancels a later automatic resume on the same player", () =>
        {
            var policy = new EarPlayback();
            var p = new FakePlayer { Playing = true };
            policy.ApplyAsync(false, p).Wait();
            policy.ExternalPlayback(p, true);
            policy.ExternalPlayback(p, false);
            policy.ExternalPlayback(p, true);
            policy.ApplyAsync(true, p).Wait();
            Equal(1, p.Commands.Count);
        });
        check("Choose an explicit operation where available, support toggle-only media apps", () =>
        {
            Equal(PlayerCommand.Toggle, MediaCommandGate.ResolveToggle(true, false, false, true)!.Value);
            Equal(PlayerCommand.Pause, MediaCommandGate.ResolveToggle(true, true, true, true)!.Value);
            Equal(PlayerCommand.Play, MediaCommandGate.ResolveToggle(false, true, true, false)!.Value);
            Equal(false, MediaCommandGate.ResolveToggle(false, false, true, false).HasValue);
            Equal(false, MediaCommandGate.ResolveToggle(true, true, false, false).HasValue);
        });
        check("A reset during an outstanding pause cannot recreate automatic permission", () =>
        {
            var policy = new EarPlayback();
            var player = new DelayedPause();
            var attempt = policy.ApplyAsync(false, player);
            policy.Reset();
            player.Finish.SetResult(true);
            attempt.Wait();
            policy.ApplyAsync(true, player).Wait();
            Equal(0, player.Starts);
        });
    }

    private sealed class DelayedPause : IPlayer
    {
        public object Identity => this;
        public TaskCompletionSource<bool> Finish { get; } = new();
        public int Starts { get; private set; }
        public bool Playing => !Finish.Task.IsCompleted;
        public bool Paused => !Playing;
        public Task<bool> SendAsync(PlayerCommand command)
        {
            if (command == PlayerCommand.Play) { Starts++; return Task.FromResult(true); }
            return Finish.Task;
        }
    }
}
