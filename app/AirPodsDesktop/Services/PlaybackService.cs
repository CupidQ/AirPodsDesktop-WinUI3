using Serilog;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace AirPodsDesktop.Services;

internal sealed class PlaybackService
{
    private sealed class Player(Session session) : IPlayer
    {
        public object Identity => session;
        public bool Playing => session.GetPlaybackInfo()?.PlaybackStatus == Status.Playing;
        public bool Paused => session.GetPlaybackInfo()?.PlaybackStatus == Status.Paused;
        public (TimeSpan Position, TimeSpan Duration) Progress()
        {
            var line = session.GetTimelineProperties();
            if (line == null || line.EndTime <= line.StartTime) return default;
            var elapsed = DateTimeOffset.UtcNow - line.LastUpdatedTime;
            var position = line.Position - line.StartTime;
            if (Playing && line.LastUpdatedTime != default && elapsed > TimeSpan.Zero)
                position += elapsed * (session.GetPlaybackInfo().PlaybackRate ?? 1);
            var length = line.EndTime - line.StartTime;
            return (TimeSpan.FromTicks(Math.Clamp(position.Ticks, 0, length.Ticks)), length);
        }

        private async Task<bool> SeekAsync(int seconds)
        {
            var line = session.GetTimelineProperties();
            if (line == null || line.MaxSeekTime <= line.MinSeekTime ||
                !session.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled) return false;
            var position = line.StartTime + Progress().Position;
            var target = Math.Clamp((position + TimeSpan.FromSeconds(seconds)).Ticks, line.MinSeekTime.Ticks, line.MaxSeekTime.Ticks);
            return await session.TryChangePlaybackPositionAsync(target);
        }

        public async Task<bool> SendAsync(PlayerCommand command) => command switch
        {
            PlayerCommand.Play => await session.TryPlayAsync(),
            PlayerCommand.Pause => await session.TryPauseAsync(),
            PlayerCommand.Toggle => await session.TryTogglePlayPauseAsync(),
            PlayerCommand.Previous => await session.TrySkipPreviousAsync(),
            PlayerCommand.Next => await session.TrySkipNextAsync(),
            PlayerCommand.Rewind => await SeekAsync(-15),
            PlayerCommand.Forward => await SeekAsync(15),
            _ => false
        };
    }

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly EarPlayback _ears = new();
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private bool? _worn;
    private uint? _model;
    private int _revision;

    private async Task<Session?> CurrentAsync()
    {
        _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        return _manager.GetCurrentSession();
    }

    public void Reset()
    {
        _revision++;
        _worn = null;
        _ears.Reset();
    }

    public void Observe(DeviceInfo? state, bool enabled)
    {
        if (!enabled || state == null) { Reset(); return; }
        if (_model != state.Model) { Reset(); _model = state.Model; }
        bool worn = App.Options.SingleEar ? state.IsAnyInEar : state.IsBothInEar;
        if (_worn == worn) return;
        var previous = _worn;
        _worn = worn;
        if (previous.HasValue) _ = ChangeAsync(worn, ++_revision);
    }

    private async Task ChangeAsync(bool worn, int revision)
    {
        await Task.Delay(Math.Clamp(App.Options.DelayMs, 250, 1500));
        if (revision != _revision) return;
        await _gate.WaitAsync();
        try
        {
            if (revision != _revision) return;
            if (worn && App.Options.PauseOnly) { _ears.Reset(); return; }
            var session = await CurrentAsync();
            if (revision == _revision) await _ears.ApplyAsync(worn, session == null ? null : new Player(session));
        }
        catch (Exception error) { _ears.Reset(); Log.Warning(error, "Automatic playback failed"); }
        finally { _gate.Release(); }
    }

    public event Action<string>? Notice;

    public async Task SendAsync(PlayerCommand command)
    {
        _revision++;
        _ears.Reset();
        await _gate.WaitAsync();
        try
        {
            var session = await CurrentAsync();
            if (session == null) Notice?.Invoke("没有可控制的播放器，请先在支持系统媒体控制的应用中播放。");
            else if (!await new Player(session).SendAsync(command)) Notice?.Invoke("播放器未接受此操作。");
            else Notice?.Invoke("");
        }
        catch (Exception error) { Log.Warning(error, "Playback failed"); Notice?.Invoke("无法控制播放器，请检查播放状态。"); }
        finally { _gate.Release(); }
    }

    public async Task<(string Title, string Artist)> DescribeAsync()
    {
        try
        {
            var session = await CurrentAsync();
            if (session == null) return ("暂无播放内容", "请先打开播放器");
            var info = await session.TryGetMediaPropertiesAsync();
            return (string.IsNullOrWhiteSpace(info?.Title) ? "未提供标题" : info.Title, info?.Artist ?? "");
        }
        catch { return ("无法获取媒体信息", "请检查播放器"); }
    }

    public async Task<(TimeSpan Position, TimeSpan Duration)> ProgressAsync()
    {
        try { return await CurrentAsync() is { } session ? new Player(session).Progress() : default; }
        catch { return default; }
    }

    private Session? _observed;
    private Microsoft.UI.Dispatching.DispatcherQueue? _dispatcher;
    private Action<bool>? _indicator;

    public async void Listen(Microsoft.UI.Dispatching.DispatcherQueue dispatcher, Action<bool> indicator)
    {
        _dispatcher = dispatcher;
        _indicator = indicator;
        try
        {
            await CurrentAsync();
            if (_dispatcher == null || _manager == null) return;
            _manager.CurrentSessionChanged += SessionChanged;
            UpdateIndicator();
        }
        catch (Exception ex) { Log.Warning(ex, "Media status unavailable"); }
    }

    private void SessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
        => _dispatcher?.TryEnqueue(() => { Reset(); UpdateIndicator(); });

    private void PlaybackChanged(Session sender, PlaybackInfoChangedEventArgs args)
        => _dispatcher?.TryEnqueue(UpdateIndicator);

    private void UpdateIndicator()
    {
        if (_dispatcher == null) return;
        try
        {
            var session = _manager?.GetCurrentSession();
            if (!ReferenceEquals(_observed, session))
            {
                if (_observed != null) _observed.PlaybackInfoChanged -= PlaybackChanged;
                _observed = session;
                if (session != null) session.PlaybackInfoChanged += PlaybackChanged;
            }
            _indicator?.Invoke(session?.GetPlaybackInfo()?.PlaybackStatus == Status.Playing);
        }
        catch (Exception ex) { Log.Warning(ex, "Unable to read playback state"); }
    }

    public void StopListening()
    {
        _dispatcher = null;
        _indicator = null;
        try
        {
            if (_manager != null) _manager.CurrentSessionChanged -= SessionChanged;
            if (_observed != null) _observed.PlaybackInfoChanged -= PlaybackChanged;
        }
        catch (Exception ex) { Log.Warning(ex, "Media session closed"); }
    }
}
