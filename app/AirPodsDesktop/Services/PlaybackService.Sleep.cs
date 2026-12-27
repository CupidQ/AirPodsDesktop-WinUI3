namespace AirPodsDesktop.Services;

internal sealed partial class PlaybackService
{
    // Keep the session itself, never a track name, cover or application identifier.
    public async Task<object?> CaptureTargetAsync()
    {
#if APD_PAGE_PROBE
        return await Task.FromResult<object?>(this);
#else
        try { return await CurrentAsync(); }
        catch (Exception) { return null; }
#endif
    }

    public Task<string> CompleteSleepAsync(SleepPlan plan, long now, Func<bool> valid) =>
        plan.FinishAsync(now, CurrentPlayerAsync, valid, _commands, InvalidateAutomatic);

    private async Task<IPlayer?> CurrentPlayerAsync()
    {
#if APD_PAGE_PROBE
        return await Task.FromResult<IPlayer?>(null);
#else
        return await CurrentAsync() is { } source ? new Player(source) : null;
#endif
    }
}
