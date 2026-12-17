// Main window: flight (UpdateFly).
using System.Numerics;

internal sealed partial class MainWindow : Form
{
    /// <summary>How far the driver has turned the tracked space since this flight began, in the frame the apps see (its turn sits under the flip's).</summary>
    private Quaternion DriverTurnSinceStart()
    {
        var flip = rotationDriver.ReadFlip().Rotation;
        var turn = Quaternion.Normalize(rotationDriver.ReadOffset().Rotation) * Quaternion.Conjugate(flightStartTurn);
        return flip * turn * Quaternion.Conjugate(flip);
    }

    /// <summary>Whether the driver starts a new motion (the app's numbers load its speed, turn and fall again) rather than carrying on with the one it has: when the kind of motion changes.</summary>
    private bool NewDriverMotion(int kind)
    {
        bool changed = kind != flightMotionKind;
        flightMotionKind = kind;
        return changed;
    }

    /// <summary>The post-release glide of Flight Mode runs in the driver (decay, gravity and landing included) when it supports that; otherwise the app steps the play space.</summary>
    private bool GlideInDriver => mode == TeleportMode.Flight && rotationDriver.Ready && rotationDriver.SupportsFlightGlide && Up > 0;

    /// <summary>
    /// One line per flight or glide tick (Settings > Debug, logs\debug.log next to the app, area "Flight"): what was sent to the driver, which path moved this tick, what was read back
    /// and what the driver's counters did since the last line, to find out why steering or the view misbehaves.
    /// </summary>
    private void LogFlightTick(string phase, float seconds, float speed, bool inDriver, Vector3 sent, bool plane3D, Quaternion orientation, bool offsetConsistent, string extra)
    {
        var offset = rotationDriver.ReadFlightOffset();
        long tick = AppClock.Ms;
        var diag = rotationDriver.ReadDiagnostics();
        if (tick - flightLogAt > 500) flightLogPrevious = null;
        flightLogAt = tick;
        string counters = "counters n/a";
        if (diag is { } d)
        {
            var p = flightLogPrevious ?? d;
            counters = $"hmdPoses +{d.HmdPoseUpdates - p.HmdPoseUpdates}, submits +{d.DisplaySubmits - p.DisplaySubmits}, matched +{d.DisplayMatched - p.DisplayMatched}, corrected +{d.DisplayCorrected - p.DisplayCorrected}";
            flightLogPrevious = d;
        }
        DebugLog.Write("Flight", string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{phase} dt {seconds * 1000:0.0} ms, speed {speed:0.00}, moved by {(inDriver ? "driver" : "space.Drag")}, sent ({sent.X:0.00}, {sent.Y:0.00}, {sent.Z:0.00}), turn {dragYawVelocity:0.000}, {extra}, " +
            $"plane3D {plane3D}, ready {rotationDriver.Ready} (display frame {(rotationDriver.DisplayFrameAgeMs is long age ? age + " ms" : "never")} ago), {counters}, command {rotationDriver.Command}, epoch {flightEpoch}, " +
            $"offset rot ({orientation.X:0.0000}, {orientation.Y:0.0000}, {orientation.Z:0.0000}, {orientation.W:0.0000}) read ok {offsetConsistent} (failed {rotationDriver.OffsetReadFailures} of {rotationDriver.OffsetReads}), " +
            $"flight offset ({offset.X:0.00}, {offset.Y:0.00}, {offset.Z:0.00})"));
    }

    private void UpdateFly(ulong origin, bool release, long now)
    {
        if (release || origin == 0)
        {
            // 3D Flight: on release the turn keeps its momentum and fades with the same Movement resistance as the
            // glide (the driver only coasts rotation here; Flight Mode moves the play space itself). Cancelling stops it.
            if (flight3D) rotationDriver.Finish(false, spinResistance: release ? flightResistance : 100);
            if (flyStarted != 0)
            {
                flyStarted = 0;
                vr?.ShowDirectionLine(null);
                flightResumeWeight = 0;
                spaceDragFalling = release;
                hoverTick = 0;
                if (!release)
                {
                    dragVelocity = Vector3.Zero;
                    dragYawVelocity = 0;
                }
                verticalSpeed = 0;
                // The driver flew up to this very moment; the app's own flight has only covered what it stepped by its last tick.
                gravityTick = flightInDriver ? now : flySample;
                flightInDriver = false;
                glideEnded = false; // a new release: its glide runs in the driver until GlideInDriverStep sees it stop
                ready = "Flight released.";
            }
            // Bobbing runs whenever Action is not held (also at startup and after a mode or setting change), not just after a release.
            float bobDelta = IdleBobDelta(BobbingNow, now, path: BobPath.Flight);
            status = hoverTick != 0 ? "Hovering. Hold Action to fly." : ready;
            ApplySpaceDragGravity(applyGravity: hoverTick == 0, bobDelta: bobDelta);
            // The glide of a released flight runs in the driver (ApplySpaceDragGravity stops it when it is over); in every other case the driver's flight motion ends here.
            if (!(spaceDragFalling && GlideInDriver))
            {
                StopDriverFlight();
                glideActive = false;
            }
            return;
        }

        var anchor = space!.CurrentCalibration();
        var directionPose = vr!.FlightDirectionPose(flyDirection);
        if (!directionPose.Tracked)
        {
            CancelAction();
            status = flyDirection == DragPivot.Headset ? "Headset is not tracked." : "Fly controller tip pose unavailable. Check tracking and the Aim binding.";
            return;
        }

        bool plane3D = flight3D && !directFlight && rotationDriver.Ready;
        bool pointSteering = directFlight || plane3D;
        // The driver moves and turns the space on every pose, with its own clock (the app's tick is too coarse for fast flight); an old driver leaves it to the app.
        bool driverFlight = rotationDriver.Ready && rotationDriver.SupportsFlight;
        // A real flight owns the flight block from here: the bob lets go without a write of its own (the flight's SetFlight below is this tick's one write; with no driver flight the bob is stopped).
        ReleaseBob(stop: !driverFlight);
        bool starting = flyStarted == 0;
        // What the driver's turn did to the poses the app reads since the flight began: the controller's own tilt and heading are measured without it, and the neutral axis turns with it.
        Quaternion flightTurn = driverFlight && !starting && !(flight3D && rotationDriver.Ready) ? DriverTurnSinceStart() : Quaternion.Identity;
        Quaternion untwist = Quaternion.Conjugate(flightTurn);
        uint flightController = vr.ControllerIndex(origin);
        var controller = vr.RawDevicePose(flightController);
        if (flight3D && rotationDriver.Ready && controller.Tracked)
            rotationDriver.Hold(flightController, 4, 0, vr.RotationPivotIndex(rotationPivot), 100, rotationOnly: true, planeSteering: plane3D, smoothing: flyRotationSmoothing);
        else if (flight3D)
            rotationDriver.Finish(false);
        var head = flyDirection == DragPivot.Headset ? directionPose : vr.RawHeadPose();
        var targetForward = Vector3.Normalize(flyDirection == DragPivot.Headset
            ? directionPose.Matrix.Forward
            : FlightSteering.ControllerDirection(directionPose.Matrix, flyPitchOffset, flyYawOffset));
        float heading = controller.Tracked ? PlaySpace.Heading(FlightSteering.Turned(controller.Matrix, untwist)) : flyHeading;
        bool offsetConsistent = true;
        var orientation = Quaternion.Identity;
        if (plane3D)
        {
            orientation = Quaternion.Normalize(rotationDriver.ReadOffset(out offsetConsistent).Rotation);
            if (flyStarted == 0 || planeForwardAtNeutral == Vector3.Zero)
                planeForwardAtNeutral = Vector3.Transform(targetForward, Quaternion.Conjugate(orientation));
            targetForward = Vector3.Transform(planeForwardAtNeutral, orientation);
        }
        else planeForwardAtNeutral = Vector3.Zero;
        if (flyStarted == 0)
        {
            Vector3 glideVelocity = dragVelocity + Vector3.UnitY * verticalSpeed;
            flightResumeVelocity = anchor.Origin.Rotate(glideVelocity);
            flightResumeWeight = spaceDragFalling && glideVelocity.LengthSquared() > .0004f ? 1f : 0f;
            float glideSpeed = flightResumeVelocity.Length();
            flyEntrySpeed = flightResumeWeight > 0 ? glideSpeed : (float)flySpeed;
            // From rest the speed ramps from 0 to the starting speed over a fixed second; resuming a glide starts from the
            // glide speed (and ramps back up to the starting speed if the glide has slowed below it).
            // With Added accel. above 0 flight starts at the starting speed at once (as originally), then keeps speeding up.
            flyNormalSpeed = flySpeedNow = flightResumeWeight > 0 ? glideSpeed : flyAcceleration > 0 ? (float)flySpeed : 0;
            flyBoostHeld = false;
            flyStarted = now;
            flightStartTurn = Quaternion.Normalize(rotationDriver.ReadOffset().Rotation);
            // The last glide update already covered movement up to gravityTick.
            flySample = spaceDragFalling && gravityTick != 0 ? gravityTick : now;
            hoverTick = 0;
            float neutralHeading = PlaySpace.Heading(head.Tracked ? head.Matrix : directionPose.Matrix);
            flyNeutralForward = Vector3.Transform(-Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, neutralHeading));
            flyForward = targetForward;
            flyTurnRate = 0;
            flyClimb = Math.Clamp(MathF.Asin(Math.Clamp(targetForward.Y, -1, 1)), -FlightSteering.MaxClimb, FlightSteering.MaxClimb);
            flyTiltStart = null;
            flyTurnTracked = false;
            spaceDragFalling = false;
            verticalSpeed = dragYawVelocity = 0;
            dragVelocity = Vector3.Zero;
        }

        float seconds = Math.Clamp((now - flySample) / 1000f, 0, .06f);
        flySample = now;
        float blend = FlightSteering.Blend(flyRotationSmoothing, seconds);
        flyForward = FlightSteering.SmoothDirection(flyForward, targetForward, blend);
        Vector3 rawDirection = flyForward;
        if (!pointSteering)
        {
            // Turning is like 3D Flight: the Action controller's yaw from its starting orientation sets a turn rate (a steady
            // tilt keeps turning, its starting angle flies straight). Climbing is direct: the flight path pitch is the aim's
            // current pitch (with the pitch offset). The view only ever yaws; the neutral axis stays fixed while
            // the play space turns around it.
            float turnTarget = 0;
            if (controller.Tracked)
            {
                var tilt = FlightSteering.Orientation(FlightSteering.Turned(controller.Matrix, untwist));
                flyTiltStart ??= tilt;
                turnTarget = FlightSteering.TurnRate(flyTiltStart.Value, tilt);
            }
            flyTurnRate += (turnTarget - flyTurnRate) * blend;
            // Climb follows the aim's pitch directly, through the same Rotation smoothing blend (none at 0).
            float climbTarget = Math.Clamp(MathF.Asin(Math.Clamp(targetForward.Y, -1, 1)), -FlightSteering.MaxClimb, FlightSteering.MaxClimb);
            flyClimb += (climbTarget - flyClimb) * blend;
            rawDirection = Vector3.Transform(flyNeutralForward, flightTurn) * MathF.Cos(flyClimb) + Vector3.UnitY * MathF.Sin(flyClimb);
        }
        // One integrated speed. Below the starting speed the normal speed ramps up over a fixed second (from 0 to the
        // starting speed); above it, it climbs at the Acceleration setting toward the top speed (no limit when Off).
        // Boost raises the target by the boost speed (above the top speed; when Off, above the normal speed at the moment it
        // was pressed) and the speed ramps to it at 5x the acceleration. Speed above the target fades with Movement
        // resistance, like a glide. With 0 acceleration boost ramps in over a fixed second.
        float acceleration = (float)flyAcceleration, boost = (float)flyBoostSpeed, startSpeed = (float)flySpeed;
        float normalCap = flyTopSpeed > 0 ? Math.Max((float)flyTopSpeed, flyEntrySpeed) : float.PositiveInfinity;
        bool boosting = boost > 0 && vr.BoostHeld();
        if (acceleration == 0 && flyNormalSpeed < startSpeed) flyNormalSpeed = Math.Min(startSpeed, flyNormalSpeed + startSpeed * seconds);
        else if (acceleration > 0) flyNormalSpeed = Math.Min(normalCap, flyNormalSpeed + acceleration * seconds);
        if (boosting && !flyBoostHeld) flyBoostGoal = flyNormalSpeed + boost;
        flyBoostHeld = boosting;
        float targetSpeed = !boosting ? flyNormalSpeed
            : flyTopSpeed > 0 && acceleration > 0 ? normalCap + boost
            : Math.Max(flyNormalSpeed, flyBoostGoal);
        // Above the target the speed fades with Movement resistance. The driver does that fade itself (closed form, on every pose), so a late or jittery app tick can not change it;
        // the app only says where it starts, how fast it fades and what it fades to, and keeps its own copy for what it needs next (a resumed glide, the speed shown).
        float decayRate = flightResistance > 0 ? -MathF.Log(MathF.Max(.001f, 1 - flightResistance / 100f)) : 0;
        bool decaying = decayRate > 0 && flySpeedNow > targetSpeed + .001f;
        if (flySpeedNow < targetSpeed)
            flySpeedNow = boosting ? Math.Min(targetSpeed, flySpeedNow + (acceleration > 0 ? acceleration * 5 : boost) * seconds) : targetSpeed;
        else flySpeedNow = targetSpeed + (flySpeedNow - targetSpeed) * DragDecay(flightResistance, seconds, true).Remaining;
        float speed = flySpeedNow;
        if (flightResumeWeight > .001f)
        {
            flightResumeWeight *= 1 - blend;
            float glideSpeed = flightResumeVelocity.Length();
            rawDirection = FlightSteering.SmoothDirection(flightResumeVelocity / glideSpeed, rawDirection, 1 - flightResumeWeight);
        }
        dragVelocity = anchor.Origin.Unrotate(rawDirection) * speed;
        float yaw = flight3D && rotationDriver.Ready ? 0 : directFlight
            ? (controller.Tracked && flyTurnTracked ? MathF.IEEERemainder(heading - flyHeading, 2 * MathF.PI) * blend : 0)
            : flyTurnRate * seconds;
        flyHeading = controller.Tracked && flyTurnTracked ? flyHeading + yaw : heading;
        flyTurnTracked = controller.Tracked;
        if (seconds > 0) dragYawVelocity = yaw / seconds;
        if (yaw != 0)
        {
            var pivot = directFlight ? vr.RawDevicePose(vr.RotationPivotIndex(rotationPivot)) : head;
            dragYawPivot = pivot.Tracked ? pivot.Matrix.Position :
                directFlight ? controller.Matrix.Position : directionPose.Matrix.Position;
        }
        Vector3 movement = dragVelocity * seconds;
        if (driverFlight)
        {
            // Only what happened before the driver took over (the first step after a glide) is stepped here; from then on the driver does it,
            // so nothing is applied to the play space and the offset stays in the driver, like 3D Space Drag's (Reset clears it).
            if (starting && movement != Vector3.Zero && !glideActive) space.Drag(anchor, movement);
            flightPivotIndex = directFlight ? vr.RotationPivotIndex(rotationPivot) : 0;
            bool parametric = rotationDriver.SupportsFlightGlide;
            if (parametric && NewDriverMotion(decaying ? 1 : 0)) flightEpoch++;
            rotationDriver.SetFlight(new RotationDriver.FlightMotion(anchor.Origin.Rotate(dragVelocity), dragYawVelocity, anchor.Origin.Rotate(Vector3.UnitY), flightPivotIndex,
                flightEpoch, TargetSpeed: targetSpeed, Decay: parametric && decaying ? decayRate : 0));
            flightInDriver = true;
            glideActive = false;
        }
        else
        {
            // An older driver (or none): the app steps the play space itself.
            rotationDriver.StopFlight();
            flightInDriver = false;
            if (movement != Vector3.Zero || yaw != 0)
            {
                space.Drag(anchor, movement, yaw, dragYawPivot);
                var currentOrigin = space.CurrentCalibration().Origin;
                dragVelocity = currentOrigin.Unrotate(anchor.Origin.Rotate(dragVelocity));
            }
        }
        if (DebugLog.Enabled) LogFlightTick("fly", seconds, speed, driverFlight, anchor.Origin.Rotate(dragVelocity), plane3D, orientation, offsetConsistent, $"aim ({targetForward.X:0.000}, {targetForward.Y:0.000}, {targetForward.Z:0.000}), decaying {decaying}");
        if (flightDirectionLineCm > 0)
        {
            float lineLength = flightDirectionLineCm / 100f;
            var lineColor = Color.FromArgb(unchecked((int)0xff000000) | playSpaceCenterColor);
            float lineOpacity = 1f - playSpaceCenterTransparency / 100f;
            uint lineDevice = flyDirection == DragPivot.Headset ? uint.MaxValue
                : vr.HandIndex(flyDirection == DragPivot.LeftController ? WristMenuHand.Left : WristMenuHand.Right);
            var lineController = lineDevice < 64 ? vr.RawDevicePose(lineDevice) : default;
            if (lineController.Tracked && directionPose.Tracked)
            {
                // Attached to the controller itself, in its local frame, so it always lies on the aim axis (with the pitch and
                // yaw offsets) whatever the play space, driver rotation or flight path do.
                var toLocal = WristMenu.Inverse(lineController.Matrix);
                var aimLocal = WristMenu.Multiply(toLocal, directionPose.Matrix);
                Vector3 aimDirection = FlightSteering.ControllerDirection(aimLocal, flyPitchOffset, flyYawOffset);
                Vector3 aimStart = aimLocal.Position;
                vr.ShowControllerDirectionLine(lineDevice, new AimPreview(aimStart, aimDirection, aimStart + aimDirection * lineLength, false),
                    toLocal.Rotate(head.Matrix.Position) + toLocal.Position, lineColor, lineOpacity);
            }
            else
            {
                // The headset line keeps its smoothed direction.
                var shownOrigin = space.CurrentCalibration().Origin;
                Vector3 forward = shownOrigin.Unrotate(flyDirection == DragPivot.Headset && pointSteering ? flyForward : targetForward);
                Vector3 start = shownOrigin.Unrotate(directionPose.Matrix.Position - shownOrigin.Position);
                Vector3 eye = shownOrigin.Unrotate(head.Matrix.Position - shownOrigin.Position);
                if (flyDirection == DragPivot.Headset)
                    start += forward * .25f + shownOrigin.Unrotate(head.Matrix.Rotate(-Vector3.UnitY)) * .15f;
                vr.ShowDirectionLine(new AimPreview(start, forward, start + forward * lineLength, false), eye, lineColor, lineOpacity);
            }
        }
        else vr.ShowDirectionLine(null);
        status = flight3D && !rotationDriver.Ready
            ? "3D Flight rotation requires the updated VR driver."
            : "Flying. Release Action to let go.";
    }
}
