namespace AirPodsDesktop.Services;

internal sealed class BatteryAlerts
{
    private readonly bool[] _warned = new bool[3];
    private bool _charging;
    private uint? _model;

    internal static (int Left, int Right, int Case) Limits(DesktopPreferences p)
    {
        int Limit(int custom) => custom >= 0 ? custom : p.LowThreshold;
        return (Limit(p.LeftThreshold), Limit(p.RightThreshold), p.CaseAlert ? Limit(p.BoxThreshold) : 0);
    }

    public string? Check(DeviceInfo device, DesktopPreferences options)
    {
        if (_model != device.Model)
        {
            Array.Clear(_warned);
            _charging = false;
            _model = device.Model;
        }
        var limits = Limits(options);
        var left = Low(0, device.Left.Percent, device.Left.IsCharging, limits.Left);
        var right = Low(1, device.Right.Percent, device.Right.IsCharging, limits.Right);
        var box = Low(2, device.Case.Percent, device.Case.IsCharging, limits.Case);
        if (!left && !right && !box) return null;
        var warnings = new List<string>(3);
        if (left) warnings.Add($"左耳 {device.Left.Display}");
        if (right) warnings.Add($"右耳 {device.Right.Display}");
        if (box) warnings.Add($"充电盒 {device.Case.Display}");
        return string.Join("   ", warnings);
    }

    private bool Low(int index, int value, bool charging, int threshold)
    {
        if (value < 0) return false;
        var low = threshold > 0 && !charging && value <= threshold;
        var notify = low && !_warned[index];
        _warned[index] = low;
        return notify;
    }

    public bool FullyCharged(DeviceInfo info)
    {
        var full = info.Left.Percent == 100 && info.Right.Percent == 100;
        var notify = full && _charging;
        if (full) _charging = false;
        else if (info.Left.IsCharging || info.Right.IsCharging) _charging = true;
        else if (info.IsAnyInEar) _charging = false;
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
}
