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
        check("Multiple words match in any order and ignore casing, with continuous-only filtering", () =>
        {
            var now = DateTimeOffset.Now;
            ListeningTimer.Entry[] rows =
            [
                new(1, now, 1300, "Pad reading", 0), new(2, now, 3000, "reading pad", 1),
                new(3, now, 2000, "READING", 0)
            ];
            var q = new FocusQuery("read   PAD", 0, 1, true);
            Equal(1L, q.Apply(rows, now).Single().Id);
            Equal(2L, (q with { Continuous = false }).Apply(rows, now)[0].Id);
        });
        check("Rolling hour includes its lower boundary, excludes future rows and sorts ties by newest sequence", () =>
        {
            var now = new DateTimeOffset(2026, 4, 6, 11, 0, 0, TimeSpan.Zero);
            ListeningTimer.Entry[] rows =
            [
                new(1, now.AddMinutes(-60), 5000, "A", 0), new(2, now.AddMinutes(-61), 5000, "A", 0),
                new(3, now, 5000, "A", 0), new(4, now.AddSeconds(1), 5000, "A", 0)
            ];
            var q = new FocusQuery("", 2, 1, false);
            Equal("3,1", string.Join(",", q.Apply(rows, now).Select(row => row.Id)));
        });
        check("Seconds and date are retained for short sessions and local midnight", () =>
        {
            var now = DateTimeOffset.Now;
            Equal("1 秒", FocusReview.Elapsed(1000));
            Equal("1 分 2 秒", FocusReview.Elapsed(62000));
            var row = new ListeningTimer.Entry(1, now, 60000, "task", 0);
            Equal(true, row.ToString().StartsWith(now.ToString("MM-dd HH:mm")));
        });
        check("Anonymous export never carries task text, including multiline names", () =>
        {
            var row = new ListeningTimer.Entry(1, DateTimeOffset.Now, 69000, "secret\nname", 2);
            Equal(false, FocusReview.Export([row], true).Contains("secret"));
            Equal(true, FocusReview.Export([row], false).Contains("secret"));
            Equal("", FocusReview.Export([], true));
        });
        check("Task groups combine casing and whitespace but keep explicitly unnamed work separate", () =>
        {
            var rows = new ListeningTimer.Entry[]
            {
                new(1, default, 5000, "read", 1), new(2, default, 12000, " READ ", 0),
                new(3, default, 7000, "", 0), new(4, default, 8000, "未命名", 0)
            };
            var totals = FocusReview.Tasks(rows);
            Equal(3, totals.Length);
            Equal(2, totals[0].Count);
            Equal(17000L, totals[0].Milliseconds);
            Equal(32000L, totals.Sum(x => x.Milliseconds));
        });
        check("At capacity the next completion invalidates undo instead of dropping a recent entry", () =>
        {
            var t = new ListeningTimer();
            for (int i = 0; i < 60; i++)
            {
                t.Start(1, 0);
                t.Adjust(-5);
                t.Tick(1000, true);
            }
            var removed = t.Log[20];
            t.Remove(removed);
            t.Start(1, 0);
            t.Adjust(-5);
            t.Tick(1000, true);
            Equal(false, t.CanUndoRemove);
            Equal(60, t.Log.Count);
            Equal(false, t.Log.Contains(removed));
            Equal(61L, t.Log.Last().Id);
            Equal(61, t.CompletedRounds);
        });
        check("Clearing the journal inside a running plan preserves its work and current phase only", () =>
        {
            var t = new ListeningTimer { Subject = "notes" };
            t.Start(3, 0, 2, 1);
            t.Tick(2500, true);
            t.ClearJournal();
            Equal(true, t.Active);
            Equal(177500L, t.Left);
            Equal("", t.Subject);
            Equal(true, t.Journal);
            Equal(0, t.Log.Count);
        });
    }
}
