// Self-tests: Snap Roll's Absolute switch = direction only (SnapRollAbsoluteChecks, called by TestSnapRoll): the play space's own axes, a press that keeps its Absolute state, every direction's +90 / -90 about the play space's axis
// through the Rotation point (the owner's example: 2 m right of the centre, facing left), a yawed, moved and tilted-by-the-driver play space, a controller / tracker as Rotation point, the same bytes as before with Absolute off,
// the older driver (turn version 1: Absolute still rolls), Instant and the delay, Upright and Reset, the setting, the page rows and the preview text fit.
using System.Numerics;

internal static partial class Program
{
    private static void SnapRollAbsoluteChecks()
    {
        SnapAbsolutePureChecks();
        SnapAbsoluteOutcomeChecks();
        SnapAbsoluteSpaceChecks();
        SnapAbsoluteBehaviourChecks();
        SnapAbsoluteDriverChecks();
        SnapAbsoluteSettingsChecks();
        SnapAbsolutePageChecks();
    }

    /// <summary>A play space calibration that is level and turned by <paramref name="yaw"/> (its own right / forward / up as Origin's columns), with its origin at <paramref name="position"/>.</summary>
    private static CalibrationSnapshot SnapAbsCalibration(float yaw, Vector3 position)
    {
        var turn = Quaternion.CreateFromYawPitchRoll(yaw, 0, 0);
        return new CalibrationSnapshot(Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, turn), Vector3.UnitY, Vector3.Transform(Vector3.UnitZ, turn), position), [new(-1, 0, -1), new(1, 0, -1), new(1, 0, 1), new(-1, 0, 1)]);
    }

    /// <summary>Gives the rig's window a play space that reads <paramref name="calibration"/> (and shows into the rig's Calibration): the rig's own one is already cached.</summary>
    private static PlaySpace SnapAbsInstall(SmoothResetRig rig, CalibrationSnapshot calibration)
    {
        rig.Calibration = calibration;
        var space = new PlaySpace(() => rig.Calibration, shown => rig.Calibration = shown, () => { });
        rig.Window.UseSpaceForTest(space);
        rig.Tick();
        return space;
    }

    /// <param name="owner">The owner's example: the head stands 2 m to the right of the play space centre and faces left (90 degrees from the play space's front), a little pitched.</param>
    private static SmoothResetRig SnapAbsRig(SnapRollDirection direction, bool instant = true, DragPivot pivot = DragPivot.Headset, int channelBytes = 0, bool absolute = true, int delay = 0, float yaw = 2f, float pitch = .5f, bool owner = false, int offsetCm = 0)
    {
        var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, channelBytes: channelBytes);
        rig.Window.ApplySavedForTest(rig.Window.SettingsNow with { SnapRollInstant = instant, SnapRollPivot = pivot, SnapRollMs = 500, SnapRollDirection = direction, SnapRollAbsolute = absolute, SnapRollDelayMs = delay, SnapRollOffsetCm = offsetCm });
        rig.RawOrientation = Quaternion.CreateFromYawPitchRoll(yaw, pitch, 0); // the head looks well away from the play space's front
        if (owner)
        {
            var origin = rig.Start.Origin;
            rig.RawHead = origin.Position + origin.Rotate(Vector3.UnitX) * 2f + Vector3.UnitY * 1.7f;
            rig.RawOrientation = Quaternion.CreateFromYawPitchRoll(MathF.Atan2(-origin.Forward.X, -origin.Forward.Z) + MathF.PI / 2, .3f, 0);
        }
        rig.Tick();
        rig.Tick();
        return rig;
    }

    private static void SnapAbsSet(SmoothResetRig rig, bool absolute) => rig.Window.ApplySavedForTest(rig.Window.SettingsNow with { SnapRollAbsolute = absolute });

    /// <summary>The play space's own axis a direction rolls about, worked out here from the calibration's columns: right, back (+Z column) or up.</summary>
    private static Vector3 SnapAbsAxis(SnapRollDirection direction, CalibrationSnapshot calibration) => direction switch
    {
        SnapRollDirection.Sideways => calibration.Origin.Rotate(Vector3.UnitZ),
        SnapRollDirection.Turn => Vector3.UnitY,
        _ => calibration.Origin.Rotate(Vector3.UnitX)
    };

    private static Vector3 SnapSeenPoint(SmoothResetRig rig, Vector3 raw) => Vector3.Transform(raw, rig.Rotation) + rig.Translation;
    private static Quaternion SnapTurnedBy(Quaternion from, Vector3 axis, float degrees) => Quaternion.Normalize(from * SnapQuarter(axis, degrees));

    // Pure: the axes of the play space for the three directions (plain and yawed), the sign meaning of the head path, a press keeps its Absolute state.
    private static void SnapAbsolutePureChecks()
    {
        bool axes = true, same = true;
        foreach (float yaw in new[] { 0f, .4f, -2.3f, 3f })
        {
            var origin = SnapAbsCalibration(yaw, new Vector3(.3f, 0, -.2f)).Origin;
            Vector3 right = origin.Rotate(Vector3.UnitX), forward = origin.Forward, up = Vector3.UnitY;
            axes &= Vector3.Distance(forward, -origin.Rotate(Vector3.UnitZ)) < 1e-6f &&
                SnapRoller.Axis(SnapRollDirection.ForwardBack, right, forward, up) is { } a && Vector3.Distance(a, right) < 1e-5f &&
                SnapRoller.Axis(SnapRollDirection.Sideways, right, forward, up) is { } b && Vector3.Distance(b, -forward) < 1e-5f &&
                SnapRoller.Axis(SnapRollDirection.Turn, right, forward, up) is { } c && Vector3.Distance(c, up) < 1e-6f;
            // A head that stands exactly in the play space's orientation gets the same axes from the head path: "+" means the same thing.
            var head = Quaternion.CreateFromYawPitchRoll(yaw, 0, 0);
            foreach (var direction in Enum.GetValues<SnapRollDirection>())
                same &= SnapRoller.Axis(direction, Vector3.Transform(Vector3.UnitX, head), -Vector3.Transform(Vector3.UnitZ, head), up) is { } viaHead && SnapRoller.Axis(direction, right, forward, up) is { } viaSpace && Vector3.Distance(viaHead, viaSpace) < 1e-4f;
        }
        Check(axes && same, "The play space's own axes (right = Origin +X, forward = -Z, up) give the Forward / back, Sideways (back) and Turn (up) axes for a plain and a yawed play space, the same as a head facing the same way");

        // A queued press keeps its Absolute state (also across its delay and the settle), and hands it to begin when that roll starts.
        var roller = new SnapRoller(3);
        var begun = new List<bool>();
        (int, Vector3)? Begin() { begun.Add(roller.BeginAbsolute); return (0, Vector3.UnitY); }
        roller.Roll(-1, SnapRollDirection.Turn, 1000, 0, true);
        roller.Roll(-1, SnapRollDirection.Sideways, 1000, 0, false);
        roller.Roll(-1, SnapRollDirection.ForwardBack, 1000, 200, true);
        roller.Roll(-1, SnapRollDirection.ForwardBack);
        var starts = new List<SnapRollStart>();
        long now = 1000;
        for (int step = 0; step < 40 && starts.Count < 4; step++)
        {
            now += 50;
            var ev = roller.Step(now, 10 + step * 4, true, roller.Epoch, roller.Angle, 0, Begin, out var start);
            if (ev == SnapRollEvent.Started) starts.Add(start);
        }
        Check(starts.Count == 4 && begun.SequenceEqual([true, false, true, false]) && starts.Select(s => s.Absolute).SequenceEqual([true, false, true, false]) && roller.Queued == 0 &&
            new SnapRoller(1).Roll(-1) && !new SnapRoller(1).BeginAbsolute,
            "A queued press keeps its Absolute state (true, false, true, false in order, also behind a delay), BeginAbsolute is valid while begin runs and the start carries it");
    }

    // Live, the owner's example: the head stands 2 m right of the play space centre and faces left. Every direction, + and -: the turn is about the play space's own axis through the HEAD (the Rotation point), so the head stays where
    // it is and the play space centre's seen point moves; the same press with Absolute off turns about the head's own axis.
    private static void SnapAbsoluteOutcomeChecks()
    {
        foreach (var direction in Enum.GetValues<SnapRollDirection>())
            foreach (bool plus in new[] { true, false })
            {
                using var rig = SnapAbsRig(direction, owner: true);
                var calibration = rig.Start;
                Vector3 centre = calibration.Origin.Position, head = rig.SeenHead, seenCentre = SnapSeenPoint(rig, centre);
                SnapPress(rig, plus ? DashboardAction.WristRollForward90 : DashboardAction.WristRollBack90);
                int? ticks = SnapRun(rig);
                var expected = SnapQuarter(SnapAbsAxis(direction, calibration), plus ? -90 : 90);
                float centreMoved = Vector3.Distance(SnapSeenPoint(rig, centre), seenCentre), headMoved = Vector3.Distance(rig.SeenHead, head);
                // The same press with Absolute off (the head path): the head's own axis (here the play space's front / side, not its right), not for Turn (both turn about up); the head stays either way.
                using var twin = SnapAbsRig(direction, absolute: false, owner: true);
                SnapPress(twin, plus ? DashboardAction.WristRollForward90 : DashboardAction.WristRollBack90);
                SnapRun(twin);
                bool differs = direction == SnapRollDirection.Turn || !SnapSame(twin.Rotation, rig.Rotation, .05f);
                Check(ticks is not null && SnapSame(rig.Rotation, expected) && headMoved < 1e-3f && centreMoved > 1f && differs && Vector3.Distance(twin.SeenHead, head) < 1e-3f && rig.Channel!.View.ReadInt32(716) == 0 && rig.Channel.View.ReadSingle(748) == 0,
                    $"Absolute {direction} {(plus ? "+" : "-")}90 with the head 2 m right of the centre facing left: a turn about the play space's own axis, the head's seen point moved {headMoved * 1000:0.000} mm, the play space centre moved {centreMoved:0.00} m, not the head path's result (headset pivot, no point)");
            }

        // Smooth: the head's seen point stays at every pose of the eased roll, and the roll really eases (a middle pose is in between).
        foreach (var direction in Enum.GetValues<SnapRollDirection>())
        {
            using var rig = SnapAbsRig(direction, instant: false, owner: true);
            Vector3 head = rig.SeenHead;
            SnapPress(rig, DashboardAction.WristRollForward90);
            float worst = 0, middle = 0;
            int? ticks = null;
            for (int tick = 1; tick <= 400 && ticks is null; tick++)
            {
                rig.Tick();
                worst = MathF.Max(worst, Vector3.Distance(rig.SeenHead, head));
                if (tick == 25) middle = (float)RotationDegrees(rig.Rotation);
                if (!rig.Window.SnapRollerForTest.Busy) ticks = tick;
            }
            Check(ticks is not null && ticks > 30 && worst < 1e-3f && middle > 10 && middle < 80 && SnapSame(rig.Rotation, SnapQuarter(SnapAbsAxis(direction, rig.Start), -90)),
                $"Absolute {direction} smooth: the head's seen point stays within {worst * 1000:0.000} mm at every pose ({middle:0} degrees after 25 ticks), the end is the 90 degree turn about the play space axis");
        }

        // A controller as the Rotation point: that controller's seen position stays through an eased roll and at its end (all three directions, + and -); the block names the device.
        foreach (var direction in Enum.GetValues<SnapRollDirection>())
            foreach (bool plus in new[] { true, false })
            {
                using var rig = SnapAbsRig(direction, instant: false, pivot: DragPivot.RightController, owner: true);
                rig.SetDevice(2, rig.RawHead + new Vector3(.3f, -.5f, -.2f));
                rig.Tick();
                var seenDevice = rig.PivotPose(DragPivot.RightController).Pose.Matrix.Position;
                Vector3 head = rig.SeenHead;
                SnapPress(rig, plus ? DashboardAction.WristRollForward90 : DashboardAction.WristRollBack90);
                float worst = 0;
                int? ticks = null;
                for (int tick = 1; tick <= 400 && ticks is null; tick++)
                {
                    rig.Tick();
                    worst = MathF.Max(worst, Vector3.Distance(rig.PivotPose(DragPivot.RightController).Pose.Matrix.Position, seenDevice));
                    if (!rig.Window.SnapRollerForTest.Busy) ticks = tick;
                }
                Check(ticks is not null && worst < 1e-4f && SnapSame(rig.Rotation, SnapQuarter(SnapAbsAxis(direction, rig.Start), plus ? -90 : 90)) && Vector3.Distance(rig.SeenHead, head) > .1f && rig.Channel!.View.ReadInt32(716) == 3,
                    $"Absolute {direction} {(plus ? "+" : "-")}90 about the right controller: the play space's axis, the controller's seen point stays within {worst * 1000:0.000} mm, the block names device 2 + 1");
            }

        // The head does not matter: two very different heads give the same rotation and the same offset.
        using (var first = SnapAbsRig(SnapRollDirection.ForwardBack, yaw: 2f, pitch: .5f))
        using (var second = SnapAbsRig(SnapRollDirection.ForwardBack, yaw: -1.1f, pitch: -.4f))
        {
            SnapPress(first, DashboardAction.WristRollForward90, DashboardAction.WristRollBack45);
            SnapPress(second, DashboardAction.WristRollForward90, DashboardAction.WristRollBack45);
            SnapRun(first);
            SnapRun(second);
            Check(SnapSame(first.Rotation, second.Rotation, 1e-4f) && Vector3.Distance(first.Translation, second.Translation) < 1e-4f && RotationDegrees(first.Rotation) > 40,
                "An Absolute roll does not look at the head: two different heads give the same rotation and offset");
        }

        // Mixed queue: each press keeps the Absolute state it was pressed with (a delay holds them all until the switch was flipped twice).
        using (var rig = SnapAbsRig(SnapRollDirection.ForwardBack, delay: 400))
        {
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapAbsSet(rig, false);
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapAbsSet(rig, true);
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapAbsSet(rig, false); // changed again before any roll starts
            SnapRun(rig);
            var room = SnapAbsAxis(SnapRollDirection.ForwardBack, rig.Start);
            var look = SnapRightOf(rig.RawOrientation);
            var expected = SnapQuarter(room, -90) * SnapQuarter(look, -90) * SnapQuarter(room, -90);
            Check(SnapSame(rig.Rotation, expected) && !SnapSame(rig.Rotation, SnapQuarter(look, -270), .05f) && !SnapSame(rig.Rotation, SnapQuarter(room, -270), .05f),
                "Absolute, head and Absolute presses queued with the switch flipped between them roll in that order, each about its own axis");
        }
    }

    // A yawed play space, a calibration-layer move (starting differs from current), a driver offset with tilt and earlier rolls: still the starting axes and centre.
    private static void SnapAbsoluteSpaceChecks()
    {
        // A yawed starting calibration far from the origin.
        foreach (var direction in Enum.GetValues<SnapRollDirection>())
        {
            using var rig = SnapAbsRig(direction);
            var calibration = SnapAbsCalibration(-1.3f, new Vector3(-.8f, 0, 1.1f));
            SnapAbsInstall(rig, calibration);
            Vector3 centre = calibration.Origin.Position, head = rig.SeenHead;
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            Check(SnapSame(rig.Rotation, SnapQuarter(SnapAbsAxis(direction, calibration), -90)) && Vector3.Distance(rig.SeenHead, head) < 1e-3f,
                $"Absolute {direction} +90 in a yawed play space (yaw -1.3, centre {centre.X:0.0}, {centre.Z:0.0}): its axis, the head stays");
        }

        // The calibration layer moved the play space (a jump and a turn): the starting calibration is still the room.
        foreach (var direction in Enum.GetValues<SnapRollDirection>())
        {
            using var rig = SnapAbsRig(direction);
            var start = SnapAbsCalibration(.9f, new Vector3(.5f, 0, .4f));
            var space = SnapAbsInstall(rig, start);
            var moved = start.Shift(new Vector3(1.6f, 0, -.9f)).TurnAroundHead(rig.RawHead, 1.2f);
            space.ShowReturnStep(moved);
            rig.Tick();
            bool differs = space.StartingCalibration is { } kept && kept.Matches(start) && !space.CurrentCalibration().Matches(start) && Vector3.Distance(space.CurrentCalibration().Origin.Position, start.Origin.Position) > .5f &&
                Vector3.Distance(space.CurrentCalibration().Origin.Rotate(Vector3.UnitX), start.Origin.Rotate(Vector3.UnitX)) > .5f;
            Vector3 head = rig.SeenHead;
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            Check(differs && SnapSame(rig.Rotation, SnapQuarter(SnapAbsAxis(direction, start), -90)) && Vector3.Distance(rig.SeenHead, head) < 1e-3f,
                $"Absolute {direction} +90 after the play space was moved and turned in the calibration layer: still the starting axes, the head stays");
        }

        // A driver offset with a 3D-drag tilt, then earlier rolls (a head roll, an Absolute one): the same room axes, the head's seen point stays, the offset composes by the turn about that axis.
        foreach (var direction in new[] { SnapRollDirection.ForwardBack, SnapRollDirection.Sideways })
        {
            using var rig = SnapAbsRig(direction);
            var tilt = Quaternion.CreateFromYawPitchRoll(.5f, .35f, -.2f);
            rig.SetOffset(tilt, new Vector3(.4f, .3f, -.2f));
            rig.Tick();
            rig.Tick();
            var room = SnapAbsAxis(direction, rig.Start);
            Vector3 head = rig.SeenHead;
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            bool tilted = SnapSame(rig.Rotation, SnapTurnedBy(tilt, room, -90)) && Vector3.Distance(rig.SeenHead, head) < 1e-3f;
            // an earlier head roll in between: the next Absolute roll still turns about the room axis, composed on what the offset is now
            SnapAbsSet(rig, false);
            SnapPress(rig, DashboardAction.WristRollBack45);
            SnapRun(rig);
            var afterHead = rig.Rotation;
            head = rig.SeenHead;
            SnapAbsSet(rig, true);
            SnapPress(rig, DashboardAction.WristRollForward45);
            SnapRun(rig);
            Check(tilted && SnapSame(rig.Rotation, SnapTurnedBy(afterHead, room, -45)) && Vector3.Distance(rig.SeenHead, head) < 1e-3f,
                $"Absolute {direction} with a 3D-drag tilt in the driver offset and an earlier head roll: still the room's axis, the head stays (the offset turns by +90 and +45 about it)");
        }
    }

    // The Rotation point is ignored, Absolute off writes what it wrote before, Instant and the delay, Upright and Reset, the debug / stop texts.
    private static void SnapAbsoluteBehaviourChecks()
    {
        // A tracker that is not connected refuses a head roll and an Absolute one alike (the Rotation point is the pivot in both modes): the text, nothing queued, nothing written.
        foreach (bool absolute in new[] { false, true })
        {
            using var rig = SnapAbsRig(SnapRollDirection.ForwardBack, pivot: DragPivot.FirstTracker + 2, absolute: absolute);
            int sequence = rig.Channel!.View.ReadInt32(708);
            SnapPress(rig, DashboardAction.WristRollForward90);
            rig.Tick();
            rig.Tick();
            string said = rig.Window.ReadyTextsForTest().Ready;
            Check(!rig.Window.SnapRollerForTest.Busy && rig.Window.SnapRollerForTest.Queued == 0 && said == "Can't roll: tracker 3 is not connected." && SnapBlockEpoch(rig) == 0 && rig.Channel.View.ReadInt32(708) == sequence && RotationDegrees(rig.Rotation) < 1e-6,
                $"A tracker that is not connected refuses {(absolute ? "an Absolute" : "a head")} roll (\"{said}\"): nothing queued, nothing written");
        }

        // Absolute off writes exactly the old block: the headset pivot, the head's axis, a zero point.
        using (var rig = SnapAbsRig(SnapRollDirection.ForwardBack, absolute: false))
        {
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            var view = rig.Channel!.View;
            var axis = new Vector3(view.ReadSingle(720), view.ReadSingle(724), view.ReadSingle(728));
            Check(view.ReadInt32(716) == 0 && Vector3.Distance(axis, SnapRightOf(rig.RawOrientation)) < 1e-4f && view.ReadSingle(748) == 0 && view.ReadSingle(752) == 0 && view.ReadSingle(756) == 0 && Math.Abs(view.ReadSingle(732) + MathF.PI / 2) < 1e-5f,
                "With Absolute off the block is what it was: the headset pivot, the head's own axis, no point");
        }

        // Instant and a delay: nothing is written while the press waits, then the instant roll lands about the room axis through the head.
        using (var rig = SnapAbsRig(SnapRollDirection.Sideways, delay: 300))
        {
            Vector3 head = rig.SeenHead;
            SnapPress(rig, DashboardAction.WristRollBack90);
            int tick = 0;
            bool nothingEarly = true;
            while (tick < 60 && SnapBlockEpoch(rig) == 0)
            {
                rig.Tick();
                tick++;
                if (tick <= 20) nothingEarly &= SnapBlockEpoch(rig) == 0 && rig.Window.SnapRollerForTest.Waiting;
            }
            int startedAt = tick;
            SnapRun(rig);
            Check(nothingEarly && startedAt > 20 && startedAt < 40 && SnapSame(rig.Rotation, SnapQuarter(SnapAbsAxis(SnapRollDirection.Sideways, rig.Start), 90)) && Vector3.Distance(rig.SeenHead, head) < 1e-3f,
                $"Absolute with Instant and a 300 ms delay: nothing is written while it waits (the roll began at tick {startedAt}), then it lands about the play space axis with the head fixed");
        }

        // Smooth with a delay too.
        using (var rig = SnapAbsRig(SnapRollDirection.ForwardBack, instant: false, delay: 200))
        {
            Vector3 head = rig.SeenHead;
            SnapPress(rig, DashboardAction.WristRollForward45);
            float worst = 0;
            for (int tick = 0; tick < 500 && rig.Window.SnapRollerForTest.Busy; tick++)
            {
                rig.Tick();
                worst = MathF.Max(worst, Vector3.Distance(rig.SeenHead, head));
            }
            Check(!rig.Window.SnapRollerForTest.Busy && worst < 1e-3f && SnapSame(rig.Rotation, SnapQuarter(SnapAbsAxis(SnapRollDirection.ForwardBack, rig.Start), -45)), "Absolute with a smooth roll and a 200 ms delay: the head's seen point stays through the whole roll");
        }

        // Upright after Absolute rolls brings the space level (the head stays); Reset is the plain Reset.
        using (var rig = SnapAbsRig(SnapRollDirection.ForwardBack))
        {
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            float tilt = MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation) * 180 / MathF.PI;
            Vector3 head = rig.SeenHead;
            rig.Window.Act(DashboardAction.WristUpright);
            for (int tick = 0; tick < 80; tick++) rig.Tick();
            Check(tilt > 80 && MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation) < .01f && Vector3.Distance(rig.SeenHead, head) < 2e-3f && !rig.Window.DriverLevellingNow,
                $"Upright after an Absolute roll (tilt {tilt:0} degrees) ends level with the head where it was");
        }
        foreach (var direction in Enum.GetValues<SnapRollDirection>())
        {
            using var rig = SnapAbsRig(direction);
            SnapPress(rig, DashboardAction.WristRollForward90, DashboardAction.WristRollBack45);
            SnapRun(rig);
            bool rolled = RotationDegrees(rig.Rotation) > 40 && rig.Translation.Length() > .05f;
            rig.Window.ResetPlaySpaceForTest();
            rig.Tick();
            Check(rolled && RotationDegrees(rig.Rotation) < .001 && rig.Translation == Vector3.Zero && rig.Channel!.View.ReadInt32(4) == 0 && rig.Calibration.Matches(rig.Start) && SnapBlockEpoch(rig) == 0, $"{direction}: Reset after Absolute rolls is the plain Reset");
        }

        // The stop text names the Rotation point for an Absolute roll and a head roll alike.
        foreach (bool absolute in new[] { true, false })
        {
            using var rig = SnapAbsRig(SnapRollDirection.ForwardBack, absolute: absolute);
            SnapPress(rig, DashboardAction.WristRollForward90);
            rig.Tick();
            bool started = SnapBlockEpoch(rig) != 0;
            rig.PosesRun = false; // the driver stops answering: no ack
            rig.Tick(ms: 1200);
            string said = rig.Window.ReadyTextsForTest().Ready;
            Check(started && !rig.Window.SnapRollerForTest.Busy && said == "Roll stopped. The driver did not finish the roll about the headset.",
                $"A roll the driver never acks gives up naming the Rotation point ({(absolute ? "Absolute" : "head")}: \"{said}\")");
        }
    }

    // The older driver (turn version 1, 748 bytes): Absolute needs no raw point (the Rotation point is a device), so it rolls there like a head roll does.
    private static void SnapAbsoluteDriverChecks()
    {
        const string offsetText = "The offset needs the updated driver. Restart SteamVR.";
        Check(MainWindow.SnapRollRefusal(true, true, false, false, false, false, false, true, true, false) == offsetText && MainWindow.SnapRollRefusal(true, true, false, false, false, false, false, true, false, false) is null &&
            MainWindow.SnapRollRefusal(true, true, false, false, false, false, false, true, true, true) is null && MainWindow.SnapRollRefusal(true, false, false, false, false, false, false, false, true, false) == "Snap Roll needs the updated driver. Restart SteamVR.",
            "The refusal rule: an offset in use on a driver without the turn point gives the offset text, no offset gives none, the older plain text wins when there is no turn block at all");

        using var rig = SnapAbsRig(SnapRollDirection.ForwardBack, channelBytes: 748);
        var view = rig.Channel!.View;
        Vector3 head = rig.SeenHead;
        SnapPress(rig, DashboardAction.WristRollForward90);
        int? ticks = SnapRun(rig);
        Check(ticks is not null && SnapSame(rig.Rotation, SnapQuarter(SnapAbsAxis(SnapRollDirection.ForwardBack, rig.Start), -90)) && view.ReadInt32(716) == 0 && Vector3.Distance(rig.SeenHead, head) < 1e-3f,
            "On the earlier driver (turn version 1) an Absolute roll works with offset 0: the play space's axis, the headset pivot, the head stays");
        using var plain = SnapAbsRig(SnapRollDirection.ForwardBack, channelBytes: 748, absolute: false);
        SnapPress(plain, DashboardAction.WristRollForward90);
        SnapRun(plain);
        Check(SnapSame(plain.Rotation, SnapQuarter(SnapRightOf(plain.RawOrientation), -90)) && plain.Channel!.View.ReadInt32(716) == 0, "On the earlier driver a roll with Absolute off still works as before (about the headset)");
    }

    private static void SnapAbsoluteSettingsChecks()
    {
        Check(!new AppSettings().SnapRollAbsolute && !AppSettings.FreshDefaults.SnapRollAbsolute && !new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true).SnapRollAbsolute, "Absolute is off in the settings, a fresh install and the panel state");
        using (var window = new MainWindow(connectOnShow: false))
        {
            bool fresh = !window.SettingsNow.SnapRollAbsolute && !window.PanelStateNow.SnapRollAbsolute;
            window.Act(DashboardAction.SnapRollAbsolute);
            bool on = window.SettingsNow.SnapRollAbsolute && window.PanelStateNow.SnapRollAbsolute;
            window.Act(DashboardAction.SnapRollAbsolute);
            Check(fresh && on && !window.SettingsNow.SnapRollAbsolute && !window.PanelStateNow.SnapRollAbsolute, "A new window starts with Absolute off, the switch turns it on and off, and the setting and the panel state follow");
        }

        string path = Path.Combine(Path.GetTempPath(), $"space-teleporter-snaproll-abs-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            file.Save(new AppSettings { SnapRollAbsolute = true, SnapRollDirection = SnapRollDirection.Sideways });
            bool roundTrip = file.Load() is { SnapRollAbsolute: true, SnapRollDirection: SnapRollDirection.Sideways };
            using var loaded = new MainWindow(connectOnShow: false);
            loaded.ApplySavedForTest(file.Load());
            File.WriteAllText(path, "{ \"SnapRollPivot\": 2, \"SnapRollInstant\": true, \"SnapRollMs\": 900, \"SnapRollDelayMs\": 700 }");
            var old = file.Load();
            File.WriteAllText(path, "{ \"SnapRollAbsolute\": \"nonsense\" }");
            bool badValue;
            try { file.Load(); badValue = false; } catch (System.Text.Json.JsonException) { badValue = true; }
            Check(roundTrip && loaded.SettingsNow.SnapRollAbsolute && loaded.PanelStateNow.SnapRollAbsolute && !old.SnapRollAbsolute && old is { SnapRollMs: 900, SnapRollDelayMs: 700, SnapRollInstant: true } && badValue,
                "Absolute round-trips through the settings file, a window applies it, a file without the key gives off, and a wrong JSON type for it makes the load throw a JsonException (like every bool setting)");
        }
        finally { File.Delete(path); }
    }

    private static void SnapAbsolutePageChecks()
    {
        int page = Gimmicks.SnapRollPage;
        using var window = new MainWindow(connectOnShow: false);
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + page);
        var shown = window.PanelStateNow with { TrackerNames = ["Vive Tracker 3.0 (LHR-0A1B2C3D)", "Tundra Tracker (LHR-9F8E7D6C)"] };
        var on = shown with { SnapRollAbsolute = true };
        var rows = DashboardPanel.GimmickRows(shown);
        var rowsOn = DashboardPanel.GimmickRows(on);
        string[] labels = ["Direction", "Direction from", "Rotation point", "Offset down (cm)", "Rotation", "Roll time (ms)", "Delay (ms)"];
        bool order = rows.Count == 7 && rowsOn.Count == 7 && rows.Select(r => r.Label).SequenceEqual(labels) && rowsOn.Select(r => r.Label).SequenceEqual(labels);
        var sw = rows[1];
        bool switchRow = sw.Kind == RowKind.Segment && sw.Value == "Center|Headset" && sw.Action == DashboardAction.SnapRollAbsolute && sw.On && sw.PickedChip == 1 && sw.Enabled && !rowsOn[1].On && rowsOn[1].PickedChip == 0 && rowsOn[1].Enabled &&
            DashboardPanel.GimmickHintText(shown).Contains("Rolls follow where you look.") && DashboardPanel.GimmickHintText(on).Contains("Rolls follow the play space, not where you look.");
        bool hits = ClickCentreGives(shown, DashboardAction.SnapRollAbsolute) && ClickCentreGives(on, DashboardAction.SnapRollAbsolute) && HasTarget(shown, DashboardAction.SnapRollAbsolute) && HasTarget(on, DashboardAction.SnapRollAbsolute);
        // The Rotation point row works as without Absolute: enabled, its normal value and hint, the warning for a tracker that is not connected.
        var offTracker = shown with { SnapRollPivot = DragPivot.FirstTracker + 5 };
        var onTracker = offTracker with { SnapRollAbsolute = true };
        var pointOn = DashboardPanel.GimmickRows(onTracker)[2];
        bool point = rows[2].Enabled && rows[2].Value == "Headset" && rowsOn[2].Kind == RowKind.Choice && rowsOn[2].Enabled && rowsOn[2].Value == "Headset" && pointOn.Enabled && pointOn.Value == PivotValueOf(offTracker) &&
            HasTarget(shown, DashboardAction.SnapRollPivot) && HasTarget(on, DashboardAction.SnapRollPivot) && HasTarget(onTracker, DashboardAction.SnapRollPivot) && ClickCentreGives(on, DashboardAction.SnapRollPivot) &&
            DashboardPanel.GimmickHintText(offTracker).Contains("not connected") && DashboardPanel.GimmickHintText(onTracker).Contains("not connected") && !DashboardPanel.GimmickHintText(on).Contains("play space center") && !DashboardPanel.GimmickHintText(onTracker).Contains("play space center") &&
            HasTarget(on, DashboardAction.SnapRollRotation) && HasTarget(on, DashboardAction.SnapRollTimeUp) && HasTarget(on, DashboardAction.SnapRollDelayUp) && !HasTarget(on with { SnapRollInstant = true }, DashboardAction.SnapRollTimeUp);
        Check(order && switchRow && hits && point, "The Snap Roll page has seven rows in order (Direction, Direction from, Rotation point, Offset down, Rotation, Roll time, Delay); Direction from is a choice Center | Headset that hits (Headset is the default, Center is the saved Absolute); with Center the Rotation point row stays enabled with its normal value and hint");

        DashboardPanel.TextOverflows.Clear();
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            foreach (var direction in Enum.GetValues<SnapRollDirection>())
                foreach (var state in new[] { on with { SnapRollDirection = direction }, on with { SnapRollDirection = direction, SnapRollInstant = true, SnapRollDelayMs = 600000 }, onTracker with { SnapRollDirection = direction, SnapRollMs = 600000 }, offTracker with { SnapRollDirection = direction } })
                    DashboardPanel.DrawSnapRollPage(graphics, state);
        Check(DashboardPanel.TextOverflows.Count == 0, "Every text of the Snap Roll page fits with Absolute on (all directions, Instant, the largest values, an unplugged tracker chosen): " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(6)));
        DashboardPanel.TextOverflows.Clear();
        using (var panel = new DashboardPanel())
        {
            panel.Render(on);
            panel.Render(on with { SnapRollInstant = true, SnapRollDirection = SnapRollDirection.Sideways, SnapRollDelayMs = 1500 });
        }
        Check(DashboardPanel.TextOverflows.Count == 0 && Gimmicks.Pages[page].Description.Length > 0, "The whole page with Absolute on fits (description, rows, hints, sidebar hint): " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(6)));
        Check(InfoPages.Topics.Any(topic => topic.Paragraphs.Any(text => text.Contains("Direction from (Headset: rolls follow where you look; Center: rolls follow the play space's front, back, left and right; where you turn is still the Rotation point)") && text.Contains("Offset down (cm)") && text.Contains("Floor"))) &&
            !InfoPages.Topics.Any(topic => topic.Paragraphs.Any(text => text.Contains("Snap Roll") && text.Contains("around its center"))), "The Info page names Direction from as direction only and the offset in the Snap Roll topic, and nothing says it turns around the play space center");
    }

    /// <summary>The value text of the Rotation point row for a state (what the row shows for its pivot).</summary>
    private static string PivotValueOf(PanelState state) => DashboardPanel.GimmickRows(state)[2].Value;
}
