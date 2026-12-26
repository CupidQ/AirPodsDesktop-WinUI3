namespace AirPodsDesktop.Services;

/// <summary>A source is a live media session, not a package. Two browser tabs may have the same ID.</summary>
internal sealed class MediaSources<T> where T : class
{
    private readonly List<T> _order = [];

    public IReadOnlyList<T> Reconcile(IEnumerable<T> sessions)
    {
        var incoming = sessions.Distinct<T>(ReferenceEqualityComparer.Instance).ToArray();
        var live = new HashSet<T>(incoming, ReferenceEqualityComparer.Instance);
        _order.RemoveAll(s => !live.Contains(s));
        foreach (var session in _order) live.Remove(session);
        foreach (var session in incoming)
            if (live.Remove(session)) _order.Add(session);
        return _order;
    }
}
