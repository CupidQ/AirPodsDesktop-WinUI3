namespace AirPodsDesktop.Studio;

internal static class ToolComparison
{
    public static string Compare(string before, string after, bool sampled, bool pinned)
    {
        static string[] Lines(string text, bool sampled)
        {
            var lines = text.ReplaceLineEndings("\n").Split('\n');
            // Ignore a moving sample range, but retain all status and result lines.
            var isReport = lines.Length >= 3 && (lines[0].StartsWith("当前记录 · ", StringComparison.Ordinal)
                || lines[0].StartsWith("历史快照 · ", StringComparison.Ordinal)) &&
                lines[1].StartsWith("有效观察 ", StringComparison.Ordinal);
            return sampled && isReport ? lines[2..] : lines;
        }

        var left = Lines(before, sampled);
        var right = Lines(after, sampled);
        var baseline = pinned ? "固定基准" : "上次结果";
        if (left.SequenceEqual(right)) return $"与{baseline}一致";
        var changes = right.Except(left).Select(row => "＋ " + row)
            .Concat(left.Except(right).Select(row => "－ " + row)).ToArray();
        if (changes.Length == 0) return $"与{baseline}的顺序或重复次数不同";
        return $"相对{baseline}\n" + string.Join("\n", changes.Take(6)) +
            (changes.Length > 6 ? $"\n另有 {changes.Length - 6} 行变化" : "");
    }
}
