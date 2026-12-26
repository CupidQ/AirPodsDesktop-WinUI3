namespace AirPodsDesktop.Services;

/// <summary>UI-thread decisions for the radio. Only Serial is read from native callback threads.</summary>
internal sealed class ScanCycle
{
    private enum Phase { Idle, Starting, Active, Stopping }
    private Phase _phase;
    private int _serial;
    public int Serial => Volatile.Read(ref _serial);
    public bool Active => _phase == Phase.Active;
    public bool Requested => _phase is Phase.Starting or Phase.Active;
    public bool Pending => _phase is Phase.Starting or Phase.Stopping;

    public bool RequestStart()
    {
        if (_phase != Phase.Idle) return false;
        Interlocked.Increment(ref _serial);
        _phase = Phase.Starting;
        return true;
    }

    public bool Started(int serial)
    {
        if (serial != Serial || _phase != Phase.Starting) return false;
        _phase = Phase.Active;
        return true;
    }

    public bool RequestStop()
    {
        if (!Requested) return false;
        _phase = Phase.Stopping;
        return true;
    }

    public bool Complete(int serial)
    {
        if (_phase == Phase.Idle || serial != Serial) return false;
        _phase = Phase.Idle;
        return true;
    }
}
