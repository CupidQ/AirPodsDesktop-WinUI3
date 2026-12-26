namespace AirPodsDesktop.Services;

internal sealed record MediaCaption(string Title, string Artist)
{
    public static MediaCaption From(string? title, string? artist)
    {
        static string Line(string? raw, int limit)
        {
            var line = (raw ?? "").Replace('\n', ' ').Replace('\r', ' ').Trim();
            if (line.Length <= limit) return line;
            return line[..(char.IsHighSurrogate(line[limit - 1]) ? limit - 1 : limit)] + "…";
        }
        string name = Line(title, 512);
        return new(name.Length == 0 ? "未提供标题" : name, Line(artist, 256));
    }
}
