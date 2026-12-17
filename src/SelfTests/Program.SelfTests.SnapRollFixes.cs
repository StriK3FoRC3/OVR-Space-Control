// Self-tests: Snap Roll review fixes (called by TestSnapRoll): the exact angle compare, the give-up time that follows a stretched roll, a roll that ends where it may not run, a pivot that drops out mid-roll,
// a stalled display frame, Upright pressed at the start of a roll, the 0 ms gimmick level target, the Upright heading guard at 140 / 160 degrees, DisplayedPose against the driver's order.
using System.Numerics;

internal static partial class Program
{
    private static void SnapRollFixChecks()
    {
        SnapRollExactCompareChecks();
        SnapRollStretchChecks();
        SnapRollBlockedChecks();
        SnapRollDropoutChecks();
        SnapRollNotReadyChecks();
        SnapRollUprightPressChecks();
        SnapRollUprightGuardChecks();
        SnapRollLevelTargetChecks();
        SnapRollLevelWiringChecks();
        SnapRollDisplayedOrderChecks();
    }

    // The compare helper itself: a roll that is 0.3 degrees off is not the same, the exact one is.
    private static void SnapRollExactCompareChecks()
    {
        var axis = Vector3.UnitX;
        var exact = SnapQuarter(axis, -90);
        Check(SnapSame(exact, SnapQuarter(axis, -90)) && !SnapSame(exact, SnapQuarter(axis, -90.3f)) && !SnapSame(exact, SnapQuarter(Vector3.Normalize(new Vector3(1, .006f, 0)), -90)) && SnapSame(exact, -exact),
            "SnapSame tells a roll that is 0.3 degrees off (angle or axis) from the exact one, and q from -q as the same");
    }

    // The driver stretches a roll over a pose gap: the give-up time moves with an ack that still advances, and not past 1000 ms of no progress.
    private static void SnapRollStretchChecks()
    {
        (int Pivot, Vector3 Axis)? Begin() => (3, Vector3.UnitX);
        var roller = new SnapRoller(5);
        roller.Roll(-1);
        roller.Step(1000, 1, false, 0, 0, 500, Begin, out var start);
        bool moving = roller.Step(1900, 2, true, start.Epoch, start.Angle * .5f, 500, Begin, out _) == SnapRollEvent.None; // 900 ms in, the ack advanced: the deadline is 900 + 1000
        bool stillWaiting = roller.Step(2900, 3, true, start.Epoch, start.Angle * .5f, 500, Begin, out _) == SnapRollEvent.None && roller.Running;
        bool moved = roller.Step(3000, 4, true, start.Epoch, start.Angle * .8f, 500, Begin, out _) == SnapRollEvent.None; // advanced again at 2000 ms in: the deadline is 3000
        bool notYet = roller.Step(3999, 5, true, start.Epoch, start.Angle * .8f, 500, Begin, out _) == SnapRollEvent.None;
        bool gaveUp = roller.Step(4001, 6, true, start.Epoch, start.Angle * .8f, 500, Begin, out _) == SnapRollEvent.GaveUp;
        Check(moving && stillWaiting && moved && notYet && gaveUp, "While the driver's ack still advances the roll's give-up time moves with it; with no progress it gives up 1000 ms later");
    }

    private static void SnapRollWriteBlock(SmoothResetRig rig, int epoch, float angle, float seconds)
    {
        var view = rig.Channel!.View;
        int sequence = view.ReadInt32(708) & ~1;
        view.Write(708, sequence + 1);
        view.Write(712, epoch); view.Write(716, 0);
        view.Write(720, 0f); view.Write(724, 1f); view.Write(728, 0f);
        view.Write(732, angle); view.Write(736, seconds);
        view.Write(708, sequence + 2);
    }

    // A block that meets command 0 (a Reset, a teleport mode) or a hold is over: nothing lands later, and the ack keeps the angle really applied (0), so the app does not take it for a finished roll.
    private static void SnapRollBlockedChecks()
    {
        using var rig = SnapRig();
        rig.Channel!.View.Write(4, 0);
        SnapRollWriteBlock(rig, 999, 1f, 0);
        for (int tick = 0; tick < 4; tick++) rig.Tick();
        var view = rig.Channel.View;
        bool ended = view.ReadInt32(740) == 999 && MathF.Abs(view.ReadSingle(744)) < 1e-9f && RotationDegrees(rig.Rotation) < 1e-6;
        view.Write(4, 2);
        for (int tick = 0; tick < 4; tick++) rig.Tick();
        Check(ended && RotationDegrees(rig.Rotation) < 1e-6 && MathF.Abs(view.ReadSingle(744)) < 1e-9f, "A block that meets command 0 is over: the ack names the epoch with angle 0 and nothing lands when the command is 2 again");

        // The app: a roll that is blocked (never started) is not taken for a finished one; it gives up with a text.
        using var blocked = SnapRig();
        SnapPress(blocked, DashboardAction.WristRollForward90);
        blocked.Tick();
        blocked.Channel!.View.Write(4, 0);
        for (int tick = 0; tick < 5; tick++) blocked.Tick();
        bool stuck = blocked.Window.SnapRollerForTest.Running;
        for (int tick = 0; tick < 200 && blocked.Window.SnapRollerForTest.Busy; tick++) blocked.Tick();
        Check(stuck && !blocked.Window.SnapRollerForTest.Busy && blocked.Window.ReadyTextsForTest().Ready.StartsWith("Roll stopped."), "A roll the driver ended at command 0 is not taken for finished: the app gives up with its text");
    }

    // A pivot that drops out for 385 ms in the middle of a 500 ms roll: the roll waits, then goes on without a jump and still ends at the full angle.
    private static void SnapRollDropoutChecks()
    {
        using var rig = SnapRig(pivot: DragPivot.FirstTracker);
        rig.SetDevice(3, new Vector3(.8f, 1.1f, -.6f));
        rig.Tick();
        SnapPress(rig, DashboardAction.WristRollForward90);
        for (int tick = 0; tick < 15; tick++) rig.Tick();
        rig.SetDevice(3, new Vector3(.8f, 1.1f, -.6f), tracked: false);
        for (int tick = 0; tick < 35; tick++) rig.Tick();
        double frozenAt = RotationDegrees(rig.Rotation);
        rig.SetDevice(3, new Vector3(.8f, 1.1f, -.6f));
        int? ticks = SnapRun(rig);
        double worstStep = 0;
        for (int i = 1; i < rig.Poses.Count; i++)
            worstStep = Math.Max(worstStep, RotationDegrees(rig.Poses[i].Rotation * Quaternion.Inverse(rig.Poses[i - 1].Rotation)));
        Check(ticks is not null && frozenAt < 89 && worstStep < 5 && SnapSame(rig.Rotation, SnapQuarter(SnapRightOf(rig.RawOrientation), -90)),
            $"A pivot gone mid-roll stretches the roll: no pose turns more than {worstStep:0.0} degrees (a jump would be about 70), and it ends at 90 degrees ({RotationDegrees(rig.Rotation):0.000})");
    }

    // The display frame stalls (a streamed headset): the roll goes on in the driver, the app keeps waiting, and only a driver that stays silent ends it, with a text.
    private static void SnapRollNotReadyChecks()
    {
        using (var rig = SnapMidRoll())
        {
            var view = rig.Channel!.View;
            view.Write(160, 1); // display correction on, no display frame stamp: not Ready
            for (int tick = 0; tick < 40; tick++) rig.Tick(); // 440 ms
            bool waiting = rig.Window.SnapRollerForTest.Busy && SnapBlockEpoch(rig) != 0;
            view.Write(160, 0);
            Check(waiting && SnapRun(rig) is not null && SnapSame(rig.Rotation, SnapQuarter(SnapRightOf(rig.RawOrientation), -90)), "A display frame that stalls for 440 ms does not cancel a roll: it ends at 90 degrees");
        }
        using (var rig = SnapMidRoll())
        {
            rig.Channel!.View.Write(160, 1);
            for (int tick = 0; tick < 160 && rig.Window.SnapRollerForTest.Busy; tick++) rig.Tick(); // up to 1.8 s
            Check(!rig.Window.SnapRollerForTest.Busy && SnapBlockEpoch(rig) == 0 && rig.Window.ReadyTextsForTest().Ready == "Roll stopped. The driver stopped answering.", "A driver that stays not Ready for over 1.5 s ends the roll with a text");
        }
        Check(MainWindow.SnapRollRefusal(false, true, false, false, false, false, false, driverHasView: true) == "Can't roll: the headset's driver is not sending frames." &&
            MainWindow.SnapRollRefusal(false, false, false, false, false, false, false) is { } text && text.StartsWith("Snap Roll needs the SteamVR driver"), "A stalled display frame is not reported as a missing driver");
    }

    // Upright pressed right after a roll started (the tilt is still under 0.5 degrees): the press stops the roll instead of "Already upright."; the tilt, start and target come from a read after the stop.
    private static void SnapRollUprightPressChecks()
    {
        using var rig = SnapRig();
        SnapPress(rig, DashboardAction.WristRollForward90);
        rig.Tick();
        rig.Tick();
        double early = RotationDegrees(rig.Rotation);
        bool precondition = rig.Window.SnapRollerForTest.Busy && early < .5;
        rig.Window.Act(DashboardAction.WristUpright);
        double atPress = RotationDegrees(rig.Rotation);
        for (int tick = 0; tick < 60; tick++) rig.Tick();
        Check(precondition && SnapBlockEpoch(rig) == 0 && !rig.Window.SnapRollerForTest.Busy && rig.Window.ReadyTextsForTest().Ready != "Already upright." && RotationDegrees(rig.Rotation) < atPress + .3,
            $"Upright pressed at the start of a roll (tilt {early:0.00} degrees) stops it and does not say Already upright; no more of the roll lands ({atPress:0.00} -> {RotationDegrees(rig.Rotation):0.00} degrees)");

        // A roll under way, the driver publishing its offset only on every third pose (it steps the roll on every one): the Upright turn starts from the offset published after the stop,
        // so the first writes do not set the view back by the steps the stale offset lacks.
        double worstBack = 0, worstLag = 0;
        bool ended = true;
        for (int extra = 0; extra < 3; extra++)
        {
            using var mid = SnapRig();
            mid.PublishEvery = 3;
            SnapPress(mid, DashboardAction.WristRollForward90);
            for (int tick = 0; tick < 15 + extra; tick++) mid.Tick();
            worstLag = Math.Max(worstLag, RotationDegrees(mid.Rotation) - RotationDegrees(SnapPublishedRotation(mid)));
            mid.Window.Act(DashboardAction.WristUpright);
            double previous = RotationDegrees(mid.Rotation);
            for (int tick = 0; tick < 12; tick++)
            {
                mid.Tick();
                double now = RotationDegrees(mid.Rotation);
                worstBack = Math.Max(worstBack, previous - now); // the smooth 300 ms turn gives about 1 degree a tick; a start from the stale offset gives that plus the lag at once
                previous = now;
            }
            for (int tick = 0; tick < 60; tick++) mid.Tick();
            ended &= RotationDegrees(mid.Rotation) < .01;
        }
        Check(worstLag > .5 && worstBack < 1.8 && ended, $"Upright mid-roll with a lagging publish (the published offset is up to {worstLag:0.0} degrees behind): the first Upright writes do not set the view back (largest step {worstBack:0.00} degrees a tick) and it ends upright");
    }

    private static Quaternion SnapPublishedRotation(SmoothResetRig rig) { var view = rig.Channel!.View; return new Quaternion(view.ReadSingle(76), view.ReadSingle(80), view.ReadSingle(84), view.ReadSingle(88)); }

    // A gimmick (Australian) with a flip time of 0 ms starts from a tilt above 150 degrees: the level ends at the same target as the eased one (the user keeps facing the way they faced).
    private static void SnapRollLevelTargetChecks()
    {
        var up = Vector3.UnitY;
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 170 * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(up, .5f);
        var target = Quaternion.CreateFromAxisAngle(up, -1.1f);
        var (translation, offset) = MainWindow.UprightOffset(up, new Vector3(.3f, .2f, -.4f), rotation, new Vector3(0, 1.6f, 0), target);
        var (_, plain) = MainWindow.UprightOffset(up, new Vector3(.3f, .2f, -.4f), rotation, new Vector3(0, 1.6f, 0));
        Check(SnapSame(offset, target) && SnapSame(plain, MainWindow.UprightPart(up, rotation)) && !SnapSame(offset, plain, .1f) && Vector3.Distance(translation, new Vector3(0, 1.6f, 0) - Vector3.Transform(MainWindow.UnmovedHead(new Vector3(0, 1.6f, 0), new Vector3(.3f, .2f, -.4f), rotation), target)) < 1e-4f,
            "UprightOffset ends with the level's own target when it is given one, and with the twist otherwise");
        var ends = new List<(Quaternion Head, float Tilt, bool On)>();
        foreach (int flipMs in new[] { 0, 500 })
        {
            using var rig = SnapRig(instant: true);
            rig.Window.ApplySavedForTest(rig.Window.SettingsNow with { AustralianFlipMs = flipMs, SnapRollInstant = true });
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            rig.RawOrientation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, 25 * MathF.PI / 180f) * rig.RawOrientation);
            rig.Tick();
            rig.Tick();
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            float tilt = MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation) * 180 / MathF.PI;
            rig.Window.Act(DashboardAction.GimmickToggle);
            for (int tick = 0; tick < 200 && rig.Window.DriverLevelling; tick++) rig.Tick();
            for (int tick = 0; tick < 20; tick++) rig.Tick();
            ends.Add((SnapSeenOrientation(rig), tilt, rig.Window.IsGimmickOn));
        }
        Check(ends[0].Tilt > 150 && ends[0].On && ends[1].On && SnapSame(ends[0].Head, ends[1].Head, .05f),
            $"Australian with a flip time of 0 ms ends facing the same way as one with 500 ms, from {ends[0].Tilt:0} degrees of tilt");
    }

    // The same start from a tilt whose twist and head rule differ by over .1 rad (160 degrees about the head's right, twist 1.2 rad): the 0 ms level must take the head rule like the eased one
    // (without the target handed to UprightOffset the 0 ms fold keeps the twist and the user ends facing another way).
    private static void SnapRollLevelWiringChecks()
    {
        var ends = new List<Matrix34>();
        double gap = 0;
        foreach (int flipMs in new[] { 0, 500 })
        {
            using var rig = SnapRig();
            rig.Window.ApplySavedForTest(rig.Window.SettingsNow with { AustralianFlipMs = flipMs });
            rig.RawOrientation = Quaternion.CreateFromYawPitchRoll(.9f, 0, 0);
            rig.Tick();
            rig.Tick();
            var forward = SnapFlatForward(SnapSeenOrientation(rig));
            var tilted = Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY)), 160 * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1.2f);
            rig.SetOffset(tilted, rig.SeenHead - Vector3.Transform(rig.RawHead, tilted));
            rig.Tick();
            rig.Tick();
            gap = RotationDegrees(Quaternion.Normalize(MainWindow.UprightPart(Vector3.UnitY, rig.Rotation) * Quaternion.Inverse(MainWindow.UprightTarget(Vector3.UnitY, rig.Rotation, SnapSeenOrientation(rig)))));
            rig.Window.Act(DashboardAction.GimmickToggle);
            for (int tick = 0; tick < 200 && rig.Window.DriverLevelling; tick++) rig.Tick();
            for (int tick = 0; tick < 20; tick++) rig.Tick();
            ends.Add(rig.Calibration.Origin); // the level's rest is folded into the play space: the turn it ended with is in the origin
            Check(rig.Window.IsGimmickOn, $"Australian is on after a level with a flip time of {flipMs} ms");
        }
        Check(gap > 5 && Vector3.Distance(ends[0].Rotate(Vector3.UnitX), ends[1].Rotate(Vector3.UnitX)) < .02f && Vector3.Distance(ends[0].Rotate(Vector3.UnitZ), ends[1].Rotate(Vector3.UnitZ)) < .02f, $"A 0 ms gimmick level from 160 degrees folds the same turn into the play space as the eased one, though twist and head rule are {gap:0} degrees apart");
    }

    // Upright's heading guard: up to 150 degrees of tilt the twist, above it the head rule (through the real Upright press, not the pure function).
    private static void SnapRollUprightGuardChecks()
    {
        foreach (float degrees in new[] { 140f, 160f })
        {
            using var rig = SnapRig();
            rig.RawOrientation = Quaternion.CreateFromYawPitchRoll(.9f, 0, 0);
            rig.Tick();
            rig.Tick();
            var forward = SnapFlatForward(SnapSeenOrientation(rig));
            var tilted = Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY)), degrees * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1.2f);
            Vector3 head = rig.SeenHead;
            rig.SetOffset(tilted, head - Vector3.Transform(rig.RawHead, tilted));
            rig.Tick();
            rig.Tick();
            var before = rig.Rotation;
            var twist = MainWindow.UprightPart(Vector3.UnitY, before);
            var headRule = MainWindow.UprightTarget(Vector3.UnitY, before, SnapSeenOrientation(rig));
            rig.Window.Act(DashboardAction.WristUpright);
            for (int tick = 0; tick < 80; tick++) rig.Tick();
            bool differ = degrees <= 150 || !SnapSame(twist, headRule, .1f); // above the guard the two targets must be told apart (UprightTarget returns the twist itself up to 150)
            Check(differ && SnapSame(rig.Rotation, degrees <= 150 ? twist : headRule, 5e-3f), $"Upright from {degrees} degrees of tilt ends at the {(degrees <= 150 ? "twist" : "head rule")} target (the two differ: {differ})");
        }
    }

    // DisplayedPose against the driver's order (offset first, then the flip): a raw point and axis put through both, then read in play space.
    private static void SnapRollDisplayedOrderChecks()
    {
        var calibration = NewUprightCalibration();
        var space = new PlaySpace(() => calibration, _ => { }, () => { });
        var offset = Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(.3f, -.2f, .1f));
        Vector3 shift = new(.2f, -.4f, .7f);
        var flip = SpaceFlip.Australian(calibration.Origin, new Vector3(.1f, 1.7f, -.3f), .4f);
        space.SetFlip(flip);
        var shown = space.DisplayedPose(shift, offset);
        // The pose of the starting origin: its point and its X axis go through the offset (rotation, then shift), then through the flip, then back into play-space coordinates.
        Vector3 raw = calibration.Origin.Position;
        Vector3 seen = Vector3.Transform(Vector3.Transform(raw, offset) + shift, flip.Rotation) + flip.Translation;
        var expectedPosition = calibration.Origin.Unrotate(seen - calibration.Origin.Position);
        var expectedX = calibration.Origin.Unrotate(Vector3.Transform(Vector3.Transform(calibration.Origin.Rotate(Vector3.UnitX), offset), flip.Rotation));
        Check(Vector3.Distance(shown.Position, expectedPosition) < 1e-4f && Vector3.Distance(shown.Rotate(Vector3.UnitX), expectedX) < 1e-4f,
            "DisplayedPose = the driver's order: the offset first, then the flip (a known point and axis put through both)");
    }
}
