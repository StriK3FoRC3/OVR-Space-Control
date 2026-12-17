// Self-tests: Smooth Reset's one flight time (way and turn end together; the turn range TurnRate / TurnAcceleration; Speed / Acceleration vs the turn deciding), Max flight time, calibration-only plans, SpinBrake and the spin brake of the hand-over (driver block and app-side carry), full live runs with the owner's two settings.
using System.Numerics;

internal static partial class Program
{
    /// <summary>The twist of <paramref name="q"/> about up (Y) in radians, 0..pi (a bank about a horizontal axis does not change it).</summary>
    private static double SrYawOf(Quaternion q)
    {
        q = Quaternion.Normalize(q);
        if (q.W < 0) q = Quaternion.Negate(q);
        return Math.Abs(2 * Math.Atan2(q.Y, q.W));
    }

    /// <summary>The seen head of the driver layer at time <paramref name="t"/>: T + R * rawHead.</summary>
    private static Vector3 SrSeenHead(SmoothReturn plan, double t)
    {
        var (translation, rotation) = plan.DriverAt(t);
        return translation + Vector3.Transform(SrHead, rotation);
    }

    private static (double Horizontal, double Turn) SrPeakRates(SmoothReturn plan, int samples = 8000)
    {
        double dt = plan.Duration / samples, horizontal = 0, turn = 0;
        for (int i = 0; i < samples; i++)
        {
            var a = SrSeenHead(plan, i * dt);
            var b = SrSeenHead(plan, (i + 1) * dt);
            horizontal = Math.Max(horizontal, new Vector2(b.X - a.X, b.Z - a.Z).Length() / dt);
            turn = Math.Max(turn, Math.Abs(SrYawOf(plan.DriverAt(i * dt).Rotation) - SrYawOf(plan.DriverAt((i + 1) * dt).Rotation)) / dt);
        }
        return (horizontal, turn);
    }

    private static void SmoothResetClockChecks()
    {
        const double Pi = Math.PI;

        // One clock: the way and the turn end together.
        foreach (int percent in new[] { 0, 50, 90, 100 })
        {
            var plan = SrPlanDistance(100, new(1000, 50, percent, 0), SrYaw(Pi));
            double w = .6 + .25 * percent / 100.0, expected = Math.Max(.6, Math.Max(SrTimeH(100, 1000, 50), SrTimeT(Pi, percent)));
            Check(plan is not null && SrNear(plan.TurnEnd, w * plan.Duration, 1e-9) && SrNear(plan.Duration, expected, 1e-6),
                $"Smooth Reset clocks: smoothness {percent}%: TurnEnd = w * Duration and Duration = max(0.6, timeH, turn / w) ({plan?.Duration:0.000} s, expected {expected:0.000})");
            if (plan is null) continue;
            var atHalf = SrSeenHead(plan, plan.Duration * .95) - SrHead;
            Check(SrNear(plan.HorizontalProgress(plan.Duration / 2), .5, 1e-6) && atHalf.Length() > .01,
                $"Smooth Reset clocks: smoothness {percent}%: the way is spread over the whole flight (half done at T/2, still {atHalf.Length():0.000} m from home at 0.95 T)");
        }

        // The new turn range: 180 degrees in place, the peak turn rate.
        foreach (var (percent, turnDone, flight) in new[] { (0, .95, 1.59), (50, 1.875, 2.59), (100, 3.75, 4.41) })
        {
            var turn = SrPlanTurnInPlace(180, new(50, 8, percent, 0));
            Check(turn is not null && SrNear(turn.Duration, flight, .01) && SrNear(turn.TurnEnd, turnDone, .01), $"Smooth Reset clocks: a 180 degree turn in place at {percent}% is done at {turnDone} s, flight {flight} s ({turn?.TurnEnd:0.000}, {turn?.Duration:0.000})");
        }
        foreach (int percent in new[] { 0, 50, 90, 100 })
        {
            var plan = SrPlanDistance(100, new(1000, 50, percent, 0), SrYaw(Pi));
            double limit = SmoothReturn.TurnRate(percent);
            Check(plan is not null && SrPeakRates(plan).Turn <= limit * 1.01, $"Smooth Reset clocks: the peak turn rate at {percent}% stays within TurnRate ({(plan is null ? 0 : SrPeakRates(plan).Turn):0.0000} of {limit:0.0000} rad/s)");
        }
        Check(SrNear(SmoothReturn.TurnRate(100), Math.PI / 2, 1e-9) && SrNear(SmoothReturn.TurnRate(0), 2 * Math.PI, 1e-9) && SrNear(SmoothReturn.TurnAcceleration(100), 2.5, 1e-9) && SrNear(SmoothReturn.TurnAcceleration(0), 20, 1e-9),
            "Smooth Reset clocks: TurnRate is 360 / 90 degrees per second at 0 / 100 %, TurnAcceleration 20 / 2.5");

        // Speed and Acceleration act where the way is the longer one.
        foreach (int acceleration in new[] { 8, 50 })
        {
            var plan = SrPlanDistance(100, new(1000, acceleration, 50, 0), SrYaw(Pi));
            Check(plan is not null && SrNear(plan.Duration, 2 * Math.Sqrt(1.875 * 100 / acceleration), 1e-6), $"Smooth Reset clocks: 100 m + 180 degrees at smoothness 50, Acceleration {acceleration}: Duration = 2 sqrt(1.875 * 100 / A) ({plan?.Duration:0.000} s)");
        }
        var slow = SrPlanDistance(100, new(10, 50, 50, 0), SrYaw(Pi));
        Check(slow is not null && SrNear(slow.Duration, 1.875 * 10 / 50 + 100.0 / 10, 1e-6), $"Smooth Reset clocks: Speed 10, Acceleration 50 gives 10.375 s ({slow?.Duration:0.0000})");
        if (slow is not null)
        {
            var rates = SrPeakRates(slow);
            Check(rates.Horizontal <= 10 * 1.005 && rates.Horizontal >= 9.9, $"Smooth Reset clocks: the seen head never goes above 10 m/s at Speed 10 (peak {rates.Horizontal:0.000} m/s)");
        }

        // The turn decides where it is the longer one: Speed and Acceleration do not change the Duration.
        var turnFast = SrPlanDistance(1, new(1000, 50, 100, 0), SrYaw(Pi));
        var turnSlow = SrPlanDistance(1, new(10, 10, 100, 0), SrYaw(Pi));
        Check(turnFast is not null && turnSlow is not null && SrNear(turnFast.Duration, 4.41, .01) && SrNear(turnFast.Duration, turnSlow.Duration, 1e-9),
            $"Smooth Reset clocks: 1 m + 180 degrees at smoothness 100 takes 4.41 s for (1000, 50) and (10, 10) ({turnFast?.Duration:0.000}, {turnSlow?.Duration:0.000})");

        // Max flight time 3 bounds the flight and the turn.
        var capped = SrPlanDistance(100, new(1000, 50, 100, 3), SrYaw(Pi));
        Check(capped is not null && capped.Duration <= 3 + 1e-9 && capped.TurnEnd <= 3 + 1e-9, $"Smooth Reset clocks: Max flight time 3 keeps Duration ({capped?.Duration:0.000}) and TurnEnd ({capped?.TurnEnd:0.000}) within it");

        // A calibration-only plan follows the same law and lands on the starting calibration.
        var from = SrCalibration(30, -10, 40);
        var home0 = SrCalibration(0, 0, 0);
        var onlyCalibration = SmoothReturn.Plan(new SmoothReturnStart(Vector3.Zero, Quaternion.Identity, false, SrHead, SrForward, from, home0), new(1000, 50, 90, 0));
        if (onlyCalibration is null) Check(false, "Smooth Reset clocks: a calibration-only plan is made");
        else
        {
            double expected = Math.Max(.6, Math.Max(SrTimeH(onlyCalibration.Distance, 1000, 50), SrTimeT(onlyCalibration.TurnAngle, 90)));
            Check(onlyCalibration.UsesCalibration && !onlyCalibration.UsesDriver && SrNear(onlyCalibration.Duration, expected, 1e-4) && SrNear(onlyCalibration.TurnEnd, (.6 + .25 * .9) * onlyCalibration.Duration, 1e-9),
                $"Smooth Reset clocks: a calibration-only plan has the same law (flight {onlyCalibration.Duration:0.000} s, expected {expected:0.000})");
            Check(onlyCalibration.CalibrationAt(onlyCalibration.Duration) is { } landed && landed.Matches(home0), "Smooth Reset clocks: a calibration-only plan lands on the starting calibration at Duration");
        }

        // The spin brake is the Acceleration setting.
        Check(SmoothReturn.SpinBrake(8) == 8 && SmoothReturn.SpinBrake(50) == 50 && SmoothReturn.SpinBrake(0) == 1 && SmoothReturn.SpinBrake(1) == 1, "Smooth Reset clocks: SpinBrake(Acceleration) = the Acceleration number (at least 1)");
    }

    // The hand-over's spin: the block's turn acceleration is the Acceleration setting at every smoothness, a 2 pi rad/s spin stops in 1.875 * 2 pi / A, and the app-side carry brakes the same way.
    private static void SmoothResetClockLiveChecks()
    {
        var blocks = new Dictionary<(int Acceleration, int Smoothness), double>();
        foreach (var (speed, acceleration, smoothness) in new[] { (1000, 50, 90), (50, 8, 100), (1000, 50, 0), (1000, 50, 100) })
        {
            using var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, bobbing: false);
            rig.Window.SetSmoothResetValuesForTest(speed, acceleration, smoothness, 30);
            rig.Tick();
            rig.StartGlide(Vector3.Zero, new Vector3(0, 2 * MathF.PI, 0), rig.RawHead, 0, 0);
            for (int tick = 0; tick < 12; tick++) rig.Tick();
            rig.Window.Act(DashboardAction.WristSmoothReset);
            double block = rig.Channel!.View.ReadSingle(640), maxLeft = 0; // the hand-over block as the press wrote it (the driver takes it with the next pose)
            long carryStart = -1, carryEnd = -1;
            for (int tick = 0; tick < 1200 && rig.Window.SmoothResetRunning; tick++)
            {
                rig.Tick();
                maxLeft = Math.Max(maxLeft, rig.CarryLeftSeconds);
                if (rig.CarryRunning && carryStart < 0) carryStart = rig.Now;
                else if (!rig.CarryRunning && carryStart >= 0 && carryEnd < 0) carryEnd = rig.Now;
            }
            blocks[(acceleration, smoothness)] = block;
            double expected = 1.875 * 2 * Math.PI / acceleration, ran = carryEnd < 0 || carryStart < 0 ? double.NaN : (carryEnd - carryStart) / 1000.0;
            Check(block == acceleration, $"Hand-over spin ({speed}, {acceleration}, {smoothness}%): the block's turn acceleration is the Acceleration setting ({block:0.###})"); // offset 636 = Acceleration, 640 = turn acceleration
            Check(SrNear(maxLeft, expected, .02) && ran >= expected - .03 && ran <= expected + .12,
                $"Hand-over spin ({speed}, {acceleration}, {smoothness}%): a 2 pi rad/s spin is at rest in 1.875 * 2 pi / A = {expected:0.000} s plus a few poses (driver says {maxLeft:0.000} s, ran {ran:0.000} s)");
        }
        Check(blocks[(50, 90)] == blocks[(50, 0)] && blocks[(50, 0)] == blocks[(50, 100)], "Hand-over spin: the block's turn acceleration does not change with smoothness 0, 90 and 100");

        // The app-side carry (Space Drag's own glide) brakes the spin at the Acceleration setting too.
        foreach (var (acceleration, smoothness) in new[] { (50, 100), (8, 0) })
        {
            using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero);
            rig.Window.SetSmoothResetValuesForTest(1000, acceleration, smoothness, 30);
            rig.Tick();
            rig.Window.SetAppGlideForTest(new Vector3(4, 0, 0), .8f, rig.RawHead);
            rig.Window.Act(DashboardAction.WristSmoothReset);
            var carry = rig.Window.SmoothResetCalibrationCarryForTest;
            double rate = carry.Omega.Length();
            Check(rate > 0 && SrNear(carry.TurnSeconds, 1.875 * rate / acceleration, 1e-6) && SrNear(carry.Seconds, 1.875 * 4 / acceleration, 1e-6),
                $"App-side carry (Acceleration {acceleration}, smoothness {smoothness}%): TurnSeconds = 1.875 * rate / Acceleration ({carry.TurnSeconds:0.0000} s for {rate:0.00} rad/s)");
        }
        SmoothResetClockRunChecks();
    }

    // Full runs with the owner's settings, (1000, 50, 90, Off) and (10, 10, 100, Off): one flight time, the turn is done at w * T, the head still on its way then.
    private static void SmoothResetClockRunChecks()
    {
        foreach (var (name, mode) in new[] { ("3D Space Drag", TeleportMode.SpaceDrag3D), ("Flight Mode with 3D", TeleportMode.Flight) })
        {
            foreach (var (speed, acceleration, smoothness) in new[] { (1000, 50, 90), (10, 10, 100) })
            {
                double turnLimit = SmoothReturn.TurnRate(smoothness);
                using var rig = new SmoothResetRig(mode, SmoothTurned, SmoothFar, bobbing: true);
                using var twin = new SmoothResetRig(mode, SmoothTurned, SmoothFar, bobbing: true);
                foreach (var each in new[] { rig, twin })
                {
                    if (mode == TeleportMode.Flight) each.Window.Act(DashboardAction.Flight3D);
                    each.Window.SetSmoothResetValuesForTest(speed, acceleration, smoothness, 0);
                }
                rig.Tick();
                var run = SmoothFly(rig);
                string label = $"{name} ({speed}, {acceleration}, {smoothness}%)";
                Check(run is not null, $"{label}: the Smooth Reset starts, flies and lands");
                if (run is null) continue;
                var plan = run.Plan;
                twin.Window.ResetPlaySpaceForTest();
                bool endIsReset = rig.Calibration.Matches(twin.Calibration) && rig.Channel!.View.ReadInt32(4) == 0 && twin.Channel!.View.ReadInt32(4) == 0 &&
                    rig.Channel.Velocity == Vector3.Zero && rig.Window.ReadyTextsForTest().Ready == twin.Window.ReadyTextsForTest().Ready &&
                    rig.Window.BobStateForTest == twin.Window.BobStateForTest && rig.Window.FlightMotionKindForTest == 0 && twin.Window.FlightMotionKindForTest == 0;
                double flown = (run.EndAt - run.StartAt) / 1000.0;
                Check(flown >= plan.Duration - .001 && flown <= plan.Duration + .15, $"{label}: starts, flies and lands within Duration + the touchdown grace (Duration {plan.Duration:0.000} s, flew {flown:0.000} s)");
                Check(endIsReset, $"{label}: the touchdown is the twin's instant Reset");
                rig.Tick();
                Check(RotationDegrees(rig.Rotation) < .01 && rig.Translation.Length() < .01f && rig.Calibration.Matches(rig.Start), $"{label}: level and at the start after the touchdown ({RotationDegrees(rig.Rotation):0.000} degrees, {rig.Translation.Length():0.0000} m)");

                double t0 = run.StartAt / 1000.0;
                var flying = rig.Poses.Where(pose => pose.Time >= t0 && pose.Time <= t0 + plan.Duration).ToList();
                var landed = flying[^1];
                // The turn is level from TurnEnd + 0.1 s on while the head is still on its way at TurnEnd.
                double lateTurn = flying.Where(pose => pose.Time >= t0 + plan.TurnEnd + .1).Select(pose => RotationDegrees(pose.Rotation)).DefaultIfEmpty(0).Max();
                double wayLeft = (flying.Where(pose => pose.Time <= t0 + plan.TurnEnd).Last().Head - landed.Head).Length();
                Check(lateTurn < .5 && plan.TurnEnd <= .85 * plan.Duration + 1e-9 && (plan.Distance < .5 || wayLeft > .01), $"{label}: the turn is level (under 0.5 degrees, {lateTurn:0.00}) from TurnEnd + 0.1 s ({plan.TurnEnd:0.000} s of {plan.Duration:0.000} s) and the head is still {wayLeft:0.000} m from home at TurnEnd");
                double peakTurn = 0;
                for (int i = 1; i < flying.Count; i++)
                {
                    double dt = flying[i].Time - flying[i - 1].Time;
                    if (dt <= 0) continue;
                    var step = Quaternion.Normalize(Quaternion.Conjugate(flying[i - 1].Rotation) * flying[i].Rotation);
                    peakTurn = Math.Max(peakTurn, 2 * Math.Atan2(new Vector3(step.X, step.Y, step.Z).Length(), Math.Abs(step.W)) / dt);
                }
                Check(peakTurn <= turnLimit * 1.1, $"{label}: the peak turn rate {peakTurn:0.0000} rad/s stays within TurnRate + 10% ({turnLimit * 1.1:0.0000}); Duration {plan.Duration:0.000} s");
                // No speed jump (the same measure as the full run).
                double maxJump = 0, previousSpeed = 0;
                for (int i = 3; i < flying.Count; i++)
                {
                    double headSpeed = (flying[i].Head - flying[i - 3].Head).Length() / (flying[i].Time - flying[i - 3].Time);
                    if (i > 3) maxJump = Math.Max(maxJump, Math.Abs(headSpeed - previousSpeed));
                    previousSpeed = headSpeed;
                }
                double jumpBound =acceleration / 90.0 * 1.5 + .01;
                Check(maxJump <= jumpBound, $"{label}: no speed jump from pose to pose (over 3 poses) above Acceleration x dt x 1.5 + 1 cm/s (largest {maxJump:0.0000} m/s, bound {jumpBound:0.0000})");
            }
        }
    }
}
