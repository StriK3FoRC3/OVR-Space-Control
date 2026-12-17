// Self-tests: Snap Roll joins (TestSnapRollJoin): presses behind a running smooth roll join it (turn version 3), so you keep moving without a stop. The pure rules of SnapRoller, then the live path on SmoothResetRig.
using System.Numerics;

internal static partial class Program
{
    private static void SnapRollJoinChecks()
    {
        SnapJoinPureChecks();
        SnapJoinLiveChecks();
        SnapJoinDriverChecks();
    }

    private static (int Pivot, Vector3 Axis)? SnapJoinBegin() => (3, Vector3.UnitX);

    /// <summary>A roller with a smooth roll (<paramref name="radians"/>, <paramref name="rollMs"/>) started at t = 1000 and the presses in <paramref name="more"/> queued behind it.</summary>
    private static SnapRoller SnapJoinRoller(out SnapRollStart first, float radians = -MathF.PI / 2, int rollMs = 3000, params (float Radians, SnapRollDirection Direction, int Delay, bool Absolute)[] more)
    {
        var roller = new SnapRoller(500);
        roller.Roll(radians, SnapRollDirection.ForwardBack, 1000, 0, false);
        roller.Step(1000, 10, false, 0, 0, rollMs, SnapJoinBegin, out first);
        foreach (var p in more) roller.Roll(p.Radians, p.Direction, 1100, p.Delay, p.Absolute);
        return roller;
    }

    private static void SnapJoinPureChecks()
    {
        const float quarter = MathF.PI / 2;
        // Two +90: the second joins at once, same epoch, the totals add up (angle and seconds).
        var roller = SnapJoinRoller(out var first, -quarter, 3000, (-quarter, SnapRollDirection.ForwardBack, 0, false));
        var ev = roller.Step(1100, 11, true, 0, 0, 3000, SnapJoinBegin, out var joined, canJoin: true);
        Check(ev == SnapRollEvent.Joined && joined.Epoch == first.Epoch && joined.Pivot == first.Pivot && joined.Axis == first.Axis && MathF.Abs(joined.Angle + MathF.PI) < 1e-6f && joined.Seconds == 6f && roller.Queued == 0 && roller.Running && roller.Epoch == first.Epoch && MathF.Abs(roller.Angle + MathF.PI) < 1e-6f,
            "A press behind a running smooth roll joins it: same epoch, pivot and axis, the angle and the seconds are the totals");

        // Not allowed by the caller, or an instant roll now: the press stays queued.
        roller = SnapJoinRoller(out first, -quarter, 3000, (-quarter, SnapRollDirection.ForwardBack, 0, false));
        bool noCaller = roller.Step(1100, 11, true, 0, 0, 3000, SnapJoinBegin, out _) == SnapRollEvent.None && roller.Queued == 1;
        bool instantNow = roller.Step(1100, 11, true, 0, 0, 0, SnapJoinBegin, out _, canJoin: true) == SnapRollEvent.None && roller.Queued == 1;
        roller = SnapJoinRoller(out first, -quarter, 0, (-quarter, SnapRollDirection.ForwardBack, 0, false));
        bool instantRunning = first.Seconds == 0 && roller.Step(1100, 11, true, 0, 0, 3000, SnapJoinBegin, out _, canJoin: true) == SnapRollEvent.None && roller.Queued == 1;
        Check(noCaller && instantNow && instantRunning, "A press does not join when the caller does not allow it, when its roll time is 0 or when the running roll is instant");

        // The same direction and Absolute state; only the head of the queue may join, nothing behind a press that cannot join passes it.
        roller = SnapJoinRoller(out first, -quarter, 3000, (-quarter, SnapRollDirection.Sideways, 0, false), (-quarter, SnapRollDirection.ForwardBack, 0, false));
        bool direction = roller.Step(1100, 11, true, 0, 0, 3000, SnapJoinBegin, out _, canJoin: true) == SnapRollEvent.None && roller.Queued == 2;
        roller = SnapJoinRoller(out first, -quarter, 3000, (-quarter, SnapRollDirection.ForwardBack, 0, true), (-quarter, SnapRollDirection.ForwardBack, 0, false));
        bool absolute = roller.Step(1100, 11, true, 0, 0, 3000, SnapJoinBegin, out _, canJoin: true) == SnapRollEvent.None && roller.Queued == 2;
        roller = SnapJoinRoller(out first, -quarter, 3000, (-quarter, SnapRollDirection.ForwardBack, 0, false), (quarter, SnapRollDirection.Turn, 0, false), (-quarter, SnapRollDirection.ForwardBack, 0, false));
        bool order = roller.Step(1100, 11, true, 0, 0, 3000, SnapJoinBegin, out var partial, canJoin: true) == SnapRollEvent.Joined && MathF.Abs(partial.Angle + MathF.PI) < 1e-6f && roller.Queued == 2;
        Check(direction && absolute && order, "Only a press with the same direction and Absolute state joins, and only from the head of the queue (nothing passes a press that cannot join)");

        // Several presses join in one step; the delay of a press does not matter (it only holds a roll that starts from standstill).
        roller = SnapJoinRoller(out first, -quarter, 3000, (-quarter, SnapRollDirection.ForwardBack, 2000, false), (quarter / 2, SnapRollDirection.ForwardBack, 2000, false), (-quarter, SnapRollDirection.ForwardBack, 5000, false));
        ev = roller.Step(1100, 11, true, 0, 0, 3000, SnapJoinBegin, out joined, canJoin: true);
        Check(ev == SnapRollEvent.Joined && MathF.Abs(joined.Angle - (-quarter - quarter + quarter / 2 - quarter)) < 1e-5f && joined.Seconds == 12f && roller.Queued == 0 && !roller.Waiting,
            "Several presses join in one step, each adds its roll time, and a press with a long delay joins at once");

        // The limits: the total time within 600 s, the total angle within 100 turns; the press that would pass them stays queued (and starts as a roll of its own later).
        roller = SnapJoinRoller(out first, -quarter, 300_000, (-quarter, SnapRollDirection.ForwardBack, 0, false), (-quarter, SnapRollDirection.ForwardBack, 0, false));
        ev = roller.Step(1100, 11, true, 0, 0, 300_000, SnapJoinBegin, out joined, canJoin: true);
        bool timeCap = ev == SnapRollEvent.Joined && joined.Seconds == 600f && roller.Queued == 1;
        roller = SnapJoinRoller(out first, 600f, 3000, (40f, SnapRollDirection.ForwardBack, 0, false));
        bool angleCap = roller.Step(1100, 11, true, 0, 0, 3000, SnapJoinBegin, out _, canJoin: true) == SnapRollEvent.None && roller.Queued == 1;
        Check(timeCap && angleCap, "A join stays within 600 seconds and 100 turns in total");

        // A joined roll that is at its total angle early (+90, then -90 at once: total 0) is not complete before its planned time; a roll that was never joined completes as ever.
        roller = SnapJoinRoller(out first, -quarter, 3000, (quarter, SnapRollDirection.ForwardBack, 0, false));
        roller.Step(1100, 11, true, 0, 0, 3000, SnapJoinBegin, out joined, canJoin: true);
        bool early = roller.Step(1200, 12, true, joined.Epoch, 0, 3000, SnapJoinBegin, out _) == SnapRollEvent.None && roller.Running && roller.Step(6999, 20, true, joined.Epoch, 0, 3000, SnapJoinBegin, out _) == SnapRollEvent.None && roller.Running;
        bool atTime = roller.Step(7000, 21, true, joined.Epoch, 0, 3000, SnapJoinBegin, out _) == SnapRollEvent.None && roller.Settling;
        var plain = SnapJoinRoller(out var plainStart);
        bool plainAcks = plain.Step(1200, 11, true, plainStart.Epoch, plainStart.Angle, 3000, SnapJoinBegin, out _) == SnapRollEvent.None && plain.Settling;
        Check(early && atTime && plainAcks, "A joined roll whose ack is at the total angle early (+90 then -90) completes only at the planned time; a roll that was never joined completes at its ack");

        // The give-up goes with the planned end of the joined roll (3000 + 3000 ms and the grace), the ack that still moves keeps it waiting.
        roller = SnapJoinRoller(out first, -quarter, 3000, (-quarter, SnapRollDirection.ForwardBack, 0, false));
        roller.Step(1100, 11, true, 0, 0, 3000, SnapJoinBegin, out joined, canJoin: true);
        bool notYet = roller.Step(1000 + 6000 + SnapRoller.GiveUpMs, 30, false, 0, 0, 3000, SnapJoinBegin, out _) == SnapRollEvent.None;
        bool gaveUp = roller.Step(1000 + 6000 + SnapRoller.GiveUpMs + 1, 30, false, 0, 0, 3000, SnapJoinBegin, out _) == SnapRollEvent.GaveUp && !roller.Busy;
        roller = SnapJoinRoller(out first, -quarter, 3000, (-quarter, SnapRollDirection.ForwardBack, 0, false));
        roller.Step(1100, 11, true, 0, 0, 3000, SnapJoinBegin, out joined, canJoin: true);
        bool moves = roller.Step(5000, 30, true, joined.Epoch, -1f, 3000, SnapJoinBegin, out _) == SnapRollEvent.None && roller.Step(9500, 31, true, joined.Epoch, -1.2f, 3000, SnapJoinBegin, out _) == SnapRollEvent.None && roller.Running;
        Check(notYet && gaveUp && moves, "A joined roll gives up one second after its planned end, and a moving ack keeps it going");

        // Only a Running roll takes a join: a press during the settle starts a roll of its own (own epoch, own delay); Stop clears the joined state.
        roller = SnapJoinRoller(out first, -quarter, 3000, (-quarter, SnapRollDirection.ForwardBack, 0, false));
        roller.Step(1100, 11, true, 0, 0, 3000, SnapJoinBegin, out joined, canJoin: true);
        roller.Step(7000, 20, true, joined.Epoch, joined.Angle, 3000, SnapJoinBegin, out _);
        roller.Roll(-quarter, SnapRollDirection.ForwardBack, 7010, 0, false);
        bool settling = roller.Settling && roller.Step(7020, 21, true, joined.Epoch, joined.Angle, 3000, SnapJoinBegin, out _, canJoin: true) == SnapRollEvent.None && roller.Queued == 1;
        ev = roller.Step(7040, 24, true, joined.Epoch, joined.Angle, 3000, SnapJoinBegin, out var own, canJoin: true);
        bool ownRoll = ev == SnapRollEvent.Started && own.Epoch != joined.Epoch && MathF.Abs(own.Angle + quarter) < 1e-6f && own.Seconds == 3f;
        roller.Stop();
        roller.Roll(-quarter);
        roller.Step(8000, 30, false, 0, 0, 3000, SnapJoinBegin, out var after);
        bool cleared = roller.Step(8100, 31, true, after.Epoch, after.Angle, 3000, SnapJoinBegin, out _) == SnapRollEvent.None && roller.Settling; // a fresh roll completes at its ack again
        Check(settling && ownRoll && cleared, "A press during the settle is a roll of its own (new epoch), and Stop clears the joined state");

        Check(SnapRoller.MaxQueued == 16, "Sixteen presses may wait behind a roll");
    }

    /// <summary>Settings of the owner: right controller as Rotation point, Absolute on, roll time 3000 ms, delay 2000 ms.</summary>
    private static SmoothResetRig SnapJoinRig(int turnVersion = 4, int delay = 2000, bool instant = false)
    {
        var rig = SnapRig(pivot: DragPivot.RightController, ms: 3000, instant: instant, turnVersion: turnVersion);
        rig.SetDevice(2, new Vector3(.8f, 1.1f, -.6f));
        rig.Window.ApplySavedForTest(rig.Window.SettingsNow with { SnapRollAbsolute = true, SnapRollDelayMs = delay });
        rig.Tick();
        return rig;
    }

    /// <summary>Ticks until the roll block is written (the first press' delay is over). False: never.</summary>
    private static bool SnapJoinWaitStart(SmoothResetRig rig)
    {
        for (int tick = 0; tick < 600; tick++)
        {
            rig.Tick();
            if (SnapBlockEpoch(rig) != 0) return true;
        }
        return false;
    }

    /// <summary>The angle after every tick until nothing runs; epochs (changes of the block's epoch) and the smallest step while it turns between 2 and 170 degrees.</summary>
    private static (List<double> Angles, List<int> Epochs, double MinStep) SnapJoinTrace(SmoothResetRig rig, int limit = 3000)
    {
        var angles = new List<double>();
        var epochs = new List<int>();
        double previous = RotationDegrees(rig.Rotation), minStep = double.MaxValue;
        for (int tick = 0; tick < limit; tick++)
        {
            rig.Tick();
            int epoch = SnapBlockEpoch(rig);
            if (epoch != 0 && (epochs.Count == 0 || epochs[^1] != epoch)) epochs.Add(epoch);
            double angle = RotationDegrees(rig.Rotation);
            angles.Add(previous = angle);
            int n = angles.Count;
            if (n > 6 && angles[n - 7] > 2 && angle < 170) minStep = Math.Min(minStep, angle - angles[n - 7]); // over 6 ticks (66 ms): the driver publishes poses in between
            if (!rig.Window.SnapRollerForTest.Busy) break;
        }
        return (angles, epochs, minStep);
    }

    private static void SnapJoinLiveChecks()
    {
        // The owner's case: two +90 presses in Smooth mode are ONE motion to 180 degrees, no standstill at 90.
        foreach (string when in new[] { "both during the delay", "the second during the roll" })
        {
            using var rig = SnapJoinRig();
            using var twin = SnapJoinRig(turnVersion: 2); // the same presses on an old driver: two rolls one after another
            long pressed = rig.Now;
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapPress(twin, DashboardAction.WristRollForward90);
            if (when == "both during the delay")
            {
                for (int i = 0; i < 40; i++) { rig.Tick(); twin.Tick(); }
                SnapPress(rig, DashboardAction.WristRollForward90);
                SnapPress(twin, DashboardAction.WristRollForward90);
            }
            bool started = SnapJoinWaitStart(rig) && SnapJoinWaitStart(twin);
            if (when != "both during the delay")
            {
                for (int i = 0; i < 130; i++) { rig.Tick(); twin.Tick(); } // about 1.4 s into the roll
                SnapPress(rig, DashboardAction.WristRollForward90);
                SnapPress(twin, DashboardAction.WristRollForward90);
            }
            var view = rig.Channel!.View;
            var (angles, epochs, minStep) = SnapJoinTrace(rig);
            var (_, twinEpochs, twinMin) = SnapJoinTrace(twin);
            long took = rig.Now - pressed;
            Check(started && epochs.Count == 1 && twinEpochs.Count == 2 && minStep > .1 && twinMin < .02 && RotationDegrees(rig.Rotation) is > 179.99 and < 180.01 && SnapSame(rig.Rotation, twin.Rotation) && took is >= 7990 and < 8400
                && view.ReadSingle(732) is > -3.1417f and < -3.1415f && view.ReadSingle(736) == 6f,
                $"Two +90 presses in Smooth mode ({when}; right controller, Absolute, 3000 ms, delay 2000 ms) are one motion to 180 degrees with one epoch ({epochs.Count}; the old driver needs {twinEpochs.Count}) and no standstill (smallest step {minStep:0.000} degrees, old driver {twinMin:0.000}), ending {took} ms after the first press");
        }

        // +90 and then -90 at once: total 0, the roll is not over early (the ack is at 0 from the start) and nothing turns; +90, then -90 during the roll: it comes back and ends at the start.
        using (var rig = SnapJoinRig())
        {
            SnapPress(rig, DashboardAction.WristRollForward90, DashboardAction.WristRollBack90);
            bool started = SnapJoinWaitStart(rig);
            long startAt = rig.Now;
            for (int i = 0; i < 270; i++) rig.Tick(); // about 3 s in
            bool stillRunning = rig.Window.SnapRollerForTest.Running && RotationDegrees(rig.Rotation) < .01;
            var (_, epochs, _) = SnapJoinTrace(rig);
            Check(started && stillRunning && epochs.Count <= 1 && !rig.Window.SnapRollerForTest.Busy && RotationDegrees(rig.Rotation) < .01 && rig.Now - startAt >= 6000,
                $"+90 and -90 at once: total 0, the roll runs its planned time ({rig.Now - startAt} ms) instead of ending at once, and nothing turns");
        }
        using (var rig = SnapJoinRig())
        {
            SnapPress(rig, DashboardAction.WristRollForward90);
            bool started = SnapJoinWaitStart(rig);
            for (int i = 0; i < 130; i++) rig.Tick();
            double middle = RotationDegrees(rig.Rotation);
            SnapPress(rig, DashboardAction.WristRollBack90);
            var (angles, epochs, _) = SnapJoinTrace(rig);
            Check(started && middle > 5 && epochs.Count == 1 && angles.Max() > middle && RotationDegrees(rig.Rotation) < .01,
                $"-90 during a +90 roll joins it: the motion slows, turns back and ends at the start (was at {middle:0.0} degrees, highest {angles.Max():0.0})");
        }

        // A changed Rotation point or direction during the roll: the press is a roll of its own.
        foreach (string what in new[] { "Rotation point", "direction" })
        {
            using var rig = SnapJoinRig(delay: 0);
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapJoinWaitStart(rig);
            for (int i = 0; i < 60; i++) rig.Tick();
            int epochBefore = SnapBlockEpoch(rig);
            rig.SetDevice(1, new Vector3(-.5f, 1f, .2f));
            if (what == "Rotation point") rig.Window.ApplySavedForTest(rig.Window.SettingsNow with { SnapRollPivot = DragPivot.LeftController });
            else rig.Window.ApplySavedForTest(rig.Window.SettingsNow with { SnapRollDirection = SnapRollDirection.Turn });
            SnapPress(rig, DashboardAction.WristRollForward90);
            var (_, epochs, _) = SnapJoinTrace(rig);
            Check(epochBefore != 0 && epochs.Count >= 1 && epochs[^1] != epochBefore && epochs.Distinct().Count() == epochs.Count && !rig.Window.SnapRollerForTest.Busy,
                $"A changed {what} during the roll: the next press is a separate roll with its own epoch ({epochBefore}, then {string.Join(", ", epochs)})");
        }

        // Instant is unchanged: every press is its own roll.
        using (var rig = SnapJoinRig(delay: 0, instant: true))
        {
            int epochBefore = rig.Window.SnapRollerForTest.Epoch;
            SnapPress(rig, DashboardAction.WristRollForward90, DashboardAction.WristRollForward90);
            SnapJoinTrace(rig);
            Check(rig.Window.SnapRollerForTest.Epoch - epochBefore == 2 && RotationDegrees(rig.Rotation) is > 179.9 and < 180.1, "Instant rolls do not join: two epochs, 180 degrees");
        }

        // Cancels in a joined roll: Reset and a disconnect stop everything at once, nothing moves later, and a new press is a normal roll again.
        foreach (string how in new[] { "Reset", "Disconnect" })
        {
            using var rig = SnapJoinRig(delay: 0);
            SnapPress(rig, DashboardAction.WristRollForward90, DashboardAction.WristRollForward90);
            SnapJoinWaitStart(rig);
            for (int i = 0; i < 100; i++) rig.Tick();
            if (how == "Reset") rig.Window.ResetPlaySpaceForTest(); else rig.Window.DisconnectForTest();
            bool stopped = !rig.Window.SnapRollerForTest.Busy && SnapBlockEpoch(rig) == 0;
            for (int i = 0; i < 100; i++) rig.Tick();
            Check(stopped && !rig.Window.SnapRollerForTest.Busy && SnapBlockEpoch(rig) == 0, $"{how} in a joined roll stops it and nothing rolls later");
        }
    }

    private static void SnapJoinDriverChecks()
    {
        // Joins need turn version 3 (a turn version 2 driver counts as older: the hooks stand-in in TestFlight is not Outdated only with 3).
        using var older = new FlightStandIn(size: 840, flightVersion: 3, turnVersion: 2, bandVersion: 3);
        using var current = new FlightStandIn(size: 840, flightVersion: 3, turnVersion: 4, bandVersion: 3);
        older.Driver.Poll();
        current.Driver.Poll();
        Check(!older.Driver.SupportsTurnJoin && older.Driver.SupportsTurnPoint && current.Driver.SupportsTurnJoin && current.Driver.SupportsTurnPoint, "SupportsTurnJoin needs turn version 3");
    }
}
