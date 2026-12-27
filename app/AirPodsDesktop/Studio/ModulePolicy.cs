namespace AirPodsDesktop.Studio;

internal static class ModulePolicy
{
    // These are requirements for use, not preferences. Turning off a parent
    // suspends its dependents without changing their stored choices.
    private static readonly string[] Volume = ["volume"];
    private static readonly string[] Focus = ["focus"];
    private static readonly string[] Media = ["player", "mediaInfo"];

    public static IReadOnlyList<string> Parents(string id) => id switch
    {
        "mixer" => Volume,
        "journal" => Focus,
        "bookmarks" => Media,
        _ => Array.Empty<string>()
    };

    public static bool Active(string id, IReadOnlyCollection<string> disabled)
    {
        if (disabled.Count == 0) return true;
        if (disabled.Contains(id)) return false;
        var parents = Parents(id);
        for (int i = 0; i < parents.Count; i++)
            if (disabled.Contains(parents[i])) return false;
        return true;
    }

    public static string Category(string id) => id switch
    {
        "signal" or "power" or "wear" or "charge" => "分析工具",
        "events" or "shortsignal" or "duration" or "trend" => "本次使用",
        "volume" or "mixer" or "routes" => "声音与输出",
        "indicator" or "mediaInfo" or "player" or "bookmarks" => "播放与媒体",
        "focus" or "journal" or "notices" => "专注与提醒",
        "setup" or "commands" => "连接与快捷操作",
        _ => "界面与动效"
    };

    public static string[] ChangeGroup(IEnumerable<string> disabled, IEnumerable<string> group, bool enable)
    {
        var updated = disabled.ToHashSet(StringComparer.Ordinal);
        if (enable) updated.ExceptWith(group);
        else updated.UnionWith(group);
        return updated.Order(StringComparer.Ordinal).ToArray();
    }

    public static string? Describe(string id, string name, string[] from, string[] to)
    {
        var currently = Active(id, from);
        var enabled = Active(id, to);
        if (to.Contains(id)) return from.Contains(id) ? null : $"关闭  ·  {name}";
        if (enabled) return currently ? null : (from.Contains(id) ? $"启用  ·  {name}" : $"自动恢复  ·  {name}");
        if (currently) return $"暂停  ·  {name}";
        return from.Contains(id) ? $"已选中，等待依赖  ·  {name}" : null;
    }
}
