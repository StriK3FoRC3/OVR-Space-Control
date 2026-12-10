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
        var mainCard = TargetOf(panel, DashboardAction.Toggle);
        Check(ClickCentreGives(panel, DashboardAction.Toggle) &&
            DashboardPanel.HitTest(new PointF(mainCard.Right - 4, mainCard.Y + 4), panel) == DashboardAction.Toggle &&
            // In Normal mode the main switch still answers on its card, and the strips just outside the card answer nothing (the old check only sampled a gap beside it).
            ClickCentreGives(panel with { Mode = TeleportMode.Normal }, DashboardAction.Toggle) &&
            DashboardPanel.HitTest(new PointF(TargetOf(panel with { Mode = TeleportMode.Normal }, DashboardAction.Toggle).X - 6, mainCard.Y + 20), panel with { Mode = TeleportMode.Normal }) == DashboardAction.None &&
            DashboardPanel.HitTest(new PointF(TargetOf(panel with { Mode = TeleportMode.Normal }, DashboardAction.Toggle).Right + 6, mainCard.Y + 20), panel with { Mode = TeleportMode.Normal }) == DashboardAction.None &&
            ClickCentreGives(panel, DashboardAction.Reset) &&
            ClickCentreGives(panel, DashboardAction.RadiusDown) &&
            ClickCentreGives(panel, DashboardAction.PointsUp) &&
            ClickCentreGives(panel, DashboardAction.IntervalUp) &&
            ClickCentreGives(panel, DashboardAction.Order) &&
            DashboardPanel.HitTest(new PointF(90, 110), panel) == DashboardAction.SpaceDrag &&
            DashboardPanel.HitTest(new PointF(320, 110), panel) == DashboardAction.ControllerTurn &&
            DashboardPanel.HitTest(new PointF(550, 110), panel) == DashboardAction.Fly &&
            ClickCentreGives(panel, DashboardAction.Circle) &&
            ClickCentreGives(panel, DashboardAction.Sweep) &&
            !HasTarget(panel with { Mode = TeleportMode.Normal }, DashboardAction.RadiusDown),
            "Shared controls map to the displayed hit areas");
        var flyPanel = panel with { Mode = TeleportMode.Fly, FlyDirection = DragPivot.Headset };
        DashboardAction[] flyClicks = [DashboardAction.FlySpeedDown, DashboardAction.FlySpeedUp, DashboardAction.FlyAccelerationDown, DashboardAction.FlyAccelerationUp, DashboardAction.FlyTopSpeedDown,
            DashboardAction.FlyTopSpeedUp, DashboardAction.BoostSpeedDown, DashboardAction.BoostSpeedUp, DashboardAction.ResistanceDown, DashboardAction.ResistanceUp, DashboardAction.GravityDown, DashboardAction.GravityUp,
            DashboardAction.FlyDirection, DashboardAction.DirectFlight, DashboardAction.Flight3D, DashboardAction.FlySmoothingDown, DashboardAction.FlySmoothingUp];
        DashboardAction[] noFlyControls = [DashboardAction.DragHeightLock, DashboardAction.DragRotate, DashboardAction.ShowDragGrids, DashboardAction.DragWalls, DashboardAction.Bounce, DashboardAction.CeilingToggle,
            DashboardAction.FloorOffsetDown, DashboardAction.CeilingDown, DashboardAction.BrakeStrengthDown, DashboardAction.IdleHoverBobbing, DashboardAction.HoverIntensityDown];
        var rightFly = flyPanel with { FlyDirection = DragPivot.RightController };
        var leftFly = flyPanel with { FlyDirection = DragPivot.LeftController };
        var accelerationDown = TargetOf(flyPanel, DashboardAction.FlyAccelerationDown);
        var boostDown = TargetOf(flyPanel, DashboardAction.BoostSpeedDown);
        var smoothingDown = TargetOf(flyPanel, DashboardAction.FlySmoothingDown);
        // Empty spots: below the last control, and in the gap right of the acceleration "+" (halfway to the next target on that row).
        var flyTargets = PanelTargets(flyPanel).Where(t => t.Action is not (DashboardAction.SpaceDrag or DashboardAction.ControllerTurn or DashboardAction.Fly or DashboardAction.Normal or
            DashboardAction.Circle or DashboardAction.Sweep or DashboardAction.Custom) && t.Bounds.Y > 150).ToList();
        var accelerationUp = TargetOf(flyPanel, DashboardAction.FlyAccelerationUp);
        int nextX = flyTargets.Where(t => t.Bounds.X >= accelerationUp.Right + 4 && t.Bounds.Top < accelerationUp.Bottom && t.Bounds.Bottom > accelerationUp.Top)
            .Select(t => t.Bounds.X).DefaultIfEmpty(accelerationUp.Right + 40).Min();
        var belowLast = new PointF(Centre(TargetOf(flyPanel, DashboardAction.FlySpeedDown)).X, flyTargets.Max(t => t.Bounds.Bottom) + 6);
        var gapRight = new PointF((accelerationUp.Right + nextX) / 2f, accelerationUp.Y + accelerationUp.Height / 2f);
        Check(DashboardPanel.HitTest(belowLast, flyPanel) == DashboardAction.None && DashboardPanel.HitTest(gapRight, flyPanel) == DashboardAction.None,
            "Fly page has no stray hit area below its last control or between its stepper groups");
        Check(flyClicks.All(action => ClickCentreGives(flyPanel, action)) && !noFlyControls.Any(action => HasTarget(flyPanel with { IdleHoverBobbing = true }, action)) &&
            // Headset steering: the two offsets do not answer; with a controller each one does. A top speed of Off still steps.
            !HasTarget(flyPanel, DashboardAction.FlyPitchDown) && !HasTarget(flyPanel, DashboardAction.FlyYawUp) &&
            ClickCentreGives(rightFly, DashboardAction.FlyPitchDown) && ClickCentreGives(rightFly, DashboardAction.FlyPitchUp) && ClickCentreGives(leftFly, DashboardAction.FlyYawDown) && ClickCentreGives(leftFly, DashboardAction.FlyYawUp) &&
            ClickCentreGives(flyPanel with { FlyTopSpeed = 0 }, DashboardAction.FlyTopSpeedDown) &&
            // The value between a "-" and its "+" answers nothing; the speed column is the left card, the steering column the right one, and each stepper's "+" lies right of its "-" on the same row.
            DashboardPanel.HitTest(RowValuePoint(flyPanel, DashboardAction.ResistanceDown), flyPanel) == DashboardAction.None &&
            DashboardPanel.HitTest(RowValuePoint(flyPanel, DashboardAction.FlySmoothingDown), flyPanel) == DashboardAction.None &&
            accelerationDown.X < TargetOf(flyPanel, DashboardAction.FlyAccelerationUp).X && accelerationDown.Y == TargetOf(flyPanel, DashboardAction.FlyAccelerationUp).Y &&
            boostDown.Y > accelerationDown.Y && boostDown.X == accelerationDown.X && smoothingDown.X > boostDown.X + 400 &&
            TargetOf(flyPanel, DashboardAction.FlySpeedDown).Y < TargetOf(flyPanel, DashboardAction.GravityDown).Y,
            "Fly controls match their displayed positions");
        ctx.Panel = panel;
    }
}
