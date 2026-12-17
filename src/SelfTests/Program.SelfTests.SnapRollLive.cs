// Self-tests: Snap Roll on the live path, part 2: every cancel path leaves nothing to land later, glide / bob / every mode keep working, Reset and Smooth Reset after rolls, the coordinates.
using System.Numerics;

internal static partial class Program
{
    /// <summary>A rig with a smooth Roll forward 90 about the headset that is under way.</summary>
    private static SmoothResetRig SnapMidRoll(TeleportMode mode = TeleportMode.SpaceDrag)
    {
        var rig = SnapRig(mode);
        SnapPress(rig, DashboardAction.WristRollForward90);
        for (int tick = 0; tick < 15; tick++) rig.Tick();
        Check(rig.Window.SnapRollerForTest.Running && RotationDegrees(rig.Rotation) is > 1 and < 89, $"A roll is under way ({RotationDegrees(rig.Rotation):0.0} degrees of 90)");
        return rig;
    }

    /// <summary>After a cancel the block is empty, nothing waits, and the driver applies no more of the roll (its angle stays what it was a moment after the cancel).</summary>
    private static void SnapNothingLands(string name, SmoothResetRig rig, bool expectLevel = false)
    {
        bool emptied = SnapBlockEpoch(rig) == 0 && !rig.Window.SnapRollerForTest.Busy;
        rig.DriverRuns(2);
        double settled = RotationDegrees(rig.Rotation);
        for (int tick = 0; tick < (expectLevel ? 200 : 60); tick++) rig.Tick();
        rig.DriverRuns(60);
        double later = RotationDegrees(rig.Rotation);
        Check(emptied && (expectLevel ? later < .01 : Math.Abs(later - settled) < .01), $"{name}: the block is emptied at once and nothing of the roll lands later ({settled:0.00} -> {later:0.00} degrees)");
    }

    private static void SnapRollCancelChecks()
    {
        using (var rig = SnapMidRoll())
        {
            rig.Window.ResetPlaySpaceForTest();
            SnapNothingLands("Reset", rig, expectLevel: true);
            SnapPress(rig, DashboardAction.WristRollForward90); // and a new roll after it works (a new epoch, nothing left over)
            Check(SnapRun(rig) is not null && RotationDegrees(rig.Rotation) > 89.99, "After a Reset a new roll runs as usual");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, SmoothTurned, SmoothFar))
        {
            rig.Tick();
            SnapPress(rig, DashboardAction.WristRollForward45);
            for (int tick = 0; tick < 12; tick++) rig.Tick();
            bool running = rig.Window.SnapRollerForTest.Running;
            rig.Window.Act(DashboardAction.WristSmoothReset);
            bool cancelledFirst = SnapBlockEpoch(rig) == 0 && !rig.Window.SnapRollerForTest.Busy; // before the plan is made: right at the press, before either branch
            Check(running && cancelledFirst && SmoothFly(rig, press: false) is not null && SnapBlockEpoch(rig) == 0, "Smooth Reset's start takes a running roll back first (before the hand-over or the stop), and the flight lands");
        }
        using (var rig = SnapMidRoll())
        {
            rig.Window.Act(DashboardAction.WristUpright);
            bool cancelled = SnapBlockEpoch(rig) == 0 && !rig.Window.SnapRollerForTest.Busy;
            for (int tick = 0; tick < 80; tick++) rig.Tick();
            Check(cancelled && MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation) < .01f && SnapBlockEpoch(rig) == 0, "The Upright press takes a running roll back, and Upright then ends level");
        }
        using (var rig = SnapMidRoll())
        {
            rig.Window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
            SnapNothingLands("A gimmick turned on (its level then turns the offset back to level)", rig, expectLevel: true);
        }
        using (var rig = SnapMidRoll())
        {
            rig.Window.DisconnectForTest();
            SnapNothingLands("Disconnect", rig, expectLevel: true);
        }
        using (var rig = SnapMidRoll(TeleportMode.SpaceDrag3D))
        {
            ulong held = 0;
            rig.Window.HoldForTest = origin => held = origin;
            rig.Tick(PadPressed());
            Check(held == 1, "The Action press starts a 3D hold");
            SnapNothingLands("An Action press that starts a 3D Space Drag hold", rig);
        }
        foreach (var (name, mode) in new[] { ("Space Drag", TeleportMode.SpaceDrag), ("Flight Mode", TeleportMode.Flight) })
        {
            using var rig = SnapMidRoll(mode);
            try { rig.Tick(PadPressed()); }
            catch (NullReferenceException) { } // the mode's own action needs SteamVR (vr is null here); the roll is taken back before it
            SnapNothingLands($"An Action press that starts a drag / flight ({name})", rig);
        }
        using (var rig = SnapMidRoll())
        {
            rig.Channel!.View.Write(0, 0); // the driver is unloaded (SteamVR restarts) and loaded again
            rig.Channel.Driver.PollNow();
            int before = rig.Channel.Driver.Generation;
            rig.Channel.View.Write(0, 4321);
            rig.Channel.Driver.PollNow();
            bool reopened = rig.Channel.Driver.Generation == before + 1 && rig.Channel.Driver.Ready;
            rig.Tick();
            Check(reopened, "The driver's channel is opened again: its generation counts up");
            SnapNothingLands("A reopened channel", rig);
        }
        // A plain Action press that only aims a teleport, and a mode change, do not take a roll back.
        using (var rig = SnapMidRoll())
        {
            rig.Window.SelectMode(TeleportMode.SpaceDrag3D);
            rig.Window.SelectMode(TeleportMode.Flight);
            Check(rig.Window.SnapRollerForTest.Running && SnapBlockEpoch(rig) != 0 && SnapRun(rig) is not null && RotationDegrees(rig.Rotation) > 89.99, "A mode change in the middle of a roll does not cancel it: the roll runs to the end");
        }
        using (var rig = SnapMidRoll(TeleportMode.Teleport))
        {
            rig.Window.Act(DashboardAction.Gimmicks);
            rig.Window.Act(DashboardAction.GimmickItem + Gimmicks.SnapRollPage);
            Check(SnapRun(rig) is not null && RotationDegrees(rig.Rotation) > 89.99, "Opening the Gimmicks page (a UI change) in the middle of a roll does not cancel it");
        }
    }

    private static void SnapRollMotionChecks()
    {
        // A glide after a throw (command below 0, glide resistance 0): the roll keeps its velocity (the head moves as in a twin that does not roll) and its spin pivot's seen point.
        foreach (var spin in new[] { Vector3.Zero, new Vector3(0, .5f, 0) })
        {
            using var rig = SnapRig(TeleportMode.SpaceDrag3D);
            using var twin = SnapRig(TeleportMode.SpaceDrag3D);
            var pivot = new Vector3(.6f, 0, .4f);
            foreach (var r in new[] { rig, twin }) r.StartGlide(new Vector3(.4f, 0, -.3f), spin, pivot, 0, 0);
            rig.Tick();
            twin.Tick();
            SnapPress(rig, DashboardAction.WristRollForward90);
            float worstHead = 0, worstPivot = 0;
            bool negative = true;
            int? ticks = null;
            for (int tick = 1; tick <= 400 && ticks is null; tick++)
            {
                rig.Tick();
                twin.Tick();
                negative &= rig.Channel!.View.ReadInt32(4) < 0;
                if (spin == Vector3.Zero) worstHead = MathF.Max(worstHead, Vector3.Distance(rig.SeenHead, twin.SeenHead));
                else worstPivot = MathF.Max(worstPivot, Vector3.Distance(Vector3.Transform(rig.GlidePivotRaw, rig.Rotation) + rig.Translation, Vector3.Transform(twin.GlidePivotRaw, twin.Rotation) + twin.Translation));
                if (!rig.Window.SnapRollerForTest.Busy) ticks = tick;
            }
            for (int tick = 0; tick < 30; tick++) { rig.Tick(); twin.Tick(); }
            bool spinGoes = spin == Vector3.Zero || RotationDegrees(rig.Rotation) > 0;
            Check(ticks is not null && negative && (spin == Vector3.Zero ? worstHead < 2e-3f : worstPivot < 2e-3f) && RotationDegrees(rig.Rotation) > 1 && rig.Channel!.View.ReadInt32(4) < 0 && spinGoes,
                $"A roll during a glide{(spin == Vector3.Zero ? "" : " with a spin")} leaves the glide alone (command {rig.Channel!.View.ReadInt32(4)}, head off the twin by {worstHead * 1000:0.0} mm, spin pivot moved {worstPivot * 1000:0.0} mm)");
        }

        // Idle Bobbing: a roll never stops the bob: its flight block keeps being written, once per tick at most, and its state stays.
        foreach (var mode in new[] { TeleportMode.SpaceDrag, TeleportMode.SpaceDrag3D })
        {
            using var rig = SnapRig(mode, bobbing: true);
            int writesBefore = 0, ticksBefore = 90;
            for (int tick = 0; tick < ticksBefore; tick++) writesBefore += rig.Tick();
            var state = rig.Window.BobStateForTest;
            int kind = rig.Window.FlightMotionKindForTest;
            SnapPress(rig, DashboardAction.WristRollForward90);
            int writesDuring = 0, maxPerTick = 0, ticksDuring = 0;
            while (rig.Window.SnapRollerForTest.Busy || ticksDuring < 5)
            {
                int writes = rig.Tick();
                writesDuring += writes;
                maxPerTick = Math.Max(maxPerTick, writes);
                if (++ticksDuring > 800) break;
            }
            for (int tick = 0; tick < 30; tick++) rig.Tick();
            Check(writesBefore > ticksBefore / 4 && writesDuring > ticksDuring / 4 && maxPerTick <= 1 && rig.Window.BobStateForTest == state && rig.Window.FlightMotionKindForTest == kind && RotationDegrees(rig.Rotation) > 89.99,
                $"A roll in {mode} with Idle Bobbing on does not stop the bob ({writesDuring} flight block writes in {ticksDuring} ticks, at most {maxPerTick} per tick, bob {rig.Window.BobStateForTest}, motion kind {rig.Window.FlightMotionKindForTest})");
        }

        // Every mode (also the teleport modes, whose command is 0 at the start): the roll runs and survives the following ticks.
        foreach (var mode in Enum.GetValues<TeleportMode>())
        {
            using var rig = SnapRig(mode);
            rig.Channel!.View.Write(4, 0);
            SnapPress(rig, DashboardAction.WristRollForward90);
            int? ticks = SnapRun(rig);
            for (int tick = 0; tick < 40; tick++) rig.Tick();
            rig.DriverRuns(10);
            Check(ticks is not null && RotationDegrees(rig.Rotation) > 89.99 && rig.Channel.View.ReadInt32(4) != 0, $"{mode}: the roll runs with the command 0 at the start, and it is still there 40 ticks later (command {rig.Channel.View.ReadInt32(4)})");
        }
    }

    private static void SnapRollResetChecks()
    {
        // Reset after rolls is the plain Reset: the driver offset is cleared, the play space is at its start.
        using (var rig = SnapRig(instant: true, pivot: DragPivot.LeftController))
        {
            rig.SetDevice(1, new Vector3(.7f, 1.0f, -.4f));
            rig.Tick();
            SnapPress(rig, DashboardAction.WristRollForward90, DashboardAction.WristRollBack45);
            SnapRun(rig);
            bool rolled = RotationDegrees(rig.Rotation) > 40 && rig.Translation.Length() > .1f;
            rig.Window.ResetPlaySpaceForTest();
            rig.Tick();
            Check(rolled && RotationDegrees(rig.Rotation) < .001 && rig.Translation == Vector3.Zero && rig.Channel!.View.ReadInt32(4) == 0 && rig.Calibration.Matches(rig.Start) && SnapBlockEpoch(rig) == 0,
                "Reset after rolls is the plain Reset: rotation and translation cleared, command 0, play space at its start");
        }

        // Smooth Reset after rolls lands like its twin that has the same offset without rolling.
        using (var rig = SnapRig(instant: true, pivot: DragPivot.LeftController))
        using (var twin = SnapRig())
        {
            rig.SetDevice(1, new Vector3(.7f, 1.0f, -.4f));
            rig.Tick();
            SnapPress(rig, DashboardAction.WristRollForward90, DashboardAction.WristRollForward45);
            SnapRun(rig);
            twin.SetOffset(rig.Rotation, rig.Translation);
            twin.Tick();
            var run = SmoothFly(rig);
            var twinRun = SmoothFly(twin);
            Check(run is not null && twinRun is not null && rig.Calibration.Matches(twin.Calibration) && rig.Channel!.View.ReadInt32(4) == 0 && twin.Channel!.View.ReadInt32(4) == 0 && Math.Abs(run.EndAt - run.StartAt - (twinRun.EndAt - twinRun.StartAt)) < 50 &&
                rig.Window.ReadyTextsForTest().Ready == twin.Window.ReadyTextsForTest().Ready,
                $"Smooth Reset after rolls lands like its twin with the same offset (flight {run?.EndAt - run?.StartAt} ms and {twinRun?.EndAt - twinRun?.StartAt} ms, \"{rig.Window.ReadyTextsForTest().Ready}\")");
        }

        // The coordinates show the roll (the driver's offset is what DisplayedPose reads).
        using (var rig = SnapRig(instant: true))
        {
            var level = rig.Window.DisplayedPoseForTest();
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            var rolled = rig.Window.DisplayedPoseForTest();
            var expected = rig.Space.DisplayedPose(rig.Translation, rig.Rotation);
            Check(level.Rotation is { } l && MathF.Abs(l.X) < .2f && rolled.Rotation is { } r && r.X < -80 && MathF.Abs(MathF.Asin(Math.Clamp(expected.Forward.Y, -1, 1)) * 180 / MathF.PI - r.X) < .15f,
                $"The header coordinates show the roll: pitch {level.Rotation?.X:0.#} before, {rolled.Rotation?.X:0.#} after Roll forward 90");
        }

        // DisplayedPose (kept from the flip days) includes an Australian / Spiderman flip on top of the driver's offset.
        {
            var space = new PlaySpace(() => NewUprightCalibration(), _ => { }, () => { });
            var offset = Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(.3f, -.2f, .1f));
            Vector3 shift = new(.2f, -.4f, .7f);
            bool none = space.DisplayedPose(shift, offset).Equals(space.AppliedPose(shift, offset));
            var flip = SpaceFlip.Australian(NewUprightCalibration().Origin, new Vector3(.1f, 1.7f, -.3f), .4f);
            space.SetFlip(flip);
            var shown = space.DisplayedPose(shift, offset);
            var expected = space.AppliedPose(flip.Apply(shift), Quaternion.Normalize(flip.Rotation * offset));
            var plain = space.AppliedPose(shift, offset);
            Check(none && shown.Equals(expected) && !shown.Equals(plain) && MathF.Abs(shown.Forward.Y - plain.Forward.Y) + Vector3.Distance(shown.Position, plain.Position) > .1f,
                "DisplayedPose is AppliedPose with no flip, and has an Australian flip on top of the driver's offset when there is one");
        }
    }
}
