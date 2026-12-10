// Program: self-test checks for Space Drag's Lock height: the height the user sees never changes over long drags (hand up, down and diagonal, Rotate on and off, tilted and yawed start, Idle Bobbing on), the release, the coast and the idle ticks; turns about a pivot keep the play space a true rotation.
using System.Numerics;

internal static partial class Program
{
    private static void TestHeightLock()
    {
        // (Rotate, yaw of the play space, tilt of the play space in degrees, hand moves up and down, Idle Bobbing on, rounds of 400 drag frames + release + 300 idle frames)
        var cases = new (bool Rotate, float Yaw, float Tilt, bool Vertical, bool Bobbing, int Rounds, string Name)[]
        {
            (false, 0, 0, true, false, 12, "plain"),
            (true, 0, 0, true, false, 12, "Rotate"),
            (false, 1.1f, 0, true, false, 12, "yawed start"),
            (true, 1.1f, 0, true, false, 12, "Rotate, yawed start"),
            (false, .6f, 1.5f, true, false, 12, "tilted start"),
            (true, .6f, 1.5f, true, false, 12, "Rotate, tilted start"),
            (true, -2.3f, -3f, false, false, 12, "Rotate, tilted, flat hand"),
            (true, 2.9f, 0, true, true, 12, "Rotate, Idle Bobbing on"),
            (true, .3f, 0, true, false, 60, "Rotate, eight minutes"),
        };
        foreach (var (rotate, yaw, tilt, vertical, bobbing, rounds, name) in cases)
        {
            var (worst, moved, at) = HeightLockRun(true, rotate, yaw, tilt, vertical, bobbing, rounds);
            Check(moved > .05f, $"Lock height ({name}): the drag really moves the play space (moved {moved:0.000} m)");
            Check(worst < 1e-4f, $"Lock height ({name}): the seen height stays within 0.1 mm over thousands of frames (worst change {worst * 1000:0.000} mm at {at})");
        }
        // Without the lock the same drag does change the height (so the checks above can fail).
        var (free, _, _) = HeightLockRun(false, false, 0, 0, true, false, 2);
        Check(free > .05f, $"Lock height: with the lock off the same drag changes the height (changed {free * 1000:0.0} mm)");

        // The turn about a pivot (what Rotate does every frame) keeps the play space a true rotation: no shrinking, no sinking, upright or tilted.
        foreach (var tilt in new[] { 0f, 2f })
        {
            var turn = Quaternion.CreateFromYawPitchRoll(.4f, tilt * MathF.PI / 180, 0);
            var origin = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, turn), Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn), new Vector3(.4f, .05f, -.3f));
            var calibration = new CalibrationSnapshot(origin, [new(-1, 0, -1), new(-1, 0, 1), new(1, 0, 1), new(1, 0, -1)]);
            var space = new PlaySpace(() => calibration, shown => calibration = shown, () => { });
            var pivot = new Vector3(.5f, 1.7f, .1f);
            float Seen() => calibration.Origin.Unrotate(pivot - calibration.Origin.Position).Y;
            float seenBefore = Seen();
            for (int i = 0; i < 50_000; i++) space.Drag(space.CurrentCalibration(), Vector3.Zero, .01f * MathF.Sin(i * .1f) + .003f, pivot);
            var end = calibration.Origin;
            float axisLength = end.Rotate(Vector3.UnitY).Length(), sideLength = end.Rotate(Vector3.UnitX).Length(), depthLength = end.Rotate(Vector3.UnitZ).Length();
            Check(MathF.Abs(axisLength - 1) < 1e-6f && MathF.Abs(sideLength - 1) < 1e-6f && MathF.Abs(depthLength - 1) < 1e-6f,
                $"Lock height: 50000 turns about a pivot keep the play space axes at length 1 (tilt {tilt}: {axisLength:0.0000000}, {sideLength:0.0000000}, {depthLength:0.0000000})");
            Check(MathF.Abs(Seen() - seenBefore) < 1e-4f, $"Lock height: 50000 turns about a pivot keep the pivot's height (tilt {tilt}: changed {(Seen() - seenBefore) * 1000:0.000} mm)");
        }
    }

    /// <summary>
    /// Drags a play space for thousands of frames (drags, releases, coasts, idle ticks) with a fixed head and a hand that moves about, and returns the largest change of the head's
    /// height in the play space the apps see, how far the play space moved, and where the largest change came.
    /// </summary>
    private static (float Worst, float Moved, string At) HeightLockRun(bool lockHeight, bool rotate, float yaw, float tiltDegrees, bool vertical, bool bobbing, int rounds)
    {
        var turn = Quaternion.CreateFromYawPitchRoll(yaw, tiltDegrees * MathF.PI / 180, tiltDegrees * .5f * MathF.PI / 180);
        var origin = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, turn), Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn), new Vector3(.4f, .05f, -.3f));
        var calibration = new CalibrationSnapshot(origin, [new(-1, 0, -1), new(-1, 0, 1), new(1, 0, 1), new(1, 0, -1)]);
        var playSpace = new PlaySpace(() => calibration, shown => calibration = shown, () => { });
        var head = new Vector3(.5f, 1.7f, .1f);
        float Height() => calibration.Origin.Unrotate(head - calibration.Origin.Position).Y;

        using var window = new MainWindow(connectOnShow: false);
        window.SelectMode(TeleportMode.SpaceDrag);
        if (window.SettingsNow.SpaceDragLockHeight != lockHeight) window.Act(DashboardAction.DragHeightLock);
        if (window.SettingsNow.SpaceDragRotate != rotate) window.Act(DashboardAction.DragRotate);
        if (window.BobbingNow != bobbing) window.Act(DashboardAction.IdleHoverBobbing);
        window.UseSpaceForTest(playSpace);

        Vector3 hand = new(.2f, 1.1f, -.4f);
        float heading = 0;
        static TrackedPose Pose(Vector3 position, float heading)
        {
            float sin = MathF.Sin(heading), cos = MathF.Cos(heading);
            return new() { Matrix = new Matrix34(cos, 0, sin, position.X, 0, 1, 0, position.Y, -sin, 0, cos, position.Z), TrackingResult = 200, Valid = 1, Connected = 1 };
        }
        window.DragPosesForTest = (_, pivot) => pivot ? Pose(head, 0) : Pose(hand, heading);

        float start = Height(), worst = 0;
        string worstAt = "";
        var startPosition = calibration.Origin.Position;
        long now = 1_000_000;
        try
        {
            int frame = 0;
            void Frame(ulong held, bool release)
            {
                now += 11;
                AppClock.TestNow = now;
                window.DragStepForTest(held, release);
                float change = MathF.Abs(Height() - start);
                if (change > worst) { worst = change; worstAt = $"frame {frame}, {(held != 0 ? "drag" : release ? "release" : "idle")}"; }
                frame++;
            }
            AppClock.TestNow = now;
            for (int round = 0; round < rounds; round++)
            {
                for (int i = 0; i < 400; i++)
                {
                    float t = (round * 400 + i) * .011f;
                    hand = new(.2f + .35f * MathF.Sin(t * 1.7f + round), 1.1f + (vertical ? .3f * MathF.Sin(t * 2.3f) : 0), -.4f + .35f * MathF.Cos(t * 1.3f));
                    heading = .5f * MathF.Sin(t * .9f) + .02f * MathF.Sin(t * 31f);
                    Frame(1, false);
                }
                Frame(0, true);
                for (int i = 0; i < 300; i++) Frame(0, false);
            }
        }
        finally { AppClock.TestNow = null; }
        return (worst, Vector3.Distance(startPosition, calibration.Origin.Position), worstAt);
    }
}
