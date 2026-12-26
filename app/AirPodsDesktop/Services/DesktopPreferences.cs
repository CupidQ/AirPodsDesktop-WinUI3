using System.Text.Json;

namespace AirPodsDesktop.Services;

internal sealed record DesktopPreferences
{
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
    public bool SingleEar { get; init; }
    public bool PauseOnly { get; init; }
    public int DelayMs { get; init; } = 650;

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AirPodsDesktop", "desktop.json");

    internal DesktopPreferences Validated() => this with
    {
        LowThreshold = LowThreshold is 0 or 10 or 20 or 30 ? LowThreshold : 20,
        DelayMs = DelayMs is 250 or 650 or 1500 ? DelayMs : 650,
        FocusWork = FocusWork is >= 1 and <= 180 ? FocusWork : 25,
        FocusRest = FocusRest is >= 0 and <= 60 ? FocusRest : 5,
        FocusCycles = FocusCycles is >= 1 and <= 12 ? FocusCycles : 1,
    };

    public static DesktopPreferences Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var p = JsonSerializer.Deserialize<DesktopPreferences>(File.ReadAllText(FilePath)) ?? new();
                return p.Validated() with
                {
                    Profiles = (p.Profiles ?? []).Where(x => x != null && !string.IsNullOrWhiteSpace(x.Name))
                        .DistinctBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Take(24).ToArray(),
                    PinnedTools = (p.PinnedTools ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray(),
                    DisabledModules = (p.DisabledModules ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray()
                };
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            File.Move(temp, FilePath, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
