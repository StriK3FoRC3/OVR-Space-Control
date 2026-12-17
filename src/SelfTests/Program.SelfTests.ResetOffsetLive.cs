// Self-tests: Reset Offset on the live path (ResetOffsetLiveChecks, called by TestResetOffset): the instant Reset and a full Smooth Reset end at start + N on SmoothResetRig, the frozen raise, the raised floor.
using System.Numerics;

internal static partial class Program
{
    /// <summary>Saves four heights (cm) and the picked slot into the rig's window, as the Gimmicks page and the wrist button would.</summary>
    private static void ResetOffsetPick(SmoothResetRig rig, int slot, params int[] cm) =>
        rig.Window.ApplySavedForTest(rig.Window.SettingsNow with
        {
            ResetOffset1Cm = cm.ElementAtOrDefault(0), ResetOffset2Cm = cm.ElementAtOrDefault(1), ResetOffset3Cm = cm.ElementAtOrDefault(2), ResetOffset4Cm = cm.ElementAtOrDefault(3), ResetOffsetSlot = slot
        });

    private static CalibrationSnapshot ResetOffsetRaised(SmoothResetRig rig, float meters) => rig.Start.Shift(Vector3.UnitY * meters, allowHeight: true);

    private static void ResetOffsetLiveChecks()
    {
        try
        {
            ResetOffsetInstantChecks();
            ResetOffsetSmoothChecks();
            ResetOffsetFloorChecks();
        }
        finally { AppClock.TestNow = null; }
    }

    // The instant Reset on the rig: from a driver offset and from the start; the driver is cleared and the height is in the calibration layer.
    private static void ResetOffsetInstantChecks()
    {
        foreach (var (name, mode) in new[] { ("3D Space Drag", TeleportMode.SpaceDrag3D), ("Space Drag", TeleportMode.SpaceDrag) })
        {
            using var rig = new SmoothResetRig(mode, SmoothTurned, SmoothFar);
            ResetOffsetPick(rig, 1, 150, 300);
            rig.Tick();
            var before = (rig.Shown, rig.Channel!.FlightSequence, rig.Channel.View.ReadInt32(4), rig.Reads);
            rig.Window.Act(DashboardAction.WristResetOffset); // picking: slot 2 (300 cm)
            rig.Window.Act(DashboardAction.WristResetOffset); // and none
            rig.Window.Act(DashboardAction.WristResetOffset); // and slot 1 again
            bool movesNothing = (rig.Shown, rig.Channel.FlightSequence, rig.Channel.View.ReadInt32(4), rig.Reads) == before && rig.Window.FloorRaiseForTest == 0 && rig.Window.PanelStateNow.ResetOffsetSlot == 1 &&
                rig.Calibration.Matches(rig.Start);
            rig.Window.ResetPlaySpaceForTest();
            bool atN = NearCalibration(rig.Calibration, ResetOffsetRaised(rig, 1.5f)) && rig.Channel.View.ReadInt32(4) == 0 && rig.Window.ReadyTextsForTest().Ready == "Play space restored at 150 cm." &&
                MathF.Abs(rig.Space.Offset.Y - 1.5f) < 1e-4f && rig.Space.StartingCalibration is { } kept && kept.Matches(rig.Start);
            rig.Tick();
            rig.Tick();
            bool driverCleared = RotationDegrees(rig.Rotation) < .01 && rig.Translation.Length() < .01f;
            var displayed = rig.Window.DisplayedPoseForTest().Offset;
            Check(movesNothing && atN && driverCleared && MathF.Abs(displayed.Y - 1.5f) < .011f && MathF.Abs(rig.Window.FloorRaiseForTest - 1.5f) < 1e-6f,
                $"{name}: picking a slot moves nothing (no preview, no driver write, no floor); the instant Reset then ends at the start plus 150 cm with the driver cleared, the header shows Y {displayed.Y:0.00}, the floor is raised");
            // A second Reset lands at N again, a different pick changes it, none puts the floor back.
            rig.Window.ResetPlaySpaceForTest();
            bool again = NearCalibration(rig.Calibration, ResetOffsetRaised(rig, 1.5f));
            rig.Window.Act(DashboardAction.WristResetOffset);
            rig.Window.ResetPlaySpaceForTest();
            bool other = NearCalibration(rig.Calibration, ResetOffsetRaised(rig, 3f)) && MathF.Abs(rig.Window.FloorRaiseForTest - 3f) < 1e-6f;
            rig.Window.Act(DashboardAction.WristResetOffset);
            rig.Window.ResetPlaySpaceForTest();
            bool none = rig.Calibration.Matches(rig.Start) && rig.Window.FloorRaiseForTest == 0 && rig.Window.ReadyTextsForTest().Ready == "Play space restored.";
            Check(again && other && none, $"{name}: a second Reset lands at N again, another slot goes to its height, none goes back to the start and the floor to 0");
        }

        // The flip rule: with Spiderman mode switched on the raise is 0.
        using (var flip = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            ResetOffsetPick(flip, 1, 150);
            flip.Space.Drag(flip.Start, new Vector3(0, .3f, 0)); // a preview exists, so the Reset shows the start
            flip.Window.Act(DashboardAction.GimmickToggle + Gimmicks.SpidermanPage);
            bool switchedOn = flip.Window.IsGimmickOn && flip.Window.ResetOffsetMetersNow == 0;
            flip.Window.ResetPlaySpaceForTest();
            Check(switchedOn && flip.Calibration.Matches(flip.Start) && flip.Window.FloorRaiseForTest == 0 && flip.Window.ReadyTextsForTest().Ready == "Play space restored.",
                "With Spiderman mode switched on a Reset goes to the start (flip rule: the raise is 0) and the floor stays at 0");
        }
    }

    // A full Smooth Reset ends where the instant Reset puts you: start + N, with no step at the touchdown.
    private static void ResetOffsetSmoothChecks()
    {
        var cases = new (string Name, TeleportMode Mode, Quaternion Rotation, Vector3 Translation, bool Moved)[]
        {
            ("from the start (a calibration-only height flight)", TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, false),
            ("from a driver offset", TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, false),
            ("from a moved calibration", TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, true),
            ("from a driver offset and a moved calibration (Space Drag)", TeleportMode.SpaceDrag, SmoothTurned, SmoothFar, true),
        };
        foreach (var (name, mode, rotation, translation, moved) in cases)
        {
            using var rig = new SmoothResetRig(mode, rotation, translation);
            if (moved) rig.Space.Drag(rig.Start, new Vector3(3, .6f, -2));
            ResetOffsetPick(rig, 1, 150, 300);
            rig.Tick();
            var positions = new List<Vector3>();
            float raiseSeen = 0;
            var run = SmoothFly(rig, each: r => { positions.Add(r.Calibration.Origin.Position); raiseSeen = r.Window.SmoothResetRaiseForTest; });
            bool ended = run is not null && !rig.Window.SmoothResetRunning && NearCalibration(rig.Calibration, ResetOffsetRaised(rig, 1.5f)) && rig.Channel!.View.ReadInt32(4) == 0 &&
                rig.Window.ReadyTextsForTest().Ready == "Play space restored at 150 cm." && MathF.Abs(raiseSeen - 1.5f) < 1e-6f && rig.Window.SmoothResetRaiseForTest == 0 &&
                MathF.Abs(rig.Window.FloorRaiseForTest - 1.5f) < 1e-6f;
            Check(ended, $"Smooth Reset {name}: the flight starts, flies and lands at the start plus 150 cm (ran {run?.EndAt - run?.StartAt} ms), the text and the raised floor say so");
            if (run is null || positions.Count < 4) continue;
            float lastStep = Vector3.Distance(positions[^1], rig.Calibration.Origin.Position);
            float biggest = 0;
            for (int i = 1; i < positions.Count; i++) biggest = Math.Max(biggest, Vector3.Distance(positions[i], positions[i - 1]));
            float expectedHeight = translation.Y + (moved ? .6f : 0) - 1.5f; // the plan's height: how far the user is above the target (negative = climbs)
            Check(lastStep <= biggest * 1.5f + .002f && lastStep < .05f && MathF.Abs((float)run.Plan.Height - expectedHeight) < .02f,
                $"Smooth Reset {name}: no step at the touchdown ({lastStep * 1000:0.0} mm against the largest step {biggest * 1000:0.0} mm), the plan's height is {run.Plan.Height:0.00} m (expected {expectedHeight:0.00})");
            rig.Tick();
            Check(RotationDegrees(rig.Rotation) < .01 && rig.Translation.Length() < .01f, $"Smooth Reset {name}: level and the driver cleared after the touchdown");
        }

        // The same flight with nothing picked ends at the start (the old behaviour), also with a slot set to 0.
        foreach (var slot in new[] { 0, 2 })
        {
            using var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar);
            ResetOffsetPick(rig, slot, 150, 0);
            rig.Tick();
            var run = SmoothFly(rig);
            Check(run is not null && rig.Calibration.Matches(rig.Start) && rig.Window.ReadyTextsForTest().Ready == "Play space restored." && rig.Window.FloorRaiseForTest == 0 && MathF.Abs((float)run.Plan.Height - 2f) < .02f,
                $"Smooth Reset with {(slot == 0 ? "none picked" : "a slot of 0 picked")} lands at the start as before");
        }

        // A wrist press mid-flight changes the slot only: the flight lands where it was started for.
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            ResetOffsetPick(rig, 1, 150, 300);
            rig.Tick();
            int flying = 0;
            var run = SmoothFly(rig, each: r =>
            {
                if (++flying == 20) r.Window.Act(DashboardAction.WristResetOffset);
            });
            Check(run is not null && flying > 20 && NearCalibration(rig.Calibration, ResetOffsetRaised(rig, 1.5f)) && rig.Window.PanelStateNow.ResetOffsetSlot == 2 && MathF.Abs(rig.Window.FloorRaiseForTest - 1.5f) < 1e-6f,
                "A wrist Offset press during a Smooth Reset changes the pick only: the flight still lands at the height it started with");
            rig.Window.ResetPlaySpaceForTest();
            Check(NearCalibration(rig.Calibration, ResetOffsetRaised(rig, 3f)), "The next Reset goes to the new pick");
        }

        // A second Reset (or wrist press) while it flies lands at N at once.
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            ResetOffsetPick(rig, 1, 150);
            rig.Tick();
            rig.Window.Act(DashboardAction.WristSmoothReset);
            for (int tick = 0; tick < 60 && rig.Window.SmoothResetPhaseForTest != "Flying"; tick++) rig.Tick();
            for (int tick = 0; tick < 30; tick++) rig.Tick();
            bool flyingNow = rig.Window.SmoothResetRunning && !NearCalibration(rig.Calibration, ResetOffsetRaised(rig, 1.5f));
            rig.Window.Act(DashboardAction.WristSmoothReset);
            Check(flyingNow && !rig.Window.SmoothResetRunning && NearCalibration(rig.Calibration, ResetOffsetRaised(rig, 1.5f)) && rig.Channel!.View.ReadInt32(4) == 0 && MathF.Abs(rig.Window.FloorRaiseForTest - 1.5f) < 1e-6f,
                "A second wrist press while a Smooth Reset flies lands at the start plus N at once");
        }

        // Stopping a Smooth Reset (Action) keeps where you are and the frozen height is forgotten.
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            ResetOffsetPick(rig, 1, 150);
            rig.Window.HoldForTest = origin => { }; // the 3D hold needs SteamVR's controller lookup
            rig.Tick();
            rig.Window.Act(DashboardAction.WristSmoothReset);
            for (int tick = 0; tick < 60 && rig.Window.SmoothResetPhaseForTest != "Flying"; tick++) rig.Tick();
            bool frozen = MathF.Abs(rig.Window.SmoothResetRaiseForTest - 1.5f) < 1e-6f;
            rig.Tick(PadPressed());
            Check(frozen && !rig.Window.SmoothResetRunning && rig.Window.SmoothResetRaiseForTest == 0 && rig.Window.FloorRaiseForTest == 0, "A stopped Smooth Reset forgets its frozen height and raises no floor");
        }
    }

    // The raised floor: Space Drag with gravity rests at N after a Reset to N; the flight block's floor limit follows.
    private static void ResetOffsetFloorChecks()
    {
        static float Settle(SmoothResetRig rig, int ticks = 400)
        {
            for (int tick = 0; tick < ticks; tick++) rig.Tick();
            return rig.Space.Offset.Y;
        }
        AppSettings Gravity(SmoothResetRig rig) => rig.Window.SettingsNow with { SpaceDragGravity = 100, SpaceDragFloorBounce = false, SpaceDragLockHeight = false, FlightGravity = 100 };

        // Control: no raise, lifted 1 m, falls to the floor (the old behaviour).
        using (var control = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            control.Window.ApplySavedForTest(Gravity(control));
            control.Space.Drag(control.Start, new Vector3(0, 1, 0));
            control.Window.SetAppGlideForTest(Vector3.Zero, 0, Vector3.Zero);
            float landed = Settle(control);
            Check(MathF.Abs(landed) < .003f && control.Window.FloorRaiseForTest == 0, $"Floor control: with no Reset Offset a user lifted 1 m falls back to height 0 (landed at {landed:0.000} m)");
        }

        // A Reset to 100 cm: no fall at the new rest height, a fall from above lands there, a Reset with none puts the floor back to 0.
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            rig.Window.ApplySavedForTest(Gravity(rig));
            ResetOffsetPick(rig, 1, 100);
            rig.Window.ResetPlaySpaceForTest();
            float rest = rig.Space.Offset.Y;
            rig.Window.SetAppGlideForTest(Vector3.Zero, 0, Vector3.Zero);
            float stays = Settle(rig, 300);
            Check(MathF.Abs(rest - 1f) < 1e-4f && MathF.Abs(stays - 1f) < .002f, $"Space Drag with gravity rests at N after a Reset to N: no fall (Offset.Y {rest:0.000} then {stays:0.000})");
            rig.Space.Drag(rig.Calibration, new Vector3(0, .5f, 0));
            rig.Window.SetAppGlideForTest(Vector3.Zero, 0, Vector3.Zero);
            float landed = Settle(rig);
            Check(MathF.Abs(landed - 1f) < .003f, $"A fall from 0.5 m above N lands at N (ended at {landed:0.000} m)");
            rig.Window.Act(DashboardAction.WristResetOffset); // none
            rig.Window.ResetPlaySpaceForTest();
            rig.Space.Drag(rig.Calibration, new Vector3(0, 1, 0));
            rig.Window.SetAppGlideForTest(Vector3.Zero, 0, Vector3.Zero);
            float floor = Settle(rig);
            Check(rig.Window.FloorRaiseForTest == 0 && MathF.Abs(floor) < .003f, $"A Reset with none picked puts the floor back to 0: the next fall lands at the real floor (ended at {floor:0.000} m)");
        }

        // The fall that starts again after the dashboard or an Upright turn (TryResumeFall) measures from the raised floor.
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            rig.Window.ApplySavedForTest(Gravity(rig));
            ResetOffsetPick(rig, 1, 100);
            rig.Window.ResetPlaySpaceForTest();
            rig.Window.SetUprightResumeForTest(true);
            rig.Window.StepDriverLevelForTest(rig.Now);
            bool restNoFall = !rig.Window.FallingNow && !rig.Window.UprightResumePendingForTest;
            rig.Space.Drag(rig.Calibration, new Vector3(0, .5f, 0));
            rig.Window.SetUprightResumeForTest(true);
            rig.Window.StepDriverLevelForTest(rig.Now);
            bool aboveFalls = rig.Window.FallingNow;
            Check(restNoFall && aboveFalls, "The resumed fall does not start at the raised rest height and does start above it");
        }

        // The fall that starts again when the dashboard closes (TickCore's call: its height argument through ResumeFallHeight; the dashboardWasVisible branch itself has no hook).
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            rig.Window.ApplySavedForTest(Gravity(rig));
            ResetOffsetPick(rig, 1, 100);
            rig.Window.ResetPlaySpaceForTest();
            bool restNoFall = !rig.Window.ResumeFallAfterDashboardForTest() && !rig.Window.FallingNow;
            rig.Space.Drag(rig.Calibration, new Vector3(0, .5f, 0));
            bool aboveFalls = rig.Window.ResumeFallAfterDashboardForTest() && rig.Window.FallingNow;
            Check(restNoFall && aboveFalls, "When the dashboard closes the fall does not start at the raised rest height and does start 0.5 m above it");
        }

        // Floor bounce with a fixed floor offset (Auto off): the floor and the ceiling are measured in the shown frame, which holds the raise, so they move up with it.
        foreach (bool raised in new[] { false, true })
        {
            using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero);
            rig.Window.ApplySavedForTest(Gravity(rig) with { SpaceDragFloorBounce = true, SpaceDragFloorOffsetAuto = false, SpaceDragFloorOffsetCm = 70 });
            ResetOffsetPick(rig, 1, 100);
            if (raised) rig.Window.ResetPlaySpaceForTest();
            float head = .75f + (raised ? 1f : 0f); // 5 cm above the 70 cm floor limit, plus the raise
            var (movement, speed) = rig.Window.FixedFloorBounceForTest(-.1f, -2f, head);
            Check(MathF.Abs(movement + .05f) < 1e-4f && speed > 1f,
                $"Floor bounce with a fixed floor offset bounces {(raised ? "at the raised floor (N + 70 cm) after a Reset to N" : "at 70 cm with no raise")} (cut to {movement:0.000} m, speed {speed:0.00})");
        }

        // The flight block's floor limit follows the raised floor (Flight Mode, glide in the driver): rest - the play space's height.
        foreach (bool raised in new[] { true, false })
        {
            using var rig = new SmoothResetRig(TeleportMode.Flight, Quaternion.Identity, Vector3.Zero);
            rig.Window.ApplySavedForTest(Gravity(rig));
            ResetOffsetPick(rig, 1, 100);
            if (raised) rig.Window.ResetPlaySpaceForTest();
            else rig.Space.Drag(rig.Start, new Vector3(0, 1, 0)); // the same height by a drag: the floor stays at 0
            rig.Window.SetAppGlideForTest(new Vector3(0, 0, 1), 0, Vector3.Zero);
            rig.Tick();
            float limit = rig.Channel!.View.ReadSingle(420 + 72);
            Check(MathF.Abs(limit - (raised ? 0f : -1f)) < 1e-4f && MathF.Abs(rig.Space.Offset.Y - 1f) < .01f,
                $"Flight Mode's floor limit in the driver is {(raised ? "0 after a Reset to N (the floor is at N)" : "-1 m when the same height came from a drag")} (read {limit:0.000})");
        }
    }
}
