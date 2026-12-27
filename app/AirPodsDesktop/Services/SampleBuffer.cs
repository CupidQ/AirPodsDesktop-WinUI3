using AirPodsDesktop.Studio;
using System.Collections;

namespace AirPodsDesktop.Services;

// Only SessionHistory writes this UI-thread ring. Each segment belongs to
// one device and has strictly increasing timestamps. Clock resets start a
// new segment. Allocate small pages as needed, never resize a live trace.
internal sealed class SampleBuffer : IReadOnlyList<Reading>
{
    private const int PageSize = 240;
    private const int Capacity = 7200;
    private readonly Reading[]?[] _pages = new Reading[Capacity / PageSize][];
    private int _head;
    public int Count { get; private set; }
    public long Revision { get; private set; }

    public Reading this[int index]
    {
        get
        {
            if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
            int slot = (_head + index) % Capacity;
            return _pages[slot / PageSize]![slot % PageSize];
        }
    }

    internal void Append(Reading row)
    {
        int slot = (_head + Count) % Capacity;
        var page = _pages[slot / PageSize] ??= new Reading[PageSize];
        page[slot % PageSize] = row;
        if (Count < Capacity) Count++;
        else _head = (_head + 1) % Capacity;
        Revision++;
    }

    internal void Clear()
    {
        Array.Clear(_pages);
        _head = Count = 0;
        Revision++;
    }

    public Reading[] Recent(int seconds)
    {
        if (Count == 0 || seconds < 1) return [];
        var last = this[Count - 1];
        long cutoff = last.At.UtcTicks - seconds * TimeSpan.TicksPerSecond;
        int left = 0, right = Count - 1;
        while (left < right)
        {
            int mid = left + (right - left) / 2;
            var row = this[mid];
            if (row.Segment != last.Segment || row.At.UtcTicks <= cutoff) left = mid + 1;
            else right = mid;
        }
        return Snapshot(left);
    }

    public Reading[] ToArray() => Snapshot(0);

    // Snapshots may outlive the source pages while the chart is paused.
    private Reading[] Snapshot(int first)
    {
        if (first == Count) return [];
        var rows = new Reading[Count - first];
        CopyRows(first, rows);
        return rows;
    }

    private void CopyRows(int first, Span<Reading> rows)
    {
        int pos = 0;
        while (pos < rows.Length)
        {
            int slot = (_head + first + pos) % Capacity;
            int offset = slot % PageSize;
            int length = Math.Min(rows.Length - pos, PageSize - offset);
            _pages[slot / PageSize]!.AsSpan(offset, length).CopyTo(rows[pos..]);
            pos += length;
        }
    }

    public IEnumerator<Reading> GetEnumerator()
    {
        for (int i = 0; i < Count; i++) yield return this[i];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // Private to a single chart. Reading is synchronous and the chart
    // decides when to refresh, so incoming data cannot shift a paused view.
    internal sealed class PlotSnapshot(SampleBuffer source)
    {
        private Reading[] _storage = [];
        private long _revision = -1;
        private int _count;
        public ReadOnlySpan<Reading> Rows => _storage.AsSpan(0, _count);

        public bool Refresh()
        {
            if (_revision == source.Revision) return false;
            int count = source.Count;
            if (count == 0) _storage = [];
            else if (count > _storage.Length || count < _count)
            {
                // Grow in pages once enough samples exist. A short trace
                // never reserves the full two-hour capacity.
                int capacity = count < PageSize ? count : (count + PageSize - 1) / PageSize * PageSize;
                _storage = new Reading[capacity];
            }
            source.CopyRows(0, _storage.AsSpan(0, count));
            _count = count;
            _revision = source.Revision;
            return true;
        }
    }
}
