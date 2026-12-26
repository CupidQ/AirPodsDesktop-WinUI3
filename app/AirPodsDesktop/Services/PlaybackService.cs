using Serilog;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace AirPodsDesktop.Services;

internal sealed partial class PlaybackService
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
            PlayerCommand.Toggle => await ToggleAsync(session),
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
        InvalidateAutomatic();
        _worn = null;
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
            if (!ReferenceEquals(_observed, session) || !ReferenceEquals(_manager?.GetCurrentSession(), session)) { _ears.Reset(); return; }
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

    private int _noticeId;
    public event Action<string>? Notice;

    public async Task SendAsync(PlayerCommand command)
    {
        int id = ++_noticeId;
        InvalidateAutomatic();
        try
        {
            var session = await CurrentAsync();
            if (id != _noticeId) return;
            if (session == null) { Notice?.Invoke("请先在支持系统媒体控制的应用中播放。"); return; }
            var result = await _commands.RunAsync(session, () => new Player(session).SendAsync(command));
            if (id == _noticeId) Notice?.Invoke(MediaCommandGate.Describe(result));
        }
        catch (Exception error)
        {
            Log.Warning(error, "Playback failed");
            if (id == _noticeId) Notice?.Invoke(MediaCommandGate.Describe(MediaResult.Unavailable));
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

    public async Task<(string Title, string Artist)> DescribeAsync(bool reveal = false)
    {
        int privacy = App.Media.Version;
        if (!App.Media.CanShow(privacy, reveal)) return ("", "");
        try
        {
            var session = await CurrentAsync();
            if (session == null) return ("暂无播放内容", "请先打开播放器");
            if (!App.Media.CanShow(privacy, reveal)) return ("", "");
            var info = await session.TryGetMediaPropertiesAsync();
            if (!App.Media.CanShow(privacy, reveal)) return ("", "");
            return (string.IsNullOrWhiteSpace(info?.Title) ? "未提供标题" : info.Title, info?.Artist ?? "");
        }
        catch { return ("无法获取媒体信息", "请检查播放器"); }
    }

    public async Task<(TimeSpan Position, TimeSpan Duration)> ProgressAsync()
    {
        try { return await CurrentAsync() is { } session ? new Player(session).Progress() : default; }
        catch { return default; }
    }

    internal static async Task<bool> ToggleAsync(Session session)
    {
        var info = session.GetPlaybackInfo();
        if (info?.Controls is not { } controls) return false;
        var action = MediaCommandGate.ResolveToggle(info.PlaybackStatus == Status.Playing, controls.IsPlayEnabled,
            controls.IsPauseEnabled, controls.IsPlayPauseToggleEnabled);
        return action switch
        {
            PlayerCommand.Play => await session.TryPlayAsync(),
            PlayerCommand.Pause => await session.TryPauseAsync(),
            PlayerCommand.Toggle => await session.TryTogglePlayPauseAsync(),
            _ => false
        };
    }
}
