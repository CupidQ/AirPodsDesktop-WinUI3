namespace AirPodsDesktop.Studio;

// Tool keys are the stable names already stored by the desktop preferences file.
// Filtering and ranking only inspect metadata. They never invoke the command.
internal static class ToolIndex
{
    public const string Common = "常用检查";
    public const string All = "全部工具";
    public const string Pinned = "收藏";
    public const string Recent = "最近运行";

    private static readonly string[] Essentials =
    [
        "设备 · 连接检查", "设备 · 完整电量检查", "音频路由 · 当前声音去向",
        "播放 · 媒体联动检查", "充电检查 · 充电触点自检", "信号分析 · 波动根因建议",
        "续航分析 · 行前检查", "音频路由 · 会议前检查"
    ];

    public static Tool[] Filter(IEnumerable<Tool> available, string? section, string query,
        IReadOnlyList<string> pins, IReadOnlyList<string> recent, bool readOnly, bool alphabetical)
    {
        var source = readOnly ? available.Where(t => t.ReadOnly) : available;
        var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        source = section switch
        {
            Common when terms.Length == 0 => Ordered(source, pins.Concat(Essentials)).Take(8),
            Common or All or null => source,
            Pinned => Ordered(source, pins),
            Recent => Ordered(source, recent),
            _ => source.Where(t => t.Group == section)
        };
        if (section is not (Pinned or Recent or Common))
            source = source.OrderByDescending(t => pins.Contains(t.Key));
        if (terms.Length != 0)
            source = source.Where(tool => terms.All(term =>
                tool.Key.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                tool.Hint.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                Aliases(tool.Group).Contains(term, StringComparison.OrdinalIgnoreCase)));
        if (terms.Length != 0 && !alphabetical)
            source = source.OrderBy(t => Rank(t.Name, query.Trim())).ThenByDescending(t => pins.Contains(t.Key));
        if (alphabetical) source = source.OrderBy(t => t.Name, StringComparer.CurrentCulture);
        return source.ToArray();
    }

    public static string Aliases(string group) => group switch
    {
        "信号分析" => "蓝牙 BLE RSSI 信号 弱 断连 卡顿",
        "续航分析" => "battery 电量 掉电 耗电 续航",
        "充电检查" => "charging 不充电 充电仓 电池盒",
        "佩戴节奏" => "wear 入耳 摘戴",
        "音频路由" => "audio 麦克风 听不到 没声音 无声",
        "播放" => "media 播放器",
        _ => ""
    };

    public static Tool[] Batch(IEnumerable<Tool> tools) =>
        tools.Where(t => t.CanRefresh).DistinctBy(t => t.Key).Take(8).ToArray();

    private static int Rank(string name, string query) =>
        name.Equals(query, StringComparison.OrdinalIgnoreCase) ? 0 :
        name.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 1 :
        name.Contains(query, StringComparison.OrdinalIgnoreCase) ? 2 : 3;

    private static IEnumerable<Tool> Ordered(IEnumerable<Tool> source, IEnumerable<string> keys)
    {
        var byKey = source.ToDictionary(tool => tool.Key);
        foreach (string key in keys)
            if (byKey.Remove(key, out var tool)) yield return tool;
    }
}

internal sealed record ToolTarget(string? Key = null, string? Group = null);
