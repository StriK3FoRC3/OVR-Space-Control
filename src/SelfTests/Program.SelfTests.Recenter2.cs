// Program self-tests: SteamVR recenter, part 2 (TestRecenterRules): the quiet-time rules R1..R7 against a SteamVR stand-in (committed calibration, shown preview, events) in all four read behaviours, and the live gaps.

using System.Numerics;

internal static partial class Program
{
    /// <summary>
    /// A stand-in for SteamVR: what it commits (Committed), what a preview shows over it (Preview), what is visible (Preview ?? Committed). Every show sets the preview and queues an event, every read queues one
    /// too. <see cref="ReadReturnsVisible"/>: a read under a shown preview returns the previewed calibration (U1). <see cref="ReadDropsPreview"/>: a read takes the preview off the screen (U2).
    /// </summary>
    private sealed class RecenterStandIn
    {
        public CalibrationSnapshot Committed;
        public CalibrationSnapshot? Preview;
        public bool ReadReturnsVisible, ReadDropsPreview, Throws;
        public int Reads, Shows;
        public bool EventQueued;
        public long Clock = 1000;
        public readonly PlaySpace Space;
        public CalibrationSnapshot Visible => Preview ?? Committed;

        public RecenterStandIn(CalibrationSnapshot committed, bool readReturnsVisible, bool readDropsPreview)
        {
            (Committed, ReadReturnsVisible, ReadDropsPreview) = (committed, readReturnsVisible, readDropsPreview);
            Space = new PlaySpace(() =>
            {
                Reads++;
                EventQueued = true;
                var seen = Visible;
                if (ReadDropsPreview) Preview = null;
                if (Throws) throw new InvalidOperationException("recenter test: read failed");
                return ReadReturnsVisible ? seen : Committed;
            }, shown => { Preview = shown; Shows++; EventQueued = true; }, () => Preview = null);
            Space.CacheClock = () => Clock;
        }

        /// <summary>SteamVR recentered: it commits the new calibration and shows it over the app's preview.</summary>
        public void Recenter(CalibrationSnapshot calibration)
        {
            Committed = calibration;
            Preview = null;
            EventQueued = true;
        }

        /// <summary>One tick of 20 ms: a queued event goes to the play space, then the start check.</summary>
        public void Tick()
        {
            Clock += 20;
            if (EventQueued)
            {
                EventQueued = false;
                Space.NoteChaperoneChanged();
            }
            Space.SyncStart();
        }

        public void Ticks(int milliseconds)
        {
            for (int t = 0; t < milliseconds; t += 20) Tick();
        }
    }

    private static void TestRecenterRules(CalibrationSnapshot start, CalibrationSnapshot recentered, SpaceFlip flipTurn)
    {
        var moveBy = new Vector3(1, 0, 0);
        foreach (bool returnsVisible in new[] { false, true })
        foreach (bool dropsPreview in new[] { false, true })
        {
            string label = $"(read returns visible {returnsVisible}, read drops preview {dropsPreview})";

            // a. The app's own previews raise events: 10 s of ticks never read.
            var sv = new RecenterStandIn(start, returnsVisible, dropsPreview);
            sv.Space.Jump(moveBy);
            var moved = sv.Space.CurrentCalibration();
            int reads = sv.Reads;
            sv.Ticks(10000);
            Check(sv.Reads == reads && RecenterSame(sv.Visible, moved), $"Recenter R3: after a move, 10 s of ticks read nothing and show the move {label}");

            // b. One outside event with no change: one read, no loop, the move stays on screen.
            sv = new RecenterStandIn(start, returnsVisible, dropsPreview);
            sv.Space.Jump(moveBy);
            moved = sv.Space.CurrentCalibration();
            sv.Ticks(1000);
            reads = sv.Reads;
            sv.EventQueued = true;
            sv.Ticks(10000);
            Check(sv.Reads == reads + 1, $"Recenter R3: an outside event without a change makes exactly one read and no loop (reads {sv.Reads - reads}) {label}");
            Check(RecenterSame(sv.Visible, moved) && RecenterSame(sv.Space.CurrentCalibration(), moved) && RecenterSame(sv.Space.StartingCalibration!, start), $"Recenter R5: the move is still on screen after that read {label}");

            // c. A recenter: adopted by one read, no more reads after it.
            sv = new RecenterStandIn(start, returnsVisible, dropsPreview);
            sv.Space.Jump(moveBy);
            sv.Ticks(1000);
            reads = sv.Reads;
            sv.Recenter(recentered);
            sv.Ticks(10000);
            Check(RecenterSame(sv.Visible, recentered) && RecenterSame(sv.Space.StartingCalibration!, recentered) && sv.Space.Offset == Vector3.Zero, $"Recenter: a recenter under the held move is adopted: visible, start, zero offset {label}");
            Check(sv.Reads == reads + 1, $"Recenter: that is one read and none after the adopting one (reads {sv.Reads - reads}) {label}");

            // d. Reset goes to SteamVR as it is now.
            sv = new RecenterStandIn(start, returnsVisible, dropsPreview);
            sv.Space.Jump(moveBy);
            sv.Space.Reset();
            Check(RecenterSame(sv.Visible, start), $"Recenter R1: Reset without a recenter shows the first start {label}");
            sv = new RecenterStandIn(start, returnsVisible, dropsPreview);
            sv.Space.Jump(moveBy);
            sv.Clock += 1000;
            sv.Recenter(recentered); // the event is never delivered
            sv.Space.Reset();
            Check(RecenterSame(sv.Visible, recentered) && RecenterSame(sv.Space.StartingCalibration!, recentered), $"Recenter R1: Reset after a recenter whose event never came shows the new calibration {label}");

            // F. A failed read: tried again no sooner than 500 ms, the move stays on screen.
            sv = new RecenterStandIn(start, returnsVisible, dropsPreview);
            sv.Space.Jump(moveBy);
            moved = sv.Space.CurrentCalibration();
            sv.Ticks(1000);
            sv.Throws = true;
            sv.EventQueued = true;
            reads = sv.Reads;
            sv.Tick();
            Check(sv.Reads == reads + 1 && RecenterSame(sv.Visible, moved), $"Recenter R5: a read that throws leaves the move on screen {label}");
            sv.Ticks(400);
            Check(sv.Reads == reads + 1, $"Recenter R7: no second read within 500 ms of a failed one {label}");
            sv.Ticks(200);
            Check(sv.Reads == reads + 2 && RecenterSame(sv.Visible, moved), $"Recenter R7: a second read after 500 ms {label}");
        }

        // B. R6 forced: SteamVR changes under the app's own preview that was just shown.
        var rig = new RecenterRig(start);
        rig.Space.Jump(moveBy);
        var movedCal = rig.Space.CurrentCalibration();
        rig.Clock += 100;
        rig.Source = recentered;
        int runs = 0;
        bool changed = rig.Space.SyncStart(force: true, changing: () => runs++);
        Check(changed && RecenterSame(rig.Space.StartingCalibration!, recentered) && RecenterSame(rig.Space.CurrentCalibration(), movedCal) && RecenterSame(rig.Shown[^1], movedCal) && runs == 0,
            "Recenter R6: a change under the app's own shown move moves only the start: the move stays, 'changing' does not run");
        rig.Space.Reset();
        Check(RecenterSame(rig.Shown[^1], recentered), "Recenter R6: the next Reset goes to the new start");

        // C. R6 event path: the read fails, the app moves, then the read works.
        rig = new RecenterRig(start);
        rig.Space.Jump(moveBy);
        rig.Clock += 1000;
        rig.Throws = true;
        rig.Space.NoteChaperoneChanged();
        Check(!rig.Space.SyncStart(), "Recenter R7: the failed read changes nothing");
        rig.Throws = false;
        rig.Source = recentered;
        rig.Space.Jump(new Vector3(0, 0, 1));
        movedCal = rig.Space.CurrentCalibration();
        rig.Clock += 600;
        runs = 0;
        changed = rig.Space.SyncStart(changing: () => runs++);
        Check(changed && RecenterSame(rig.Space.StartingCalibration!, recentered) && RecenterSame(rig.Space.CurrentCalibration(), movedCal) && runs == 0,
            "Recenter R6: a read that was waiting while the app moved only moves the start (the move was shown after the event)");

        // D. Seated origin, corners.
        var seatedStart = start with { SeatedOrigin = start.Origin };
        Matrix34 seatedMoved = start.Origin.Translate(new Vector3(0, 0, 0.3f));
        foreach (var (name, source, expectChange) in new (string, CalibrationSnapshot, bool)[]
        {
            ("seated origin moved 0.3 m", seatedStart with { SeatedOrigin = seatedMoved }, true),
            ("no seated origin", start with { SeatedOrigin = null }, false),
            ("only the corners differ", seatedStart with { Corners = recentered.Corners }, false),
            ("5 mm move", seatedStart with { Origin = seatedStart.Origin.Translate(new Vector3(0.005f, 0, 0)) }, true),
            ("1 mm move", seatedStart with { Origin = seatedStart.Origin.Translate(new Vector3(0.001f, 0, 0)) }, false),
            ("1 degree yaw", RecenterCalibration(0, 0, 1, 1.5f) with { SeatedOrigin = start.Origin }, true),
        })
        {
            rig = new RecenterRig(seatedStart);
            rig.Space.Jump(moveBy);
            rig.Clock += 1000;
            rig.Source = source;
            Check(rig.Space.SyncStart(force: true) == expectChange, $"Recenter R2: {name} is {(expectChange ? "" : "not ")}a change");
        }

        // E. R4: an Action press never checks the start.
        rig = new RecenterRig(start);
        rig.Space.Jump(moveBy);
        rig.Clock += 1000;
        rig.Source = recentered;
        rig.Space.NoteChaperoneChanged(start: false);
        int before = rig.Reads;
        Check(!rig.Space.SyncStart() && rig.Reads == before, "Recenter R4: an event noted as an Action press never asks for a start check");
        using (var window = new MainWindow(connectOnShow: false))
        {
            window.UseSpaceForTest(rig.Space);
            window.ActionPressForTest();
            Check(rig.Reads == before && RecenterSame(rig.Space.StartingCalibration!, start), "Recenter R4: the window's Action press path reads nothing (the tick's call site itself needs a real SteamVR connection and is not driven)");

            // G1. Smooth Reset flies to the new start.
            window.SelectMode(TeleportMode.SpaceDrag); // the button does nothing in a teleport mode
            rig.Clock += 600;
            window.Act(DashboardAction.WristSmoothReset);
            Check(RecenterSame(rig.Space.StartingCalibration!, recentered), "Recenter: starting a Smooth Reset takes SteamVR's new calibration as the start");
            window.CancelActionForTest();
            window.UseSpaceForTest(null!);
        }

        // G2. A running calibration-layer action is cancelled when SteamVR changed under it and the event comes while quiet.
        rig = new RecenterRig(start);
        using (var window = new MainWindow(connectOnShow: false))
        {
            window.UseSpaceForTest(rig.Space);
            rig.Space.Jump(moveBy);
            window.StartDragForTest(rig.Space.CurrentCalibration());
            rig.Clock += 600;
            rig.Source = recentered;
            Check(window.DragRunningForTest, "Recenter: a drag is running before the event");
            window.ChaperoneEventForTest(true);
            Check(!window.DragRunningForTest && RecenterSame(rig.Space.StartingCalibration!, recentered), "Recenter: a quiet event with an outside change cancels the running action and adopts the new calibration");
            window.UseSpaceForTest(null!);
        }

        // G3. The dashboard closing is no SteamVR event and is never dropped as an echo (R4 b): an outside change is adopted without an event.
        rig = new RecenterRig(start);
        using (var window = new MainWindow(connectOnShow: false))
        {
            window.UseSpaceForTest(rig.Space);
            rig.Space.Jump(moveBy);
            rig.Clock += 600;
            rig.Source = recentered;
            window.DashboardClosedForTest(); // as the tick does when the dashboard closes (the tick itself needs a real SteamVR connection and is not driven)
            Check(RecenterSame(rig.Space.StartingCalibration!, recentered) && rig.Space.Offset == Vector3.Zero, "Recenter: the dashboard closing adopts an outside change that sent no event");
            window.UseSpaceForTest(null!);
        }

        TestRecenterAsked(start, recentered, moveBy);
    }

    /// <summary>N1..N4: the retry after a failed read adopts when the app did not move, the dashboard close asks without the echo gate, an Action press never reads, an adoption never shows the old drag anchor.</summary>
    private static void TestRecenterAsked(CalibrationSnapshot start, CalibrationSnapshot recentered, Vector3 moveBy)
    {
        // N1. Failed read (re-shown), SteamVR shows its own again, 600 ms later the read works: adopted without a Jump, start-only with one. The Jump alone decides.
        foreach (bool returnsVisible in new[] { false, true })
        foreach (bool dropsPreview in new[] { false, true })
        foreach (bool appMoves in new[] { false, true })
        {
            string label = $"(read returns visible {returnsVisible}, read drops preview {dropsPreview}, app moves {appMoves})";
            var sv = new RecenterStandIn(start, returnsVisible, dropsPreview);
            sv.Space.Jump(moveBy);
            sv.Ticks(1000);
            sv.Recenter(recentered);
            sv.Throws = true;
            sv.Tick(); // the event, the read throws, the move is shown again (R5)
            sv.Throws = false;
            var moved = sv.Space.CurrentCalibration();
            if (appMoves)
            {
                sv.Space.Jump(new Vector3(0, 0, 1));
                moved = sv.Space.CurrentCalibration();
            }
            sv.Preview = null; // SteamVR shows its own calibration over the app's preview again (without an event)
            sv.Clock += 600;
            int runs = 0;
            bool changed = sv.Space.SyncStart(changing: () => runs++);
            if (appMoves)
                Check(changed && RecenterSame(sv.Space.StartingCalibration!, recentered) && RecenterSame(sv.Space.CurrentCalibration(), moved) && runs == 0, $"Recenter R6: the retry after the app moved only moves the start {label}");
            else
                Check(changed && RecenterSame(sv.Space.StartingCalibration!, recentered) && RecenterSame(sv.Space.CurrentCalibration(), recentered) && RecenterSame(sv.Visible, recentered) && runs == 1,
                    $"Recenter R6: the retry after a failed read and a re-show adopts when the app did not move {label}");
        }

        // N2. R4 b on the play space: a move, an outside change 300 ms later and a check asked for wait until 500 ms after the show.
        var rig = new RecenterRig(start);
        rig.Space.Jump(moveBy);
        rig.Clock += 300;
        rig.Source = recentered;
        rig.Space.AskStartCheck();
        int reads = rig.Reads;
        Check(!rig.Space.SyncStart() && rig.Reads == reads, "Recenter R4: a check asked for within 500 ms of a move reads nothing yet");
        rig.Clock += 220;
        Check(rig.Space.SyncStart() && rig.Reads == reads + 1 && RecenterSame(rig.Space.StartingCalibration!, recentered) && RecenterSame(rig.Space.CurrentCalibration(), recentered) && RecenterSame(rig.Shown[^1], recentered),
            "Recenter R4: 520 ms after the move the asked check reads and adopts");

        // N2 live: the dashboard closing, quiet.
        rig = new RecenterRig(start);
        using (var window = new MainWindow(connectOnShow: false))
        {
            window.UseSpaceForTest(rig.Space);
            rig.Space.Jump(moveBy);
            rig.Clock += 600;
            rig.Source = recentered;
            window.DashboardClosedForTest();
            Check(RecenterSame(rig.Space.StartingCalibration!, recentered) && RecenterSame(rig.Space.CurrentCalibration(), recentered), "Recenter R4: a quiet dashboard close with no event adopts an outside change");
            window.UseSpaceForTest(null!);
        }

        // N2 live: the dashboard closing right after a show waits and adopts on a later tick-style call.
        rig = new RecenterRig(start);
        using (var window = new MainWindow(connectOnShow: false))
        {
            window.UseSpaceForTest(rig.Space);
            rig.Space.Jump(moveBy);
            rig.Clock += 10;
            rig.Source = recentered;
            reads = rig.Reads;
            window.DashboardClosedForTest();
            Check(rig.Reads == reads && RecenterSame(rig.Space.StartingCalibration!, start), "Recenter R4: a dashboard close right after a show reads nothing yet");
            rig.Clock += 200;
            window.ChaperoneEventForTest(false);
            Check(rig.Reads == reads, "Recenter R4: and still nothing 210 ms after the show");
            rig.Clock += 300;
            window.ChaperoneEventForTest(false);
            Check(rig.Reads == reads + 1 && RecenterSame(rig.Space.StartingCalibration!, recentered) && RecenterSame(rig.Space.CurrentCalibration(), recentered), "Recenter R4: 510 ms after the show the next tick-style call reads and adopts");
            window.UseSpaceForTest(null!);
        }

        // N3. An Action press never reads, also when a pending check's 500 ms just passed.
        rig = new RecenterRig(start);
        using (var window = new MainWindow(connectOnShow: false))
        {
            window.UseSpaceForTest(rig.Space);
            rig.Space.Jump(moveBy);
            rig.Clock += 600;
            rig.Source = recentered;
            reads = rig.Reads;
            window.ActionPressForTest();
            Check(rig.Reads == reads && RecenterSame(rig.Space.StartingCalibration!, start), "Recenter R4: an Action press with a held preview and an outside change reads nothing");

            rig = new RecenterRig(start);
            window.UseSpaceForTest(rig.Space);
            rig.Space.Jump(moveBy);
            rig.Clock += 100;
            rig.Source = recentered;
            rig.Space.AskStartCheck(); // pending, waits for the show's 500 ms
            window.ChaperoneEventForTest(false);
            rig.Clock += 450;
            reads = rig.Reads;
            window.ActionPressForTest();
            Check(rig.Reads == reads && RecenterSame(rig.Space.StartingCalibration!, start), "Recenter R4: an Action press does not run a pending check whose 500 ms just passed");
            window.ChaperoneEventForTest(false);
            Check(rig.Reads == reads + 1 && RecenterSame(rig.Space.StartingCalibration!, recentered), "Recenter R4: the next tick-style call runs it");
            window.UseSpaceForTest(null!);
        }

        // N4. R8: 3D Space Drag (ControllerTurn: ClearActionState restores the held drag's anchor). An adoption never shows the old anchor.
        // (b) the Smooth Reset start with a held drag is not reachable: SmoothResetRefusalNow refuses with "Release Action to fly back." while a drag is held, before BeginSmoothReset runs.
        rig = new RecenterRig(start);
        using (var window = new MainWindow(connectOnShow: false))
        {
            window.UseSpaceForTest(rig.Space);
            window.SelectMode(TeleportMode.SpaceDrag3D);
            rig.Space.Jump(moveBy);
            var anchor = rig.Space.CurrentCalibration();
            window.StartDragForTest(anchor);
            rig.Clock += 600;
            rig.Source = recentered;
            int shownBefore = rig.Shown.Count;
            window.ChaperoneEventForTest(true);
            Check(!window.DragRunningForTest && RecenterSame(rig.Space.StartingCalibration!, recentered) && RecenterSame(rig.Space.CurrentCalibration(), recentered) && RecenterSame(rig.Shown[^1], recentered),
                "Recenter R8: a quiet event with an outside change drops the held 3D drag; the recentered calibration is the start and what is shown");
            Check(!rig.Shown.Skip(shownBefore).Any(shown => RecenterSame(shown, anchor)), "Recenter R8: the old drag anchor is never shown again after the event");
            window.CancelActionForTest();
            window.UseSpaceForTest(null!);
        }
    }
}
