namespace AirPodsDesktop.Services;

internal sealed record StyleOption(
    string Key, string Section, string Title, string[]? Choices,
    Func<DesktopPreferences, int> Read,
    Func<DesktopPreferences, int, DesktopPreferences> Change)
{
    private static readonly DesktopPreferences Defaults = new();
    public bool Modified(DesktopPreferences p) => Read(p) != Read(Defaults);
    public string Label(DesktopPreferences p) => Choices == null ? (Read(p) == 1 ? "开启" : "关闭") : Choices[Read(p)];

    public bool Matches(string[] terms) => terms.All(t =>
        (Section + " " + Title + " " + string.Join(" ", Choices ?? [])).Contains(t, StringComparison.OrdinalIgnoreCase));

    public bool Private => Key is nameof(DesktopPreferences.ConcealTracks) or nameof(DesktopPreferences.NoCovers);
    public int DefaultValue => Read(Defaults);

    public static DesktopPreferences Restore(DesktopPreferences current, DesktopPreferences source,
        IEnumerable<StyleOption>? scope = null)
    {
        foreach (var option in scope ?? All.Where(o => !o.Private))
        {
            var target = option.Read(source);
            if (option.Read(current) != target) current = option.Change(current, target);
        }
        return current;
    }

    public static readonly IReadOnlyList<StyleOption> All = [
        new(nameof(DesktopPreferences.Material), "窗口", "窗口背景", ["云母", "云母 · 强调", "桌面亚克力", "纯色"],
            p => p.Material, (p, v) => p with { Material = v }),
        new(nameof(DesktopPreferences.Navigation), "窗口", "导航位置", ["自动", "紧凑侧栏", "顶部", "仅菜单按钮"],
            p => p.Navigation, (p, v) => p with { Navigation = v }),
        new(nameof(DesktopPreferences.PaneSize), "窗口", "侧栏宽度", ["标准", "紧凑", "宽松"],
            p => p.PaneSize, (p, v) => p with { PaneSize = v }),
        new(nameof(DesktopPreferences.SystemTitle), "窗口", "使用系统原始标题栏", null,
            p => p.SystemTitle ? 1 : 0, (p, v) => p with { SystemTitle = v == 1 }),
        new(nameof(DesktopPreferences.PlainTitle), "窗口", "精简标题栏，隐藏快捷操作", null,
            p => p.PlainTitle ? 1 : 0, (p, v) => p with { PlainTitle = v == 1 }),
        new(nameof(DesktopPreferences.StartPage), "启动", "打开应用时显示", ["设备", "偏好", "耳机控制", "本次使用", "工具库", "诊断日志"],
            p => p.StartPage, (p, v) => p with { StartPage = v }),
        new(nameof(DesktopPreferences.WindowSize), "启动", "启动窗口尺寸", ["标准", "小屏", "宽屏", "恢复上次大小"],
            p => p.WindowSize, (p, v) => p with { WindowSize = v }),
        new(nameof(DesktopPreferences.DefaultPin), "启动", "启动时窗口置顶", null,
            p => p.DefaultPin ? 1 : 0, (p, v) => p with { DefaultPin = v == 1 }),
        new(nameof(DesktopPreferences.BarDensity), "播放栏", "底部播放栏密度", ["标准", "紧凑", "触控"],
            p => p.BarDensity, (p, v) => p with { BarDensity = v }),
        new(nameof(DesktopPreferences.HideTracks), "播放栏", "隐藏上一首与下一首", null,
            p => p.HideTracks ? 1 : 0, (p, v) => p with { HideTracks = v == 1 }),
        new(nameof(DesktopPreferences.HideScan), "播放栏", "隐藏底部扫描按钮", null,
            p => p.HideScan ? 1 : 0, (p, v) => p with { HideScan = v == 1 }),
        new(nameof(DesktopPreferences.StripDetail), "播放栏", "底部设备摘要", ["三路电量", "佩戴状态", "较低电量", "仅显示型号"],
            p => p.StripDetail, (p, v) => p with { StripDetail = v }),
        new(nameof(DesktopPreferences.MiniSize), "迷你视图", "迷你模式宽度", ["标准", "精简", "完整播放器"],
            p => p.MiniSize, (p, v) => p with { MiniSize = v }),
        new(nameof(DesktopPreferences.MiniView), "迷你视图", "默认迷你视图", ["电量速览", "仅播放栏", "专注倒计时", "正在播放"],
            p => p.MiniView, (p, v) => p with { MiniView = v }),
        new(nameof(DesktopPreferences.DeviceDensity), "设备面板", "首页间距", ["标准", "紧凑", "宽松"],
            p => p.DeviceDensity, (p, v) => p with { DeviceDensity = v }),
        new(nameof(DesktopPreferences.NoArt), "设备面板", "隐藏装饰插图", null,
            p => p.NoArt ? 1 : 0, (p, v) => p with { NoArt = v == 1 }),
        new(nameof(DesktopPreferences.NoSignal), "设备面板", "隐藏首页信号强度", null,
            p => p.NoSignal ? 1 : 0, (p, v) => p with { NoSignal = v == 1 }),
        new(nameof(DesktopPreferences.LargeNumbers), "设备面板", "大号电量数字", null,
            p => p.LargeNumbers ? 1 : 0, (p, v) => p with { LargeNumbers = v == 1 }),
        new(nameof(DesktopPreferences.InvertEars), "设备面板", "按面对耳机的视角交换卡片顺序", null,
            p => p.InvertEars ? 1 : 0, (p, v) => p with { InvertEars = v == 1 }),
        new(nameof(DesktopPreferences.VerticalTiles), "设备面板", "电量卡片始终纵向排列", null,
            p => p.VerticalTiles ? 1 : 0, (p, v) => p with { VerticalTiles = v == 1 }),
        new(nameof(DesktopPreferences.NoImbalance), "设备面板", "隐藏左右差距建议", null,
            p => p.NoImbalance ? 1 : 0, (p, v) => p with { NoImbalance = v == 1 }),
        new(nameof(DesktopPreferences.NativeMeter), "设备面板", "使用系统默认电量环", null,
            p => p.NativeMeter ? 1 : 0, (p, v) => p with { NativeMeter = v == 1 }),
        new(nameof(DesktopPreferences.Motion), "动画", "页面切换效果", ["滑入", "淡入", "关闭全部应用动效", "水平滑动"],
            p => p.Motion, (p, v) => p with { Motion = v }),
        new(nameof(DesktopPreferences.MotionSpeed), "动画", "反馈节奏", ["自然", "轻快", "舒展"],
            p => p.MotionSpeed, (p, v) => p with { MotionSpeed = v }),
        new(nameof(DesktopPreferences.Travel), "动画", "位移幅度", ["正常", "微动", "仅淡入"],
            p => p.Travel, (p, v) => p with { Travel = v }),
        new(nameof(DesktopPreferences.NoPulse), "动画", "关闭缩放回弹", null,
            p => p.NoPulse ? 1 : 0, (p, v) => p with { NoPulse = v == 1 }),
        new(nameof(DesktopPreferences.NoDelay), "动画", "所有元素同时出现", null,
            p => p.NoDelay ? 1 : 0, (p, v) => p with { NoDelay = v == 1 }),
        new(nameof(DesktopPreferences.FadeLevel), "动画", "淡入对比度", ["标准", "轻柔", "不淡入"],
            p => p.FadeLevel, (p, v) => p with { FadeLevel = v }),
        new(nameof(DesktopPreferences.Easing), "动画", "运动曲线", ["迅速进入", "柔和加减速", "匀速"],
            p => p.Easing, (p, v) => p with { Easing = v }),
        new(nameof(DesktopPreferences.Elastic), "动画", "使用物理弹簧反馈", null,
            p => p.Elastic ? 1 : 0, (p, v) => p with { Elastic = v == 1 }),
        new(nameof(DesktopPreferences.StaticBattery), "动画", "电量读数立即更新，不播放数字动画", null,
            p => p.StaticBattery ? 1 : 0, (p, v) => p with { StaticBattery = v == 1 }),
        new(nameof(DesktopPreferences.StaticCover), "动画", "停用封面过渡和缩放", null,
            p => p.StaticCover ? 1 : 0, (p, v) => p with { StaticCover = v == 1 }),
        new(nameof(DesktopPreferences.StaticSignal), "动画", "停用信号等级变化动画", null,
            p => p.StaticSignal ? 1 : 0, (p, v) => p with { StaticSignal = v == 1 }),
        new(nameof(DesktopPreferences.StaticMini), "动画", "关闭迷你视图切换动画", null,
            p => p.StaticMini ? 1 : 0, (p, v) => p with { StaticMini = v == 1 }),
        new(nameof(DesktopPreferences.ConcealTracks), "媒体隐私", "默认隐藏播放器、底栏和迷你窗中的曲目", null,
            p => p.ConcealTracks ? 1 : 0, (p, v) => p with { ConcealTracks = v == 1 }),
        new(nameof(DesktopPreferences.NoCovers), "媒体隐私", "不加载媒体封面", null,
            p => p.NoCovers ? 1 : 0, (p, v) => p with { NoCovers = v == 1 }),
    ];
}
