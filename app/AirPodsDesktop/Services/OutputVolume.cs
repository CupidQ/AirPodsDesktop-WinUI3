namespace AirPodsDesktop.Services;

internal sealed record OutputStamp(string Id, float Scalar, bool Muted, string? Session = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public int Level => Math.Clamp((int)Math.Round(Scalar * 100), 0, 100);
    public override string ToString() => $"{Level}% · {(Muted ? "静音" : "有声")}";
}

internal sealed record OutputDevice(OutputStamp Stamp, string Name, uint? Channels = null, uint? Steps = null)
{
    public string Capabilities => string.Join(" · ", new[]
    {
        Channels switch { 1 => "单声道", 2 => "双声道", > 2 => $"{Channels} 声道", _ => null },
        Steps > 0 ? $"设备支持 {Steps} 档音量" : null
    }.Where(text => text != null));
}
internal sealed record OutputReply(OutputDevice? Device, string? Error);
internal sealed record OutputRequest(int Role, OutputStamp? Expected = null, int? Level = null, bool? Mute = null, OutputStamp? Master = null)
{
    public bool Application => Expected?.Session != null;
}

internal sealed class OutputVolume(Func<OutputRequest, OutputReply> send, Func<byte, MixerReply>? list = null,
    TimeSpan? timeout = null)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(6);

    public Task<(MixerChoice[] Items, string? Error)> ListAsync(int role, CancellationToken token)
    {
        if (list == null || role is not (0 or 1))
            return Task.FromResult<(MixerChoice[], string?)>(([], "无法打开应用混音器。"));
        return RunAsync<(MixerChoice[], string?)>(() =>
        {
            var reply = list((byte)role);
            return (SessionMixer.Choices(reply.Sessions, SessionMixer.ProcessName), reply.Error);
        }, error => ([], error), token);
    }

    public Task<OutputReply> ExecuteAsync(OutputRequest request, CancellationToken cancellation = default) =>
        RunAsync(() => send(request), error => new OutputReply(null, error), cancellation, request.Expected != null);

    private async Task<T> RunAsync<T>(Func<T> operation, Func<string, T> error,
        CancellationToken cancellation, bool editing = false)
    {
        cancellation.ThrowIfCancellationRequested();
        if (!await _gate.WaitAsync(_timeout, cancellation))
            return error("上一个音频操作仍在进行，本次请求未发送。");

        using var pending = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var token = pending.Token;
        // Hold the gate until the driver actually returns, even after the flyout closes.
        // The work item must always run its finally block, including pre-dispatch cancellation.
        var task = Task.Run(() =>
        {
            try
            {
                token.ThrowIfCancellationRequested();
                return operation();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { return error("无法访问音频输出，请打开 Windows 声音设置检查设备。"); }
            finally { _gate.Release(); }
        });
        try { return await task.WaitAsync(_timeout, cancellation); }
        catch (TimeoutException)
        {
            pending.Cancel();
            return error(editing ? "音量调整仍未确认，请先核对 Windows 音量，避免重复提交。" :
                "音频服务响应超时，请稍后刷新。");
        }
    }
}

internal static class VolumeSafety
{
    public static bool Valid(OutputStamp? stamp) =>
        stamp != null && !string.IsNullOrWhiteSpace(stamp.Id) && stamp.Scalar is >= 0 and <= 1 &&
        (stamp.Session == null || !string.IsNullOrWhiteSpace(stamp.Session));

    public static bool SameTarget(OutputStamp? expected, OutputStamp? actual) =>
        actual != null && Valid(actual) &&
        (expected == null ? actual.Session == null : expected.Id == actual.Id && expected.Session == actual.Session);

    public static bool NeedsMaster(OutputStamp app, int candidate, bool unmuting) =>
        app.Session != null && (unmuting || candidate > app.Level);

    public static bool MatchesMaster(OutputStamp? master, OutputStamp app) =>
        master is { Session: null } && Valid(master) && master.Id == app.Id;

    public static bool NeedsConfirmation(OutputStamp device, int candidate, bool unmuting = false)
    {
        int increase = candidate - device.Level;
        return (unmuting && device.Muted && device.Level >= 80) ||
            increase >= 20 || (candidate >= 80 && increase > 0);
    }
}

internal sealed record VolumeUndo(int Role, OutputStamp Applied, int Previous)
{
    public bool ValidFor(int role, OutputStamp current) => Role == role && Applied == current;
}
