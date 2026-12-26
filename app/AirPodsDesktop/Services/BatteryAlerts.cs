namespace AirPodsDesktop.Services;

internal sealed class BatteryAlerts
{
    private readonly bool[] _warned = new bool[3];
    private uint? _model;

    public string? Check(DeviceInfo device, DesktopPreferences options)
    {
        if (_model != device.Model)
        {
            Array.Clear(_warned);
            _model = device.Model;
        }
        var left = Low(0, device.Left.Percent, device.Left.IsCharging, options.LowThreshold);
        var right = Low(1, device.Right.Percent, device.Right.IsCharging, options.LowThreshold);
        var box = Low(2, device.Case.Percent, device.Case.IsCharging, options.CaseAlert ? options.LowThreshold : 0);
        if (!left && !right && !box) return null;
        return $"左耳 {device.Left.Display}   右耳 {device.Right.Display}   盒 {device.Case.Display}";
    }

    private bool Low(int index, int value, bool charging, int threshold)
    {
        if (value < 0) return false;
        var low = threshold > 0 && !charging && value <= threshold;
        var notify = low && !_warned[index];
        _warned[index] = low;
        return notify;
    }
}
