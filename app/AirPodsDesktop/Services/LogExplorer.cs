using System.Text.RegularExpressions;

namespace AirPodsDesktop.Services;

internal static partial class LogExplorer
{
    [GeneratedRegex(@"(?m)(?=^\d{4}-\d{2}-\d{2} [^\r\n]*?\[(?:VRB|DBG|INF|WRN|ERR|FTL)\])")]
    private static partial Regex Boundary();

    public static string[] Parse(string text) =>
        Boundary().Split(text).Select(x => x.TrimEnd()).Where(x => x.Length != 0).ToArray();

    public static IEnumerable<string> Filter(string[] entries, string query, int severity = 0) =>
        entries.Where(line => Level(line) >= severity && line.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase));

    public static int Level(string line)
    {
        var header = line.AsSpan();
        int end = header.IndexOf('\n');
        if (end >= 0) header = header[..end];
        // Only the header's first level marker determines severity. Messages
        // and continuation lines can contain arbitrary bracketed text.
        int marker = header.IndexOf('[');
        if (marker < 0 || header.Length - marker < 5) return 0;
        return header.Slice(marker, 5) switch
        {
            "[ERR]" or "[FTL]" => 2,
            "[WRN]" => 1,
            _ => 0
        };
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2} [^ ]+ [+-]\d{2}:\d{2} ")]
    private static partial Regex Timestamp();

    public static IEnumerable<string> Group(string[] rows)
    {
        foreach (var group in rows.GroupBy(line => Timestamp().Replace(line, "")))
            yield return group.Count() > 1 ? $"×{group.Count()}  {group.First()}" : group.First();
    }

    [GeneratedRegex(@"(?i)(?:[A-F0-9]{2}[:-]){5}[A-F0-9]{2}|(?:0x|(?:(?:dev|addr)[_-]))?[A-F0-9]{12}\b|[\w.+-]+@[\w.-]+\.[A-Z]{2,}", RegexOptions.NonBacktracking)]
    private static partial Regex Identifiers();

    private const string Hidden = "[已隐藏]";

    [GeneratedRegex(@"(?i)(?:[a-z]:[\\/]|\\\\|/Users/|/home/|file:/+|bthenum[\\#]|bluetoothle(?:device)?[\\#])[^\r\n]*",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant)]
    private static partial Regex Paths();

    [GeneratedRegex(@"(?i)\b[A-F0-9]{8}-(?:[A-F0-9]{4}-){3}[A-F0-9]{12}\b|\bS-1-\d+(?:-\d+){2,}\b",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant)]
    private static partial Regex InstanceIds();

    [GeneratedRegex(@"(?i)(?:https?://|\b(?:device(?:name)?|username|token|password|authorization|address|设备名|用户名)[""']?[ \t]*[:=]|bearer +)[^\r\n]*",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant)]
    private static partial Regex PrivateFields();

    public static string Redact(string text)
    {
        text = PrivateFields().Replace(text, Hidden);
        text = Paths().Replace(text, Hidden);
        text = InstanceIds().Replace(text, Hidden);
        return Identifiers().Replace(text, Hidden);
    }

    // A bounded tail shifts when new entries arrive. Compare the ordered overlap
    // rather than dropping identical events with a set difference.
    public static string[]? Added(string[] previous, string[] current)
    {
        if (previous.Length == 0) return current;
        for (int overlap = Math.Min(previous.Length, current.Length); overlap > 0; --overlap)
        {
            if (previous.AsSpan(^overlap).SequenceEqual(current.AsSpan(0, overlap)))
                return current[overlap..];
        }
        return null;
    }
}
