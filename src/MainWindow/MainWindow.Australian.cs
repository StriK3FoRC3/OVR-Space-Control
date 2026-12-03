// Main window: Australian mode (flipped space, gravity return) and stick invert.
using System.Numerics;

internal sealed partial class MainWindow : Form
{
    /// <summary>Australian mode has started turning the play space over (or is upside down): the ceiling plane is the surface, the normal ceiling limit is off.</summary>
    private bool AustralianOn => australian.Active;

    /// <summary>True while the "Invert left/right" toggle is on and Australian mode has the world at least 90 degrees over (not during the first or last half of the roll): the driver then negates the thumbsticks' left/right axes for every app.</summary>
    internal static bool StickInvertFor(bool invert, bool pastHalfway) => invert && pastHalfway;

    /// <summary>Hands the driver the thumbstick inversion wish (its stale-heartbeat guard drops it if this app dies). One shared-memory read per tick, a write and a log line only when it changes.</summary>
    private void UpdateStickInvert()
    {
        int axes = rotationDriver.StickHandles;
        if (axes != stickAxes)
        {
            stickAxes = axes;
            if (GimmicksViewOpen) RefreshPanel();
        }
        if (!rotationDriver.SupportsStickInvert) return;
        bool want = StickInvertFor(australianInvertLeftRight, australian.PastHalfway);
        if (rotationDriver.StickInverted == want) return;
        rotationDriver.SetStickInvert(want);
        if (DebugLog.Enabled) DebugLog.Write("Australian", $"Thumbstick left/right inversion {(want ? "on" : "off")} (invert toggle {australianInvertLeftRight}, past halfway {australian.PastHalfway}, driver knows {rotationDriver.StickHandles} stick axes)");
    }

    /// <summary>
    /// The way up points in the play space the apps see: +1 normally, -1 while Australian mode has it upside down (gravity, bobbing and
    /// bounces then work the other way round, in Space Drag's own settings).
    /// </summary>
    private float Up => australian.Active ? -1f : 1f;

    /// <summary>The play space the flip starts in: its origin, where the user stands and faces, and how far a drag has raised them.</summary>
    private (Matrix34 Origin, Vector3 Head, float Heading, float Offset)? AustralianStart()
    {
        var head = vr!.RawHeadPose();
        if (!head.Tracked) return null;
        var standing = space!.StandingPose(head.Matrix);
        return (space.CurrentCalibration().Origin, standing.Position, PlaySpace.Heading(standing), OffsetY);
    }

    /// <summary>
    /// Australian mode. The SteamVR driver turns the whole tracked space 180 degrees about the direction the user faces, through their head
    /// (so the head stays exactly where it is in the world, they keep facing the same way and left and right swap), the same way it applies
    /// 3D Space Drag's pitch and roll. The turn is instant or eased over the flip time, on and off (off moves the play space so the head stays
    /// put once more). Every pose the app reads is already turned, so Space Drag (the only mode while it is on) works on them as they are: the
    /// hand pulls the world the way it moves, and gravity, bobbing and bounces just point the other way (see <see cref="Up"/>). Gravity (the
    /// Australian gravity setting, not Space Drag's) starts the gravity delay after each toggle's button press (never before the flip is done),
    /// then brings the user to the ceiling plane at <see cref="ceilingCm"/> (the stepper moves it live). Costs nothing while off and settled.
    /// </summary>
    private void UpdateAustralian()
    {
        if (space is null || vr is null || !australianMode && !australian.Active && !australian.DelayPending && !australianReturning) return;
        bool driverOk = rotationDriver.Ready && rotationDriver.SupportsFlip;
        if (australianMode && !driverOk && !australian.Active)
        {
            if (!australianNoticeShown)
            {
                australianNoticeShown = true;
                ready = status = "Australian mode needs the SteamVR driver (install it in Settings, then restart SteamVR). Waiting for it.";
            }
            return;
        }
        long now = AppClock.Ms;
        // Spiderman mode may own the driver's flip: it has to be fully turned back before this one starts (never two writers).
        // It also waits for the driver's 3D drag tilt and lift to be levelled into the play space (see DriverLevelling).
        bool want = australianMode && driverOk && SpidermanFlipper.MayStart(spiderman.Active, flipWritten) && !DriverLevelling;
        // Turning back: the head the apps see is turned, so the play space moves by what keeps it where it is once the turn is gone.
        Vector3 seenHead = Vector3.Zero;
        bool headSeen = false;
        if (!want && australian.Active && vr.RawHeadPose() is { Tracked: true } head)
        {
            seenHead = head.Matrix.Position;
            headSeen = true;
        }
        // The turn back is pivoted on the head: with the headset untracked it waits (like Spiderman) instead of rolling about the tracking origin.
        if (!want && australian.Active && !australian.Turning && !headSeen) return;
        if (want) australianReturning = spidermanReturning = false;
        else if (australian.Active && australianGravity > 0 && !australianReturning)
        {
            australianReturning = true;
            floorReturnTick = 0;
            floorReturnSpeed = 0;
        }
        if (australian.Step(want, ceilingCm, now, australianStart, out var flip, australianFlipMs, australianGravityDelayMs, seenHead))
        {
            WriteFlip(flip);
            if (australian.EndedFlip is { } ended && ended.HeadShift(space.CurrentCalibration().Origin, seenHead) is var shift && shift != Vector3.Zero)
                space.Drag(space.CurrentCalibration(), shift);
            // Float in place until the gravity delay has run out.
            spaceDragFalling = false;
            verticalSpeed = 0;
            dragVelocity = Vector3.Zero;
        }
        else if (australian.CeilingMoved && !australian.GravityDelayed(now) && IsDragMode && !drag.HasValue)
        {
            spaceDragFalling = true;
            verticalSpeed = 0;
            gravityTick = now;
        }
        if (australianReturning) StepAustralianReturn(now);
        if (australian.DelayEnded(now) && !australianReturning && IsDragMode && !drag.HasValue) StartModeGravity(now);
        else if (AustralianOn && !spaceDragFalling && !australian.GravityDelayed(now) && australianGravity != 0 && IsDragMode && !drag.HasValue &&
            MathF.Abs(OffsetY - australian.RestOffset) > .002f)
        {
            // Anything else that stopped the fall (a reset, a release without momentum) must not leave the user floating off the surface.
            spaceDragFalling = true;
            verticalSpeed = 0;
            gravityTick = now;
        }
    }

    /// <summary>
    /// The way back from Australian mode: once the gravity delay (counted from the button press, never before the roll is done) has run out,
    /// Australian gravity pulls the user down to the real floor (play space height 0), where they land and stand (Space Drag's floor bounce
    /// applies if it is on). It works in any mode and keeps going when the mode tab is changed or the dashboard is open. A drag or flight
    /// that starts, or Australian mode coming back on, ends it at once; after landing the selected mode's own gravity takes over again.
    /// </summary>
    private void StepAustralianReturn(long now) =>
        australianReturning = StepFloorReturn(now, australianGravity, australian.GravityDelayed(now) || australian.Active);

    /// <summary>
    /// One step of the fall to the real floor (play space height 0) after a gimmick turned off, shared by Australian and Spiderman mode (<paramref name="gravityPercent"/>
    /// is the gimmick's own gravity; <paramref name="waiting"/> while its gravity delay runs or it is still turned). Returns false once it is over.
    /// </summary>
    private bool StepFloorReturn(long now, int gravityPercent, bool waiting)
    {
        if (drag.HasValue || flyStarted != 0) return false;
        if (waiting) return true;
        float seconds = floorReturnTick == 0 ? 0 : Math.Clamp((now - floorReturnTick) / 1000f, 0, .06f);
        floorReturnTick = now;
        if (seconds == 0) return true;
        float offsetY = space!.Offset.Y + FlightHeight;
        if (offsetY < -.002f)
        {
            // Below the real floor (turning off from a ceiling can leave the play space there): rise to it at the steady pace, no fall.
            float rise = Math.Min(-offsetY, SurfaceRiseSpeed * seconds);
            floorReturnSpeed = 0;
            space.Drag(space.CurrentCalibration(), new Vector3(0, rise, 0));
            return offsetY + rise < -.002f || EndFloorReturn(now);
        }
        float delta = 0, acceleration = -9.80665f * gravityPercent / 100f;
        Fall(1, acceleration, seconds, ref delta, ref floorReturnSpeed);
        if (spaceDragFloorBounce)
        {
            // The bounce works on the shared fall speed: lend it ours for this step.
            (float savedSpeed, Vector3 savedVelocity) = (verticalSpeed, dragVelocity);
            (verticalSpeed, dragVelocity) = (floorReturnSpeed, Vector3.Zero);
            ApplySpaceDragBounce(space.CurrentCalibration().Origin, ref delta, acceleration, spaceDragResistance, true, false, spaceDragFloorOffsetCm, 0,
                feetHeight: spaceDragFloorOffsetAuto ? offsetY : null);
            floorReturnSpeed = verticalSpeed + dragVelocity.Y;
            (verticalSpeed, dragVelocity) = (savedSpeed, savedVelocity);
        }
        SettleOnSurface(1, gravityPercent, false, spaceDragFloorBounce, seconds, offsetY, 0, ref delta, ref floorReturnSpeed, 0);
        if (delta != 0) space.Drag(space.CurrentCalibration(), new Vector3(0, delta, 0));
        if (offsetY + delta > .001f && !(spaceDragFloorBounce && delta == 0 && MathF.Abs(floorReturnSpeed) < .05f)) return true;
        return EndFloorReturn(now);
    }

    /// <summary>The fall to the real floor is over: Space Drag's own gravity takes the user from here.</summary>
    private bool EndFloorReturn(long now)
    {
        floorReturnSpeed = 0;
        StartModeGravity(now);
        return false;
    }

    /// <summary>
    /// The selected mode's own gravity takes over after a gimmick (its fall to the real floor is over, or its gravity delay ran out with no fall). 3D Space Drag with the
    /// driver falls in the driver, as after the SteamVR dashboard (<see cref="TryResumeFall"/>): the app's fall flag would send every later 3D drag to the yaw-only app
    /// fallback (<see cref="UpdateControllerTurn"/>, below 100% brake) until a reset, so picking the 3D Space Drag tab to end a gimmick lost pitch and roll.
    /// </summary>
    private void StartModeGravity(long now)
    {
        if (!IsDragMode || drag.HasValue) return;
        if (mode == TeleportMode.ControllerTurn && (driverReadyForTests ?? rotationDriver.Ready))
        {
            if (!rotationDriver.Holding) ReleaseSpaceDrag(fromRest: true);
            return;
        }
        spaceDragFalling = true;
        verticalSpeed = 0;
        gravityTick = now;
    }

    /// <summary>
    /// Hands the driver and the play space a new flip (null = upright). Every gimmick that turns the space writes through here, and only one of them may per tick
    /// (<see cref="flipWritten"/> is cleared at the start of each tick; a gimmick that is waiting for another to finish turning back checks it).
    /// </summary>
    private void WriteFlip(SpaceFlip? flip)
    {
        rotationDriver.SetFlip(flip ?? SpaceFlip.None);
        space!.SetFlip(flip);
        flipWritten = true;
    }

    /// <summary>Australian gravity is pulling the user to the surface and they are not on it yet: idle bobbing waits until they have landed.</summary>
    private bool AustralianSettling => AustralianOn && australianGravity > 0 && space is not null && MathF.Abs(OffsetY - australian.RestOffset) > .002f;
}
