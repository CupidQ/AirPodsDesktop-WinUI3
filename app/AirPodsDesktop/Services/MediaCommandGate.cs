using System.Runtime.CompilerServices;

namespace AirPodsDesktop.Services;

internal enum MediaResult { Accepted, Rejected, Busy, TimedOut, Unavailable }

/// <summary>One operation per actual Windows session, shared by all controls. No delayed double-toggles.</summary>
internal sealed class MediaCommandGate
{
    private sealed class Slot { public int Active; }
    private readonly ConditionalWeakTable<object, Slot> _sessions = new();

    public async Task<MediaResult> RunAsync(object target, Func<Task<bool>> command)
    {
        var slot = _sessions.GetValue(target, _ => new Slot());
        if (Interlocked.Exchange(ref slot.Active, 1) != 0) return MediaResult.Busy;
        try { return await command() ? MediaResult.Accepted : MediaResult.Rejected; }
        finally { Volatile.Write(ref slot.Active, 0); }
    }
}
