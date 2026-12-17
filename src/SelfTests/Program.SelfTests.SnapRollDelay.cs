// Self-tests: Snap Roll delay and the lifted roll time cap (SnapRollDelayChecks, called by TestSnapRoll): the pure SnapRoller (ready-at, Waiting, queue, direction), the live path (nothing written before the start, Instant, every cancel path,
// the delay of the press, the safety-net refusal at the start, a 120 s roll), the settings (defaults, round trip, clamps, old files) and the Delay row (label, hint, steps, limits, reset, hold repeat, text fit).
using System.Numerics;

internal static partial class Program
{
    private static void SnapRollDelayChecks()
    {
        SnapDelayCoreChecks();
        SnapDelayLiveChecks();
        SnapDelayCancelChecks();
        SnapDelayRefusalChecks();
        SnapDelayNotReadyChecks();
        SnapLongRollChecks();
        SnapDelaySettingsChecks();
        SnapDelayPageChecks();
    }

    private static void SnapSetDelay(SmoothResetRig rig, int delayMs) => rig.Window.ApplySavedForTest(rig.Window.SettingsNow with { SnapRollDelayMs = delayMs });

    // The pure core: a press is ready at press time + its delay.
    private static void SnapDelayCoreChecks()
    {
        int begins = 0;
        (int Pivot, Vector3 Axis)? Begin() { begins++; return (0, Vector3.UnitX); }

        // Not one ms early, exactly at the ready-at time; Busy and Waiting while it waits; nothing is begun before.
        var roller = new SnapRoller(10);
        bool queued = roller.Roll(-1, SnapRollDirection.Sideways, 1000, 300);
        bool early = true;
        foreach (long now in new long[] { 1000, 1001, 1150, 1299 })
            early &= roller.Step(now, 5, false, 0, 0, 500, Begin, out _) == SnapRollEvent.None && roller.Busy && roller.Waiting && !roller.Running && !roller.Settling && roller.Queued == 1;
        int epochBefore = roller.Epoch;
        bool noBegin = begins == 0 && roller.Epoch == epochBefore;
        var ev = roller.Step(1300, 5, false, 0, 0, 500, Begin, out var start);
        Check(queued && early && noBegin && ev == SnapRollEvent.Started && begins == 1 && start.Epoch != 0 && start.Direction == SnapRollDirection.Sideways && roller.Running && !roller.Waiting && roller.Busy && roller.Queued == 0,
            "A press with a delay waits (Busy, Waiting, nothing begun, no epoch used) until exactly its ready-at time (press + delay): one ms before it is still waiting, then it starts");

        // Stop during the wait empties it.
        var stopped = new SnapRoller(11);
        stopped.Roll(-1, SnapRollDirection.ForwardBack, 500, 1000);
        stopped.Step(600, 1, false, 0, 0, 500, Begin, out _);
        bool was = stopped.Waiting;
        stopped.Stop();
        Check(was && !stopped.Busy && !stopped.Waiting && stopped.Queued == 0 && stopped.Step(5000, 2, false, 0, 0, 500, Begin, out _) == SnapRollEvent.None && begins == 1,
            "Stop during the wait drops the press: nothing is busy or waiting and nothing starts later");

        // Waiting is true at once after the press (before the next Step), and never for a press without a delay (also with a delay of 0 or less).
        var fresh = new SnapRoller(12);
        fresh.Roll(-1, SnapRollDirection.ForwardBack, 100, 50);
        bool waitsAtOnce = fresh.Waiting;
        fresh.Stop();
        fresh.Roll(-1, SnapRollDirection.ForwardBack, 100, 0);
        bool noDelay = !fresh.Waiting && fresh.Busy;
        fresh.Stop();
        fresh.Roll(-1, SnapRollDirection.ForwardBack, 100, -20);
        bool negative = !fresh.Waiting;
        Check(waitsAtOnce && noDelay && negative, "Waiting is true right after a delayed press, and never for a press with delay 0 (or less)");

        // Delay 0 behaves as before: a roll with no clock arguments starts at the first Step, whatever the clock says.
        var plain = new SnapRoller(13);
        plain.Roll(-1);
        plain.Roll(-1, SnapRollDirection.Turn);
        var first = plain.Step(0, 1, false, 0, 0, 500, Begin, out var plainStart);
        bool same = first == SnapRollEvent.Started && plainStart.Direction == SnapRollDirection.ForwardBack && plain.Queued == 1 && !plain.Waiting;
        var late = new SnapRoller(14);
        late.Roll(-1, SnapRollDirection.ForwardBack, 900_000, 0);
        Check(same && late.Step(5, 1, false, 0, 0, 500, Begin, out _) == SnapRollEvent.Started, "With delay 0 a press starts at the first step exactly as before, even if the step clock is older than the press");

        // A second press behind a running roll: it starts right after the settle when its time has passed, and waits when it has not.
        foreach (var (name, secondDelay, expectWait) in new[] { ("its time has passed", 300, false), ("its time has not come", 2000, true) })
        {
            var two = new SnapRoller(20);
            two.Roll(-1, SnapRollDirection.ForwardBack, 1000, 0);
            var started = two.Step(1000, 10, false, 0, 0, 500, Begin, out var firstStart);
            two.Roll(-2, SnapRollDirection.Turn, 1100, secondDelay); // ready at 1400 or 3100
            bool behind = started == SnapRollEvent.Started && !two.Waiting && two.Running && two.Queued == 1; // a running roll: nothing "waits for its delay"
            two.Step(1500, 11, true, firstStart.Epoch, firstStart.Angle, 500, Begin, out _); // acked: settling
            bool settling = two.Settling && !two.Waiting;
            bool notYet = two.Step(1600, 12, true, firstStart.Epoch, firstStart.Angle, 500, Begin, out _) == SnapRollEvent.None && two.Settling;
            var after = two.Step(1700, 14, true, firstStart.Epoch, firstStart.Angle, 500, Begin, out var secondStart);
            if (!expectWait)
                Check(behind && settling && notYet && after == SnapRollEvent.Started && secondStart.Direction == SnapRollDirection.Turn && secondStart.Epoch != firstStart.Epoch && MathF.Abs(secondStart.Angle + 2) < 1e-6f,
                    $"A press that waited behind a running roll starts at once after the settle ({name}), with its own direction");
            else
            {
                bool waits = after == SnapRollEvent.None && two.Waiting && two.Busy && !two.Running && !two.Settling && two.Step(3099, 15, true, 0, 0, 500, Begin, out _) == SnapRollEvent.None;
                var go = two.Step(3100, 16, true, 0, 0, 500, Begin, out var laterStart);
                Check(behind && settling && notYet && waits && go == SnapRollEvent.Started && laterStart.Direction == SnapRollDirection.Turn,
                    $"A press behind a running roll waits after the settle when {name}, and starts exactly at its ready-at time");
            }
        }

        // The queue: never more than MaxQueued entries; a waiting press is one of them (nothing runs: 16 presses fit in all, the 17th is ignored). Each keeps its direction and its own ready-at.
        var cap = new SnapRoller(30);
        bool four = cap.Roll(-1, SnapRollDirection.ForwardBack, 100, 400) && cap.Roll(-1, SnapRollDirection.Sideways, 100, 100) && cap.Roll(-1, SnapRollDirection.Turn, 100, 0);
        for (int i = 3; i < SnapRoller.MaxQueued; i++) four &= cap.Roll(-1, SnapRollDirection.ForwardBack, 100, 0);
        bool fifth = cap.Roll(-1, SnapRollDirection.ForwardBack, 100, 0);
        var directions = new List<SnapRollDirection>();
        long t = 100;
        bool waitedForFirst = true;
        while (cap.Busy && t < 100_000)
        {
            t += 10;
            var step = cap.Step(t, (int)(t / 10), true, cap.Epoch, cap.Angle, 0, Begin, out var s);
            if (t < 500 && step != SnapRollEvent.None) waitedForFirst = false; // the first press is ready at 500: the ones behind it wait for it
            if (step == SnapRollEvent.Started) directions.Add(s.Direction);
        }
        Check(four && !fifth && waitedForFirst && directions.Take(4).SequenceEqual([SnapRollDirection.ForwardBack, SnapRollDirection.Sideways, SnapRollDirection.Turn, SnapRollDirection.ForwardBack]) && directions.Count == SnapRoller.MaxQueued,
            "The queue never holds more than sixteen presses (a waiting one counts), the first press's delay holds the ones behind it, and every press keeps its direction");
    }

    // The live path: nothing is written before the start, the roll then ends where the same roll without a delay ends.
    private static void SnapDelayLiveChecks()
    {
        foreach (bool instant in new[] { false, true })
        {
            using var rig = SnapRig(instant: instant);
            using var twin = SnapRig(instant: instant);
            SnapSetDelay(rig, 300);
            var roller = rig.Window.SnapRollerForTest;
            var view = rig.Channel!.View;
            int commandBefore = view.ReadInt32(4), sequenceBefore = view.ReadInt32(708), epochBefore = roller.Epoch;
            long pressed = rig.Now;
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapPress(twin, DashboardAction.WristRollForward90);
            bool waitsAtOnce = roller.Busy && roller.Waiting && !roller.Running;
            long? startedAt = null;
            bool quiet = true;
            int writes = 0;
            for (int tick = 0; tick < 120 && startedAt is null; tick++)
            {
                writes += rig.Tick();
                twin.Tick();
                if (SnapBlockEpoch(rig) != 0) startedAt = rig.Now;
                else quiet &= roller.Waiting && view.ReadInt32(4) == commandBefore && view.ReadInt32(708) == sequenceBefore && roller.Epoch == epochBefore && RotationDegrees(rig.Rotation) < 1e-6 && rig.Translation == Vector3.Zero;
            }
            int? ticks = SnapRun(rig);
            SnapRun(twin);
            string kind = instant ? "Instant" : "Smooth";
            Check(waitsAtOnce && quiet && writes == 0 && startedAt is { } at && at >= pressed + 300 && at < pressed + 300 + 12 && ticks is not null && SnapSame(rig.Rotation, twin.Rotation) && SnapSame(rig.Rotation, SnapQuarter(SnapRightOf(rig.RawOrientation), -90)),
                $"{kind}: a press with a 300 ms delay writes nothing to the driver (no command, no flight write, no turn block) until the delay is over (started {(startedAt ?? 0) - pressed} ms after the press), then the roll ends where the roll without a delay ends");
        }

        // The delay is the one set at the press: changing the setting during the wait does not move it. A second press behind it keeps its own.
        using (var rig = SnapRig(instant: true))
        {
            SnapSetDelay(rig, 300);
            var roller = rig.Window.SnapRollerForTest;
            long pressed = rig.Now;
            SnapPress(rig, DashboardAction.WristRollForward45);
            for (int i = 0; i < 40; i++) rig.Window.Act(DashboardAction.SnapRollDelayUp); // 2300 ms now
            bool changed = rig.Window.SettingsNow.SnapRollDelayMs == 2300;
            long? startedAt = null;
            for (int tick = 0; tick < 100 && startedAt is null; tick++)
            {
                rig.Tick();
                if (SnapBlockEpoch(rig) != 0) startedAt = rig.Now;
            }
            // And the other way: a long delay set at the press is kept when the setting goes down to 0.
            SnapRun(rig);
            SnapSetDelay(rig, 600);
            long second = rig.Now;
            SnapPress(rig, DashboardAction.WristRollForward45);
            rig.Window.Act(DashboardAction.SnapRollDelayDown);
            for (int i = 0; i < 20; i++) rig.Window.Act(DashboardAction.SnapRollDelayDown);
            long? secondAt = null;
            int epoch = rig.Window.SnapRollerForTest.Epoch;
            for (int tick = 0; tick < 100 && secondAt is null; tick++)
            {
                rig.Tick();
                if (rig.Window.SnapRollerForTest.Epoch != epoch) secondAt = rig.Now;
            }
            Check(changed && startedAt is { } a && a >= pressed + 300 && a < pressed + 300 + 12 && secondAt is { } b && b >= second + 600 && b < second + 600 + 12 && rig.Window.SettingsNow.SnapRollDelayMs == 0,
                $"The delay of a press is the one set when it was pressed: a later change of the setting does not move it (started {(startedAt ?? 0) - pressed} ms and {(secondAt ?? 0) - second} ms after the presses)");
        }

        // Presses queue with their delays: the second one is ready long before the first roll is over and starts right after the settle.
        using (var rig = SnapRig(instant: true))
        {
            SnapSetDelay(rig, 100);
            SnapPress(rig, DashboardAction.WristRollForward45, DashboardAction.WristRollForward45);
            int? ticks = SnapRun(rig);
            Check(ticks is not null && SnapSame(rig.Rotation, SnapQuarter(SnapRightOf(rig.RawOrientation), -90)), "Two delayed presses both roll (two times forward 45 is forward 90)");
        }
    }

    // Every cancel path drops a press that waits for its delay: nothing rolls later, no epoch is used.
    private static void SnapDelayCancelChecks()
    {
        void Cancelled(string name, SmoothResetRig rig, Action cancel, bool level = true)
        {
            SnapSetDelay(rig, 400);
            var roller = rig.Window.SnapRollerForTest;
            int epochBefore = roller.Epoch;
            SnapPress(rig, DashboardAction.WristRollForward90);
            for (int tick = 0; tick < 8; tick++) rig.Tick();
            bool waiting = roller.Waiting && SnapBlockEpoch(rig) == 0;
            cancel();
            bool dropped = !roller.Busy && SnapBlockEpoch(rig) == 0;
            for (int tick = 0; tick < 120; tick++) rig.Tick(); // well past the 400 ms
            rig.DriverRuns(60);
            Check(waiting && dropped && !roller.Busy && roller.Epoch == epochBefore && SnapBlockEpoch(rig) == 0 && (!level || RotationDegrees(rig.Rotation) < .01),
                $"{name}: a press that waits for its delay is dropped and nothing rolls later (waiting {waiting}, epoch kept {roller.Epoch == epochBefore}, {RotationDegrees(rig.Rotation):0.00} degrees)");
        }

        using (var rig = SnapRig()) Cancelled("Reset", rig, () => rig.Window.ResetPlaySpaceForTest());
        using (var rig = SnapRig(TeleportMode.SpaceDrag3D))
        {
            ulong held = 0;
            rig.Window.HoldForTest = origin => held = origin;
            Cancelled("A real Action press (3D Space Drag hold)", rig, () => rig.Tick(PadPressed()));
            Check(held == 1, "The Action press started the 3D hold that dropped the waiting press");
        }
        using (var rig = SnapRig()) Cancelled("A gimmick turned on", rig, () => rig.Window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage));
        using (var rig = SnapRig()) Cancelled("Disconnect", rig, () => rig.Window.DisconnectForTest());
        using (var rig = SnapRig(TeleportMode.SpaceDrag3D))
        {
            // The wrist Upright with a tilt: the press is dropped and the turn does not wait for fresh publishes (no roll ever ran): as long as the same Upright without a press.
            var tilt = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(.4f, .2f, -1)), 50f * MathF.PI / 180f);
            using var twin = SnapRig(TeleportMode.SpaceDrag3D);
            foreach (var r in new[] { rig, twin }) { r.SetOffset(tilt, Vector3.Zero); r.Tick(); }
            SnapSetDelay(rig, 400);
            var roller = rig.Window.SnapRollerForTest;
            int epochBefore = roller.Epoch;
            SnapPress(rig, DashboardAction.WristRollForward90);
            for (int tick = 0; tick < 5; tick++) { rig.Tick(); twin.Tick(); }
            bool waiting = roller.Waiting;
            rig.Window.Act(DashboardAction.WristUpright);
            twin.Window.Act(DashboardAction.WristUpright);
            bool dropped = !roller.Busy && SnapBlockEpoch(rig) == 0;
            int rigTicks = 0, twinTicks = 0;
            while (rigTicks < 200 && MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation) >= .01f) { rig.Tick(); rigTicks++; }
            while (twinTicks < 200 && MainWindow.TiltAngle(Vector3.UnitY, twin.Rotation) >= .01f) { twin.Tick(); twinTicks++; }
            for (int tick = 0; tick < 120; tick++) rig.Tick();
            Check(waiting && dropped && rigTicks < 200 && rigTicks == twinTicks && roller.Epoch == epochBefore && SnapBlockEpoch(rig) == 0 && MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation) < .01f,
                $"The wrist Upright drops a press that waits for its delay and turns upright in {rigTicks} ticks, the same as with no press ({twinTicks}): it does not wait for roll publishes");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, SmoothTurned, SmoothFar))
        {
            rig.Tick();
            SnapSetDelay(rig, 400);
            var roller = rig.Window.SnapRollerForTest;
            int epochBefore = roller.Epoch;
            SnapPress(rig, DashboardAction.WristRollForward45);
            for (int tick = 0; tick < 5; tick++) rig.Tick();
            bool waiting = roller.Waiting;
            rig.Window.Act(DashboardAction.WristSmoothReset);
            bool dropped = !roller.Busy && SnapBlockEpoch(rig) == 0;
            bool landed = SmoothFly(rig, press: false) is not null;
            Check(waiting && dropped && landed && !roller.Busy && roller.Epoch == epochBefore && SnapBlockEpoch(rig) == 0, "Smooth Reset's start drops a press that waits for its delay, and the flight lands with no roll afterwards");
        }
        // Not a cancel path: a mode change or opening a page does not drop the press.
        using (var rig = SnapRig())
        {
            SnapSetDelay(rig, 300);
            SnapPress(rig, DashboardAction.WristRollForward90);
            rig.Tick();
            rig.Window.SelectMode(TeleportMode.SpaceDrag3D);
            rig.Window.Act(DashboardAction.Gimmicks);
            bool kept = rig.Window.SnapRollerForTest.Waiting;
            Check(kept && SnapRun(rig) is not null && RotationDegrees(rig.Rotation) > 89.99, "A mode change and opening a page during the wait do not drop the press: it rolls after the delay");
        }
    }

    // The safety net: what refuses a press refuses its start too (time passes between the two).
    private static void SnapDelayRefusalChecks()
    {
        using (var rig = SnapRig())
        {
            SnapSetDelay(rig, 300);
            var roller = rig.Window.SnapRollerForTest;
            int epochBefore = roller.Epoch;
            SnapPress(rig, DashboardAction.WristRollForward90, DashboardAction.WristRollForward90);
            bool waiting = roller.Waiting && roller.Queued == 2;
            rig.Window.StartCustomPlaybackForTest(new SavedPattern([Vector3.Zero, Vector3.UnitX], 100000)); // refused from now on: the press was fine when it was made
            string? said = null;
            for (int tick = 0; tick < 80 && roller.Busy; tick++) // the roll step alone: the pattern's own tick work needs SteamVR
            {
                rig.DriverRuns(1);
                rig.Window.UpdateSnapRollForTest();
                if (!roller.Busy) said = rig.Window.ReadyTextsForTest().Ready;
            }
            Check(waiting && !roller.Busy && roller.Queued == 0 && said == "Stop the pattern to roll." && roller.Epoch == epochBefore && SnapBlockEpoch(rig) == 0 && RotationDegrees(rig.Rotation) < 1e-6,
                $"A press that was fine when it was made is refused at its start when a pattern plays by then: the roll and the queue are dropped with the refusal text (said \"{said}\")");
        }
        // Without a refusal in between the same start goes through, and the start of a queued roll behind a running one is checked too.
        using (var rig = SnapRig(instant: true))
        {
            SnapSetDelay(rig, 100);
            var roller = rig.Window.SnapRollerForTest;
            SnapPress(rig, DashboardAction.WristRollForward45, DashboardAction.WristRollForward45);
            for (int tick = 0; tick < 100 && SnapBlockEpoch(rig) == 0; tick++) rig.Tick();
            rig.Window.StartCustomPlaybackForTest(new SavedPattern([Vector3.Zero, Vector3.UnitX], 100000)); // after the first roll began: the queued one is refused when it would start
            int? ticks = null;
            for (int tick = 1; tick <= 200 && ticks is null; tick++)
            {
                rig.DriverRuns(1);
                rig.Window.UpdateSnapRollForTest();
                if (!roller.Busy) ticks = tick;
            }
            Check(ticks is not null && !roller.Busy && SnapSame(rig.Rotation, SnapQuarter(SnapRightOf(rig.RawOrientation), -45)) && rig.Window.ReadyTextsForTest().Ready == "Stop the pattern to roll.",
                "The start of a queued roll behind a running one is refused too: only the first 45 degrees were rolled");
        }
    }

    // A driver that is not Ready (a stalled display frame): a press that still waits for its delay keeps waiting; a press that is due and cannot start is dropped after the grace.
    private static void SnapDelayNotReadyChecks()
    {
        const string stopped = "Roll stopped. The driver stopped answering.";
        using (var rig = SnapRig(instant: true))
        {
            SnapSetDelay(rig, 10000);
            var roller = rig.Window.SnapRollerForTest;
            var view = rig.Channel!.View;
            long pressed = rig.Now;
            SnapPress(rig, DashboardAction.WristRollForward90);
            string before = rig.Window.ReadyTextsForTest().Ready;
            for (int tick = 0; tick < 100; tick++) rig.Tick();
            view.Write(160, 1); // not Ready for 3 s in the middle of the wait
            bool kept = true;
            for (int tick = 0; tick < 280; tick++) { rig.Tick(); kept &= roller.Waiting && SnapBlockEpoch(rig) == 0; }
            view.Write(160, 0);
            long? startedAt = null;
            for (int tick = 0; tick < 1200 && startedAt is null; tick++)
            {
                rig.Tick();
                if (SnapBlockEpoch(rig) != 0) startedAt = rig.Now;
            }
            int? ticks = SnapRun(rig);
            Check(kept && rig.Window.ReadyTextsForTest().Ready != stopped && rig.Window.ReadyTextsForTest().Ready == before && startedAt is { } at && at >= pressed + 10000 && at < pressed + 10000 + 30 && ticks is not null && SnapSame(rig.Rotation, SnapQuarter(SnapRightOf(rig.RawOrientation), -90)),
                $"A press that waits for its delay is not dropped while the driver is not Ready for 3 s: no text change, it starts {(startedAt ?? 0) - pressed} ms after the press and finishes");
        }
        using (var rig = SnapRig(instant: true))
        {
            SnapSetDelay(rig, 500);
            var roller = rig.Window.SnapRollerForTest;
            var view = rig.Channel!.View;
            int epochBefore = roller.Epoch;
            SnapPress(rig, DashboardAction.WristRollForward90);
            view.Write(160, 1); // not Ready from before the ready-at time until well past the grace
            for (int tick = 0; tick < 260; tick++) rig.Tick(); // about 2.9 s: due at 0.5 s, grace ends at about 2.0 s
            bool dropped = !roller.Busy && roller.Queued == 0 && rig.Window.ReadyTextsForTest().Ready == stopped && SnapBlockEpoch(rig) == 0;
            view.Write(160, 0);
            for (int tick = 0; tick < 120; tick++) rig.Tick();
            Check(dropped && !roller.Busy && roller.Epoch == epochBefore && SnapBlockEpoch(rig) == 0 && RotationDegrees(rig.Rotation) < 1e-6,
                "A due press that cannot start because the driver is not Ready is dropped after 1.5 s with the text; nothing was written and nothing rolls once the driver is Ready again");
        }
        // Pure: Due.
        var r = new SnapRoller(20);
        r.Roll(-1, SnapRollDirection.ForwardBack, 1000, 300);
        bool edge = !r.Due(1299) && r.Due(1300) && r.Due(5000);
        var plain = new SnapRoller(21);
        bool none = !plain.Due(0);
        plain.Roll(-1, SnapRollDirection.ForwardBack, 1000, 0);
        bool noDelay = plain.Due(long.MinValue + 1) && plain.Due(0);
        var running = new SnapRoller(22);
        running.Roll(-1, SnapRollDirection.ForwardBack, 0, 0);
        running.Step(0, 1, false, 0, 0, 500, () => (0, Vector3.UnitX), out _);
        running.Roll(-1, SnapRollDirection.ForwardBack, 0, 0);
        Check(edge && none && noDelay && running.Running && !running.Due(100000), "Due: false with nothing queued, true exactly at the ready-at time, always true without a delay, false while a roll runs");
    }

    // The roll time has no 3000 ms cap: a 120 s roll runs to its end (no give-up, the driver block holds 120 s).
    private static void SnapLongRollChecks()
    {
        using var rig = SnapRig(ms: 120000);
        SnapPress(rig, DashboardAction.WristRollForward90);
        rig.Tick();
        float seconds = rig.Channel!.View.ReadSingle(736);
        long begun = rig.Now;
        double mid = -1;
        int ticks = 0;
        bool stopped = false;
        while (rig.Window.SnapRollerForTest.Busy && ticks < 2000)
        {
            rig.Tick(ms: 400);
            ticks++;
            if (mid < 0 && rig.Now - begun >= 60000) mid = RotationDegrees(rig.Rotation);
            stopped |= rig.Window.ReadyTextsForTest().Ready.StartsWith("Roll stopped", StringComparison.Ordinal);
        }
        long took = rig.Now - begun;
        Check(MathF.Abs(seconds - 120f) < 1e-3f && !stopped && !rig.Window.SnapRollerForTest.Busy && took is > 119_000 and < 125_000 && mid is > 44 and < 46 && SnapSame(rig.Rotation, SnapQuarter(SnapRightOf(rig.RawOrientation), -90)),
            $"A 120 s roll runs to its end with no give-up: block {seconds:0.0} s, half way after 60 s ({mid:0.0} degrees), done after {took / 1000.0:0.0} s");
    }

    private static void SnapDelaySettingsChecks()
    {
        string path = Path.Combine(Path.GetTempPath(), $"space-teleporter-snaproll-delay-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            file.Save(new AppSettings { SnapRollDelayMs = 1250, SnapRollMs = 120000 });
            bool roundTrip = file.Load() is { SnapRollDelayMs: 1250, SnapRollMs: 120000 };
            using var loaded = new MainWindow(connectOnShow: false);
            loaded.ApplySavedForTest(file.Load());
            bool applied = loaded.SettingsNow is { SnapRollDelayMs: 1250, SnapRollMs: 120000 } && loaded.PanelStateNow is { SnapRollDelayMs: 1250, SnapRollMs: 120000 };
            using var tooHigh = new MainWindow(connectOnShow: false);
            tooHigh.ApplySavedForTest(AppSettings.FreshDefaults with { SnapRollDelayMs = 99_999_999, SnapRollMs = 99_999_999 });
            using var tooLow = new MainWindow(connectOnShow: false);
            tooLow.ApplySavedForTest(AppSettings.FreshDefaults with { SnapRollDelayMs = -50 });
            Check(roundTrip && applied && tooHigh.SettingsNow is { SnapRollDelayMs: 600000, SnapRollMs: 600000 } && tooLow.SettingsNow.SnapRollDelayMs == 0,
                "The Snap Roll delay and a 120000 ms roll time survive a reload, and bad values are clamped when the window loads them (0..600000)");

            File.WriteAllText(path, "{ \"SnapRollPivot\": 2, \"SnapRollInstant\": true, \"SnapRollMs\": 900 }");
            var noKey = file.Load();
            File.WriteAllText(path, "{ \"SnapRollDelayMs\": 700 }");
            var onlyDelay = file.Load();
            File.WriteAllText(path, "{ \"SomersaultPivot\": 5, \"SomersaultInstant\": false, \"SomersaultMs\": 500 }");
            var old = file.Load();
            using var oldWindow = new MainWindow(connectOnShow: false);
            oldWindow.ApplySavedForTest(old);
            Check(noKey is { SnapRollDelayMs: 1500, SnapRollMs: 900, SnapRollInstant: true } && onlyDelay is { SnapRollDelayMs: 700, SnapRollMs: 2000 } && old is { SnapRollDelayMs: 1500, SnapRollMs: 500 } && old.SnapRollPivot == DragPivot.FirstTracker + 2 && oldWindow.SettingsNow.SnapRollDelayMs == 1500,
                "A file without the delay key gives 1500, one with it keeps it, and the Somersault migration still works with the default delay");
        }
        finally { File.Delete(path); }
    }

    private static void SnapDelayPageChecks()
    {
        int page = Gimmicks.SnapRollPage;
        using var window = new MainWindow(connectOnShow: false);
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + page);
        var shown = window.PanelStateNow with { TrackerNames = ["Vive Tracker 3.0 (LHR-0A1B2C3D)"] };
        var instant = shown with { SnapRollInstant = true };
        var row = DashboardPanel.GimmickRows(shown).First(r => r.Label == "Delay (ms)");
        var last = DashboardPanel.GimmickRows(shown)[^1];
        Check(row.Kind == RowKind.Stepper && row.Value == "1500" && DashboardPanel.GimmickHintText(shown).Contains("Wait after the press before the roll starts.") && row.Enabled && row.Action == DashboardAction.SnapRollDelayDown && row.Up == DashboardAction.SnapRollDelayUp && last == row &&
            DashboardPanel.GimmickRows(shown with { SnapRollDelayMs = 250 }).First(r => r.Label == "Delay (ms)").Value == "250" && DashboardPanel.GimmickRows(instant).First(r => r.Label == "Delay (ms)").Enabled &&
            DashboardPanel.GimmickRows(shown).First(r => r.Label == "Roll time (ms)").Value == "2000",
            "The Delay row is the last row of the Snap Roll page: label, hint, value text, enabled also while Rotation is Instant");
        bool hits = new[] { DashboardAction.SnapRollDelayDown, DashboardAction.SnapRollDelayUp }.All(action => ClickCentreGives(shown, action) && ClickCentreGives(instant, action) && HasTarget(instant, action)) &&
            ClickCentreGives(shown, DashboardAction.SnapRollTimeUp) && !HasTarget(instant, DashboardAction.SnapRollTimeUp);
        Check(hits, "The Delay buttons are hit by a click on both ends, also while Rotation is Instant (Roll time is silent then)");

        // Steps of 50, limits 0 and 600000, triple-press reset, hold repeat on its page only (also while Instant).
        window.ApplySavedForTest(window.SettingsNow with { SnapRollDelayMs = 0 }); // the default is 1500: put the floor in place first
        window.Act(DashboardAction.SnapRollDelayDown);
        bool floor = window.PanelStateNow.SnapRollDelayMs == 0;
        window.Act(DashboardAction.SnapRollDelayUp);
        window.Act(DashboardAction.SnapRollDelayUp);
        bool steps = window.PanelStateNow.SnapRollDelayMs == 100 && window.SettingsNow.SnapRollDelayMs == 100;
        window.ApplySavedForTest(window.SettingsNow with { SnapRollDelayMs = 599950 });
        window.Act(DashboardAction.SnapRollDelayUp);
        bool top = window.PanelStateNow.SnapRollDelayMs == 600000;
        window.Act(DashboardAction.SnapRollDelayUp);
        bool capped = window.PanelStateNow.SnapRollDelayMs == 600000 && window.SettingsNow.SnapRollDelayMs == 600000;
        window.Act(DashboardAction.SnapRollDelayDown);
        bool down = window.PanelStateNow.SnapRollDelayMs == 599950;
        var value = GimmickValuePoint(window.PanelStateNow, DashboardAction.SnapRollDelayDown);
        for (int press = 0; press < 3; press++)
        {
            window.PointerAt(value, true);
            window.PointerAt(value, false);
        }
        bool reset = window.PanelStateNow.SnapRollDelayMs == 1500;
        Check(floor && steps && top && capped && down && reset, "The Delay steps by 50 ms, stops at 0 and at 600000, and three presses on its value put it back to 1500");

        bool repeats = MainWindow.IsStepAction(DashboardAction.SnapRollDelayDown) && MainWindow.IsStepAction(DashboardAction.SnapRollDelayUp) && window.RepeatAllowedNow(DashboardAction.SnapRollDelayUp) && window.RepeatAllowedNow(DashboardAction.SnapRollDelayDown);
        window.Act(DashboardAction.SnapRollRotation);
        bool whileInstant = window.PanelStateNow.SnapRollInstant && window.RepeatAllowedNow(DashboardAction.SnapRollDelayUp) && !window.RepeatAllowedNow(DashboardAction.SnapRollTimeUp);
        window.Act(DashboardAction.SnapRollRotation);
        window.Act(DashboardAction.GimmickItem);
        bool onlyOnItsPage = !window.RepeatAllowedNow(DashboardAction.SnapRollDelayUp) && !window.RepeatAllowedNow(DashboardAction.SnapRollDelayDown);
        Check(repeats && whileInstant && onlyOnItsPage, "Holding the Delay buttons repeats on the Snap Roll page (also while Instant, when Roll time does not) and nowhere else");

        // Roll time goes past 3000 and loads 120000.
        window.Act(DashboardAction.GimmickItem + page);
        window.ApplySavedForTest(window.SettingsNow with { SnapRollMs = 3000 });
        window.Act(DashboardAction.SnapRollTimeUp);
        bool past = window.PanelStateNow.SnapRollMs == 3050;
        window.ApplySavedForTest(window.SettingsNow with { SnapRollMs = 120000 });
        bool loads = window.PanelStateNow.SnapRollMs == 120000 && window.SettingsNow.SnapRollMs == 120000;
        window.ApplySavedForTest(window.SettingsNow with { SnapRollMs = 599990 });
        window.Act(DashboardAction.SnapRollTimeUp);
        window.Act(DashboardAction.SnapRollTimeUp);
        Check(past && loads && window.PanelStateNow.SnapRollMs == 600000, "Roll time steps from 3000 to 3050, loads 120000 and stops at 600000");

        // The largest values fit their pills; a 120 s roll with a delay is a picture state of its own (previews).
        DashboardPanel.TextOverflows.Clear();
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            foreach (var state in new[] { shown with { SnapRollMs = 600000, SnapRollDelayMs = 600000 }, shown with { SnapRollMs = 120000, SnapRollDelayMs = 250 }, instant with { SnapRollDelayMs = 600000 }, shown with { SnapRollMs = 55550, SnapRollDelayMs = 99950 } })
                DashboardPanel.DrawSnapRollPage(graphics, state);
        Check(DashboardPanel.TextOverflows.Count == 0, "The largest Roll time and Delay values (600000) fit the stepper pills: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(6)));
        DashboardPanel.TextOverflows.Clear();
    }
}
