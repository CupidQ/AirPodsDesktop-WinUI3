namespace AirPodsDesktop.Studio;

// Only component choices, never activity records or the rest of the user's preferences.
internal sealed class ModuleHistory
{
    private const int Capacity = 20;
    private readonly List<string[]> _past = [];
    public string[]? Undo => _past.LastOrDefault();

    public void Saved(string[] previous, bool undo)
    {
        if (undo) _past.RemoveAt(_past.Count - 1);
        else
        {
            _past.Add(previous);
            if (_past.Count > Capacity) _past.RemoveAt(0);
        }
    }
}
