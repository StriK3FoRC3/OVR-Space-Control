// Program: self-test checks for the stick block's decision (StickLock): dead zone, capture only with centered sticks, first start, re-apply, Lock sticks off.
using System.Numerics;

internal static partial class Program
{
    private static void StickLockChecks()
    {
        // Dead zone: both sticks, each axis.
        bool zone = StickLock.Centered(0, default) && StickLock.Centered(.14f, new(-.14f, .14f)) && !StickLock.Centered(.15f, default) && !StickLock.Centered(0, new(0, -.5f)) && !StickLock.Centered(0, new(.2f, 0));
        // A deflected stick delays the capture until both sticks are centered; the set runs at normal priority meanwhile.
        var held = StickLock.Decide(true, true, false, true, false, false);
        var centeredAgain = StickLock.Decide(true, true, false, true, true, false);
        bool delays = held is { Capture: false, Pending: true, Reassert: false } && centeredAgain is { Capture: true, Pending: false, Reassert: false };
        // An applied capture stays while the user turns with the stick; a re-apply happens only with centered sticks, otherwise it waits (pending) instead.
        var turning = StickLock.Decide(true, true, true, true, false, false);
        var dueCentered = StickLock.Decide(true, true, true, true, true, true);
        var dueHeld = StickLock.Decide(true, true, true, true, false, true);
        bool reapply = turning is { Capture: true, Pending: false, Reassert: false } && dueCentered is { Capture: true, Pending: false, Reassert: true } && dueHeld is { Capture: false, Pending: true, Reassert: false };
        // First start (the set did not run last tick, so the sticks are not known): one tick at normal priority, then the gate; a stick held at the start keeps it pending.
        var fresh = StickLock.Decide(true, true, false, false, true, false);
        var held2 = StickLock.Decide(true, true, false, true, false, false);
        bool firstStart = fresh is { Capture: false, Pending: true } && held2.Pending && !held2.Capture && StickLock.Decide(true, true, false, true, true, false).Capture;
        // Lock sticks off, or no turn set: never captured, never pending, whatever the sticks do.
        bool lockOff = true;
        foreach (bool captured in new[] { false, true })
            foreach (bool known in new[] { false, true })
                foreach (bool centered in new[] { false, true })
                    foreach (bool due in new[] { false, true })
                        lockOff &= StickLock.Decide(true, false, captured, known, centered, due) == new StickLockStep(false, false, false) &&
                            StickLock.Decide(false, true, captured, known, centered, due) == new StickLockStep(false, false, false);
        Check(zone && delays && reapply && firstStart && lockOff,
            "The stick block waits for both sticks to be centered (dead zone 0.15): a deflected stick delays the capture, a re-apply and the first start are gated, Lock sticks off never captures");

        // A run after the dashboard closed: the user keeps turning with the stick for 1.2 s. Nothing is captured or re-applied while it is deflected, the app's features see pending
        // for that time, and the capture comes as soon as the stick is centered; then it is re-applied every 150 ms until the window ends.
        long closed = 10_000;
        bool captured2 = false, sticksRead = false, noCaptureWhileHeld = true, pendingWhileHeld = true, appliedAtCenter = false, reapplied = false, windowEnds = true;
        int done = 0, reapplies = 0;
        long firstCapture = -1;
        for (long now = closed; now <= closed + 6000; now += 15)
        {
            bool deflected = now - closed < 1200;
            bool due = StickLock.ReassertDue(closed, now, done);
            var step = StickLock.Decide(true, true, captured2, sticksRead, !deflected, due);
            if (due) done = StickLock.ReassertsAfter(closed, now, done);
            if (deflected)
            {
                noCaptureWhileHeld &= !step.Capture && !step.Reassert;
                pendingWhileHeld &= step.Pending;
            }
            else if (firstCapture < 0 && step.Capture)
            {
                firstCapture = now;
                appliedAtCenter = now - closed is >= 1200 and <= 1230;
            }
            if (step.Reassert)
            {
                reapplies++;
                reapplied |= !deflected;
                windowEnds &= now - closed <= StickLock.ReassertWindowMs;
            }
            captured2 = step.Capture;
            sticksRead = true;
        }
        Check(noCaptureWhileHeld && pendingWhileHeld && appliedAtCenter && reapplied && windowEnds && reapplies is >= 10 and <= 12,
            $"After the dashboard closes a stick held down is never captured (the features ignore it), the capture comes as soon as it is centered and is re-applied about every 150 ms for 3 s ({reapplies} re-applies)");

        // No replay: far after the close nothing is due, a late start or a 1 s stall skips the overdue slots instead of firing one per tick.
        bool noLate = !StickLock.ReassertDue(closed, closed + 10_000, 0) && !StickLock.ReassertDue(closed, closed + 3001, 5);
        int lateReasserts = 0, lateDone = 0;
        bool lateCaptured = false;
        for (int tick = 0; tick < 10; tick++)
        {
            long now = closed + 5000 + tick * 16; // the set first becomes active 5 s after the close
            bool due = StickLock.ReassertDue(closed, now, lateDone);
            var step = StickLock.Decide(true, true, lateCaptured, tick > 0, true, due);
            if (due) lateDone = StickLock.ReassertsAfter(closed, now, lateDone);
            if (step.Reassert) lateReasserts++;
            lateCaptured = step.Capture;
        }
        int stallReasserts = 0, stallDone = 0;
        bool stallCaptured = true;
        foreach (long at in new long[] { 0, 16, 32, 1032, 1048, 1064, 1080, 1096, 1112, 1128 }) // a 1 s gap after the third tick
        {
            long now = closed + at;
            bool due = StickLock.ReassertDue(closed, now, stallDone);
            var step = StickLock.Decide(true, true, stallCaptured, true, true, due);
            if (due) stallDone = StickLock.ReassertsAfter(closed, now, stallDone);
            if (step.Reassert) stallReasserts++;
            stallCaptured = step.Capture;
        }
        Check(noLate && lateReasserts <= 1 && stallReasserts <= 5 && StickLock.ReassertsAfter(closed, closed + 1000, 3) == 7,
            $"A late start or a stalled frame does not replay the overdue re-applies ({lateReasserts} after a late start, {stallReasserts} around a 1 s stall)");

        // A stick action that was not delivered does not count as centered; after 1 s undelivered the capture happens anyway.
        bool undelivered = !StickLock.GateOpen(0, default, false, 0) && !StickLock.GateOpen(0, default, false, 1000) && StickLock.GateOpen(0, default, false, 1001) &&
            StickLock.GateOpen(.1f, default, true, 0) && !StickLock.GateOpen(.5f, default, true, 5000);
        Check(undelivered && !StickLock.Decide(true, true, false, true, StickLock.GateOpen(0, default, false, 500), false).Capture &&
            StickLock.Decide(true, true, false, true, StickLock.GateOpen(0, default, false, 1500), false).Capture,
            "An undelivered stick is not centered; undelivered for more than 1000 ms the capture is applied anyway");
    }
}
