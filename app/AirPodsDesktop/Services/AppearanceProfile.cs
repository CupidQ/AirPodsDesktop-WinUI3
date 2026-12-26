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

    public DesktopPreferences Apply(DesktopPreferences current, bool useBar = true, bool useLaunch = true, bool useWindow = true) => current with
    {
        Material = useWindow ? Material : current.Material,
        Navigation = useWindow ? Navigation : current.Navigation,
        PaneSize = useWindow ? PaneSize : current.PaneSize,
        Motion = useWindow ? Motion : current.Motion,
        StartPage = useLaunch ? StartPage : current.StartPage,
        WindowSize = useLaunch ? WindowSize : current.WindowSize,
        DefaultPin = useLaunch ? DefaultPin : current.DefaultPin,
        BarDensity = useBar ? BarDensity : current.BarDensity,
        HideTracks = useBar ? HideTracks : current.HideTracks,
        HideScan = useBar ? HideScan : current.HideScan,
        StripDetail = useBar ? StripDetail : current.StripDetail,
        MiniSize = useBar ? MiniSize : current.MiniSize,
        DeviceDensity = DeviceDensity,
        NoArt = NoArt,
        NoSignal = NoSignal,
        LargeNumbers = LargeNumbers,
        InvertEars = InvertEars,
        VerticalTiles = VerticalTiles,
        NoImbalance = NoImbalance,
    };
}
