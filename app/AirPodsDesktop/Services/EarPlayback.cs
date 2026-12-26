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
    private object? _paused;
    private int _generation;

    private long _pausedAt;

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
            if (ReferenceEquals(paused, player.Identity) && Environment.TickCount64 - _pausedAt <= 120_000 && player.Paused)
                await player.SendAsync(PlayerCommand.Play);
        }
        else if (player.Playing && await player.SendAsync(PlayerCommand.Pause) && generation == _generation)
        {
            _paused = player.Identity;
            _pausedAt = Environment.TickCount64;
        }
    }
}
