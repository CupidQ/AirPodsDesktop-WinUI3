using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace AirPodsDesktop.Views;

public sealed partial class StylePage : Page
{
    private StackPanel _panel = null!;
    public StylePage()
    {
        InitializeComponent();
        LoadProfiles();
        ShowSettingsStatus();
        Loaded += (_, _) => Build();
    }

    private void Build()
    {
        Sections.Children.Clear();
        var p = App.Options;
        ShowMotionStatus();
        Group("窗口");
        Choice("窗口背景", ["云母", "云母 · 强调", "桌面亚克力", "纯色"], p.Material, value => App.Options with { Material = value });
        Choice("导航位置", ["自动", "紧凑侧栏", "顶部", "仅菜单按钮"], p.Navigation, value => App.Options with { Navigation = value });
        Choice("侧栏宽度", ["标准", "紧凑", "宽松"], p.PaneSize, value => App.Options with { PaneSize = value });
        Choice("打开应用时显示", ["设备", "偏好", "耳机控制", "本次使用", "工具库", "诊断日志"], p.StartPage, value => App.Options with { StartPage = value });
        Choice("启动窗口尺寸", ["标准", "小屏", "宽屏", "恢复上次大小"], p.WindowSize, value => App.Options with { WindowSize = value });
        Switch("启动时窗口置顶", p.DefaultPin, value => App.Options with { DefaultPin = value });
        Switch("使用系统原始标题栏", p.SystemTitle, value => App.Options with { SystemTitle = value });
        Switch("精简标题栏，隐藏快捷操作", p.PlainTitle, value => App.Options with { PlainTitle = value });
        Group("播放栏");
        Choice("底部播放栏密度", ["标准", "紧凑", "触控"], p.BarDensity, value => App.Options with { BarDensity = value });
        Switch("隐藏上一首与下一首", p.HideTracks, value => App.Options with { HideTracks = value });
        Switch("隐藏底部扫描按钮", p.HideScan, value => App.Options with { HideScan = value });
        Choice("底部设备摘要", ["三路电量", "佩戴状态", "较低电量", "仅显示型号"], p.StripDetail, value => App.Options with { StripDetail = value });
        Choice("迷你模式宽度", ["标准", "精简", "完整播放器"], p.MiniSize, value => App.Options with { MiniSize = value });
        Group("设备面板");
        Choice("首页间距", ["标准", "紧凑", "宽松"], p.DeviceDensity, value => App.Options with { DeviceDensity = value });
        Switch("隐藏装饰插图", p.NoArt, value => App.Options with { NoArt = value });
        Switch("隐藏首页信号强度", p.NoSignal, value => App.Options with { NoSignal = value });
        Switch("大号电量数字", p.LargeNumbers, value => App.Options with { LargeNumbers = value });
        Switch("按面对耳机的视角交换卡片顺序", p.InvertEars, value => App.Options with { InvertEars = value });
        Switch("电量卡片始终纵向排列", p.VerticalTiles, value => App.Options with { VerticalTiles = value });
        Switch("隐藏左右差距建议", p.NoImbalance, value => App.Options with { NoImbalance = value });
        MotionControls.Children.Clear();
        _panel = MotionControls;
        Choice("页面切换效果", ["滑入", "淡入", "关闭全部应用动效", "水平滑动"], p.Motion, value => App.Options with { Motion = value });
        Choice("反馈节奏", ["自然", "轻快", "舒展"], p.MotionSpeed, value => App.Options with { MotionSpeed = value });
        Choice("位移幅度", ["正常", "微动", "仅淡入"], p.Travel, value => App.Options with { Travel = value });
        Switch("关闭缩放回弹", p.NoPulse, value => App.Options with { NoPulse = value });
        Switch("所有元素同时出现", p.NoDelay, value => App.Options with { NoDelay = value });
        Choice("淡入对比度", ["标准", "轻柔", "不淡入"], p.FadeLevel, value => App.Options with { FadeLevel = value });
        Choice("运动曲线", ["迅速进入", "柔和加减速", "匀速"], p.Easing, value => App.Options with { Easing = value });
        Switch("使用物理弹簧反馈", p.Elastic, value => App.Options with { Elastic = value });
        Switch("电量读数立即更新，不播放数字动画", p.StaticBattery, value => App.Options with { StaticBattery = value });
        Switch("停用封面过渡和缩放", p.StaticCover, value => App.Options with { StaticCover = value });
        Switch("停用信号等级变化动画", p.StaticSignal, value => App.Options with { StaticSignal = value });
        Switch("关闭迷你视图切换动画", p.StaticMini, value => App.Options with { StaticMini = value });
        Group("媒体显示");
        Switch("打开播放器时隐藏曲目信息", p.ConcealTracks, value => App.Options with { ConcealTracks = value });
        Switch("不加载媒体封面", p.NoCovers, value => App.Options with { NoCovers = value });
        Choice("默认迷你视图", ["电量速览", "仅播放栏", "专注倒计时", "正在播放"], p.MiniView, value => App.Options with { MiniView = value });
        Switch("使用系统默认电量环", p.NativeMeter, value => App.Options with { NativeMeter = value });
        // More controls
    }

    private void Group(string heading)
    {
        _panel = new StackPanel { Spacing = 14 };
        _panel.Children.Add(new TextBlock { Text = heading, FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        Sections.Children.Add(new Border { Style = (Style)Application.Current.Resources["SurfaceStyle"], Child = _panel });
    }

    private void Choice(string title, string[] values, int selected, Func<int, DesktopPreferences> change)
    {
        var box = new ComboBox
        {
            Header = title, ItemsSource = values, SelectedIndex = Math.Clamp(selected, 0, values.Length-1),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) Save(change(box.SelectedIndex)); };
        _panel.Children.Add(box);
    }

    private void Switch(string title, bool enabled, Func<bool, DesktopPreferences> change)
    {
        var toggle = new ToggleSwitch { Header = title, IsOn = enabled, OnContent = "开启", OffContent = "关闭" };
        toggle.Toggled += (_, _) => Save(change(toggle.IsOn));
        _panel.Children.Add(toggle);
    }

    private void Save(DesktopPreferences options)
    {
        try { App.SaveOptions(options); Problem.IsOpen = false; PreviewLayout(); ShowMotionStatus(); }
        catch (Exception ex)
        {
            Problem.Message = ex.Message;
            Problem.IsOpen = true;
            ShowSettingsStatus();
            Build();
        }
    }

    private void Reset_Click(object sender, RoutedEventArgs args)
    {
        ResetFlyout.Hide();
        var defaults = new DesktopPreferences();
        Save(App.Options with
        {
            Material = defaults.Material,
            Navigation = defaults.Navigation,
            PaneSize = defaults.PaneSize,
            Motion = defaults.Motion,
            StartPage = defaults.StartPage,
            WindowSize = defaults.WindowSize,
            Width = defaults.Width,
            Height = defaults.Height,
            DefaultPin = defaults.DefaultPin,
            BarDensity = defaults.BarDensity,
            HideTracks = defaults.HideTracks,
            HideScan = defaults.HideScan,
            StripDetail = defaults.StripDetail,
            MiniSize = defaults.MiniSize,
            DeviceDensity = defaults.DeviceDensity,
            NoArt = defaults.NoArt,
            NoSignal = defaults.NoSignal,
            LargeNumbers = defaults.LargeNumbers,
            InvertEars = defaults.InvertEars,
            VerticalTiles = defaults.VerticalTiles,
            NoImbalance = defaults.NoImbalance,
        });
        Build();
    }
}
