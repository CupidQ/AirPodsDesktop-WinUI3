using System.Runtime.CompilerServices;

namespace AirPodsDesktop.Services;

internal enum MediaResult { Accepted, Rejected, Busy, TimedOut, Unavailable }

/// <summary>One operation per actual Windows session, shared by all controls. No delayed double-toggles.</summary>
internal sealed class MediaCommandGate
{
    private sealed class Slot { public int Active; }
    private readonly ConditionalWeakTable<object, Slot> _sessions = new();

    private readonly TimeSpan _timeout;
    public MediaCommandGate(TimeSpan? timeout = null) => _timeout = timeout ?? TimeSpan.FromSeconds(6);

    public async Task<MediaResult> RunAsync(object target, Func<Task<bool>> command)
    {
        var slot = _sessions.GetValue(target, _ => new Slot());
        if (Interlocked.Exchange(ref slot.Active, 1) != 0) return MediaResult.Busy;
        try { return await ExecuteAsync(slot, command).WaitAsync(_timeout); }
        catch (TimeoutException) { return MediaResult.TimedOut; }
    }

    // A timeout ends the UI wait, not the OS operation. Keep the slot until the actual command returns.
    private static async Task<MediaResult> ExecuteAsync(Slot slot, Func<Task<bool>> command)
    {
        try { return await command() ? MediaResult.Accepted : MediaResult.Rejected; }
        catch (Exception) { return MediaResult.Unavailable; }
        finally { Volatile.Write(ref slot.Active, 0); }
    }
}
