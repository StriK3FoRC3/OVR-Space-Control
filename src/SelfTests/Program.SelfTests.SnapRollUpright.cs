// Self-tests: Upright after Snap Rolls (the heading rule above a 150 degree tilt), and a roll that takes over a running Upright turn.
using System.Numerics;

internal static partial class Program
{
    private static Vector3 SnapFlatForward(Quaternion seenHead)
    {
        var forward = Vector3.Transform(-Vector3.UnitZ, seenHead);
        return Vector3.Normalize(new Vector3(forward.X, 0, forward.Z));
    }

    private static double SnapAngleBetween(Vector3 a, Vector3 b) => Math.Acos(Math.Clamp(Vector3.Dot(a, b), -1, 1)) * 180 / Math.PI;

    private static void SnapRollUprightChecks()
    {
        // Pure: up to 150 degrees the rule is the twist (UprightPart), so the old Upright behaviour is unchanged; above it the heading comes from the user's own axes.
        var up = Vector3.UnitY;
        var random = new Random(3);
        bool unchanged = true;
        for (int i = 0; i < 200; i++)
        {
            var axis = Vector3.Normalize(new Vector3(random.NextSingle() - .5f, random.NextSingle() - .5f, random.NextSingle() - .5f) + new Vector3(0, .01f, 0));
            var rotation = Quaternion.CreateFromAxisAngle(axis, random.NextSingle() * 2.6f) * Quaternion.CreateFromAxisAngle(up, (random.NextSingle() - .5f) * 6);
            var head = Quaternion.CreateFromYawPitchRoll(random.NextSingle() * 6, (random.NextSingle() - .5f) * 2, 0);
            if (MainWindow.TiltAngle(up, rotation) <= MainWindow.LevelHeadingTiltRad) unchanged &= MainWindow.UprightTarget(up, rotation, rotation * head).Equals(MainWindow.UprightPart(up, rotation));
        }
        Check(unchanged && Math.Abs(MainWindow.LevelHeadingTiltRad - 150 * Math.PI / 180) < 1e-6, "Up to 150 degrees of tilt the Upright target is the old twist rule, exactly");

        // Two Roll forward 90 with the head yawed a few degrees between them: Upright ends level and facing where the user faced before the first roll (within 12 degrees), also with 0 degrees between.
        foreach (float between in new[] { 10f, -10f, 0f, 25f })
        {
            using var rig = SnapRig(instant: true);
            var headBefore = SnapSeenOrientation(rig);
            Vector3 position = rig.SeenHead, facingBefore = SnapFlatForward(headBefore);
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            rig.RawOrientation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, between * MathF.PI / 180f) * rig.RawOrientation); // the user turns on the spot
            rig.Tick();
            rig.Tick();
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            float tilt = MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation) * 180 / MathF.PI;
            rig.Window.Act(DashboardAction.WristUpright);
            for (int tick = 0; tick < 80; tick++) rig.Tick();
            double facing = SnapAngleBetween(SnapFlatForward(SnapSeenOrientation(rig)), facingBefore);
            Check(tilt > 150 && MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation) < .01f && facing < 12 && Vector3.Distance(rig.SeenHead, position) < 2e-3f && !rig.Window.DriverLevellingNow,
                $"Two Roll forward 90 with the head turned {between} degrees between: tilt {tilt:0} degrees, Upright ends level ({MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation) * 180 / MathF.PI:0.00} degrees left), facing {facing:0.0} degrees off the heading before the rolls, the head moved {Vector3.Distance(rig.SeenHead, position) * 1000:0.0} mm, levelling {rig.Window.DriverLevellingNow}");
        }

        // A sideways half turn (a 180 degree roll about the facing direction): the forward heading is kept.
        foreach (float degrees in new[] { 180f, 165f })
        {
            using var rig = SnapRig();
            var facingAxis = SnapFlatForward(SnapSeenOrientation(rig));
            var sideways = Quaternion.CreateFromAxisAngle(facingAxis, degrees * MathF.PI / 180f);
            Vector3 head = rig.SeenHead, facingBefore = SnapFlatForward(SnapSeenOrientation(rig));
            // The offset turns about the raw head so the seen head stays.
            rig.SetOffset(sideways, head - Vector3.Transform(rig.RawHead, sideways));
            rig.Tick();
            rig.Tick();
            rig.Window.Act(DashboardAction.WristUpright);
            for (int tick = 0; tick < 80; tick++) rig.Tick();
            double facing = SnapAngleBetween(SnapFlatForward(SnapSeenOrientation(rig)), facingBefore);
            Check(MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation) < .01f && facing < 12 && Vector3.Distance(rig.SeenHead, head) < 2e-3f, $"A sideways {degrees} degree tilt: Upright ends level and keeps the forward heading ({facing:0.0} degrees off)");
        }

        // A roll press during a running Upright turn: the roll takes over (the Upright replay writes stop, the roll goes on and ends where it should); nothing is cancelled that would lose the fall / hover.
        using (var rig = SnapRig(instant: true))
        {
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            rig.Window.Act(DashboardAction.WristUpright);
            for (int tick = 0; tick < 8; tick++) rig.Tick();
            bool uprightRunning = rig.Window.DriverLevellingNow;
            float tiltMid = MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation);
            SnapPress(rig, DashboardAction.WristRollBack45);
            SnapRun(rig);
            for (int tick = 0; tick < 40; tick++) rig.Tick();
            float tiltAfter = MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation);
            Check(uprightRunning && tiltMid > .3f && !rig.Window.DriverLevellingNow && tiltAfter > .1f && tiltAfter < tiltMid + .85f && SnapBlockEpoch(rig) != 0, $"A Roll press during a running Upright turn takes it over (tilt {tiltMid * 180 / MathF.PI:0} degrees when pressed, {tiltAfter * 180 / MathF.PI:0} at the end)");
        }
    }
}
