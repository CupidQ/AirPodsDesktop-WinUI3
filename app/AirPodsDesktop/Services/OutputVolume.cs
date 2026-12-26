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
internal sealed record OutputRequest(int Role, OutputStamp? Expected = null, int? Level = null, bool? Mute = null)
{
    public bool Application => Expected?.Session != null;
}

internal sealed class OutputVolume(Func<OutputRequest, OutputReply> send)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<OutputReply> ExecuteAsync(OutputRequest request, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        await _gate.WaitAsync(cancellation);
        try
        {
            return await Task.Run(() => send(request), cancellation);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return new(null, "无法访问音频输出，请打开 Windows 声音设置检查设备。");
        }
        finally { _gate.Release(); }
    }
}

internal static class VolumeSafety
{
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
