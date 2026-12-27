using System.Text.RegularExpressions;

namespace AirPodsDesktop.Services;

internal static partial class LogExplorer
{
    [GeneratedRegex(@"(?m)^\d{4}-\d{2}-\d{2} [^\r\n]*?\[(?:VRB|DBG|INF|WRN|ERR|FTL)\]")]
    private static partial Regex Boundary();

    public static string[] Parse(string text)
    {
        var result = new List<string>();
        int start = 0;
        foreach (var header in Boundary().EnumerateMatches(text))
        {
            AddEntry(header.Index);
            start = header.Index;
        }
        AddEntry(text.Length);
        return result.ToArray();

        void AddEntry(int end)
        {
            // Slice once, retaining the header, stack trace and any initial
            // partial entry left by a bounded tail read.
            int length = text.AsSpan(start, end - start).TrimEnd().Length;
            if (length != 0) result.Add(text.Substring(start, length));
        }
    }

    public static IEnumerable<string> Filter(string[] entries, string query, int severity = 0)
    {
        var term = query.Trim();
        if (term.Length == 0 && severity <= 0) return entries;
        return entries.Where(line => (severity <= 0 || Level(line) >= severity) &&
            line.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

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

    // Group by the message body without copying every stack trace. The
    // returned lines keep their original timestamps and first-seen order.
    private sealed class BodyComparer : IEqualityComparer<ReadOnlyMemory<char>>
    {
        public static readonly BodyComparer Instance = new();
        public bool Equals(ReadOnlyMemory<char> a, ReadOnlyMemory<char> b) => a.Span.SequenceEqual(b.Span);
        public int GetHashCode(ReadOnlyMemory<char> key) => string.GetHashCode(key.Span, StringComparison.Ordinal);
    }

    private static ReadOnlyMemory<char> Body(string row)
    {
        var matches = Timestamp().EnumerateMatches(row);
        return matches.MoveNext() ? row.AsMemory(matches.Current.Length) : row.AsMemory();
    }

    public static IEnumerable<string> Group(string[] rows)
    {
        foreach (var group in rows.GroupBy(Body, BodyComparer.Instance))
        {
            int count = group.Count();
            yield return count > 1 ? $"×{count}  {group.First()}" : group.First();
        }
    }

    private const string Hidden = "[已隐藏]";
    private const string AddressPattern =
        @"(?i)(?:[A-F0-9]{2}[:-]){5}[A-F0-9]{2}|(?:0x|(?:(?:dev|addr)[_-]))?[A-F0-9]{12}\b";

    [GeneratedRegex(AddressPattern, RegexOptions.NonBacktracking)]
    private static partial Regex Addresses();

    [GeneratedRegex(AddressPattern + @"|[\w.+-]+@[\w.-]+\.[A-Z]{2,}", RegexOptions.NonBacktracking)]
    private static partial Regex Identifiers();

    // Paths and private fields both hide to the end of this line. Whichever
    // marker occurs first protects everything after it, including other markers.
    private const string PathMarker = @"[a-z]:[\\/]|\\\\|/Users/|/home/|file:/+|bthenum[\\#]|bluetoothle(?:device)?[\\#]";
    private const string FieldMarker =
        @"https?://|\b(?:device(?:name)?|username|token|password|authorization|address|设备名|用户名)[""']?[ \t]*[:=]|bearer +";

    [GeneratedRegex("(?i)(?:" + FieldMarker + "|" + PathMarker + @")[^\r\n]*",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant)]
    private static partial Regex PrivateLine();

    [GeneratedRegex(@"(?i)\b[A-F0-9]{8}-(?:[A-F0-9]{4}-){3}[A-F0-9]{12}\b|\bS-1-\d+(?:-\d+){2,}\b",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant)]
    private static partial Regex InstanceIds();

    public static string Redact(string text)
    {
        if (text.Length == 0) return text;
        text = PrivateLine().Replace(text, Hidden);
        if (text.Contains('-')) text = InstanceIds().Replace(text, Hidden);
        return (text.Contains('@') ? Identifiers() : Addresses()).Replace(text, Hidden);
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

    private static readonly string[][] Topics =
    [
        [],
        ["scan", "bluetooth", "watcher", "扫描", "蓝牙"],
        ["media", "playback", "SMTC", "播放"],
        ["battery", "lid", "电量"],
        ["MagicAAP", "conversation", "control channel", "控制通道", "对话感知"],
        ["volume", "mixer", "audio", "音量", "混音"]
    ];

    public static string[] SelectRows(string[] entries, string query, int severity, string exclude, int source)
    {
        var terms = (uint)source < Topics.Length ? Topics[source] : [];
        var rows = Filter(entries, query, severity);
        var skip = exclude.Trim();
        if (skip.Length != 0) rows = rows.Where(x => !x.Contains(skip, StringComparison.OrdinalIgnoreCase));
        if (terms.Length != 0) rows = rows.Where(MatchesTopic);
        return rows.ToArray();

        bool MatchesTopic(string line)
        {
            foreach (var term in terms)
                if (line.Contains(term, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }

    public static (int Warnings, int Errors) CountLevels(string[] entries)
    {
        int warnings = 0, errors = 0;
        foreach (var line in entries)
        {
            switch (Level(line))
            {
                case 1: warnings++; break;
                case 2: errors++; break;
            }
        }
        return (warnings, errors);
    }

    public static string Totals(string[] entries)
    {
        var (warnings, errors) = CountLevels(entries);
        // Share only counts, never free text, timestamps, file or device names.
        return $"日志尾部共 {entries.Length} 条记录\n警告 {warnings} 条\n错误及严重错误 {errors} 条";
    }
}
