namespace AirPodsDesktop.Services;

internal sealed record QuickCommand(string Group, string Name, string Help, Action Invoke)
{
    public string Key => Group + " · " + Name;
    public override string ToString() => Key;
    public static IEnumerable<QuickCommand> Match(IEnumerable<QuickCommand> commands, string input)
    {
        var text = input.Trim();
        return commands.Where(x => (x.Key + " " + x.Help).Contains(text, StringComparison.OrdinalIgnoreCase));
    }
}
