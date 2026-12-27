namespace AirPodsDesktop.Services;

// Some projected IVectorView instances provide Size/GetAt but no IIterable.
// Asking LINQ to enumerate one can fail at runtime, even when Count and the indexer work.
internal static class PlatformView
{
    public static T[] Snapshot<T>(IReadOnlyList<T> source)
    {
        int count = source.Count;
        if (count == 0) return [];
        var result = new T[count];
        for (int i = 0; i < count; i++) result[i] = source[i];
        return result;
    }
}
