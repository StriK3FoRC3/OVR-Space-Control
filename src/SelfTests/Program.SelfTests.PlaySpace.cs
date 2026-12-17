// Program: self-test play-space jumps and reset, circle/sweep/custom floor patterns, turns and settings round trips.
using System.Numerics;
using System.Runtime.InteropServices;

internal static partial class Program
{
    private static void TestPlaySpace(SelfTestContext ctx)
    {
        var head = ctx.Head;
        var snapshot = ctx.Snapshot;
        var shifted = ctx.Shifted;
        var oldCorner = ctx.OldCorner;
        var panel = ctx.Panel;
        Check((shifted with { SeatedOrigin = snapshot.Origin }).Shift(new Vector3(3, 0, -2)).SeatedOrigin == shifted.Origin,
            "Seated and standing receive the same raw translation");
        var start = snapshot with { SeatedOrigin = head };
        var submitted = new List<CalibrationSnapshot>();
        int reads = 0, hides = 0;
        var playSpace = new PlaySpace(() => { reads++; return start; }, submitted.Add, () => hides++);
        playSpace.Jump(new Vector3(3, 0, -2));
        playSpace.Jump(new Vector3(-1, 0, 5));
        playSpace.Jump(new Vector3(2, 0, 1));
        Check(submitted[^1].Matches(start.Shift(new Vector3(4, 0, 4))), "Multiple jumps accumulate from one starting origin");
        playSpace.Reset();
        Check(ReferenceEquals(submitted[^1], start) && hides == 0, "Reset reapplies the exact standing, seated and boundary snapshot");
        playSpace.Jump(new Vector3(0, 0, -2));
        Check(reads == 2 && submitted[^1].Matches(start.Shift(new Vector3(0, 0, -2))), "Jump after reset starts with zero accumulated offset");
        playSpace.EndPreview();
        Check(hides == 1, "Closing releases the temporary preview");
        var circle = new FloorPattern(start, Vector3.Zero, Vector3.UnitX,
            new CircleSettings(5, 4, false, TimeSpan.FromSeconds(1)));
        Vector3 first = circle.TakePoint(1000);
        Check(first == new Vector3(5, 0, 0) && !circle.Due(1999) && circle.Due(2000), "Radius and jump interval");
        Check(Vector3.Distance(circle.TakePoint(2000), new Vector3(0, 0, 5)) < .001f, "Sequential circle points");
        var randomCircle = new FloorPattern(start, Vector3.Zero, Vector3.UnitX, circle.Settings with { RandomOrder = true });
        var lap = Enumerable.Range(0, 4).Select(i => randomCircle.TakePoint(i * 1000)).ToArray();
        Check(lap.Distinct().Count() == 4 && lap[^1] != randomCircle.TakePoint(4000), "Random order has no consecutive repeats");
        Vector3 rawHead = start.Origin.Position + start.Origin.Rotate(head.Position);
        Vector3 rawForward = start.Origin.Rotate(head.Forward);
        Matrix34 rawPose = Matrix34.FromBasis(start.Origin.Rotate(Vector3.UnitX), start.Origin.Rotate(Vector3.UnitY),
            start.Origin.Rotate(Vector3.UnitZ), rawHead);
        var turned = start.MoveHead(rawPose, first, Vector3.Zero);
        Check(Vector3.Distance(turned.Origin.Unrotate(rawHead - turned.Origin.Position), first with { Y = head.TY }) < .001f,
            "Circle jump preserves height and reaches its point");
        Check(Vector3.Distance(turned.Origin.Unrotate(rawForward), -Vector3.UnitX) < .001f,
            "Circle jump faces the center");
        Check(Vector3.Distance(turned.Origin.Position + turned.Origin.Rotate(turned.Corners[0]), oldCorner) < .001f,
            "Turning keeps the physical boundaries fixed");
        playSpace.JumpInPattern(start, rawPose, first, Vector3.Zero);
        playSpace.Reset();
        Check(ReferenceEquals(submitted[^1], start), "Reset removes circle translation and rotation");
        playSpace.Drag(start, -Vector3.UnitY);
        Check(submitted[^1].Origin.Position == start.Origin.Position + Vector3.UnitY,
            "Space Drag moves opposite the physical pull, including vertically");
        Check(submitted[^1].Origin.Position + submitted[^1].Origin.Rotate(submitted[^1].Corners[0]) == oldCorner,
            "Space Drag keeps the physical boundary fixed");
        Check(playSpace.Offset == -Vector3.UnitY, "Live coordinates reflect the applied play-space offset");
        var accelerated = new DragControls(2) { AccelerationStrength = 1m };
        Check(accelerated.Scale(Vector3.UnitX, .5f).Length() > accelerated.Scale(Vector3.UnitX, 1f).Length() &&
            new DragControls(2).Scale(Vector3.UnitX, .5f) == 2 * Vector3.UnitX,
            "Drag multiplier and speed acceleration");
        Check(accelerated.Scale(Vector3.UnitX, .5f) == 5 * Vector3.UnitX &&
            (accelerated with { AccelerationStrength = 2 }).Scale(Vector3.UnitX, .5f) == 8 * Vector3.UnitX &&
            (accelerated with { AccelerationStrength = 0 }).Scale(Vector3.UnitX, .5f) == 2 * Vector3.UnitX,
            "Strength scales only the acceleration boost and 1x retains the original movement");
        var dragPanel = panel with { Mode = TeleportMode.SpaceDrag, Drag = accelerated };
        var strengthDown = TargetOf(dragPanel, DashboardAction.StrengthDown);
        var strengthUp = TargetOf(dragPanel, DashboardAction.StrengthUp);
        Check(ClickCentreGives(dragPanel, DashboardAction.StrengthDown) && ClickCentreGives(dragPanel, DashboardAction.StrengthUp) &&
            strengthDown.Right <= strengthUp.Left && strengthDown.Top == strengthUp.Top &&
            ClickCentreGives(dragPanel with { Drag = DragControls.Default }, DashboardAction.StrengthUp),
            "Acceleration strength is adjustable from 0x");
        var turnInPlace = start.TurnAroundHead(rawHead, -MathF.PI / 2);
        Check(Vector3.Distance(turnInPlace.Origin.Unrotate(rawHead - turnInPlace.Origin.Position), head.Position) < .001f &&
            Vector3.Distance(turnInPlace.Origin.Unrotate(rawForward), Vector3.UnitX) < .001f,
            "Right Space Turn pivots about the headset without shifting it");
        var turnOptions = TurnControls.Default;
        Check(Math.Abs(turnOptions.Angle(1, 1) + MathF.PI) < .0001f, "1× turn matches the former 2× speed");
        Check(Math.Abs((turnOptions with { Multiplier = 2 }).Angle(1, .05f) - turnOptions.Angle(1, .05f) * 2) < .0001f &&
            (turnOptions with { Enabled = false }).Angle(1, .05f) == 0 && turnOptions.Angle(.1f, .05f) == 0,
            "Space Turn toggle, speed multiplier and dead zone");
        var transitionPanel = panel with { Mode = TeleportMode.Teleport, Turn = turnOptions };
        var turnOff = transitionPanel with { Turn = turnOptions with { Enabled = false } };
        Check(ClickCentreGives(transitionPanel, DashboardAction.ToggleTurn) &&
            ClickCentreGives(transitionPanel, DashboardAction.TurnUp) && ClickCentreGives(transitionPanel, DashboardAction.TurnDown) &&
            ClickCentreGives(turnOff, DashboardAction.ToggleTurn) && !HasTarget(turnOff, DashboardAction.TurnUp) && !HasTarget(turnOff, DashboardAction.TurnDown),
            "Normal mode exposes Space Turn controls");
        var fast = new FloorPattern(start, Vector3.Zero, Vector3.UnitX,
            circle.Settings with { Interval = TimeSpan.FromMilliseconds(10) });
        fast.TakePoint(0);
        Check(!fast.Due(9) && fast.Due(10), "10 ms minimum interval");
        fast.TakePoint(13);
        Check(!fast.Due(19) && fast.Due(20), "Late timer ticks do not accumulate delay");
        var guidePose = CircleGuide.Pose(Vector3.Zero, FloorPattern.StartAngle(Vector3.Zero, Vector3.UnitX));
        Check(Vector3.Distance(guidePose.Rotate(Vector3.UnitX) * 5, first) < .001f, "Circle guide aligns with first landing point");
        Check(SweepControls.Default.EffectiveRowDistance == 1.5m &&
            SweepControls.SnapRowDistance(1.67m) == 1.75m && SweepControls.SnapRowDistance(.05m) == .25m,
            "Sweep row gap defaults to 1.5 m and snaps older gaps to quarter-meter steps");
        var sweepFixture = new SweepControls(10, 3, 500, PointsPerRow: 8);
        var sweepRun = new FloorPattern(start, Vector3.Zero, Vector3.UnitZ, sweepFixture);
        var sweepPoints = Enumerable.Range(0, 24).Select(i => sweepRun.TakePoint(i * 500)).ToArray();
        Check(sweepPoints[0].X < sweepPoints[7].X && sweepPoints[7].X == sweepPoints[8].X &&
            sweepPoints[8].Z < sweepPoints[7].Z && sweepPoints[8].X > sweepPoints[15].X &&
            sweepPoints[15].X == sweepPoints[16].X && sweepRun.TakePoint(12000) == sweepPoints[0],
            "Sweep alternates rows, crosses at the ends and repeats");
        var smoothSweep = new FloorPattern(start, Vector3.Zero, Vector3.UnitZ,
            sweepFixture with { SmoothTransition = true });
        Check(smoothSweep.SampleTransition(0, rawPose) == sweepPoints[0] &&
            Vector3.Distance(smoothSweep.SampleTransition(250, rawPose),
                Vector3.Lerp(sweepPoints[0], sweepPoints[1], .5f)) < .001f &&
            smoothSweep.SampleTransition(500, rawPose) == sweepPoints[1], "Smooth sweep follows the interval");
        var smoothCircle = new FloorPattern(start, Vector3.Zero, Vector3.UnitX,
            circle.Settings with { SmoothTransition = true });
        smoothCircle.SampleTransition(0, rawPose);
        Check(Vector3.Distance(smoothCircle.SampleTransition(500, rawPose),
            new Vector3(5 / MathF.Sqrt(2), 0, 5 / MathF.Sqrt(2))) < .001f,
            "Smooth circle follows the circumference");
        Check(ClickCentreGives(panel with { Mode = TeleportMode.Circle }, DashboardAction.PatternTransition) &&
            ClickCentreGives(panel with { Mode = TeleportMode.Sweep }, DashboardAction.PatternTransition) &&
            ClickCentreGives(panel with { Mode = TeleportMode.Teleport }, DashboardAction.PatternTransition), "All teleport modes expose the movement toggle");
        var travelTimePanel = panel with { Mode = TeleportMode.Teleport, Turn = TurnControls.Default };
        var travelSmooth = travelTimePanel with { Turn = travelTimePanel.Turn with { SmoothTransition = true } };
        Check(!HasTarget(travelTimePanel, DashboardAction.IntervalDown) && !HasTarget(travelTimePanel, DashboardAction.IntervalUp) &&
            ClickCentreGives(travelSmooth, DashboardAction.IntervalDown) && ClickCentreGives(travelSmooth, DashboardAction.IntervalUp) &&
            TargetOf(travelSmooth, DashboardAction.IntervalDown).Right <= TargetOf(travelSmooth, DashboardAction.IntervalUp).Left,
            "Teleport travel time controls appear only in smooth mode");
        var verticalSweep = new FloorPattern(start, Vector3.Zero, Vector3.UnitZ, sweepFixture with { Vertical = true, RowDistance = 2.5m });
        var verticalPoints = Enumerable.Range(0, 9).Select(i => verticalSweep.TakePoint(i * 500)).ToArray();
        Check(MathF.Abs(verticalPoints[0].Y) < .001f && verticalPoints[0].Y == verticalPoints[7].Y &&
            MathF.Abs(verticalPoints[8].Y - verticalPoints[7].Y - 2.5f) < .001f && verticalPoints[7].X == verticalPoints[8].X &&
            MathF.Abs(verticalPoints[0].Z - verticalPoints[8].Z) < .001f &&
            ClickCentreGives(panel with { Mode = TeleportMode.Sweep }, DashboardAction.SweepDirection),
            "Vertical sweep starts at floor level and changes height between rows");
        playSpace.JumpInPattern(start, rawPose, verticalPoints[8], null, verticalSweep.MovesVertically);
        var elevated = submitted[^1].Origin.Unrotate(rawHead - submitted[^1].Origin.Position);
        Check(MathF.Abs(elevated.Y - head.TY - verticalPoints[8].Y) < .001f,
            "Vertical sweep adds the row height to the user's tracked height");
        var combinedSweep = new FloorPattern(start, Vector3.Zero, Vector3.UnitZ,
            SweepControls.Default with { Rows = 2, PointsPerRow = 2, Stacked = true, RowDistance = 2m });
        var stacked = Enumerable.Range(0, 8).Select(i => combinedSweep.TakePoint(i * 500)).ToArray();
        Check(stacked.Take(4).Select(p => p.Z).Distinct().Count() == 2 &&
            Vector3.Distance(stacked[4] - stacked[3], Vector3.UnitY * 2) < .001f &&
            Vector3.Distance(stacked[7] - stacked[0], Vector3.UnitY * 2) < .001f,
            "Stacked sweep covers two floor rows per height and climbs at the end of each layer");
        var oneRow = new FloorPattern(start, Vector3.Zero, Vector3.UnitZ,
            SweepControls.Default with { Rows = 1, PointsPerRow = 2, Stacked = true });
        var firstInRow = oneRow.TakePoint(0);
        Check(oneRow.TakePoint(500) != firstInRow && oneRow.TakePoint(1000) == firstInRow,
            "One-row stacked sweep plays and repeats a single row");
        var randomSweep = new FloorPattern(start, Vector3.Zero, Vector3.UnitZ,
            sweepFixture with { Rows = 2, PointsPerRow = 3, Random = true });
        var shuffled = Enumerable.Range(0, 6).Select(i => randomSweep.TakePoint(i * 500)).ToArray();
        Check(shuffled.Distinct().Count() == 6 && !randomSweep.Due(2999) && randomSweep.Due(3000) &&
            shuffled[^1] != randomSweep.TakePoint(3000), "Sweep random order visits each point per pass at 500 ms");
        Vector3 placed = new(6, 0, -4);
        playSpace.Drag(start, new Vector3(3, -1, 2));
        playSpace.JumpToRecordedPoint(placed, rawHead);
        var destination = submitted[^1].Origin.Unrotate(rawHead - submitted[^1].Origin.Position);
        Check(Vector3.Distance(destination, placed with { Y = head.TY - 1 }) < .001f,
            "A custom jump reaches the recorded point and preserves height");
        var firstVisit = submitted[^1];
        playSpace.JumpToRecordedPoint(placed + Vector3.UnitX, rawHead);
        playSpace.JumpToRecordedPoint(placed, rawHead);
        Check(submitted[^1].Matches(firstVisit), "Looping through custom points does not accumulate an offset");
        var recordedPosition = new Vector3(4, 2.25f, -3);
        playSpace.JumpToRecordedPose(recordedPosition, MathF.PI / 2, rawPose);
        var recordedOrigin = submitted[^1].Origin;
        Check(Vector3.Distance(recordedOrigin.Unrotate(rawHead - recordedOrigin.Position), recordedPosition) < .001f &&
            Vector3.Distance(recordedOrigin.Unrotate(rawPose.Forward), -Vector3.UnitX) < .001f,
            "Named custom patterns restore recorded height and facing");
        playSpace.JumpToRecordedPoint(placed, rawHead, allowHeight: true);
        var positionOnly = submitted[^1].Origin;
        Check(Vector3.Distance(positionOnly.Unrotate(rawHead - positionOnly.Position), placed) < .001f &&
            Vector3.Distance(positionOnly.Forward, recordedOrigin.Forward) < .001f,
            "Rotation off restores recorded height and preserves facing");
        playSpace.JumpToRecordedPose(recordedPosition, MathF.PI / 2, rawPose, allowHeight: false);
        var flatOrigin = submitted[^1].Origin;
        Check(Vector3.Distance(flatOrigin.Unrotate(rawHead - flatOrigin.Position), recordedPosition with { Y = placed.Y }) < .001f &&
            Vector3.Distance(flatOrigin.Unrotate(rawPose.Forward), -Vector3.UnitX) < .001f,
            "Height off preserves headset height and restores recorded facing");
        var draft = new SavedPattern([placed, placed + Vector3.UnitX], 70);
        var aimedStart = new Vector3(12, 0, -7);
        var aimedPlayback = new CustomPlayback(draft with { RandomOrder = true }, aimedStart);
        var (firstAimedPoint, firstAimedIndex) = aimedPlayback.TakePoint(0);
        Check(firstAimedPoint == new Vector3(aimedStart.X, draft.Points[0].Y, aimedStart.Z) && firstAimedIndex == 1,
            "Custom playback starts at the pointer and preserves the recorded height");
        var playback = new CustomPlayback(draft);
        Check(playback.TakePoint(0).Point == placed && !playback.Due(69) && playback.Due(70) &&
            playback.TakePoint(70).Index == 2 && playback.TakePoint(140).Index == 1,
            "Custom playback follows the recorded order and loops at the saved interval");
        string savedPath = Path.Combine(Path.GetTempPath(), $"space-teleporter-test-{Guid.NewGuid():N}.json");
        SettingsChecks(savedPath, panel, draft, placed, recordedPosition);
        UiChecks(savedPath);
    }
}
