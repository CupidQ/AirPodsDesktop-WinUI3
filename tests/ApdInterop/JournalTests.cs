using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class JournalTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Two same-time entries cannot remove each other", () =>
        {
            var t = new ListeningTimer { Subject = "read" };
            for (int i = 0; i < 2; i++)
            {
                t.Start(1, 0);
                t.Adjust(-5);
                t.Tick(1000, true);
            }
            var first = t.Log[0];
            var second = t.Log[1];
            Equal(false, t.Remove(second with { }));
            Equal(true, t.Remove(second));
            Equal(true, ReferenceEquals(first, t.Log.Single()));
            Equal(false, t.Remove(second));
        });
        check("Undo restores the old chronological position without changing totals", () =>
        {
            var t = new ListeningTimer();
            for (int i = 0; i < 3; i++)
            {
                t.Start(1, 0);
                t.Adjust(-5);
                t.Tick(1000, true);
            }
            var row = t.Log[1];
            t.Remove(row);
            Equal(row, t.UndoRemove()!);
            Equal(row, t.Log[1]);
            Equal(false, t.CanUndoRemove);
            Equal(3, t.CompletedRounds);
            Equal(3000L, t.CompletedMs);
        });
        check("Opt out invalidates every undo reference, even after re-enabling", () =>
        {
            var t = new ListeningTimer { Subject = "private" };
            t.Start(1, 0);
            t.Adjust(-5);
            t.Tick(1000, true);
            t.Remove(t.Log.Single());
            t.Record(false);
            t.Record(true);
            Equal("", t.Subject);
            Equal(false, t.CanUndoRemove);
            Equal(0, t.Log.Count);
            Equal(1, t.CompletedRounds);
        });
    }
}
