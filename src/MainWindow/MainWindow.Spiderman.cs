// Main window: Spiderman mode (starts on the floor; the user's down points into a wall they placed or the ceiling; switch with the wrist button or by touching).
using System.Numerics;

internal sealed partial class MainWindow : Form
{
    internal bool SpidermanSwitchedOn => spidermanMode;
    internal string? SpidermanCannotStart => !(driverReadyForTests ?? (rotationDriver.Ready && rotationDriver.SupportsFlip))
        ? "Spiderman mode needs the SteamVR driver (install it in Settings, then restart SteamVR)."
        : null; // no walls needed: it starts on the floor, the walls can be placed while it is on

    internal void StartSpiderman()
    {
        spidermanMode = true;
        spidermanNoticeShown = false;
    }

    internal void StopSpiderman()
    {
        spidermanMode = false;
        spidermanNoticeShown = false;
        // The roll-back turns the poses: placing ends (the walls placed so far stay).
        if (placingWalls || placingSpidermanWalls) FinishPlacing(placingSpidermanWalls);
    }

    /// <summary>The ceiling height to draw in metres (0 = none): the one in use while the mode is on (never lower than the standing height allows), else the set one.</summary>
    private float SpidermanCeilingDrawn => spiderman.Active && !spidermanReturning ? spiderman.CeilingHeight : SpidermanCeilingM;

    /// <summary>Spiderman's ceiling height in metres: 0 while its ceiling is off, else the shared height.</summary>
    private float SpidermanCeilingM => spidermanCeilingOff ? 0 : ceilingCm / 100f;

    /// <summary>
    /// The height of the gimmick surface grid Show boundaries draws (null = none). The open page decides when both modes could draw (Australian on while the Spiderman page is
    /// open, and the other way round), else whichever mode is on.
    /// </summary>
    private float? GimmickSurfaceHeight
    {
        get
        {
            float spidermanSurface = ShowSpidermanWallsNow ? SpidermanCeilingDrawn : 0;
            if (OnGimmickPage && gimmickIndex == Gimmicks.SpidermanPage && spidermanSurface > 0) return spidermanSurface;
            if (ShowAustralianSurfaceNow) return ceilingCm / 100f;
            return spidermanSurface > 0 ? spidermanSurface : null;
        }
    }

    /// <summary>The stepper changed the ceiling height: show its grid for 5.5 s (and fade it out when it is off).</summary>
    private void ShowSpidermanCeilingPreview()
    {
        if (spidermanCeilingOff)
        {
            // Off: the grid that is still showing fades out now.
            ceilingPreviewUntil = AppClock.Ms;
            return;
        }
        ceilingPreviewCm = ceilingCm;
        ceilingPreviewUntil = AppClock.Ms + 5500;
    }

    /// <summary>Self-test hook: replaces the shared walls (the same as SetWalls) (placing them needs the VR laser).</summary>
    internal void SetSpidermanWalls(IEnumerable<DragWall> placed)
    {
        walls.Clear();
        walls.AddRange(placed.Take(4));
    }

    /// <summary>Self-test hooks: the shared walls (placing them needs the VR laser), and what Reset does while placing.</summary>
    internal void SetWalls(IEnumerable<DragWall> placed)
    {
        walls.Clear();
        walls.AddRange(placed.Take(4));
    }
    internal void FinishPlacingForTests(bool forSpiderman) => FinishPlacing(forSpiderman);

    /// <summary>The user is turning, falling to a wall, or coming down to the real floor after the mode turned off: idle bobbing waits (on a wall it bobs along the wall's normal).</summary>
    private bool SpidermanSettling => spidermanReturning || spiderman.Active && !(spidermanMode && spidermanSettled);

    private SpidermanView? SpidermanViewNow()
    {
        var head = vr!.RawHeadPose();
        if (!head.Tracked) return null;
        var standing = space!.StandingPose(head.Matrix);
        return new SpidermanView(space.CurrentCalibration().Origin, standing.Position, standing.Forward, head.Matrix.Position, OffsetY, standing.Rotate(Vector3.UnitY));
    }

    /// <summary>
    /// Spiderman mode. It starts with the user upright on the floor (no turn). The SteamVR driver then turns the whole tracked space about the head (see <see cref="SpidermanFlipper"/>) so the user's down points into a wall they
    /// placed (or up into the ceiling); every pose the app reads is already turned, so plain Space Drag (the only mode while it is on) works on them as they are. Gravity pulls along the wall's
    /// inward normal until the head is its standing height from the wall's plane, after the gravity delay and never before the turn is done; a drag pauses it and
    /// letting go brings it back. The wall switches (the wrist button, or touching another wall) turn the space again; touching the floor puts the user on the floor
    /// (upright, the same gravity along +Y), touching the ceiling (when its height is above 0) puts them on it, and touching a wall or pressing Next wall from the floor or ceiling puts them on a wall. Turning off from a wall or the ceiling turns it all the way back (from the floor nothing turns: the flip is folded into the play space)
    /// and brings the user down to the real floor like Australian mode does. Costs nothing while off and settled.
    /// </summary>
    private void UpdateSpiderman()
    {
        // Touching a wall waits while walls are placed (the list grows); when placing ends the walls are armed again from the head.
        spiderman.WallsPaused = PlacingWallsNow || PlacingSpidermanWallsNow;
        if (space is null || vr is null || !spidermanMode && !spiderman.Active && !spidermanReturning) return;
        bool driverOk = rotationDriver.Ready && rotationDriver.SupportsFlip;
        if (spidermanMode && !driverOk && !spiderman.Active)
        {
            if (!spidermanNoticeShown)
            {
                spidermanNoticeShown = true;
                ready = status = "Spiderman mode needs the SteamVR driver (install it in Settings, then restart SteamVR). Waiting for it.";
            }
            return;
        }
        long now = AppClock.Ms;
        bool want = spidermanMode && driverOk;
        // Turning back: the head the apps see is turned, so the play space moves by what keeps it where it is once the turn is gone.
        Vector3 seenHead = Vector3.Zero;
        if (!want && spiderman.Active && vr.RawHeadPose() is { Tracked: true } head) seenHead = head.Matrix.Position;
        if (want) spidermanReturning = false;
        else if (spiderman.Active && !spidermanReturning)
        {
            spidermanReturning = true;
            floorReturnTick = 0;
            floorReturnSpeed = 0;
        }
        // Australian mode may still be turning back: it owns the driver's flip until it is upright, and a flip written this tick is the only one.
        // The driver's 3D drag tilt and lift are levelled into the play space first (the user's standing height has to be right when it starts).
        bool canStart = SpidermanFlipper.MayStart(australian.Active, flipWritten) && !DriverLevelling;
        if (spiderman.Step(want, canStart, spidermanWalls, SpidermanCeilingM, now, spidermanView, spidermanFlipMs, spidermanGravityDelayMs, out var flip))
        {
            WriteFlip(flip);
            // Off from the floor keeps the world as the user sees it (its yaws too); off from a wall or the ceiling undid the turn, so the head stays put.
            if (spiderman.EndedFlip is { } folded && spiderman.EndedFlipFolds) { if (!folded.IsNone) space.FoldFlip(folded); }
            else if (spiderman.EndedFlip is { } ended && ended.HeadShift(space.CurrentCalibration().Origin, seenHead) is var shift && shift != Vector3.Zero)
                space.Drag(space.CurrentCalibration(), shift);
            if (spiderman.Slide != Vector3.Zero) space.Drag(space.CurrentCalibration(), spiderman.Slide);
            // Float in place until the gravity delay has run out.
            spaceDragFalling = false;
            verticalSpeed = 0;
            dragVelocity = Vector3.Zero;
        }
        if (spiderman.Event is { } happened)
        {
            // Once this one has started turning, the old gimmick's fall to the real floor must not pull the user off the wall.
            if (happened == "on") australianReturning = false;
            if (happened is "next" or "touch" or "floor" or "ceiling") ready = status = SpidermanSurfaceText;
            if (DebugLog.Enabled)
                DebugLog.Write("Spiderman", $"Turn {happened}: {SpidermanSurfaceText.TrimEnd('.').ToLowerInvariant()}, flip time {spidermanFlipMs} ms, gravity delay {spidermanGravityDelayMs} ms, standing height {spiderman.RestDistance:0.00} m");
        }
        if (spidermanReturning)
            spidermanReturning = StepFloorReturn(now, SpidermanFlipper.GravityPercent, spiderman.GravityDelayed(now) || spiderman.Active);
        else ArmSpidermanGravity(now, want);
    }


    /// <summary>
    /// Gravity on a wall is Space Drag's own gravity step (<see cref="ApplySpaceDragGravity"/>, run in the user's frame), armed here like Australian mode arms its fall: once the gravity
    /// delay is over and the user is not standing on the wall (also after anything else stopped the fall: a reset, a release without momentum). A drag pauses it.
    /// </summary>
    private void ArmSpidermanGravity(long now, bool want)
    {
        spidermanSettled = false;
        if (!want || !spiderman.Active || spiderman.Turning || spiderman.GravityDelayed(now) || SpidermanViewNow() is not { } here || !SpidermanSurfaceKnown) return;
        float offset = spiderman.SurfaceDistance(spidermanWalls, here.Head) - spiderman.RestDistance;
        if (MathF.Abs(offset) <= .002f)
        {
            spidermanSettled = true;
            return;
        }
        if (spaceDragFalling || drag.HasValue || !IsDragMode) return;
        spaceDragFalling = true;
        verticalSpeed = 0;
        gravityTick = now;
    }

    /// <summary>
    /// Called before the shared walls are removed (placed, not placing). While Spiderman mode is on and the user stands on a wall, they first turn back onto the floor (no slide: gravity brings them down).
    /// False (with a status, nothing changed) while it is turning or the head is untracked; on the floor, on the ceiling or with the mode off nothing needs doing.
    /// </summary>
    private bool PrepareWallRemoval()
    {
        if (spidermanMode && !spiderman.Active) // on but not started yet: the start reads the wall list, it settles in a few ticks
        {
            ready = status = "Spiderman mode is still starting.";
            return false;
        }
        if (!spiderman.Active) return true;
        if (spiderman.Turning)
        {
            ready = status = "Wait for the turn to finish.";
            return false;
        }
        if (!spidermanMode || spiderman.OnFloor || spiderman.OnCeiling) return true;
        if (vr is null || space is null || SpidermanViewNow() is not { } view)
        {
            ready = status = "Headset tracking is lost.";
            return false;
        }
        spiderman.LeaveWalls(spidermanWalls, view, AppClock.Ms, spidermanFlipMs, spidermanGravityDelayMs);
        return true;
    }

    /// <summary>The wrist "Next wall" button: turn to the next placed wall (one press per turn: a press during a turn is ignored, not queued).</summary>
    private void NextSpidermanWall()
    {
        if (!spidermanMode)
        {
            ready = status = "Next wall works while Spiderman mode is on.";
            return;
        }
        if (PlacingWallsNow || PlacingSpidermanWallsNow)
        {
            ready = status = "Finish placing walls first.";
            return;
        }
        if (spidermanWalls.Count == 0)
        {
            ready = status = "No walls placed.";
            return;
        }
        // With one wall Next only works from the floor or ceiling (back to that wall).
        if (spidermanWalls.Count < 2 && !spiderman.OnFloor && !spiderman.OnCeiling)
        {
            ready = status = "Only one wall placed.";
            return;
        }
        switch (spiderman.NextWall(spidermanWalls.Count))
        {
            case SpidermanNext.Busy: ready = status = "Wait for the turn to finish."; break;
            case SpidermanNext.NotOn: ready = status = "Spiderman mode is still starting."; break;
        }
    }

    // ---- The user's own up on a wall (Space Drag's Y-based logic runs along it) ----

    /// <summary>
    /// While Spiderman mode is on: the rotation (standing coordinates) into the user's frame, where the current surface's inward normal (a wall's, or +Y on the floor, then the identity) is +Y. Null otherwise, and then
    /// everything works along the room's Y as before.
    /// </summary>
    private Quaternion? SpidermanFrame => spidermanMode && spiderman.Active && SpidermanSurfaceKnown
        ? SpidermanFlipper.UserFrame(spiderman.SurfaceNormal(spidermanWalls)) : null;

    /// <summary>The surface the user stands on is the floor, the ceiling or a wall that exists (the walls cannot change while the mode is on; this only guards).</summary>
    private bool SpidermanSurfaceKnown => spiderman.OnFloor || spiderman.OnCeiling || spiderman.Wall < spidermanWalls.Count;

    /// <summary>Where the user stands, for the status line and the debug log.</summary>
    private string SpidermanSurfaceText => spiderman.OnFloor ? "On the floor." : spiderman.OnCeiling ? "On the ceiling." : $"Wall {spiderman.Wall + 1} of {spidermanWalls.Count}.";

    /// <summary>The user's up in standing coordinates: the wall's inward normal on a wall, -Y on the ceiling, otherwise Y (also on the floor; Australian mode's up is turned over by <see cref="Up"/>).</summary>
    private Vector3 UpAxis => SpidermanFrame is not null ? spiderman.SurfaceNormal(spidermanWalls) : Vector3.UnitY;

    /// <summary>Height lock: no movement along the user's up.</summary>
    private Vector3 LockUp(Vector3 movement)
    {
        if (SpidermanFrame is null) return movement with { Y = 0 };
        Vector3 up = UpAxis;
        return movement - up * Vector3.Dot(movement, up);
    }

    /// <summary>How far the world moves the head when a hand held in the world moves from <paramref name="previous"/> to <paramref name="position"/> (raw poses, as the apps see them).</summary>
    internal static Vector3 DragMovement(Matrix34 origin, Vector3 previous, Vector3 position) => origin.Unrotate(previous - position);

    /// <summary>The heading of a controller about the user's up (on a wall that is the wall's normal; the poses are already turned by the flip).</summary>
    private float DragHeading(Matrix34 pose)
    {
        if (SpidermanFrame is null) return PlaySpace.Heading(pose);
        return PlaySpace.Heading(FlightSteering.Turned(pose, SpidermanTurnToUp()));
    }

    /// <summary>The rotation in raw tracking space that takes the user's up (the wall's normal, as the apps see it) to Y.</summary>
    private Quaternion SpidermanTurnToUp()
    {
        Vector3 up = Vector3.Normalize(space!.CurrentCalibration().Origin.Rotate(UpAxis));
        return SpidermanFlipper.UserFrame(up);
    }

    /// <summary>
    /// A drag with a movement and a turn about the head or a controller. Normally the play space turns about the vertical; on a wall the user turns about the wall's normal,
    /// which the play space cannot do, so the turn goes into Spiderman's flip (and is dropped while that is turning).
    /// </summary>
    private void ApplyDragTurn(CalibrationSnapshot anchor, Vector3 movement, float yaw, Vector3 pivot)
    {
        if (yaw == 0 || SpidermanFrame is null)
        {
            space!.Drag(anchor, movement, yaw, pivot);
            return;
        }
        if (movement != Vector3.Zero) space!.Drag(anchor, movement);
        TurnOnWall(yaw, pivot);
    }

    /// <summary>The user turns by <paramref name="yaw"/> about their up (the wall's normal) through <paramref name="pivot"/> (raw tracking space), the same sense as the normal turn about Y.</summary>
    private void TurnOnWall(float yaw, Vector3 pivot)
    {
        Vector3 axis = Vector3.Normalize(space!.CurrentCalibration().Origin.Rotate(UpAxis));
        if (spiderman.Compose(Quaternion.CreateFromAxisAngle(axis, yaw), pivot) is { } flip) WriteFlip(flip);
    }

    // ---- Wall walk (the sticks) ----

    /// <summary>The wall walk acts: its toggle is on and the user is on a wall or the floor (also while falling to it). That is also when the turn set (both sticks) is read, and with "Lock sticks" on, captured from the game.</summary>
    private bool WallWalkNow => spidermanMode && spidermanWallWalk && spiderman.Active;

    /// <summary>
    /// The left stick walks along the wall plane (forward follows where the head looks, projected onto the wall), the right stick turns about the wall's normal through the
    /// head at Space Turn's rate. A touched wall is picked up by the usual touch switch. Nothing happens while the mode turns (a switch or the first turn).
    /// </summary>
    private void UpdateWallWalk(float turnStick, Vector2 walkStick, float seconds)
    {
        if (spiderman.Turning || !SpidermanSurfaceKnown || SpidermanViewNow() is not { } view) return;
        Vector3 step = SpidermanFlipper.Walk(walkStick, view.Forward, view.Up, spiderman.SurfaceNormal(spidermanWalls), seconds, spidermanWalkSpeed);
        if (step != Vector3.Zero) space!.Drag(space.CurrentCalibration(), step);
        float yaw = TurnControls.Default.Angle(turnStick, seconds);
        if (yaw != 0) TurnOnWall(yaw, view.SeenHead);
    }
}
