namespace AirPodsDesktop.Studio;

internal sealed record Tool(string Group, string Name, string Hint, Func<Task<string>> Run, bool ReadOnly = true)
{
    public string Key => $"{Group} · {Name}";
    public override string ToString() => Key;
}
