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
        if (_rows.Length >= Limit || at < TimeSpan.Zero || note.Length > NoteLimit) return null;
        var row = new Mark(++_next, at, note.Trim());
        Set(_rows.Append(row));
        return row;
    }

    private void Set(IEnumerable<Mark> rows) => _rows = rows.OrderBy(x => x.At).ThenBy(x => x.Id).ToArray();

    public Mark? Rename(Mark row, string note) => note.Length > NoteLimit ? null : Update(row, row with { Note = note.Trim() });

    private Mark? Update(Mark selected, Mark replacement)
    {
        if (!_rows.Contains(selected)) return null;
        if (selected == replacement) return selected;
        Set(_rows.Select(r => r == selected ? replacement : r));
        return replacement;
    }

    public Mark? Removed { get; private set; }

    public bool Remove(Mark row)
    {
        if (!_rows.Contains(row)) return false;
        Set(_rows.Where(x => x != row));
        Removed = row;
        return true;
    }

    public Mark? RestoreRemoved()
    {
        if (Removed is not { } row || _rows.Length >= Limit) return null;
        Set(_rows.Append(row));
        Removed = null;
        return row;
    }

    private (long Id, TimeSpan At)? _move;
    public bool CanRestoreMove => _move is { } previous && _rows.Any(row => row.Id == previous.Id);

    public Mark? Move(Mark row, TimeSpan at)
    {
        if (at < TimeSpan.Zero) return null;
        var changed = Update(row, row with { At = at });
        if (changed != null && changed.At != row.At) _move = (row.Id, row.At);
        return changed;
    }

    public Mark? RestoreMove()
    {
        if (_move is not { } previous || _rows.FirstOrDefault(x => x.Id == previous.Id) is not { } row) return null;
        var result = Update(row, row with { At = previous.At });
        _move = null;
        return result;
    }

    public const int NoteLimit = 1024;

    public int Combine()
    {
        var result = new List<Mark>(_rows.Length);
        foreach (var group in _rows.GroupBy(m => m.At.Ticks / TimeSpan.TicksPerSecond))
        {
            string note = string.Join(" / ", group.Select(m => m.Note).Where(x => x.Length > 0).Distinct());
            if (note.Length > NoteLimit) result.AddRange(group);
            else result.Add(group.First() with { Note = note });
        }
        int count = _rows.Length - result.Count;
        if (count > 0) Set(result);
        return count;
    }
}
