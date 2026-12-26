namespace AirPodsDesktop.Services;

/// <summary>UI-thread decisions for the radio. Only Serial is read from native callback threads.</summary>
internal sealed class ScanCycle
{
    private enum Phase { Idle, Starting, Active, Stopping }
    private Phase _phase;
    private int _serial;
    private bool _restart;
    public int Serial => Volatile.Read(ref _serial);
    public bool Active => _phase == Phase.Active;
    public bool Requested => _phase is Phase.Starting or Phase.Active || _restart;
    public bool Pending => _phase is Phase.Starting or Phase.Stopping;
    public bool Starting => _phase == Phase.Starting;
    public bool Stopping => _phase == Phase.Stopping;
    public bool Queued => _restart;
    public string Action => _phase switch
    {
        Phase.Starting => "取消启动",
        Phase.Stopping when _restart => "取消恢复",
        Phase.Stopping => "停止后恢复扫描",
        _ => Requested ? "暂停扫描" : "开始扫描"
    };
    public string? Transition => _phase switch
    {
        Phase.Starting => "正在启动扫描…",
        Phase.Stopping when _restart => "扫描停止后将自动恢复",
        Phase.Stopping => "正在停止扫描…",
        _ => null
    };

    public bool RequestStart()
    {
        if (_phase == Phase.Stopping) _restart = true;
        if (_phase != Phase.Idle) return false;
        Interlocked.Increment(ref _serial);
        _restart = false;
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
        _restart = false;
        if (_phase is Phase.Idle or Phase.Stopping) return false;
        _phase = Phase.Stopping;
        return true;
    }

    public bool Complete(int serial)
    {
        if (_phase == Phase.Idle || serial != Serial) return false;
        _phase = Phase.Idle;
        return true;
    }

    public bool CanResume(int serial) => serial == Serial && _phase == Phase.Idle && _restart;
}
