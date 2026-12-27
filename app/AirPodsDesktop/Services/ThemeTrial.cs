namespace AirPodsDesktop.Services;

/// <summary>Transient window appearance. The committed choice always belongs to the settings store.</summary>
internal sealed class ThemeTrial
{
    private long _start;
    private string? _saved;
    public string? Pending { get; private set; }
    public bool Active => Pending != null;

    public bool Preview(string saved, string value, long now)
    {
        if (value is not ("dark" or "light" or "system")) return false;
        _saved = saved;
        Pending = value == saved ? null : value;
        _start = now;
        return true;
    }

    public bool IsOutdated(string current) => Active && _saved != current;

    public int Remaining(long now)
    {
        if (!Active || now < _start) return 0;
        return (int)Math.Max(0, 20 - (now - _start) / 1000);
    }

    public string? Finish(string saved, long now, bool accept)
    {
        var value = accept && saved == _saved && Remaining(now) > 0 ? Pending : null;
        Pending = _saved = null;
        return value;
    }
}
