using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace AirPodsDesktop.Services;

internal static class WindowsTimeline
{
    public static MediaTimeline Read(Session? session)
    {
        if (session == null) return default;
        var line = session.GetTimelineProperties();
        if (line == null) return default;
        var info = session.GetPlaybackInfo();
        bool seek = info?.Controls?.IsPlaybackPositionEnabled == true;
        return MediaTimeline.Read(line.StartTime, line.EndTime, line.Position,
            seek ? line.MinSeekTime : default, seek ? line.MaxSeekTime : default,
            info?.PlaybackStatus == Status.Playing, info?.PlaybackRate, line.LastUpdatedTime, DateTimeOffset.UtcNow);
    }
}
