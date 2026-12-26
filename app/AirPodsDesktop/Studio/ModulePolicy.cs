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
}
