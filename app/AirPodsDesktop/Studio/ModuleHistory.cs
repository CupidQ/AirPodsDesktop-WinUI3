namespace AirPodsDesktop.Studio;

// Only component choices, never activity records or the rest of the user's preferences.
internal sealed class ModuleHistory
{
    private const int Capacity = 20;
    private readonly List<string[]> _past = [];
    public string[]? Undo => _past.LastOrDefault();

    private readonly List<string[]> _future = [];
    public string[]? Redo => _future.LastOrDefault();
    public enum Operation { Change, Back, Forward }

    public void Saved(string[] previous, Operation operation)
    {
        if (operation == Operation.Back)
        {
            _past.RemoveAt(_past.Count - 1);
            _future.Add(previous);
        }
        else
        {
            if (operation == Operation.Forward) _future.RemoveAt(_future.Count - 1);
            else _future.Clear();
            _past.Add(previous);
            if (_past.Count > Capacity) _past.RemoveAt(0);
        }
    }
}
