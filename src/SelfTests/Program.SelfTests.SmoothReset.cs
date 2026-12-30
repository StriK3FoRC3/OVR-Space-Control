// Self-tests: Smooth Reset motion law (easing, ladders, timing, layers, short way, bank, servo against a Driver.cpp flight model).
using System.Numerics;

internal static partial class Program
{
    private static readonly SmoothReturnSettings SrDefaults = new(50, 8, 50, 30);
    private static readonly int[] SrSpeeds = [1, 3, 8, 20, 50, 120, 300, 1000], SrAccelerations = [1, 4, 8, 16, 50], SrSmoothness = [0, 30, 50, 100], SrMaxSeconds = [0, 5, 30, 120];

    private static double SrRange(Random rng, double low, double high) => low + rng.NextDouble() * (high - low);
    private static Quaternion SrYaw(double radians) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)radians);
    private static bool SrNear(double a, double b, double tolerance) => Math.Abs(a - b) <= tolerance;
    private static bool SrSameTurn(Quaternion a, Quaternion b, float tolerance = 1e-5f) => MathF.Min((a - b).Length(), (a + b).Length()) < tolerance;
    private static double SrAngle(Quaternion q) { q = Quaternion.Normalize(q); return 2 * Math.Acos(Math.Min(1, Math.Abs(q.W))); }

    /// <summary>A play space origin turned about up by <paramref name="yawDegrees"/>, with a 2 m square boundary.</summary>
    private static CalibrationSnapshot SrCalibration(float x, float z, float yawDegrees, float height = 0)
    {
        var turn = SrYaw(yawDegrees * Math.PI / 180);
        var origin = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, turn), Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn), new Vector3(x, height, z));
        return new CalibrationSnapshot(origin, [new(-1, 0, -1), new(1, 0, -1), new(1, 0, 1), new(-1, 0, 1)]);
    }

    /// <summary>A start with only the driver offset: the head moved by <paramref name="delta"/> and turned by <paramref name="turn"/> about the world origin.</summary>
    private static SmoothReturnStart SrDriverStart(Vector3 delta, Quaternion turn, Vector3 head, Vector3 forward, bool driverUsed = true)
    {
        var calibration = SrCalibration(0, 0, 0);
        return new SmoothReturnStart(head + delta - Vector3.Transform(head, turn), turn, driverUsed, head, forward, calibration, calibration);
    }

    private static readonly Vector3 SrHead = new(.2f, 1.7f, -.1f), SrForward = -Vector3.UnitZ;

    private static SmoothReturn? SrPlanDistance(double distance, SmoothReturnSettings settings, Quaternion? turn = null) =>
        SmoothReturn.Plan(SrDriverStart(new((float)distance, 0, 0), turn ?? Quaternion.Identity, SrHead, SrForward), settings);

    private static SmoothReturn? SrPlanTurnInPlace(double degrees, SmoothReturnSettings settings) =>
        SmoothReturn.Plan(SrDriverStart(Vector3.Zero, SrYaw(degrees * Math.PI / 180), SrHead, SrForward), settings);

    /// <summary>The fastest the seen head goes (m/s), from the progress curve.</summary>
    private static double SrPeakSpeed(SmoothReturn plan, int samples = 20000)
    {
        double dt = plan.Duration / samples, peak = 0;
        for (int i = 1; i < samples; i++) peak = Math.Max(peak, (plan.HorizontalProgress((i + 1) * dt) - plan.HorizontalProgress((i - 1) * dt)) / (2 * dt) * plan.Distance);
        return peak;
    }

    // The closed forms of the duration, written again here (independent of SmoothReturn).
    private static double SrTimeH(double d, double v, double a) => d == 0 ? 0 : d >= 1.875 * v * v / a ? 1.875 * v / a + d / v : 2 * Math.Sqrt(1.875 * d / a);
    private static double SrTimeT(double theta, double percent)
    {
        double sigma = percent / 100, w = .6 + .25 * sigma, rate = SmoothReturn.TurnRate((int)percent), acceleration = SmoothReturn.TurnAcceleration((int)percent);
        return theta == 0 ? 0 : Math.Max(1.875 * theta / rate, Math.Sqrt(10 / Math.Sqrt(3) * theta / acceleration)) / w;
    }

    private static List<int> SrWalk(Func<int, bool, int> step, int start, bool up)
    {
        var values = new List<int> { start };
        while (step(values[^1], up) is var next && next != values[^1]) values.Add(next);
        return values;
    }

    private static SmoothReturnStart SrRandomStart(Random rng, bool calibrationLayer)
    {
        var head = new Vector3((float)SrRange(rng, -1, 1), (float)SrRange(rng, .5, 2), (float)SrRange(rng, -1, 1));
        double yaw = SrRange(rng, 0, 2 * Math.PI), direction = SrRange(rng, 0, 2 * Math.PI);
        var forward = new Vector3((float)Math.Sin(yaw), 0, (float)-Math.Cos(yaw));
        double distance = rng.NextDouble() < .1 ? 0 : Math.Pow(10, SrRange(rng, -1, 3.3));
        double height = rng.NextDouble() < .3 ? 0 : (rng.Next(2) * 2 - 1) * Math.Pow(10, SrRange(rng, -1, 1.7));
        var delta = new Vector3((float)(distance * Math.Cos(direction)), (float)height, (float)(distance * Math.Sin(direction)));
        var turn = rng.NextDouble() < .2 ? Quaternion.Identity : SrYaw(SrRange(rng, -Math.PI, Math.PI));
        if (rng.NextDouble() < .5)
        {
            double axis = SrRange(rng, 0, 2 * Math.PI);
            turn *= Quaternion.CreateFromAxisAngle(new Vector3((float)Math.Cos(axis), 0, (float)Math.Sin(axis)), (float)SrRange(rng, 0, 1));
        }
        turn = Quaternion.Normalize(turn);
        var current = SrCalibration(0, 0, 0);
        var start = current;
        if (calibrationLayer)
        {
            current = SrCalibration((float)SrRange(rng, -5, 5), (float)SrRange(rng, -5, 5), (float)SrRange(rng, -180, 180), (float)SrRange(rng, -.5, .5));
            start = SrCalibration((float)SrRange(rng, -5, 5), (float)SrRange(rng, -5, 5), (float)SrRange(rng, -180, 180));
        }
        return new SmoothReturnStart(head + delta - Vector3.Transform(head, turn), turn, true, head, forward, current, start);
    }

    private static void TestSmoothReset()
    {
        // 1. Easing.
        Check(SmoothReturn.Smoother(0) == 0 && SmoothReturn.Smoother(1) == 1 && SmoothReturn.Smoother(-1) == 0 && SmoothReturn.Smoother(2) == 1, "Smooth Reset: the easing S is 0 at 0 and 1 at 1 and stays inside");
        double maxSlope = 0, maxCurve = 0;
        const double Step = 1e-3;
        for (int i = 0; i <= 10000; i++)
        {
            double x = i / 10000.0, ahead = SmoothReturn.Smoother(x + Step), behind = SmoothReturn.Smoother(x - Step), here = SmoothReturn.Smoother(x);
            maxSlope = Math.Max(maxSlope, (ahead - behind) / (2 * Step));
            maxCurve = Math.Max(maxCurve, Math.Abs(ahead - 2 * here + behind) / (Step * Step));
        }
        Check(SrNear(maxSlope, 1.875, 1.875 * .005) && SrNear(maxCurve, 10 / Math.Sqrt(3), 10 / Math.Sqrt(3) * .005), $"Smooth Reset: the easing's top slope is 1.875 and its top curve 5.7735 (got {maxSlope:0.0000}, {maxCurve:0.0000})");
        Check(SmoothReturn.Smoother(1e-4) / 1e-4 < 1e-6 && (1 - SmoothReturn.Smoother(1 - 1e-4)) / 1e-4 < 1e-6, "Smooth Reset: the easing has slope 0 at both ends");
        double area = 0;
        for (int i = 0; i < 37000; i++) area += (SmoothReturn.Smoother(i / 100000.0) + SmoothReturn.Smoother((i + 1) / 100000.0)) / 2 / 100000.0;
        Check(SrNear(SmoothReturn.SmootherIntegral(1), .5, 1e-12) && SrNear(SmoothReturn.SmootherIntegral(.37), area, 1e-8) && SmoothReturn.SmootherIntegral(0) == 0, "Smooth Reset: P is the integral of S and P(1) = 0.5");

        // 2. Ladders.
        var speeds = Enumerable.Range(1, 1000).ToList();
        var accelerations = Enumerable.Range(1, 50).ToList();
        var smoothness = Enumerable.Range(0, 11).Select(i => i * 10).ToList();
        var maxSeconds = Enumerable.Range(3, 298).Prepend(0).ToList();
        foreach (var (name, step, ladder, bottom, top) in new (string, Func<int, bool, int>, List<int>, int, int)[]
        {
            ("speed", SmoothReturn.StepSpeed, speeds, 1, 1000), ("acceleration", SmoothReturn.StepAcceleration, accelerations, 1, 50),
            ("smoothness", SmoothReturn.StepSmoothness, smoothness, 0, 100), ("max flight time", SmoothReturn.StepMaxSeconds, maxSeconds, 0, 300),
        })
        {
            var upWalk = SrWalk(step, bottom, true);
            var downWalk = SrWalk(step, top, false);
            Check(upWalk.SequenceEqual(ladder), $"Smooth Reset: the {name} ladder walked up hits every value");
            Check(downWalk.SequenceEqual(Enumerable.Reverse(ladder)), $"Smooth Reset: the {name} ladder walked down hits every value");
            Check(step(top, true) == top && step(bottom, false) == bottom, $"Smooth Reset: the {name} ladder stays at its limits");
        }
        Check(SmoothReturn.StepSpeed(47, true) == 48 && SmoothReturn.StepSpeed(47, false) == 46 && SmoothReturn.StepSpeed(0, true) == 1 && SmoothReturn.StepSpeed(2000, false) == 1000, "Smooth Reset: speed steps by 1, an out-of-range value goes to the limit");
        Check(SmoothReturn.StepAcceleration(11, true) == 12 && SmoothReturn.StepAcceleration(11, false) == 10 && SmoothReturn.StepAcceleration(21, true) == 22 && SmoothReturn.StepAcceleration(21, false) == 20, "Smooth Reset: acceleration steps by 1");
        Check(SmoothReturn.StepSmoothness(47, true) == 50 && SmoothReturn.StepSmoothness(47, false) == 40 && SmoothReturn.StepSmoothness(-5, true) == 0, "Smooth Reset: an off-ladder smoothness snaps in the pressed direction");
        Check(SmoothReturn.StepMaxSeconds(47, true) == 48 && SmoothReturn.StepMaxSeconds(47, false) == 46 && SmoothReturn.StepMaxSeconds(300, true) == 300 && SmoothReturn.StepMaxSeconds(0, false) == 0 &&
            SmoothReturn.StepMaxSeconds(0, true) == 3 && SmoothReturn.StepMaxSeconds(3, false) == 0 && SmoothReturn.StepMaxSeconds(2, false) == 0 && SmoothReturn.StepMaxSeconds(400, true) == 300 && SmoothReturn.StepMaxSeconds(400, false) == 300 &&
            SmoothReturn.StepMaxSeconds(-1, false) == 0, "Smooth Reset: the Max flight time ladder goes 3 -> Off -> stays, Off -> 3, 300 stays, off-ladder values snap");

        // 3. Timing.
        void Time(string what, SmoothReturn? plan, double expected, double tolerance = .001)
        {
            Check(plan is not null && SrNear(plan.Duration, expected, tolerance), $"Smooth Reset: {what} takes {expected:0.000} s (got {plan?.Duration:0.000})");
        }
        Time("10 m", SrPlanDistance(10, SrDefaults), SrTimeH(10, 50, 8));
        Check(SrNear(SrTimeH(10, 50, 8), 3.062, .001), "Smooth Reset: the closed form of 10 m is the table's 3.062 s");
        var far700 = SrPlanDistance(700, SrDefaults);
        Time("700 m", far700, 1.875 * 50 / 8 + 700.0 / 50);
        Check(far700 is not null && SrNear(far700.Duration, 25.72, .01) && SrNear(SrPeakSpeed(far700), 50, .5), "Smooth Reset: 700 m is the table's 25.7 s, cruising at 50 m/s");
        var near100 = SrPlanDistance(100, SrDefaults);
        Time("100 m", near100, SrTimeH(100, 50, 8));
        Check(near100 is not null && SrNear(near100.Duration, 9.7, .05) && SrNear(SrPeakSpeed(near100), 20.7, .5), "Smooth Reset: 100 m is the table's 9.7 s with a 21 m/s peak");
        var capped = SrPlanDistance(1000, SrDefaults);
        Time("1 km with the 30 s cap", capped, 30);
        Check(capped is not null && SrNear(SrPeakSpeed(capped), 2000.0 / 30, 2000.0 / 30 * .005), $"Smooth Reset: 1 km at the 30 s cap peaks at 66.7 m/s (got {(capped is null ? 0 : SrPeakSpeed(capped)):0.00})");
        var huge = SrPlanDistance(100000, SrDefaults);
        Time("100 km", huge, 200000.0 / 900);
        Check(huge is not null && SrPeakSpeed(huge) <= 900.5, "Smooth Reset: 100 km peaks at 900 m/s at most (the driver's cap is 1000)");
        Time("a 2 m trip", SrPlanDistance(2, SrDefaults), SrTimeH(2, 50, 8));
        Check(SrNear(SrTimeH(2, 50, 8), 1.4, .05), "Smooth Reset: 2 m takes the table's 1.4 s");
        Time("a tiny trip", SrPlanDistance(.01, SrDefaults), .6);
        foreach (var (percent, table) in new[] { (0, 1.59), (50, 2.59), (100, 4.41) })
        {
            var turn = SrPlanTurnInPlace(180, new(50, 8, percent, 30));
            Time($"a 180 degree turn in place at {percent}%", turn, SrTimeT(Math.PI, percent), .002);
            Check(turn is not null && SrNear(turn.Duration, table, .05) && turn.Distance < .001f, $"Smooth Reset: the 180 degree turn at {percent}% is the table's {table} s");
        }
        // Amendment A1: the max flight time.
        var off = SrPlanDistance(1000, new(50, 8, 50, 0));
        Time("1 km with Max flight time Off", off, 1.875 * 50 / 8 + 1000.0 / 50);
        Check(off is not null && SrNear(off.Duration, 31.72, .01) && SrPeakSpeed(off) <= 50 * 1.01 && SrPeakSpeed(off) >= 49, "Smooth Reset: with Max flight time Off 1 km cruises at the set speed");
        var cap5 = SrPlanDistance(100, new(50, 8, 50, 5));
        Time("100 m with a 5 s cap", cap5, 5);
        var fastOff = SrPlanDistance(100000, new(1000, 50, 50, 0));
        Check(fastOff is not null && SrNear(fastOff.Duration, 200000.0 / 900, .001) && SrPeakSpeed(fastOff) <= 900.5, "Smooth Reset: Off with speed 1000 still keeps under 900 m/s");
        var tall = SmoothReturn.Plan(SrDriverStart(new(50000, 3000, 0), Quaternion.Identity, SrHead, SrForward), new(1000, 50, 50, 0));
        Check(tall is not null && tall.Duration >= (2 * tall.Distance + 2.68 * 3000) / 900 - 1e-6, "Smooth Reset: a long climb keeps the sum of both peak speeds under 900 m/s");

        // 4. Profiles over seeded random cases.
        var rng = new Random(20240612);
        int planned = 0;
        for (int caseIndex = 0; caseIndex < 200; caseIndex++)
        {
            var settings = new SmoothReturnSettings(SrSpeeds[rng.Next(SrSpeeds.Length)], SrAccelerations[rng.Next(SrAccelerations.Length)], SrSmoothness[rng.Next(SrSmoothness.Length)], SrMaxSeconds[rng.Next(SrMaxSeconds.Length)]);
            var start = SrRandomStart(rng, false);
            if (SmoothReturn.Plan(start, settings) is not { } plan) continue;
            planned++;
            string label = $"case {caseIndex} ({settings}, d {plan.Distance:0.###}, h {plan.Height:0.###}, turn {plan.TurnAngle:0.###}, T {plan.Duration:0.###})";
            double T = plan.Duration, V = settings.Speed, A = settings.Acceleration, d = plan.Distance, sigma = settings.SmoothnessPercent / 100.0;
            const int N = 4000;
            double dt = T / N;
            var progress = new double[N + 1];
            var turnShare = new double[N + 1];
            for (int i = 0; i <= N; i++) { progress[i] = plan.HorizontalProgress(i * dt); turnShare[i] = plan.TurnProgress(i * dt); }
            bool monotone = true;
            for (int i = 0; i < N; i++) monotone &= progress[i + 1] >= progress[i] - 1e-12;
            Check(monotone, $"Smooth Reset: the horizontal progress never goes back, {label}");
            Check((d < 1e-5f ? plan.HorizontalProgress(0) == 1 : d <= 1e-4f || plan.HorizontalProgress(0) == 0) && plan.HorizontalProgress(T) == 1 && plan.HorizontalProgress(T + 1) == 1, $"Smooth Reset: the horizontal progress is 0 at the start and exactly 1 at the end, {label}");
            if (d > .001)
            {
                bool horizontalCapped = T < SrTimeH(d, V, A) * (1 - 1e-9);
                double worstSpeed = 0, worstAcceleration = 0;
                for (int i = 1; i < N; i++)
                {
                    worstSpeed = Math.Max(worstSpeed, (progress[i + 1] - progress[i - 1]) / (2 * dt) * d);
                    worstAcceleration = Math.Max(worstAcceleration, Math.Abs(progress[i + 1] - 2 * progress[i] + progress[i - 1]) / (dt * dt) * d);
                }
                if (!horizontalCapped) Check(worstSpeed <= V * 1.01 && worstAcceleration <= A * 1.02, $"Smooth Reset: speed {worstSpeed:0.###} and acceleration {worstAcceleration:0.###} stay within {V} and {A}, {label}");
                Check(plan.HorizontalProgress(1e-6) * d / 1e-6 < 1e-3 && (1 - plan.HorizontalProgress(T - 1e-6)) * d / 1e-6 < 1e-3, $"Smooth Reset: the speed is 0 at both ends, {label}");
            }
            double height = Math.Abs(plan.Height);
            if (height > 0)
            {
                double lambda = .3 * Math.Clamp(d / Math.Max(height, .001), 0, 1);
                Check(plan.VerticalProgress(lambda * T * .999) < 1e-9 && plan.VerticalProgress(T) >= 1 - 1e-12, $"Smooth Reset: the height waits for its start and ends at 1, {label}");
            }
            Check(plan.TurnEnd >= .6 * T - 1e-9 && plan.TurnEnd <= .85 * T + 1e-9 && plan.TurnProgress(plan.TurnEnd) == 1 && plan.TurnProgress(.9 * T) == 1 && plan.TurnProgress(0) == 0, $"Smooth Reset: the turn is done between 60% and 85% of the flight, {label}");
            double theta = plan.TurnAngle;
            if (theta > 0 && T >= SrTimeT(theta, settings.SmoothnessPercent) * (1 - 1e-9))
            {
                double rate = SmoothReturn.TurnRate(settings.SmoothnessPercent), turnAcceleration = SmoothReturn.TurnAcceleration(settings.SmoothnessPercent), peakRate = 0, worstTurnAcceleration = 0;
                for (int i = 1; i < N; i++)
                {
                    peakRate = Math.Max(peakRate, (turnShare[i + 1] - turnShare[i - 1]) / (2 * dt) * theta);
                    worstTurnAcceleration = Math.Max(worstTurnAcceleration, Math.Abs(turnShare[i + 1] - 2 * turnShare[i] + turnShare[i - 1]) / (dt * dt) * theta);
                }
                Check(peakRate <= rate * 1.01 && worstTurnAcceleration <= turnAcceleration * 1.02, $"Smooth Reset: the turn rate {peakRate:0.###} and acceleration {worstTurnAcceleration:0.###} stay within {rate:0.###} and {turnAcceleration:0.###}, {label}");
            }
        }
        Check(planned > 150, $"Smooth Reset: most random cases have something to fly ({planned} of 200)");

        // 5. Layers (driver and calibration, with a driver tilt and yaw).
        var layerRng = new Random(77);
        int layered = 0;
        for (int caseIndex = 0; caseIndex < 60; caseIndex++)
        {
            var start = SrRandomStart(layerRng, true);
            if (SmoothReturn.Plan(start, SrDefaults) is not { } plan) continue;
            layered++;
            string label = $"layer case {caseIndex} (T {plan.Duration:0.###}, driver {plan.UsesDriver}, calibration {plan.UsesCalibration})";
            var first = plan.DriverAt(0);
            Check(plan.UsesCalibration, $"Smooth Reset: a moved calibration is a calibration layer, {label}");
            Check((first.Translation - start.DriverTranslation).Length() < 3e-5f && SrSameTurn(first.Rotation, start.DriverRotation), $"Smooth Reset: the driver layer starts at D0 ({(first.Translation - start.DriverTranslation).Length():0.0e0}), {label}");
            Check(plan.DriverAt(plan.Duration) == (Vector3.Zero, Quaternion.Identity) && plan.DriverAt(plan.Duration + 5) == (Vector3.Zero, Quaternion.Identity), $"Smooth Reset: the driver layer ends at exactly nothing, {label}");
            var at0 = plan.CalibrationAt(0)!;
            Check(start.Current.Origin.Matches(at0.Origin) && (at0.Origin.Position - start.Current.Origin.Position).Length() < 1e-3f &&
                at0.Corners.Zip(start.Current.Corners).All(pair => (pair.First - pair.Second).Length() < 1e-3f), $"Smooth Reset: the calibration layer starts at K0, {label}");
            Check(ReferenceEquals(plan.CalibrationAt(plan.Duration), start.Start) && ReferenceEquals(plan.CalibrationAt(plan.Duration + 3), start.Start), $"Smooth Reset: the calibration layer ends as the starting calibration itself, {label}");
            // The seen head (through the driver, then the shown calibration) goes along one straight horizontal line.
            Vector3 Seen(double t)
            {
                var (shift, turn) = plan.DriverAt(t);
                var calibration = plan.CalibrationAt(t)!;
                return calibration.Origin.Unrotate(shift + Vector3.Transform(start.RawHead, turn) - calibration.Origin.Position);
            }
            Vector3 from = Seen(0), to = start.Start.Origin.Unrotate(start.RawHead - start.Start.Origin.Position);
            var line = new Vector2(to.X - from.X, to.Z - from.Z);
            if (line.Length() > 1e-3f)
            {
                double worst = 0;
                for (int i = 0; i <= 100; i++)
                {
                    var seen = Seen(Math.Min(plan.Duration * i / 100, plan.Duration - 1e-6));
                    var offset = new Vector2(seen.X - from.X, seen.Z - from.Z);
                    worst = Math.Max(worst, Math.Abs(offset.X * line.Y - offset.Y * line.X) / line.Length());
                }
                Check(worst < 1e-3, $"Smooth Reset: the seen head stays within 1 mm of a straight line ({worst * 1000:0.000} mm), {label}");
            }
        }
        Check(layered > 40, $"Smooth Reset: most layered cases have something to fly ({layered} of 60)");
        // A calibration that did not move is no layer; a driver that is not used gives none either.
        var same = SmoothReturn.Plan(SrDriverStart(new(5, 0, 0), Quaternion.Identity, SrHead, SrForward), SrDefaults)!;
        Check(!same.UsesCalibration && same.CalibrationAt(1) is null && same.UsesDriver, "Smooth Reset: no calibration layer when the calibration did not move");
        var noDriver = SmoothReturn.Plan(new SmoothReturnStart(Vector3.Zero, Quaternion.Identity, false, SrHead, SrForward, SrCalibration(0, 0, 0), SrCalibration(3, 4, 0)), SrDefaults)!;
        Check(noDriver.UsesCalibration && !noDriver.UsesDriver && noDriver.DriverAt(1) == (Vector3.Zero, Quaternion.Identity) && SrNear(noDriver.Distance, 5, .01) && noDriver.CalibrationAt(0)!.Origin.Matches(SrCalibration(0, 0, 0).Origin),
            "Smooth Reset: with no driver the calibration layer does the whole trip, the driver layer stays identity");

        // 6. The short way round.
        var shortWay = SmoothReturn.Plan(new SmoothReturnStart(Vector3.Zero, SrYaw(170 * Math.PI / 180), true, Vector3.Zero, SrForward, SrCalibration(0, 0, 0), SrCalibration(0, 0, 170)), SrDefaults);
        Check(shortWay is not null && SrNear(shortWay.TurnAngle * 180 / Math.PI, 20, .01), $"Smooth Reset: 170 degrees plus 170 degrees turns 20 degrees, not 340 (got {shortWay?.TurnAngle * 180 / Math.PI:0.00})");
        var longWay = SmoothReturn.Plan(new SmoothReturnStart(Vector3.Zero, SrYaw(100 * Math.PI / 180), true, Vector3.Zero, SrForward, SrCalibration(0, 0, 0), SrCalibration(0, 0, 80)), SrDefaults);
        Check(longWay is not null && SrNear(longWay.TurnAngle * 180 / Math.PI, 180, .01), "Smooth Reset: 100 degrees plus 80 degrees is a half turn");
        var opposite = SmoothReturn.Plan(new SmoothReturnStart(Vector3.Zero, SrYaw(-170 * Math.PI / 180), true, Vector3.Zero, SrForward, SrCalibration(0, 0, 0), SrCalibration(0, 0, -170)), SrDefaults);
        Check(opposite is not null && SrNear(opposite.TurnAngle * 180 / Math.PI, 20, .01), "Smooth Reset: minus 170 degrees twice turns 20 degrees the other way");

        // 6b. Opposing layers: the seen head barely moves, but each layer moves a lot; the plan is sized per layer (peak speed under the cap, turn rate within the limit).
        var opposing = SmoothReturn.Plan(new SmoothReturnStart(new Vector3(-2980, 0, 0), SrYaw(170 * Math.PI / 180), true, Vector3.Zero, SrForward, SrCalibration(0, 0, 0), SrCalibration(3000, 0, 170)), SrDefaults)!;
        double opposingPeak = 0, opposingRate = 0, opposingStep = opposing.Duration / 20000;
        for (int i = 0; i < 20000; i++)
        {
            double t = i * opposingStep;
            var (t0, r0) = opposing.DriverAt(t);
            var (t1, r1) = opposing.DriverAt(t + opposingStep);
            opposingPeak = Math.Max(opposingPeak, (t1 - t0).Length() / opposingStep);
            opposingRate = Math.Max(opposingRate, SrAngle(r1 * Quaternion.Conjugate(r0)) / opposingStep);
        }
        Check(opposingPeak <= 900 && opposingRate <= SmoothReturn.TurnRate(50) * 1.01,
            $"Smooth Reset: opposing layers are planned per layer (peak {opposingPeak:0} m/s, turn {opposingRate * 180 / Math.PI:0} deg/s)");

        // 7. The swing keeps the heading: the twist follows psi * (1 - u), the tilt is gone at wT, the turn rate stays within the limit.
        double psi = .9, tilt = .6;
        var swingStart = SmoothReturn.Plan(SrDriverStart(new(20, 0, 0), SrYaw(psi) * Quaternion.CreateFromAxisAngle(Vector3.Normalize(new(1, 0, .5f)), (float)tilt), SrHead, Vector3.UnitY), SrDefaults)!;
        Check(SrNear(swingStart.TurnAngle, psi + tilt, 1e-4), "Smooth Reset: the turn angle is the twist plus the tilt");
        double worstTwist = 0, worstRate = 0;
        for (int i = 0; i < 400; i++)
        {
            double t = swingStart.Duration * i / 400, u = swingStart.TurnProgress(t);
            var turn = swingStart.DriverAt(t).Rotation;
            if (turn.W < 0) turn = Quaternion.Negate(turn);
            double twist = 2 * Math.Atan2(turn.Y, turn.W);
            worstTwist = Math.Max(worstTwist, Math.Abs(twist - psi * (1 - u)));
            double step = swingStart.Duration / 8000, rate = SrAngle(swingStart.DriverAt(t + step).Rotation * Quaternion.Conjugate(swingStart.DriverAt(t).Rotation)) / step;
            worstRate = Math.Max(worstRate, rate);
        }
        Check(worstTwist < 1e-4, $"Smooth Reset: the heading follows the plan at every moment ({worstTwist:0.0e0})");
        Check(worstRate <= SmoothReturn.TurnRate(50) * 1.01, $"Smooth Reset: the turn rate of the driver layer stays within the limit ({worstRate:0.000})");
        Vector3 TiltOf(double t) => Vector3.Transform(Vector3.UnitY, swingStart.DriverAt(t).Rotation);
        Check(Vector3.Dot(TiltOf(swingStart.TurnEnd * .5), Vector3.UnitY) < .999f && Vector3.Dot(TiltOf(swingStart.TurnEnd), Vector3.UnitY) > .999999f && swingStart.DriverAt(swingStart.TurnEnd + .01).Rotation.W is > .9999f, "Smooth Reset: the tilt is level at wT");

        // 8. The bank.
        foreach (var sign in new[] { 1, -1 })
        {
            var trip = SmoothReturn.Plan(SrDriverStart(new(100, 0, 0), SrYaw(sign * Math.PI / 2), SrHead, SrForward), SrDefaults)!;
            double biggest = 0, midBank = trip.BankAngle(trip.TurnEnd / 2);
            for (int i = 0; i <= 500; i++) biggest = Math.Max(biggest, Math.Abs(trip.BankAngle(trip.Duration * i / 500)));
            Check(trip.BankAngle(0) == 0 && trip.BankAngle(trip.TurnEnd) == 0 && trip.BankAngle(trip.TurnEnd + 1) == 0 && trip.BankAngle(trip.Duration) == 0, "Smooth Reset: the bank is exactly 0 at the start and from wT on");
            Check(biggest <= 5 * Math.PI / 180 + 1e-9 && biggest > 4.5 * Math.PI / 180, $"Smooth Reset: the bank peaks near 5 degrees and never above it ({biggest * 180 / Math.PI:0.00})");
            Check(sign > 0 ? midBank < 0 : midBank > 0, $"Smooth Reset: a {(sign > 0 ? "right" : "left")} turn rolls {(sign > 0 ? "right" : "left")}");
            // In the driver's rotation: take the yaw out, what is left is the roll about the head's forward; the right side of the head goes down for a right roll.
            double mid = trip.TurnEnd / 2;
            var roll = Quaternion.Conjugate(SrYaw(sign * Math.PI / 2 * (1 - trip.TurnProgress(mid)))) * trip.DriverAt(mid).Rotation;
            Check(sign > 0 ? Vector3.Transform(Vector3.UnitX, roll).Y < -.05f : Vector3.Transform(Vector3.UnitX, roll).Y > .05f, "Smooth Reset: the driver's roll lowers the side the turn goes to");
            Check(SrNear(SrAngle(roll), Math.Abs(midBank), 1e-4), "Smooth Reset: the roll in the driver's rotation is the bank angle");
        }
        bool NoBank(SmoothReturn? plan)
        {
            if (plan is null) return false;
            for (int i = 0; i <= 200; i++) if (plan.BankAngle(plan.Duration * i / 200) != 0) return false;
            return true;
        }
        Check(NoBank(SrPlanTurnInPlace(120, SrDefaults)), "Smooth Reset: no bank for a turn in place");
        Check(NoBank(SrPlanDistance(80, SrDefaults)), "Smooth Reset: no bank for a straight trip");
        Check(NoBank(SmoothReturn.Plan(new SmoothReturnStart(Vector3.Zero, Quaternion.Identity, false, SrHead, SrForward, SrCalibration(0, 0, 0), SrCalibration(30, 0, 120)), SrDefaults)), "Smooth Reset: no bank with no driver");
        Check(NoBank(SmoothReturn.Plan(SrDriverStart(new(80, 0, 0), SrYaw(1.2), SrHead, Vector3.UnitY), SrDefaults)) && NoBank(SmoothReturn.Plan(SrDriverStart(new(80, 0, 0), SrYaw(1.2), SrHead, -Vector3.UnitY), SrDefaults)), "Smooth Reset: no bank with the head straight up or down");

        // 9. Nothing to fly, bad input.
        var rest = SrCalibration(0, 0, 0);
        Check(SmoothReturn.Plan(new SmoothReturnStart(Vector3.Zero, Quaternion.Identity, true, SrHead, SrForward, rest, rest), SrDefaults) is null, "Smooth Reset: nothing to fly gives no plan");
        Check(SmoothReturn.Plan(SrDriverStart(new(.0004f, 0, 0), SrYaw(.0002), SrHead, SrForward), SrDefaults) is null, "Smooth Reset: under 1 mm and 0.05 degrees gives no plan");
        Check(SmoothReturn.Plan(SrDriverStart(new(.01f, 0, 0), Quaternion.Identity, SrHead, SrForward), SrDefaults) is not null, "Smooth Reset: 1 cm is a plan");
        Check(SmoothReturn.Plan(SrDriverStart(new(5, 0, 0), Quaternion.Identity, new(float.NaN, 1, 1), SrForward), SrDefaults) is null &&
            SmoothReturn.Plan(new SmoothReturnStart(new(float.NaN, 0, 0), Quaternion.Identity, true, SrHead, SrForward, rest, rest), SrDefaults) is null &&
            SmoothReturn.Plan(new SmoothReturnStart(new(1, 0, 0), new(float.NaN, 0, 0, 1), true, SrHead, SrForward, rest, rest), SrDefaults) is null &&
            SmoothReturn.Plan(new SmoothReturnStart(new(1, 0, 0), Quaternion.Identity, true, SrHead, new(float.PositiveInfinity, 0, 0), rest, rest), SrDefaults) is null &&
            SmoothReturn.Plan(new SmoothReturnStart(new(1, 0, 0), Quaternion.Identity, true, SrHead, SrForward, rest, rest with { Origin = rest.Origin with { TX = float.NaN } }), SrDefaults) is null &&
            SmoothReturn.Plan(new SmoothReturnStart(new(1, 0, 0), Quaternion.Identity, true, SrHead, SrForward, rest, rest with { Corners = [new(float.NaN, 0, 0)] }), SrDefaults) is null, "Smooth Reset: a value that is not finite gives no plan");
        _ = SmoothReturn.Plan(SrDriverStart(new(5e30f, 0, 0), Quaternion.Identity, SrHead, SrForward), SrDefaults); // a huge trip must not throw

        // 10. The servo against a model of Driver.cpp's flight step.
        var servoRng = new Random(4242);
        int servoCases = 0;
        double worstServo = 0, worstFinal = 0, worstFinalAngle = 0;
        for (int caseIndex = 0; caseIndex < 30; caseIndex++)
        {
            var settings = new SmoothReturnSettings(SrSpeeds[servoRng.Next(SrSpeeds.Length)], SrAccelerations[servoRng.Next(SrAccelerations.Length)], SrSmoothness[servoRng.Next(SrSmoothness.Length)], 30);
            var start = SrRandomStart(servoRng, false);
            if (SmoothReturn.Plan(start, settings) is not { } plan || !plan.UsesDriver) continue;
            servoCases++;
            var drift = Vector3.Normalize(new Vector3((float)SrRange(servoRng, -1, 1), (float)SrRange(servoRng, -1, 1), (float)SrRange(servoRng, -1, 1))) * .3f;
            Vector3 PivotAt(double t) => start.RawHead + drift * (float)SmoothReturn.Smoother(t / plan.Duration);
            var (error, finalError, finalAngle, landed) = SrServoRun(plan, PivotAt, servoRng);
            double allowed = .02 + .08 * SrPeakSpeed(plan) * .0111; // jitter in the tick gaps: a few percent of one pose interval of travel
            string label = $"servo case {caseIndex} ({settings}, d {plan.Distance:0.##}, h {plan.Height:0.##}, turn {plan.TurnAngle * 180 / Math.PI:0}, T {plan.Duration:0.##})";
            worstServo = Math.Max(worstServo, error / allowed);
            worstFinal = Math.Max(worstFinal, finalError);
            worstFinalAngle = Math.Max(worstFinalAngle, finalAngle);
            Check(error < allowed, $"Smooth Reset: the seen head stays within {allowed * 100:0.0} cm of the plan (up to one pose interval early or late) during the flight (worst {error * 100:0.00} cm), {label}");
            Check(finalError < .005 && finalAngle < 0.1 * Math.PI / 180 && landed, $"Smooth Reset: the servo lands within 5 mm and 0.1 degrees ({finalError * 1000:0.00} mm, {finalAngle * 180 / Math.PI:0.000} degrees), {label}");
        }
        Check(servoCases >= 20, $"Smooth Reset: most servo cases have a driver flight ({servoCases} of 30)");
        Check(SmoothReturn.Landed(Vector3.Zero, Quaternion.Identity, SrHead) && SmoothReturn.Landed(new(.003f, 0, 0), Quaternion.Identity, SrHead) && !SmoothReturn.Landed(new(.006f, 0, 0), Quaternion.Identity, SrHead) &&
            !SmoothReturn.Landed(Vector3.Zero, SrYaw(.003), SrHead) && SmoothReturn.Landed(Vector3.Zero, SrYaw(.001), Vector3.Zero), "Smooth Reset: Landed means within 5 mm at the head and 0.1 degrees");
        var servoOnly = SmoothReturn.Servo((Vector3.Zero, Quaternion.Identity), (new(.1f, 0, 0), Quaternion.Identity), .01, null, SrHead);
        Check((servoOnly.Velocity - new Vector3(10, 0, 0)).Length() < 1e-3f && servoOnly.Omega.Length() < 1e-6f, "Smooth Reset: the servo's velocity is the plan's step over the time");
        var pulled = SmoothReturn.Servo((Vector3.Zero, Quaternion.Identity), (Vector3.Zero, Quaternion.Identity), .01, (new(1, 0, 0), SrYaw(.5)), Vector3.Zero);
        Check(pulled.Velocity.X < -.4f && pulled.Velocity.Length() <= .5001f && pulled.Omega.Length() <= .3001f && pulled.Omega.Y < 0, "Smooth Reset: the feedback pulls back towards the plan, limited to 0.5 m/s and 0.3 rad/s");
        Check(SmoothReturn.Servo((Vector3.Zero, Quaternion.Identity), (new(1000, 0, 0), SrYaw(3)), .004, null, SrHead) is var clamped && clamped.Velocity.Length() <= 1000.01f && clamped.Omega.Length() <= 50.001f, "Smooth Reset: the servo limits stay at 1000 m/s and 50 rad/s");

        // 11. PlaySpace: StartingCalibration and ShowReturnStep.
        var original = SrCalibration(0, 0, 0);
        var shownNow = original;
        int shown = 0;
        var space = new PlaySpace(() => shownNow, step => { shown++; shownNow = step; }, () => { });
        Check(space.StartingCalibration is null, "Smooth Reset: no starting calibration before a preview");
        foreach (var bad in new[] { original with { Origin = original.Origin with { TX = float.NaN } }, original with { Corners = [new(0, float.PositiveInfinity, 0)] },
            original with { SeatedOrigin = original.Origin with { TZ = float.NaN } } })
        {
            bool threw = false;
            try { space.ShowReturnStep(bad); }
            catch (InvalidOperationException) { threw = true; }
            Check(threw && shown == 0 && space.StartingCalibration is null, "Smooth Reset: ShowReturnStep refuses a step that is not finite and shows nothing");
        }
        var nextStep = SrCalibration(1, 0, 10);
        space.ShowReturnStep(nextStep);
        Check(shown == 1 && ReferenceEquals(shownNow, nextStep) && ReferenceEquals(space.StartingCalibration, original), "Smooth Reset: ShowReturnStep shows the step and keeps the starting calibration");
        space.ShowReturnStep(SrCalibration(2, 0, 20));
        Check(shown == 2 && ReferenceEquals(space.StartingCalibration, original), "Smooth Reset: a second step keeps the first starting calibration");
        space.Reset();
        Check(ReferenceEquals(shownNow, original), "Smooth Reset: Reset after the steps shows the starting calibration again");
        SmoothResetClockChecks();
    }

    /// <summary>
    /// Flies the plan's driver layer against a model of Driver.cpp (stepFlight: move by the velocity, then turn about the raw head, one step per 11.1 ms headset pose, the offset
    /// published after each) with a servo tick every 8 to 14 ms. Returns the worst distance of the seen head from the plan, and the end state 0.4 s after the plan's end.
    /// </summary>
    private static (double WorstError, double FinalError, double FinalAngle, bool Landed) SrServoRun(SmoothReturn plan, Func<double, Vector3> pivotAt, Random rng)
    {
        const double PoseSeconds = .0111;
        var (translation, rotation) = plan.DriverAt(0);
        var published = (translation, rotation);
        Vector3 velocity = Vector3.Zero, omega = Vector3.Zero;
        double lastPose = 0, nextPose = .003, nextTick = 0, lastTick = -1, worst = 0, end = plan.Duration + SmoothReturn.TouchdownGraceSeconds, now = 0;
        while (now < end)
        {
            if (nextPose <= nextTick)
            {
                now = nextPose;
                double seconds = now - lastPose;
                Vector3 pivot = pivotAt(now);
                translation += velocity * (float)seconds;
                float angle = (float)(omega.Length() * seconds);
                var turned = angle > 0 ? Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.Normalize(omega), angle) * rotation) : rotation;
                translation += Vector3.Transform(pivot, rotation) - Vector3.Transform(pivot, turned);
                rotation = turned;
                published = (translation, rotation);
                // The distance from the plan at the nearest moment within one pose interval: a timing offset of that size is not a shape error.
                double nearest = double.MaxValue;
                for (int shift = -10; shift <= 10; shift++)
                {
                    var planned = plan.DriverAt(now + shift * PoseSeconds / 10);
                    nearest = Math.Min(nearest, (translation + Vector3.Transform(pivot, rotation) - (planned.Translation + Vector3.Transform(pivot, planned.Rotation))).Length());
                }
                worst = Math.Max(worst, nearest);
                lastPose = now;
                nextPose += PoseSeconds;
            }
            else
            {
                now = nextTick;
                double gap = lastTick < 0 ? .011 : Math.Clamp(now - lastTick, .004, .06);
                (velocity, omega) = SmoothReturn.Servo(plan.DriverAt(now), plan.DriverAt(now + gap), gap, published, pivotAt(now));
                lastTick = now;
                nextTick += SrRange(rng, .008, .014);
            }
        }
        Vector3 head = pivotAt(now);
        return (worst, (translation + Vector3.Transform(head, rotation) - head).Length(), SrAngle(rotation), SmoothReturn.Landed(translation, rotation, head));
    }
}
