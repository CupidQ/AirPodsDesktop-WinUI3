namespace AirPodsDesktop.Studio;

internal static class ModulePolicy
{
    // These are requirements for use, not preferences. Turning off a parent
    // suspends its dependents without changing their stored choices.
    public static string[] Parents(string id) => id switch
    {
        "mixer" => ["volume"],
        "journal" => ["focus"],
        "bookmarks" => ["player", "mediaInfo"],
        _ => []
    };

    public static bool Active(string id, IReadOnlyCollection<string> disabled) =>
        !disabled.Contains(id) && !Parents(id).Any(disabled.Contains);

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
}
