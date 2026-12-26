namespace AirPodsDesktop.Services;

internal sealed record QuickCommand(string Group, string Name, string Help, Action Invoke)
{
    public string Key => Group + " · " + Name;
    public override string ToString() => Key;
    public static IEnumerable<QuickCommand> Match(IEnumerable<QuickCommand> commands, string input)
    {
        var text = input.Trim();
        var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return commands.Where(command =>
        {
            var haystack = command.Key + " " + command.Help;
            return tokens.All(token => haystack.Contains(token, StringComparison.OrdinalIgnoreCase));
        }).OrderBy(x => text.Length == 0 ? 0 :
            x.Name.Equals(text, StringComparison.OrdinalIgnoreCase) ? 0 :
            x.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 1 :
            x.Name.Contains(text, StringComparison.OrdinalIgnoreCase) ? 2 : 3);
    }
}
