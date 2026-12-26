using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;

internal static class AnalysisWindow
{
    public static Reading[] Recent(IEnumerable<Reading> source, int seconds)
    {
        var last = source.LastOrDefault();
        if (last.Device == null || seconds < 1) return [];
        return source.Where(r => r.Segment == last.Segment && r.Device.Model == last.Device.Model &&
            r.At <= last.At && (last.At - r.At).TotalSeconds < seconds).ToArray();
    }
}
