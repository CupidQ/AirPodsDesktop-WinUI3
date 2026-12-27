using Serilog;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace AirPodsDesktop.Services;

internal sealed partial class PlaybackService
{
    private int _trackId;
    public event Action? TrackInvalidated;

    private void TrackUpdated()
    {
        _trackId++;
        InvalidateAutomatic();
        TrackInvalidated?.Invoke();
    }

    private int _listenerId;
    private Session? _observed;
    private Microsoft.UI.Dispatching.DispatcherQueue? _dispatcher;
    private Action<bool>? _indicator;

    public async void Listen(Microsoft.UI.Dispatching.DispatcherQueue dispatcher, Action<bool> indicator)
    {
        StopListening();
        int id = _listenerId;
        _dispatcher = dispatcher;
        _indicator = indicator;
        try
        {
            await CurrentAsync();
            if (id != _listenerId || _dispatcher == null || _manager == null) return;
            _manager.CurrentSessionChanged += SessionChanged;
            UpdateIndicator();
        }
        catch (Exception ex) { Log.Warning(ex, "Media status unavailable"); }
    }

    private void SessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
        => _dispatcher?.TryEnqueue(() =>
        {
            if (_dispatcher == null || !ReferenceEquals(_manager, sender)) return;
            UpdateIndicator();
        });

    private void PlaybackChanged(Session sender, PlaybackInfoChangedEventArgs args)
        => _dispatcher?.TryEnqueue(() =>
        {
            if (ReferenceEquals(sender, _observed)) UpdateIndicator();
        });

    // The change notification is sufficient. Never open metadata or artwork for ear detection.
    private void TrackChanged(Session sender, MediaPropertiesChangedEventArgs args)
        => _dispatcher?.TryEnqueue(() =>
        {
            if (ReferenceEquals(sender, _observed)) TrackUpdated();
        });

    private void UpdateIndicator()
    {
        if (_dispatcher == null) return;
        try
        {
            var session = _manager?.GetCurrentSession();
            if (!ReferenceEquals(_observed, session))
            {
                DetachObserved();
                if (session != null)
                {
                    session.PlaybackInfoChanged += PlaybackChanged;
                    try { session.MediaPropertiesChanged += TrackChanged; }
                    catch
                    {
                        session.PlaybackInfoChanged -= PlaybackChanged;
                        throw;
                    }
                    _observed = session;
                }
                TrackUpdated();
            }
            var status = session?.GetPlaybackInfo()?.PlaybackStatus;
            if (session != null) _ears.ExternalPlayback(session, status == Status.Paused);
            _indicator?.Invoke(status == Status.Playing);
        }
        catch (Exception ex)
        {
            InvalidateAutomatic();
            DetachObserved();
            _indicator?.Invoke(false);
            Log.Warning(ex, "Unable to read playback state");
        }
    }

    public void StopListening()
    {
        _listenerId++;
        _dispatcher = null;
        _indicator = null;
        if (_manager != null)
        {
            try { _manager.CurrentSessionChanged -= SessionChanged; }
            catch (Exception ex) { Log.Debug(ex, "Media manager closed"); }
        }
        DetachObserved();
    }

    private void DetachObserved()
    {
        var old = _observed;
        _observed = null;
        if (old == null) return;
        try { old.PlaybackInfoChanged -= PlaybackChanged; }
        catch (Exception ex) { Log.Debug(ex, "Media player closed"); }
        try { old.MediaPropertiesChanged -= TrackChanged; }
        catch (Exception ex) { Log.Debug(ex, "Media metadata source closed"); }
    }
}
