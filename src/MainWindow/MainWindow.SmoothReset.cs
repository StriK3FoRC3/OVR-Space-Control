// Main window: Smooth Reset (fly back to the start): start (the driver takes over the running motion, "carry and curve home"), settle, step, finish = ResetPlaySpace, stop, refusals, controller and wrist entry, dashboard landing.
using System.Numerics;

internal sealed partial class MainWindow
{
    private enum SmoothResetPhase { None, Starting, Flying }

    private const string SmoothResetFlyingText = "Flying back to your start position.";
    private const long SmoothResetSettleMs = 250, SmoothResetStallMs = 250, SmoothResetBlindMs = 1000;
    private const float SmoothResetFeedbackSeconds = .06f;
    private const int SmoothResetSettlePoses = 3, SmoothResetMaxReplans = 3;

    private SmoothResetPhase smoothResetPhase;
    // The picked mode while Tick shows UpdateInput Space Drag (gimmick page with Keep Space Drag active); null otherwise.
    private TeleportMode? pickedModeInSwap;
    private SmoothReturn? smoothReturn;
    private long smoothResetPhaseMs, smoothResetFlightStartMs, smoothResetLastStepMs, smoothResetBadSinceMs;
    private int smoothResetStartSequence, smoothResetReplans;
    private bool smoothResetCalibrationDone;
    // The hand-over: the driver carries the motion it had (SupportsHandover) and says so with this epoch (carryEpoch); the app's own preview motion (glide, bob) is a CarryBrake on the calibration layer.
    private bool smoothResetHandover;
    private int smoothResetHandoverEpoch;
    private CarryBrake smoothResetCalibrationCarry;
    private long smoothResetCarrySourceMs;
    private CalibrationSnapshot? smoothResetCarryStart;
    private Vector3 smoothResetCarryHead;
    private Vector3 smoothResetPivot, smoothResetStartPivot, smoothResetErrorShift;
    private Quaternion smoothResetErrorTurn = Quaternion.Identity;
    // The Reset Offset pose the flight ends at, frozen at its start (none = the start itself), the slot it was (for the landing text), and whether its tilt was left out because the driver cannot fly it.
    // smoothResetTilt: the driver offset D* of the tilt part while a tilt flies (null = no tilt: the flight is then exactly the plan's own maths).
    private ResetPose smoothResetPose;
    private int smoothResetSlot;
    private bool smoothResetTiltDropped;
    private (Vector3 Translation, Quaternion Rotation)? smoothResetTilt;
    // Offset from: Headset. Set at the start; the flight's first plan turns it into the pose's anchor (the physical head then, frozen for the whole run: replans, the hand-over and the touchdown keep it, whatever
    // the head does meanwhile) and clears it. Still set when the Reset ends without a flight: the instant Reset then takes its own anchor.
    private bool smoothResetHeadset;

    /// <summary>A Smooth Reset flight is running (settling the driver or flying).</summary>
    internal bool SmoothResetRunning => smoothResetPhase != SmoothResetPhase.None;

    /// <summary>
    /// The Smooth Reset ended since this tick's StepSmoothReset: the rest of the tick's input leaves the space alone (the mode's idle path, an Idle Bob write, would meet the Reset's cleared command
    /// before the driver has handled it).
    /// </summary>
    private bool smoothResetLanded;

    /// <summary>Why the wrist button does not start a flight (null = it may): Action is running, a gimmick is still turning back, or walls are placed.</summary>
    internal static string? SmoothResetRefusal(bool actionRunning, bool gimmickBusy, bool placing) =>
        actionRunning ? "Release Action to fly back." :
        gimmickBusy ? "Wait until the space is turned back." :
        placing ? "Finish placing walls first." : null;

    /// <summary>
    /// Rubber Band is the gimmick that is on and it runs (no flip gimmick turns back, no level) with a driver that carries it: Smooth Reset works then, the band is suspended while it flies (MainWindow.RubberBand.cs).
    /// A flight that already runs does not need the driver to be Ready (as in 3D Space Drag, its own Connected / blind / touchdown rules decide), so a stale display frame neither stops it nor greys the button that lands it.
    /// </summary>
    private bool SmoothResetBandOk => rubberBandMode && RubberBandNow && (SmoothResetRunning || RubberBandDriverOk);

    /// <summary>A gimmick is on that keeps Smooth Reset from running: any but a running Rubber Band.</summary>
    private bool SmoothResetGimmickBlocks => IsGimmickOn && !SmoothResetBandOk;

    private string? SmoothResetRefusalNow()
    {
        bool actionRunning = drag.HasValue || flyStarted != 0 || rotationDriver.Holding || gesture.InProgress;
        // A running Upright turn (no fold) is not busy: the start cancels it.
        bool gimmickBusy = australian.Active || spiderman.Active || australianReturning || spidermanReturning || space?.Flip is not null || DriverLevelling && levelFold;
        return SmoothResetRefusal(actionRunning, gimmickBusy, PlacingAnyWalls);
    }

    /// <summary>The Reset button on the controller: the smooth flight with the override on (and nothing refusing it), else the instant Reset.</summary>
    private void ControllerReset()
    {
        if (smoothResetOnController && !SmoothResetGimmickBlocks && !DashboardPanel.IsTeleportCategory(pickedModeInSwap ?? mode) && space is not null && SmoothResetRefusalNow() is null) BeginSmoothReset();
        else ResetPlaySpace();
    }

    /// <summary>The wrist's Smooth reset button: lands a running flight at once, shows a refusal, or starts the flight.</summary>
    private void WristSmoothReset()
    {
        if (DashboardPanel.IsTeleportCategory(mode)) return; // not in the teleport modes
        if (SmoothResetRunning)
        {
            FinishSmoothReset();
            return;
        }
        if (space is null)
        {
            ResetPlaySpace();
            return;
        }
        if (SmoothResetRefusalNow() is { } refusal)
        {
            ready = status = refusal;
            return;
        }
        BeginSmoothReset();
    }

    /// <summary>
    /// Starts the flight. With a driver that takes over (SupportsHandover) and a motion running (command not 0) nothing is stopped: the app clears only its own state of the action and writes ONE flight update
    /// with a new epoch and the hand-over parameters; the driver sums everything it moves at the next headset pose and brakes it itself (the carry), and the plan starts from where that ends (StepSmoothResetStart).
    /// The command is never written before the driver says so (carryEpoch), or a glide would be lost before it is taken. Otherwise (old driver, no motion) everything is stopped as the instant Reset does first
    /// and the plan waits for the driver to settle. What the app moves itself (a preview glide, an Idle Bob) is carried on the calibration layer either way.
    /// </summary>
    private void BeginSmoothReset()
    {
        CancelSnapRoll(); // first: the roll's turn block must not turn the offset the plan is made from (before either branch below)
        // The plan must fly to SteamVR's calibration as it is now (a recenter moves it). With the app's own preview on screen only the start moves, so the flight goes from where the user is to the new start. The callback only drops a held drag's anchor (an adoption must not show it again): the hand-over below deals with the rest of a running motion itself.
        if (space?.SyncStart(force: true, changing: () => drag = null, caller: "BeginSmoothReset") == true && DebugLog.Enabled)
            DebugLog.Write("PlaySpace", "SteamVR changed the play space (recenter): it is the new start.");
        long now = AppClock.Ms;
        // Frozen for the whole flight: the plan, every replan and the touchdown Reset end at the same pose, whatever the wrist button picks meanwhile. A tilt the driver cannot fly is left out from the start.
        smoothResetPose = ResetOffsetPoseNow;
        smoothResetSlot = resetOffsetSlot;
        smoothResetHeadset = ResetFromHeadsetNow;
        smoothResetTiltDropped = false;
        smoothResetTilt = null;
        if (smoothResetPose.HasTilt && !(ResetTiltDriverOk && rotationDriver.SupportsFlight)) (smoothResetPose, smoothResetTiltDropped) = (smoothResetPose.Level, true);
        smoothReturn = null;
        smoothResetReplans = 0;
        smoothResetCalibrationDone = false;
        if (rubberBandMode) SuspendRubberBand(); // Rubber Band: no block, re-send or keep-offset write until the flight ends; the driver's block stays until the hand-over is acked (the driver's capture takes the band's motion and the band yields to it)
        AppMotionCarry(now); // before anything is cleared
        smoothResetHandover = rotationDriver.Ready && rotationDriver.SupportsHandover && rotationDriver.Command != 0 && HeadSourceAvailable;
        if (smoothResetHandover)
        {
            EndSpaceTurn();
            CancelDriverLevel();
            ClearActionState();
            YieldBob();
            WriteHandover();
        }
        else
        {
            EndSpaceTurn();
            CancelAction();
            CancelDriverLevel();
            TakeBackRubberBand(); // no hand-over (nothing moves): the band block goes before the flight's first write
            smoothResetStartSequence = rotationDriver.PoseSequence;
        }
        smoothResetPhase = SmoothResetPhase.Starting;
        smoothResetPhaseMs = now;
        ready = status = SmoothResetFlyingText;
        ShowCarriedCalibration(now);
    }

    /// <summary>The one flight update that hands the running motion over: a new epoch, velocity 0 and the hand-over parameters. The kind is the Smooth Reset's (3) from here on.</summary>
    private void WriteHandover()
    {
        flightEpoch++;
        flightMotionKind = 3;
        smoothResetHandoverEpoch = flightEpoch;
        rotationDriver.SetFlight(new RotationDriver.FlightMotion(Vector3.Zero, 0, Vector3.UnitY, 0, flightEpoch, HandoverAcceleration: smoothResetAcceleration,
            HandoverTurnAcceleration: (float)SmoothReturn.SpinBrake(smoothResetAcceleration), HandoverMaxSeconds: smoothResetMaxSeconds));
    }

    /// <summary>
    /// What the app itself moves goes on after the start (a preview glide of Space Drag 2D or of a 3D drag / flight without the driver's glide) or an Idle Bob: its rate on the calibration layer, a
    /// CarryBrake that brakes it at the Acceleration setting. Sets smoothResetCalibrationCarry (none when nothing of that kind runs); nothing is cleared or written here.
    /// </summary>
    private void AppMotionCarry(long now)
    {
        smoothResetCalibrationCarry = default;
        smoothResetCarryStart = null;
        if (space is null || !HeadSourceAvailable) return;
        const float eps = .01f;
        CalibrationSnapshot? k0 = null, k1 = null;
        if (spaceDragFalling && !(mode == TeleportMode.Flight && GlideInDriver))
        {
            k0 = space.CurrentCalibration();
            Vector3 movement = dragVelocity + Vector3.UnitY * verticalSpeed;
            bool fallback3D = mode == TeleportMode.SpaceDrag3D;
            if (mode != TeleportMode.Flight && !fallback3D && SpaceDragLockHeightNow) movement.Y = 0;
            k1 = k0.Shift(movement * eps, allowHeight: true);
            if (dragYawVelocity != 0) k1 = k1.TurnAroundHead(dragYawPivot, dragYawVelocity * eps);
            smoothResetCarrySourceMs = gravityTick;
        }
        else if (hoverTick != 0 && !bobOwns && now - hoverTick <= FlightSteering.BobRestartGapMs)
        {
            // An Idle Bob the app itself moves (Gravity 3D in 3D Space Drag, BobInDriver off, any other path the driver does not carry): its height rate now goes on and brakes.
            k0 = space.CurrentCalibration();
            // A bob the driver may not carry is too fast to hand on: its speed (up to hundreds of m/s) would fling the user, so the brake starts from rest.
            if (BobDriverMayCarry)
            {
                float phaseStep = FlightSteering.BobEasedTime(bobRunSeconds, eps) * 40f / bobbingTimeTenths;
                float rise = Up * (FlightSteering.HoverOffset(hoverPhase + phaseStep, bobAmplitude) - FlightSteering.HoverOffset(hoverPhase, bobAmplitude));
                k1 = k0.Shift(UpAxis * rise, allowHeight: true);
            }
            smoothResetCarrySourceMs = hoverTick;
        }
        if (k0 is null) return;
        var head = SeenHeadPose();
        if (!head.Tracked) return;
        var begin = space.StartingCalibration ?? space.CurrentCalibration();
        smoothResetCarryStart = k0;
        smoothResetCarryHead = head.Matrix.Position;
        if (k1 is not null)
        {
            var (velocity, omega) = SmoothReturn.CalibrationRate(begin, k0, k1, head.Matrix.Position, eps);
            smoothResetCalibrationCarry = CarryBrake.Start(velocity, omega, smoothResetAcceleration, SmoothReturn.SpinBrake(smoothResetAcceleration), smoothResetMaxSeconds);
        }
    }

    /// <summary>One show of the carried calibration while the plan is not made yet (the carried motion goes on, braking); a step that is not finite ends the flight.</summary>
    private void ShowCarriedCalibration(long now)
    {
        if (smoothResetCalibrationCarry.None || smoothResetCarryStart is not { } start || space is null) return;
        try
        {
            var begin = space.StartingCalibration ?? start;
            space.ShowReturnStep(SmoothReturn.CarriedCalibration(begin, start, smoothResetCarryHead, smoothResetCalibrationCarry, (now - smoothResetCarrySourceMs) / 1000.0));
        }
        catch (InvalidOperationException)
        {
            FinishSmoothReset(landed: false);
        }
    }

    /// <summary>The Smooth Reset's one step per tick (before the wrist menu): waits for the driver, plans, then flies. Everything that makes it unsafe stops it where it is.</summary>
    private void StepSmoothReset(long now)
    {
        smoothResetLanded = false;
        if (!SmoothResetRunning) return;
        if (space is null)
        {
            DropSmoothReset();
            return;
        }
        if (SmoothResetGimmickBlocks || australian.Active || spiderman.Active || australianReturning || spidermanReturning || space.Flip is not null || DriverLevelling ||
            PlacingAnyWalls || pattern is not null || customPlayback is not null || normalTransition.HasValue || rotationDriver.Holding)
        {
            StopSmoothReset();
            return;
        }
        if (smoothResetPhase == SmoothResetPhase.Starting) StepSmoothResetStart(now);
        else StepSmoothResetFlight(now);
    }

    /// <summary>How far (radians) the offset's rotation turns; accurate for tiny angles.</summary>
    private static double OffsetAngle(Quaternion rotation) => 2 * Math.Atan2(new Vector3(rotation.X, rotation.Y, rotation.Z).Length(), Math.Abs(rotation.W));

    /// <summary>The driver's offset is not identity (1 mm, 0.05 degrees).</summary>
    private static bool OffsetIsSet(Vector3 translation, Quaternion rotation) => translation.Length() >= .001f || OffsetAngle(rotation) >= .05 * Math.PI / 180;

    /// <summary>The driver holds an offset now (what an instant Reset is about to clear).</summary>
    private bool DriverHoldsOffset()
    {
        if (!rotationDriver.Connected) return false;
        var (translation, rotation) = rotationDriver.ReadOffset();
        return OffsetIsSet(translation, rotation);
    }

    private void StepSmoothResetStart(long now)
    {
        if (!HeadSourceAvailable)
        {
            FinishSmoothReset(landed: false);
            return;
        }
        var head = SeenHeadPose();
        ShowCarriedCalibration(now);
        if (!SmoothResetRunning) return;
        if (smoothResetHandover)
        {
            StepSmoothResetHandover(now, head);
            return;
        }
        var (translation, rotation) = rotationDriver.ReadOffset(out bool consistent);
        bool settled = head.Tracked;
        // Three fresh headset publishes after the stop: the offset read is the one the driver holds now.
        if (rotationDriver.Connected)
            settled &= consistent && ((rotationDriver.PoseSequence & ~1) - (smoothResetStartSequence & ~1)) / 2 >= SmoothResetSettlePoses;
        if (!settled)
        {
            if (now - smoothResetPhaseMs > SmoothResetSettleMs) FinishSmoothReset(landed: false);
            return;
        }
        bool driverFlies = rotationDriver.Ready && rotationDriver.SupportsFlight;
        if (!driverFlies)
        {
            // An old driver, or one that is not ready, cannot fly its offset back: the instant Reset does it.
            if (OffsetIsSet(translation, rotation))
            {
                FinishSmoothReset(landed: false);
                return;
            }
            (translation, rotation) = (Vector3.Zero, Quaternion.Identity);
        }
        Vector3 rawHead = UnmovedHead(head.Matrix.Position, translation, rotation);
        Vector3 rawForward = Vector3.Transform(head.Matrix.Forward, Quaternion.Inverse(rotation));
        StartSmoothResetFlight(now, translation, rotation, driverFlies, rawHead, rawForward, 0, 0, UnmovedHeadPose(head.Matrix, translation, rotation));
    }

    /// <summary>
    /// The hand-over's Starting tick: waits until the driver says it took the motion (carryEpoch = this hand-over's epoch, read with the offset in one consistent copy and a tracked head), then ends the old
    /// command (cmd 3: the driver already ignores a taken glide), plans from the virtual stop point (the offset the carry ends in) and starts flying in this very tick. No ack within 250 ms: instant Reset.
    /// </summary>
    private void StepSmoothResetHandover(long now, TrackedPose head)
    {
        var read = rotationDriver.ReadMotion(out bool ok);
        if (!(ok && read.CarryEpoch == smoothResetHandoverEpoch && head.Tracked))
        {
            if (now - smoothResetPhaseMs > SmoothResetSettleMs) FinishSmoothReset(landed: false);
            return;
        }
        TakeBackRubberBand(); // the driver took the motion (and the band yielded to it): the band block goes, once
        if (rotationDriver.Command < 0) rotationDriver.StopMotion();
        Vector3 rawHead = UnmovedHead(head.Matrix.Position, read.Translation, read.Rotation);
        Vector3 rawForward = Vector3.Transform(head.Matrix.Forward, Quaternion.Inverse(read.Rotation));
        var (translation, rotation) = SmoothReturn.VirtualOffset(read.Translation, read.Rotation, rawHead, read.CarryLeft, read.CarryTurnLeft);
        StartSmoothResetFlight(now, translation, rotation, true, rawHead, rawForward, read.CarrySecondsLeft, read.CarryTurnLeft.Length(), UnmovedHeadPose(head.Matrix, read.Translation, read.Rotation));
        if (smoothResetPhase == SmoothResetPhase.Flying) StepSmoothResetFlight(now, read);
    }

    /// <summary>Makes the plan from the (virtual) offset and starts the Flying phase; no plan (nothing to fly, no carry left) is the instant Reset.</summary>
    private void StartSmoothResetFlight(long now, Vector3 translation, Quaternion rotation, bool driverFlies, Vector3 rawHead, Vector3 rawForward, double driverSecondsLeft, float driverTurnLeft, Matrix34 rawView)
    {
        if (smoothResetHeadset)
        {
            // The first plan of the run: the physical head (the offset taken off, the real one, not the virtual stop point) is the anchor of the pose the whole run goes to.
            smoothResetHeadset = false;
            smoothResetPose = smoothResetPose.AnchoredAt(new ResetAnchor(rawView));
        }
        var current = space!.CurrentCalibration();
        var begin = space.ResetTarget(smoothResetPose) ?? current; // the start, moved by the Reset Offset the flight was started with (its level part)
        var carry = new SmoothReturnCarry(driverSecondsLeft, driverTurnLeft, smoothResetCalibrationCarry, (now - smoothResetCarrySourceMs) / 1000.0);
        smoothResetTilt = null;
        if (smoothResetPose.HasTilt && !driverFlies) (smoothResetPose, smoothResetTiltDropped) = (smoothResetPose.Level, true); // the driver went away since the start
        Vector3 planHead = rawHead, planForward = rawForward;
        if (smoothResetPose.HasTilt)
        {
            // The tilt flies by conjugation: with raw' = D*(raw) and D' = D D*^-1 the plan runs as it always does, towards D' = identity (see SmoothReturn.Plan); the real offset is D' D*.
            var tilt = smoothResetPose.DriverTurn((space.StartingCalibration ?? current).Origin);
            smoothResetTilt = (tilt.Translation, tilt.Rotation);
            var inverse = Quaternion.Conjugate(tilt.Rotation);
            Quaternion rotation0 = Quaternion.Normalize(rotation * inverse);
            (translation, rotation) = (translation - Vector3.Transform(Vector3.Transform(tilt.Translation, inverse), rotation), rotation0);
            (planHead, planForward) = (Vector3.Transform(rawHead, tilt.Rotation) + tilt.Translation, Vector3.Transform(rawForward, tilt.Rotation));
        }
        var plan = SmoothReturn.Plan(new SmoothReturnStart(translation, rotation, driverFlies, planHead, planForward, current, begin, carry),
            new SmoothReturnSettings(smoothResetSpeed, smoothResetAcceleration, smoothResetSmoothness, smoothResetMaxSeconds));
        if (plan is null)
        {
            FinishSmoothReset(landed: false);
            return;
        }
        if (!smoothResetHandover && plan.UsesDriver && NewDriverMotion(3)) flightEpoch++;
        smoothReturn = plan;
        smoothResetPhase = SmoothResetPhase.Flying;
        smoothResetFlightStartMs = smoothResetLastStepMs = now;
        smoothResetPivot = smoothResetStartPivot = rawHead;
        smoothResetCalibrationDone = false;
        smoothResetBadSinceMs = 0;
        (smoothResetErrorShift, smoothResetErrorTurn) = (Vector3.Zero, Quaternion.Identity);
        if (DebugLog.Enabled)
            DebugLog.Write("SmoothReset", $"Flight planned: {plan.Distance:0.###} m, {plan.Height:0.###} m up, {plan.TurnAngle * 180 / MathF.PI:0.#} deg, {plan.Duration:0.###} s, driver layer {plan.UsesDriver}, calibration layer {plan.UsesCalibration}, " +
                $"carry {(smoothResetHandover ? $"in the driver ({driverSecondsLeft:0.##} s left)" : "none")}, calibration carry {!smoothResetCalibrationCarry.None}");
        LogHeights("Smooth Reset flight planned", smoothResetPose, smoothResetSlot);
    }

    private void StepSmoothResetFlight(long now, RotationDriver.DriverMotion? firstRead = null)
    {
        var plan = smoothReturn!;
        long gapMs = now - smoothResetLastStepMs;
        if (gapMs > SmoothResetStallMs)
        {
            // The app stalled: the driver faded the plan's speed out. Plan again from where the space is now (a soft start) instead of jumping on. With the hand-over the driver takes the
            // carry that is left and the faded plan into a new carry itself; otherwise the flight stops and the plan waits for the driver to settle.
            if (++smoothResetReplans > SmoothResetMaxReplans)
            {
                FinishSmoothReset(landed: false);
                return;
            }
            smoothReturn = null;
            smoothResetPhase = SmoothResetPhase.Starting;
            smoothResetPhaseMs = now;
            smoothResetCalibrationCarry = default;
            smoothResetCarryStart = null;
            if (smoothResetHandover) WriteHandover();
            else
            {
                rotationDriver.StopFlight();
                smoothResetStartSequence = rotationDriver.PoseSequence;
            }
            return;
        }
        if (plan.UsesDriver && !rotationDriver.Connected)
        {
            FinishSmoothReset(landed: false);
            return;
        }
        double t = (now - smoothResetFlightStartMs) / 1000.0, dt = Math.Clamp(gapMs, 4, 60) / 1000.0;
        var head = HeadSourceAvailable ? SeenHeadPose() : default;
        bool consistent = true;
        var read = firstRead ?? rotationDriver.ReadMotion(out consistent);
        var (translation, rotation) = (read.Translation, read.Rotation);
        bool fresh = head.Tracked && consistent;
        if (fresh)
        {
            Vector3 live = UnmovedHead(head.Matrix.Position, translation, rotation);
            Vector3 away = live - smoothResetStartPivot;
            smoothResetPivot = away.Length() > 2 ? smoothResetStartPivot + Vector3.Normalize(away) * 2 : live;
            smoothResetBadSinceMs = 0;
        }
        else
        {
            if (smoothResetBadSinceMs == 0) smoothResetBadSinceMs = now;
            if (now - smoothResetBadSinceMs > SmoothResetBlindMs)
            {
                FinishSmoothReset(landed: false);
                return;
            }
        }
        // The touchdown comes before the tick's own write: a landing tick writes the flight block once (the Reset's stop). The driver's carry has to be at rest too.
        if (t >= plan.Duration && (!plan.UsesDriver || fresh && read.CarrySecondsLeft <= 0 && SmoothResetLanded(translation, rotation)) || t >= plan.Duration + SmoothReturn.TouchdownGraceSeconds)
        {
            FinishSmoothReset();
            return;
        }
        if (plan.UsesDriver)
        {
            // The plan flies the virtual stop point (the offset the driver's carry ends in): the offset read goes through it, and the turn rate is carried back into the real frame.
            var (virtualTranslation, virtualRotation) = SmoothReturn.VirtualOffset(translation, rotation, smoothResetPivot, read.CarryLeft, read.CarryTurnLeft);
            var planned = SmoothResetDriverAt(plan, t);
            (Vector3, Quaternion)? measured = null;
            if (fresh)
            {
                // The offset read is up to one pose old, and the ticks and the poses beat against each other: its error against the plan jumps by about the speed times one pose.
                // A short low-pass on that error keeps the jump out of the speed (the slow pull towards the plan stays).
                float alpha = 1 - MathF.Exp(-(float)dt / SmoothResetFeedbackSeconds);
                Vector3 seenError = planned.Translation + Vector3.Transform(smoothResetPivot, planned.Rotation) - virtualTranslation - Vector3.Transform(smoothResetPivot, virtualRotation);
                var turnError = planned.Rotation * Quaternion.Conjugate(virtualRotation);
                if (turnError.W < 0) turnError = -turnError;
                smoothResetErrorShift += (seenError - smoothResetErrorShift) * alpha;
                smoothResetErrorTurn = Quaternion.Slerp(smoothResetErrorTurn, turnError, alpha);
                var turned = Quaternion.Conjugate(smoothResetErrorTurn) * planned.Rotation;
                measured = (planned.Translation + Vector3.Transform(smoothResetPivot, planned.Rotation) - smoothResetErrorShift - Vector3.Transform(smoothResetPivot, turned), turned);
            }
            var (velocity, omega) = SmoothReturn.Servo(planned, SmoothResetDriverAt(plan, t + dt), dt, measured, smoothResetPivot);
            omega = SmoothReturn.CarriedOmega(omega, read.CarryTurnLeft);
            float rate = omega.Length();
            rotationDriver.SetFlight(new RotationDriver.FlightMotion(velocity, rate, rate > 1e-6f ? omega / rate : Vector3.UnitY, 0, flightEpoch));
        }
        if (plan.UsesCalibration && !smoothResetCalibrationDone)
        {
            try
            {
                if (plan.CalibrationAt(t + dt) is { } next) space!.ShowReturnStep(next);
            }
            catch (InvalidOperationException)
            {
                FinishSmoothReset(landed: false); // a step that is not finite never reaches SteamVR
                return;
            }
            smoothResetCalibrationDone = t + dt >= plan.Duration;
        }
        smoothResetLastStepMs = now;
    }

    /// <summary>The driver offset the plan wants at <paramref name="t"/>, in the real frame: the plan's own D' (it flies in the frame raw' = D*(raw)) composed with the tilt D* (rotation R'R*, translation R'T* + T'); with no tilt the plan's own.</summary>
    private (Vector3 Translation, Quaternion Rotation) SmoothResetDriverAt(SmoothReturn plan, double t)
    {
        var planned = plan.DriverAt(t);
        if (smoothResetTilt is not { } tilt) return planned;
        return (Vector3.Transform(tilt.Translation, planned.Rotation) + planned.Translation, Quaternion.Normalize(planned.Rotation * tilt.Rotation));
    }

    /// <summary>The touchdown test for the real offset read: with a tilt the offset must be D*, so D D*^-1 is looked at, about the pivot's place in raw'.</summary>
    private bool SmoothResetLanded(Vector3 translation, Quaternion rotation)
    {
        if (smoothResetTilt is not { } tilt) return SmoothReturn.Landed(translation, rotation, smoothResetPivot);
        var inverse = Quaternion.Conjugate(tilt.Rotation);
        return SmoothReturn.Landed(translation - Vector3.Transform(Vector3.Transform(tilt.Translation, inverse), rotation), Quaternion.Normalize(rotation * inverse),
            Vector3.Transform(smoothResetPivot, tilt.Rotation) + tilt.Translation);
    }

    private void ClearSmoothReset()
    {
        smoothResetPhase = SmoothResetPhase.None;
        smoothReturn = null;
        smoothResetHandover = false;
        smoothResetCalibrationCarry = default;
        smoothResetCarryStart = null;
        smoothResetPose = ResetPose.None;
        smoothResetTilt = null;
        smoothResetHeadset = false;
        ResumeRubberBand(); // a landing arms the band again in ResetPlaySpace; a stopped or dropped flight leaves it to arm where the user is
    }

    /// <summary>Touchdown, or any reason to land at once: the state ends, then an instant Reset puts everything where it belongs (driver cleared, same texts), at the height the flight was started with.</summary>
    private void FinishSmoothReset(bool landed = true)
    {
        var (pose, slot, dropped) = (smoothResetPose, smoothResetSlot, smoothResetTiltDropped);
        if (smoothResetHeadset) pose = AnchoredNow(pose); // no flight started: this Reset takes its own anchor, read before anything below changes the driver
        ClearSmoothReset();
        smoothResetLanded = true;
        ResetPlaySpace(landed, pose, slot, dropped);
    }

    /// <summary>Stops where it is: the driver keeps the offset reached so far. No CancelAction, so the press that stopped it can start the mode's drag, flight or aim.</summary>
    private void StopSmoothReset(string text = "Smooth Reset stopped.")
    {
        ClearSmoothReset();
        rotationDriver.StopFlight();
        flightMotionKind = 0;
        ready = status = text;
    }

    /// <summary>Ends the state without any write (CancelAction already stops the driver's flight).</summary>
    private void DropSmoothReset() => ClearSmoothReset();

    /// <summary>Every tick the SteamVR dashboard is visible: a running flight lands at once.</summary>
    private void DashboardLandsSmoothReset()
    {
        if (SmoothResetRunning) FinishSmoothReset();
    }
}
