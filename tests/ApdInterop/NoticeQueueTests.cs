using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class NoticeQueueTests
{
    public static void Run(Action<string, Action> check)
    {
        check("Repeated broadcasts are bounded by notification category and preserve the last value", () =>
        {
            var queue = new NoticeQueue();
            for (int i = 0; i < 2000; i++) queue.Offer(new(NoticeKind.Lid, "lid", i.ToString(), i));
            Equal(1, queue.Count);
            Equal("1999", queue.Take(2000)!.Detail);
            queue.Offer(new(NoticeKind.Focus, "focus", "", 2001));
            Equal<Notice?>(null, queue.Take(2002));
            Equal("lid", queue.Current!.Title);
            queue.Dismiss();
            Equal("focus", queue.Take(2002)!.Title);
            queue.Clear();
            Equal<Notice?>(null, queue.Current);
        });
        check("Low battery and focus boundaries go before lid events and remain stable on ties", () =>
        {
            var queue = new NoticeQueue();
            foreach (var kind in new[] { NoticeKind.Lid, NoticeKind.Focus, NoticeKind.LowBattery, NoticeKind.Break })
                queue.Offer(new(kind, "", "", 0));
            foreach (var expected in new[] { NoticeKind.Focus, NoticeKind.LowBattery, NoticeKind.Break, NoticeKind.Lid })
            {
                Equal(expected, queue.Take(0)!.Kind);
                queue.Dismiss();
            }
        });
        check("Expiry after suspension discards stale lid and link warnings before delivery", () =>
        {
            var queue = new NoticeQueue();
            foreach (var kind in Enum.GetValues<NoticeKind>()) queue.Offer(new(kind, "", "", 20));
            Equal(true, queue.Take(40000)!.Kind is NoticeKind.Focus or NoticeKind.LowBattery);
            Equal(1, queue.Count);
            queue.Dismiss();
            Equal<Notice?>(null, queue.Take(90000));
            Equal(0, queue.Count);
        });
        check("An identical visible alert does not queue itself and obsolete items are cancellable", () =>
        {
            var queue = new NoticeQueue();
            queue.Offer(new(NoticeKind.Lost, "disconnect", "", 0));
            queue.Take(1);
            queue.Offer(new(NoticeKind.Lost, "disconnect", "", 500));
            Equal(0, queue.Count);
            queue.Offer(new(NoticeKind.Lid, "lid", "", 501));
            queue.Cancel(NoticeKind.Lost);
            Equal<Notice?>(null, queue.Current);
            queue.Cancel(NoticeKind.Lid);
            Equal(0, queue.Count);
        });
        check("Focusing clears regular messages but retains the timer boundary", () =>
        {
            var queue = new NoticeQueue();
            queue.Offer(new(NoticeKind.LowBattery, "low", "", 0));
            queue.Take(0);
            queue.Offer(new(NoticeKind.Focus, "focus", "", 0));
            queue.Offer(new(NoticeKind.Lid, "", "", 0));
            queue.OnlyTimer();
            Equal<Notice?>(null, queue.Current);
            Equal(NoticeKind.Focus, queue.Take(1)!.Kind);
            Equal(0, queue.Count);
        });
    }
}
