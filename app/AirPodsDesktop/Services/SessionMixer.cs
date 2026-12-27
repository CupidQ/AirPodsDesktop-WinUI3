namespace AirPodsDesktop.Services;

internal sealed record MixerEntry(OutputDevice Device, string Label, bool Active, bool System, uint ProcessId);
internal sealed record MixerChoice(OutputDevice Device, string Name, bool Active)
{
    public override string ToString() =>
        $"{Name} · {(Device.Stamp.Muted ? "静音" : $"{Device.Stamp.Level}%")}" + (Active ? "" : " · 空闲");
}

internal sealed record MixerReply(MixerEntry[] Sessions, string? Error);

internal static class SessionMixer
{
    public static MixerChoice[] Choices(IEnumerable<MixerEntry> entries, Func<uint, string?> processName)
    {
        var names = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
        var result = new List<MixerChoice>();
        foreach (var entry in entries.Where(e => !string.IsNullOrWhiteSpace(e.Device.Stamp.Session) &&
            VolumeSafety.SameTarget(e.Device.Stamp, e.Device.Stamp)).OrderByDescending(e => e.Active)
            .DistinctBy(e => (e.Device.Stamp.Id, e.Device.Stamp.Session)))
        {
            string name = entry.System ? "系统声音" : Clean(entry.Label);
            if (name.Length == 0 && entry.ProcessId > 0) name = Clean(processName(entry.ProcessId));
            if (name.Length == 0) name = "未命名音频会话";
            int number = names.GetValueOrDefault(name) + 1;
            names[name] = number;
            if (number > 1) name += $"（{number}）";
            result.Add(new(entry.Device, name, entry.Active));
        }
        return result.ToArray();
    }

    private static string Clean(string? value)
    {
        value = value?.Trim();
        if (string.IsNullOrWhiteSpace(value) || value.StartsWith('@') || value.Contains('\\') ||
            value.Contains('/') || value.Any(char.IsControl)) return "";
        return value.Length <= 80 ? value : value[..(char.IsHighSurrogate(value[79]) ? 79 : 80)] + "…";
    }

    internal static string? ProcessName(uint id)
    {
        if (id is 0 or > int.MaxValue) return null;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)id);
            return process.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    public static bool SameSession(OutputStamp a, OutputStamp b) =>
        !string.IsNullOrEmpty(a.Session) && a.Session == b.Session && a.Id == b.Id;

    public static MixerChoice? Restore(IEnumerable<MixerChoice> choices, OutputStamp? selected) =>
        selected == null ? null : choices.FirstOrDefault(x => SameSession(x.Device.Stamp, selected));

    public static string MasterNotice(OutputStamp? master, OutputStamp app)
    {
        if (master == null || master.Id != app.Id) return "请在系统音量中核对当前输出。";
        if (master.Muted) return "系统输出已静音，调整应用不会解除系统静音。";
        if (master.Level == 0) return "系统总音量为零，请先检查系统音量。";
        return $"系统总音量 {master.Level}% · 应用音量独立调节";
    }
}
