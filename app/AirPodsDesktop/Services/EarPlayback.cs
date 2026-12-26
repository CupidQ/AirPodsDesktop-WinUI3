namespace AirPodsDesktop.Services;

internal enum PlayerCommand { Forward, Rewind, Next, Previous, Toggle, Play, Pause }

internal interface IPlayer
{
    object Identity { get; }
    bool Playing { get; }
    bool Paused { get; }
    Task<bool> SendAsync(PlayerCommand command);
}

// Only the session we successfully paused may resume. Never start playback on discovery.
internal sealed class EarPlayback
{
    private readonly Func<long> _milliseconds;
    public EarPlayback(Func<long>? milliseconds = null) =>
        _milliseconds = milliseconds ?? (() => Environment.TickCount64);
    private object? _paused;
    private int _generation;

    private long _pausedAt;

    public void ExternalPlayback(object session, bool paused)
    {
        if (_paused != null && (!ReferenceEquals(_paused, session) || !paused)) Reset();
    }

    public void Reset()
    {
        _generation++;
        _paused = null;
    }

    public async Task ApplyAsync(bool worn, IPlayer? player)
    {
        var generation = _generation;
        var paused = _paused;
        _paused = null;
        if (player == null) return;
        if (worn)
        {
            if (ReferenceEquals(paused, player.Identity) && _milliseconds() - _pausedAt is >= 0 and <= 120_000 && player.Paused)
                await player.SendAsync(PlayerCommand.Play);
        }
        else if (player.Playing && await player.SendAsync(PlayerCommand.Pause) && generation == _generation)
        {
            _paused = player.Identity;
            _pausedAt = _milliseconds();
        }
    }
}
