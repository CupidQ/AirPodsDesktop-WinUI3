using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class PlatformViewTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Windows display and session snapshots never request IIterable", () =>
        {
            var view = new IndexedOnly();
            var result = PlatformView.Snapshot(view);
            Equal("secondary,primary", string.Join(",", result));
            Equal(2, view.Reads);
            Equal(0, PlatformView.Snapshot(Array.Empty<int>()).Length);
        });
    }

    private sealed class IndexedOnly : IReadOnlyList<string>
    {
        public int Reads { get; private set; }
        public int Count => 2;
        public string this[int index]
        {
            get { Reads++; return index == 0 ? "secondary" : "primary"; }
        }
        public IEnumerator<string> GetEnumerator() => throw new InvalidCastException("No IIterable");
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
