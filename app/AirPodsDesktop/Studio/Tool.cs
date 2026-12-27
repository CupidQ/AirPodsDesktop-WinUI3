namespace AirPodsDesktop.Studio;

internal sealed record Tool
{
    private readonly Func<Task<string>>? _action;
    private readonly AnalysisMetric? _metric;

    private Tool(string group, string name, string hint)
    {
        Group = group;
        Name = name;
        Hint = hint;
        Key = $"{group} · {name}";
    }

    public Tool(string group, string name, string hint, Func<Task<string>> action,
        bool ReadOnly = true, bool Manual = false) : this(group, name, hint)
    {
        _action = action;
        this.ReadOnly = ReadOnly;
        this.Manual = Manual;
    }

    public Tool(string group, AnalysisMetric metric) : this(group, metric.Name, metric.Hint) =>
        _metric = metric;

    public string Group { get; }
    public string Name { get; }
    public string Hint { get; }
    public string Key { get; }
    public bool ReadOnly { get; init; } = true;
    public bool Manual { get; init; }
    public bool CanRefresh => ReadOnly && !Manual;
    public bool UsesSamples => _metric != null;
    public Task<string> Run(AnalysisWindow window) => _metric == null
        ? _action!() : Task.FromResult(window.Measure(_metric));
    public override string ToString() => Key;
}
