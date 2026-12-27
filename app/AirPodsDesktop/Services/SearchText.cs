namespace AirPodsDesktop.Services;

internal static class SearchText
{
    // Terms cannot span the space between fields. Check each field in place
    // to avoid concatenating the full catalog on every keystroke.
    public static bool Matches(string[] terms, string key, string help, string aliases = "")
    {
        foreach (var term in terms)
            if (!key.Contains(term, StringComparison.OrdinalIgnoreCase) &&
                !help.Contains(term, StringComparison.OrdinalIgnoreCase) &&
                !aliases.Contains(term, StringComparison.OrdinalIgnoreCase))
                return false;
        return true;
    }

    public static int Rank(string name, string query) =>
        name.Equals(query, StringComparison.OrdinalIgnoreCase) ? 0 :
        name.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 1 :
        name.Contains(query, StringComparison.OrdinalIgnoreCase) ? 2 : 3;
}
