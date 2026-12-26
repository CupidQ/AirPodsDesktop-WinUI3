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
    }
}
