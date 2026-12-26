using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class BookmarkTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Same timestamp and note still produce independent rows", () =>
        {
            var b = new BookmarkBook();
            var a = b.Add(TimeSpan.FromSeconds(10), "one")!;
            var c = b.Add(TimeSpan.FromSeconds(10), "one")!;
            b.Add(TimeSpan.Zero, "intro");
            Equal(false, a == c);
            Equal(a, b.Rows[1]);
            Equal(c, b.Rows[2]);
        });
        check("Editing the second duplicate never changes the first", () =>
        {
            var b = new BookmarkBook();
            var a = b.Add(default, "same")!;
            var c = b.Add(default, "same")!;
            var next = b.Rename(c, "  new  ")!;
            Equal(a, b.Rows[0]);
            Equal("new", b.Rows[1].Note);
            Equal(c.Id, next.Id);
            Equal(true, b.Rename(c, "stale") == null);
        });
        check("Deleted duplicates return to their original position and capacity is enforced", () =>
        {
            var b = new BookmarkBook();
            var first = b.Add(default, "same")!;
            for (int i = 1; i < BookmarkBook.Limit; i++) b.Add(default, "same");
            Equal(false, b.Add(default, "too many") != null);
            Equal(true, b.Remove(first));
            Equal(first, b.RestoreRemoved()!);
            Equal(first, b.Rows[0]);
            Equal(80, b.Rows.Count);
            Equal(true, b.RestoreRemoved() == null);
        });
        check("Restoring a moved position preserves the edited note", () =>
        {
            var b = new BookmarkBook();
            var row = b.Add(TimeSpan.FromSeconds(2), "old")!;
            b.Rename(b.Move(row, TimeSpan.FromSeconds(3))!, "new");
            var restored = b.RestoreMove()!;
            Equal("new", restored.Note);
            Equal(row.At, restored.At);
            Equal(false, b.CanRestoreMove);
        });
        check("Combining same-second notes uses earliest time and skips overlong merges", () =>
        {
            var b = new BookmarkBook();
            b.Add(TimeSpan.FromSeconds(.9), "later");
            var first = b.Add(TimeSpan.FromSeconds(.2), "early")!;
            b.Add(TimeSpan.FromSeconds(.6), "early");
            b.Add(TimeSpan.FromSeconds(1), new string('x', 700));
            b.Add(TimeSpan.FromSeconds(1.5), new string('y', 700));
            Equal(2, b.Combine());
            Equal(3, b.Rows.Count);
            Equal(first.Id, b.Rows[0].Id);
            Equal("early / later", b.Rows[0].Note);
            Equal(700, b.Rows[2].Note.Length);
        });
        check("Undo and redo restore merges and direct deletion recovery", () =>
        {
            var b = new BookmarkBook();
            var a = b.Add(default, "early")!;
            var c = b.Add(default, "later")!;
            b.Combine();
            Equal(1, b.Rows.Count);
            Equal(true, b.Undo());
            Equal(c, b.Rows[1]);
            b.Redo();
            Equal(1, b.Rows.Count);
            b.Undo();
            b.Remove(a);
            b.RestoreRemoved();
            b.Undo();
            Equal(a, b.Removed!);
            Equal(c, b.Rows[0]);
            b.Add(default, "new");
            Equal(false, b.CanRedo);
        });
        check("Explicit clearing is undoable until the track or page changes", () =>
        {
            var b = new BookmarkBook();
            for (int i = 0; i < 24; i++) b.Add(default, i.ToString());
            int undone = 0;
            while (b.Undo()) undone++;
            Equal(BookmarkBook.UndoLimit, undone);
            b.Clear();
            Equal(0, b.Rows.Count);
            Equal(true, b.Undo());
            Equal(8, b.Rows.Count);
            b.Reset();
            Equal(false, b.CanRedo || b.CanUndo);
            Equal(0, b.Rows.Count);
            Equal(true, b.RestoreRemoved() == null);
        });
        check("Search combines note and timestamp without exposing other rows", () =>
        {
            var b = new BookmarkBook();
            var found = b.Add(TimeSpan.FromSeconds(130), "Intro guitar")!;
            b.Add(TimeSpan.FromSeconds(240), "Intro violin");
            Equal(found, b.Filter("  GUITAR 2：10 ").Single());
            Equal(2, b.Filter("  ").Count);
            Equal(0, b.Filter("violin guitar").Count);
        });
    }
}
