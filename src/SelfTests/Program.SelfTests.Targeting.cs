// Program: self-test targeting, boundary shift, recovery data, aim gesture and dashboard hit-test checks.
using System.Numerics;
using System.Runtime.InteropServices;

internal static partial class Program
{
    private static void TestTargeting(SelfTestContext ctx)
    {
        var head = new Matrix34(1, 0, 0, 1, 0, 1, 0, 1.7f, 0, 0, 1, 0);
        var controller = new Matrix34(1, 0, 0, 1, 0, 0, 1, 1, 0, -1, 1, 0);
        var aim = PlaySpace.Aim(head, controller);
        var target = aim?.FloorPoint;
        Check(target == new Vector3(1, 0, -1), "Floor ray intersection");
        Check(aim?.CanTeleport == true && aim.Value.Laser(head.Position) is { Length: > 1 },
            "A valid floor hit draws a laser to the target");
        var horizontal = PlaySpace.Aim(head, head);
        Check(horizontal is { CanTeleport: false, FloorPoint: null } && horizontal.Value.Laser(head.Position) is not null,
            "Horizontal aim still draws an invalid laser");
        var shallow = PlaySpace.Aim(head, controller with { YZ = .001f });
        Check(shallow is { CanTeleport: true, FloorPoint.Z: < -900 } &&
            shallow.Value.Laser(head.Position) is { Length: <= 30f }, "Teleport distance is independent of laser display length");
        var close = PlaySpace.Aim(head, controller with { ZZ = 0 });
        Check(close is { CanTeleport: false, FloorPoint: not null }, "Too-close targets retain a red marker");
        Check(PlaySpace.Movement(head, target!.Value) == new Vector3(0, 0, -1), "Head-relative movement");
        Check(PlaySpace.ReleaseMovement(head, target.Value) == new Vector3(0, 0, -1),
            "Release uses the displayed destination without a new controller pose");
        Check(PlaySpace.ReleaseMovement(head, new Vector3(1, 0, -5000)) == new Vector3(0, 0, -5000),
            "Release has no distance cap");

        var snapshot = new CalibrationSnapshot(
            new Matrix34(0, 0, 1, 4, 0, 1, 0, 0, -1, 0, 0, 2),
            [new Vector3(1, 0, -1)]);
        var shifted = snapshot.Shift(new Vector3(3, 0, -2));
        Vector3 oldCorner = snapshot.Origin.Position + snapshot.Origin.Rotate(snapshot.Corners[0]);
        Vector3 newCorner = shifted.Origin.Position + shifted.Origin.Rotate(shifted.Corners[0]);
        Check(oldCorner == newCorner, "Physical boundary placement after rotated-room shift");
        Check(shifted.Shift(new Vector3(-3, 0, 2)).Matches(snapshot), "Reversible translation");
        Check(snapshot.Shift(new Vector3(3, 50, -2)).Matches(shifted), "Ignore any jump height");
        var json = new System.Text.Json.JsonSerializerOptions { IncludeFields = true, IgnoreReadOnlyProperties = true };
        string serialized = System.Text.Json.JsonSerializer.Serialize(shifted, json);
        var recovered = System.Text.Json.JsonSerializer.Deserialize<CalibrationSnapshot>(serialized, json);
        Check(recovered is not null && recovered.Matches(shifted), "Recovery data round trip");

        var gesture = new AimGesture();
        var press = new DigitalAction { Active = 1, Pressed = 1, Origin = 5 };
        Check(press.Held && !press.JustPressed && (press with { Changed = 1 }).JustPressed,
            "Reset fires once per click");
        var release = new DigitalAction { Active = 1 };
        Check(gesture.Update(press).Origin == 0, "Ignore a button already held at startup");
        gesture.Update(release);
        Check(gesture.Update(press) == (5UL, false), "Start aiming on press");
        Check(gesture.Update(release) == (5UL, true), "Teleport once on release");
        Check(gesture.Update(release).Origin == 0, "No repeated teleport");
        gesture.Update(press);
        gesture.Update(default);
        Check(gesture.Update(release).Origin == 0, "Cancel on lost input");
        gesture.Update(press);
        Check(gesture.InProgress, "A held Action gesture can be cancelled");
        gesture.Cancel();
        Check(gesture.Update(press).Origin == 0 && gesture.Update(release).Origin == 0 &&
            gesture.Update(press).Origin == 5, "A cancelled Action hold stays cancelled until released");
        Check(Marshal.SizeOf<Matrix34>() == 48 && Marshal.SizeOf<TrackedPose>() == 80,
            "Native OpenVR pose layout");
        ctx.Head = head;
        ctx.Snapshot = snapshot;
        ctx.Shifted = shifted;
        ctx.OldCorner = oldCorner;
    }

    private static void TestPanelHits(SelfTestContext ctx)
    {
        var panel = new PanelState(true, TeleportMode.Circle, CircleControls.Default, "", true);
        Check(DashboardPanel.HitTest(new PointF(760, 160), panel) == DashboardAction.Toggle &&
            DashboardPanel.HitTest(new PointF(950, 160), panel) == DashboardAction.Toggle &&
            DashboardPanel.HitTest(new PointF(700, 160), panel with { Mode = TeleportMode.Normal }) == DashboardAction.None &&
            DashboardPanel.HitTest(new PointF(760, 222), panel) == DashboardAction.Reset &&
            DashboardPanel.HitTest(new PointF(305, 350), panel) == DashboardAction.RadiusDown &&
            DashboardPanel.HitTest(new PointF(700, 350), panel) == DashboardAction.PointsUp &&
            DashboardPanel.HitTest(new PointF(930, 350), panel) == DashboardAction.IntervalUp &&
            DashboardPanel.HitTest(new PointF(350, 550), panel) == DashboardAction.Order &&
            DashboardPanel.HitTest(new PointF(90, 110), panel) == DashboardAction.SpaceDrag &&
            DashboardPanel.HitTest(new PointF(320, 110), panel) == DashboardAction.ControllerTurn &&
            DashboardPanel.HitTest(new PointF(550, 110), panel) == DashboardAction.Fly &&
            DashboardPanel.HitTest(new PointF(120, 236), panel) == DashboardAction.Circle &&
            DashboardPanel.HitTest(new PointF(120, 294), panel) == DashboardAction.Sweep &&
            DashboardPanel.HitTest(new PointF(305, 350), panel with { Mode = TeleportMode.Normal }) == DashboardAction.None,
            "Shared controls map to the displayed hit areas");
        var flyPanel = panel with { Mode = TeleportMode.Fly, FlyDirection = DragPivot.Headset };
        Check(DashboardPanel.HitTest(new Point(75, 350), flyPanel) == DashboardAction.FlySpeedDown &&
            DashboardPanel.HitTest(new Point(150, 535), flyPanel) == DashboardAction.FlyDirection &&
            DashboardPanel.HitTest(new Point(75, 440), flyPanel) == DashboardAction.GravityDown &&
            DashboardPanel.HitTest(new Point(775, 350), flyPanel) == DashboardAction.ResistanceDown &&
            DashboardPanel.HitTest(new Point(935, 350), flyPanel) == DashboardAction.ResistanceUp &&
            DashboardPanel.HitTest(new Point(305, 440), flyPanel) == DashboardAction.FlyTopSpeedDown &&
            DashboardPanel.HitTest(new Point(850, 350), flyPanel) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(305, 440), flyPanel with { FlyTopSpeed = 0 }) == DashboardAction.FlyTopSpeedDown &&
            DashboardPanel.HitTest(new Point(305, 350), flyPanel) == DashboardAction.FlyAccelerationDown &&
            DashboardPanel.HitTest(new Point(470, 350), flyPanel) == DashboardAction.FlyAccelerationUp &&
            DashboardPanel.HitTest(new Point(850, 440), flyPanel) == DashboardAction.DirectFlight &&
            DashboardPanel.HitTest(new Point(305, 535), flyPanel) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(305, 535), flyPanel with { FlyDirection = DragPivot.RightController }) == DashboardAction.FlyPitchDown &&
            DashboardPanel.HitTest(new Point(540, 535), flyPanel with { FlyDirection = DragPivot.LeftController }) == DashboardAction.FlyYawDown &&
            DashboardPanel.HitTest(new Point(540, 440), flyPanel) == DashboardAction.FlySmoothingDown &&
            DashboardPanel.HitTest(new Point(600, 440), flyPanel) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(850, 535), flyPanel) == DashboardAction.Flight3D &&
            DashboardPanel.HitTest(new Point(775, 630), flyPanel with { IdleHoverBobbing = true }) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(540, 350), flyPanel) == DashboardAction.BoostSpeedDown &&
            DashboardPanel.HitTest(new Point(700, 350), flyPanel) == DashboardAction.BoostSpeedUp &&
            DashboardPanel.HitTest(new Point(305, 630), flyPanel) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(230, 625), flyPanel) == DashboardAction.None,
            "Fly controls match their displayed positions");
        ctx.Panel = panel;
    }
}
