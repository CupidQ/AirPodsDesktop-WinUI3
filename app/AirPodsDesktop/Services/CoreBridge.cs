using Serilog;

namespace AirPodsDesktop.Services;

/// <summary>
/// Bridges the Rust core to the UI thread. Holds the native callback alive
/// and raises C# events on the WinUI dispatcher.
/// </summary>
public sealed unsafe partial class CoreBridge : IDisposable
{
    private static CoreBridge? _instance;
    public static CoreBridge Instance => _instance ??= new CoreBridge();

    private Native.ApdEventCallback? _callback;
    private bool _startPending;
    private bool _stopPending;
    private int _filterRevision;
    private bool _started;
    private Microsoft.UI.Dispatching.DispatcherQueue? _dispatcher;

    public event EventHandler<AppSettings>? SettingsChanged;
    internal event Action? SettingsAvailabilityChanged;
    internal int SettingsIssue => Native.apd_settings_issue();
    private void Persist(Action save)
    {
        try { save(); }
        catch (IOException)
        {
            SettingsAvailabilityChanged?.Invoke();
            throw;
        }
    }


    public event EventHandler<DeviceInfo?>? StateUpdated;
    public event EventHandler<bool>? LidToggled;
    public event EventHandler<bool>? BothInEar;
    public event EventHandler? Lost;
    public event EventHandler? ScannerFailed;
    internal event Action? ScanRequested;
    internal bool Rebinding { get; private set; }
    internal bool Picking { get; private set; }

    internal void SelectSource(bool active)
    {
        if (Picking == active) return;
        App.Playback.Reset();
        Picking = active;
        Native.apd_find_nearby(active ? (byte)1 : (byte)0);
    }

    public event EventHandler? Disconnected;
    public event EventHandler<bool>? ScannerStatusChanged; // true = started
    public event EventHandler<DeviceInfo?>? LowBattery;

    public string CoreVersion { get; private set; } = "";
    internal ScanStatus ScanStatus { get; private set; }
    public bool IsScannerRunning { get; private set; }

    private CoreBridge() { }

    public void Initialize()
    {
        if (_started) return;

        // Keep the delegate alive (prevent GC of the native callback).
        _dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread()
            ?? throw new InvalidOperationException("Initialize the core on the UI thread.");
        _callback = OnNativeEvent;
        Native.apd_set_event_callback(_callback, IntPtr.Zero);
        if (Native.apd_init() != 0) throw new InvalidOperationException("Rust core initialization failed.");
        _started = true;
        CoreVersion = Native.Version();
        Log.Information("apd-core initialized, version {Version}", CoreVersion);
    }

    public void StartScanner()
    {
        if (!_started || _startPending || IsScannerRunning) return;
        var issue = SettingsIssue;
        if (issue != 0)
        {
            ScanStatus = new(issue);
            SettingsAvailabilityChanged?.Invoke();
            return;
        }
        ScanRequested?.Invoke();
        _startPending = true;
        var rc = Native.apd_start_scanner();
        if (rc != 0)
        {
            _startPending = false;
            ScanStatus = new(rc);
            ScannerFailed?.Invoke(this, EventArgs.Empty);
        }
        Log.Information("start_scanner → {Rc}", rc);
    }

    public void StopScanner()
    {
        if (_stopPending || (_started && !IsScannerRunning && !_startPending)) return;
        _stopPending = true;
        var rc = Native.apd_stop_scanner();
        Log.Information("stop_scanner → {Rc}", rc);
    }

    public void Tick() => Native.apd_tick();

    public DeviceInfo? GetState()
    {
        if (!IsScannerRunning || _stopPending) return null;
        unsafe
        {
            Native.ApdDeviceState st;
            if (Native.apd_get_state(&st) == 1)
            {
                return Convert(&st);
            }
            return null;
        }
    }

    public AppSettings GetSettings()
    {
        unsafe
        {
            Native.ApdSettings s;
            Native.apd_get_settings(&s);
            return new AppSettings(
                s.RssiMin,
                s.BoundDeviceAddress,
                s.AutomaticEarDetection != 0,
                s.LowAudioLatency != 0,
                StartupService.IsEnabled(),
                s.ShowPopupOnConnect != 0);
        }
    }

    public void SetSettings(AppSettings s)
    {
        var previous = GetSettings();
        var rebinding = previous.BoundDeviceAddress != s.BoundDeviceAddress;
        unsafe
        {
            Native.ApdSettings n = new()
            {
                RssiMin = s.RssiMin,
                BoundDeviceAddress = s.BoundDeviceAddress,
                AutomaticEarDetection = (byte)(s.AutomaticEarDetection ? 1 : 0),
                LowAudioLatency = (byte)(s.LowAudioLatency ? 1 : 0),
                AutoStart = (byte)(s.AutoStart ? 1 : 0),
                ShowPopupOnConnect = (byte)(s.ShowPopupOnConnect ? 1 : 0),
            };
            Persist(() => CoreSettings.Commit(previous.AutoStart, s.AutoStart, StartupService.Change, () => Native.apd_set_settings(n)));
        }
        PublishSettings(s, rebinding);
    }

    internal void ApplyPreview(SettingsPreview preview)
    {
        var previous = GetSettings();
        CoreSettings.Check(Native.apd_decide_settings(preview.Token, 1));
        var updated = GetSettings();
        App.Playback.Reset();
        App.ApplyTheme(GetTheme());
        if (ScanStatus.SettingsBlocked) ScanStatus = default;
        PublishSettings(updated, previous.BoundDeviceAddress != updated.BoundDeviceAddress);
        SettingsAvailabilityChanged?.Invoke();
    }

    private void PublishSettings(AppSettings settings, bool rebinding)
    {
        // Native drops any cached snapshot on rebind. Invalidate older queued work,
        // then read back the new state in case a packet already arrived.
        if (rebinding)
        {
            System.Threading.Interlocked.Increment(ref _filterRevision);
            Rebinding = true;
            try { Lost?.Invoke(this, EventArgs.Empty); }
            finally { Rebinding = false; }
            if (GetState() is { } device) StateUpdated?.Invoke(this, device);
        }
        SettingsChanged?.Invoke(this, settings);
    }

    public string GetTheme() => Native.Theme();
    public void SetTheme(string theme)
    {
        Persist(() => Native.SetTheme(theme));
        App.ApplyTheme(theme);
        SettingsChanged?.Invoke(this, GetSettings());
    }

    public void MediaPause() => _ = App.Playback.SendAsync(PlayerCommand.Pause);
    public void MediaPlay() => _ = App.Playback.SendAsync(PlayerCommand.Play);

    private static unsafe DeviceInfo Convert(Native.ApdDeviceState* st)
    {
        return Native.ConvertState(*st, ModelName(st->Model));
    }

    public static string ModelName(uint model) => model switch
    {
        1 => "AirPods 1",
        2 => "AirPods 2",
        3 => "AirPods 3",
        4 => "AirPods 4",
        5 => "AirPods 4 (ANC)",
        6 => "AirPods 5",
        7 => "AirPods Pro",
        8 => "AirPods Pro 2",
        9 => "AirPods Pro 2 (USB-C)",
        10 => "AirPods Pro 3",
        11 => "AirPods Max",
        12 => "AirPods Max (USB-C)",
        13 => "Powerbeats 3",
        14 => "BeatsX",
        15 => "BeatsSolo3",
        16 => "Beats Fit Pro",
        _ => "AirPods",
    };

    private unsafe void OnNativeEvent(uint eventId, Native.ApdDeviceState* state, int aux, IntPtr userData)
    {
        // Marshals onto the UI thread via the app's dispatcher if available.
        var info = state == null ? null : Convert(state);
        var evt = (Native.ApdEvent)eventId;
        var filterRevision = System.Threading.Volatile.Read(ref _filterRevision);

        void Raise()
        {
            if (filterRevision != _filterRevision && evt is not (Native.ApdEvent.ScannerStarted
                or Native.ApdEvent.ScannerStopped)) return;
            if ((!IsScannerRunning || _stopPending) && evt is Native.ApdEvent.StateUpdated or Native.ApdEvent.LidToggled
                or Native.ApdEvent.BothInEar or Native.ApdEvent.LowBattery) return;
            switch (evt)
            {
                case Native.ApdEvent.StateUpdated:
                    StateUpdated?.Invoke(this, info);
                    break;
                case Native.ApdEvent.LidToggled:
                    LidToggled?.Invoke(this, aux != 0);
                    break;
                case Native.ApdEvent.BothInEar:
                    BothInEar?.Invoke(this, aux != 0);
                    break;
                case Native.ApdEvent.Lost:
                    Lost?.Invoke(this, EventArgs.Empty);
                    break;
                case Native.ApdEvent.Disconnected:
                    Disconnected?.Invoke(this, EventArgs.Empty);
                    break;
                case Native.ApdEvent.ScannerStarted:
                    _startPending = false;
                    ScanStatus = default;
                    IsScannerRunning = true;
                    ScannerStatusChanged?.Invoke(this, true);
                    break;
                case Native.ApdEvent.ScannerStopped:
                    SelectSource(false);
                    _stopPending = false;
                    _startPending = false;
                    ScanStatus = new(aux);
                    IsScannerRunning = false;
                    ScannerStatusChanged?.Invoke(this, false);
                    if (aux != 0) ScannerFailed?.Invoke(this, EventArgs.Empty);
                    break;
                case Native.ApdEvent.LowBattery:
                    LowBattery?.Invoke(this, info);
                    break;
            }
        }

        // Never enter a page, WinRT or another FFI operation inside a native callback.
        // This also orders startup, radio errors and snapshots on the same UI queue.
        try
        {
            _dispatcher?.TryEnqueue(() =>
            {
                if (_started) Raise();
            });
        }
        catch (Exception error)
        {
            Log.Warning(error, "Scanner event dropped while closing the dispatcher");
        }
    }

    public void Dispose()
    {
        if (!_started) return;
        _started = false;
        SelectSource(false);
        App.Controls.Shutdown();
        StopScanner();
        Native.apd_set_event_callback(null, IntPtr.Zero);
        _callback = null;
        _dispatcher = null;
        GC.SuppressFinalize(this);
    }
}
