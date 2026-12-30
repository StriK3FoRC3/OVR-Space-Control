// Main window: Space Drag and 3D drag, wall placement, momentum, gravity and bounce.
using System.Numerics;

internal sealed partial class MainWindow : Form
{
    /// <summary>
    /// One frame of placing walls: Space Drag's (<see cref="walls"/>, the default) or Spiderman mode's own list (<see cref="spidermanWalls"/>); the flow and the texts are the same.
    /// Shows the laser and the wall preview, and returns whether the laser is aimed at the floor (a valid wall). With <paramref name="place"/> (Action just pressed) a valid aim places the wall.
    /// With <paramref name="boost"/> (Boost just pressed) the last wall goes, or in Edit walls mode the wall pointed at (<see cref="ApplyWallBoost"/>); the grids follow in the same call.
    /// Edit walls mode also tints the wall pointed at.
    /// </summary>
    private bool UpdateWallPlacement(ulong origin, bool place, List<DragWall>? own = null, bool boost = false)
    {
        var walls = own ?? this.walls;
        bool forSpiderman = own is not null;
        var (head, controller) = vr!.Poses(origin, allowAnyAimSource: true);
        // The poses are the standing ones: already turned by Spiderman's flip (a held yaw, the ceiling roll) and through the calibration, so the floor is Y = 0 here too.
        var (aim, valid, preview) = WallFromAim(head.Matrix, controller.Matrix, head.Tracked && controller.Tracked);
        Vector3? headPosition = head.Tracked ? head.Matrix.Position : null; // the grids follow the head, so Edit walls points at them as drawn
        if (boost) ApplyWallBoost(aim, headPosition);
        if (walls.Count >= 4) preview = null; // only Edit walls mode can have four: no fifth wall to preview
        if (aim.HasValue) vr.Preview(aim.Value with { CanTeleport = valid }, head.Matrix.Position);
        else vr.Preview(null);
        vr.ShowWalls(walls, 1, preview, forSpiderman);
        UpdateWallHighlight(aim, headPosition);
        if (forSpiderman) spidermanWallsSent = null; else wallsSent = null; // the preview slot is now shown outside the cache
        if (place && valid) PlaceWall(walls, forSpiderman, preview);
        return valid;
    }

    /// <summary>
    /// Action pressed with the laser on the floor while placing (or editing): puts the wall in the list (not a duplicate, not a fifth), saves the list and shows it.
    /// The fourth wall ends fresh placing; Edit walls mode goes on. <paramref name="wallToPlace"/> is the wall the aim would place (null: none, nothing happens).
    /// </summary>
    private void PlaceWall(List<DragWall> walls, bool forSpiderman, DragWall? wallToPlace)
    {
        if (walls.Count >= 4)
        {
            ready = status = "Four walls are placed. Remove one first.";
            return;
        }
        if (wallToPlace is not DragWall newWall) return;
        if (walls.Any(wall => Vector3.Dot(wall.Normal, newWall.Normal) > .995f && MathF.Abs(wall.Distance(newWall.Center)) < .05f))
        {
            ready = status = "That wall is already placed.";
            return;
        }

        walls.Add(newWall);
        SaveWallsSoon();
        vr?.ShowWalls(walls, 1, null, forSpiderman);
        if (walls.Count == 4 && !EditingWalls)
        {
            if (forSpiderman)
            {
                placingSpidermanWalls = false;
                spidermanWallFadeUntil = AppClock.Ms + 500;
            }
            else
            {
                placingWalls = false;
                wallFadeUntil = AppClock.Ms + 500;
            }
            HideTarget();
        }
        ready = status = walls.Count == 4 ? "Four walls placed." : $"Wall {walls.Count} of 4 placed.";
    }

    /// <summary>
    /// The aim, whether it is a valid wall (the laser meets the floor plane Y = 0 and the controller has a usable heading) and the wall it would place, from standing poses.
    /// The wall stands upright through the floor point, facing the head, perpendicular to the controller's horizontal heading.
    /// </summary>
    internal static (AimPreview? Aim, bool Valid, DragWall? Wall) WallFromAim(Matrix34 head, Matrix34 controller, bool tracked)
    {
        var aim = tracked ? PlaySpace.Aim(head, controller, true) : null;
        Vector3 normal = controller.Forward with { Y = 0 };
        bool stableHeading = normal.LengthSquared() >= .01f;
        bool valid = aim is { CanTeleport: true, FloorPoint: not null } && stableHeading;
        if (!stableHeading)
        {
            Vector3 right = controller.Rotate(Vector3.UnitX) with { Y = 0 };
            normal = Vector3.Cross(Vector3.UnitY, right);
        }
        // A controller pointing straight up or down with its side vertical gives no usable wall direction.
        if (!tracked || normal.LengthSquared() <= 1e-6f) return (aim, valid, null);
        normal = Vector3.Normalize(normal);
        Vector3 target = aim?.FloorPoint ?? controller.Position + normal * 3f;
        Vector3 center = target with { Y = 4f };
        if (Vector3.Dot(head.Position - center, normal) < 0) normal = -normal;
        return (aim, valid, new DragWall(center, normal));
    }

    /// <summary>Space Drag's walls are placed in the drag tabs, Spiderman's in any mode; placing is the only thing the controllers do then.</summary>
    private bool PlacingNow(out bool forSpiderman)
    {
        forSpiderman = PlacingSpidermanWallsNow;
        return forSpiderman || PlacingWallsNow && IsDragMode && mode != TeleportMode.Flight;
    }

    /// <summary>
    /// The placing drag state after a tick. A press (Action just pressed) with the laser away from the floor begins a Space Drag; once begun it lasts until the release
    /// (or until the controller is lost), even if the laser then meets the floor. Any other press (a valid aim places a wall) or no press changes nothing.
    /// </summary>
    internal static bool NextPlacingDrag(bool dragging, bool pressed, bool aimOnFloor, bool controllerThere, bool release) =>
        dragging ? !release && controllerThere : pressed && !aimOnFloor && controllerThere;

    /// <summary>
    /// While placing walls: aiming the laser at the floor, Action places a wall; pointing away from it, the same press is a Space Drag (decided when it is pressed,
    /// kept until it is released even if the laser then meets the floor). Reset ends placing (the walls placed so far stay) and never resets the play space.
    /// Space Drag's own placing in the 3D Space Drag tab runs the tab's own step (<see cref="UpdateControllerTurn"/>: the driver's real 3D drag); every other placing
    /// drags as the Space Drag tab (Space Drag's settings, whatever mode is selected), Spiderman's included.
    /// </summary>
    private void UpdatePlacing(DigitalAction action, DigitalAction reset, bool forSpiderman)
    {
        bool boost = WallBoostPress(vr!.BoostHeld(), placeDragging); // read every tick so a Boost held from before placing is never a press
        if (reset.Held)
        {
            if (reset.JustPressed) FinishPlacing(forSpiderman);
            return;
        }
        bool wasDragging = placeDragging;
        // While Spiderman's space is turning the poses sweep through the room: a press neither places a wall nor starts a drag.
        bool pressed = action.JustPressed && !wasDragging && !spiderman.Turning;
        bool valid = UpdateWallPlacement(action.Origin, pressed, forSpiderman ? spidermanWalls : null, boost);
        var (origin, release) = gesture.Update(action);
        placeDragging = !freezeMode && NextPlacingDrag(wasDragging, pressed, valid, origin != 0, release); // Freeze: walls can be placed, nothing is dragged
        bool tab3D = PlacingUses3DDrag(forSpiderman, mode);
        if (!wasDragging && !placeDragging)
        {
            if (tab3D) IdleControllerTurnPlacing();
            else if (spaceDragFalling) RunAsSpaceDrag(() => ApplySpaceDragGravity());
            return;
        }
        if (tab3D) UpdateControllerTurn(origin, release);
        else RunAsSpaceDrag(() => UpdateDrag(origin, release));
    }

    /// <summary>Whether placing drags with the 3D Space Drag tab's step: only Space Drag's own placing in that tab. All other placing drags as the Space Drag tab.</summary>
    internal static bool PlacingUses3DDrag(bool forSpiderman, TeleportMode mode) => !forSpiderman && mode == TeleportMode.SpaceDrag3D;

    /// <summary>
    /// The 3D tab's step while placing and no drag is active: the Auto bounce floor keeps following the head, a driver hold never stays stuck (the driver glides and falls on its own),
    /// and without the driver a started fall goes on. No Idle Bobbing here, like the Space Drag tab's placing.
    /// </summary>
    private void IdleControllerTurnPlacing()
    {
        FollowAutoBounceFloor();
        ReleaseSpaceDrag(); // does nothing unless the driver holds
        if (spaceDragFalling) ApplySpaceDragGravity();
    }

    /// <summary>Runs <paramref name="step"/> as if the Space Drag tab were the selected mode (the saved mode is never touched).</summary>
    private void RunAsSpaceDrag(Action step)
    {
        var selected = mode;
        mode = TeleportMode.SpaceDrag;
        try { step(); }
        finally { mode = selected; }
    }

    /// <summary>Reset while placing: placing ends and the walls so far stay. A drag in progress ends too.</summary>
    private void FinishPlacing(bool forSpiderman)
    {
        CancelAction();
        placeDragging = false;
        wallEditFlag = false;
        if (forSpiderman)
        {
            placingSpidermanWalls = false;
            spidermanWallFadeUntil = AppClock.Ms + 500;
        }
        else
        {
            placingWalls = false;
            wallFadeUntil = AppClock.Ms + 500;
        }
        int count = (forSpiderman ? spidermanWalls : walls).Count;
        ready = status = count == 0 ? "Wall placing cancelled." : count == 1 ? "1 wall placed." : $"{count} walls placed.";
    }

    /// <summary>Lets go of the driver's 3D drag so it glides and falls. With <paramref name="fromRest"/> it also starts the fall when nothing is held (the driver's motion was stopped).</summary>
    private void ReleaseSpaceDrag(bool fromRest = false)
    {
        if (!rotationDriver.Holding && !fromRest) return;
        rotationDriver.Finish(false, mode == TeleportMode.Custom ? 100 : glideResistance,
            mode == TeleportMode.Custom ? 100 : spinResistance,
            space?.CurrentCalibration().Origin, DriverBounceFloor(space?.CurrentCalibration().Origin) ?? lastAutoBounceFloor ?? floorOffsetCm / 100f, gravity3D, floorBounce, ceilingBounce && !AustralianOn ? ceilingCm / 100f : 0, walls.Count > 0 && !IsGimmickOn ? walls : null, fromRest);
    }

    /// <summary>The last Auto bounce floor worked out from a tracked head (it stands in while the head is untracked).</summary>
    private float? lastAutoBounceFloor;

    /// <summary>
    /// The driver's bounce floor in metres: the manual offset, or with Auto the driver's own no-bounce floor. Null with Auto while the head is untracked: the floor already
    /// written stays (a manual value would stand in for it at the wrong height).
    /// </summary>
    private float? DriverBounceFloor(Matrix34? origin)
    {
        if (!floorOffsetAuto) return floorOffsetCm / 100f;
        if (origin is not Matrix34 calibration || vr?.RawHeadPose() is not { Tracked: true } head) return null;
        // The head the app reads already has the driver's offset in it; the driver's no-bounce floor uses its own unmoved head, less the walk Freeze took off.
        var (translation, rotation) = rotationDriver.ReadUnfrozenOffset();
        return lastAutoBounceFloor = RotationDriver.AutoBounceFloor(calibration, UnmovedHead(head.Matrix.Position, translation, rotation));
    }

    /// <summary>The headset in tracking space before the driver's offset: undoes <paramref name="translation"/> and <paramref name="rotation"/> on the head the app reads.</summary>
    internal static Vector3 UnmovedHead(Vector3 seenHead, Vector3 translation, Quaternion rotation) =>
        Vector3.Transform(seenHead - translation, Quaternion.Inverse(rotation));

    /// <summary>One step of the Floor offset stepper: Auto is the step below 0 cm (Down at 0 gives Auto, Up from Auto gives 0, Down at Auto stays).</summary>
    internal static (int Cm, bool Auto) StepFloorOffset(int cm, bool auto, bool up)
    {
        if (auto) return up ? (0, false) : (cm, true);
        if (!up && cm <= 0) return (0, true);
        return (Math.Clamp(cm + (up ? 5 : -5), 0, 300), false);
    }

    /// <summary>The driver glides and holds on its own: with Auto its bounce floor follows the head (sitting down, standing up).</summary>
    private void FollowAutoBounceFloor()
    {
        if (floorBounce && floorOffsetAuto && rotationDriver.Ready && space is not null && DriverBounceFloor(space.CurrentCalibration().Origin) is float autoFloor)
            rotationDriver.SetBounceFloor(autoFloor);
    }

    /// <summary>The driver holds the controller of <paramref name="origin"/> (3D Space Drag). The self-tests stand in for the headset's controller lookup.</summary>
    private void HoldSpaceDrag(ulong origin)
    {
        if (HoldForTest is { } fake) fake(origin);
        else rotationDriver.Hold(vr!.ControllerIndex(origin), turnDragSteps, (int)(4 * turnStrength), vr.RotationPivotIndex(rotationPivot), BrakeStrengthForMode);
    }
    internal Action<ulong>? HoldForTest;

    private void UpdateControllerTurn(ulong origin, bool release)
    {
        FollowAutoBounceFloor();
        if (rotationDriver.Ready && !drag.HasValue && (!spaceDragFalling || origin != 0 && !release && BrakeStrengthForMode == 100))
        {
            spaceDragFalling = false;
            if (release) { ReleaseSpaceDrag(); ready = status = "Released. Reset restores your play space."; }
            else if (origin != 0) { HoldSpaceDrag(origin); status = "3D Space Drag active."; }
            else ReleaseSpaceDrag();
            // The driver glides and falls on its own; bobbing waits until that offset stops changing, then the driver's flight block carries it (BobPath.Turn3D; the app moves the play space itself when the driver can not).
            float bobDelta = IdleBobDelta(!release && origin == 0 && BobbingNow && mode == TeleportMode.SpaceDrag3D, AppClock.Ms, requireStill: true, path: BobPath.Turn3D);
            if (bobDelta != 0) space!.Drag(space.CurrentCalibration(), UpAxis * bobDelta);
            return;
        }

        if (rotationDriver.Holding)
        {
            CancelAction();
            return;
        }
        UpdateDrag(origin, release);
    }

    /// <summary>Percentage stepper: 1% steps within 10% of zero for fine adjustment, the normal step beyond (snapping to 10).</summary>
    internal static int PercentStep(int value, bool up, int step, int min, int max)
    {
        int direction = up ? 1 : -1;
        bool awayFromZero = value == 0 || value > 0 == up;
        int next = Math.Abs(value) < 10 || !awayFromZero && Math.Abs(value) <= 10 ? value + direction
            : !awayFromZero && Math.Abs(value + direction * step) < 10 ? Math.Sign(value) * 10
            : value + direction * step;
        return Math.Clamp(next, min, max);
    }

    /// <summary>Resistance stepper (0..100): <see cref="PercentStep"/> up to 90, 1% steps from 90 to 100.</summary>
    internal static int ResistanceStep(int value, bool up) =>
        up ? value >= 90 ? Math.Min(100, value + 1) : PercentStep(value, true, 5, 0, 100)
            : value > 90 ? value - 1 : PercentStep(value, false, 5, 0, 100);

    private void UpdateDrag(ulong origin, bool release)
    {
        bool fallback3D = mode == TeleportMode.SpaceDrag3D || mode == TeleportMode.Custom && editorDrag3D;
        bool regularDrag = mode == TeleportMode.SpaceDrag || BackgroundDragEnabled || fallback3D;
        var controls = fallback3D ? new DragControls(turnDragSteps * .25m) { AccelerationStrength = turnStrength } : DragNow;
        if (origin == 0 || release)
        {
            if (drag.HasValue)
            {
                if (release && space is { } currentSpace && dragTranslationRemainder != Vector3.Zero)
                {
                    var anchor = currentSpace.CurrentCalibration();
                    currentSpace.Drag(anchor, anchor.Origin.Unrotate(dragTranslationRemainder));
                }
                dragTranslationRemainder = Vector3.Zero;
                ready = "Space Drag released.";
                spaceDragFalling = release && regularDrag;
                if (!spaceDragFalling || AppClock.Ms - drag.Value.At > 120)
                {
                    dragVelocity = Vector3.Zero;
                    dragYawVelocity = 0;
                }
                if (spaceDragFalling) dragVelocity += space!.CurrentCalibration().Origin.Unrotate(previousMomentum);
                previousMomentum = Vector3.Zero;
                verticalSpeed = 0;
                gravityTick = AppClock.Ms;
            }
            float bobDelta = IdleBobDelta(!release && BobbingNow &&
                (mode == TeleportMode.SpaceDrag && !SpaceDragLockHeightNow || mode == TeleportMode.SpaceDrag3D) && (hoverTick != 0 || !AustralianSettling && !SpidermanSettling), AppClock.Ms, requireStill: true,
                path: mode == TeleportMode.SpaceDrag ? BobPath.SpaceDrag : BobPath.None);
            ApplySpaceDragGravity(applyGravity: hoverTick == 0, bobDelta: bobDelta);
            drag = null;
            status = ready;
            return;
        }

        hoverTick = bobSample = 0;
        var controller = DragPose(origin, pivot: false, default);
        if (!controller.Tracked)
        {
            CancelAction();
            ready = status = "Space Drag stopped. Controller tracking was lost.";
            return;
        }

        Vector3 position = controller.Matrix.Position;
        long now = AppClock.Ms;
        float heading = DragHeading(controller.Matrix);
        if (!drag.HasValue)
        {
            previousMomentum = regularDrag ? CaptureMomentum(space!.CurrentCalibration().Origin) : Vector3.Zero;
            if (!fallback3D && SpaceDragLockHeightNow)
            {
                var originTransform = space!.CurrentCalibration().Origin;
                var flat = LockUp(originTransform.Unrotate(previousMomentum));
                previousMomentum = originTransform.Rotate(flat);
            }
            dragVelocity = Vector3.Zero;
            dragHeading = heading;
            dragTranslationRemainder = Vector3.Zero;
            dragYawVelocity = 0;
        }
        long firstSample = previousMomentum != Vector3.Zero && spaceDragFalling ? gravityTick : now;
        spaceDragFalling = false;
        drag ??= (space!.CurrentCalibration(), position, Vector3.Zero, firstSample);
        var current = drag.Value;
        bool coastingDuringDrag = previousMomentum != Vector3.Zero;
        if (coastingDuringDrag)
        {
            var anchor = space!.CurrentCalibration();
            var drift = BrakePreviousMomentum(anchor.Origin, Math.Clamp((now - current.At) / 1000f, 0, .06f));
            if (drift != Vector3.Zero) space.Drag(anchor, drift);
            current = (space.CurrentCalibration(), current.Previous, Vector3.Zero, current.At);
        }
        if (fallback3D || regularDrag && SpaceDragRotateNow)
        {
            float yaw = MathF.IEEERemainder(heading - dragHeading, 2 * MathF.PI);
            var anchor = space!.CurrentCalibration();
            float seconds = Math.Max(.001f, (now - current.At) / 1000f);
            Vector3 delta = controls.Scale(DragMovement(anchor.Origin, current.Previous, position), seconds);
            if (!fallback3D && SpaceDragLockHeightNow) delta = LockUp(delta);
            dragVelocity = Vector3.Lerp(dragVelocity, delta / seconds, 1 - MathF.Exp(-seconds / .035f));
            if (MathF.Abs(yaw) < .0001f) yaw = 0;
            float blend = 1 - MathF.Exp(-seconds / .035f);
            dragYawVelocity += (yaw / seconds - dragYawVelocity) * blend;
            var pivotPose = DragPose(origin, pivot: true, controller);
            dragYawPivot = pivotPose.Tracked ? pivotPose.Matrix.Position : position;
            if (delta != Vector3.Zero || yaw != 0 || dragTranslationRemainder != Vector3.Zero)
            {
                ApplyDragTurn(anchor, SmoothDragTranslation(anchor, delta, seconds), yaw, dragYawPivot);
                dragVelocity = space.CurrentCalibration().Origin.Unrotate(anchor.Origin.Rotate(dragVelocity));
                dragHeading = heading;
            }
            drag = (current.Anchor, position, Vector3.Zero, now);
        }
        else if (current.Previous != position || dragTranslationRemainder != Vector3.Zero)
        {
            Vector3 movement = DragMovement(current.Anchor.Origin, current.Previous, position);
            float seconds = Math.Max(.001f, (now - current.At) / 1000f);
            Vector3 delta = controls.Scale(movement, seconds);
            if ((mode == TeleportMode.Custom && lockDragHeight) || (regularDrag && !fallback3D && SpaceDragLockHeightNow)) delta = LockUp(delta);
            dragVelocity = Vector3.Lerp(dragVelocity, delta / seconds, 1 - MathF.Exp(-seconds / .035f));
            Vector3 total = current.Movement + SmoothDragTranslation(current.Anchor, delta, seconds);
            space!.Drag(current.Anchor, total);
            drag = (current.Anchor, position, total, now);
        }
        else if (coastingDuringDrag) drag = (current.Anchor, position, current.Movement, now);
        status = "Space Drag active. Release to let go.";
    }

    /// <summary>Self-test hook: the poses of a drag without SteamVR (the pose of the dragging controller, or with the flag the rotation pivot).</summary>
    internal Func<ulong, bool, TrackedPose>? DragPosesForTest;

    /// <summary>The dragging controller's raw pose, or with <paramref name="pivot"/> the pose of the rotation pivot (the controller itself when that is the pivot).</summary>
    private TrackedPose DragPose(ulong origin, bool pivot, TrackedPose controller)
    {
        if (DragPosesForTest is { } fake) return fake(origin, pivot);
        if (!pivot) return vr!.Poses(origin, raw: true).Controller;
        uint pivotIndex = vr!.RotationPivotIndex(rotationPivot);
        return pivotIndex == vr.ControllerIndex(origin) ? controller : vr.RawDevicePose(pivotIndex);
    }

    private Vector3 CaptureMomentum(Matrix34 origin) =>
        BrakeNow < 100 && spaceDragFalling
            ? origin.Rotate(dragVelocity + UpAxis * verticalSpeed) : Vector3.Zero;

    private Vector3 BrakePreviousMomentum(Matrix34 origin, float seconds)
    {
        if (previousMomentum == Vector3.Zero || seconds <= 0) return Vector3.Zero;
        var (travelTime, remaining) = DragDecay(0, seconds, brake: BrakeNow);
        Vector3 movement = origin.Unrotate(previousMomentum * travelTime);
        previousMomentum *= remaining;
        if (BrakeNow > 0 && previousMomentum.LengthSquared() <= .0004f) previousMomentum = Vector3.Zero;
        return movement;
    }

    private Vector3 SmoothDragTranslation(CalibrationSnapshot anchor, Vector3 delta, float seconds)
    {
        Vector3 pending = dragTranslationRemainder + anchor.Origin.Rotate(delta);
        Vector3 applied = pending * (1 - MathF.Exp(-seconds / .016f));
        dragTranslationRemainder = pending - applied;
        if (dragTranslationRemainder.LengthSquared() < 1e-10f)
        {
            applied += dragTranslationRemainder;
            dragTranslationRemainder = Vector3.Zero;
        }
        return anchor.Origin.Unrotate(applied);
    }

    // Idle Bobbing: the height change for this frame (0 while it is stopped). Flight Mode bobs whenever Action is up;
    // the Space Drag modes wait until the play space and the driver offset have both been completely still for a moment.
    // The phase is kept between runs, so stopping mid-cycle never leaves more than the bobbing intensity of drift.
    // Soft start: a run's phase speed rises from 0 to full over FlightSteering.BobEaseSeconds (the height stays on the wave); a pause over BobRestartGapMs starts it again.
    // The phase runs 0..4 per full up and down, so it advances 4 / (bobbing time in seconds) per second.
    // On the paths the driver carries (BobPath) the step is only noted and 0 comes back: the tick's flush moves the play space through the driver's flight block (MainWindow.BobDriver.cs).
    private float IdleBobDelta(bool wanted, long now, bool requireStill = false, BobPath path = BobPath.None)
    {
        if (!wanted || space is null)
        {
            hoverTick = bobSample = 0;
            return 0;
        }
        if (hoverTick == 0 && requireStill)
        {
            var (translation, rotation) = rotationDriver.ReadUnfrozenOffset(); // walking while Freeze is on changes the offset: that is no movement of the play space
            var pose = space.AppliedPose(translation, rotation);
            float seconds = (now - bobSample) / 1000f;
            bool still = bobSample != 0 && seconds is > 0 and < .25f &&
                (Vector3.Distance(pose.Position, bobPose.Position) + .5f * (Vector3.Distance(pose.Rotate(Vector3.UnitX), bobPose.Rotate(Vector3.UnitX)) +
                    Vector3.Distance(pose.Rotate(Vector3.UnitZ), bobPose.Rotate(Vector3.UnitZ)))) / seconds < .02f;
            bobPose = pose;
            bobSample = now;
            if (!still) bobStillSince = now;
            if (now - bobStillSince < 300) return 0;
        }
        return BobOnDriver(path, AdvanceBob(now));
    }

    /// <summary>
    /// Whether Idle Bobbing runs in the Teleport tab (Single, Circle, Sweep, and Custom Patterns with a saved pattern picked) on an idle tick: Action is up and no
    /// pattern or smooth move plays. Not during the fall back to the floor after a gimmick. With Keep Space Drag active the idle step is Space Drag's, so its Lock height stops it there too.
    /// </summary>
    internal static bool TeleportBobs(TeleportMode mode, bool bobbing, bool returningToFloor, bool keepActive, bool lockHeight) =>
        bobbing && DashboardPanel.IsTeleportCategory(mode) && !returningToFloor && !(keepActive && lockHeight);

    private bool TeleportBobsNow(bool keepActive) => TeleportBobs(mode, BobbingNow, australianReturning || spidermanReturning, keepActive, SpaceDragLockHeightNow);

    /// <summary>Idle Bobbing for one idle tick in the Teleport tab without Keep Space Drag active: no gravity runs there, so the bob moves the play space directly.</summary>
    private void TeleportIdleBob(long now)
    {
        float bobDelta = IdleBobDelta(TeleportBobsNow(keepActive: false), now, requireStill: true, BobPath.Teleport);
        if (bobDelta != 0) space!.Drag(space.CurrentCalibration(), UpAxis * bobDelta);
    }

    /// <summary>Moves the bobbing phase on to <paramref name="now"/> and returns the height change since the last call.</summary>
    private float AdvanceBob(long now)
    {
        if (bobAmplitude < 0) bobAmplitude = bobbingIntensity;   // first run: no height to lose
        if (hoverTick == 0 || now - hoverTick > FlightSteering.BobRestartGapMs)
        {
            hoverTick = now;
            bobRunSeconds = 0;   // new run: this tick's step is 0
            if (hoverPhase == 0) bobAmplitude = bobbingIntensity;
            if (BobWorstCm > BigBobCm) StartBigBobRun(); else bobKnown = false;
        }
        float previous = FlightSteering.HoverOffset(hoverPhase, bobAmplitude);
        float dt = Math.Clamp((now - hoverTick) / 1000f, 0, .06f);
        float eased = FlightSteering.BobEasedTime(bobRunSeconds, dt);
        hoverPhase = (hoverPhase + eased * 40f / bobbingTimeTenths) % 4f;
        if (bobAmplitude != bobbingIntensity) EaseBobAmplitude(eased);
        bobRunSeconds = MathF.Min(bobRunSeconds + dt, FlightSteering.BobEaseSeconds);
        hoverTick = now;
        float wave = FlightSteering.HoverOffset(hoverPhase, bobAmplitude) - previous;
        if (BobWorstCm > BigBobCm) RememberBobStep(previous, wave); else bobKnown = false;
        return Up * wave;
    }

    /// <summary>
    /// How far the user has moved up (the height of <see cref="PlaySpace.Offset"/>): the play space's own offset plus what Flight Mode's motion added in the driver,
    /// which keeps it there instead of in the play space.
    /// </summary>
    private float OffsetY => space!.Offset.Y + FlightHeight;
    private float FlightHeight => space!.CurrentCalibration().Origin.Unrotate(rotationDriver.ReadFlightOffset()).Y;
    /// <summary>How high the driver's 3D Space Drag has lifted the user (the driver keeps that offset, <see cref="PlaySpace.Offset"/> does not hold it).</summary>
    private float DriverDragHeight
    {
        get
        {
            var (translation, rotation) = rotationDriver.ReadUnfrozenOffset(); // the driver's floor test leaves Freeze's share out
            var origin = space!.CurrentCalibration().Origin;
            if (vr?.RawHeadPose() is not { Tracked: true } head) return origin.Unrotate(translation).Y;
            return DriverHeight(origin, head.Matrix.Position, translation, rotation, floorBounce && !floorOffsetAuto ? floorOffsetCm / 100f : null);
        }
    }

    /// <summary>
    /// Exactly the driver's floor test (Driver.cpp): the head's moved height along the floor normal. With a manual bounce floor it is the height above the floor level less that floor;
    /// otherwise (no bounce, or Auto, which bounces where no bounce lands) how far the offset has lifted the head. <paramref name="seenHead"/> already has the driver's offset in it.
    /// </summary>
    internal static float DriverHeight(Matrix34 origin, Vector3 seenHead, Vector3 translation, Quaternion rotation, float? manualFloor)
    {
        var up = origin.Rotate(Vector3.UnitY);
        return manualFloor is float floor
            ? Vector3.Dot(up, seenHead - origin.Position) - floor
            : Vector3.Dot(up, seenHead - UnmovedHead(seenHead, translation, rotation));
    }

    internal const float SurfaceRiseSpeed = 1.5f;
    private void ApplySpaceDragGravity(bool applyGravity = true, float bobDelta = 0)
    {
        if (space is null) return;
        long now = AppClock.Ms;
        float seconds = Math.Clamp((now - gravityTick) / 1000f, 0, .06f);
        if (!spaceDragFalling || seconds == 0)
        {
            if (bobDelta != 0) space.Drag(space.CurrentCalibration(), UpAxis * bobDelta);
            return;
        }
        // On a wall or the floor (Spiderman mode) everything below that works along the way up runs in the user's frame, where the surface's normal is +Y and its plane is the floor.
        var frame = SpidermanFrame;
        float? surface = null; // the head's distance from the surface plane
        float standingHeight = 0; // the head's real height now: the distance from the plane where the feet are on it (sitting lowers it)
        if (frame is not null)
        {
            if (SpidermanViewNow() is not { } here) return;
            surface = spiderman.SurfaceDistance(spidermanWalls, here.Head);
            standingHeight = spiderman.RealHeadHeight(here);
        }
        gravityTick = now;

        bool fallback3D = mode == TeleportMode.SpaceDrag3D || mode == TeleportMode.Custom && editorDrag3D;
        bool flight = mode == TeleportMode.Flight;
        int linearResistance = mode == TeleportMode.Custom ? 100
            : flight ? flightResistance : fallback3D ? glideResistance : SpaceDragResistanceNow;
        int angularResistance = fallback3D && mode != TeleportMode.Custom ? spinResistance : linearResistance;
        var (linearTime, linearRemaining) = DragDecay(linearResistance, seconds, flight);
        var (angularTime, angularRemaining) = DragDecay(angularResistance, seconds, flight);
        if (frame is { } toUser) dragVelocity = Vector3.Transform(dragVelocity, toUser);
        Vector3 delta = dragVelocity * linearTime;
        float yaw = dragYawVelocity * angularTime;
        dragVelocity *= linearRemaining;
        dragYawVelocity *= angularRemaining;
        // The glide ends once it is too slow to see (like the driver's glide): no calibration write per tick for a speed that only underflows after minutes.
        if (dragVelocity.LengthSquared() < 1e-6f) dragVelocity = Vector3.Zero;
        if (Math.Abs(dragYawVelocity) < 1e-3f) dragYawVelocity = 0;
        float up = Up;
        float rest = (up < 0 ? australian.RestOffset : 0) + FloorRaiseNow; // a Reset Offset reset raises the rest height (0 with none picked, and with the flip gimmicks)
        float height = surface is float wallDistance ? wallDistance - standingHeight : OffsetY;
        // Upside down it is Australian mode's own gravity: Space Drag's can be 0 and the user still falls to the ceiling.
        int gravity = applyGravity && !australian.GravityDelayed(now) ? PullPercent(AustralianOn, australianGravity, flight ? flightGravity : fallback3D ? gravity3D : SpaceDragGravityNow) : 0;
        // Spiderman mode's gravity is its own (full) and pulls into the wall; while it turns or waits to bring the user down (or back to the floor) Space Drag's does not act either.
        if (frame is not null) gravity = applyGravity && !spiderman.Turning && !spiderman.GravityDelayed(now) ? SpidermanFlipper.GravityPercent : 0;
        else if (spiderman.Active || spiderman.GravityDelayed(now)) gravity = 0;
        bool bounceFloor = mode != TeleportMode.Flight && (fallback3D ? floorBounce : SpaceDragFloorBounceNow);
        bool bounceCeiling = mode != TeleportMode.Flight && !AustralianOn && !IsGimmickOn && (fallback3D ? ceilingBounce : SpaceDragCeilingBounceNow);
        bool lockHeight = mode != TeleportMode.Flight && !fallback3D && SpaceDragLockHeightNow && !(AustralianOn && australianGravity > 0) && !(frame is not null && gravity > 0);
        if (lockHeight) delta.Y = 0;
        else
        {
            // Upside down, the user's down is up in the play space the apps see: the acceleration (and the bounces below) point that way.
            float acceleration = -9.80665f * gravity / 100f;
            Fall(up, acceleration, seconds, ref delta.Y, ref verticalSpeed);
            if (bounceFloor || bounceCeiling)
                ApplySpaceDragBounce(space.CurrentCalibration().Origin, ref delta.Y, acceleration, linearResistance, bounceFloor, bounceCeiling,
                    fallback3D ? floorOffsetCm : spaceDragFloorOffsetCm, ceilingCm, surface, (fallback3D ? floorOffsetAuto : spaceDragFloorOffsetAuto) ? up * (height - rest) : null);

        }
        if (mode != TeleportMode.Flight && WallsBlock && vr!.RawHeadPose() is { Tracked: true } head)
        {
            Matrix34 origin = space.CurrentCalibration().Origin;
            Vector3 position = origin.Unrotate(head.Matrix.Position - origin.Position);
            foreach (var wall in walls)
            {
                float toward = Vector3.Dot(delta, wall.Normal);
                float distance = wall.Distance(position);
                if (toward >= 0 || distance + toward > 0) continue;
                delta -= 2 * (Math.Max(0, distance) + toward) * wall.Normal;
                float inward = Vector3.Dot(dragVelocity, wall.Normal);
                if (inward < 0) dragVelocity -= 2 * inward * wall.Normal;
            }
        }
        float fallBefore = verticalSpeed, riseBefore = dragVelocity.Y;
        dragVelocity.Y = SettleOnSurface(up, gravity, lockHeight, bounceFloor, seconds, height, rest, ref delta.Y, ref verticalSpeed, dragVelocity.Y, liftOut: frame is not null);
        if (flight && GlideInDriver)
        {
            bool landed = height - rest > .002f && (verticalSpeed != fallBefore || dragVelocity.Y != riseBefore);
            GlideInDriverStep(seconds, gravity, -9.80665f * gravity / 100f, linearResistance, angularResistance, rest, height, landed, bobDelta);
            return;
        }
        glideActive = false;
        delta.Y += bobDelta;
        if (frame is { } toWorld)
        {
            var back = Quaternion.Conjugate(toWorld);
            delta = Vector3.Transform(delta, back);
            dragVelocity = Vector3.Transform(dragVelocity, back);
        }
        if (delta != Vector3.Zero || yaw != 0) ApplyDragTurn(space.CurrentCalibration(), delta, yaw, dragYawPivot);
    }

    /// <summary>
    /// Flight Mode's glide after the release, in the driver: the app's model (the decaying velocity, the fall, the landing) goes on as before, but what moves the user is the driver,
    /// which is told where the glide starts and then decays the speed and the turn, falls under gravity and stops at the floor by itself on every pose. Only the hover bobbing,
    /// a few millimetres a tick, still moves the play space. The app keeps updating (a new epoch only when the motion changes: the glide starts, or the user lands).
    /// </summary>
    private void GlideInDriverStep(float seconds, int gravity, float acceleration, int linearResistance, int angularResistance, float rest, float height, bool landed, float bobDelta)
    {
        var origin = space!.CurrentCalibration().Origin;
        if (bobDelta != 0) space.Drag(space.CurrentCalibration(), new Vector3(0, bobDelta, 0));
        Vector3 seen = origin.Rotate(dragVelocity);
        bool moving = seen.LengthSquared() > 1e-6f || MathF.Abs(verticalSpeed) > 1e-3f || MathF.Abs(dragYawVelocity) > 1e-3f || gravity > 0 && height - rest > .001f;
        if (!moving)
        {
            StopDriverFlight();
            glideActive = false;
            flightMotionKind = 0;
            glideEnded = true; // the driver's glide is over: an idle bob may take the flight block
            return;
        }
        glideEnded = false;
        YieldBob(); // the glide below writes the flight block this tick
        static float Damping(int resistance) => resistance > 0 ? -MathF.Log(MathF.Max(.001f, 1 - resistance / 100f)) : 0;
        if (!glideActive || landed || NewDriverMotion(2)) flightEpoch++;
        flightMotionKind = 2;
        glideActive = true;
        Vector3 up = origin.Rotate(Vector3.UnitY);
        rotationDriver.SetFlight(new RotationDriver.FlightMotion(seen, dragYawVelocity, up, flightPivotIndex, flightEpoch, TargetSpeed: 0, Decay: Damping(linearResistance),
            TurnDecay: Damping(angularResistance), Fall: verticalSpeed, Gravity: gravity > 0 ? acceleration : 0, Floor: gravity > 0, FloorAxis: up, FloorLimit: rest - space.Offset.Y));
        if (DebugLog.Enabled)
            LogFlightTick("glide", seconds, dragVelocity.Length(), true, seen, false, rotationDriver.ReadOffset(out bool consistent).Rotation, consistent,
                $"fall {verticalSpeed:0.00}, gravity {(gravity > 0 ? acceleration : 0):0.00}, height {height - rest:0.000}, landed {landed}");
    }

    /// <summary>The gravity percentage in effect: Australian mode's own while it has the world upside down, otherwise the mode's.</summary>
    internal static int PullPercent(bool australianOn, int australianGravity, int modeGravity) => australianOn ? australianGravity : modeGravity;

    /// <summary>One step of gravity: <paramref name="up"/> is -1 upside down, where the pull (and the speed it builds) is turned over.</summary>
    internal static void Fall(float up, float acceleration, float seconds, ref float deltaY, ref float verticalSpeed)
    {
        deltaY += (verticalSpeed + .5f * up * acceleration * seconds) * seconds;
        verticalSpeed += up * acceleration * seconds;
    }

    /// <summary>
    /// Keeps a gravity fall at the resting play space height (upside down: where the user stands on the ceiling plane) and absorbs all vertical
    /// momentum there. Starting sunk into the surface the user rises out of it at a steady pace. Returns the new vertical drag velocity.
    /// </summary>
    internal static float SettleOnSurface(float up, int gravity, bool lockHeight, bool bounceFloor, float seconds, float offsetY, float rest,
        ref float deltaY, ref float verticalSpeed, float dragVelocityY, bool liftOut = false)
    {
        if (liftOut && !bounceFloor && !lockHeight && gravity > 0 && offsetY < rest - .002f)
        {
            // On a wall (the floor is the wall plane): a head closer to it than a standing user is, is lifted out at a steady pace.
            deltaY = Math.Min(rest - offsetY, SurfaceRiseSpeed * seconds);
            verticalSpeed = 0;
            return 0;
        }
        if (up < 0 && !lockHeight && gravity > 0 && offsetY > rest)
        {
            // Sunk into the surface (the head was higher than the ceiling plane lets a standing user be): rise out of it at a steady pace.
            deltaY = -Math.Min(offsetY - rest, SurfaceRiseSpeed * seconds);
            verticalSpeed = 0;
            return 0;
        }
        if (!lockHeight && !bounceFloor && gravity > 0 && up * deltaY <= 0)
        {
            // Keep the gravity landing at the resting play-space height and absorb all vertical momentum.
            float dropRemaining = Math.Max(0, up * (offsetY - rest));
            if (-up * deltaY >= dropRemaining)
            {
                deltaY = -up * dropRemaining;
                verticalSpeed = 0;
                return 0;
            }
        }
        return dragVelocityY;
    }

    private static (float TravelTime, float Remaining) DragDecay(int resistance, float seconds, bool flight = false, int brake = 0)
    {
        if (resistance == 100 && !flight) return (0, 0);
        if (resistance == 0 && brake == 0) return (seconds, 1);
        float damping = -MathF.Log(Math.Max(.001f, 1 - resistance / 100f)) + brake * .12f;
        float remaining = MathF.Exp(-damping * seconds);
        return ((1 - remaining) / damping, remaining);
    }
    /// <summary>
    /// Bounces the fall at the floor or the ceiling. The floor test measures the head against <paramref name="floorCm"/>, or with <paramref name="feetHeight"/> (Floor offset Auto: the
    /// feet's height above the real floor, it moves by exactly up * movement) the feet against 0, whatever the head height. The ceiling test always measures the head.
    /// </summary>
    private void ApplySpaceDragBounce(Matrix34 origin, ref float movement, float acceleration, int resistance, bool bounceFloor, bool bounceCeiling, int floorCm, int ceilingHeightCm, float? surfaceHeight = null, float? feetHeight = null)
    {
        if (movement == 0) return;
        // Upside down the user's height is measured down from the ceiling plane they stand on, and their movement and speed are turned over.
        float up = Up;
        float headHeight = 0;
        if (bounceHeadForTest is float fakeHead) headHeight = fakeHead;
        else if (vr?.RawHeadPose() is { Tracked: true } head)
        {
            headHeight = surfaceHeight ?? origin.Unrotate(head.Matrix.Position - origin.Position).Y;
            if (up < 0 && surfaceHeight is null) headHeight = ceilingCm / 100f - headHeight;
        }
        else if (feetHeight is null) return;
        else bounceCeiling = false;
        // The head height here is measured in the shown frame, which already holds a Reset Offset raise: the fixed floor and the ceiling move up with it (0 with none picked, and with the flip gimmicks).
        float raise = FloorRaiseNow;
        float reflection = BounceStep(up, ref movement, up * (verticalSpeed + dragVelocity.Y), acceleration, resistance, bounceFloor, bounceCeiling,
            headHeight, feetHeight ?? headHeight, feetHeight is null ? floorCm / 100f + raise : 0, ceilingHeightCm / 100f + (ceilingHeightCm > 0 ? raise : 0));
        verticalSpeed *= reflection;
        dragVelocity.Y *= reflection;
    }

    /// <summary>
    /// One bounce test without VR: <paramref name="movement"/> is cut at the floor or ceiling when it would cross it, and the returned factor is what the vertical speeds are multiplied by
    /// (1 = no bounce). <paramref name="floorHeight"/> against <paramref name="floorLimit"/> is the floor test (the feet against 0 with Floor offset Auto, else the head against the
    /// offset), <paramref name="headHeight"/> against <paramref name="ceilingLimit"/> the ceiling test. <paramref name="rawSpeed"/> is the vertical speed before the up turn.
    /// </summary>
    internal static float BounceStep(float up, ref float movement, float rawSpeed, float acceleration, int resistance, bool bounceFloor, bool bounceCeiling,
        float headHeight, float floorHeight, float floorLimit, float ceilingLimit)
    {
        float step = up * movement;
        bool towardFloor = step < 0;
        float height = towardFloor ? floorHeight : headHeight;
        float threshold = towardFloor ? floorLimit : ceilingLimit;
        bool enabled = towardFloor ? bounceFloor : bounceCeiling;
        float nextHeight = height + step;
        if (movement == 0 || !enabled || (towardFloor ? nextHeight > threshold : nextHeight < threshold)) return 1;

        step = towardFloor ? Math.Min(0, threshold - height) : Math.Max(0, threshold - height);
        movement = up * step;
        float speed = up * rawSpeed;
        // Remove the speed gained below the floor or above the ceiling this frame.
        float excess = Math.Max(0, 2 * acceleration * (nextHeight - threshold));
        float impactSpeed = MathF.Sqrt(Math.Max(0, speed * speed - excess));
        bool approaching = towardFloor ? speed < 0 : speed > 0;
        if (!approaching) return 1;
        float minimumImpact = resistance == 0 ? .001f : .12f;
        float restitution = resistance == 0 ? 1f : .95f;
        return impactSpeed > minimumImpact ? -restitution * impactSpeed / Math.Abs(speed) : 0;
    }
    private static Vector3 RoundPose(Vector3 value, int decimals) =>
        new(MathF.Round(value.X, decimals), MathF.Round(value.Y, decimals), MathF.Round(value.Z, decimals));
}
