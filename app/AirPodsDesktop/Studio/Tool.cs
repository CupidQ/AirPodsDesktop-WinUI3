namespace AirPodsDesktop.Studio;

internal sealed record Tool(string Group, string Name, string Hint, Func<Task<string>> Run, bool ReadOnly = true, bool Manual = false)
{
    public bool CanRefresh => ReadOnly && !Manual;
    public string Group { get; } = Group;
    public string Name { get; } = Name;
    public string Key { get; } = $"{Group} · {Name}";
    public override string ToString() => Key;
}
