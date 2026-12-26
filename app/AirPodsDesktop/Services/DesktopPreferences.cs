namespace AirPodsDesktop.Services;

internal sealed record DesktopPreferences
{
    public int Schema { get; init; } = 1;
    public bool CloseToTray { get; init; }
    public bool StartHidden { get; init; }
    public int LowThreshold { get; init; } = 20;
    public bool CaseAlert { get; init; } = true;
    public bool FullAlert { get; init; }
    public bool QuietNight { get; init; }
    public bool BreakReminder { get; init; }
    public bool LostAlert { get; init; }
    public string[] DisabledModules { get; init; } = [];
    public string[] PinnedTools { get; init; } = [];
    public int Material { get; init; } = 0;
    public int Navigation { get; init; } = 0;
    public int PaneSize { get; init; } = 0;
    public int Motion { get; init; } = 0;
    public int StartPage { get; init; } = 0;
    public int WindowSize { get; init; } = 0;
    public int Width { get; init; }
    public int Height { get; init; }
    public bool DefaultPin { get; init; }
    public int BarDensity { get; init; } = 0;
    public bool HideTracks { get; init; }
    public bool HideScan { get; init; }
    public int StripDetail { get; init; } = 0;
    public int MiniSize { get; init; } = 0;
    public int DeviceDensity { get; init; } = 0;
    public bool NoArt { get; init; }
    public bool NoSignal { get; init; }
    public bool LargeNumbers { get; init; }
    public bool InvertEars { get; init; }
    public bool VerticalTiles { get; init; }
    public bool NoImbalance { get; init; }
    public int FocusWork { get; init; } = 25;
    public int FocusCycles { get; init; } = 1;
    public int FocusRest { get; init; } = 5;
    public AppearanceProfile[] Profiles { get; init; } = [];
    public int MotionSpeed { get; init; } = 0;
    public bool ConcealTracks { get; init; }
    public bool NoCovers { get; init; }
    public int MiniView { get; init; } = 0;
    public int Travel { get; init; } = 0;
    public bool NoPulse { get; init; }
    public bool NoDelay { get; init; }
    public int FadeLevel { get; init; } = 0;
    public int Easing { get; init; } = 0;
    public bool Elastic { get; init; }
    public bool StaticBattery { get; init; }
    public bool StaticCover { get; init; }
    public bool StaticSignal { get; init; }
    public bool StaticMini { get; init; }
    public bool SystemTitle { get; init; }
    public bool PlainTitle { get; init; }
    public bool NativeMeter { get; init; }
    public int LeftThreshold { get; init; } = -1;
    public int RightThreshold { get; init; } = -1;
    public int BoxThreshold { get; init; } = -1;
    public bool CriticalReminder { get; init; }
    public bool WornAlertsOnly { get; init; }
    public int ChargeGoal { get; init; } = 100;
    public int QuietFrom { get; init; } = 22 * 60;
    public int QuietUntil { get; init; } = 8 * 60;
    public int QuietDays { get; init; } = 127;
    public bool QuietFocus { get; init; }
    public int NoticeSeconds { get; init; } = 8;
    public bool RetryScanning { get; init; }
    public bool SingleEar { get; init; }
    public bool PauseOnly { get; init; }
    public int DelayMs { get; init; } = 650;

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
