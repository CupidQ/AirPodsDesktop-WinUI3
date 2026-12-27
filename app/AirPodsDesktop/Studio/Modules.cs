namespace AirPodsDesktop.Studio;

internal sealed record Module(string Id, string Name, string Detail, Func<IEnumerable<Tool>>? Tools = null, bool Samples = false)
{
    public bool Enabled => Catalog.Enabled(Id);
    public string Category => ModulePolicy.Category(Id);
    public bool Suspended => !Enabled && !App.Options.DisabledModules.Contains(Id);
    public string[] Missing => ModulePolicy.Parents(Id).Where(parent => !Catalog.Enabled(parent)).ToArray();
    public bool ContainsTool(string key) => Tools != null && key.StartsWith(Name + " · ", StringComparison.Ordinal);
    public int Pins => App.Options.PinnedTools.Count(ContainsTool);
}

internal static partial class Catalog
{
    public static readonly IReadOnlyList<Module> Modules = [
        new("signal", "信号分析", "信号分布、稳定性和过滤模拟",
            () => Measurements(SignalTools.Group, SignalTools.Create(() => App.Core.GetRadioSettings().RssiMin)), true),
        new("power", "续航分析", "电量偏差、行前检查与消耗趋势",
            () => Measurements(PowerTools.Group, PowerTools.Create()), true),
        new("wear", "佩戴节奏", "佩戴时间线、换耳和暂停策略",
            () => Measurements(WearTools.Group, WearTools.Create()), true),
        new("charge", "充电检查", "供电、接触状态和补电时刻",
            () => Measurements(ChargeTools.Group, ChargeTools.Create()), true),
        new("events", "事件时间线", "保存本次运行的佩戴、电量与盒盖事件，关闭后不再记录新事件。"),
        new("shortsignal", "实时信号图", "保留最近两分钟的图形采样，不影响当前设备的信号显示。"),
        new("duration", "累计时长", "只累计佩戴和双耳使用时间，不记录播放内容。"),
        new("indicator", "播放器状态跟随", "根据 Windows 媒体事件更新底部图标。关闭后仍能手动控制。"),
        new("art", "设备插图", "显示矢量耳机图和单耳佩戴高亮。"),
        new("notices", "电量及休息通知", "控制前台与后台提醒，不会重置各项阈值。"),
        new("mediaInfo", "媒体信息面板", "在播放器、迷你窗口和底栏显示媒体标题和艺人，关闭仍可控制播放。"),
        new("routes", "音频路由", "检查播放、通话、麦克风和蓝牙适配器，设备名称只在本机显示。", Routing),
        new("player", "播放器", "手动选择 Windows 媒体会话并控制播放，离开后停止读取。"),
        new("bookmarks", "临时书签", "播放器页面的本次定位、时间笔记和播客跳转。切歌或离开页面即清除。"),
        new("focus", "专注聆听", "按佩戴状态计时，提供多轮休息与到点暂停。关闭时结束当前计时。"),
        new("journal", "专注回顾", "保留本次运行最近 60 轮专注摘要。停用时清空，重新开启从头记录。"),
        new("profiles", "布局方案", "在个性化中管理多套窗口、播放栏与设备面板布局。停用后保留方案。"),
        new("motion", "动态反馈", "设备发现、状态切换与操作反馈。遵循 Windows 动画设置及高对比度偏好。"),
        new("modeArt", "听音模式示意图", "控制页显示基于听音模式的静态波形与切换动画，无需麦克风权限。"),
        new("trend", "趋势图", "在本次使用中按时间浏览电量、信号、充电和佩戴。与分析工具共享有界采样。", Samples: true),
        new("commands", "快速命令", "Ctrl+Shift+P 按名称查找页面与操作。本次运行保留最近选项，停用后清空。"),
        new("setup", "连接向导", "按需检查蓝牙、配对、广播和音频输出。不会安装驱动或替你配对。"),
        new("volume", "系统音量", "按需读取 Windows 输出和静音信息。面板关闭后停止读取，不保存设备标识。"),
        new("mixer", "应用混音器", "在系统音量中按需查看当前音频会话，仅调整选定应用。关闭面板即清空列表。"),
    ];

    public static bool Enabled(string id) => ModulePolicy.Active(id, App.Options.DisabledModules);
    public static bool NeedsSamples => Modules.Any(m => m.Samples && m.Enabled);
    private static IReadOnlyList<Tool>? _items;
    public static IReadOnlyList<Tool> Items => _items ??= Build().ToArray();
    public static bool UsesSamples(Tool tool) =>
        Modules.Any(module => module.Samples && module.Tools != null && module.Name == tool.Group);

    public static bool Available(string key) => Items.Any(t => t.Key == key);
    public static void Invalidate()
    {
        _items = null;
        ClearSnapshots();
    }
}
