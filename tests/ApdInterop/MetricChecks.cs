using AirPodsDesktop.Services;

namespace AirPodsDesktop.Studio;

// Compile the same read-only tools against synthetic traces without WinUI or hardware.
internal static class MetricChecks
{
    private static readonly AnalysisMetric[] Tools = SignalTools.Create(() => -80).Concat(PowerTools.Create())
        .Concat(WearTools.Create()).Concat(ChargeTools.Create()).ToArray();

    internal static string RunMetric(string name, params Reading[] samples) =>
        AnalysisWindow.Describe(samples, true, Tools.Single(t => t.Name == name).Evaluate);

    public static void Exercise()
    {
        if (Tools.Select(t => t.Name).Distinct().Count() != Tools.Length)
            throw new InvalidOperationException("Ambiguous diagnostic name");
        foreach (var tool in Tools)
        {
            foreach (var kind in new[] { "missing", "charging", "wear", "changes" })
            {
                var samples = Enumerable.Range(0, kind == "missing" ? 2 : 160).Select(i =>
                {
                    var battery = kind == "missing" ? -1 : kind == "changes" ? (i % 11) * 10 : 70;
                    var left = new BatteryInfo(battery, kind == "charging", kind == "wear");
                    var right = left with { IsInEar = kind == "wear" || kind == "changes" && i % 2 == 0 };
                    var box = new CaseInfo(battery, left.IsCharging, left.IsCharging, i % 3 == 0);
                    return new Reading(DateTimeOffset.UnixEpoch.AddSeconds(i), new DeviceInfo(1, "Test",
                        left, right, box, (short)(-55 - i % 31)), 1);
                }).ToArray();
                var result = AnalysisWindow.Describe(samples, true, tool.Evaluate);
                if (string.IsNullOrWhiteSpace(result) || result.Contains("NaN") || result.Contains("∞"))
                    throw new InvalidOperationException($"Invalid {kind} output from {tool.Name}");
            }
        }
        Console.WriteLine($"Checked {Tools.Length} tools with four traces each.");
    }
}
