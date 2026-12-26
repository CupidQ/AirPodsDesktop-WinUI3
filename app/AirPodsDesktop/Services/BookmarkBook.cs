namespace AirPodsDesktop.Services;

internal sealed record Mark(long Id, TimeSpan At, string Note)
{
    public override string ToString() => $"{MediaTime.Format(At)}    {Note}";
}

/// <summary>Temporary per-track notes. Immutable rows can be shared between undo snapshots.</summary>
internal sealed class BookmarkBook
{
    public const int Limit = 80;
    private long _next;
    private Mark[] _rows = [];
    public IReadOnlyList<Mark> Rows => _rows;

    public Mark? Add(TimeSpan at, string note)
    {
        if (_rows.Length >= Limit || at < TimeSpan.Zero) return null;
        var row = new Mark(++_next, at, note.Trim());
        Set(_rows.Append(row));
        return row;
    }

    private void Set(IEnumerable<Mark> rows) => _rows = rows.OrderBy(x => x.At).ThenBy(x => x.Id).ToArray();
}
