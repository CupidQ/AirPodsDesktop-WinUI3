using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class FocusTests
{
    public static void Run(Action<string, Action> check)
    {
        check("No rest is scheduled after the final round", () =>
        {
            var plan = FocusPlan.Create(25, 4, 5);
            Equal(100, plan.WorkTotal);
            Equal(15, plan.RestTotal);
            Equal(115, plan.Minutes);
            Equal(0, FocusPlan.Create(20, 1, 10).RestTotal);
            Equal(new FocusPlan(180, 1, 60), FocusPlan.Create(200, 0, 65));
        });
        check("Changing one phase leaves subsequent work and breaks intact", () =>
        {
            var t = new ListeningTimer();
            t.Start(25, 0, 4, 5);
            t.Adjust(5);
            Equal(120 * 60_000L, t.Remaining);
            Equal(105 * 60_000L, t.WorkLeft);
            Equal(15 * 60_000L, t.RestLeft);
            t.Stop();
            Equal(0L, t.Remaining);
        });
        check("Stopping and sleeping do not count as manual interruptions", () =>
        {
            var t = new ListeningTimer();
            t.Pause(0);
            Equal(false, t.Paused);
            t.Start(5, 200);
            t.Tick(10201, true);
            Equal(true, t.InterruptedBySleep);
            Equal(0, t.Interruptions);
            t.Stop();
            Equal(false, t.Paused || t.Waiting || t.Resting || t.InterruptedBySleep);
        });
        check("An idle wait emits one state change and backward timestamps do not repeat elapsed time", () =>
        {
            var t = new ListeningTimer { WearOnly = true };
            int changes = 0;
            t.Changed += () => changes++;
            t.Start(1, 0);
            t.Tick(1000, false);
            int initial = changes;
            t.Tick(2000, false);
            t.Tick(3000, false);
            Equal(initial, changes);
            t.Tick(4000, true);
            t.Tick(3500, true);
            t.Tick(5000, true);
            Equal(58_000L, t.Left);
        });
        check("Ear changes close the previous interval at the actual event time", () =>
        {
            var t = new ListeningTimer { WearOnly = true };
            t.Start(1, 0);
            Equal(true, t.Waiting);
            t.ObserveWear(1400, true);
            Equal(false, t.Waiting);
            t.ObserveWear(2200, false);
            t.ObserveWear(2600, true);
            t.Tick(3000, true);
            Equal(58_800L, t.Left);
        });
        check("A pause between ticks credits work up to the press but never the paused interval", () =>
        {
            var t = new ListeningTimer();
            t.Start(1, 0);
            t.Pause(720);
            Equal(59280L, t.Left);
            t.Pause(32150);
            t.Tick(33000, true);
            Equal(58430L, t.Left);
            Equal(1, t.Interruptions);
        });
        check("Small dispatcher delays carry across a boundary without stretching the plan", () =>
        {
            var t = new ListeningTimer();
            t.Start(1, 0, 2, 1);
            for (int i = 1; i <= 5; i++) t.Tick(i * 10000L, true);
            t.Tick(59900, true);
            t.Tick(60800, true);
            Equal(true, t.Resting);
            Equal(59200L, t.Left);
            Equal(119200L, t.Remaining);
            Equal(60000L, t.CompletedMs);
        });
        check("Pausing then skipping a break keeps the next work interval paused and respects ear state", () =>
        {
            var t = new ListeningTimer { WearOnly = true };
            t.Start(1, 0, 2, 5, true);
            t.Adjust(-5);
            t.Tick(1000, true);
            t.Pause(2200);
            t.ObserveWear(2300, false);
            t.SkipRest(2800);
            Equal(true, t.Paused && t.Waiting);
            Equal(2, t.Round);
            Equal(0, t.Interruptions);
            t.Pause(6000);
            t.Tick(7000, false);
            Equal(60000L, t.Left);
        });
        check("End notifications see the committed state of the next phase", () =>
        {
            var t = new ListeningTimer();
            t.Start(1, 0, 2, 1);
            var observed = new List<(bool, bool, bool, int)>();
            t.Finished += ended => observed.Add((ended.WasResting, ended.Complete, t.Resting, t.Round));
            for (int i = 1; i <= 18; i++) t.Tick(i * 10000L, true);
            Equal((false, false, true, 1), observed[0]);
            Equal((true, false, false, 2), observed[1]);
            Equal((false, true, false, 2), observed[2]);
            Equal(3, observed.Count);
        });
        check("Zero-break plans proceed straight to work without fabricating a rest event", () =>
        {
            var t = new ListeningTimer();
            var phases = new List<ListeningTimer.Boundary>();
            t.Finished += phases.Add;
            t.Start(1, 0, 3, 0);
            for (int i = 1; i <= 18; i++) t.Tick(i * 10000L, true);
            Equal(3, phases.Count);
            Equal(false, phases.Any(p => p.WasResting));
            Equal(true, phases[2].Complete);
            Equal(0L, t.Remaining);
        });
        check("A blank or fractional number never silently changes the plan", () =>
        {
            Equal(false, FocusPlan.TryRead(double.NaN, 1, 5, out _));
            Equal(false, FocusPlan.TryRead(5, 2.2, 0, out _));
            Equal(false, FocusPlan.TryRead(10, 3, 4.9, out _));
            Equal(true, FocusPlan.TryRead(180, 12, 60, out var plan));
            Equal(2820, plan.Minutes);
        });
        check("Disabling the wear requirement resumes from now without crediting a lost connection", () =>
        {
            var t = new ListeningTimer { WearOnly = true };
            t.Start(1, 0, worn: false);
            t.SetWearRequirement(false, 4500, false);
            t.Tick(6000, false);
            Equal(58500L, t.Left);
            t.SetWearRequirement(true, 6500, false);
            Equal(true, t.Waiting);
            t.Tick(9000, false);
            Equal(58000L, t.Left);
            Equal(0, t.Interruptions);
        });
        check("An overnight estimate shows the date and time in the local zone", () =>
        {
            var start = new DateTimeOffset(new DateTime(2025, 1, 1, 23, 50, 0, DateTimeKind.Local));
            Equal(start.AddMinutes(5).ToString("HH:mm"), FocusPlan.LocalEnd(start, 5 * 60_000));
            Equal(start.AddMinutes(20).ToString("MM-dd HH:mm"), FocusPlan.LocalEnd(start, 20 * 60_000));
        });
        check("A single pause or ear event renders exactly one consistent state", () =>
        {
            var t = new ListeningTimer { WearOnly = true };
            t.Start(1, 0, worn: true);
            var states = new List<(bool, bool)>();
            t.Changed += () => states.Add((t.Waiting, t.Paused));
            t.ObserveWear(500, false);
            t.Pause(750);
            t.SetWearRequirement(false, 900, false);
            Equal(3, states.Count);
            Equal((true, false), states[0]);
            Equal((true, true), states[1]);
            Equal((false, true), states[2]);
        });
        check("A full twelve-round plan stays exact through irregular event intervals", () =>
        {
            var t = new ListeningTimer();
            int boundaries = 0;
            t.Finished += _ => boundaries++;
            t.Start(1, 0, 12, 1);
            long ms = 0;
            for (int i = 0; i < 5000 && t.Active; i++)
            {
                ms += 941 + i % 71;
                t.Tick(ms, false);
                Equal(Math.Max(0L, 23 * 60_000L - ms), t.Remaining);
            }
            Equal(23, boundaries);
            Equal(12, t.CompletedRounds);
            Equal(12 * 60_000L, t.CompletedMs);
            Equal(12, t.Log.Count);
        });
        check("Current work, extended work and future rounds have one shared projected finish", () =>
        {
            var now = new DateTimeOffset(2026, 3, 7, 23, 55, 0, TimeSpan.Zero);
            var t = new ListeningTimer();
            t.Start(25, 0, 3, 5);
            t.Adjust(5);
            t.Tick(3400, true);
            var slots = t.Plan.Upcoming(now, t).ToArray();
            Equal(3, slots.Length);
            Equal(now.AddMilliseconds(t.Left), slots[0].Until);
            Equal(now.AddMilliseconds(t.Remaining), slots[^1].Until);
            Equal(slots[0].Until.AddMinutes(5), slots[1].From);
        });
        check("The schedule omits completed work and is suppressed until a pause ends", () =>
        {
            var now = DateTimeOffset.UnixEpoch;
            var t = new ListeningTimer();
            t.Start(1, 0, 2, 1);
            for (int i = 1; i <= 6; i++) t.Tick(i * 10000, false);
            var slot = t.Plan.Upcoming(now, t).Single();
            Equal(2, slot.Round);
            Equal(now.AddMinutes(1), slot.From);
            t.Pause(61000);
            Equal(false, t.Plan.Upcoming(now, t).Any());
            t.Pause(62000);
            t.SkipRest(63000);
            Equal(now, t.Plan.Upcoming(now, t).Single().From);
        });
    }
}
