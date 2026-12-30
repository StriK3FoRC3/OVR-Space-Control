// SmoothReturn: the Smooth Reset flight plan (pure): take-off, cruise and flare timing, the driver and calibration layers at any time, light bank, driver servo step, the hand-over carry (CarryBrake, virtual stop point), the setting ladders.
using System.Numerics;

/// <summary>
/// Where a Smooth Reset starts from. The seen pose is <c>K.Origin⁻¹(D(raw))</c> (D = the driver's offset, K = the shown calibration); both layers move back to identity together.
/// </summary>
internal readonly record struct SmoothReturnStart(
    Vector3 DriverTranslation, Quaternion DriverRotation, // D0 = settled ReadOffset; (0, Identity) when the driver is not used
    bool DriverUsed,                                      // the driver flies this trip (Ready, SupportsFlight)
    Vector3 RawHead, Vector3 RawHeadForward,              // p0 = UnmovedHead(seen head); raw forward = conj(R_D0) * seen forward
    CalibrationSnapshot Current, CalibrationSnapshot Start, // K0 = space.CurrentCalibration(), S = space.StartingCalibration ?? K0
    SmoothReturnCarry Carry = default);                      // what the motion before the start still carries (nothing = a start at rest)

/// <summary>
/// A motion that goes on after the start and brakes to rest by itself (the hand-over, "carry and curve home"). The driver's own carry is only known by its seconds and turn left (the
/// driver brakes it; the offset passed to Plan is already the virtual stop point). The calibration layer's carry is a CarryBrake the app runs (a preview glide or transition).
/// </summary>
internal readonly record struct SmoothReturnCarry(double DriverSecondsLeft, float DriverTurnLeft, CarryBrake Calibration, double CalibrationAge);

/// <summary>
/// A twist (velocity <see cref="Velocity"/> of the head, turn rate <see cref="Omega"/> about it) braked to rest on a smooth curve: v(t) = v0 (1 - S(t/tau)), the way gone v0 tau H(t/tau),
/// tau = 1.875 |v0| / acceleration (at most the cap); the turn the same with its own acceleration. Peak deceleration is the acceleration. Pure; the same law the driver runs.
/// </summary>
internal readonly record struct CarryBrake(Vector3 Velocity, Vector3 Omega, double Seconds, double TurnSeconds)
{
    /// <summary>The slowest speed (m/s) and turn rate (rad/s) that is carried at all; anything below is no carry.</summary>
    public const double MinSpeed = 1e-3, MinTurnRate = 1e-4, DefaultCapSeconds = 600;

    public static CarryBrake Start(Vector3 velocity, Vector3 omega, double acceleration, double turnAcceleration, double maxSeconds)
    {
        double cap = maxSeconds > 0 ? Math.Min(maxSeconds, DefaultCapSeconds) : DefaultCapSeconds;
        double speed = velocity.Length(), rate = omega.Length();
        double seconds = double.IsFinite(speed) && speed >= MinSpeed ? Math.Min(SmoothReturn.SmootherPeakSlope * speed / Math.Max(acceleration, .01), cap) : 0;
        double turnSeconds = double.IsFinite(rate) && rate >= MinTurnRate ? Math.Min(SmoothReturn.SmootherPeakSlope * rate / Math.Max(turnAcceleration, .01), cap) : 0;
        return new(seconds > 0 ? velocity : Vector3.Zero, turnSeconds > 0 ? omega : Vector3.Zero, seconds, turnSeconds);
    }

    /// <summary>When the carry is over (seconds from its start).</summary>
    public double End => Math.Max(Seconds, TurnSeconds);
    public bool None => !(End > 0);

    /// <summary>The way still to come at <paramref name="t"/> (v0 tau (0.5 - H)); half the way at 0, nothing from the end on.</summary>
    public Vector3 Left(double t) => Seconds > 0 ? Velocity * (float)(Seconds * (0.5 - SmoothReturn.BrakeIntegral(t / Seconds))) : Vector3.Zero;

    /// <summary>The turn still to come at <paramref name="t"/>.</summary>
    public Quaternion TurnLeft(double t)
    {
        double rate = Omega.Length();
        if (!(TurnSeconds > 0) || !(rate > 0)) return Quaternion.Identity;
        return Quaternion.CreateFromAxisAngle(Omega / (float)rate, (float)(rate * TurnSeconds * (0.5 - SmoothReturn.BrakeIntegral(t / TurnSeconds))));
    }

    public Vector3 VelocityAt(double t) => Seconds > 0 ? Velocity * (float)(1 - SmoothReturn.Smoother(t / Seconds)) : Vector3.Zero;
    public Vector3 OmegaAt(double t) => TurnSeconds > 0 ? Omega * (float)(1 - SmoothReturn.Smoother(t / TurnSeconds)) : Vector3.Zero;
}

/// <summary>The four settings of the page. MaxSeconds 0 = no limit.</summary>
internal readonly record struct SmoothReturnSettings(int Speed, int Acceleration, int SmoothnessPercent, int MaxSeconds);

internal sealed class SmoothReturn
{
    public const double MinSeconds = 0.6, BankDegrees = 5, FeedbackGain = 4, TouchdownGraceSeconds = 0.4;
    /// <summary>The driver caps a flight at 1000 m/s; the plan keeps the sum of the horizontal and vertical peak speeds under this.</summary>
    public const double DriverSpeedLimit = 900;
    private const double Gravity = 9.81, SmootherPeakCurve = 10 / 1.7320508075688772; // |S''| max
    /// <summary>S' max.</summary>
    public const double SmootherPeakSlope = 1.875;

    private double plannedSeconds, turnFraction, distancePlan, heightPlan, lambda, rampSeconds, cruiseSpeed;
    private double psiDriver, psiCalibration, psiTotal, bankPeak;
    private Vector3 up, rawHead, bankAxis, horizontalDriver, horizontalCalibration;
    private double verticalDriver, verticalCalibration;
    private Quaternion swingDriver = Quaternion.Identity, swingCalibration = Quaternion.Identity;
    private CalibrationSnapshot? toCalibration;
    private Matrix34? seatedFrom; // the shown seated origin seen through the start (S K^-1), when it is not the start's own; null: it just follows
    private CarryBrake calibrationCarry;
    private double calibrationAge, driverSecondsLeft;
    private Vector3[] rawCorners = [], cornerGaps = [];

    private SmoothReturn() { }

    /// <summary>T: the whole flight, seconds.</summary>
    public double Duration => plannedSeconds;
    /// <summary>wT: the turn (and tilt) is finished here, before touchdown.</summary>
    public double TurnEnd => turnFraction * plannedSeconds;
    /// <summary>The driver layer has something to do: D0 is not identity, or a bank is planned.</summary>
    public bool UsesDriver { get; private set; }
    /// <summary>The shown calibration differs from the starting one: the chaperone preview carries part of the trip.</summary>
    public bool UsesCalibration { get; private set; }
    /// <summary>d: the horizontal distance of the seen head (metres).</summary>
    public float Distance { get; private set; }
    /// <summary>h: the vertical distance of the seen head, signed (metres).</summary>
    public float Height { get; private set; }
    /// <summary>θ: the turn plus tilt of both layers (radians).</summary>
    public float TurnAngle { get; private set; }

    /// <summary>S(x) = 10x³ − 15x⁴ + 6x⁵, x clamped to 0..1.</summary>
    public static double Smoother(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * x * (10 + x * (-15 + 6 * x));
    }

    /// <summary>P(x) = 2.5x⁴ − 3x⁵ + x⁶ (the integral of S from 0 to x; P(1) = 0.5).</summary>
    public static double SmootherIntegral(double x)
    {
        x = Math.Clamp(x, 0, 1);
        double x4 = x * x * x * x;
        return x4 * (2.5 + x * (-3 + x));
    }

    /// <summary>H(x) = x - P(x) for 0 &lt;= x &lt; 1 and 0.5 from 1 on: the way a carry has gone, in units of v0 tau (H' = 1 - S).</summary>
    public static double BrakeIntegral(double x) => !(x > 0) ? 0 : x >= 1 ? 0.5 : x - SmootherIntegral(x);

    /// <summary>How fast the turn gets slower with Turn smoothness: the peak turn rate falls by this factor from 0 to 100 % (360 to 90 degrees per second), the turn acceleration by <see cref="TurnAccelerationBase"/>.</summary>
    public const double TurnRateBase = 4, TurnAccelerationBase = 8;

    /// <summary>The peak turn rate (rad/s) the turn plan's smoothness allows: 2 pi * 4^(-sigma).</summary>
    public static double TurnRate(int smoothnessPercent) => 2 * Math.PI * Math.Pow(TurnRateBase, -Math.Clamp(smoothnessPercent, 0, 100) / 100.0);

    /// <summary>The angular acceleration (rad/s^2) the turn plan's smoothness allows: 20 * 8^(-sigma). Only the turn plan; a carried spin is braked by <see cref="SpinBrake"/>.</summary>
    public static double TurnAcceleration(int smoothnessPercent) => 20 * Math.Pow(TurnAccelerationBase, -Math.Clamp(smoothnessPercent, 0, 100) / 100.0);

    /// <summary>The angular acceleration (rad/s^2) that brakes a carried spin: the Acceleration setting's number (its m/s^2 on a 1 m arm); Turn smoothness has no part in it.</summary>
    public static double SpinBrake(int acceleration) => Math.Max(1, acceleration);

    private static Quaternion RotationFromVector(Vector3 v)
    {
        float angle = v.Length();
        return angle > 1e-12f && float.IsFinite(angle) ? Quaternion.CreateFromAxisAngle(v / angle, angle) : Quaternion.Identity;
    }

    /// <summary>
    /// The offset the driver would have at the end of its carry (the virtual stop point): the head stays, the carry's rest of turn is applied (R_v = q_rem R) and the head's rest of way is added to its place.
    /// <paramref name="pivot"/> is the unmoved head (raw); the offsets are the driver's pose offset and the carry still to come, all in the frame of that offset.
    /// </summary>
    public static (Vector3, Quaternion) VirtualOffset(Vector3 t, Quaternion r, Vector3 pivot, Vector3 carryLeft, Vector3 carryTurnLeft)
    {
        var turn = RotationFromVector(carryTurnLeft);
        var rv = Quaternion.Normalize(turn * r);
        Vector3 head = t + Vector3.Transform(pivot, r) + carryLeft;
        return (head - Vector3.Transform(pivot, rv), rv);
    }

    /// <summary>The turn rate to command so that the virtual offset follows the plan while the driver's carry still turns: conj(q_rem) rotates the plan's rate into the actual frame.</summary>
    public static Vector3 CarriedOmega(Vector3 omega, Vector3 carryTurnLeft) => Vector3.Transform(omega, Quaternion.Conjugate(RotationFromVector(carryTurnLeft)));

    private static bool Finite(Vector3 v) => float.IsFinite(v.X + v.Y + v.Z);
    private static bool Finite(Quaternion q) => float.IsFinite(q.X + q.Y + q.Z + q.W);
    private static bool Finite(Matrix34 m) => float.IsFinite(m.XX + m.XY + m.XZ + m.TX + m.YX + m.YY + m.YZ + m.TY + m.ZX + m.ZY + m.ZZ + m.TZ);
    private static bool Finite(CalibrationSnapshot c) => Finite(c.Origin) && (c.SeatedOrigin is not { } seated || Finite(seated)) && c.Corners.All(Finite);

    /// <summary>The turn about <paramref name="up"/> that is part of <paramref name="rotation"/> (its twist); identity when there is none (a copy of MainWindow.UprightPart: Core stays free of the window).</summary>
    private static Quaternion Twist(Vector3 up, Quaternion rotation)
    {
        var around = new Quaternion(up * Vector3.Dot(new Vector3(rotation.X, rotation.Y, rotation.Z), up), rotation.W);
        return around.LengthSquared() < 1e-12f ? Quaternion.Identity : Quaternion.Normalize(around);
    }

    private static Quaternion PositiveW(Quaternion q) => q.W < 0 ? Quaternion.Negate(q) : q;

    /// <summary>The basis kept a true rotation: the up axis stays as it is (a copy of the private one of CalibrationSnapshot).</summary>
    private static (Vector3 X, Vector3 Y, Vector3 Z) Orthonormal(Vector3 x, Vector3 y)
    {
        y = Vector3.Normalize(y);
        x = Vector3.Normalize(x - y * Vector3.Dot(x, y));
        return (x, y, Vector3.Cross(x, y));
    }

    /// <summary>The rotation as a rotation vector (axis times angle, radians), the short way round.</summary>
    private static Vector3 RotationVector(Quaternion q)
    {
        q = PositiveW(Quaternion.Normalize(q));
        var axis = new Vector3(q.X, q.Y, q.Z);
        float sine = axis.Length();
        if (sine < 1e-9f) return axis * 2;
        return axis / sine * (2 * MathF.Atan2(sine, q.W));
    }

    private static Vector3 Limited(Vector3 v, double limit)
    {
        double length = v.Length();
        return length > limit ? v * (float)(limit / length) : v;
    }

    /// <summary>One layer's share: the vertical and horizontal parts of the head move, and the turn split into twist about up and swing.</summary>
    private static (Vector3 Horizontal, double Vertical, double Psi, Quaternion Swing, double Tilt) Layer(Vector3 up, Vector3 delta, Quaternion rotation)
    {
        double vertical = Vector3.Dot(up, delta);
        Vector3 horizontal = delta - up * (float)vertical;
        var q = PositiveW(Quaternion.Normalize(rotation));
        var twist = Twist(up, q);
        double psi = 2 * Math.Atan2(Vector3.Dot(new Vector3(twist.X, twist.Y, twist.Z), up), twist.W);
        var swing = PositiveW(Quaternion.Normalize(Quaternion.Conjugate(twist) * q));
        double tilt = 2 * Math.Acos(Math.Min(1, Math.Abs(swing.W)));
        return (horizontal, vertical, psi, swing, tilt);
    }

    /// <summary>The plan for flying from <paramref name="start"/> to the start position, or null when there is nothing to fly or an input is not finite.</summary>
    public static SmoothReturn? Plan(in SmoothReturnStart start, SmoothReturnSettings settings)
    {
        if (!Finite(start.RawHead) || !Finite(start.RawHeadForward) || !Finite(start.DriverTranslation) || !Finite(start.DriverRotation) ||
            !Finite(start.Current) || !Finite(start.Start) || start.DriverRotation.LengthSquared() < 1e-6f) return null;
        double speed = Math.Max(1, settings.Speed), acceleration = Math.Max(1, settings.Acceleration);
        double sigma = Math.Clamp(settings.SmoothnessPercent, 0, 100) / 100.0;
        var plan = new SmoothReturn { toCalibration = start.Start, rawHead = start.RawHead };
        // The carry (nothing = a start at rest): not finite numbers count as none.
        var carry = start.Carry;
        double secondsLeft = double.IsFinite(carry.DriverSecondsLeft) ? Math.Max(0, carry.DriverSecondsLeft) : 0;
        double turnLeft = float.IsFinite(carry.DriverTurnLeft) ? Math.Max(0, carry.DriverTurnLeft) : 0;
        var brake = Finite(carry.Calibration.Velocity) && Finite(carry.Calibration.Omega) && double.IsFinite(carry.Calibration.Seconds + carry.Calibration.TurnSeconds) && double.IsFinite(carry.CalibrationAge) ? carry.Calibration : default;
        double age = brake.None ? 0 : Math.Max(0, carry.CalibrationAge);
        plan.driverSecondsLeft = secondsLeft;
        plan.calibrationCarry = brake;
        plan.calibrationAge = age;
        Matrix34 k0 = start.Current.Origin, s = start.Start.Origin;
        Vector3 up = Vector3.Normalize(s.Rotate(Vector3.UnitY)), p0 = start.RawHead;
        plan.up = up;
        Vector3 driverShift = start.DriverUsed ? start.DriverTranslation : Vector3.Zero;
        Quaternion driverTurn = start.DriverUsed ? Quaternion.Normalize(start.DriverRotation) : Quaternion.Identity;

        // Driver layer: from D0 to nothing. The head through it is h0.
        Vector3 h0 = driverShift + Vector3.Transform(p0, driverTurn);
        var driver = Layer(up, h0 - p0, driverTurn);
        plan.UsesCalibration = !k0.Matches(s) || !brake.None;
        (Vector3 Horizontal, double Vertical, double Psi, Quaternion Swing, double Tilt) calibration = (Vector3.Zero, 0, 0, Quaternion.Identity, 0);
        if (plan.UsesCalibration)
        {
            Vector3 moved = s.Transform(k0.Unrotate(h0 - k0.Position));
            var turn = FlightSteering.Orientation(s) * Quaternion.Conjugate(FlightSteering.Orientation(k0));
            calibration = Layer(up, moved - h0 + brake.Left(age), brake.TurnLeft(age) * turn); // a carried calibration motion is part of the layer's way: it goes on to its virtual stop first
            var currentCorners = start.Current.Corners;
            plan.rawCorners = [.. start.Start.Corners.Select(corner => s.Transform(corner))];
            plan.cornerGaps = currentCorners.Length == plan.rawCorners.Length
                ? [.. plan.rawCorners.Select((raw, i) => currentCorners[i] - k0.Unrotate(raw - k0.Position))]
                : [.. plan.rawCorners.Select(_ => Vector3.Zero)];
            plan.seatedFrom = SeatedUnder(start.Start, start.Current);
        }

        // The short way: the twists of the two layers add up; more than a half turn goes the other way round in one layer.
        (double psiD, double psiC) = (driver.Psi, calibration.Psi);
        double total = psiD + psiC;
        if (Math.Abs(total) > Math.PI)
        {
            double shift = -Math.Sign(total) * 2 * Math.PI;
            if (Math.Abs(psiD + shift) + Math.Abs(psiC) <= Math.Abs(psiD) + Math.Abs(psiC + shift) + 1e-9) psiD += shift; else psiC += shift;
            total = psiD + psiC;
        }
        plan.psiDriver = psiD;
        plan.psiCalibration = psiC;
        plan.psiTotal = total;
        plan.horizontalDriver = driver.Horizontal;
        plan.verticalDriver = driver.Vertical;
        plan.swingDriver = driver.Swing;
        plan.horizontalCalibration = calibration.Horizontal;
        plan.verticalCalibration = calibration.Vertical;
        plan.swingCalibration = calibration.Swing;

        Vector3 horizontal = driver.Horizontal + calibration.Horizontal;
        double d = horizontal.Length(), h = driver.Vertical + calibration.Vertical;
        double theta = Math.Abs(total) + driver.Tilt + calibration.Tilt;
        // Two layers can cancel each other in the seen head while each one still moves: the plan is sized by the larger of the total and each layer.
        double dPlan = Math.Max(d, Math.Max(driver.Horizontal.Length(), calibration.Horizontal.Length()));
        double hPlan = Math.Max(Math.Abs(h), Math.Max(Math.Abs(driver.Vertical), Math.Abs(calibration.Vertical)));
        double thetaPlan = Math.Max(theta, Math.Max(Math.Abs(psiD) + driver.Tilt, Math.Abs(psiC) + calibration.Tilt));
        if (dPlan < 1e-5) dPlan = 0; // a few micrometres are no way to fly: the touchdown Reset takes them
        if (hPlan < 1e-5) hPlan = 0;
        if (!double.IsFinite(dPlan) || !double.IsFinite(hPlan) || !double.IsFinite(thetaPlan)) return null;
        if (dPlan + hPlan < .001 && thetaPlan < 0.05 * Math.PI / 180 && secondsLeft <= 0 && brake.None) return null;
        plan.distancePlan = dPlan;
        plan.heightPlan = hPlan;
        plan.Distance = (float)d;
        plan.Height = (float)h;
        plan.TurnAngle = (float)theta;

        // Duration.
        double longTrip = SmootherPeakSlope * speed * speed / acceleration;
        double timeH = dPlan == 0 ? 0 : dPlan >= longTrip ? SmootherPeakSlope * speed / acceleration + dPlan / speed : 2 * Math.Sqrt(SmootherPeakSlope * dPlan / acceleration);
        double lambda = 0.3 * Math.Clamp(dPlan / Math.Max(hPlan, .001), 0, 1);
        double timeV = hPlan == 0 ? 0 : Math.Max(Math.Sqrt(SmootherPeakCurve * hPlan / acceleration), SmootherPeakSlope * hPlan / speed) / (1 - lambda);
        double w = 0.6 + 0.25 * sigma, turnRate = TurnRate(settings.SmoothnessPercent), turnAcceleration = TurnAcceleration(settings.SmoothnessPercent);
        double timeT = thetaPlan == 0 ? 0 : Math.Max(SmootherPeakSlope * thetaPlan / turnRate, Math.Sqrt(SmootherPeakCurve * thetaPlan / turnAcceleration)) / w;
        double time = Math.Max(MinSeconds, Math.Max(timeH, Math.Max(timeV, timeT)));
        time = Math.Max(time, Math.Max(secondsLeft, brake.End - age)); // never before a carry has come to rest
        if (settings.MaxSeconds > 0) time = Math.Min(time, settings.MaxSeconds);
        time = Math.Max(time, (2 * dPlan + 2.68 * hPlan) / DriverSpeedLimit);
        if (!double.IsFinite(time)) return null;
        plan.plannedSeconds = time;
        plan.turnFraction = w;
        plan.lambda = lambda;

        // Horizontal velocity profile: S ramp up for T_a, cruise at v_c, S ramp down for T_a.
        double ramp, cruise;
        if (time >= timeH)
        {
            if (2 * dPlan / time <= speed) (ramp, cruise) = (time / 2, 2 * dPlan / time); // no cruise: the gentlest fit
            else (ramp, cruise) = (time - dPlan / speed, speed);                           // cruise at the set speed
        }
        else
        {
            double disc = time * time - 7.5 * dPlan / acceleration;
            if (disc >= 0) { cruise = (time - Math.Sqrt(disc)) * acceleration / 3.75; ramp = SmootherPeakSlope * cruise / acceleration; } // keeps A, speed above the set speed
            else (ramp, cruise) = (time / 2, 2 * dPlan / time);                                                                           // A is exceeded
        }
        plan.rampSeconds = Math.Clamp(ramp, 1e-9, time / 2);
        plan.cruiseSpeed = cruise;

        // Bank: only on the driver, only while moving and turning, never when looking straight up or down.
        bool driverMoves = driverShift.Length() >= 1e-4f || 2 * Math.Acos(Math.Min(1, Math.Abs(driverTurn.W))) >= 1e-4;
        Vector3 forward = start.RawHeadForward;
        Vector3 flat = forward.LengthSquared() > 0 ? Vector3.Normalize(forward) : forward;
        flat -= up * Vector3.Dot(flat, up);
        // A carried spin and an opposite bank would contradict each other: no bank while more than 2 degrees of carried turn are left.
        double carriedTurn = turnLeft + OffsetAngleOf(brake.TurnLeft(age));
        if (start.DriverUsed && driverMoves && d >= .001 && flat.Length() >= 0.1f && Math.Abs(total) > 0 && carriedTurn <= 2 * Math.PI / 180)
        {
            double turnSeconds = w * time, bankLimit = BankDegrees * Math.PI / 180;
            double radius = SmootherPeakSlope * Math.Abs(total) / turnSeconds;
            plan.bankPeak = bankLimit * Math.Tanh(plan.HorizontalSpeed(turnSeconds / 2) * radius / (Gravity * bankLimit)) * Math.Min(1, turnSeconds / 2);
            plan.bankAxis = Vector3.Normalize(flat);
        }
        plan.UsesDriver = start.DriverUsed && (driverMoves || plan.bankPeak > 0 || secondsLeft > 0);
        return plan;
    }

    private static double OffsetAngleOf(Quaternion q) => 2 * Math.Atan2(new Vector3(q.X, q.Y, q.Z).Length(), Math.Abs(q.W));

    /// <summary>How long the driver's own carry still runs at the start (seconds); the flight is never over before.</summary>
    public double DriverSecondsLeft => driverSecondsLeft;

    /// <summary>The horizontal speed (m/s) of the head at time <paramref name="t"/>.</summary>
    private double HorizontalSpeed(double t)
    {
        if (distancePlan <= 0 || t <= 0 || t >= plannedSeconds) return 0;
        if (t < rampSeconds) return cruiseSpeed * Smoother(t / rampSeconds);
        if (t > plannedSeconds - rampSeconds) return cruiseSpeed * Smoother((plannedSeconds - t) / rampSeconds);
        return cruiseSpeed;
    }

    /// <summary>s_h: the share of the horizontal way done (0..1; 1 when there is no horizontal way).</summary>
    public double HorizontalProgress(double t)
    {
        if (distancePlan <= 0 || t >= plannedSeconds) return 1;
        if (t <= 0) return 0;
        double done = t <= rampSeconds ? cruiseSpeed * rampSeconds * SmootherIntegral(t / rampSeconds)
            : t >= plannedSeconds - rampSeconds ? distancePlan - cruiseSpeed * rampSeconds * SmootherIntegral((plannedSeconds - t) / rampSeconds)
            : cruiseSpeed * (rampSeconds / 2 + t - rampSeconds);
        return Math.Clamp(done / distancePlan, 0, 1);
    }

    /// <summary>s_v: the share of the height done; it starts after λT and settles in the last 70% (like a plane coming down).</summary>
    public double VerticalProgress(double t) => Smoother((t - lambda * plannedSeconds) / ((1 - lambda) * plannedSeconds));

    /// <summary>u: the share of the turn (and tilt) done; 1 from wT on.</summary>
    public double TurnProgress(double t) => Smoother(t / TurnEnd);

    /// <summary>β: the bank angle in radians (positive = left roll; a right turn rolls right, so it is negative). 0 at the start and from wT on, at most 5 degrees.</summary>
    public double BankAngle(double t)
    {
        if (bankPeak <= 0) return 0;
        double x = Math.Clamp(t / TurnEnd, 0, 1), curve = 16 * x * x * (1 - x) * (1 - x);
        return -Math.Sign(psiTotal) * bankPeak * curve;
    }

    private Quaternion LayerRotation(double psi, Quaternion swing, double u) =>
        Quaternion.Normalize(Quaternion.CreateFromAxisAngle(up, (float)(psi * (1 - u))) * (u >= 1 ? Quaternion.Identity : Quaternion.Slerp(swing, Quaternion.Identity, (float)u)));

    private Vector3 DriverShift(double horizontalProgress, double verticalProgress) =>
        horizontalDriver * (float)(1 - horizontalProgress) + up * (float)(verticalDriver * (1 - verticalProgress));

    /// <summary>The driver's offset at time <paramref name="t"/> (the seen head stays on its straight line); exactly nothing from T on.</summary>
    public (Vector3 Translation, Quaternion Rotation) DriverAt(double t)
    {
        if (t >= plannedSeconds) return (Vector3.Zero, Quaternion.Identity);
        t = Math.Max(0, t);
        var rotation = LayerRotation(psiDriver, swingDriver, TurnProgress(t));
        if (bankPeak > 0) rotation = Quaternion.Normalize(rotation * Quaternion.CreateFromAxisAngle(bankAxis, (float)-BankAngle(t)));
        return (rawHead + DriverShift(HorizontalProgress(t), VerticalProgress(t)) - Vector3.Transform(rawHead, rotation), rotation);
    }

    /// <summary>The calibration to show at time <paramref name="t"/>; the starting calibration itself from T on; null when the calibration does not move.</summary>
    public CalibrationSnapshot? CalibrationAt(double t)
    {
        if (!UsesCalibration) return null;
        if (t >= plannedSeconds) return toCalibration;
        t = Math.Max(0, t);
        double u = TurnProgress(t), progress = HorizontalProgress(t);
        var back = Quaternion.Conjugate(LayerRotation(psiCalibration, swingCalibration, u));
        Vector3 pivot = rawHead + DriverShift(progress, VerticalProgress(t));
        Vector3 shift = horizontalCalibration * (float)(1 - progress) + up * (float)(verticalCalibration * (1 - VerticalProgress(t)));
        if (!calibrationCarry.None)
        {
            // The plan flew from the virtual stop point: the real layer is that, less the carry that has not come yet (R_C = conj(TurnLeft) R', Delta_C = Delta' - Left).
            back = Quaternion.Normalize(back * calibrationCarry.TurnLeft(calibrationAge + t));
            shift -= calibrationCarry.Left(calibrationAge + t);
        }
        var to = seatedFrom is { } from ? toCalibration! with { SeatedOrigin = SeatedAt(from, toCalibration!.SeatedOrigin!.Value, t) } : toCalibration!;
        return Shown(to, rawCorners, cornerGaps, (float)(1 - progress), back, pivot, shift);
    }

    /// <summary>
    /// The shown seated origin seen through the start (S K^-1), so that the layer's way back from the start shows it again at the flight's beginning; null when that is the start's own
    /// (or one of the two has none). They differ when SteamVR's seated origin alone was reset under a held movement: the start has the new one, the screen is still moved.
    /// </summary>
    private static Matrix34? SeatedUnder(CalibrationSnapshot start, CalibrationSnapshot current)
    {
        if (start.SeatedOrigin is not { } to || current.SeatedOrigin is not { } seen) return null;
        Matrix34 s = start.Origin, k = current.Origin;
        Vector3 Axis(Vector3 a) => s.Rotate(k.Unrotate(seen.Rotate(a)));
        var from = Matrix34.FromBasis(Axis(Vector3.UnitX), Axis(Vector3.UnitY), Axis(Vector3.UnitZ), s.Transform(k.Unrotate(seen.Position - k.Position)));
        return from.Matches(to) ? null : from;
    }

    /// <summary>The seated origin on its way from <paramref name="from"/> to the start's: flat, up and turn each go with their share of the flight.</summary>
    private Matrix34 SeatedAt(Matrix34 from, Matrix34 to, double t)
    {
        Vector3 gap = from.Position - to.Position, high = up * Vector3.Dot(up, gap);
        // A turn in place has no horizontal way (HorizontalProgress is 1 at once): the flat part goes with the turn.
        double flat = distancePlan > 0 ? 1 - HorizontalProgress(t) : 1 - TurnProgress(t);
        Vector3 position = to.Position + (gap - high) * (float)flat + high * (float)(1 - VerticalProgress(t));
        var turn = Quaternion.Slerp(FlightSteering.Orientation(from), FlightSteering.Orientation(to), (float)TurnProgress(t));
        return Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, turn), Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn), position);
    }

    /// <summary>The starting calibration moved back by a layer's remaining motion: <paramref name="back"/> turns (about <paramref name="pivot"/>) after the head's way <paramref name="shift"/> is taken out.</summary>
    private static CalibrationSnapshot Shown(CalibrationSnapshot to, Vector3[] rawCorners, Vector3[] cornerGaps, float gapShare, Quaternion back, Vector3 pivot, Vector3 shift)
    {
        Vector3 Moved(Vector3 point) => Vector3.Transform(point - pivot - shift, back) + pivot;
        Matrix34 s = to.Origin;
        var (ax, ay, az) = Orthonormal(Vector3.Transform(s.Rotate(Vector3.UnitX), back), Vector3.Transform(s.Rotate(Vector3.UnitY), back));
        var origin = Matrix34.FromBasis(ax, ay, az, Moved(s.Position));
        Matrix34? seated = to.SeatedOrigin is { } pose
            ? Matrix34.FromBasis(Vector3.Transform(pose.Rotate(Vector3.UnitX), back), Vector3.Transform(pose.Rotate(Vector3.UnitY), back),
                Vector3.Transform(pose.Rotate(Vector3.UnitZ), back), Moved(pose.Position))
            : null;
        var corners = new Vector3[rawCorners.Length];
        for (int i = 0; i < corners.Length; i++) corners[i] = origin.Unrotate(rawCorners[i] - origin.Position) + cornerGaps[i] * gapShare;
        return new CalibrationSnapshot(origin, corners, seated);
    }

    /// <summary>The corners of <paramref name="start"/> in raw space and how far the current calibration's corners are from where that raw place maps under it.</summary>
    private static (Vector3[] Raw, Vector3[] Gaps) CornerData(CalibrationSnapshot start, CalibrationSnapshot current)
    {
        Matrix34 s = start.Origin, k = current.Origin;
        var raw = start.Corners.Select(corner => s.Transform(corner)).ToArray();
        var gaps = current.Corners.Length == raw.Length ? raw.Select((r, i) => current.Corners[i] - k.Unrotate(r - k.Position)).ToArray() : raw.Select(_ => Vector3.Zero).ToArray();
        return (raw, gaps);
    }

    /// <summary>The calibration layer of <paramref name="shown"/> about <paramref name="head"/>: where the head goes (minus where it is) and the turn, both raw to raw (C = S K^-1).</summary>
    private static (Vector3 Delta, Quaternion Turn) CalibrationLayerState(CalibrationSnapshot start, CalibrationSnapshot shown, Vector3 head)
    {
        Matrix34 s = start.Origin, k = shown.Origin;
        return (s.Transform(k.Unrotate(head - k.Position)) - head, FlightSteering.Orientation(s) * Quaternion.Conjugate(FlightSteering.Orientation(k)));
    }

    /// <summary>
    /// The calibration layer's own rate right now: how fast the head's place (<paramref name="seenHead"/>, raw) and the layer's turn change when the shown calibration goes from
    /// <paramref name="now"/> to <paramref name="next"/> in <paramref name="seconds"/> (a preview glide or transition about to carry on). The way is Delta = S K^-1 head - head, the turn S K^-1's.
    /// </summary>
    public static (Vector3 Velocity, Vector3 Omega) CalibrationRate(CalibrationSnapshot start, CalibrationSnapshot now, CalibrationSnapshot next, Vector3 seenHead, double seconds)
    {
        if (!(seconds > 0) || !Finite(seenHead) || !Finite(start) || !Finite(now) || !Finite(next)) return (Vector3.Zero, Vector3.Zero);
        var (d0, q0) = CalibrationLayerState(start, now, seenHead);
        var (d1, q1) = CalibrationLayerState(start, next, seenHead);
        var velocity = (d1 - d0) / (float)seconds;
        var omega = RotationVector(q1 * Quaternion.Conjugate(q0)) / (float)seconds;
        return Finite(velocity) && Finite(omega) ? (velocity, omega) : (Vector3.Zero, Vector3.Zero);
    }

    /// <summary>
    /// The calibration to show <paramref name="t"/> seconds after a start whose carried calibration motion goes on without a plan: <paramref name="current"/> (the shown one at the start) moved on by
    /// <paramref name="carry"/> braking to rest, about <paramref name="seenHead"/>. At 0 it is <paramref name="current"/>; its layer's rate at 0 is the carry's.
    /// </summary>
    public static CalibrationSnapshot CarriedCalibration(CalibrationSnapshot start, CalibrationSnapshot current, Vector3 seenHead, CarryBrake carry, double t)
    {
        t = Math.Max(0, t);
        if (SeatedUnder(start, current) is { } from) start = start with { SeatedOrigin = from };
        var (delta, turn) = CalibrationLayerState(start, current, seenHead);
        delta += carry.Left(0) - carry.Left(t);
        var layer = Quaternion.Normalize(carry.TurnLeft(0) * Quaternion.Conjugate(carry.TurnLeft(t)) * turn);
        var (raw, gaps) = CornerData(start, current);
        return Shown(start, raw, gaps, 1, Quaternion.Conjugate(layer), seenHead, delta);
    }

    /// <summary>
    /// The driver's flight block (velocity, turn rate) for the step from <paramref name="now"/> to <paramref name="next"/> (<paramref name="dt"/> seconds apart): the plan's own
    /// movement of the seen pivot plus a slow pull towards the plan from the offset read back (<paramref name="measured"/>, null when it is stale or the head is not tracked).
    /// </summary>
    public static (Vector3 Velocity, Vector3 Omega) Servo((Vector3 Translation, Quaternion Rotation) now, (Vector3 Translation, Quaternion Rotation) next, double dt,
        (Vector3 Translation, Quaternion Rotation)? measured, Vector3 pivot)
    {
        if (!(dt > 0) || !Finite(pivot)) return (Vector3.Zero, Vector3.Zero);
        Vector3 Seen((Vector3 Translation, Quaternion Rotation) pose) => pose.Translation + Vector3.Transform(pivot, pose.Rotation);
        Vector3 velocity = (Seen(next) - Seen(now)) / (float)dt;
        Vector3 omega = RotationVector(next.Rotation * Quaternion.Conjugate(now.Rotation)) / (float)dt;
        if (measured is { } read)
        {
            velocity += Limited((Seen(now) - Seen(read)) * (float)FeedbackGain, Math.Max(0.5, 0.25 * velocity.Length()));
            omega += Limited(RotationVector(now.Rotation * Quaternion.Conjugate(read.Rotation)) * (float)FeedbackGain, Math.Max(0.3, 0.25 * omega.Length()));
        }
        velocity = Limited(velocity, 1000);
        omega = Limited(omega, 50);
        return Finite(velocity) && Finite(omega) ? (velocity, omega) : (Vector3.Zero, Vector3.Zero);
    }

    /// <summary>True when the offset read back is where a touchdown is: the head within 5 mm and the turn under 0.1 degrees.</summary>
    public static bool Landed(Vector3 translation, Quaternion rotation, Vector3 pivot)
    {
        if (!Finite(translation) || !Finite(rotation) || !Finite(pivot) || rotation.LengthSquared() < 1e-6f) return false;
        rotation = Quaternion.Normalize(rotation);
        double angle = 2 * Math.Acos(Math.Min(1, Math.Abs(rotation.W)));
        return (translation + Vector3.Transform(pivot, rotation) - pivot).Length() < .005 && angle < 0.1 * Math.PI / 180;
    }

    private static readonly int[] SmoothnessLadder = [.. Series(0, 100, 10)];

    private static IEnumerable<int> Series(int from, int to, int step) { for (int value = from; value <= to; value += step) yield return value; }

    /// <summary>Up = the smallest ladder value above the value, down = the largest below it; at a limit it stays at the limit.</summary>
    private static int Step(int[] ladder, int value, bool up)
    {
        if (up) foreach (int rung in ladder) { if (rung > value) return rung; }
        else for (int i = ladder.Length - 1; i >= 0; i--) { if (ladder[i] < value) return ladder[i]; }
        return up ? ladder[^1] : ladder[0];
    }

    /// <summary>One step of 1 inside min..max; at a limit it stays, a value outside goes to the nearest limit.</summary>
    private static int StepByOne(int value, bool up, int min, int max) => Math.Clamp(up ? (int)Math.Min((long)value + 1, max) : (int)Math.Max((long)value - 1, min), min, max);

    public static int StepSpeed(int value, bool up) => StepByOne(value, up, AppSettings.MinSmoothResetSpeed, AppSettings.MaxSmoothResetSpeed);
    public static int StepAcceleration(int value, bool up) => StepByOne(value, up, AppSettings.MinSmoothResetAcceleration, AppSettings.MaxSmoothResetAcceleration);
    public static int StepSmoothness(int value, bool up) => Step(SmoothnessLadder, value, up);

    /// <summary>Max flight time: Off (0), then 3 .. 300 seconds in steps of 1. Down from 3 is Off, down from Off stays Off, up from Off is 3; a value of 0 or less is Off.</summary>
    public static int StepMaxSeconds(int value, bool up)
    {
        if (value <= 0) return up ? AppSettings.MinSmoothResetMaxSeconds : 0;
        if (!up && value <= AppSettings.MinSmoothResetMaxSeconds) return 0;
        return StepByOne(value, up, AppSettings.MinSmoothResetMaxSeconds, AppSettings.MaxSmoothResetMaxSeconds);
    }
}
