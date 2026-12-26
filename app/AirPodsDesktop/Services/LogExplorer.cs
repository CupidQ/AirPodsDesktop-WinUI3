using System.Text.RegularExpressions;

namespace AirPodsDesktop.Services;

internal static partial class LogExplorer
{
    [GeneratedRegex(@"(?m)(?=^\d{4}-\d{2}-\d{2} [^\r\n]*?\[(?:VRB|DBG|INF|WRN|ERR|FTL)\])")]
    private static partial Regex Boundary();

    public static string[] Parse(string text) =>
        Boundary().Split(text).Select(x => x.TrimEnd()).Where(x => x.Length != 0).ToArray();

    public static IEnumerable<string> Filter(string[] entries, string query) =>
        entries.Where(line => line.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase));
}
