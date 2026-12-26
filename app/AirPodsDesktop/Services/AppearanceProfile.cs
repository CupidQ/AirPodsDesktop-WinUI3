namespace AirPodsDesktop.Services;

internal sealed record AppearanceProfile(
    string Name,
    int Material,
    int Navigation,
    int PaneSize,
    int Motion,
    int StartPage,
    int WindowSize,
    bool DefaultPin,
    int BarDensity,
    bool HideTracks,
    bool HideScan,
    int StripDetail,
    int MiniSize,
    int DeviceDensity,
    bool NoArt,
    bool NoSignal,
    bool LargeNumbers,
    bool InvertEars,
    bool VerticalTiles,
    bool NoImbalance)
{
    public override string ToString() => Name;
    public static AppearanceProfile Capture(string name, DesktopPreferences p) =>
        new(name, p.Material, p.Navigation, p.PaneSize, p.Motion, p.StartPage, p.WindowSize, p.DefaultPin, p.BarDensity, p.HideTracks, p.HideScan, p.StripDetail, p.MiniSize, p.DeviceDensity, p.NoArt, p.NoSignal, p.LargeNumbers, p.InvertEars, p.VerticalTiles, p.NoImbalance);

    public DesktopPreferences Apply(DesktopPreferences current) => current with
    {
        Material = Material,
        Navigation = Navigation,
        PaneSize = PaneSize,
        Motion = Motion,
        StartPage = StartPage,
        WindowSize = WindowSize,
        DefaultPin = DefaultPin,
        BarDensity = BarDensity,
        HideTracks = HideTracks,
        HideScan = HideScan,
        StripDetail = StripDetail,
        MiniSize = MiniSize,
        DeviceDensity = DeviceDensity,
        NoArt = NoArt,
        NoSignal = NoSignal,
        LargeNumbers = LargeNumbers,
        InvertEars = InvertEars,
        VerticalTiles = VerticalTiles,
        NoImbalance = NoImbalance,
    };
}
