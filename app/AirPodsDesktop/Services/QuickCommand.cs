namespace AirPodsDesktop.Services;

internal sealed record QuickCommand(string Group, string Name, string Help, Action Invoke)
{
    public string Group { get; } = Group;
    public string Name { get; } = Name;
    public string Key { get; } = $"{Group} · {Name}";
    public override string ToString() => Key;
    public static IEnumerable<QuickCommand> Match(IEnumerable<QuickCommand> commands, string input)
    {
        var text = input.Trim();
        if (text.Length == 0) return commands;
        var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return commands.Where(c => SearchText.Matches(tokens, c.Key, c.Help))
            .OrderBy(c => SearchText.Rank(c.Name, text));
    }
}
