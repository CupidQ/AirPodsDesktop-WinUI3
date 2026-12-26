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

    public DesktopPreferences Apply(DesktopPreferences current, bool useDevice = true, bool useBar = true, bool useLaunch = true, bool useWindow = true) => current with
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
        DeviceDensity = useDevice ? DeviceDensity : current.DeviceDensity,
        NoArt = useDevice ? NoArt : current.NoArt,
        NoSignal = useDevice ? NoSignal : current.NoSignal,
        LargeNumbers = useDevice ? LargeNumbers : current.LargeNumbers,
        InvertEars = useDevice ? InvertEars : current.InvertEars,
        VerticalTiles = useDevice ? VerticalTiles : current.VerticalTiles,
        NoImbalance = useDevice ? NoImbalance : current.NoImbalance,
    };

    public IEnumerable<string> Differences(DesktopPreferences p)
    {
        if (Material != p.Material) yield return "窗口背景";
        if (Navigation != p.Navigation) yield return "导航位置";
        if (PaneSize != p.PaneSize) yield return "侧栏宽度";
        if (Motion != p.Motion) yield return "切页动画";
        if (StartPage != p.StartPage) yield return "启动页";
        if (WindowSize != p.WindowSize) yield return "窗口大小";
        if (DefaultPin != p.DefaultPin) yield return "启动置顶";
        if (BarDensity != p.BarDensity) yield return "播放栏间距";
        if (HideTracks != p.HideTracks) yield return "隐藏切歌";
        if (HideScan != p.HideScan) yield return "隐藏扫描";
        if (StripDetail != p.StripDetail) yield return "底栏摘要";
        if (MiniSize != p.MiniSize) yield return "迷你宽度";
        if (DeviceDensity != p.DeviceDensity) yield return "设备页间距";
        if (NoArt != p.NoArt) yield return "隐藏插图";
        if (NoSignal != p.NoSignal) yield return "隐藏信号";
        if (LargeNumbers != p.LargeNumbers) yield return "大号数字";
        if (InvertEars != p.InvertEars) yield return "交换左右";
        if (VerticalTiles != p.VerticalTiles) yield return "纵向排列";
        if (NoImbalance != p.NoImbalance) yield return "隐藏差距";
    }
}
