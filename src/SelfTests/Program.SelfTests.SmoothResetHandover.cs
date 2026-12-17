// Self-tests: Smooth Reset hand-over: the driver's carry from every motion kind, speed continuity, virtual stop point, legacy fallback.
using System.Numerics;

internal static partial class Program
{
    private const double HandoverTick = 1.0 / 90;

    private static void TestSmoothResetHandover()
    {
        try
        {
            SmoothLegacyDriver = false;
            HandoverPureChecks();
            HandoverThrowChecks();
            HandoverBobChecks();
            HandoverKindChecks();
            HandoverRuleChecks();
            HandoverStallAndStopChecks();
            HandoverAppGlideChecks();
            HandoverAppBobChecks();
            SmoothResetClockLiveChecks();
        }
        finally { AppClock.TestNow = null; SmoothLegacyDriver = false; }
    }

    // The pure part (7.1): the braking law H, CarryBrake, the virtual stop point, and the plan with a carry.
    private static void HandoverPureChecks()
    {
        Check(SmoothReturn.BrakeIntegral(0) == 0 && SmoothReturn.BrakeIntegral(-1) == 0 && SrNear(SmoothReturn.BrakeIntegral(1), .5, 1e-12) && SmoothReturn.BrakeIntegral(3) == .5, "Brake law: H(0) = 0, H(1) = 0.5, 0.5 from there on");
        bool slope = true;
        for (int i = 1; i < 100; i++)
        {
            double x = i / 100.0, h = 1e-5, slopeNow = (SmoothReturn.BrakeIntegral(x + h) - SmoothReturn.BrakeIntegral(x - h)) / (2 * h);
            slope &= SrNear(slopeNow, 1 - SmoothReturn.Smoother(x), 1e-6);
        }
        Check(slope, "Brake law: H' = 1 - S along the whole curve");
        Check(SrNear(SmoothReturn.TurnAcceleration(50), 20 / Math.Sqrt(8), 1e-9) && SrNear(SmoothReturn.TurnAcceleration(0), 20, 1e-9) && SrNear(SmoothReturn.TurnAcceleration(100), 2.5, 1e-9), "Turn acceleration: 20 * 8^(-sigma) (7.071 at 50 %)");

        var carry = CarryBrake.Start(new Vector3(6, 0, 0), new Vector3(0, 1.2f, 0), 8, SmoothReturn.TurnAcceleration(50), 0);
        double tau = 1.875 * 6 / 8, peak = 0;
        for (int i = 0; i < 4000; i++)
        {
            double t = i * tau / 4000;
            peak = Math.Max(peak, Math.Abs(carry.VelocityAt(t + 1e-4).X - carry.VelocityAt(t).X) / 1e-4);
        }
        Check(SrNear(carry.Seconds, tau, 1e-9) && SrNear(carry.Left(0).X, .5 * 6 * tau, 1e-4) && carry.Left(carry.End + 1).Length() < 1e-4 && SrNear(carry.VelocityAt(0).X, 6, 1e-6) && peak <= 8 * 1.001 && !carry.None,
            $"CarryBrake: tau = 1.875 |v| / A, the way left at 0 is half of v tau, nothing at the end, the speed starts at v, the peak braking is A ({peak:0.000} m/s^2)");
        var capped = CarryBrake.Start(new Vector3(300, 0, 0), Vector3.Zero, 8, 3, 5);
        Check(capped.Seconds == 5 && CarryBrake.Start(new Vector3(.0005f, 0, 0), new Vector3(0, .00005f, 0), 8, 3, 0).None && CarryBrake.Start(Vector3.Zero, Vector3.Zero, 8, 3, 0).None, "CarryBrake: the cap is respected, a tiny speed and turn are no carry");

        // The virtual stop point and the commanded turn rate keep the plan: integrate a plan on the virtual offset while the driver's carry runs out.
        var rng = new Random(11);
        double worst = 0, worstHead = 0;
        var tiltedAxis = Vector3.Normalize(new Vector3(.6f, 1f, .4f)); // the carried spin is about a tilted axis, the plan's turn about up: only the right conjugation keeps the plan
        for (int round = 0; round < 20; round++)
        {
            var velocity = new Vector3((float)SrRange(rng, -6, 6), (float)SrRange(rng, -2, 2), (float)SrRange(rng, -6, 6));
            var omega = tiltedAxis * (float)SrRange(rng, -1.5, 1.5);
            var brake = CarryBrake.Start(velocity, omega, 8, 3.162, 0);
            var pivot = new Vector3(.2f, 1.7f, -.1f);
            var offset = (T: new Vector3(1, .5f, 2), R: SrYaw(.7));
            var plannedRate = new Vector3(0, .4f, 0);
            Vector3 t = offset.T;
            var r = offset.R;
            var (vt, vr) = SmoothReturn.VirtualOffset(t, r, pivot, brake.Left(0), RotationVectorOf(brake.TurnLeft(0)));
            double dt = 1.0 / 200;
            Quaternion plannedTurn = vr;
            Vector3 plannedHead = vt + Vector3.Transform(pivot, vr);
            for (int step = 0; step < 400; step++)
            {
                double time = step * dt;
                // the driver's carry moves the head and turns the offset; the commanded rate is the plan's rate seen from the carried frame
                var qrem = brake.TurnLeft(time);
                var commanded = SmoothReturn.CarriedOmega(plannedRate, RotationVectorOf(qrem));
                var carried = brake.VelocityAt(time + dt / 2);
                var spin = brake.OmegaAt(time + dt / 2);
                Vector3 head = t + Vector3.Transform(pivot, r);
                head += (carried + Vector3.Zero) * (float)dt;
                var turn = spin + commanded;
                float angle = turn.Length() * (float)dt;
                var newR = angle > 0 ? Quaternion.Normalize(Quaternion.CreateFromAxisAngle(turn / turn.Length(), angle) * r) : r;
                t = head - Vector3.Transform(pivot, newR);
                r = newR;
                plannedTurn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(plannedRate / plannedRate.Length(), plannedRate.Length() * (float)dt) * plannedTurn);
            }
            var (vt2, vr2) = SmoothReturn.VirtualOffset(t, r, pivot, brake.Left(2), RotationVectorOf(brake.TurnLeft(2)));
            worst = Math.Max(worst, SrAngle(vr2 * Quaternion.Conjugate(plannedTurn)));
            worstHead = Math.Max(worstHead, (vt2 + Vector3.Transform(pivot, vr2) - plannedHead).Length());
        }
        Check(worst < 1e-3 && worstHead < 1e-4, $"Virtual stop point and carried turn rate: with a spin about a tilted axis the commanded turn keeps the plan's heading (worst {worst:0.00000} rad) and the virtual head stays on the planned path (worst {worstHead:0.000000} m) over 2 s of carry");

        // The plan with no carry is today's plan; a carry only lengthens it, a carried turn takes no bank.
        var start = SrDriverStart(new Vector3(4, 0, 0), SrYaw(.5), SrHead, SrForward);
        var settings = new SmoothReturnSettings(50, 8, 50, 30);
        var plain = SmoothReturn.Plan(start, settings);
        var withZero = SmoothReturn.Plan(start with { Carry = default }, settings);
        Check(plain is not null && withZero is not null && plain.Duration == withZero.Duration && plain.Distance == withZero.Distance && plain.DriverSecondsLeft == 0, "Plan with an empty carry is the plan without one");
        var carried2 = SmoothReturn.Plan(start with { Carry = new SmoothReturnCarry(plain!.Duration + 3, 0, default, 0) }, settings);
        Check(carried2 is not null && carried2.Duration >= plain.Duration + 3 - 1e-9 && carried2.DriverSecondsLeft > 0, $"Plan with the driver's carry still running lasts at least as long as the carry ({carried2?.Duration:0.00} s)");
        var atHome = SmoothReturn.Plan(SrDriverStart(Vector3.Zero, Quaternion.Identity, SrHead, SrForward), settings);
        var atHomeCarried = SmoothReturn.Plan(SrDriverStart(Vector3.Zero, Quaternion.Identity, SrHead, SrForward) with { Carry = new SmoothReturnCarry(2, 0, default, 0) }, settings);
        Check(atHome is null && atHomeCarried is not null, "Plan: nothing to do is null only without a carry");

        // The calibration layer: no jump at the start, S at the end.
        var k0 = SrCalibration(3, -2, 40, .2f);
        var s = SrCalibration(0, 0, 0);
        var layerCarry = CarryBrake.Start(new Vector3(2, 0, 0), new Vector3(0, .5f, 0), 8, 3, 0);
        var at0 = SmoothReturn.CarriedCalibration(s, k0, SrHead, layerCarry, 0);
        var (standV, standO) = SmoothReturn.CalibrationRate(s, k0, k0, SrHead, 1);
        var later = SmoothReturn.CarriedCalibration(s, k0, SrHead, layerCarry, 1e-3);
        var (rateV, _) = SmoothReturn.CalibrationRate(s, at0, later, SrHead, 1e-3);
        var settled = SmoothReturn.CarriedCalibration(s, k0, SrHead, layerCarry, layerCarry.End + 1);
        var (restV, restO) = SmoothReturn.CalibrationRate(s, settled, SmoothReturn.CarriedCalibration(s, k0, SrHead, layerCarry, layerCarry.End + 2), SrHead, 1);
        Check(at0.Matches(k0) && standV.Length() < 1e-6 && standO.Length() < 1e-6 && (rateV - layerCarry.Velocity).Length() < .02f && restV.Length() < 1e-4 && restO.Length() < 1e-4,
            $"Calibration carry: the start is the current calibration, no rate for a calibration that stands, its speed at the start is the carry's ({rateV.Length():0.000} of 2 m/s), it rests when the carry is over");
    }

    private static Vector3 RotationVectorOf(Quaternion q)
    {
        q = Quaternion.Normalize(q);
        if (q.W < 0) q = Quaternion.Negate(q);
        var axis = new Vector3(q.X, q.Y, q.Z);
        float length = axis.Length();
        return length < 1e-12f ? Vector3.Zero : axis / length * (2 * MathF.Atan2(length, q.W));
    }

    /// <summary>What the seen head and the offset turn did from pose to pose between two pose indexes: the biggest step in the velocity and in the turn vector (per second), the lowest speed, the top speed.</summary>
    private static (double MaxSpeedStep, double MaxTurnStep, double MinSpeed, double TopSpeed) HandoverFeel(SmoothResetRig rig, int from, int to)
    {
        double maxSpeedStep = 0, maxTurnStep = 0, minSpeed = double.MaxValue, top = 0;
        Vector3? previousVelocity = null, previousTurn = null;
        to = Math.Min(to, rig.Poses.Count - 1);
        for (int i = Math.Max(1, from); i <= to; i++)
        {
            var (t0, h0, r0) = rig.Poses[i - 1];
            var (t1, h1, r1) = rig.Poses[i];
            double dt = t1 - t0;
            if (dt <= 0) continue;
            var velocity = (h1 - h0) / (float)dt;
            var turn = Quaternion.Normalize(r1 * Quaternion.Conjugate(r0));
            if (turn.W < 0) turn = Quaternion.Negate(turn);
            var axis = new Vector3(turn.X, turn.Y, turn.Z);
            var turnRate = axis.Length() < 1e-9f ? Vector3.Zero : Vector3.Normalize(axis) * (float)(2 * Math.Atan2(axis.Length(), turn.W) / dt);
            if (previousVelocity is { } pv && previousTurn is { } pt)
            {
                maxSpeedStep = Math.Max(maxSpeedStep, (velocity - pv).Length());
                maxTurnStep = Math.Max(maxTurnStep, (turnRate - pt).Length());
            }
            (previousVelocity, previousTurn) = (velocity, turnRate);
            minSpeed = Math.Min(minSpeed, velocity.Length());
            top = Math.Max(top, velocity.Length());
        }
        return (maxSpeedStep, maxTurnStep, minSpeed, top);
    }

    private static string HandoverText(string name, SmoothRun? run, int count, (double MaxSpeedStep, double MaxTurnStep, double MinSpeed, double TopSpeed) feel) =>
        $"{name}: no step at the hand-over (speed step {feel.MaxSpeedStep * 100:0.0} cm/s, turn step {feel.MaxTurnStep:0.0000} rad/s, lowest speed {feel.MinSpeed:0.00} m/s, ran {run?.EndAt - run?.StartAt} ms, {count} poses)";

    // 1 and 10: a 3D Space Drag throw (glide with spin about a pivot, bob on) and the same with the bob only.
    private static void HandoverThrowChecks()
    {
        foreach (bool bob in new[] { false, true })
        {
            using var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, bobbing: bob);
            rig.Tick();
            var pivot = rig.RawHead + new Vector3(.4f, 0, 0);
            rig.StartGlide(new Vector3(6, 0, 0), new Vector3(0, 1.2f, 0), pivot, 20, 20);
            for (int tick = 0; tick < 12; tick++) rig.Tick();
            int pressed = rig.Poses.Count;
            var run = SmoothFly(rig);
            string name = bob ? "3D Space Drag throw with the bob on" : "3D Space Drag throw";
            Check(run is not null && run.MaxWrites <= 1 && SmoothAtStart(rig), $"{name}: the Smooth Reset takes the glide over and lands at the start with an instant Reset (writes per tick {run?.MaxWrites})");
            if (run is null) continue;
            var feel = HandoverFeel(rig, pressed - 5, pressed + 30);
            double bound = 1.3 * Math.Max(8, 1.4) * HandoverTick + .01, turnBound = 1.3 * Math.Max(SmoothReturn.SpinBrake(8), 1.2 * 0.23) * HandoverTick + .001;
            Check(feel.MaxSpeedStep <= bound + (bob ? .1 : 0) && feel.MaxTurnStep <= turnBound + (bob ? .01 : 0) && feel.MinSpeed > 0, HandoverText(name, run, rig.Poses.Count - pressed, feel));
        }
    }

    // 10: the user's common start, hovering with Idle Bobbing in the driver (no glide, only the bob in the flight block): the driver carries the bob's velocity exactly, nothing stops dead.
    private static void HandoverBobChecks()
    {
        using var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, bobbing: true);
        for (int tick = 0; tick < 90 && !rig.Window.BobStateForTest.Owns; tick++) rig.Tick();
        for (int tick = 0; tick < 40; tick++) rig.Tick();
        bool owns = rig.Window.BobStateForTest.Owns;
        var before = rig.FlightVelocityNow;
        int pressed = rig.Poses.Count;
        rig.Window.Act(DashboardAction.WristSmoothReset);
        rig.Tick();
        var captured = rig.CapturedVelocity;
        bool carried = owns && before.Length() > 1e-3f && (captured - before).Length() < 1e-4f;
        var feel = HandoverFeel(rig, pressed - 5, pressed + 4);
        Check(carried && feel.MaxSpeedStep <= .02, $"Hand-over from a hovering bob in the driver: the capture sums exactly the bob's velocity ({before.Length() * 100:0.00} cm/s, off by {(captured - before).Length():0.000000} m/s, bob in the driver {owns}) and no step at the start (speed step {feel.MaxSpeedStep * 100:0.00} cm/s)");
        var run = SmoothFly(rig, press: false);
        Check(run is not null && SmoothAtStart(rig), $"Hand-over from a hovering bob: lands at the start with an instant Reset (ran {run?.EndAt - run?.StartAt} ms)");
    }

    // 2 and 3: Flight Mode with 3D: the flight's own glide (kind 2, decay, with and without spin) and a fall onto a floor.
    private static void HandoverKindChecks()
    {
        using (var rig = new SmoothResetRig(TeleportMode.Flight, SmoothTurned, SmoothFar, bobbing: true))
        {
            rig.Window.Act(DashboardAction.Flight3D);
            rig.Tick();
            rig.Channel!.Driver.SetFlight(new RotationDriver.FlightMotion(new Vector3(5, 0, 0), 0, Vector3.UnitY, 0, Epoch: 7, Decay: 1.6094f));
            rig.DriverRuns(12);
            int pressed = rig.Poses.Count;
            var run = SmoothFly(rig);
            var feel = HandoverFeel(rig, pressed - 5, pressed + 30);
            Check(run is not null && SmoothAtStart(rig) && feel.MaxSpeedStep <= 1.3 * 8 * HandoverTick + .1 && feel.MinSpeed > 0, HandoverText("Flight Mode with 3D, the flight's own glide", run, rig.Poses.Count - pressed, feel));
        }
        // The user's real Flight 3D release: the kind-2 glide plus the release spin (command -101, spin resistance 80) about a pivot 0.4 m from the head: speed AND turn rate continuous.
        using (var rig = new SmoothResetRig(TeleportMode.Flight, SmoothTurned, SmoothFar))
        {
            rig.Window.Act(DashboardAction.Flight3D);
            rig.Tick();
            rig.StartGlide(Vector3.Zero, new Vector3(0, .8f, 0), rig.RawHead + new Vector3(.4f, 0, 0), 100, 80);
            rig.Channel!.Driver.SetFlight(new RotationDriver.FlightMotion(new Vector3(5, 0, 0), 0, Vector3.UnitY, 0, Epoch: 7, Decay: 1.6094f));
            rig.DriverRuns(12);
            int pressed = rig.Poses.Count;
            var run = SmoothFly(rig);
            var feel = HandoverFeel(rig, pressed - 5, pressed + 30);
            double turnBound = 1.3 * Math.Max(SmoothReturn.SpinBrake(8), 1.6094 * .8) * HandoverTick + .001;
            Check(run is not null && SmoothAtStart(rig) && feel.MaxSpeedStep <= 1.3 * 8 * HandoverTick + .1 && feel.MaxTurnStep <= turnBound && feel.MinSpeed > 0,
                HandoverText("Flight Mode with 3D, the glide with the release spin about a pivot", run, rig.Poses.Count - pressed, feel));
        }
        // A real fall under gravity onto the flight floor (Floor on, a floor axis, a limit below the start, falling gravity): the capture takes the fall and the floor guard stops it at the floor.
        using (var rig = new SmoothResetRig(TeleportMode.Flight, Quaternion.CreateFromYawPitchRoll(150 * MathF.PI / 180, 0, 0), new Vector3(12, 0, -1)))
        {
            rig.Window.Act(DashboardAction.Flight3D);
            rig.Tick();
            float startHeight = rig.SeenHead.Y;
            rig.Channel!.Driver.SetFlight(new RotationDriver.FlightMotion(new Vector3(2, 0, 0), 0, Vector3.UnitY, 0, Epoch: 7, Decay: 1, Fall: -1, Gravity: -9.8f, Floor: true, FloorAxis: Vector3.UnitY, FloorLimit: -.7f));
            rig.DriverRuns(20);
            float fallen = startHeight - rig.SeenHead.Y;
            int pressed = rig.Poses.Count;
            var run = SmoothFly(rig);
            var feel = HandoverFeel(rig, pressed - 5, pressed + 30);
            float lowest = float.MaxValue;
            for (int i = pressed - 2; i < rig.Poses.Count; i++) lowest = Math.Min(lowest, rig.Poses[i].Head.Y);
            float floor = startHeight - .7f;
            Check(run is not null && SmoothAtStart(rig) && fallen > .2f && fallen < .7f && lowest >= floor - .01f && lowest < floor + .02f && feel.MaxSpeedStep <= 1.3 * 60 * HandoverTick + .1 && feel.MinSpeed > 0,
                HandoverText($"Flight Mode with 3D, a fall under gravity onto the floor (fell {fallen:0.00} m, lowest {lowest - floor:+0.000;-0.000} m from the floor)", run, rig.Poses.Count - pressed, feel));
        }
    }

    // 4, 5: toward home, away, spin only, and a speed far above the cap.
    private static void HandoverRuleChecks()
    {
        var cases = new (string Name, Vector3 Velocity, Vector3 Spin)[]
        {
            ("toward home, fast", new Vector3(-9, 0, 0.5f), Vector3.Zero),
            ("toward home, slow", new Vector3(-.3f, 0, 0), Vector3.Zero),
            ("away from home", new Vector3(7, 0, 0), Vector3.Zero),
            ("spin only", Vector3.Zero, new Vector3(0, 1.5f, 0)),
        };
        foreach (var (name, velocity, spin) in cases)
        {
            using var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar);
            rig.Tick();
            rig.StartGlide(velocity, spin, rig.RawHead, 20, 20);
            for (int tick = 0; tick < 12; tick++) rig.Tick();
            int pressed = rig.Poses.Count;
            var run = SmoothFly(rig);
            var feel = HandoverFeel(rig, pressed - 5, rig.Poses.Count - 4);
            Check(run is not null && SmoothAtStart(rig) && feel.TopSpeed <= (velocity.Length() + run.Plan.Duration * 0 + 50) * 1.05, $"Hand-over {name}: lands at the start ({run?.EndAt - run?.StartAt} ms, top speed {feel.TopSpeed:0.00} m/s)");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            rig.Tick();
            rig.Window.SetSmoothResetValuesForTest(50, 8, 50, 5);
            rig.StartGlide(new Vector3(300, 0, 0), Vector3.Zero, rig.RawHead, 0, 0);
            for (int tick = 0; tick < 6; tick++) rig.Tick();
            var run = SmoothFly(rig);
            double seconds = run is null ? -1 : (run.EndAt - run.StartAt) / 1000.0;
            Check(run is not null && SmoothAtStart(rig) && seconds <= run.Plan.Duration + .4, $"Hand-over at 300 m/s with a 5 s cap: lands by the planned time + 0.4 s ({seconds:0.00} s of {run?.Plan.Duration:0.00})");
        }
    }

    // 6, 7, 8: the wait for the driver, a stall during the carry, Action during the carry.
    private static void HandoverStallAndStopChecks()
    {
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            rig.Tick();
            rig.StartGlide(new Vector3(5, 0, 0), Vector3.Zero, rig.RawHead, 20, 20);
            for (int tick = 0; tick < 6; tick++) rig.Tick();
            rig.Window.Act(DashboardAction.WristSmoothReset);
            int sequence = rig.Channel!.FlightSequence;
            bool waiting = rig.Window.SmoothResetPhaseForTest != "Flying" && rig.Channel.View.ReadInt32(4) < 0;
            rig.PosesRun = false;
            bool quiet = true;
            for (int tick = 0; tick < 60 && rig.Window.SmoothResetRunning; tick++)
            {
                rig.Tick();
                if (rig.Window.SmoothResetRunning && (rig.Channel.FlightSequence != sequence || rig.Channel.View.ReadInt32(4) >= 0)) quiet = false;
            }
            Check(waiting && quiet && !rig.Window.SmoothResetRunning, $"Hand-over, no pose from the driver: no write and no command change while waiting for the ack, then the instant Reset after about 250 ms (waiting {waiting}, quiet {quiet}, running {rig.Window.SmoothResetRunning}, phase {rig.Window.SmoothResetPhaseForTest}, command {rig.Channel.View.ReadInt32(4)})");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            rig.Tick();
            rig.StartGlide(new Vector3(5, 0, 0), Vector3.Zero, rig.RawHead, 20, 20);
            for (int tick = 0; tick < 6; tick++) rig.Tick();
            bool began = SmoothBegin(rig, out long startAt, out var plan);
            Check(began && rig.Channel!.View.ReadInt32(4) == 3 && rig.Window.SmoothResetHandoverEpochForTest > 0, $"Hand-over: after the ack the command is 3 (command {rig.Channel!.View.ReadInt32(4)}, epoch {rig.Window.SmoothResetHandoverEpochForTest})");
            int epoch = rig.Window.SmoothResetHandoverEpochForTest;
            // A 400 ms stall of the app while the driver runs on.
            if (began) SmoothTickUntil(rig, startAt, plan!.Duration / 4);
            int stalledAt = rig.Poses.Count;
            rig.DriverRuns(36);
            var run = SmoothFly(rig, press: false);
            // From the last flying tick to about 30 poses after the re-capture: the speed never drops to a stop (a StopFlight would) and has no step bigger than the stale fade and the braking allow.
            var feel = HandoverFeel(rig, stalledAt - 2, stalledAt + 36 + 30);
            Check(began && run is not null && SmoothAtStart(rig) && rig.Window.SmoothResetHandoverEpochForTest > epoch && feel.MinSpeed > .05 && feel.MaxSpeedStep <= 1.3 * (8 + 8 * feel.TopSpeed) * HandoverTick + .1,
                $"Hand-over: a 400 ms stall during the carry is replanned (a new hand-over, epoch {epoch} -> {rig.Window.SmoothResetHandoverEpochForTest}, no stop: lowest speed {feel.MinSpeed:0.00} m/s, speed step {feel.MaxSpeedStep * 100:0.0} cm/s) and lands at the start");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            rig.Tick();
            rig.StartGlide(new Vector3(5, 0, 0), new Vector3(0, 1, 0), rig.RawHead, 20, 20);
            for (int tick = 0; tick < 6; tick++) rig.Tick();
            ulong held = 0;
            rig.Window.HoldForTest = origin => held = origin;
            bool began = SmoothBegin(rig, out long startAt, out var plan);
            if (began) SmoothTickUntil(rig, startAt, .2);
            rig.Tick(PadPressed());
            bool stopped = !rig.Window.SmoothResetRunning && rig.Window.ReadyTextsForTest().Ready == "Smooth Reset stopped." && held == 1;
            int after = rig.Poses.Count;
            for (int tick = 0; tick < 4; tick++) rig.Tick();
            double speed = HandoverFeel(rig, after, rig.Poses.Count).TopSpeed;
            Check(began && stopped && speed < .01, $"Hand-over: Action during the carry stops it (\"{rig.Window.ReadyTextsForTest().Ready}\", the same press drags: {held == 1}, speed one pose later {speed:0.000} m/s)");
        }
    }

    // 11: an Idle Bob the app moves itself (BobInDriver off, as with Gravity 3D in 3D Space Drag): its height rate goes on through the start, braked on the calibration layer, instead of stopping dead.
    private static void HandoverAppBobChecks()
    {
        using var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, Quaternion.Identity, Vector3.Zero, bobbing: true);
        rig.Window.SetBobInDriverForTest(false);
        float last = rig.AppSeen.Y, step = 0, peak = 0;
        int ticks = 0;
        for (; ticks < 600; ticks++)
        {
            rig.Tick();
            float y = rig.AppSeen.Y;
            step = y - last;
            last = y;
            if (ticks > 200) peak = Math.Max(peak, Math.Abs(step));
            if (ticks > 360 && peak > 1e-4f && Math.Abs(step) >= .85f * peak) break; // pressed near the fastest part of the wave
        }
        bool hovering = rig.Window.HoveringNow && !rig.Window.BobStateForTest.Owns;
        float before = step;
        rig.Window.Act(DashboardAction.WristSmoothReset);
        rig.Tick();
        float after = rig.AppSeen.Y - last;
        // The carry brakes the bob's rate v in tau = 1.875 v / A on the way 0.5 v tau (a fraction of a millimetre for a bob); a bob that stopped dead would move nothing.
        float rate = Math.Abs(before) / .011f, expected = .5f * rate * (1.875f * rate / 8);
        Check(hovering && Math.Abs(before) > 1e-4f && Math.Sign(after) == Math.Sign(before) && Math.Abs(after) >= .6f * expected && Math.Abs(after) <= 1.5f * expected,
            $"Hand-over from an Idle Bob the app moves: the height rate goes on at the start and brakes ({before * 1000:0.000} mm per tick before, {after * 1000:0.000} mm in the first tick after, the carry's way {expected * 1000:0.000} mm, hovering {hovering})");
        var run = SmoothFly(rig, press: false);
        Check(run is not null && SmoothAtStart(rig), $"Hand-over from an app-side bob: lands at the start with an instant Reset (ran {run?.EndAt - run?.StartAt} ms)");
    }

    // 9: the app's own glide (Space Drag, no driver glide): the same hand-over, carried by the calibration layer.
    private static void HandoverAppGlideChecks()
    {
        using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero);
        rig.Tick();
        rig.Window.SetAppGlideForTest(new Vector3(4, 0, 0), .8f, rig.RawHead);
        Check(rig.Window.AppGlideForTest, "Hand-over: the app's own glide is set up for the check");
        var run = SmoothFly(rig, limitMs: 60_000);
        Check(run is not null && SmoothAtStart(rig) && !rig.Window.AppGlideForTest, $"Hand-over from the app's own glide: the Smooth Reset ends it, lands at the start with an instant Reset (ran {run?.EndAt - run?.StartAt} ms)");
    }
}
