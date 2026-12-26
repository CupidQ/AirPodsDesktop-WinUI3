using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;

// Compile the same read-only tools against synthetic traces without WinUI or hardware.
internal static partial class Catalog
{
    private static Reading[] _samples = [];
    private static Task<string> Measure(Func<Reading[], string> metric) => Task.FromResult(AnalysisWindow.Describe(_samples, true, metric));
    private static class App
    {
        public static class Core
        {
            public static AppSettings GetSettings() => new(-80, 0, true, false, false, true);
        }
    }

    internal static string RunMetric(string name, params Reading[] samples)
    {
        _samples = samples;
        return SignalTools().Concat(WearTools()).Concat(PowerTools()).Concat(ChargeTools())
            .Single(tool => tool.Name == name).Run().GetAwaiter().GetResult();
    }

    public static void Exercise()
    {
        var tools = new List<Tool>();
        tools.AddRange(SignalTools());
        tools.AddRange(PowerTools());
        tools.AddRange(WearTools());
        tools.AddRange(ChargeTools());
        foreach (var tool in tools)
        {
            foreach (var kind in new[] { "missing", "charging", "wear", "changes" })
            {
                _samples = Enumerable.Range(0, kind == "missing" ? 2 : 160).Select(i =>
                {
                    var battery = kind == "missing" ? -1 : kind == "changes" ? (i % 11) * 10 : 70;
                    var left = new BatteryInfo(battery, kind == "charging", kind == "wear");
                    var right = left with { IsInEar = kind == "wear" || kind == "changes" && i % 2 == 0 };
                    var box = new CaseInfo(battery, left.IsCharging, left.IsCharging, i % 3 == 0);
                    return new Reading(DateTimeOffset.UnixEpoch.AddSeconds(i), new DeviceInfo(1, "Test",
                        left, right, box, (short)(-55 - i % 31)), 1);
                }).ToArray();
                var result = tool.Run().GetAwaiter().GetResult();
                if (string.IsNullOrWhiteSpace(result) || result.Contains("NaN") || result.Contains("∞"))
                    throw new InvalidOperationException($"Invalid {kind} output from {tool.Key}");
            }
        }
        Console.WriteLine($"Checked {tools.Count} tools with four traces each.");
    }
}
