// Program: self-test checks for levelling the driver's 3D Space Drag offset when a gimmick turns on: upright part, upright offset, level target, a full emulated run and fold, when it is needed, no stuck state.
using System.Numerics;

internal static partial class Program
{
    private static void TestDriverLevel()
    {
        static bool Near(Vector3 a, Vector3 b, float tolerance = 1e-4f) => Vector3.Distance(a, b) < tolerance;
        static bool Same(Quaternion a, Quaternion b) => MathF.Abs(Quaternion.Dot(a, b)) > .99999f;
        static float Rad(float degrees) => degrees * MathF.PI / 180f;
        static Matrix34 Pose(Quaternion turn, Vector3 position) => Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, turn), Vector3.Transform(Vector3.UnitY, turn),
            Vector3.Transform(Vector3.UnitZ, turn), position);
        // The driver's own two formulas (Driver.cpp, replay orientation): the rotation becomes target times the inverse of the raw head orientation, and the translation keeps the raw head in place.
        static (Vector3 Translation, Quaternion Rotation) Driver(Vector3 translation, Quaternion rotation, Vector3 rawHead, Quaternion rawOrientation, Quaternion target)
        {
            var next = Quaternion.Normalize(target * Quaternion.Inverse(rawOrientation));
            return (translation + Vector3.Transform(rawHead, rotation) - Vector3.Transform(rawHead, next), next);
        }

        var up = Vector3.UnitY;
        var yaw = Quaternion.CreateFromAxisAngle(up, .7f);
        var tilt = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(1, 0, .5f)), 1.1f);
        Check(Same(MainWindow.UprightPart(up, yaw), yaw) && Same(MainWindow.UprightPart(up, tilt), Quaternion.Identity) &&
            Near(Vector3.Transform(up, MainWindow.UprightPart(up, tilt * yaw)), up) && Same(MainWindow.UprightPart(up, Quaternion.Identity), Quaternion.Identity),
            "The upright part of a turn keeps a pure yaw, drops a pure tilt about a horizontal axis and always maps up to up");
        Check(MathF.Abs(MainWindow.TiltAngle(up, tilt) - 1.1f) < 1e-4f && MainWindow.TiltAngle(up, yaw) < 1e-3f, "The tilt angle is how far a turn tips up away from up");

        // Upright offset: the tilt goes, the head the apps see stays where it is.
        var rotation = Quaternion.CreateFromYawPitchRoll(.7f, 1.2f, -.4f);
        var translation = new Vector3(.3f, 1.1f, -.2f);
        var seenHead = new Vector3(.5f, 1.7f, .1f);
        var tiltedUp = Vector3.Normalize(new Vector3(.1f, 1, .2f));
        foreach (var axis in new[] { up, tiltedUp })
        {
            var (fixedTranslation, upright) = MainWindow.UprightOffset(axis, translation, rotation, seenHead);
            var unmoved = MainWindow.UnmovedHead(seenHead, translation, rotation);
            Check(Near(Vector3.Transform(axis, upright), axis) && Near(Vector3.Transform(unmoved, upright) + fixedTranslation, Vector3.Transform(unmoved, rotation) + translation),
                "The upright offset has no tilt and the head the apps see stays exactly where it is");
        }
        var (keptTranslation, keptRotation) = MainWindow.UprightOffset(up, translation, rotation, null);
        Check(keptTranslation == translation && Near(Vector3.Transform(up, keptRotation), up), "Without a head the upright offset leaves the translation as it is");

        // Level target: the emulated driver ends with the wanted rotation and the head has not moved.
        var rawHead = new Vector3(.1f, 1.6f, -.3f);
        var rawOrientation = Quaternion.CreateFromYawPitchRoll(.3f, .1f, 0);
        var lifted = rawHead + new Vector3(0, 1.2f, 0);
        var startRotation = Quaternion.CreateFromYawPitchRoll(.7f, Rad(60), Rad(-30));
        var startTranslation = lifted - Vector3.Transform(rawHead, startRotation);
        var wanted = Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(.2f, .3f, .1f));
        var (movedTranslation, movedRotation) = Driver(startTranslation, startRotation, rawHead, rawOrientation,
            MainWindow.LevelTarget(wanted, startRotation, Quaternion.Normalize(startRotation * rawOrientation)));
        Check(Same(movedRotation, wanted) && Near(Vector3.Transform(rawHead, movedRotation) + movedTranslation, lifted),
            "The level target makes the driver's rotation the wanted one and keeps the head the apps see in place");

        // A full run: 90 degrees of roll and 40 of yaw, 1.2 m of lift, turned upright in 60 steps while the head moves a little, then folded.
        var origin = Pose(Quaternion.CreateFromYawPitchRoll(.45f, 0, .04f), new Vector3(.4f, 0, -.3f));
        var corners = new[] { new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(1, 0, 1), new Vector3(-1, 0, 1) };
        var originUp = Vector3.Normalize(origin.Rotate(Vector3.UnitY));
        foreach (var drift in new[] { Vector3.Zero, new Vector3(.004f, .001f, -.003f) })
        {
            var from = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(originUp, Rad(40)) * Quaternion.CreateFromAxisAngle(origin.Rotate(Vector3.UnitZ), Rad(90)));
            var to = MainWindow.UprightPart(originUp, from);
            var raw = new Vector3(.1f, 1.7f, -.3f);
            var rawTurn = Quaternion.CreateFromYawPitchRoll(.3f, .1f, 0);
            var turn = from;
            var shift = raw + originUp * 1.2f - Vector3.Transform(raw, from);
            for (int step = 1; step < 60; step++)
            {
                float t = step / 60f, eased = t * t * (3 - 2 * t);
                (shift, turn) = Driver(shift, turn, raw, rawTurn, MainWindow.LevelTarget(Quaternion.Slerp(from, to, eased), turn, Quaternion.Normalize(turn * rawTurn)));
                raw += drift;
            }
            var seen = Vector3.Transform(raw, turn) + shift;
            var (foldTranslation, foldRotation) = MainWindow.UprightOffset(originUp, shift, turn, seen);
            var folded = new CalibrationSnapshot(origin, corners).Folded(new SpaceFlip(foldTranslation, foldRotation));
            // The driver is cleared: the apps now see the raw head.
            var before = origin.Unrotate(seen - origin.Position);
            var after = folded.Origin.Unrotate(raw - folded.Origin.Position);
            float heightGiven = origin.Unrotate(origin.Position - folded.Origin.Position).Y;
            float lift = Vector3.Dot(originUp, seen - raw);
            Check(Near(before, after, 1e-3f) && MainWindow.TiltAngle(originUp, turn) < Rad(1) && MainWindow.TiltAngle(originUp, foldRotation) < 1e-3f && Same(foldRotation, to),
                "After the run the head keeps its standing place once the driver is cleared, the tilt is gone and the yaw is kept");
            Check(MathF.Abs(heightGiven - lift) < 1e-3f && (drift != Vector3.Zero || MathF.Abs(lift - 1.2f) < 2e-3f),
                "The drag lift ends up as the play space's height offset (1.2 m when the head did not move)");
        }

        // When a level is needed.
        var flight = new Vector3(.3f, 2f, -1f);
        var roll20 = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Rad(20));
        var yawOnly = Quaternion.CreateFromAxisAngle(up, 1f);
        Check(!MainWindow.NeedsLevel(up, Vector3.Zero, Quaternion.Identity, Vector3.Zero) && !MainWindow.NeedsLevel(up, flight, Quaternion.Identity, flight) &&
            !MainWindow.NeedsLevel(up, new Vector3(.5f, 0, .2f), yawOnly, Vector3.Zero),
            "No level is needed for no offset, pure Flight Mode or a level yaw without lift");
        Check(MainWindow.NeedsLevel(up, Vector3.Zero, roll20, Vector3.Zero) && MainWindow.NeedsLevel(up, new Vector3(0, .5f, 0), Quaternion.Identity, Vector3.Zero) &&
            MainWindow.NeedsLevel(up, flight + new Vector3(0, .5f, 0), Quaternion.Identity, flight),
            "A level is needed for a 20 degree roll or a drag lift (also beyond what flight added)");

        // No driver, no play space: a gimmick turned on and off never leaves the level stuck.
        using var window = new MainWindow(connectOnShow: false);
        window.SelectMode(TeleportMode.Flight);
        bool idle = !window.DriverLevelling;
        window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
        bool on = window.IsGimmickOn && !window.DriverLevelling;
        window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
        Check(idle && on && !window.IsGimmickOn && !window.DriverLevelling, "Without a driver a gimmick turns on and off and the level never starts");
    }
}
