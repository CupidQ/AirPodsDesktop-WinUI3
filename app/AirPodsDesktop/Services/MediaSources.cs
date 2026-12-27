namespace AirPodsDesktop.Services;

/// <summary>A source is a live media session, not a package. Two browser tabs may have the same ID.</summary>
internal sealed class MediaSources<T> where T : class
{
    private readonly List<T> _order = [];

    public IReadOnlyList<T> Reconcile(IEnumerable<T> sessions)
    {
        var incoming = sessions.Distinct<T>(ReferenceEqualityComparer.Instance).ToArray();
        var live = new HashSet<T>(incoming, ReferenceEqualityComparer.Instance);
        foreach (var session in _order)
            if (!live.Contains(session)) _numbers.Remove(session);
        _order.RemoveAll(s => !live.Contains(s));
        foreach (var session in _order) live.Remove(session);
        foreach (var session in incoming)
            if (live.Remove(session)) _order.Add(session);
        return _order;
    }

    public T? Select(T? selected, T? system, bool follow)
    {
        bool Contains(T? candidate) => candidate != null && _order.Any(s => ReferenceEquals(candidate, s));
        if (!follow && Contains(selected)) return selected;
        if (Contains(system)) return system;
        return follow ? null : _order.FirstOrDefault();
    }

    private readonly Dictionary<T, (string Label, int Number)> _numbers = new(ReferenceEqualityComparer.Instance);

    public string Label(T session, string name)
    {
        if (!_numbers.TryGetValue(session, out var value) || value.Label != name)
        {
            var used = _numbers.Values.Where(x => StringComparer.OrdinalIgnoreCase.Equals(x.Label, name))
                .Select(x => x.Number).ToHashSet();
            int number = 1;
            while (used.Contains(number)) number++;
            _numbers[session] = value = (name, number);
        }
        return value.Number == 1 ? name : $"{name}  ·  {value.Number}";
    }

    internal static string Readable(string? displayName, string? id)
    {
        var name = displayName?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            name = id?.Trim() ?? "";
            name = name[(Math.Max(name.LastIndexOf('\\'), name.LastIndexOf('/')) + 1)..];
            if (name.Contains('!')) name = name.Split('!')[0].Split('_')[0];
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        }
        name = name.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (name.Length == 0) return "媒体应用";
        return name.Length <= 96 ? name : name[..(char.IsHighSurrogate(name[95]) ? 95 : 96)] + "…";
    }
}
