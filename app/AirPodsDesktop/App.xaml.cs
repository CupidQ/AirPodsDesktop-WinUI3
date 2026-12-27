using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Serilog;
using Windows.ApplicationModel;

namespace AirPodsDesktop;

public partial class App : Application
{
    public static Window? MainWindow { get; private set; }
    public static CoreBridge Core => CoreBridge.Instance;
    internal static string VersionLabel => $"应用 {typeof(App).Assembly.GetName().Version?.ToString(3)}  ·  核心 {Core.CoreVersion}";
    internal static SessionHistory History { get; } = new();
    internal static PreferenceStore Preferences { get; private set; } = PreferenceStore.ForDesktop();
    internal static DesktopPreferences Options { get; private set; } = Preferences.Load();
    internal static event Action? OptionsChanged;
    internal static void SaveOptions(DesktopPreferences options)
    {
        if (Options == options) return;
        Preferences.Save(options);
        ApplyPreferences(options);
    }

    internal static void ApplyPreferences(DesktopPreferences options, PreferenceStore? replacement = null)
    {
        if (replacement != null) Preferences = replacement;
        if (!Options.DisabledModules.SequenceEqual(options.DisabledModules)) Studio.Catalog.Invalidate();
        if (Options.SingleEar != options.SingleEar || Options.DelayMs != options.DelayMs ||
            Options.PauseOnly != options.PauseOnly) Playback.Reset();
        Options = options;
        OptionsChanged?.Invoke();
    }

    internal static ListeningTimer Timer { get; } = new();
    internal static QuietHours Quiet { get; } = new();
    internal static OutputVolume Volume { get; } = new(Native.Output, Native.Sessions);
    internal static MediaVisibility Media { get; } = new();
    internal static PlaybackService Playback { get; } = new();
    public static AirPodsControlService Controls { get; } = new();

    public App()
    {
        InitializeComponent();
        UnhandledException += OnUnhandledException;

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.Debug()
            .WriteTo.File(
                System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "AirPodsDesktop", "logs", "apd-.log"),
                rollingInterval: RollingInterval.Day, fileSizeLimitBytes: 2 * 1024 * 1024,
                rollOnFileSizeLimit: true, retainedFileCountLimit: 31)
            .CreateLogger();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Core.Initialize();

        MainWindow = new MainWindow();
        ApplyTheme(Core.GetTheme());
        MainWindow.Activate();
        if (Core.SettingsIssue == 0 && Preferences.Status == PreferenceStore.State.Ready &&
            Options.StartHidden && Environment.GetCommandLineArgs().Contains("--login"))
            ((MainWindow)MainWindow).HideToTray();

#if APD_PAGE_PROBE
        ((MainWindow)MainWindow).ProbePages();
#else
        // Let the first XAML layout settle before a radio can start and abort
        // in the same turn. This also runs for a hidden login window.
        MainWindow.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
            Core.StartScanner);
#endif
    }

    public static void ApplyTheme(string theme)
    {
        if (MainWindow?.Content is FrameworkElement root)
            root.RequestedTheme = theme switch
            {
                "light" => ElementTheme.Light,
                "dark" => ElementTheme.Dark,
                _ => ElementTheme.Default,
            };
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        Log.Fatal(e.Exception, "Unhandled exception");
        Log.CloseAndFlush();
    }
}
