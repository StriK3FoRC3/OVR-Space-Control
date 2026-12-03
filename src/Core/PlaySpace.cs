using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct Matrix34(
    float XX, float XY, float XZ, float TX,
    float YX, float YY, float YZ, float TY,
    float ZX, float ZY, float ZZ, float TZ)
{
    public Vector3 Position => new(TX, TY, TZ);
    public Vector3 Forward => new(-XZ, -YZ, -ZZ);
    public Vector3 Rotate(Vector3 value) => new(
        XX * value.X + XY * value.Y + XZ * value.Z,
        YX * value.X + YY * value.Y + YZ * value.Z,
        ZX * value.X + ZY * value.Y + ZZ * value.Z);

    public Vector3 Unrotate(Vector3 value) => new(
        XX * value.X + YX * value.Y + ZX * value.Z,
        XY * value.X + YY * value.Y + ZY * value.Z,
        XZ * value.X + YZ * value.Y + ZZ * value.Z);

    public Vector3 Transform(Vector3 point) => Rotate(point) + Position;

    /// <summary>This transform applied after <paramref name="inner"/> (this * inner).</summary>
    public Matrix34 Compose(Matrix34 inner) => FromBasis(Rotate(inner.Rotate(Vector3.UnitX)), Rotate(inner.Rotate(Vector3.UnitY)),
        Rotate(inner.Rotate(Vector3.UnitZ)), Transform(inner.Position));

    public static Matrix34 FromBasis(Vector3 x, Vector3 y, Vector3 z, Vector3 position) =>
        new(x.X, y.X, z.X, position.X, x.Y, y.Y, z.Y, position.Y, x.Z, y.Z, z.Z, position.Z);

    public Matrix34 Translate(Vector3 delta) => this with
    {
        TX = TX + delta.X, TY = TY + delta.Y, TZ = TZ + delta.Z
    };

    public bool Matches(Matrix34 other) =>
        Vector3.DistanceSquared(Position, other.Position) < .000004f &&
        Vector3.DistanceSquared(Rotate(Vector3.UnitX), other.Rotate(Vector3.UnitX)) < .000004f &&
        Vector3.DistanceSquared(Rotate(Vector3.UnitY), other.Rotate(Vector3.UnitY)) < .000004f &&
        Vector3.DistanceSquared(Rotate(Vector3.UnitZ), other.Rotate(Vector3.UnitZ)) < .000004f;
}

internal readonly record struct DragWall(Vector3 Center, Vector3 Normal)
{
    public float Distance(Vector3 point) => Vector3.Dot(point - Center, Normal);
}

/// <summary>
/// Australian mode: the whole tracked space turned about a horizontal axis (the way the user faces), the way the SteamVR driver applies
/// it on top of every device pose (the same path 3D Space Drag uses for pitch and roll). Rotation is applied first, then translation.
/// </summary>
internal readonly record struct SpaceFlip(Vector3 Translation, Quaternion Rotation)
{
    public static SpaceFlip None => new(Vector3.Zero, Quaternion.Identity);
    public bool IsNone => Translation == Vector3.Zero && Rotation == Quaternion.Identity;
    public Vector3 Apply(Vector3 point) => Vector3.Transform(point, Rotation) + Translation;
    public Vector3 Rotate(Vector3 direction) => Vector3.Transform(direction, Rotation);
    /// <summary>The point before this flip was applied to it (the inverse of <see cref="Apply"/>).</summary>
    public Vector3 Unapply(Vector3 point) => Vector3.Transform(point - Translation, Quaternion.Conjugate(Rotation));

    /// <summary>
    /// The tracked space turned by <paramref name="angle"/> (180 degrees = upside down) about the user's forward direction through their head,
    /// at the play space <paramref name="origin"/> it was started in (the head and heading are in that play space's coordinates). The head
    /// itself does not move: the world rolls around it.
    /// </summary>
    public static SpaceFlip Australian(Matrix34 origin, Vector3 head, float heading, float angle = MathF.PI)
    {
        Vector3 axis = Vector3.Normalize(origin.Rotate(new Vector3(-MathF.Sin(heading), 0, -MathF.Cos(heading))));
        Vector3 center = origin.Transform(head);
        var turn = Quaternion.CreateFromAxisAngle(axis, angle);
        return new(center - Vector3.Transform(center, turn), turn);
    }

    /// <summary>The direction before this flip was applied to it (the inverse of <see cref="Rotate"/>).</summary>
    public Vector3 Unrotate(Vector3 direction) => Vector3.Transform(direction, Quaternion.Conjugate(Rotation));

    /// <summary>
    /// The movement (in standing coordinates of the play space <paramref name="origin"/>) that keeps the head where it is in the world when
    /// this flip is taken away: <paramref name="turnedHead"/> is the head position the apps see now, with the flip applied.
    /// </summary>
    public Vector3 HeadShift(Matrix34 origin, Vector3 turnedHead) =>
        origin.Unrotate(turnedHead - Vector3.Transform(turnedHead - Translation, Quaternion.Conjugate(Rotation)));

    /// <summary>
    /// This (full, 180 degree) flip being undone: <paramref name="progress"/> 0 is this flip, 1 is the same view moved so the head seen at
    /// <paramref name="pivot"/> is where it was (the world rolled the rest of the way round about that head). The head never moves in between.
    /// </summary>
    public SpaceFlip UnrollAbout(Vector3 pivot, float progress)
    {
        var axis = Vector3.Normalize(new Vector3(Rotation.X, Rotation.Y, Rotation.Z));
        return Turned(pivot, Quaternion.CreateFromAxisAngle(axis, MathF.PI * progress));
    }

    /// <summary>
    /// This flip with the seen world turned further by <paramref name="turn"/> about <paramref name="pivot"/> (a point as the apps see it, in raw tracking
    /// space): the pivot stays where it is, everything else is turned around it on top of what this flip already does.
    /// </summary>
    public SpaceFlip Turned(Vector3 pivot, Quaternion turn) =>
        new(pivot - Vector3.Transform(pivot, turn) + Vector3.Transform(Translation, turn), Quaternion.Normalize(turn * Rotation));
}

/// <summary>
/// Turns Australian mode on and off: the <see cref="SpaceFlip"/> rolls the world 180 degrees around the head (at once, or eased over the flip
/// time), keeps the play space it was started in, and gravity (toward the ceiling plane while on) only starts after the gravity delay, counted
/// from the button press and never before the roll is done, after either toggle. Costs nothing while off and settled.
/// </summary>
internal sealed class AustralianFlipper
{
    public const int DefaultGravityDelayMs = 1000;
    private Matrix34 origin;
    private Vector3 head, pivot;
    private float heading, startOffset;
    private int ceilingCm, flipMs;
    private long gravityFrom, turnStart;
    private bool delayPending, turning, turningOn;
    private SpaceFlip full;
    private SpaceFlip? current;

    /// <summary>Upside down or rolling over: up is down for gravity, bobbing and bounces.</summary>
    public bool Active => current is not null;
    public SpaceFlip? Flip => current;
    /// <summary>The world is turned at least 90 degrees (upside down rather than just starting or finishing the roll): left and right turning swap here when inverted.</summary>
    public bool PastHalfway { get; private set; }
    /// <summary>The roll is in progress (a new flip is handed out every <see cref="Step"/>).</summary>
    public bool Turning => turning;
    /// <summary>The flip that was just taken away by the last <see cref="Step"/> (null otherwise); undoing it moves the play space by its <see cref="SpaceFlip.HeadShift"/>.</summary>
    public SpaceFlip? EndedFlip { get; private set; }
    /// <summary>The ceiling stepper changed the surface during the last <see cref="Step"/>.</summary>
    public bool CeilingMoved { get; private set; }
    /// <summary>A gravity delay is running or has just ended and nobody has been told yet (see <see cref="DelayEnded"/>).</summary>
    public bool DelayPending => delayPending;
    public bool GravityDelayed(long now) => now < gravityFrom;

    /// <summary>
    /// The play space height offset (as <see cref="PlaySpace.Offset"/>) where the user rests on the ceiling plane: the real floor, seen
    /// upside down above the head, sits exactly at the ceiling height.
    /// </summary>
    public float RestOffset => ceilingCm / 100f - 2 * (head.Y - startOffset);

    /// <summary>True once when the gravity delay of the last toggle has run out.</summary>
    public bool DelayEnded(long now)
    {
        if (!delayPending || now < gravityFrom) return false;
        delayPending = false;
        return true;
    }

    /// <summary>
    /// Returns true when <paramref name="flip"/> must be handed to the driver and the play space now (null = upright again). With a
    /// <paramref name="flipMs"/> above 0 the roll is eased (in and out) over that time, about the head the whole time. <paramref name="start"/>
    /// gives the play space, standing head position, heading and height offset when it begins; <paramref name="seenHead"/> is the head the apps
    /// see now (needed to turn back). A toggle during a roll waits until the roll is done.
    /// </summary>
    public bool Step(bool want, int ceilingCm, long now, Func<(Matrix34 Origin, Vector3 Head, float Heading, float Offset)?> start, out SpaceFlip? flip,
        int flipMs = 0, int gravityDelayMs = DefaultGravityDelayMs, Vector3 seenHead = default)
    {
        flip = null;
        CeilingMoved = false;
        EndedFlip = null;
        if (turning) return Roll(now, out flip);
        if (current is null)
        {
            if (!want || start() is not { } begin) return false;
            (origin, head, heading, startOffset) = (begin.Origin, begin.Head, begin.Heading, begin.Offset);
            this.ceilingCm = ceilingCm;
            full = SpaceFlip.Australian(origin, head, heading);
            Delay(now, gravityDelayMs, flipMs);
            if (flipMs <= 0)
            {
                current = flip = full;
                PastHalfway = true;
                return true;
            }
            BeginRoll(true, now, flipMs, default);
            return Roll(now, out flip);
        }
        if (!want)
        {
            Delay(now, gravityDelayMs, flipMs);
            if (flipMs <= 0)
            {
                EndedFlip = current;
                current = null;
                PastHalfway = false;
                return true;
            }
            BeginRoll(false, now, flipMs, seenHead);
            return Roll(now, out flip);
        }
        CeilingMoved = ceilingCm != this.ceilingCm;
        this.ceilingCm = ceilingCm;
        return false;
    }

    private void BeginRoll(bool on, long now, int ms, Vector3 seen)
    {
        turning = true;
        turningOn = on;
        turnStart = now;
        flipMs = ms;
        pivot = seen;
    }

    private bool Roll(long now, out SpaceFlip? flip)
    {
        float progress = Math.Clamp((now - turnStart) / (float)flipMs, 0, 1);
        bool done = progress >= 1;
        float eased = progress * progress * (3 - 2 * progress);
        PastHalfway = !done && (turningOn ? eased : 1 - eased) >= .5f || done && turningOn;
        if (turningOn)
            current = flip = done ? full : SpaceFlip.Australian(origin, head, heading, MathF.PI * eased);
        else if (done)
        {
            EndedFlip = full.UnrollAbout(pivot, 1);
            current = flip = null;
        }
        else current = flip = full.UnrollAbout(pivot, eased);
        turning = !done;
        return true;
    }

    private void Delay(long now, int delayMs, int flipMs)
    {
        gravityFrom = now + Math.Max(Math.Max(0, delayMs), Math.Max(0, flipMs));
        delayPending = true;
    }

    public void Stop()
    {
        current = null;
        PastHalfway = turning = false;
        delayPending = false;
        gravityFrom = 0;
    }
}

internal sealed record CalibrationSnapshot(Matrix34 Origin, Vector3[] Corners, Matrix34? SeatedOrigin = null)
{
    /// <summary>The same calibration with its boundary where the apps see it once the driver has turned the tracked space.</summary>
    public CalibrationSnapshot Flipped(SpaceFlip flip) =>
        this with { Corners = [.. Corners.Select(corner => Origin.Unrotate(flip.Apply(Origin.Transform(corner)) - Origin.Position))] };

    /// <summary>
    /// The same calibration with a flip that only turned the user on the floor (a turn about this origin's up, then a move) folded in: with the flip taken away, every real
    /// point still has the standing coordinates it had under it, so what the user sees stays where it is. Any tilt the flip has is dropped.
    /// </summary>
    public CalibrationSnapshot Folded(SpaceFlip flip)
    {
        Vector3 axis = Vector3.Normalize(Origin.Rotate(Vector3.UnitY));
        var around = new Quaternion(axis * Vector3.Dot(new Vector3(flip.Rotation.X, flip.Rotation.Y, flip.Rotation.Z), axis), flip.Rotation.W);
        var yaw = around.LengthSquared() < 1e-12f ? Quaternion.Identity : Quaternion.Normalize(around);
        var upright = new SpaceFlip(flip.Translation, yaw);
        // The origin and the seated origin move as one rigid body: the flip taken out of them.
        Matrix34 Unflip(Matrix34 pose) => Matrix34.FromBasis(upright.Unrotate(pose.Rotate(Vector3.UnitX)), upright.Unrotate(pose.Rotate(Vector3.UnitY)),
            upright.Unrotate(pose.Rotate(Vector3.UnitZ)), upright.Unapply(pose.Position));
        return this with { Origin = Unflip(Origin), Corners = Flipped(upright).Corners, SeatedOrigin = SeatedOrigin is Matrix34 seated ? Unflip(seated) : null };
    }

    public CalibrationSnapshot MoveHead(Matrix34 rawHead, Vector3 landing, Vector3 center)
    {
        Vector3 head = Origin.Unrotate(rawHead.Position - Origin.Position);
        Vector3 forward = Origin.Unrotate(rawHead.Forward);
        Vector3 inward = center - landing;
        float currentYaw = MathF.Atan2(-forward.X, -forward.Z);
        float targetYaw = MathF.Atan2(-inward.X, -inward.Z);
        if (forward.X * forward.X + forward.Z * forward.Z < .000001f)
        {
            Vector3 right = Origin.Unrotate(rawHead.Rotate(Vector3.UnitX));
            currentYaw = MathF.Atan2(-right.Z, right.X);
        }
        return Reposition(rawHead.Position, head, landing, targetYaw - currentYaw);
    }

    public CalibrationSnapshot TurnAroundHead(Vector3 rawHead, float yaw)
    {
        Vector3 head = Origin.Unrotate(rawHead - Origin.Position);
        return Reposition(rawHead, head, head, yaw);
    }

    public CalibrationSnapshot TurnAroundHead(Vector3 rawHead, Quaternion turn)
    {
        Vector3 head = Origin.Unrotate(rawHead - Origin.Position);
        return Reposition(rawHead, head, head, turn);
    }

    private CalibrationSnapshot Reposition(Vector3 rawHead, Vector3 head, Vector3 landing, float yaw) =>
        Reposition(rawHead, head, landing, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));

    private CalibrationSnapshot Reposition(Vector3 rawHead, Vector3 head, Vector3 landing, Quaternion turn)
    {
        var inverse = Quaternion.Conjugate(turn);
        landing.Y = head.Y;

        Vector3 NewToRawDirection(Vector3 direction) => Origin.Rotate(Vector3.Transform(direction, inverse));
        Vector3 RebaseRawDirection(Vector3 direction) => NewToRawDirection(Origin.Unrotate(direction));
        Vector3 MapPoint(Vector3 point) => landing + Vector3.Transform(point - head, turn);
        var standing = Matrix34.FromBasis(NewToRawDirection(Vector3.UnitX), NewToRawDirection(Vector3.UnitY),
            NewToRawDirection(Vector3.UnitZ), rawHead - NewToRawDirection(landing));
        Matrix34? seated = SeatedOrigin is Matrix34 pose
            ? Matrix34.FromBasis(RebaseRawDirection(pose.Rotate(Vector3.UnitX)), RebaseRawDirection(pose.Rotate(Vector3.UnitY)),
                RebaseRawDirection(pose.Rotate(Vector3.UnitZ)), standing.Position + RebaseRawDirection(pose.Position - Origin.Position))
            : null;
        return new(standing, Corners.Select(MapPoint).ToArray(), seated);
    }

    public CalibrationSnapshot Shift(Vector3 movement, bool allowHeight = false)
    {
        if (!allowHeight) movement.Y = 0;
        // Moving the tracking origin opposite the jump advances the tracked user.
        // Moving the bounds in standing space by the jump keeps them fixed in raw space.
        Vector3 rawOffset = -Origin.Rotate(movement);
        Matrix34? seated = SeatedOrigin;
        if (seated is Matrix34 pose)
        {
            Vector3 up = pose.Rotate(Vector3.UnitY);
            seated = pose.Translate(allowHeight ? rawOffset : rawOffset - up * Vector3.Dot(up, rawOffset));
        }
        return new(Origin.Translate(rawOffset),
            Corners.Select(corner => corner + movement).ToArray(), seated);
    }

    public bool Matches(CalibrationSnapshot other) =>
        Origin.Matches(other.Origin) && Corners.Length == other.Corners.Length &&
        Corners.Zip(other.Corners).All(pair =>
            Vector3.DistanceSquared(pair.First, pair.Second) < .000004f);
}

[method: System.Text.Json.Serialization.JsonConstructor]
internal readonly record struct DragControls(decimal Multiplier)
{
    public static DragControls Default => new(1);
    public decimal AccelerationStrength { get; init; }

    public Vector3 Scale(Vector3 delta, float seconds)
    {
        float speed = delta.Length() / Math.Max(.001f, seconds);
        float gain = 1f + .75f * Math.Min(speed, 3f) * (float)AccelerationStrength;
        return delta * ((float)Multiplier * gain);
    }
}

internal readonly record struct TurnControls(bool Enabled, decimal Multiplier, bool SmoothTransition = false, int TransitionMs = 500)
{
    public static TurnControls Default => new(true, 1);

    public float Angle(float stick, float seconds)
    {
        if (!Enabled || !float.IsFinite(stick)) return 0;
        float amount = Math.Clamp((Math.Abs(stick) - .2f) / .8f, 0, 1);
        return -MathF.CopySign(amount, stick) * MathF.PI * seconds * (float)Multiplier;
    }
}

internal static class FlightSteering
{
    public const int MaxOffset = 90;

    public static Vector3 ControllerDirection(Matrix34 pose, int pitch, int yaw)
    {
        float elevation = pitch * (MathF.PI / 180);
        float azimuth = yaw * (MathF.PI / 180);
        float horizontal = MathF.Cos(elevation);
        return pose.Rotate(new Vector3(
            horizontal * MathF.Sin(azimuth),
            MathF.Sin(elevation),
            -horizontal * MathF.Cos(azimuth)));
    }

    public const float MaxClimb = 89 * MathF.PI / 180;

    /// <summary>The pose's orientation turned by <paramref name="turn"/> (its position kept): what a device looked like before the space was turned.</summary>
    public static Matrix34 Turned(Matrix34 pose, Quaternion turn) => Matrix34.FromBasis(Vector3.Transform(pose.Rotate(Vector3.UnitX), turn),
        Vector3.Transform(pose.Rotate(Vector3.UnitY), turn), Vector3.Transform(pose.Rotate(Vector3.UnitZ), turn), pose.Position);

    // The 3D Flight (native driver) rate curve: a tilt past a small dead zone keeps turning, faster the further it goes.
    public static float TiltRate(float angle) => MathF.Min(2.4f, MathF.Max(0, angle - .045f) * 2f);

    public static Quaternion Orientation(Matrix34 pose) => Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(
        pose.XX, pose.YX, pose.ZX, 0, pose.XY, pose.YY, pose.ZY, 0, pose.XZ, pose.YZ, pose.ZZ, 0, 0, 0, 0, 1)));

    // Turn rate (rad/s, positive = left) for a controller yawed from its starting orientation; pitch and roll are ignored.
    public static float TurnRate(Quaternion start, Quaternion current)
    {
        var delta = Quaternion.Normalize(current * Quaternion.Conjugate(start));
        if (delta.W < 0) delta = Quaternion.Negate(delta);
        var axis = new Vector3(delta.X, delta.Y, delta.Z);
        float sinHalf = axis.Length();
        if (sinHalf < .000001f) return 0;
        float yaw = axis.Y / sinHalf * (2 * MathF.Atan2(sinHalf, delta.W));
        return MathF.CopySign(TiltRate(MathF.Abs(yaw)), yaw);
    }

    // 0.5 m/s steps up to 10, then 1; 0 turns boost off.
    public static decimal AdjustBoostSpeed(decimal value, bool increase)
    {
        static decimal Step(decimal at) => at < 10m ? .5m : 1m;
        return increase ? value + Step(value) : Math.Max(0m, value - Step(value - .01m));
    }

    // Rise by the selected distance and return to the release height over four seconds.
    public static float HoverOffset(float seconds, int intensityCm) =>
        .005f * intensityCm * (1 - MathF.Cos(seconds * MathF.PI / 2));

    public static decimal AdjustTopSpeed(decimal limit, decimal startingSpeed, bool increase)
    {
        if (increase) return Math.Max(limit + .5m, startingSpeed);
        decimal next = limit - .5m;
        return next < startingSpeed ? 0m : next;
    }

    public static float Blend(int smoothing, float seconds) =>
        smoothing == 0 ? 1f : 1f - MathF.Exp(-seconds / (.004f * smoothing));

    public static Vector3 SmoothDirection(Vector3 current, Vector3 target, float blend)
    {
        if (blend >= 1f) return target;
        var axis = Vector3.Cross(current, target);
        float sinAngle = axis.Length();
        float cosAngle = Vector3.Dot(current, target);
        if (sinAngle < .00001f)
        {
            if (cosAngle > 0) return target;
            var perpendicular = Math.Abs(current.Y) < .9f ? Vector3.UnitY : Vector3.UnitX;
            axis = Vector3.Normalize(Vector3.Cross(current, perpendicular));
        }
        else axis /= sinAngle;
        float angle = MathF.Atan2(sinAngle, cosAngle);
        return Vector3.Transform(current, Quaternion.CreateFromAxisAngle(axis, angle * blend));
    }
}

internal readonly record struct AimPreview(Vector3 Start, Vector3 Direction, Vector3? FloorPoint, bool CanTeleport)
{
    public Vector3 PointingEnd => FloorPoint ?? Start + Direction * 8f;

    public (Matrix34 Pose, float Length)? Laser(Vector3 eye)
    {
        Vector3 end = PointingEnd;
        Vector3 ray = end - Start;
        float distance = ray.Length();
        if (!float.IsFinite(distance) || distance <= .04f) return null;
        Vector3 along = ray / distance;
        // Keep the compositor quad small enough to render reliably. The floor marker
        // and teleport destination still use the full intersection distance.
        float length = Math.Min(distance - .035f, 30f);
        Vector3 center = Start + along * (.035f + length / 2);
        Vector3 side = Vector3.Cross(eye - center, along);
        if (side.LengthSquared() < .000001f)
            side = Vector3.Cross(Math.Abs(along.Y) < .9f ? Vector3.UnitY : Vector3.UnitZ, along);
        side = Vector3.Normalize(side);
        Vector3 normal = Vector3.Cross(along, side);
        return (new Matrix34(along.X, side.X, normal.X, center.X,
                             along.Y, side.Y, normal.Y, center.Y,
                             along.Z, side.Z, normal.Z, center.Z), length);
    }
}

internal sealed class PlaySpace(
    Func<CalibrationSnapshot> readCalibration,
    Action<CalibrationSnapshot> showPreview,
    Action hidePreview,
    Action<CalibrationSnapshot> commitCalibration)
{
    public PlaySpace(OpenVr vr)
        : this(vr.ReadCalibration, vr.ShowPlaySpacePreview, vr.HidePlaySpacePreview, vr.CommitCalibration)
    {
    }

    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true, IgnoreReadOnlyProperties = true };
    private static readonly string JournalPath = Path.Combine(AppContext.BaseDirectory, "play-space-recovery.json");

    private sealed record Recovery(CalibrationSnapshot Original, CalibrationSnapshot Before, CalibrationSnapshot After);
    private CalibrationSnapshot? startingCalibration;
    private CalibrationSnapshot? lastPreview;
    private SpaceFlip? flip;

    /// <summary>The turn of the tracked space (Australian mode) the driver applies now, or null while it is upright.</summary>
    public SpaceFlip? Flip => flip;

    /// <summary>
    /// Tells the play space the driver turned the tracked space (or, with null, turned it back): the boundary SteamVR is given follows it.
    /// The calibration origin is untouched: poses are already turned by the driver, so every movement works on them as they are.
    /// </summary>
    public void SetFlip(SpaceFlip? next)
    {
        if (next is { IsNone: true }) next = null;
        if (next == flip) return;
        var current = CurrentCalibration();
        flip = next;
        ApplyPreview(current, current);
    }

    private CalibrationSnapshot Shown(CalibrationSnapshot snapshot) => flip is { } turned ? snapshot.Flipped(turned) : snapshot;

    public Vector3 Offset => startingCalibration is { } baseline && lastPreview is { } current
        ? baseline.Origin.Unrotate(baseline.Origin.Position - current.Origin.Position)
        : Vector3.Zero;

    public Matrix34 AppliedPose(Vector3 translation, Quaternion rotation)
    {
        Matrix34 current = CurrentCalibration().Origin;
        Matrix34 baseline = startingCalibration?.Origin ?? current;
        Vector3 MapAxis(Vector3 axis) => current.Unrotate(Vector3.Transform(baseline.Rotate(axis), rotation));
        Vector3 position = current.Unrotate(Vector3.Transform(baseline.Position, rotation) + translation - current.Position);
        return Matrix34.FromBasis(MapAxis(Vector3.UnitX), MapAxis(Vector3.UnitY), MapAxis(Vector3.UnitZ), position);
    }
    public static AimPreview? Aim(Matrix34 head, Matrix34 controller, bool selectCenter = false)
    {
        Vector3 from = controller.Position;
        Vector3 direction = controller.Forward;
        float magnitude = direction.Length();
        if (!IsFinite(from) || !float.IsFinite(magnitude) || magnitude <= 0) return null;
        Vector3? floorPoint = null;
        if (from.Y > 0 && direction.Y < 0)
        {
            double time = -(double)from.Y / direction.Y;
            Vector3 hit = new((float)(from.X + direction.X * time), 0,
                (float)(from.Z + direction.Z * time));
            if (IsFinite(hit)) floorPoint = hit;
        }
        return new(from, direction / magnitude, floorPoint,
            floorPoint is Vector3 point && (selectCenter || ReleaseMovement(head, point).HasValue));
    }

    public static Vector3? ReleaseMovement(Matrix34 head, Vector3 target)
    {
        var movement = Movement(head, target);
        return IsFinite(movement) && movement.LengthSquared() >= .15f * .15f ? movement : null;
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    public static Vector3 Movement(Matrix34 head, Vector3 target) =>
        new(target.X - head.TX, 0, target.Z - head.TZ);

    public void Jump(Vector3 movement)
    {
        CalibrationSnapshot current = CurrentCalibration();
        ApplyPreview(current, current.Shift(movement));
    }

    public CalibrationSnapshot CurrentCalibration() => lastPreview ?? readCalibration();

    public void JumpToRecordedPoint(Vector3 point, Vector3 rawHead, bool allowHeight = false)
    {
        CalibrationSnapshot current = CurrentCalibration();
        Vector3 head = current.Origin.Unrotate(rawHead - current.Origin.Position);
        ApplyPreview(current, current.Shift(point - head, allowHeight));
    }

    public static float Heading(Matrix34 pose)
    {
        var forward = pose.Forward;
        if (forward.X * forward.X + forward.Z * forward.Z < .000001f)
        {
            var right = pose.Rotate(Vector3.UnitX);
            return MathF.Atan2(-right.Z, right.X);
        }
        return MathF.Atan2(-forward.X, -forward.Z);
    }

    public static Vector3 HeadAngles(Matrix34 pose)
    {
        var forward = pose.Forward;
        float horizontal = MathF.Sqrt(forward.X * forward.X + forward.Z * forward.Z);
        float pitch = MathF.Atan2(forward.Y, horizontal);
        // At vertical pitch, yaw and roll share an axis. Encode their combined turn in yaw.
        return new(pitch, Heading(pose), horizontal < .001f ? 0 : MathF.Atan2(pose.YX, pose.YY));
    }

    public Matrix34 StandingPose(Matrix34 raw)
    {
        var origin = CurrentCalibration().Origin;
        return Matrix34.FromBasis(origin.Unrotate(raw.Rotate(Vector3.UnitX)),
            origin.Unrotate(raw.Rotate(Vector3.UnitY)), origin.Unrotate(raw.Rotate(Vector3.UnitZ)),
            origin.Unrotate(raw.Position - origin.Position));
    }

    public void JumpToRecordedOrientation(Vector3 point, float? pitch, float? yaw, float? roll,
        Matrix34 rawHead, bool allowHeight, Matrix34? liveHead = null)
    {
        var current = CurrentCalibration();
        var pose = StandingPose(rawHead);
        var orientation = liveHead.HasValue ? StandingPose(liveHead.Value) : pose;
        var angles = HeadAngles(orientation);
        var before = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(
            orientation.XX, orientation.YX, orientation.ZX, 0,
            orientation.XY, orientation.YY, orientation.ZY, 0,
            orientation.XZ, orientation.YZ, orientation.ZZ, 0,
            0, 0, 0, 1)));
        var target = Quaternion.CreateFromYawPitchRoll(yaw ?? angles.Y, pitch ?? angles.X, roll ?? angles.Z);
        var shifted = current.Shift(point - pose.Position, allowHeight);
        ApplyPreview(current, shifted.TurnAroundHead(rawHead.Position, Quaternion.Normalize(target * Quaternion.Conjugate(before))));
    }

    public void JumpToRecordedPose(Vector3 point, float yaw, Matrix34 rawHead, bool allowHeight = true)
    {
        var current = CurrentCalibration();
        var head = current.Origin.Unrotate(rawHead.Position - current.Origin.Position);
        var pose = Matrix34.FromBasis(
            current.Origin.Unrotate(rawHead.Rotate(Vector3.UnitX)),
            current.Origin.Unrotate(rawHead.Rotate(Vector3.UnitY)),
            current.Origin.Unrotate(rawHead.Rotate(Vector3.UnitZ)), head);
        var shifted = current.Shift(point - head, allowHeight);
        ApplyPreview(current, shifted.TurnAroundHead(rawHead.Position, yaw - Heading(pose)));
    }

    public void Drag(CalibrationSnapshot anchor, Vector3 movement, float yaw = 0, Vector3 controllerPivot = default)
    {
        CalibrationSnapshot next = anchor.Shift(movement, allowHeight: true);
        if (yaw != 0) next = next.TurnAroundHead(controllerPivot, yaw);
        if (!IsFinite(next.Origin.Position) || next.Corners.Any(corner => !IsFinite(corner)) ||
            (next.SeatedOrigin is Matrix34 seated && !IsFinite(seated.Position)))
            throw new InvalidOperationException("Space Drag stopped. The movement exceeded tracking coordinate precision.");
        ApplyPreview(anchor, next);
    }

    public void Turn(Vector3 rawHeadPosition, float yaw)
    {
        CalibrationSnapshot current = CurrentCalibration();
        ApplyPreview(current, current.TurnAroundHead(rawHeadPosition, yaw));
    }

    /// <summary>Folds a floor flip that was just taken away (<see cref="SetFlip"/> null) into the calibration, so the world the user sees keeps its position and facing (see <see cref="CalibrationSnapshot.Folded"/>).</summary>
    public void FoldFlip(SpaceFlip ended)
    {
        CalibrationSnapshot current = CurrentCalibration();
        CalibrationSnapshot next = current.Folded(ended);
        if (!IsFinite(next.Origin.Position) || next.Corners.Any(corner => !IsFinite(corner)))
            throw new InvalidOperationException("Spiderman mode stopped. The movement exceeded tracking coordinate precision.");
        ApplyPreview(current, next);
    }

    public void RestorePreview(CalibrationSnapshot anchor) => ApplyPreview(CurrentCalibration(), anchor);

    public void JumpInPattern(CalibrationSnapshot anchor, Matrix34 rawHead, Vector3 landing, Vector3? center, bool movesVertically = false)
    {
        Vector3 head = anchor.Origin.Unrotate(rawHead.Position - anchor.Origin.Position);
        Vector3 movement = landing - head;
        movement.Y = landing.Y;
        ApplyPreview(anchor, center is Vector3 focus ? anchor.MoveHead(rawHead, landing, focus) : anchor.Shift(movement, movesVertically));
    }

    private void ApplyPreview(CalibrationSnapshot before, CalibrationSnapshot after)
    {
        showPreview(Shown(after));
        startingCalibration ??= before;
        lastPreview = after;
    }

    public string? Reset()
    {
        if (startingCalibration is not null)
        {
            // Apply the exact starting transforms through the same path as a jump.
            showPreview(Shown(startingCalibration));
            lastPreview = startingCalibration;
            return "Play space restored.";
        }

        // Recover live offsets created by earlier versions of the app.
        Recovery? previous = ReadJournal();
        if (previous is null) return null;
        CalibrationSnapshot current = readCalibration();
        if (!current.Matches(previous.Original))
        {
            if (!IsKnown(current, previous))
            {
                DeleteJournal();
                return "SteamVR calibration changed elsewhere. The old offset was discarded.";
            }
            commitCalibration(previous.Original);
        }
        DeleteJournal();
        return "Play space restored.";
    }

    private static void DeleteJournal()
    {
        try { File.Delete(JournalPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    public void EndPreview()
    {
        if (startingCalibration is null) return;
        hidePreview();
        startingCalibration = null;
        lastPreview = null;
        flip = null;
    }

    private static bool IsKnown(CalibrationSnapshot current, Recovery previous) =>
        current.Matches(previous.Original) || current.Matches(previous.Before) || current.Matches(previous.After);

    private static Recovery? ReadJournal()
    {
        if (!File.Exists(JournalPath)) return null;
        try
        {
            var recovery = JsonSerializer.Deserialize<Recovery>(File.ReadAllText(JournalPath), Json);
            if (recovery is { Original.Corners: not null, Before.Corners: not null, After.Corners: not null }) return recovery;
            throw new JsonException("Recovery journal is incomplete.");
        }
        catch (JsonException)
        {
            // A corrupt journal cannot be recovered; discard it so every later connect does not fail on it.
            DeleteJournal();
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A locked or unreadable journal is left alone and skipped.
            return null;
        }
    }
}

internal sealed class AimGesture
{
    private bool canStart;
    private ulong aimingOrigin;
    public bool InProgress => aimingOrigin != 0;

    public void Cancel()
    {
        canStart = false;
        aimingOrigin = 0;
    }

    public (ulong Origin, bool Release) Update(DigitalAction action)
    {
        if (action.Active == 0)
        {
            Cancel();
            return default;
        }

        if (action.Pressed == 0)
        {
            ulong origin = aimingOrigin;
            aimingOrigin = 0;
            canStart = true;
            return (origin, origin != 0);
        }

        if (canStart)
        {
            aimingOrigin = action.Origin;
            canStart = false;
        }
        if (aimingOrigin != action.Origin) Cancel();
        return (aimingOrigin, false);
    }
}
