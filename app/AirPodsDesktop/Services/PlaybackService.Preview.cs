using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace AirPodsDesktop.Services;

internal sealed partial class PlaybackService
{
    public async Task<MediaFrame?> PreviewAsync(MediaPreview cache, bool reveal = false)
    {
        int privacy = App.Media.Version, version = cache.Version;
        bool Open() => cache.Version == version && App.Media.CanShow(privacy, reveal);
        if (!Open()) return null;
#if APD_PAGE_PROBE
        return await Task.FromResult(PreviewFixture);
#else
        try
        {
            var source = await CurrentAsync();
            if (!Open()) return null;
            if (source == null) { cache.Clear(); return MediaFrame.Missing; }
            int track = _trackId;
            bool Current() => Open() && track == _trackId && ReferenceEquals(source, _manager?.GetCurrentSession());
            var caption = await cache.ReadAsync(source, track, ReferenceEquals(source, _observed), async token =>
            {
                var details = await source.TryGetMediaPropertiesAsync().AsTask(token);
                return MediaCaption.From(details?.Title, details?.Artist);
            }, Current);
            if (caption == null || !Current()) return null;
            var info = source.GetPlaybackInfo();
            var time = WindowsTimeline.Read(source, info);
            bool playing = info?.PlaybackStatus == Status.Playing;
            PreviewControls? actions = info?.Controls is { } controls ? new(controls.IsPreviousEnabled,
                MediaCommandGate.ResolveToggle(playing, controls.IsPlayEnabled, controls.IsPauseEnabled,
                    controls.IsPlayPauseToggleEnabled).HasValue, controls.IsNextEnabled) : null;
            return new(caption, time, PlaybackLabel(info?.PlaybackStatus), playing, actions);
        }
        catch { return Open() ? MediaFrame.Failed : null; }
#endif
    }

    public static string PlaybackLabel(Status? status) => status switch
    {
        Status.Playing => "正在播放",
        Status.Paused => "已暂停",
        Status.Changing => "正在切换",
        Status.Stopped => "播放已停止",
        Status.Opened => "等待播放",
        _ => "没有活动会话"
    };
}
