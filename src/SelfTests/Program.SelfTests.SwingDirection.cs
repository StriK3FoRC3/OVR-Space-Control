// Self-tests: Swing's Direction from choice (part of topic TestSwing): Headset keeps the head's axis, Center takes the play space's front-back line, the first push, a turned driver offset, a flip while swinging, the Info text.
using System.Numerics;

internal static partial class Program
{
    /// <summary>The play space's front is turned this far (rad) from the raw -Z, so its line is no tracking axis.</summary>
    private const float SwingPlayYaw = .7f;

    private static CalibrationSnapshot SwingPlaySpace => SnapAbsCalibration(SwingPlayYaw, Vector3.Zero);

    /// <summary>A copy of the axis formula as it was before the choice: across where the head looks; a nearly vertical look takes the head's up vector.</summary>
    private static Vector3 SwingHeadsetFormula(Quaternion head)
    {
        Vector3 up = Vector3.UnitY, forward = Vector3.Transform(-Vector3.UnitZ, head), headUp = Vector3.Transform(Vector3.UnitY, head);
        Vector3 flat = forward - up * Vector3.Dot(forward, up);
        if (!(flat.Length() >= .2f))
        {
            Vector3 top = Vector3.Dot(forward, up) < 0 ? headUp : -headUp;
            flat = top - up * Vector3.Dot(top, up);
        }
        return Vector3.Normalize(Vector3.Cross(Vector3.Normalize(flat), up));
    }

    /// <summary>A Swing rig in a turned play space, switched on with Direction from as given, the head looking <paramref name="degrees"/> left of the play space's front.</summary>
    private static SwingRig SwingFacing(float degrees, bool center, float pitch = .1f, Quaternion? turned = null)
    {
        var swing = new SwingRig(SwingStart, turned: turned);
        SnapAbsInstall(swing.Rig, SwingPlaySpace);
        if (center) swing.Window.Act(DashboardAction.SwingFromCenter);
        swing.Rig.RawOrientation = Quaternion.CreateFromYawPitchRoll(SwingPlayYaw + float.DegreesToRadians(degrees), pitch, 0);
        swing.On();
        return swing;
    }

    private static bool SwingAxisIs(SwingRig swing, Vector3 axis) =>
        swing.Window.SwingRopeNow is { } rope && Vector3.Distance(rope.Axis, axis) < 1e-5f && Vector3.Distance(swing.View.Axis, axis) < 1e-5f;

    /// <summary>One Boost at rest: how far the head has moved over the floor shortly after.</summary>
    private static Vector3 SwingFirstPush(SwingRig swing)
    {
        var from = swing.Rig.SeenHead;
        swing.Push(.3);
        var moved = swing.Rig.SeenHead - from;
        return new(moved.X, 0, moved.Z);
    }

    private static void SwingDirectionChecks()
    {
        var front = SwingPlaySpace.Origin.Forward;
        var line = Vector3.Normalize(Vector3.Cross(front, Vector3.UnitY));

        // The same head yaws in both modes: Headset is the head's formula, Center is one line signed by the faced side, and the first push goes that way.
        string headsetWrong = "", centerWrong = "";
        foreach (float degrees in new[] { 0f, 30, 80, 100, 170, -45 })
        {
            float side = MathF.Abs(degrees) < 90 ? 1 : -1;
            using (var swing = SwingFacing(degrees, center: false))
            {
                var look = Vector3.Transform(-Vector3.UnitZ, swing.Rig.RawOrientation);
                var faced = Vector3.Normalize(new Vector3(look.X, 0, look.Z));
                bool axis = SwingAxisIs(swing, SwingHeadsetFormula(swing.Rig.RawOrientation));
                var moved = SwingFirstPush(swing);
                if (!axis || !(moved.Length() > .03f && Vector3.Dot(Vector3.Normalize(moved), faced) > .999f)) headsetWrong += $" {degrees} (axis {axis}, moved {moved})";
            }
            using (var swing = SwingFacing(degrees, center: true))
            {
                var look = Vector3.Transform(-Vector3.UnitZ, swing.Rig.RawOrientation);
                bool axis = SwingAxisIs(swing, line * side);
                var moved = SwingFirstPush(swing);
                if (!axis || !(Vector3.Dot(moved, front * side) > .03f && Vector3.Cross(moved, front).Length() < 1e-3f && Vector3.Dot(moved, look) > 0)) centerWrong += $" {degrees} (axis {axis}, moved {moved})";
            }
        }
        Check(headsetWrong == "", "Direction from Headset: the axis is across where the head looks, as before, and the first Boost at rest goes where you look; wrong:" + headsetWrong);
        Check(centerWrong == "", "Direction from Center: the swing goes along the play space's front-back line, signed toward the side the head faces, and the first Boost at rest goes there; wrong:" + centerWrong);

        // Straight up or down there is no faced side: the play space's front. A steep look that still has one takes it.
        string steep = "";
        foreach (var (degrees, pitch, side) in new[] { (170f, -MathF.PI / 2, 1f), (170f, MathF.PI / 2, 1f), (30f, -MathF.PI / 2, 1f), (170f, -1.5f, -1f), (100f, 1.5f, -1f) })
        {
            using var swing = SwingFacing(degrees, center: true, pitch: pitch);
            bool axis = SwingAxisIs(swing, line * side);
            var moved = SwingFirstPush(swing);
            if (!axis || !(Vector3.Dot(moved, front * side) > .03f && Vector3.Cross(moved, front).Length() < 1e-3f)) steep += $" ({degrees}, {pitch}: axis {axis}, moved {moved})";
        }
        Check(steep == "", "With Center the head straight up or down still arms, on the play space's front; a steep look stays on the line and takes its own side; wrong:" + steep);

        // A turned driver offset turns neither the Center line nor the side: both are worked out in the raw frame.
        // The push is measured in the game world, so it is taken back through the offset: in the room it stays on the play space's line.
        var quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        using (var center = SwingFacing(30, center: true, turned: quarter))
        using (var headset = SwingFacing(30, center: false, turned: quarter))
        {
            Check(RotationDegrees(center.Rig.Rotation) > 80 && SwingAxisIs(center, line) && SwingAxisIs(headset, SwingHeadsetFormula(headset.Rig.RawOrientation)),
                "With the driver's offset turned 90 degrees the Center line stays the play space's and Headset still follows the head");
            var undo = Quaternion.Conjugate(center.Rig.Rotation);
            var moved = Vector3.Transform(SwingFirstPush(center), undo);
            Check(moved.Length() > .03f && Vector3.Dot(Vector3.Normalize(moved), front) > .999f,
                $"With the driver's offset turned 90 degrees the first Boost with Center still goes to the play space's front in the room (moved {moved})");
        }

        // A flip while swinging keeps the running line; a re-arm after Reset and the next start use the new choice.
        using (var swing = SwingFacing(30, center: false))
        {
            var view = swing.View;
            var head = SwingHeadsetFormula(swing.Rig.RawOrientation);
            swing.Push(.6);
            int epoch = view.Epoch;
            swing.Window.Act(DashboardAction.SwingFromCenter);
            swing.Seconds(1);
            bool keptHead = view.Epoch == epoch && SwingAxisIs(swing, head);
            swing.Window.Act(DashboardAction.Reset);
            swing.Ticks(12);
            bool reArmed = view.Epoch != epoch && SwingAxisIs(swing, line);
            swing.Push(.6);
            epoch = view.Epoch;
            swing.Window.Act(DashboardAction.SwingFromCenter);
            swing.Seconds(1);
            bool keptLine = view.Epoch == epoch && SwingAxisIs(swing, line);
            swing.Window.Act(SwingToggle);
            if (swing.Window.SwingSwitchedOn) swing.Window.Act(SwingToggle);
            swing.Ticks(12);
            bool off = !swing.Window.SwingSwitchedOn;
            swing.On();
            Check(keptHead && reArmed && keptLine && off && SwingAxisIs(swing, head),
                $"Flipping Direction from in mid-swing keeps the running line; Reset's re-arm and the next start use the new choice (kept {keptHead}, re-armed {reArmed}, kept {keptLine}, off {off})");
        }

        // No front to read: the arm waits, as for a head without a direction.
        bool none = Swing.CenterAxis(Vector3.UnitY, Vector3.UnitY, Vector3.UnitX) is null && Swing.CenterAxis(Vector3.UnitY, Vector3.Zero, Vector3.UnitX) is null;
        using (var swing = new SwingRig(SwingStart))
        {
            SnapAbsInstall(swing.Rig, SwingPlaySpace with { Origin = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.Zero) });
            swing.Window.Act(DashboardAction.SwingFromCenter);
            swing.On();
            swing.Ticks(20);
            bool waits = swing.Window.SwingSwitchedOn && swing.View.Epoch == 0 && swing.Window.SwingRopeNow is null;
            SnapAbsInstall(swing.Rig, SwingPlaySpace);
            swing.Ticks(8);
            Check(none && waits && swing.View.Epoch != 0, $"With Center and no front to the play space Swing waits, and arms once there is one (none {none}, waits {waits})");
        }

        var swingInfo = InfoPages.Topics.First(topic => topic.Title == "Gimmicks").Paragraphs.First(p => p.StartsWith("Swing hangs you"));
        Check(swingInfo.Contains("You swing toward where you look when you turn it on. With Direction from set to Center you swing along the play space's front and back instead.") &&
            swingInfo.Contains("Brake strength (%) (0 = no braking) and Direction from."), "The Info page tells about Direction from and names it with Swing's settings");
    }
}
