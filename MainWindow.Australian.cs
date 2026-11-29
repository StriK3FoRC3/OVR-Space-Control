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
            if (experimentalOpen) RefreshPanel();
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
        return (space.CurrentCalibration().Origin, standing.Position, PlaySpace.Heading(standing), space.Offset.Y);
    }

    /// <summary>
    /// Australian mode. The SteamVR driver turns the whole tracked space 180 degrees about the direction the user faces, through their head
    /// (so the head stays exactly where it is in the world, they keep facing the same way and left and right swap), the same way it applies
    /// 3D Space Drag's pitch and roll. The turn is instant or eased over the flip time, on and off (off moves the play space so the head stays
    /// put once more). Every pose the app reads is already turned, so Space Drag (the only mode while it is on) works on them as they are: the
    /// hand pulls the world the way it moves, and gravity, bobbing and bounces just point the other way (see <see cref="Up"/>). Gravity (the
    /// Australian gravity setting, not Space Drag's) starts the gravity delay after each toggle's button press (never before the flip is done),
    /// then brings the user to the ceiling plane at <see cref="australianCeilingCm"/> (the stepper moves it live). Costs nothing while off and settled.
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
        long now = Environment.TickCount64;
        bool want = australianMode && driverOk;
        // Turning back: the head the apps see is turned, so the play space moves by what keeps it where it is once the turn is gone.
        Vector3 seenHead = Vector3.Zero;
        if (!want && australian.Active && vr.RawHeadPose() is { Tracked: true } head) seenHead = head.Matrix.Position;
        if (want) australianReturning = false;
        else if (australian.Active && australianGravity > 0 && !australianReturning)
        {
            australianReturning = true;
            australianReturnTick = 0;
            australianReturnSpeed = 0;
        }
        if (australian.Step(want, australianCeilingCm, now, australianStart, out var flip, australianFlipMs, australianGravityDelayMs, seenHead))
        {
            rotationDriver.SetFlip(flip ?? SpaceFlip.None);
            space.SetFlip(flip);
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
        if (australian.DelayEnded(now) && !australianReturning && IsDragMode && !drag.HasValue)
        {
            spaceDragFalling = true;
            verticalSpeed = 0;
            gravityTick = now;
        }
        else if (AustralianOn && !spaceDragFalling && !australian.GravityDelayed(now) && australianGravity != 0 && IsDragMode && !drag.HasValue &&
            MathF.Abs(space.Offset.Y - australian.RestOffset) > .002f)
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
    private void StepAustralianReturn(long now)
    {
        if (drag.HasValue || flyStarted != 0)
        {
            australianReturning = false;
            return;
        }
        if (australian.GravityDelayed(now) || australian.Active) return;
        float seconds = australianReturnTick == 0 ? 0 : Math.Clamp((now - australianReturnTick) / 1000f, 0, .06f);
        australianReturnTick = now;
        if (seconds == 0) return;
        float offsetY = space!.Offset.Y;
        float delta = 0, acceleration = -9.80665f * australianGravity / 100f;
        Fall(1, acceleration, seconds, ref delta, ref australianReturnSpeed);
        if (spaceDragFloorBounce)
        {
            // The bounce works on the shared fall speed: lend it ours for this step.
            (float savedSpeed, Vector3 savedVelocity) = (verticalSpeed, dragVelocity);
            (verticalSpeed, dragVelocity) = (australianReturnSpeed, Vector3.Zero);
            ApplySpaceDragBounce(space.CurrentCalibration().Origin, ref delta, acceleration, spaceDragResistance, true, false, spaceDragFloorOffsetCm, 0);
            australianReturnSpeed = verticalSpeed + dragVelocity.Y;
            (verticalSpeed, dragVelocity) = (savedSpeed, savedVelocity);
        }
        SettleOnSurface(1, australianGravity, false, spaceDragFloorBounce, seconds, offsetY, 0, ref delta, ref australianReturnSpeed, 0);
        if (delta != 0) space.Drag(space.CurrentCalibration(), new Vector3(0, delta, 0));
        if (offsetY + delta > .001f && !(spaceDragFloorBounce && delta == 0 && MathF.Abs(australianReturnSpeed) < .05f)) return;
        australianReturning = false;
        australianReturnSpeed = 0;
        if (IsDragMode && !drag.HasValue)
        {
            spaceDragFalling = true;
            verticalSpeed = 0;
            gravityTick = now;
        }
    }

    /// <summary>Australian gravity is pulling the user to the surface and they are not on it yet: idle bobbing waits until they have landed.</summary>
    private bool AustralianSettling => AustralianOn && australianGravity > 0 && space is not null && MathF.Abs(space.Offset.Y - australian.RestOffset) > .002f;
}
