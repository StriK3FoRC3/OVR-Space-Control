// Spiderman mode: the math and the turn state machine (no OpenVR, no window), so the self-tests can drive it. MainWindow.Spiderman.cs is the glue.
using System.Numerics;

/// <summary>
/// What a turn needs to know about the user: the play space origin, the head and where it looks in standing coordinates (the world the apps see, where the walls are),
/// the head as the apps see it in raw tracking space (the turn pivot), how far a drag has raised the user (<see cref="MainWindow"/>'s OffsetY), and where the top of the head points.
/// </summary>
internal readonly record struct SpidermanView(Matrix34 Origin, Vector3 Head, Vector3 Forward, Vector3 SeenHead, float Offset, Vector3 Up = default);

/// <summary>What a press of "Next wall" did.</summary>
internal enum SpidermanNext { Started, NotOn, Busy, OneWall }

/// <summary>
/// Spiderman mode's flips. Every turn is the seen world turned about the head by an axis and an angle, eased (smoothstep, like <see cref="AustralianFlipper"/>'s roll)
/// on top of the flip the driver already has: on (the user starts upright on the floor, no turn), a switch to the next wall or a touched wall (about the vertical from a wall, a quarter turn from the floor or
/// ceiling), off (from a wall or the ceiling the whole turn undone; from the floor it ends at once and the flip, yaws included, is folded into the play space so nothing turns). A touch switch also slides the user along the new surface's normal over the same time so the feet end on it. Gravity (pulling along the
/// surface's inward normal's opposite until <see cref="RestDistance"/>) starts after the gravity delay, counted from the press and never before the turn is done.
/// The floor (the world floor plane Y = 0, normal +Y) is the surface the mode starts on, and the ceiling (the plane Y = h, normal -Y, when its height is above 0) is one too.
/// A turn from surface A to B is the rotation that takes A's normal to B's: floor to wall +90 degrees about Y x the wall's normal, wall to floor -90 degrees about Y x the
/// old wall's normal, wall to ceiling +90 degrees about Y x the wall's normal, ceiling to wall -90 degrees about Y x the new wall's normal, floor and ceiling 180 degrees
/// (a roll) about the horizontal forward. Next wall from the floor or ceiling goes to the wall the user faces; from a wall it cycles walls only. Costs nothing while off and settled.
/// </summary>
internal sealed class SpidermanFlipper
{
    /// <summary>The head this close to another wall's plane (or the floor's, from above, or the ceiling's, from below) switches to it; it is armed again once the head is farther than <see cref="TouchRelease"/>.</summary>
    public const float TouchDistance = .4f, TouchRelease = .6f;
    /// <summary>After any switch (and its turn) no wall is touch-picked for this long.</summary>
    public const int TouchLockMs = 1000;
    public const int DefaultGravityDelayMs = 1000;
    /// <summary>Spiderman's gravity strength is not an option: always full.</summary>
    public const int GravityPercent = 100;

    private SpaceFlip? current;
    private SpaceFlip from;
    private Vector3 pivot, axis, slide;
    private float angle, slideDone, rest, tallestRest, ceilingHeight;
    private bool active, turning, undoing, nextRequested, onFloor, onCeiling, floorArmed, ceilingArmed;
    private long turnStart, gravityFrom, touchLockedUntil;
    private int turnMs, wall;
    private bool[] armed = [];
    private string? pendingEvent;

    /// <summary>The mode owns the driver's flip: it turned on and has not turned fully back yet.</summary>
    public bool Active => active;
    public bool Turning => turning;
    public SpaceFlip? Flip => current;
    /// <summary>The wall the user stands on (the one the next gravity pulls to); while <see cref="OnFloor"/> the wall they stood on last.</summary>
    public int Wall => wall;
    /// <summary>The user stands on the floor (upright again, with the mode still on) instead of on a wall.</summary>
    public bool OnFloor => onFloor;
    /// <summary>The user stands on the ceiling (upside down, the mode still on). Its height is the last positive one it was given.</summary>
    public bool OnCeiling => onCeiling;
    /// <summary>
    /// The ceiling height in use (metres, 0 = none): the one given to <see cref="Step"/>, but at least the standing height plus <see cref="TouchRelease"/> so the head never lands
    /// below the floor; while the user stands on the ceiling it stays the last positive one. 0 while the mode is off.
    /// </summary>
    public float CeilingHeight => active ? ceilingHeight : 0;
    // The tallest standing height seen since the start counts here, not the live one: that moves with sitting and would change the ceiling every tick.
    // A crouched start then still gets a ceiling high enough once the user stands up (it grows, it never shrinks while the mode is on).
    private float EffectiveCeiling(float ceiling) => ceiling > 0 ? Math.Max(ceiling, tallestRest + TouchRelease) : 0;

    /// <summary>The inward normal of the surface the user stands on: +Y on the floor, -Y on the ceiling, otherwise the wall's.</summary>
    public Vector3 SurfaceNormal(IReadOnlyList<DragWall> walls) => onCeiling ? -Vector3.UnitY : onFloor ? Vector3.UnitY : walls[wall].Normal;
    /// <summary>How far a point is from the plane of the surface the user stands on (positive on the inside).</summary>
    public float SurfaceDistance(IReadOnlyList<DragWall> walls, Vector3 point) => onCeiling ? ceilingHeight - point.Y : onFloor ? point.Y : walls[wall].Distance(point);
    /// <summary>How far the head is from the surface plane when the user stands on it: their head height above the real floor now (sitting lowers it), updated every <see cref="Step"/>.</summary>
    public float RestDistance => rest;

    /// <summary>
    /// The head's real height above the real floor: the view's head turned back to raw, the flip taken out of it, then measured in standing coordinates less the play space's height offset.
    /// Moving the play space changes the standing height and the offset by the same amount, so only the user's own movement changes this.
    /// </summary>
    public float RealHeadHeight(SpidermanView view)
    {
        Vector3 raw = view.Origin.Transform(view.Head);
        Vector3 physical = current is { } turned ? turned.Unapply(raw) : raw;
        return view.Origin.Unrotate(physical - view.Origin.Position).Y - view.Offset;
    }
    /// <summary>The flip that was just taken away by the last <see cref="Step"/> (null otherwise); undoing it moves the play space by its <see cref="SpaceFlip.HeadShift"/>.</summary>
    public SpaceFlip? EndedFlip { get; private set; }
    /// <summary>
    /// The last <see cref="Step"/> turned the mode off on the floor: <see cref="EndedFlip"/> (the whole flip, yaws included) ended at once and must be folded into the play space
    /// (<see cref="CalibrationSnapshot.Folded"/>) so the world the user sees stays put, not undone about the head.
    /// </summary>
    public bool EndedFlipFolds { get; private set; }
    /// <summary>The movement (standing coordinates) a touch switch slides the user during the last <see cref="Step"/>.</summary>
    public Vector3 Slide { get; private set; }
    /// <summary>What the last <see cref="Step"/> began: "on", "off", "next", "touch" (a wall), "floor" or "ceiling" (by touch) (for the debug log); null otherwise.</summary>
    public string? Event { get; private set; }
    public bool GravityDelayed(long now) => now < gravityFrom;

    private bool wallsPaused, rearmWalls;
    /// <summary>
    /// Touching a wall is paused (walls are being placed, the list grows); the floor and ceiling still work. When it is set false again the walls are armed from the head
    /// at the next <see cref="Step"/>, so a wall already within <see cref="TouchRelease"/> does not grab the user.
    /// </summary>
    public bool WallsPaused
    {
        get => wallsPaused;
        set
        {
            if (wallsPaused && !value) rearmWalls = true;
            wallsPaused = value;
        }
    }

    /// <summary>Only one gimmick owns the driver's flip: this one may start only when the other is fully upright and has not written a flip in the same tick.</summary>
    public static bool MayStart(bool otherFlipActive, bool flipWrittenThisTick) => !otherFlipActive && !flipWrittenThisTick;

    /// <summary>
    /// A press of the wrist "Next wall" button. A press during a turn (or before the previous press has started) is ignored, not queued:
    /// a queue would let quick presses skip walls the user never saw. From a wall it needs a second wall to go to; from the floor or ceiling one wall is enough.
    /// </summary>
    public SpidermanNext NextWall(int wallCount)
    {
        if (!active) return SpidermanNext.NotOn;
        if (turning || nextRequested) return SpidermanNext.Busy;
        if (wallCount < (onFloor || onCeiling ? 1 : 2)) return SpidermanNext.OneWall;
        nextRequested = true;
        return SpidermanNext.Started;
    }

    /// <summary>
    /// Returns true when <paramref name="flip"/> must be handed to the driver and the play space now (null = upright again). <paramref name="ceiling"/> is the ceiling height in metres (0 or less = none). <paramref name="canStart"/> is false while
    /// another gimmick still owns the driver's flip. Starting needs at least one wall and a tracked head; turning off needs a tracked head too.
    /// </summary>
    public bool Step(bool want, bool canStart, IReadOnlyList<DragWall> walls, float ceiling, long now, Func<SpidermanView?> view, int flipMs, int delayMs, out SpaceFlip? flip)
    {
        flip = null;
        EndedFlip = null;
        EndedFlipFolds = false;
        Slide = default;
        Event = pendingEvent;
        pendingEvent = null;
        // The feet stay on the surface: the rest distance follows the head's real height (sitting, crouching), also during a turn. With the head untracked the last value stays.
        if (active && view() is { } live)
        {
            rest = RealHeadHeight(live);
            tallestRest = Math.Max(tallestRest, rest);
        }
        if (turning) return Advance(now, out flip);
        // A changed positive ceiling height applies live; with none the last one stays only while the user stands on the ceiling.
        // A changed plane is never touch-picked until the head has been farther than TouchRelease from it (the touch loop arms it again then).
        if (active && (ceiling > 0 || !onCeiling) && EffectiveCeiling(ceiling) is var changed && changed != ceilingHeight)
        {
            ceilingHeight = changed;
            ceilingArmed = false;
        }
        if (!active)
        {
            if (!want || !canStart || walls.Count == 0 || view() is not { } begin) return false;
            rest = tallestRest = begin.Head.Y - begin.Offset;
            wall = 0;
            active = true;
            onFloor = true;
            onCeiling = false;
            ceilingHeight = EffectiveCeiling(ceiling);
            Arm(walls, begin.Head);
            // No turn: the user starts upright on the floor, and the gravity delay counts from now.
            Delay(now, delayMs, 0);
            touchLockedUntil = now + TouchLockMs;
            Event = "on";
            current = flip = SpaceFlip.None;
            return true;
        }
        if (!want)
        {
            nextRequested = false;
            if (current is not { } turned) return false;
            if (onFloor)
            {
                // Upright already: no turn (so no head needed). Whatever yaw the floor turns left in the flip stays, so the world the user sees does not swing.
                Delay(now, delayMs, 0);
                Event = "off";
                (EndedFlip, EndedFlipFolds) = (turned, true);
                current = flip = null;
                active = false;
                onFloor = onCeiling = false;
                return true;
            }
            if (view() is not { } seen) return false;
            var (undoAxis, undoAngle) = AxisAngle(Quaternion.Conjugate(turned.Rotation));
            Delay(now, delayMs, flipMs);
            Event = "off";
            BeginTurn(turned, undoAxis, undoAngle, seen.SeenHead, default, true, now, flipMs);
            return Advance(now, out flip);
        }
        // With no walls (removed while on) only the floor and ceiling touches are left; there is no wall to go Next to.
        if (walls.Count == 0) nextRequested = false;
        bool onWall = !onFloor && !onCeiling;
        if (nextRequested)
        {
            if (onWall && walls.Count < 2)
            {
                nextRequested = false;
                return false;
            }
            // Keep the request while the head is untracked so the press is retried on the next tick.
            if (view() is not { } here) return false;
            nextRequested = false;
            // From the floor or ceiling Next goes to the wall the user faces (like a touch would); from a wall it cycles the walls only.
            Switch(onWall ? (wall + 1) % walls.Count : FacingWall(walls, here.Head, here.Forward), here, walls, now, flipMs, delayMs, false);
            return Advance(now, out flip);
        }
        if (rearmWalls && !wallsPaused && view() is { } fresh)
        {
            ArmWalls(walls, fresh.Head);
            rearmWalls = false;
        }
        if (now < touchLockedUntil || view() is not { } head) return false;
        if (!wallsPaused && armed.Length != walls.Count) Arm(walls, head.Head);
        // The nearest armed surface within reach: a wall (not the one stood on), the floor or the ceiling (not the one stood on, the ceiling only when it exists).
        int best = NoSurface;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < walls.Count && !wallsPaused; i++)
        {
            if (i == wall && onWall) continue;
            float distance = walls[i].Distance(head.Head);
            if (distance > TouchRelease) armed[i] = true;
            else if (armed[i] && distance <= TouchDistance && distance < bestDistance) (best, bestDistance) = (i, distance);
        }
        if (!onFloor)
        {
            float floorDistance = head.Head.Y;
            if (floorDistance > TouchRelease) floorArmed = true;
            else if (floorArmed && floorDistance <= TouchDistance && floorDistance < bestDistance) (best, bestDistance) = (ToFloor, floorDistance);
        }
        if (!onCeiling && ceilingHeight > 0)
        {
            float ceilingDistance = ceilingHeight - head.Head.Y;
            if (ceilingDistance > TouchRelease) ceilingArmed = true;
            else if (ceilingArmed && ceilingDistance <= TouchDistance && ceilingDistance < bestDistance) (best, bestDistance) = (ToCeiling, ceilingDistance);
        }
        if (best == NoSurface) return false;
        Switch(best, head, walls, now, flipMs, delayMs, true);
        return Advance(now, out flip);
    }

    private const int NoSurface = -1, ToFloor = -2, ToCeiling = -3;

    /// <summary>
    /// The walls are about to be removed while the user stands on one: starts the wall-to-floor turn (the same as Next's, with no slide) while <paramref name="walls"/> still holds that wall.
    /// The turn is written by the next <see cref="Step"/> (which then reports the "floor" event). False when there is nothing to do: not on a wall, or already turning.
    /// </summary>
    public bool LeaveWalls(IReadOnlyList<DragWall> walls, SpidermanView view, long now, int flipMs, int delayMs)
    {
        if (!active || turning || onFloor || onCeiling || wall >= walls.Count) return false;
        Vector3 around = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, walls[wall].Normal));
        BeginTurn(current ?? SpaceFlip.None, Vector3.Normalize(view.Origin.Rotate(around)), -MathF.PI / 2, view.SeenHead, default, false, now, flipMs);
        onFloor = true;
        nextRequested = false;
        Arm([], view.Head);
        touchLockedUntil = now + Math.Max(0, flipMs) + TouchLockMs;
        Delay(now, delayMs, flipMs);
        pendingEvent = "floor";
        return true;
    }

    /// <summary>
    /// Turns to a surface: a wall index, <see cref="ToFloor"/> or <see cref="ToCeiling"/>. The turn takes the old surface's normal to the new one's. A touch lands the feet on the
    /// new surface: the head ends the rest distance from its plane, moving along its normal while the world turns, with no gravity delay.
    /// </summary>
    private void Switch(int target, SpidermanView view, IReadOnlyList<DragWall> walls, long now, int flipMs, int delayMs, bool touch)
    {
        bool toWall = target >= 0;
        Vector3 newNormal = toWall ? walls[target].Normal : target == ToFloor ? Vector3.UnitY : -Vector3.UnitY;
        float newDistance = toWall ? walls[target].Distance(view.Head) : target == ToFloor ? view.Head.Y : ceilingHeight - view.Head.Y;
        Vector3 slideTotal = touch ? newNormal * (rest - newDistance) : default;
        bool fromWall = !onFloor && !onCeiling;
        Vector3 around;
        float turn;
        if (fromWall && toWall)
        {
            around = Vector3.UnitY;
            turn = YawBetween(walls[wall].Normal, newNormal);
        }
        else if (fromWall)
        {
            // Wall to floor undoes the floor-to-wall turn; wall to ceiling goes the same way on from it.
            around = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, walls[wall].Normal));
            turn = target == ToFloor ? -MathF.PI / 2 : MathF.PI / 2;
        }
        else if (toWall)
        {
            around = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, newNormal));
            turn = onFloor ? MathF.PI / 2 : -MathF.PI / 2;
        }
        else
        {
            // Floor and ceiling: a roll of 180 degrees about the horizontal forward (the top of the head's way when looking straight up or down).
            around = new(view.Forward.X, 0, view.Forward.Z);
            if (around.LengthSquared() < 1e-4f) around = new(view.Up.X, 0, view.Up.Z);
            around = around.LengthSquared() < 1e-6f ? Vector3.UnitX : Vector3.Normalize(around);
            turn = MathF.PI;
        }
        BeginTurn(current ?? SpaceFlip.None, Vector3.Normalize(view.Origin.Rotate(around)), turn, view.SeenHead, slideTotal, false, now, flipMs);
        onFloor = target == ToFloor;
        onCeiling = target == ToCeiling;
        if (toWall) wall = target;
        // Armed from where the head lands (a touch slides it), so a low ceiling cannot pick the surface just left again.
        Arm(walls, view.Head + slideTotal);
        touchLockedUntil = now + Math.Max(0, flipMs) + TouchLockMs;
        if (touch)
        {
            // No fall is needed (the turn ends at rest) and no delay.
            gravityFrom = 0;
            Event = toWall ? "touch" : target == ToFloor ? "floor" : "ceiling";
        }
        else
        {
            Delay(now, delayMs, flipMs);
            Event = "next";
        }
    }

    private void BeginTurn(SpaceFlip start, Vector3 aroundRaw, float turnAngle, Vector3 seenPivot, Vector3 slideTotal, bool undo, long now, int ms)
    {
        (from, axis, angle, pivot, slide, undoing) = (start, aroundRaw, turnAngle, seenPivot, slideTotal, undo);
        slideDone = 0;
        turning = true;
        turnStart = now;
        turnMs = ms;
    }

    private bool Advance(long now, out SpaceFlip? flip)
    {
        float progress = turnMs <= 0 ? 1 : Math.Clamp((now - turnStart) / (float)turnMs, 0, 1);
        bool done = progress >= 1;
        float eased = progress * progress * (3 - 2 * progress);
        var turned = from.Turned(pivot, Quaternion.CreateFromAxisAngle(axis, angle * eased));
        Slide = slide * (eased - slideDone);
        slideDone = eased;
        turning = !done;
        if (undoing && done)
        {
            EndedFlip = turned;
            current = flip = null;
            active = false;
            onFloor = onCeiling = false;
        }
        else current = flip = turned;
        return true;
    }

    /// <summary>Every wall (and the floor and ceiling) the head is within the release distance of must be left (head farther than <see cref="TouchRelease"/>) before it can be touch-picked.</summary>
    private void Arm(IReadOnlyList<DragWall> walls, Vector3 head)
    {
        floorArmed = head.Y > TouchRelease;
        ceilingArmed = ceilingHeight <= 0 || ceilingHeight - head.Y > TouchRelease;
        ArmWalls(walls, head);
    }

    private void ArmWalls(IReadOnlyList<DragWall> walls, Vector3 head)
    {
        armed = new bool[walls.Count];
        for (int i = 0; i < armed.Length; i++) armed[i] = walls[i].Distance(head) > TouchRelease;
    }

    private void Delay(long now, int delayMs, int flipMs) => gravityFrom = now + Math.Max(Math.Max(0, delayMs), Math.Max(0, flipMs));

    public void Stop()
    {
        current = null;
        active = turning = undoing = nextRequested = onFloor = onCeiling = floorArmed = ceilingArmed = false;
        ceilingHeight = 0;
        gravityFrom = touchLockedUntil = 0;
        armed = [];
        pendingEvent = null;
    }

    /// <summary>
    /// The wall the user faces: the first placed wall (nearest along the ray) that the horizontal forward ray from the head hits from the inside (forward against its
    /// normal, hit ahead). With none hit, the wall most squarely in front. Index into <paramref name="walls"/>, which must not be empty.
    /// </summary>
    public static int FacingWall(IReadOnlyList<DragWall> walls, Vector3 head, Vector3 forward)
    {
        forward.Y = 0;
        if (forward.LengthSquared() < 1e-6f) return 0;
        forward = Vector3.Normalize(forward);
        int best = -1;
        float nearest = float.MaxValue;
        for (int i = 0; i < walls.Count; i++)
        {
            float facing = Vector3.Dot(forward, walls[i].Normal);
            if (facing >= 0) continue;
            float hit = Vector3.Dot(walls[i].Center - head, walls[i].Normal) / facing;
            if (hit > 0 && hit < nearest) (best, nearest) = (i, hit);
        }
        if (best >= 0) return best;
        best = 0;
        float squarest = float.MinValue;
        for (int i = 0; i < walls.Count; i++)
        {
            float toward = -Vector3.Dot(forward, walls[i].Normal);
            if (toward > squarest) (best, squarest) = (i, toward);
        }
        return best;
    }

    /// <summary>The angle about world up (Y) that takes one horizontal wall normal to another, the short way; opposite walls always turn the same way (+180 degrees).</summary>
    public static float YawBetween(Vector3 from, Vector3 to)
    {
        from.Y = to.Y = 0;
        float angle = MathF.Atan2(Vector3.Dot(Vector3.UnitY, Vector3.Cross(from, to)), Vector3.Dot(from, to));
        return MathF.Abs(angle) > MathF.PI - .001f ? MathF.PI : angle;
    }

    /// <summary>The shortest rotation (axis, angle 0..180 degrees) that <paramref name="rotation"/> is.</summary>
    public static (Vector3 Axis, float Angle) AxisAngle(Quaternion rotation)
    {
        rotation = Quaternion.Normalize(rotation);
        if (rotation.W < 0) rotation = Quaternion.Negate(rotation);
        float sine = MathF.Sqrt(rotation.X * rotation.X + rotation.Y * rotation.Y + rotation.Z * rotation.Z);
        return sine < 1e-6f ? (Vector3.UnitY, 0) : (new Vector3(rotation.X, rotation.Y, rotation.Z) / sine, 2 * MathF.Atan2(sine, rotation.W));
    }

    /// <summary>The rotation (standing coordinates) that takes a surface's inward normal (a wall's, +Y, or the ceiling's -Y) to +Y: into the user's frame, where their up is Y and the wall plane is horizontal.</summary>
    public static Quaternion UserFrame(Vector3 normal)
    {
        Vector3 around = Vector3.Cross(normal, Vector3.UnitY);
        // Straight down (the ceiling's normal, -Y): a half turn about X.
        if (around.LengthSquared() < 1e-8f) return normal.Y < 0 ? Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI) : Quaternion.Identity;
        return Quaternion.CreateFromAxisAngle(Vector3.Normalize(around), MathF.PI / 2);
    }

    /// <summary>
    /// The head's walk on a wall or the floor for a left stick deflection: the head's forward (and its right) projected onto the surface plane, <paramref name="speed"/> m/s
    /// at full deflection after the 0.2 dead zone, ramped like <see cref="TurnControls.Angle"/>. Never leaves the plane. <paramref name="stick"/> is x right, y forward.
    /// </summary>
    public static Vector3 Walk(Vector2 stick, Vector3 headForward, Vector3 headUp, Vector3 normal, float seconds, float speed = AppSettings.DefaultSpidermanWalkSpeed)
    {
        float length = stick.Length();
        if (!float.IsFinite(length) || length <= .2f) return default;
        Vector3 forward = headForward - normal * Vector3.Dot(headForward, normal);
        // Looking straight at (or away from) the wall: the top of the head points the way ahead.
        if (forward.LengthSquared() < .04f) forward = headUp - normal * Vector3.Dot(headUp, normal);
        if (forward.LengthSquared() < 1e-6f) return default;
        forward = Vector3.Normalize(forward);
        Vector3 right = Vector3.Cross(forward, normal);
        float amount = Math.Clamp((length - .2f) / .8f, 0, 1);
        Vector3 direction = (forward * stick.Y + right * stick.X) / length;
        return direction * (speed * amount * seconds);
    }

    /// <summary>
    /// The user turned about their up (the wall normal) through <paramref name="pivot"/> (as the apps see it, raw tracking space): the same turn the play space makes
    /// about the vertical normally, composed into the flip instead (the play space can only turn about Y). Returns the new flip to write, or null while the mode is
    /// not settled on a surface or is turning (then the turn is dropped).
    /// </summary>
    public SpaceFlip? Compose(Quaternion turn, Vector3 pivot)
    {
        if (!active || turning || current is not { } flip) return null;
        current = flip.Turned(pivot, turn);
        return current;
    }
}
