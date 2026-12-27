namespace AirPodsDesktop.Services;

// .NET 8 source-generated JSON needs setters to preserve property defaults
// for absent keys in older files. Treat loaded settings as a snapshot and
// use 'with' for changes so save conflicts and option events remain intact.
internal sealed record DesktopPreferences
{
    public int Schema { get; set; } = 1;
    public bool CloseToTray { get; set; }
    public bool StartHidden { get; set; }
    public int LowThreshold { get; set; } = 20;
    public bool CaseAlert { get; set; } = true;
    public bool FullAlert { get; set; }
    public bool QuietNight { get; set; }
    public bool BreakReminder { get; set; }
    public bool LostAlert { get; set; }
    public string[] DisabledModules { get; set; } = [];
    public string[] PinnedTools { get; set; } = [];
    public int Material { get; set; } = 0;
    public int Navigation { get; set; } = 0;
    public int PaneSize { get; set; } = 0;
    public int Motion { get; set; } = 0;
    public int StartPage { get; set; } = 0;
    public int WindowSize { get; set; } = 0;
    public int Width { get; set; }
    public int Height { get; set; }
    public bool DefaultPin { get; set; }
    public int BarDensity { get; set; } = 0;
    public bool HideTracks { get; set; }
    public bool HideScan { get; set; }
    public int StripDetail { get; set; } = 0;
    public int MiniSize { get; set; } = 0;
    public int DeviceDensity { get; set; } = 0;
    public bool NoArt { get; set; }
    public bool NoSignal { get; set; }
    public bool LargeNumbers { get; set; }
    public bool InvertEars { get; set; }
    public bool VerticalTiles { get; set; }
    public bool NoImbalance { get; set; }
    public int FocusWork { get; set; } = 25;
    public int FocusCycles { get; set; } = 1;
    public int FocusRest { get; set; } = 5;
    public AppearanceProfile[] Profiles { get; set; } = [];
    public int MotionSpeed { get; set; } = 0;
    public bool ConcealTracks { get; set; }
    public bool NoCovers { get; set; }
    public int MiniView { get; set; } = 0;
    public int Travel { get; set; } = 0;
    public bool NoPulse { get; set; }
    public bool NoDelay { get; set; }
    public int FadeLevel { get; set; } = 0;
    public int Easing { get; set; } = 0;
    public bool Elastic { get; set; }
    public bool StaticBattery { get; set; }
    public bool StaticCover { get; set; }
    public bool StaticSignal { get; set; }
    public bool StaticMini { get; set; }
    public bool SystemTitle { get; set; }
    public bool PlainTitle { get; set; }
    public bool NativeMeter { get; set; }
    public int LeftThreshold { get; set; } = -1;
    public int RightThreshold { get; set; } = -1;
    public int BoxThreshold { get; set; } = -1;
    public bool CriticalReminder { get; set; }
    public bool WornAlertsOnly { get; set; }
    public int ChargeGoal { get; set; } = 100;
    public int QuietFrom { get; set; } = 22 * 60;
    public int QuietUntil { get; set; } = 8 * 60;
    public int QuietDays { get; set; } = 127;
    public bool QuietFocus { get; set; }
    public int NoticeSeconds { get; set; } = 8;
    public bool RetryScanning { get; set; }
    public bool SingleEar { get; set; }
    public bool PauseOnly { get; set; }
    public int DelayMs { get; set; } = 650;

    private static int Index(int value, int max) => value >= 0 && value <= max ? value : 0;

    private static int Threshold(int value) => value is 0 or 10 or 20 or 30 or 40 or 50 ? value : -1;

    private DesktopPreferences ValidateChoices() => this with
    {
        Material = Index(Material, 3),
        Navigation = Index(Navigation, 3),
        PaneSize = Index(PaneSize, 2),
        Motion = Index(Motion, 3),
        StartPage = Index(StartPage, 5),
        WindowSize = Index(WindowSize, 3),
        Width = Width is >= 400 and <= 32768 ? Width : 0,
        Height = Height is >= 320 and <= 32768 ? Height : 0,
        BarDensity = Index(BarDensity, 2),
        StripDetail = Index(StripDetail, 3),
        MiniSize = Index(MiniSize, 2),
        DeviceDensity = Index(DeviceDensity, 2),
        MotionSpeed = Index(MotionSpeed, 2),
        MiniView = Index(MiniView, 3),
        Travel = Index(Travel, 2),
        FadeLevel = Index(FadeLevel, 2),
        Easing = Index(Easing, 2),
        NoticeSeconds = NoticeSeconds is 5 or 8 or 15 or 30 or 0 ? NoticeSeconds : 8,
        QuietDays = QuietDays is >= 1 and <= 127 ? QuietDays : 127,
        QuietFrom = QuietFrom is >= 0 and < 1440 && QuietFrom % 15 == 0 ? QuietFrom : 22 * 60,
        QuietUntil = QuietUntil is >= 0 and < 1440 && QuietUntil % 15 == 0 ? QuietUntil : 8 * 60,
        ChargeGoal = ChargeGoal is 50 or 60 or 70 or 80 or 90 or 100 ? ChargeGoal : 100,
        LeftThreshold = Threshold(LeftThreshold),
        RightThreshold = Threshold(RightThreshold),
        BoxThreshold = Threshold(BoxThreshold),
        LowThreshold = LowThreshold is 0 or 10 or 20 or 30 ? LowThreshold : 20,
        DelayMs = DelayMs is 250 or 650 or 1500 ? DelayMs : 650,
        FocusWork = FocusWork is >= 1 and <= 180 ? FocusWork : 25,
        FocusRest = FocusRest is >= 0 and <= 60 ? FocusRest : 5,
        FocusCycles = FocusCycles is >= 1 and <= 12 ? FocusCycles : 1,
    };

    internal DesktopPreferences Validated() => ValidateChoices() with
    {
        Profiles = (Profiles ?? []).Where(x => x != null && ValidName(x.Name, 36))
            .Select(x => x.Validated()).Where(x => x.Values.Count > 0)
            .DistinctBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Take(24).ToArray(),
        PinnedTools = CleanList(PinnedTools, 256, 2048),
        DisabledModules = CleanList(DisabledModules, 128, 4096)
    };

    private static bool ValidName(string? text, int max) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= max && !text.Any(char.IsControl);

    private static string[] CleanList(string[]? source, int max, int count) =>
        (source ?? []).Where(s => ValidName(s, max)).Select(s => s.Trim()).Distinct().Take(count).ToArray();
}
