// Program self-tests: only SteamVR's seated origin reset under a held preview (a game's "recenter view": PlaySpace.SyncStart keeps the start's place), and the Smooth Reset flight back to that start.

using System.Numerics;

internal static partial class Program
{
    private static bool RecenterSeatIs(CalibrationSnapshot? calibration, Matrix34 seated) => calibration?.SeatedOrigin is { } pose && pose.Matches(seated);

    /// <summary>Where the seated origin is as seen from the standing origin: its place and two of its axes.</summary>
    private static (Vector3, Vector3, Vector3) RecenterSeatInOrigin(CalibrationSnapshot calibration)
    {
        Matrix34 origin = calibration.Origin, seated = calibration.SeatedOrigin!.Value;
        return (origin.Unrotate(seated.Position - origin.Position), origin.Unrotate(seated.Rotate(Vector3.UnitX)), origin.Unrotate(seated.Rotate(Vector3.UnitZ)));
    }

    private static void RecenterSeatedChecks()
    {
        // SteamVR's seated origin is the raw headset pose at the time it was set.
        var s0 = RecenterAt(0.1f, 1.2f, 0.2f, 0).Origin;
        var s1 = RecenterAt(-1.249f, 1.112f, 0.538f, 20).Origin;
        var s2 = RecenterAt(-0.6f, 1.15f, 0.1f, -35).Origin;
        var start = RecenterCalibration(-1.013f, 0.436f, 0, 1.5f) with { SeatedOrigin = s0 };
        var drag = new Vector3(1, -0.092f, 0.5f); // sideways, and 9.2 cm up

        foreach (bool dropsPreview in new[] { false, true })
        {
            string label = $"(read drops preview {dropsPreview})";

            // S1: the read returns what is visible (the real machine).
            var sv = new RecenterStandIn(start, true, dropsPreview);
            var space = sv.Space;
            space.Drag(space.CurrentCalibration(), drag);
            sv.Ticks(1000);
            var shown = sv.Visible;
            var offset = space.Offset;
            int reads = sv.Reads;
            sv.Preview = sv.Preview! with { SeatedOrigin = s1 };
            sv.EventQueued = true;
            sv.Ticks(1000);
            var taken = space.StartingCalibration!;
            Check(sv.Reads == reads + 1 && taken.Origin == start.Origin && taken.Corners.SequenceEqual(start.Corners) && RecenterSeatIs(taken, s1),
                $"Recenter seated S1: only the seated origin was reset under a sideways drag: the start keeps its place, height and walls and takes the new seated origin, one read {label}");
            Check(sv.Visible.Origin == shown.Origin && sv.Visible.Corners.SequenceEqual(shown.Corners) && RecenterSeatIs(sv.Visible, s1) && space.Offset == offset,
                $"Recenter seated S1: nothing moves on screen, the walls and the offset stay, the new seated origin is shown {label}");
            space.Reset();
            Check(sv.Visible.Origin == start.Origin && RecenterSeatIs(sv.Visible, s1),
                $"Recenter seated S1: Reset goes to the start's real place, the seated origin stays the new one {label}");

            // S3: a read that returns SteamVR's own place is the normal path.
            sv = new RecenterStandIn(start, false, dropsPreview);
            sv.Space.Drag(sv.Space.CurrentCalibration(), drag);
            sv.Ticks(1000);
            sv.Committed = start with { SeatedOrigin = s1 };
            sv.EventQueued = true;
            sv.Ticks(1000);
            Check(sv.Space.StartingCalibration!.Origin == start.Origin && RecenterSeatIs(sv.Space.StartingCalibration, s1),
                $"Recenter seated S3 (guard): a read with SteamVR's own place and a new seated origin keeps the start's place and takes the seated origin {label}");

            // S5: a full recenter after a seated-only one.
            sv = new RecenterStandIn(start, true, dropsPreview);
            sv.Space.Drag(sv.Space.CurrentCalibration(), drag);
            sv.Ticks(1000);
            sv.Preview = sv.Preview! with { SeatedOrigin = s1 };
            sv.EventQueued = true;
            sv.Ticks(1000);
            sv.Recenter(RecenterAt(-1.249f, 0.092f, 0.538f, 20, -0.092f) with { SeatedOrigin = s2 });
            sv.Ticks(1000);
            taken = sv.Space.StartingCalibration!;
            Check(RecenterAtPlace(taken, -1.249f, 0, 0.538f) && RecenterNear(RecenterWallsY(taken), 0) && RecenterSeatIs(taken, s2) && RecenterNear(sv.Visible.Origin.TY, 0.092f),
                $"Recenter seated S5 (guard): after a seated-only reset, a full recenter that keeps the dragged height still takes the new X and Z, the real floor and walls on it {label}");
        }

        // S2 and S4: right after the app's own move, and a second seated-only reset.
        var rig = new RecenterRig(start);
        rig.Space.Drag(rig.Space.CurrentCalibration(), drag);
        var dragged = rig.Space.ShownPreview!;
        rig.Clock += 100;
        rig.Source = dragged with { SeatedOrigin = s1 };
        int changing = 0;
        bool changed = rig.Space.SyncStart(force: true, changing: () => changing++);
        var own = rig.Space.StartingCalibration!;
        Check(changed && own.Origin == start.Origin && own.Corners.SequenceEqual(start.Corners) && RecenterSeatIs(own, s1) && ReferenceEquals(rig.Space.ShownPreview, dragged) && changing == 0,
            "Recenter seated S2: a seated-only read right after the app's own move gives the start the new seated origin and keeps its place, the drag stays shown, 'changing' does not run");
        Check(RecenterSeatIs(rig.Shown[^1], dragged.SeatedOrigin!.Value) && !RecenterSeatIs(rig.Shown[^1], s1),
            "Recenter seated S2 (guard): the shown seated origin is still the old one until Reset");
        rig.Clock += 600;
        rig.Space.Reset();
        Check(rig.Shown[^1].Origin == start.Origin && RecenterSeatIs(rig.Shown[^1], s1), "Recenter seated S2: Reset then shows the start's place with the new seated origin");

        rig = new RecenterRig(start);
        rig.Space.Drag(rig.Space.CurrentCalibration(), drag);
        rig.Clock += 600;
        rig.Source = rig.Space.ShownPreview! with { SeatedOrigin = s1 };
        rig.Space.SyncStart(force: true);
        rig.Clock += 600;
        rig.Source = rig.Space.ShownPreview! with { SeatedOrigin = s2 };
        changed = rig.Space.SyncStart(force: true);
        Check(changed && rig.Space.StartingCalibration!.Origin == start.Origin && rig.Space.StartingCalibration.Corners.SequenceEqual(start.Corners) && RecenterSeatIs(rig.Space.StartingCalibration, s2),
            "Recenter seated S4: a second seated-only reset: the start's seated origin follows, its place is still the first start's");

        // S6: the trace.
        rig = new RecenterRig(start);
        var lines = new List<string>();
        rig.Space.Drag(rig.Space.CurrentCalibration(), drag);
        rig.Clock += 600;
        rig.Source = rig.Space.ShownPreview! with { SeatedOrigin = s1 };
        rig.Space.Trace = message => lines.Add(message());
        rig.Space.SyncStart(force: true);
        Check(lines.Count == 1 && lines[0].EndsWith(", only the seated origin changed: the start keeps its place") && !lines[0].Contains("start height corrected"),
            $"Recenter seated S6: the trace says only the seated origin changed and has no height note ({string.Join(" | ", lines)})");

        // S8: a read with no seated origin.
        rig = new RecenterRig(start);
        rig.Space.Drag(rig.Space.CurrentCalibration(), drag);
        var before = rig.Space.StartingCalibration;
        rig.Clock += 600;
        rig.Source = rig.Space.ShownPreview! with { SeatedOrigin = null };
        int readsBefore = rig.Reads;
        Check(!rig.Space.SyncStart(force: true) && rig.Reads == readsBefore + 1 &&ReferenceEquals(rig.Space.StartingCalibration, before),
            "Recenter seated S8 (guard): a read of the shown place with no seated origin is made and takes nothing");

        // S9: nothing moved (after a Reset): new walls are taken as before.
        rig = new RecenterRig(start);
        rig.Space.Drag(rig.Space.CurrentCalibration(), drag);
        rig.Space.Reset();
        rig.Clock += 600;
        rig.Source = RecenterCalibration(-1.013f, 0.436f, 0, 1.2f) with { SeatedOrigin = s1 };
        rig.Space.SyncStart(force: true);
        Check(rig.Space.StartingCalibration!.Corners.SequenceEqual(rig.Source.Corners) && RecenterSeatIs(rig.Space.StartingCalibration, s1),
            "Recenter seated S9 (guard): with nothing moved, a read with new walls and a new seated origin gives the start both");

        // S10: the same under a flip: the read's walls are the flipped ones.
        var flipTurn = new SpaceFlip(new Vector3(0, 0, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI));
        rig = new RecenterRig(start);
        rig.Space.SetFlip(flipTurn);
        rig.Space.Drag(rig.Space.CurrentCalibration(), drag);
        rig.Space.Reset();
        rig.Clock += 600;
        rig.Source = start.Flipped(flipTurn) with { SeatedOrigin = s1 };
        rig.Space.SyncStart(force: true);
        Check(!rig.Source.Corners.SequenceEqual(start.Corners) && rig.Space.StartingCalibration!.Corners.SequenceEqual(start.Corners) && RecenterSeatIs(rig.Space.StartingCalibration, s1) &&
            RecenterSame(rig.Shown[^1], start.Flipped(flipTurn)) && RecenterSeatIs(rig.Shown[^1], s1),
            "Recenter seated S10: under a flip a seated-only read keeps the start's unflipped walls, the screen keeps the flipped ones");

        // S7: the window's event glue and live Reset.
        rig = new RecenterRig(start);
        using (var window = new MainWindow(connectOnShow: false))
        {
            window.UseSpaceForTest(rig.Space);
            rig.Space.Drag(rig.Space.CurrentCalibration(), drag);
            rig.Clock += 600;
            rig.Source = rig.Space.ShownPreview! with { SeatedOrigin = s1 };
            window.ChaperoneEventForTest(true);
            window.ResetPlaySpaceForTest();
            Check(window.DisplayedPoseForTest().Offset == Vector3.Zero && rig.Shown[^1].Origin == start.Origin && RecenterSeatIs(rig.Shown[^1], s1),
                "Recenter seated S7: through the window a seated-only reset under a sideways drag, then Reset, lands on the real start with offset zero");
            rig.Clock += 600;
            window.ResetPlaySpaceForTest();
            Check(window.DisplayedPoseForTest().Offset == Vector3.Zero && rig.Shown[^1].Origin == start.Origin && rig.Space.StartingCalibration!.Origin == start.Origin,
                "Recenter seated S7: a second Reset with the same read lands on the real start again");
            window.UseSpaceForTest(null!);
        }

        RecenterSeatedFlightChecks(start with { SeatedOrigin = s1 }, s1);
    }

    /// <summary>Smooth Reset back to a start that has the new seated origin while the screen is still moved: the flight's first frame is what is on screen.</summary>
    private static void RecenterSeatedFlightChecks(CalibrationSnapshot start, Matrix34 seated)
    {
        static SmoothReturn? Fly(CalibrationSnapshot current, CalibrationSnapshot to) =>
            SmoothReturn.Plan(new SmoothReturnStart(Vector3.Zero, Quaternion.Identity, false, SrHead, SrForward, current, to), SrDefaults);

        // S11: moved, no turn.
        var moved = RecenterAt(-2.013f, 0.092f, -0.064f, 0) with { SeatedOrigin = seated };
        var plan = Fly(moved, start)!;
        Check(plan.CalibrationAt(0)!.Origin.Matches(moved.Origin) && new[] { 0, plan.Duration / 2, plan.Duration - .0001 }.All(t => RecenterSeatIs(plan.CalibrationAt(t), seated)) &&
            ReferenceEquals(plan.CalibrationAt(plan.Duration), start),
            "Recenter seated S11: a Smooth Reset with no turn keeps the seated origin still from the first frame to the start itself");

        // S12: with a turn, on the way and in place.
        foreach (bool inPlace in new[] { false, true })
        {
            var turned = (inPlace ? start : start.Shift(new Vector3(0.8f, 0, -0.3f))).TurnAroundHead(SrHead, 1.1f) with { SeatedOrigin = seated };
            plan = Fly(turned, start)!;
            Check(plan.CalibrationAt(0)!.Origin.Matches(turned.Origin) && (plan.Distance < .001f) == inPlace &&
                RecenterSeatIs(plan.CalibrationAt(0), seated) && RecenterSeatIs(plan.CalibrationAt(plan.Duration - .0001), seated),
                $"Recenter seated S12: a Smooth Reset with a turn shows the seated origin where it is at the first frame and ends on it (turn in place {inPlace})");
        }

        // S13: the carried motion without a plan.
        var carry = new CarryBrake(new Vector3(0.5f, 0, 0), Vector3.Zero, 0.5, 0);
        var carried = SmoothReturn.CarriedCalibration(start, moved, SrHead, carry, 0);
        Check(carried.Origin.Matches(moved.Origin) && RecenterSeatIs(carried, seated), "Recenter seated S13: the carried calibration's first frame shows the current seated origin");

        var along = start.Shift(new Vector3(1, -0.092f, 0.5f), allowHeight: true).TurnAroundHead(SrHead, 1.1f);
        plan = Fly(along, start)!;
        var expected = RecenterSeatInOrigin(start);
        var frames = new[] { 0, .25, .5, .75 }.Select(share => plan.CalibrationAt(share * plan.Duration)!)
            .Append(SmoothReturn.CarriedCalibration(start, along, SrHead, carry, 0)).Append(SmoothReturn.CarriedCalibration(start, along, SrHead, carry, .25));
        Check(frames.All(frame =>
            {
                var (place, x, z) = RecenterSeatInOrigin(frame);
                return Vector3.Distance(place, expected.Item1) < .001f && Vector3.Distance(x, expected.Item2) < .001f && Vector3.Distance(z, expected.Item3) < .001f;
            }),
            "Recenter seated S13 (guard): a seated origin that was moved along keeps its place to the standing origin during the flight");
    }
}
