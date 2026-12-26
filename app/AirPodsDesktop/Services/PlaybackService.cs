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
            var line = WindowsTimeline.Read(session);
            return (line.Position, line.Duration);
        }

        private async Task<bool> SeekAsync(int seconds)
        {
            var target = WindowsTimeline.Read(session).SeekBy(TimeSpan.FromSeconds(seconds));
            return target.HasValue && await session.TryChangePlaybackPositionAsync(target.Value);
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

    private readonly MediaCommandGate _commands = new();
    private readonly EarPlayback _ears = new();
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private Task<GlobalSystemMediaTransportControlsSessionManager>? _pendingManager;
    private bool? _worn;
    private uint? _model;
    private int _revision;

    private async Task<Session?> CurrentAsync()
    {
        if (_manager == null)
        {
            var pending = _pendingManager ??= GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask();
            try { _manager = await pending.WaitAsync(TimeSpan.FromSeconds(6)); }
            finally { if (ReferenceEquals(_pendingManager, pending)) _pendingManager = null; }
        }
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
        try
        {
            if (worn && App.Options.PauseOnly) { _ears.Reset(); return; }
            var session = await CurrentAsync();
            if (revision != _revision) return;
            if (session == null) { _ears.Reset(); return; }
            await Task.Delay(Math.Clamp(App.Options.DelayMs, 250, 1500));
            if (revision != _revision) return;
            if (!ReferenceEquals(_manager?.GetCurrentSession(), session)) { _ears.Reset(); return; }
            var result = await _commands.RunAsync(session, async () =>
            {
                await _ears.ApplyAsync(worn, new Player(session));
                return true;
            });
            if (result != MediaResult.Accepted && revision == _revision) _ears.Reset();
        }
        catch (Exception error)
        {
            if (revision == _revision) _ears.Reset();
            Log.Warning(error, "Automatic playback failed");
        }
    }

    public event Action<string>? Notice;

    public async Task SendAsync(PlayerCommand command)
    {
        InvalidateAutomatic();
        try
        {
            var session = await CurrentAsync();
            if (session == null) { Notice?.Invoke("请先在支持系统媒体控制的应用中播放。"); return; }
            var result = await _commands.RunAsync(session, () => new Player(session).SendAsync(command));
            Notice?.Invoke(MediaCommandGate.Describe(result));
        }
        catch (Exception error)
        {
            Log.Warning(error, "Playback failed");
            Notice?.Invoke(MediaCommandGate.Describe(MediaResult.Unavailable));
        }
    }

    public Task<MediaResult> SendSelectedAsync(object session, Func<Task<bool>> send)
    {
        InvalidateAutomatic();
        return _commands.RunAsync(session, send);
    }

    private void InvalidateAutomatic()
    {
        _revision++;
        _ears.Reset();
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
            var status = session?.GetPlaybackInfo()?.PlaybackStatus;
            if (session != null) _ears.ExternalPlayback(session, status == Status.Paused);
            _indicator?.Invoke(status == Status.Playing);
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
