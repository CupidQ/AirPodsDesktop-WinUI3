namespace AirPodsDesktop.Services;

/// <summary>Serializes device operations off the WinUI thread, across page lifetimes.</summary>
public sealed class AirPodsControlService
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _closed;

    private async Task<T> RunAsync<T>(Func<T> operation, CancellationToken cancellation = default)
    {
        await _gate.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                cancellation.ThrowIfCancellationRequested();
                ObjectDisposedException.ThrowIf(Volatile.Read(ref _closed) != 0, this);
                return operation();
            }, cancellation).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    public Task<ControlDevices> ListDevicesAsync(CancellationToken cancellation = default)
        => RunAsync(Native.ControlListDevices, cancellation);
    public Task<ControlSnapshot> StateAsync(CancellationToken cancellation = default)
        => RunAsync(Native.ControlState, cancellation);
    public Task<ControlResult> ConnectAsync(string path, CancellationToken cancellation = default)
        => RunAsync(() => Native.ControlConnect(path), cancellation);
    public Task<ControlResult> DisconnectAsync(CancellationToken cancellation = default)
        => RunAsync(Native.ControlDisconnect, cancellation);
    internal Task<ControlResult> SetAsync(ControlIntent intent, CancellationToken cancellation)
        => !intent.Allowed
            ? Task.FromResult(new ControlResult(false, "尚未确认耳机支持此项设置，请刷新后重试。"))
            : RunAsync(() => Native.ControlSetChecked(intent.Setting, intent.Value, intent.Before.Revision), cancellation);
    public Task<ControlResult> SetAsync(uint setting, uint value, CancellationToken cancellation = default)
        => RunAsync(() => Native.ControlSet(setting, value), cancellation);
    public Task<ControlResult> SetDuckAsync(bool enabled, ulong revision, CancellationToken cancellation)
        => RunAsync(() => enabled ? Native.ControlEnableDuck(revision) : Native.ControlSetDuck(false), cancellation);

    /// <summary>Finish native teardown before process exit so ducked volume is restored.</summary>
    public void Shutdown()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0) return;
        _gate.Wait();
        try
        {
            Task.Run(Native.ControlDisconnect).GetAwaiter().GetResult();
        }
        finally { _gate.Release(); }
    }
}
