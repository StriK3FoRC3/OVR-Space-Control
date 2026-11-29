// Main window: Space Drag and 3D drag, wall placement, momentum, gravity and bounce.
using System.Numerics;

internal sealed partial class MainWindow : Form
{
    private void UpdateWallPlacement(ulong origin, bool place)
    {
        var (head, controller) = vr!.Poses(origin, allowAnyAimSource: true);
        var aim = head.Tracked && controller.Tracked ? PlaySpace.Aim(head.Matrix, controller.Matrix, true) : null;
        Vector3 normal = controller.Matrix.Forward with { Y = 0 };
        bool stableHeading = normal.LengthSquared() >= .01f;
        bool valid = aim is { CanTeleport: true, FloorPoint: not null } && stableHeading;
        if (aim.HasValue) vr.Preview(aim.Value with { CanTeleport = valid }, head.Matrix.Position);
        else vr.Preview(null);

        DragWall? preview = null;
        if (!stableHeading)
        {
            Vector3 right = controller.Matrix.Rotate(Vector3.UnitX) with { Y = 0 };
            normal = Vector3.Cross(Vector3.UnitY, right);
        }
        // A controller pointing straight up or down with its side vertical gives no usable wall direction.
        if (head.Tracked && controller.Tracked && normal.LengthSquared() > 1e-6f)
        {
            normal = Vector3.Normalize(normal);
            Vector3 target = aim?.FloorPoint ?? controller.Matrix.Position + normal * 3f;
            Vector3 center = target with { Y = 4f };
            if (Vector3.Dot(head.Matrix.Position - center, normal) < 0) normal = -normal;
            preview = new DragWall(center, normal);
        }
        vr.ShowWalls(walls, 1, preview);
        if (!place) return;

        if (!valid || preview is not DragWall wallToPlace)
        {
            ready = status = "Aim the laser at the floor to place a wall.";
            return;
        }

        if (walls.Any(wall => Vector3.Dot(wall.Normal, wallToPlace.Normal) > .995f && MathF.Abs(wall.Distance(wallToPlace.Center)) < .05f))
        {
            ready = status = "That wall is already placed.";
            return;
        }

        walls.Add(wallToPlace);
        vr.ShowWalls(walls, 1);
        if (walls.Count == 4)
        {
            placingWalls = false;
            HideTarget();
            wallFadeUntil = Environment.TickCount64 + 500;
        }
        ready = status = walls.Count == 4 ? "Four walls placed." : $"Wall {walls.Count} of 4 placed.";
    }
    private void ReleaseSpaceDrag()
    {
        if (!rotationDriver.Holding) return;
        rotationDriver.Finish(false, mode == TeleportMode.Custom ? 100 : glideResistance,
            mode == TeleportMode.Custom ? 100 : spinResistance,
            space?.CurrentCalibration().Origin, floorOffsetCm / 100f, gravity3D, floorBounce, ceilingBounce && !AustralianOn ? ceilingCm / 100f : 0, walls.Count == 4 ? walls : null);
    }

    private void UpdateControllerTurn(ulong origin, bool release)
    {
        if (rotationDriver.Ready && !drag.HasValue && (!spaceDragFalling || origin != 0 && !release && BrakeStrengthForMode == 100))
        {
            spaceDragFalling = false;
            if (release) { ReleaseSpaceDrag(); ready = status = "Released. Reset resets."; }
            else if (origin != 0) { rotationDriver.Hold(vr!.ControllerIndex(origin), turnDragSteps, (int)(4 * turnStrength), vr.RotationPivotIndex(rotationPivot), BrakeStrengthForMode); status = "3D Space Drag active."; }
            else ReleaseSpaceDrag();
            // The driver glides and falls on its own; bobbing moves the play space and waits until that offset stops changing.
            float bobDelta = IdleBobDelta(!release && origin == 0 && drag3DBobbing && mode == TeleportMode.ControllerTurn, Environment.TickCount64, requireStill: true);
            if (bobDelta != 0) space!.Drag(space.CurrentCalibration(), new Vector3(0, bobDelta, 0));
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

    private void UpdateDrag(ulong origin, bool release)
    {
        bool fallback3D = mode == TeleportMode.ControllerTurn || mode == TeleportMode.Custom && editorDrag3D;
        bool regularDrag = mode == TeleportMode.SpaceDrag || BackgroundDragEnabled || fallback3D;
        var controls = fallback3D ? new DragControls(turnDragSteps * .25m) { AccelerationStrength = turnStrength } : dragSettings;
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
                if (!spaceDragFalling || Environment.TickCount64 - drag.Value.At > 120)
                {
                    dragVelocity = Vector3.Zero;
                    dragYawVelocity = 0;
                }
                if (spaceDragFalling) dragVelocity += space!.CurrentCalibration().Origin.Unrotate(previousMomentum);
                previousMomentum = Vector3.Zero;
                verticalSpeed = 0;
                gravityTick = Environment.TickCount64;
            }
            float bobDelta = IdleBobDelta(!release && BobbingForMode &&
                (mode == TeleportMode.SpaceDrag && !spaceDragLockHeight || mode == TeleportMode.ControllerTurn) && (hoverTick != 0 || !AustralianSettling), Environment.TickCount64, requireStill: true);
            ApplySpaceDragGravity(applyGravity: hoverTick == 0, bobDelta: bobDelta);
            drag = null;
            status = ready;
            return;
        }

        hoverTick = bobSample = 0;
        var (_, controller) = vr!.Poses(origin, raw: true);
        if (!controller.Tracked)
        {
            CancelAction();
            ready = status = "Space Drag stopped. Controller tracking was lost.";
            return;
        }

        Vector3 position = controller.Matrix.Position;
        long now = Environment.TickCount64;
        float heading = PlaySpace.Heading(controller.Matrix);
        if (!drag.HasValue)
        {
            previousMomentum = regularDrag ? CaptureMomentum(space!.CurrentCalibration().Origin) : Vector3.Zero;
            if (!fallback3D && spaceDragLockHeight)
            {
                var originTransform = space!.CurrentCalibration().Origin;
                var flat = originTransform.Unrotate(previousMomentum) with { Y = 0 };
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
        if (fallback3D || regularDrag && spaceDragRotate)
        {
            float yaw = MathF.IEEERemainder(heading - dragHeading, 2 * MathF.PI);
            var anchor = space!.CurrentCalibration();
            float seconds = Math.Max(.001f, (now - current.At) / 1000f);
            Vector3 delta = controls.Scale(anchor.Origin.Unrotate(current.Previous - position), seconds);
            if (!fallback3D && spaceDragLockHeight) delta.Y = 0;
            dragVelocity = Vector3.Lerp(dragVelocity, delta / seconds, 1 - MathF.Exp(-seconds / .035f));
            if (MathF.Abs(yaw) < .0001f) yaw = 0;
            float blend = 1 - MathF.Exp(-seconds / .035f);
            dragYawVelocity += (yaw / seconds - dragYawVelocity) * blend;
            uint pivotIndex = vr.RotationPivotIndex(rotationPivot);
            var pivotPose = pivotIndex == vr.ControllerIndex(origin) ? controller : vr.RawDevicePose(pivotIndex);
            dragYawPivot = pivotPose.Tracked ? pivotPose.Matrix.Position : position;
            if (delta != Vector3.Zero || yaw != 0 || dragTranslationRemainder != Vector3.Zero)
            {
                space.Drag(anchor, SmoothDragTranslation(anchor, delta, seconds), yaw, dragYawPivot);
                dragVelocity = space.CurrentCalibration().Origin.Unrotate(anchor.Origin.Rotate(dragVelocity));
                dragHeading = heading;
            }
            drag = (current.Anchor, position, Vector3.Zero, now);
        }
        else if (current.Previous != position || dragTranslationRemainder != Vector3.Zero)
        {
            Vector3 movement = current.Anchor.Origin.Unrotate(current.Previous - position);
            float seconds = Math.Max(.001f, (now - current.At) / 1000f);
            Vector3 delta = controls.Scale(movement, seconds);
            if ((mode == TeleportMode.Custom && lockDragHeight) || (regularDrag && !fallback3D && spaceDragLockHeight)) delta.Y = 0;
            dragVelocity = Vector3.Lerp(dragVelocity, delta / seconds, 1 - MathF.Exp(-seconds / .035f));
            Vector3 total = current.Movement + SmoothDragTranslation(current.Anchor, delta, seconds);
            space!.Drag(current.Anchor, total);
            drag = (current.Anchor, position, total, now);
        }
        else if (coastingDuringDrag) drag = (current.Anchor, position, current.Movement, now);
        status = "Space Drag active. Release to let go.";
    }

    private Vector3 CaptureMomentum(Matrix34 origin) =>
        BrakeStrengthForMode < 100 && spaceDragFalling
            ? origin.Rotate(dragVelocity + Vector3.UnitY * verticalSpeed) : Vector3.Zero;

    private Vector3 BrakePreviousMomentum(Matrix34 origin, float seconds)
    {
        if (previousMomentum == Vector3.Zero || seconds <= 0) return Vector3.Zero;
        var (travelTime, remaining) = DragDecay(0, seconds, brake: BrakeStrengthForMode);
        Vector3 movement = origin.Unrotate(previousMomentum * travelTime);
        previousMomentum *= remaining;
        if (BrakeStrengthForMode > 0 && previousMomentum.LengthSquared() <= .0004f) previousMomentum = Vector3.Zero;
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

    // Idle hover bobbing: the height change for this frame (0 while it is stopped). Flight Mode bobs whenever Action is up;
    // the Space Drag modes wait until the play space and the driver offset have both been completely still for a moment.
    // The phase is kept between runs, so stopping mid-cycle never leaves more than the bobbing intensity of drift.
    private float IdleBobDelta(bool wanted, long now, bool requireStill = false)
    {
        if (!wanted || space is null)
        {
            hoverTick = bobSample = 0;
            return 0;
        }
        if (hoverTick == 0 && requireStill)
        {
            var (translation, rotation) = rotationDriver.ReadOffset();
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
        float previous = FlightSteering.HoverOffset(hoverPhase, BobbingIntensityForMode);
        if (hoverTick == 0) hoverTick = now;
        hoverPhase = (hoverPhase + Math.Clamp((now - hoverTick) / 1000f, 0, .06f)) % 4f;
        hoverTick = now;
        return Up * (FlightSteering.HoverOffset(hoverPhase, BobbingIntensityForMode) - previous);
    }

    private const float SurfaceRiseSpeed = 1.5f;
    private void ApplySpaceDragGravity(bool applyGravity = true, float bobDelta = 0)
    {
        if (space is null) return;
        long now = Environment.TickCount64;
        float seconds = Math.Clamp((now - gravityTick) / 1000f, 0, .06f);
        if (!spaceDragFalling || seconds == 0)
        {
            if (bobDelta != 0) space.Drag(space.CurrentCalibration(), new Vector3(0, bobDelta, 0));
            return;
        }
        gravityTick = now;

        bool fallback3D = mode == TeleportMode.ControllerTurn || mode == TeleportMode.Custom && editorDrag3D;
        bool flight = mode == TeleportMode.Fly;
        int linearResistance = mode == TeleportMode.Custom ? 100
            : flight ? flightResistance : fallback3D ? glideResistance : spaceDragResistance;
        int angularResistance = fallback3D && mode != TeleportMode.Custom ? spinResistance : linearResistance;
        var (linearTime, linearRemaining) = DragDecay(linearResistance, seconds, flight);
        var (angularTime, angularRemaining) = DragDecay(angularResistance, seconds, flight);
        Vector3 delta = dragVelocity * linearTime;
        float yaw = dragYawVelocity * angularTime;
        dragVelocity *= linearRemaining;
        dragYawVelocity *= angularRemaining;
        float up = Up;
        // Upside down it is Australian mode's own gravity: Space Drag's can be 0 and the user still falls to the ceiling.
        int gravity = applyGravity && !australian.GravityDelayed(now) ? PullPercent(AustralianOn, australianGravity, flight ? flightGravity : fallback3D ? gravity3D : spaceDragGravity) : 0;
        bool bounceFloor = mode != TeleportMode.Fly && (fallback3D ? floorBounce : spaceDragFloorBounce);
        bool bounceCeiling = mode != TeleportMode.Fly && !AustralianOn && (fallback3D ? ceilingBounce : spaceDragCeilingBounce);
        bool lockHeight = mode != TeleportMode.Fly && !fallback3D && spaceDragLockHeight && !(AustralianOn && australianGravity > 0);
        if (lockHeight) delta.Y = 0;
        else
        {
            // Upside down, the user's down is up in the play space the apps see: the acceleration (and the bounces below) point that way.
            float acceleration = -9.80665f * gravity / 100f;
            Fall(up, acceleration, seconds, ref delta.Y, ref verticalSpeed);
            if (bounceFloor || bounceCeiling)
                ApplySpaceDragBounce(space.CurrentCalibration().Origin, ref delta.Y, acceleration, linearResistance, bounceFloor, bounceCeiling,
                    fallback3D ? floorOffsetCm : spaceDragFloorOffsetCm, fallback3D ? ceilingCm : spaceDragCeilingCm);

        }
        if (mode != TeleportMode.Fly && walls.Count == 4 && vr!.RawHeadPose() is { Tracked: true } head)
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
        float rest = up < 0 ? australian.RestOffset : 0;
        dragVelocity.Y = SettleOnSurface(up, gravity, lockHeight, bounceFloor, seconds, space.Offset.Y, rest, ref delta.Y, ref verticalSpeed, dragVelocity.Y);
        delta.Y += bobDelta;
        if (delta != Vector3.Zero || yaw != 0) space.Drag(space.CurrentCalibration(), delta, yaw, dragYawPivot);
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
        ref float deltaY, ref float verticalSpeed, float dragVelocityY)
    {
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
    private void ApplySpaceDragBounce(Matrix34 origin, ref float movement, float acceleration, int resistance, bool bounceFloor, bool bounceCeiling, int floorCm, int ceilingHeightCm)
    {
        if (movement == 0 || vr is null) return;
        var head = vr.RawHeadPose();
        if (!head.Tracked) return;

        // Upside down the user's height is measured down from the ceiling plane they stand on, and their movement and speed are turned over.
        float up = Up;
        float height = origin.Unrotate(head.Matrix.Position - origin.Position).Y;
        if (up < 0) height = australianCeilingCm / 100f - height;
        float step = up * movement;
        bool towardFloor = step < 0;
        float threshold = towardFloor ? floorCm / 100f : ceilingHeightCm / 100f;
        bool enabled = step < 0 ? bounceFloor : bounceCeiling;
        float nextHeight = height + step;
        if (!enabled || (step < 0 ? nextHeight > threshold : nextHeight < threshold)) return;

        step = towardFloor ? Math.Min(0, threshold - height) : Math.Max(0, threshold - height);
        movement = up * step;
        float speed = up * (verticalSpeed + dragVelocity.Y);
        // Remove the speed gained below the floor or above the ceiling this frame.
        float excess = Math.Max(0, 2 * acceleration * (nextHeight - threshold));
        float impactSpeed = MathF.Sqrt(Math.Max(0, speed * speed - excess));
        bool approaching = towardFloor ? speed < 0 : speed > 0;
        if (!approaching) return;
        float minimumImpact = resistance == 0 ? .001f : .12f;
        float restitution = resistance == 0 ? 1f : .95f;
        float reflection = impactSpeed > minimumImpact ? -restitution * impactSpeed / Math.Abs(speed) : 0;
        verticalSpeed *= reflection;
        dragVelocity.Y *= reflection;
    }
    private static Vector3 RoundPose(Vector3 value, int decimals) =>
        new(MathF.Round(value.X, decimals), MathF.Round(value.Y, decimals), MathF.Round(value.Z, decimals));
}
