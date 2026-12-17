// Program: self-test checks for the Rubber Band gimmick (topic TestRubberBand): the pure law in src/Core/RubberBand.cs (Zeta overshoot, the exact Transition against a numeric integration, determinant, constants).
internal static partial class Program
{
    private static void TestRubberBand()
    {
        RubberBandLawChecks();
        RubberBandSettingsChecks();
        RubberBandRegistryChecks();
        RubberBandPageChecks();
        RubberBandStepperChecks();
        RubberBandWristChecks();
        RubberBandOnOffChecks();
        RubberBandLiveChecks();
    }

    // x'' + C x' + w^2 x = 0 by RK4 with a fine step (the reference for Transition).
    private static (double X, double V) RubberBandIntegrate(double omega, double damping, double x0, double v0, double seconds, double step = 1e-4)
    {
        double x = x0, v = v0;
        int steps = (int)Math.Round(seconds / step);
        double h = seconds / steps;
        double Acc(double px, double pv) => -damping * pv - omega * omega * px;
        for (int i = 0; i < steps; i++)
        {
            double k1x = v, k1v = Acc(x, v);
            double k2x = v + h / 2 * k1v, k2v = Acc(x + h / 2 * k1x, v + h / 2 * k1v);
            double k3x = v + h / 2 * k2v, k3v = Acc(x + h / 2 * k2x, v + h / 2 * k2v);
            double k4x = v + h * k3v, k4v = Acc(x + h * k3x, v + h * k3v);
            x += h / 6 * (k1x + 2 * k2x + 2 * k3x + k4x);
            v += h / 6 * (k1v + 2 * k2v + 2 * k3v + k4v);
        }
        return (x, v);
    }

    private static void RubberBandLawChecks()
    {
        // ---- Zeta: the first overshoot from rest is exactly S percent ----
        Check(RubberBand.Zeta(0) == 1 && RubberBand.Zeta(-5) == 1 && RubberBand.Zeta(double.NaN) == 1,
            "Rubber Band law: Springiness 0 (or below, or not a number) gives zeta 1 (critical, no overshoot)");
        Check(Math.Abs(RubberBand.Zeta(30) - 0.35785) < 1e-4 && RubberBand.Zeta(100) == 0 && RubberBand.Zeta(140) == 0 && RubberBand.Zeta(99) > 0,
            $"Rubber Band law: Zeta(30) = 0.35785 and Springiness 100 (and above) gives 0, an undamped swing (got {RubberBand.Zeta(30):F5})");
        bool zetaFalls = true;
        for (int s = 1; s <= 100; s++) zetaFalls &= RubberBand.Zeta(s) < RubberBand.Zeta(s - 1) && (RubberBand.Zeta(s) > 0 || s == 100);
        Check(zetaFalls, "Rubber Band law: Zeta falls with every Springiness percent and is 0 only at 100");
        string overshoots = "";
        foreach (int s in new[] { 5, 10, 30, 50, 80, 95, 99, 100 })
        {
            double omega = RubberBand.Omega(100), c = RubberBand.Damping(s, 100, 0);
            // From rest at 1 the first minimum of x is -S / 100: walk Transition in 1 ms steps until x turns back up.
            var (a, b, cc, d) = RubberBand.Transition(omega, c, 1e-3);
            double x = 1, v = 0, low = 0;
            for (int i = 0; i < 20000 && (x > 0 || v < 0); i++)
            {
                (x, v) = (a * x + b * v, cc * x + d * v);
                low = Math.Min(low, x);
            }
            if (Math.Abs(-low - s / 100.0) > 0.002 * s / 100.0 + 1e-6) overshoots += $" S{s}:{-low:F5}";
        }
        Check(overshoots.Length == 0, "Rubber Band law: the first overshoot from rest is S % of the release distance for Springiness 5..100 (within 0.2 %); off:" + overshoots);

        // ---- Omega, Drag, Damping, Gravity ----
        static bool Near(double a, double b) => Math.Abs(a - b) < 1e-12;
        Check(Near(RubberBand.Omega(1), 0.0468) && Near(RubberBand.Omega(5), 0.234) && Near(RubberBand.Omega(10), 0.468) && Near(RubberBand.Omega(35), 1.638) && Near(RubberBand.Omega(85), 3.978) && Near(RubberBand.Omega(100), 4.68) &&
            Near(RubberBand.Omega(0), 0.0468) && Near(RubberBand.Omega(500), 4.68) && Near(RubberBand.Omega(double.NaN), 0.0468) && RubberBand.Omega(1) >= 0.01 && RubberBand.MinStrength == 1 &&
            Near(RubberBand.Omega(100), 0.12 * 39) && Near(RubberBand.Omega(35), 0.12 * 13.65),
            "Rubber Band law: Omega = 0.0468 * strength rad/s (1 gives 0.0468, 10 gives 0.468, 35 gives 1.638, 100 gives 4.68 = the first scale's 39 %; the driver's lowest is 0.01), strength clamped to 1..100");
        Check(RubberBand.Drag(0) == 0 && Math.Abs(RubberBand.Drag(50) - Math.Log(2)) < 1e-12 && RubberBand.Drag(100) == 6.9078 && RubberBand.Drag(250) == 6.9078 && RubberBand.Drag(-4) == 0 && RubberBand.Drag(double.NaN) == 0,
            "Rubber Band law: Drag = -ln(1 - R / 100) per second (0 gives 0, 50 gives ln 2, 100 and above 6.9078)");
        Check(Math.Abs(RubberBand.Drag(99) - -Math.Log(0.01)) < 1e-12 && RubberBand.Drag(99) < RubberBand.Drag(100),
            "Rubber Band law: Drag(99) = -ln 0.01 and stays below the 100 % value");
        double damping = RubberBand.Damping(30, 100, 0);
        Check(Math.Abs(damping - 2 * RubberBand.Zeta(30) * 4.68) < 1e-12 && Math.Abs(RubberBand.Damping(30, 100, 50) - (damping + Math.Log(2))) < 1e-12
            && Near(RubberBand.Damping(0, 100, 0), 9.36) && Near(RubberBand.Damping(0, 100, 100), 2 * 4.68 + 6.9078) && Near(RubberBand.Damping(0, 1, 0), 0.0936),
            "Rubber Band law: Damping = 2 * zeta * omega + drag (Springiness 0 at strength 100 gives 9.36, at strength 1 gives 0.0936, the resistance adds its drag)");

        // ---- Turn: what Return rotation and Rotation resistance put into the block (2.2 of the design) ----
        {
            double spring = 2 * RubberBand.Zeta(30) * RubberBand.Omega(35);
            string wrong = "";
            void Want(string name, RubberBand.TurnPlan got, bool keep, bool free, double wantDamping)
            {
                if (got.KeepTurn != keep || got.FreeTurn != free || Math.Abs(got.TurnDamping - wantDamping) > 1e-12) wrong += $" {name}: {got};";
            }
            // 3D mode on, Return rotation on: the spring plus the resistance's drag; 100 % keeps the turn at once.
            Want("3D on, return on, 0", RubberBand.Turn(true, true, 30, 35, 0), false, false, spring);
            Want("3D on, return on, 50", RubberBand.Turn(true, true, 30, 35, 50), false, false, spring + Math.Log(2));
            Want("3D on, return on, 99", RubberBand.Turn(true, true, 30, 35, 99), false, false, spring + RubberBand.Drag(99));
            Want("3D on, return on, 100", RubberBand.Turn(true, true, 30, 35, 100), true, false, spring);
            // 3D mode on, Return rotation off: a free turn that only the resistance's drag slows; 100 % stops it at once.
            Want("3D on, return off, 0", RubberBand.Turn(true, false, 30, 35, 0), false, true, 0);
            Want("3D on, return off, 50", RubberBand.Turn(true, false, 30, 35, 50), false, true, Math.Log(2));
            Want("3D on, return off, 99", RubberBand.Turn(true, false, 30, 35, 99), false, true, RubberBand.Drag(99));
            Want("3D on, return off, 100", RubberBand.Turn(true, false, 30, 35, 100), true, false, spring);
            // 3D mode off: the resistance does nothing; Return rotation on = the spring, off = keep the turn (as before).
            foreach (double r in new[] { 0.0, 50, 100 })
            {
                Want($"3D off, return on, {r}", RubberBand.Turn(false, true, 30, 35, r), false, false, spring);
                Want($"3D off, return off, {r}", RubberBand.Turn(false, false, 30, 35, r), true, false, spring);
            }
            // Springiness 100 has no damping of its own: a returning turn still sends the tiny one, never 0 (the driver would take the position's damping for it).
            Want("springiness 100, return on, 0", RubberBand.Turn(true, true, 100, 35, 0), false, false, RubberBand.MinTurnDamping);
            Want("springiness 100, return on, 50", RubberBand.Turn(true, true, 100, 35, 50), false, false, Math.Log(2));
            Want("springiness 100, return off, 0", RubberBand.Turn(true, false, 100, 35, 0), false, true, 0);
            Want("not a number counts as 0", RubberBand.Turn(true, false, 30, 35, double.NaN), false, true, 0);
            Check(wrong.Length == 0, "Rubber Band law: Turn(3D, Return rotation, R) = every row of the mapping (R 100 keeps the turn, free turn with Return rotation off, spring + drag with it on, 3D off ignores R):" + wrong);
        }
        Check(RubberBand.GravityMs2(0) == 0 && RubberBand.GravityMs2(100) == 9.80665 && Math.Abs(RubberBand.GravityMs2(50) - 9.80665 / 2) < 1e-12 && RubberBand.GravityMs2(double.NaN) == 0,
            "Rubber Band law: GravityMs2 = 9.80665 * percent / 100 (not a number gives 0)");

        // ---- Transition against a numeric integration: under-damped, critical, over-damped ----
        var cases = new (string Name, double Omega, double C)[]
        {
            ("under", 5, 2), ("under strong", 12, 3), ("under light", 2.5, 0.05), ("default", RubberBand.Omega(35), RubberBand.Damping(30, 35, 0)), ("softest", RubberBand.Omega(1), RubberBand.Damping(30, 1, 0)), ("softest critical", RubberBand.Omega(1), RubberBand.Damping(0, 1, 0)),
            ("critical", 5, 10), ("critical slow", 2.5, 5), ("over", 5, 20), ("over heavy", 7, 200), ("over light", 5, 10.5),
        };
        string bad = "";
        foreach (var (name, omega, c) in cases)
        {
            foreach (double dt in new[] { 0.001, 0.0111, 0.033, 0.1, 0.5 })
            {
                var (a, b, cc, d) = RubberBand.Transition(omega, c, dt);
                foreach (var (x0, v0) in new[] { (1.0, 0.0), (0.3, -2.0), (-0.7, 1.5), (0.0, 3.0) })
                {
                    var (rx, rv) = RubberBandIntegrate(omega, c, x0, v0, dt);
                    double ex = a * x0 + b * v0, ev = cc * x0 + d * v0;
                    if (Math.Abs(ex - rx) > 1e-7 || Math.Abs(ev - rv) > 1e-6) bad += $" {name}/dt{dt}/({x0},{v0}): x {ex:G6} vs {rx:G6}, v {ev:G6} vs {rv:G6};";
                }
            }
        }
        Check(bad.Length == 0, "Rubber Band law: Transition matches an RK4 integration (1e-4 s steps) for under-damped, critical and over-damped springs, dt 1 ms .. 0.5 s:" + bad);

        // ---- Across the critical band: no jump from one branch to the next ----
        string jumps = "";
        double wc = 5;
        foreach (double dt in new[] { 0.0111, 0.1, 0.4 })
        {
            (double A, double B, double C, double D)? last = null;
            foreach (double eps in new[] { -1e-3, -1e-5, -1e-6, -1e-7, 0, 1e-7, 1e-6, 1e-5, 1e-3 })
            {
                var t = RubberBand.Transition(wc, 2 * wc * (1 + eps), dt);
                if (last is { } l && (Math.Abs(t.A - l.A) > 2e-3 || Math.Abs(t.B - l.B) > 2e-3 || Math.Abs(t.C - l.C) > 2e-2 || Math.Abs(t.D - l.D) > 2e-3))
                    jumps += $" dt{dt}/eps{eps}: {t} after {l};";
                if (!(double.IsFinite(t.A) && double.IsFinite(t.B) && double.IsFinite(t.C) && double.IsFinite(t.D))) jumps += $" dt{dt}/eps{eps}: not finite;";
                last = t;
            }
        }
        Check(jumps.Length == 0, "Rubber Band law: Transition is continuous across the critical band (damping 2 * omega within 1e-3 relative) and always finite:" + jumps);
        // the three branches meet right at the band edges
        double band = RubberBand.CriticalBand;
        var inside = RubberBand.Transition(wc, 2 * wc * Math.Sqrt(1 - band * 0.5), 0.1);
        var below = RubberBand.Transition(wc, 2 * wc * Math.Sqrt(1 - band * 1.5), 0.1);
        var above = RubberBand.Transition(wc, 2 * wc * Math.Sqrt(1 + band * 1.5), 0.1);
        Check(Math.Abs(inside.A - below.A) < 1e-5 && Math.Abs(inside.A - above.A) < 1e-5 && Math.Abs(inside.D - below.D) < 1e-5 && Math.Abs(inside.D - above.D) < 1e-5,
            "Rubber Band law: the critical form agrees with the under-damped and over-damped forms at the edges of its band");

        // ---- Determinant = exp(-C dt), identity for dt <= 0, steps compose ----
        string dets = "";
        foreach (var (name, omega, c) in cases)
            foreach (double dt in new[] { 0.0005, 0.0111, 0.1, 1, 3 })
            {
                var (a, b, cc, d) = RubberBand.Transition(omega, c, dt);
                double det = a * d - b * cc, want = Math.Exp(-c * dt);
                if (Math.Abs(det - want) > 1e-9 * Math.Max(1, Math.Abs(want)) + 1e-12) dets += $" {name}/dt{dt}: {det:G8} vs {want:G8};";
            }
        Check(dets.Length == 0, "Rubber Band law: the determinant of Transition is exp(-C dt) in every branch:" + dets);
        Check(RubberBand.Transition(5, 3, 0) == (1, 0, 0, 1) && RubberBand.Transition(5, 3, -0.2) == (1, 0, 0, 1) && RubberBand.Transition(5, 3, double.NaN) == (1, 0, 0, 1),
            "Rubber Band law: Transition with dt 0, negative or not a number is the identity");
        string compose = "";
        foreach (var (name, omega, c) in cases)
        {
            var one = RubberBand.Transition(omega, c, 0.3);
            var p = RubberBand.Transition(omega, c, 0.1);
            var q = RubberBand.Transition(omega, c, 0.2);
            // q after p: x1 = a_q (a_p x + b_p v) + b_q (c_p x + d_p v), ...
            double a = q.A * p.A + q.B * p.C, b = q.A * p.B + q.B * p.D, cc = q.C * p.A + q.D * p.C, d = q.C * p.B + q.D * p.D;
            if (Math.Abs(a - one.A) > 1e-9 || Math.Abs(b - one.B) > 1e-9 || Math.Abs(cc - one.C) > 1e-9 || Math.Abs(d - one.D) > 1e-9) compose += " " + name;
        }
        Check(compose.Length == 0, "Rubber Band law: two steps (0.1 s then 0.2 s) equal one 0.3 s step, so the pose rate does not matter:" + compose);
    }
}
