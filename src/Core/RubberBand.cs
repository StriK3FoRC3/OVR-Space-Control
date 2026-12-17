// RubberBand: the pure physics law of the Rubber Band gimmick (spring constants from the settings, exact damped-spring step); all in double, no OpenVR or WinForms. The driver (Driver.cpp stepBand) has the same maths in C++.

/// <summary>
/// The band pulls the driver offset back to its anchor like a damped spring: x'' + C x' + omega^2 x = 0, per axis and for the rotation vector.
/// The settings become constants here: Springiness gives the damping ratio, Band strength the spring frequency, Movement resistance an extra
/// drag of the position, Rotation resistance one of the turn. <see cref="Transition"/> is exact for any step, so the result does not depend on the pose rate.
/// </summary>
internal static class RubberBand
{
    /// <summary>Highest Springiness percent: a damping ratio of 0, the band swings on for ever unless a resistance slows it.</summary>
    public const double MaxSpringiness = 100;

    /// <summary>The smallest turn damping (1/s) sent for a returning turn: the driver reads 0 as "older app" and would take the position's damping instead. It slows nothing you can see (0.4 % in an hour).</summary>
    public const double MinTurnDamping = 1e-6;

    /// <summary>Band strength range in percent.</summary>
    public const double MinStrength = 1, MaxStrength = 100;

    /// <summary>The drag that stands for "resistance 100" (speed share lost per second: about 99.9 %).</summary>
    public const double MaxDrag = 6.9078;

    /// <summary>The relative width of the critical band around omega^2 (the same number in Driver.cpp).</summary>
    public const double CriticalBand = 1e-6;

    /// <summary>
    /// The damping ratio that makes the first overshoot from rest exactly S percent of the release distance:
    /// s = S / 100, L = ln(s), zeta = -L / sqrt(pi^2 + L^2). 0 (or not finite) gives 1 (no overshoot), 100 gives 0 (no loss).
    /// </summary>
    public static double Zeta(double springiness)
    {
        double s = (double.IsFinite(springiness) ? Math.Clamp(springiness, 0, MaxSpringiness) : 0) / 100;
        if (s <= 0) return 1;
        if (s >= 1) return 0;
        double l = Math.Log(s);
        return -l / Math.Sqrt(Math.PI * Math.PI + l * l);
    }

    /// <summary>The spring frequency in rad/s: 0.0468 * Band strength (1 gives 0.0468, the driver's lowest is 0.01; 35 gives 1.638, 100 gives 4.68: 1.3 times the scale before V20).</summary>
    public static double Omega(double strength) =>
        0.0468 * (double.IsFinite(strength) ? Math.Clamp(strength, MinStrength, MaxStrength) : MinStrength);

    /// <summary>The turn part of the band block: Keep turn (flag bit 2: the turn stays at once), Free turn (flag bit 3: no rotational spring, the spin carries on) and the turn damping C (1/s) of the rotation.</summary>
    public readonly record struct TurnPlan(bool KeepTurn, bool FreeTurn, double TurnDamping);

    /// <summary>
    /// How Return rotation and Rotation resistance (R, percent) become the block's turn words. 3D mode off: R does nothing, Return rotation on = the spring turns you back, off = the turn stays.
    /// 3D mode on: R 100 = the turn stops at once and stays (either switch state); Return rotation off, R below 100 = a free turn that only Drag(R) slows; on = the spring plus Drag(R) slows the turn back.
    /// </summary>
    public static TurnPlan Turn(bool rotate3D, bool returnRotation, double springiness, double strength, double turnResistance)
    {
        double spring = 2 * Zeta(springiness) * Omega(strength);
        if (!rotate3D) return new(!returnRotation, false, spring);
        if (turnResistance >= 100) return new(true, false, spring);
        return returnRotation ? new(false, false, Math.Max(MinTurnDamping, spring + Drag(turnResistance))) : new(false, true, Drag(turnResistance));
    }

    /// <summary>The Space Drag meaning of Movement resistance: the share of speed lost per second, as a rate (1/s).</summary>
    public static double Drag(double resistance)
    {
        if (!double.IsFinite(resistance) || resistance <= 0) return 0;
        return resistance >= 100 ? MaxDrag : -Math.Log(1 - resistance / 100);
    }

    /// <summary>The total damping C (1/s) of the equation: 2 * zeta * omega + drag.</summary>
    public static double Damping(double springiness, double strength, double resistance) =>
        2 * Zeta(springiness) * Omega(strength) + Drag(resistance);

    /// <summary>The Gravity setting (percent of 9.80665) in m/s^2.</summary>
    public static double GravityMs2(double percent) => 9.80665 * (double.IsFinite(percent) ? percent : 0) / 100;

    /// <summary>
    /// The exact step of x'' + C x' + omega^2 x = 0 over dt seconds: x1 = a x0 + b v0, v1 = c x0 + d v0.
    /// Under-damped, critical (|disc| within CriticalBand * omega^2) and over-damped each have their own closed form.
    /// A dt that is not above 0 gives the identity.
    /// </summary>
    public static (double A, double B, double C, double D) Transition(double omega, double damping, double dt)
    {
        if (!(dt > 0)) return (1, 0, 0, 1);
        double alpha = damping / 2;
        double w2 = omega * omega;
        double disc = alpha * alpha - w2;
        double band = CriticalBand * w2;
        if (disc < -band)
        {
            double wd = Math.Sqrt(-disc);
            double e = Math.Exp(-alpha * dt);
            double sin = Math.Sin(wd * dt), cos = Math.Cos(wd * dt);
            return (e * (cos + alpha / wd * sin), e * sin / wd, -e * w2 / wd * sin, e * (cos - alpha / wd * sin));
        }
        if (disc <= band)
        {
            double e = Math.Exp(-alpha * dt);
            return (e * (1 + alpha * dt), e * dt, -e * alpha * alpha * dt, e * (1 - alpha * dt));
        }
        double root = Math.Sqrt(disc);
        double r1 = -alpha + root, r2 = -alpha - root;
        double e1 = Math.Exp(r1 * dt), e2 = Math.Exp(r2 * dt);
        double gap = r1 - r2;
        return ((r1 * e2 - r2 * e1) / gap, (e1 - e2) / gap, r1 * r2 * (e2 - e1) / gap, (r1 * e1 - r2 * e2) / gap);
    }
}
