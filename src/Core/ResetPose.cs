// ResetPose: the pose a Reset Offset slot goes to (X, height, Z, yaw, pitch, roll) and its two layers: the level part (calibration) and the tilt part (driver offset).
using System.Numerics;

/// <summary>
/// The pose M = T(X, Height, Z) * Ry(Yaw) * Rx(Pitch) * Rz(Roll) in the start's play space coordinates: after a Reset the start's standing coordinates are seen as M * them
/// (the header's Offset X / Y / Z and Yaw / Pitch / Roll are M's translation and angles). X, Height and Z in metres, the angles in radians.
/// + X is right, + Height is up, + Z is back; + Yaw turns left, + Pitch looks up, + Roll tilts the head to the left.
/// The level part L = T * Ry goes to the calibration layer (K = S * L^-1, the turn about the play space centre S.Origin.Position); the tilt part Q = Rx * Rz goes to the driver
/// (D = R_S * Q * R_S^-1 about the fixed raw point S.Origin.Position), so SteamVR's calibration stays level.
/// With an <see cref="ResetAnchor"/> (Offset from: Headset) the pose counts from the head instead: M = T(h + A*P) * Ry(Yaw) * (A * Q * A^-1) * T(-h) with h the head's start standing position and
/// A = Ry(heading of its view); the level part turns about the head and moves by A*P, the tilt is A * Q * A^-1 about the head's raw point. No anchor is the play space centre and its own directions.
/// </summary>
internal readonly record struct ResetPose(float X, float Height, float Z, float Yaw, float Pitch, float Roll, ResetAnchor? Anchor = null)
{
    public static ResetPose None => default;

    /// <summary>A slot that only has a height (the simple page, and every slot before Advanced): a value that is not finite is none.</summary>
    public static ResetPose OfHeight(float meters) => float.IsFinite(meters) ? new(0, meters, 0, 0, 0, 0) : None;

    /// <summary>A slot's saved numbers: X, height and Z in cm, yaw, pitch and roll in degrees.</summary>
    public static ResetPose FromSlot(int xCm, int heightCm, int zCm, int yawDeg, int pitchDeg, int rollDeg)
    {
        const float degrees = MathF.PI / 180;
        return new(xCm / 100f, heightCm / 100f, zCm / 100f, yawDeg * degrees, pitchDeg * degrees, rollDeg * degrees);
    }

    /// <summary>The same pose with every value that is not finite taken as 0.</summary>
    public ResetPose Sanitized() => float.IsFinite(X + Height + Z + Yaw + Pitch + Roll) ? this : new(Finite(X), Finite(Height), Finite(Z), Finite(Yaw), Finite(Pitch), Finite(Roll), Anchor);

    private static float Finite(float value) => float.IsFinite(value) ? value : 0;

    /// <summary>The six numbers (the synthesized text would also walk the Level property again and again).</summary>
    public override string ToString() => FormattableString.Invariant($"ResetPose(X {X}, Height {Height}, Z {Z}, Yaw {Yaw}, Pitch {Pitch}, Roll {Roll})");

    public bool IsNone => X == 0 && Height == 0 && Z == 0 && Yaw == 0 && Pitch == 0 && Roll == 0;
    /// <summary>The level part is not nothing (a move or a yaw): the calibration layer has to change.</summary>
    public bool HasLevel => X != 0 || Height != 0 || Z != 0 || Yaw != 0;
    /// <summary>A pitch or a roll: the driver has to hold a tilt.</summary>
    public bool HasTilt => Pitch != 0 || Roll != 0;
    /// <summary>Nothing but a height (the old Reset Offset): X, Z, yaw and the tilt are 0.</summary>
    public bool IsHeightOnly => X == 0 && Z == 0 && Yaw == 0 && !HasTilt;
    /// <summary>The same pose without its tilt (what an old driver can do).</summary>
    public ResetPose Level => this with { Pitch = 0, Roll = 0 };

    /// <summary>The move T of the level part, the way the old height-only raise was written (so a height-only pose gives the same numbers as before).</summary>
    public Vector3 Move => X == 0 && Z == 0 ? Vector3.UnitY * Height : new(X, Height, Z);

    /// <summary>The same pose counted from <paramref name="anchor"/> (the head); a pose with nothing but a height is the same either way and stays as it is.</summary>
    public ResetPose AnchoredAt(ResetAnchor anchor) => IsHeightOnly ? this : this with { Anchor = anchor };

    /// <summary>The move of the level part in the standing coordinates of <paramref name="start"/> (the start's origin): <see cref="Move"/>, or A * Move turned to where the head looked.</summary>
    public Vector3 MoveIn(Matrix34 start) => Anchor is { } anchor ? Vector3.Transform(Move, anchor.Heading(start)) : Move;

    /// <summary>Where the start's centre (standing 0) is seen after the Reset, M * 0: the numbers (X, Height, Z) from the centre; from the head h + A*P - Ry * (A Q A^-1) * h (what the header shows).</summary>
    public Vector3 SeenCentre(Matrix34 start)
    {
        if (Anchor is not { } anchor) return new(X, Height, Z);
        var (head, _) = anchor.In(start);
        var heading = anchor.Heading(start);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw) * heading * Tilt * Quaternion.Conjugate(heading);
        return head + Vector3.Transform(Move, heading) - Vector3.Transform(head, turn);
    }

    /// <summary>Q = Rx(pitch) * Rz(roll): the roll is done first, then the pitch (the same order as in M).</summary>
    public Quaternion Tilt => Quaternion.CreateFromAxisAngle(Vector3.UnitX, Pitch) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Roll);

    /// <summary>
    /// The driver's offset for the tilt part with the start <paramref name="start"/> (the play space origin, raw): D = R_S Q R_S^-1 turned about the fixed raw point S.Position, as the axis, angle and
    /// point the driver's SET takes and as the offset (translation, rotation) it then holds. With an anchor the tilt is A Q A^-1 and the fixed point is the head's raw position.
    /// </summary>
    public (Vector3 Axis, float Angle, Vector3 Point, Vector3 Translation, Quaternion Rotation) DriverTurn(Matrix34 start)
    {
        var orientation = FlightSteering.Orientation(start);
        var tilt = Tilt;
        Vector3 point = start.Position;
        if (Anchor is { } anchor)
        {
            var heading = anchor.Heading(start);
            (tilt, point) = (heading * tilt * Quaternion.Conjugate(heading), anchor.RawHead.Position); // A * Q * A^-1 about the head
        }
        var turn = Quaternion.Normalize(orientation * tilt * Quaternion.Conjugate(orientation));
        if (turn.W < 0) turn = Quaternion.Negate(turn);
        Vector3 vector = new(turn.X, turn.Y, turn.Z);
        float sine = vector.Length();
        float angle = 2 * MathF.Atan2(sine, turn.W);
        Vector3 axis = sine > 1e-9f ? vector / sine : Vector3.UnitY;
        return (axis, angle, point, point - Vector3.Transform(point, turn), turn);
    }
}

/// <summary>
/// Where a Headset Reset counts from, as RAW data: the physical head pose in tracking space (the driver's offset taken off), kept raw because a recenter can change the start before the Reset uses it.
/// It is resolved against a start only when needed: h = the head's standing position in that start and psi = the heading of its view there (0 looks along -Z, + is left, like yaw; a steep view,
/// more than about 64 degrees up or down, takes it from the head's right side).
/// </summary>
internal readonly record struct ResetAnchor(Matrix34 RawHead)
{
    /// <summary>The height part of the view direction from which the heading is taken from the head's right side (about 64 degrees up or down).</summary>
    private const float SteepView = .9f;

    /// <summary>The head's position h and the heading psi of its view in the standing coordinates of <paramref name="start"/> (the start's origin).</summary>
    public (Vector3 Head, float Heading) In(Matrix34 start)
    {
        var standing = PlaySpace.StandingPose(RawHead, start);
        // Near straight up or down the view direction itself flips by 180 degrees with the last bit of nod (lying on the back): there the head's right side tells the heading.
        var right = standing.Rotate(Vector3.UnitX);
        return (standing.Position, MathF.Abs(standing.Forward.Y) > SteepView ? MathF.Atan2(-right.Z, right.X) : PlaySpace.Heading(standing));
    }

    /// <summary>A = Ry(psi): the turn from the play space's directions to the head's (X is the head's right, Z behind it).</summary>
    public Quaternion Heading(Matrix34 start) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, In(start).Heading);
}
