// Swing: the gimmick's numbers (pivot, rope, axis, drag, push, foot brake) and a C# copy of the driver's swing law (NativeDriver/Driver.cpp swingLaw / stepSwing). Pure: no OpenVR, no window.
using System.Numerics;

internal static class Swing
{
    /// <summary>The seat hangs this high above the floor (the rope is the pivot height less this); the pivot is at least <see cref="MinPivotAboveHead"/> above the headset.</summary>
    public const float SeatHeight = .5f, MinPivotAboveHead = .5f, MinRope = .5f;
    public const float Gravity = 9.81f;
    /// <summary>Air drag, always on (1/s).</summary>
    public const float Drag = .03f;
    /// <summary>One push at 100 % Boost strength adds this much seat speed (m/s).</summary>
    public const float PushSpeed = .7f;
    /// <summary>The feet reach the ground while the seat is at most this far (m) above its low point.</summary>
    public const float FootReach = .25f;
    /// <summary>Two Reset presses within this long put the swing back at its low point.</summary>
    public const int DoublePressMs = 400;
    /// <summary>A look whose horizontal part is under this is straight up or down: the head's up vector gives the swing direction then.</summary>
    private const float SteepLook = .2f;

    /// <summary>
    /// The pivot straight above <paramref name="rawHead"/> (raw frame), <paramref name="pivotHeight"/> metres above the floor through <paramref name="floorPoint"/> along <paramref name="up"/> (unit), but at least
    /// <see cref="MinPivotAboveHead"/> above the head, and the rope: that height less the seat's, at least <see cref="MinRope"/>.
    /// </summary>
    public static (Vector3 Point, float Rope) Pivot(Vector3 rawHead, Vector3 up, Vector3 floorPoint, float pivotHeight)
    {
        float head = Vector3.Dot(rawHead - floorPoint, up);
        float height = MathF.Max(pivotHeight, head + MinPivotAboveHead);
        return (rawHead + up * (height - head), MathF.Max(MinRope, height - SeatHeight));
    }

    /// <summary>
    /// The swing's axis (raw frame, unit): horizontal, across where the head looks, signed so a positive angle moves the head (hanging under the pivot) forward. A nearly vertical look takes the head's up vector
    /// (looking down) or minus it (looking up) as forward. Null when no direction is left.
    /// </summary>
    public static Vector3? Axis(Vector3 up, Vector3 forward, Vector3 headUp)
    {
        Vector3 flat = forward - up * Vector3.Dot(forward, up);
        if (!(flat.Length() >= SteepLook))
        {
            Vector3 top = Vector3.Dot(forward, up) < 0 ? headUp : -headUp;
            flat = top - up * Vector3.Dot(top, up);
        }
        if (!(flat.Length() > 1e-3f)) return null;
        return Vector3.Normalize(Vector3.Cross(Vector3.Normalize(flat), up));
    }

    /// <summary>
    /// Direction from Center: the axis of a swing along the play space's front-back line (<paramref name="playForward"/>, raw frame), signed like <see cref="Axis"/>. Forward is the way along that line the head's
    /// <paramref name="look"/> is nearer to; a look with no horizontal part takes the play space's front. Null when the front has no horizontal part.
    /// </summary>
    public static Vector3? CenterAxis(Vector3 up, Vector3 playForward, Vector3 look)
    {
        Vector3 line = playForward - up * Vector3.Dot(playForward, up);
        if (!(line.Length() > 1e-3f)) return null;
        Vector3 flat = look - up * Vector3.Dot(look, up);
        if (flat.Length() > 1e-3f && Vector3.Dot(flat, line) < 0) line = -line;
        return Vector3.Normalize(Vector3.Cross(Vector3.Normalize(line), up));
    }

    /// <summary>The 3D rope: the top bar's width and every line's thickness (m).</summary>
    public const float BarWidth = .6f, RopeThickness = .01f;

    /// <summary>
    /// The 3D rope as it hangs at rest (raw frame): the top bar at the pivot across the swing, then a rope from each of its ends <paramref name="rope"/> metres down (to the seat). <paramref name="lead"/> (rad) turns it
    /// ahead about the pivot; the swing's own angle comes with the driver's offset.
    /// </summary>
    public static (Vector3 From, Vector3 To)[] Rope(Vector3 pivot, Vector3 axis, Vector3 up, float rope, float lead)
    {
        Vector3 half = axis * (BarWidth / 2), down = Vector3.Transform(-up * rope, Quaternion.CreateFromAxisAngle(axis, lead));
        return [(pivot - half, pivot + half), (pivot - half, pivot - half + down), (pivot + half, pivot + half + down)];
    }

    /// <summary>The overlay quad of one rope line: its X axis along the line, turned toward <paramref name="eye"/>. Null for a line with no length (or not finite).</summary>
    public static (Matrix34 Pose, float Length)? RopeQuad(Vector3 from, Vector3 to, Vector3 eye)
    {
        float length = Vector3.Distance(from, to);
        if (!float.IsFinite(length) || length <= .001f) return null;
        Vector3 along = (to - from) / length, center = (from + to) / 2, side = Vector3.Cross(eye - center, along);
        if (!(side.LengthSquared() >= 1e-8f)) side = Vector3.Cross(MathF.Abs(along.Y) < .9f ? Vector3.UnitY : Vector3.UnitZ, along);
        side = Vector3.Normalize(side);
        return (Matrix34.FromBasis(along, side, Vector3.Cross(along, side), center), length);
    }

    /// <summary>g / L of a rope of <paramref name="rope"/> metres (1/s^2).</summary>
    public static float Omega2(float rope) => Gravity / rope;
    /// <summary>The speed gain of one push (rad/s).</summary>
    public static float PushRate(float rope, int boostPercent) => PushSpeed * boostPercent / 100f / rope;
    /// <summary>The foot brake (1/s), all of it: speed-bound, so it never holds the swing tilted; 100 % is critical damping at the low point. No constant part is sent.</summary>
    public static float BrakeRate(float rope, int brakePercent) => 2 * MathF.Sqrt(Omega2(rope)) * brakePercent / 100f;
    /// <summary>The angle (rad) from which on the feet no longer reach the ground.</summary>
    public static float Zone(float rope) => MathF.Acos(1 - FootReach / rope);
}

/// <summary>The numbers of the swing block the law works with (see RotationDriver.SwingBlock).</summary>
internal readonly record struct SwingForces(double Omega2, double Drag, double Brake, double Friction, double Zone, double PushRate);

/// <summary>
/// The driver's swing state and law: the angle and its rate, the pushes still to pay out, the pause and the settle. The offset (start * turn(angle about the pivot)) is the caller's. The same numbers and order as
/// Driver.cpp, so the self-tests' driver model and golden runs match the driver.
/// </summary>
internal sealed class SwingMotion
{
    public const double StepSeconds = .004, SettleSeconds = 2, PushSeconds = .4, MaxRate = 20, Moving = .02, Low = .05;

    public double Angle { get; private set; }
    public double Rate { get; private set; }
    /// <summary>0 off, 1 swinging, 2 settling, 3 at rest after settle, 4 paused.</summary>
    public int State { get; private set; }
    /// <summary>The speed (rad/s) of push still to pay out, and its direction (0 = not latched).</summary>
    public double Budget { get; private set; }
    public double Direction { get; private set; }
    private bool settling;
    private double settleTime, settleFrom, settleSpeed, settleTarget, last = -1; // last: the clock at the last step, -1 = the next one starts from dt 0

    /// <summary>At the low point, at rest, nothing waiting.</summary>
    private void Rest() => (Angle, Rate, Budget, Direction, settling, last) = (0, 0, 0, 0, false, -1);

    public void Off() { Rest(); State = 0; }

    /// <summary>A new swing, and "home": back at the low point at once, at rest.</summary>
    public void Home() { Rest(); State = 1; }

    /// <summary>The offset was cleared under the swing (command 0): it hangs at rest there.</summary>
    public void Cleared(bool settle, bool pause) { Rest(); State = settle ? 3 : pause ? 4 : 1; }

    /// <summary>A SET (the offset was put somewhere else): that is the new low point.</summary>
    public void Recentre() => (Angle, Rate, Budget, Direction, settleFrom, settleSpeed, settleTarget) = (0, 0, 0, 0, 0, 0, 0);

    /// <summary>Puts the swing somewhere (self-tests).</summary>
    public void Place(double angle, double rate) => (Angle, Rate, State) = (angle, rate, 1);

    /// <summary>
    /// One driver pose at <paramref name="clock"/> seconds. <paramref name="pushes"/> is how far the push count went since the last pose. True when the angle was integrated (the offset has to follow it);
    /// only a valid headset pose integrates, each at most 0.1 s. Settle wins over pause.
    /// </summary>
    public bool Step(double clock, bool validHead, SwingForces forces, uint pushes, bool settle, bool pause)
    {
        if (pause && !settle) // the angle stays; it goes on from speed 0
        {
            (Rate, Budget, Direction, settling, last, State) = (0, 0, 0, false, -1, 4);
            return false;
        }
        if (pushes != 0 && !settle) Budget += (pushes <= 3 ? pushes : 1) * forces.PushRate; // a count that went back, or jumped, is one push
        Budget = Math.Min(Budget, 3 * forces.PushRate);
        if (Budget <= 0) Direction = 0; // nothing left to pay out: the next push picks its own direction
        if (!settle) (settling, State) = (false, 1);
        if (!validHead) return false;
        double dt = last < 0 ? 0 : Math.Clamp(clock - last, 0, .1);
        last = clock;
        if (settle && !settling) // the target is picked once: the low point nearest to where it is heading
        {
            (settling, settleTime, settleFrom, settleSpeed) = (true, 0, Angle, Rate);
            settleTarget = 2 * Math.PI * Math.Round((Angle + Rate * .3) / (2 * Math.PI), MidpointRounding.AwayFromZero);
            (Budget, Direction, State) = (0, 0, 2);
        }
        if (settle && State == 2)
        {
            settleTime += dt;
            double u = settleTime / SettleSeconds;
            if (u >= 1 - 1e-9) (Angle, Rate, State) = (settleTarget, 0, 3); // done: exactly on the start
            else (Angle, Rate) = (JoinPos(u, settleFrom, settleTarget, settleSpeed, SettleSeconds), JoinSpeed(u, settleFrom, settleTarget, settleSpeed, SettleSeconds));
            return true;
        }
        if (settle || dt <= 0) return false;
        Law(dt, forces);
        return true;
    }

    /// <summary>The join curve of Snap Roll and of the settle, u = 0..1 of <paramref name="span"/> seconds: from -> goal, leaving with <paramref name="speed"/> and arriving at rest.</summary>
    internal static double JoinPos(double u, double from, double goal, double speed, double span)
    {
        double t = Math.Clamp(u, 0, 1);
        return from + (goal - from) * (t * t * (3 - 2 * t)) + speed * span * u * (1 - u) * (1 - u);
    }

    internal static double JoinSpeed(double u, double from, double goal, double speed, double span) => (goal - from) * 6 * u * (1 - u) / span + speed * (1 - u) * (1 - 3 * u);

    /// <summary>The law over <paramref name="dt"/> seconds in steps of at most 4 ms: half damping and half friction (the foot brake, by how close to the low point), half kick, drift, and the three halves again in reverse.</summary>
    private void Law(double dt, SwingForces forces)
    {
        int steps = (int)Math.Ceiling(dt / StepSeconds);
        double h = dt / steps, cosZone = Math.Cos(forces.Zone);
        for (int i = 0; i < steps; i++)
        {
            double push = 0;
            if (Budget > 0)
            {
                if (Math.Abs(Rate) >= Moving) Direction = Rate > 0 ? 1 : -1; // the way it moves
                else if (Direction == 0) // at rest: forward at the low point, else toward it
                {
                    double a = Math.IEEERemainder(Angle, 2 * Math.PI);
                    Direction = Math.Abs(a) < Low || a < 0 ? 1 : -1;
                }
                double amount = Math.Min(Budget, forces.PushRate / PushSeconds * h);
                push = Direction * amount / h;
                Budget -= amount;
                if (Budget <= 1e-12) (Budget, Direction) = (0, 0);
            }
            double Feet() => Math.Max(0.0, (Math.Cos(Angle) - cosZone) / (1 - cosZone)); // 1 at the low point, 0 from the zone's angle on
            void Damp(double w) => Rate *= Math.Exp(-(forces.Drag + w * forces.Brake) * h / 2);
            void Rub(double w)
            {
                double by = w * forces.Friction * h / 2; // never past 0
                Rate = Rate > by ? Rate - by : Rate < -by ? Rate + by : 0;
            }
            void Kick() => Rate += (-forces.Omega2 * Math.Sin(Angle) + push) * h / 2;
            double before = Feet();
            Damp(before); Rub(before); Kick();
            Angle += Rate * h;
            double after = Feet();
            Kick(); Rub(after); Damp(after);
            Rate = Math.Clamp(Rate, -MaxRate, MaxRate);
        }
    }
}
