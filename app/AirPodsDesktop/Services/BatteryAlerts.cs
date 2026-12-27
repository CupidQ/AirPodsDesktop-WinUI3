namespace AirPodsDesktop.Services;

internal sealed class BatteryAlerts
{
    private enum Level { Fresh, Low, Critical }
    private readonly Level[] _warned = new Level[3];
    private readonly int[] _thresholds = new int[3];
    private bool _charging;
    private int _target;
    private uint? _model;

    internal static (int Left, int Right, int Case) Limits(DesktopPreferences p)
    {
        int Limit(int custom) => custom >= 0 ? custom : p.LowThreshold;
        return (Limit(p.LeftThreshold), Limit(p.RightThreshold), p.CaseAlert ? Limit(p.BoxThreshold) : 0);
    }

    public void StopCharging() => _charging = false;

    public void Reset()
    {
        Array.Clear(_warned);
        _model = null;
        _charging = false;
        _wornSince = null;
    }

    private void SelectModel(uint model)
    {
        if (_model == model) return;
        Reset();
        _model = model;
    }

    public string? Check(DeviceInfo device, DesktopPreferences options)
    {
        SelectModel(device.Model);
        var limits = Limits(options);
        var left = Low(0, device.Left.Percent, device.Left.IsCharging, limits.Left,
            options.CriticalReminder, !options.WornAlertsOnly || device.Left.IsInEar);
        var right = Low(1, device.Right.Percent, device.Right.IsCharging, limits.Right,
            options.CriticalReminder, !options.WornAlertsOnly || device.Right.IsInEar);
        var box = Low(2, device.Case.Percent, device.Case.IsCharging, limits.Case, options.CriticalReminder);
        if (!left && !right && !box) return null;
        var warnings = new List<string>(3);
        if (left) warnings.Add($"左耳 {device.Left.Display}");
        if (right) warnings.Add($"右耳 {device.Right.Display}");
        if (box) warnings.Add($"充电盒 {device.Case.Display}");
        return string.Join("   ", warnings);
    }

    private bool Low(int index, int value, bool charging, int threshold, bool critical, bool eligible = true)
    {
        if (_thresholds[index] != threshold || charging || threshold == 0)
        {
            _thresholds[index] = threshold;
            _warned[index] = Level.Fresh;
        }
        if (value is < 0 or > 100 || threshold == 0 || charging) return false;
        // BLE reports in ten-point increments. A single step back above the
        // threshold may be rounding noise rather than a genuine new cycle.
        if (value >= threshold + 20) _warned[index] = Level.Fresh;
        if (!eligible || value > threshold) return false;
        var next = critical && value <= 10 ? Level.Critical : Level.Low;
        if (_warned[index] >= next) return false;
        _warned[index] = next;
        return true;
    }

    public bool FullyCharged(DeviceInfo info, int target = 100)
    {
        SelectModel(info.Model);
        if (_target != target)
        {
            _charging = false;
            _target = target;
        }
        if (info.IsAnyInEar)
        {
            _charging = false;
            return false;
        }
        if (info.Left.Percent is < 0 or > 100 || info.Right.Percent is < 0 or > 100) return false;
        var full = info.Left.Percent >= target && info.Right.Percent >= target;
        bool notify = full && _charging;
        if (full) _charging = false;
        else if ((info.Left.IsCharging && info.Left.Percent < target) ||
                 (info.Right.IsCharging && info.Right.Percent < target)) _charging = true;
        else if (!info.Left.IsCharging && !info.Right.IsCharging) _charging = false;
        return notify;
    }

    private long? _wornSince;
    private long _lastSample;
    public bool RestDue(bool wearing, long now)
    {
        if (!wearing || now - _lastSample > 5000) _wornSince = null;
        _lastSample = now;
        if (!wearing) return false;
        _wornSince ??= now;
        if (now - _wornSince.Value < 3_600_000) return false;
        _wornSince = now;
        return true;
    }

    public static string Progress(DeviceInfo? device, int goal)
    {
        if (device == null) return "等待耳机信号";
        if (!device.Left.IsAvailable || !device.Right.IsAvailable) return "等待双耳电量";
        int left = Math.Max(0, goal - device.Left.Percent);
        int right = Math.Max(0, goal - device.Right.Percent);
        if (left == 0 && right == 0) return "双耳已达标";
        static string Side(int gap) => gap == 0 ? "已达标" : $"还差 {gap} 个百分点";
        return $"左耳{Side(left)}   ·   右耳{Side(right)}";
    }
}
