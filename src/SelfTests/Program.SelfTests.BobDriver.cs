// Program: self-test checks for Idle Bobbing through the driver: BobServo against a model of the driver's flight integrator, the in-scope paths (no chaperone calls), one flight-block write per tick, stops, fallbacks, the calibration read cache and the hidden setting.
using System.IO.MemoryMappedFiles;
using System.Numerics;

internal static partial class Program
{
    /// <summary>
    /// A stand-in for the driver's side of the shared channel: a small model of Driver.cpp's flight code (readFlight / stepFlight). On every pose (90 per second) it takes a new velocity when the
    /// flight sequence moved, holds it until the next write (a zero velocity stops the integration and the next motion starts a new interval), fades one older than 250 ms, clears everything
    /// on command 0, stops one older than 1500 ms, and writes the summed flight offset and the pose offset back under a counter that moves by 2 per pose.
    /// With <see cref="Detailed"/> the poses come the way a headset and two controllers deliver them: several device poses per headset interval at uneven times, and only the headset pose
    /// publishes the offset (so what the app reads lags by up to one headset interval).
    /// </summary>
    private sealed class FlightStandIn : IDisposable
    {
        public const double PoseEvery = 1.0 / 90;
        private readonly MemoryMappedFile shared;
        public readonly MemoryMappedViewAccessor View;
        public readonly RotationDriver Driver;
        private readonly bool flight;
        private readonly int size;
        private double nextPose = -1, last = -1, speed, lastWriteAt;
        private Vector3 direction;
        private int seen, offsetSequence, poseSequence;
        /// <summary>What the driver has moved the tracked space by (its flightTotal), in the frame the apps see.</summary>
        public Vector3 Total;
        /// <summary>The offset block is left half written (odd counter): the app can not read it.</summary>
        public bool Hang;
        /// <summary>Uneven device poses, the offset published on headset poses only (off: one headset pose every 1/90 s, as the older checks expect).</summary>
        public bool Detailed;
        private readonly Random unevenness = new(11);
        private readonly List<(double At, bool Head)> upcoming = [];
        private double nextInterval = -1;

        public FlightStandIn(int size = 528, int flightVersion = 2, int turnVersion = 0, int bandVersion = 0, int freezeVersion = 0, int swingVersion = 0)
        {
            this.size = size;
            string channel = @"Local\OVRSpaceControl.Poses.test" + Guid.NewGuid().ToString("N");
            shared = MemoryMappedFile.CreateNew(channel, size);
            View = shared.CreateViewAccessor(0, size);
            View.Write(0, 4321);
            View.Write(12, Environment.TickCount);
            if (size >= 528) View.Write(524, Environment.TickCount);
            View.Write(376, 2);
            if (size >= 424) View.Write(420, flightVersion);
            if (size >= 748) View.Write(704, turnVersion);
            if (size >= 840) View.Write(760, bandVersion);
            if (size >= 984) { View.Write(840, freezeVersion); View.Write(888, swingVersion); }
            Driver = new RotationDriver(channel);
            Driver.Poll();
            flight = Driver.SupportsFlight;
        }

        /// <summary>The flight block's write counter (it moves by 2 per write of the app).</summary>
        public int FlightSequence => size >= 428 ? View.ReadInt32(424) : 0;
        public Vector3 Velocity => size >= 448 ? new(View.ReadSingle(436), View.ReadSingle(440), View.ReadSingle(444)) : default;

        public void AdvanceTo(long nowMs)
        {
            double t = nowMs / 1000.0;
            if (Detailed)
            {
                if (nextInterval < 0) nextInterval = t;
                // Each headset interval holds one headset pose and two controller poses at random places in it; poses are handled once their time has come.
                while (nextInterval <= t + PoseEvery)
                {
                    var poses = new List<(double At, bool Head)> { (nextInterval + unevenness.NextDouble() * PoseEvery, true), (nextInterval + unevenness.NextDouble() * PoseEvery, false), (nextInterval + unevenness.NextDouble() * PoseEvery, false) };
                    poses.Sort((a, b) => a.At.CompareTo(b.At));
                    upcoming.AddRange(poses);
                    nextInterval += PoseEvery;
                }
                while (upcoming.Count > 0 && upcoming[0].At <= t)
                {
                    Pose(upcoming[0].At, upcoming[0].Head);
                    upcoming.RemoveAt(0);
                }
                return;
            }
            if (nextPose < 0) nextPose = t;
            while (nextPose <= t)
            {
                Pose(nextPose);
                nextPose += PoseEvery;
            }
        }

        private void Pose(double t, bool head = true)
        {
            int command = View.ReadInt32(4);
            if (command == 0)
            {
                (Total, speed, last, seen) = (Vector3.Zero, 0, -1, 0);
            }
            else if (flight)
            {
                int sequence = View.ReadInt32(424);
                if (sequence != 0 && (sequence & 1) == 0 && sequence != seen)
                {
                    Vector3 velocity = new(View.ReadSingle(436), View.ReadSingle(440), View.ReadSingle(444));
                    seen = sequence;
                    lastWriteAt = t;
                    speed = velocity.Length();
                    if (speed > 1e-9) direction = velocity / (float)speed;
                }
                if (speed <= 1e-6 || t - lastWriteAt > 1.5) last = -1; // a write older than 1500 ms stops the motion
                else
                {
                    if (last >= 0)
                    {
                        double seconds = Math.Min(t - last, .1);
                        bool stale = t - lastWriteAt > .25;
                        double fade = stale ? Math.Exp(-8 * seconds) : 1, mean = stale ? (1 - fade) / (8 * seconds) : 1;
                        Total += direction * (float)(speed * seconds * mean);
                        speed *= fade;
                    }
                    last = t;
                    if (speed < 1e-5) speed = 0;
                }
            }
            if (!head) return;
            View.Write(60, poseSequence + 1);
            Thread.MemoryBarrier();
            View.Write(64, Total.X); View.Write(68, Total.Y); View.Write(72, Total.Z);
            View.Write(76, 0f); View.Write(80, 0f); View.Write(84, 0f); View.Write(88, 1f);
            Thread.MemoryBarrier();
            View.Write(60, poseSequence += 2);
            if (!flight) return;
            if (Hang) { View.Write(464, offsetSequence + 1); return; }
            View.Write(464, offsetSequence + 1);
            Thread.MemoryBarrier();
            View.Write(468, Total.X); View.Write(472, Total.Y); View.Write(476, Total.Z);
            Thread.MemoryBarrier();
            View.Write(464, offsetSequence += 2);
        }

        public void Dispose()
        {
            Driver.Dispose();
            View.Dispose();
            shared.Dispose();
        }
    }

    /// <summary>A window on a stand-in driver and a play space that counts its chaperone calls, stepped on a fake clock exactly like one tick of the app.</summary>
    private sealed class BobRig : IDisposable
    {
        public readonly FlightStandIn Driver;
        public readonly MainWindow Window;
        public readonly PlaySpace Space;
        public readonly CalibrationSnapshot Start;
        public CalibrationSnapshot Calibration;
        public int Shown, Reads;
        public long Now = 2_000_000, StartedAt = 2_000_000;
        private int lastSequence;

        public BobRig(TeleportMode mode, bool bobInDriver = true, int size = 528, int flightVersion = 2, bool bobbing = true, Quaternion? originTurn = null)
        {
            var turn = originTurn ?? Quaternion.CreateFromYawPitchRoll(.4f, .05f, .02f);
            var origin = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, turn), Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn), new Vector3(.3f, 0, -.2f));
            Start = Calibration = new CalibrationSnapshot(origin, [new(-1, 0, -1), new(1, 0, -1), new(1, 0, 1), new(-1, 0, 1)]);
            Space = new PlaySpace(() => { Reads++; return Calibration; }, shown => { Shown++; Calibration = shown; }, () => { });
            Driver = new FlightStandIn(size, flightVersion);
            Window = new MainWindow(connectOnShow: false);
            Window.UseDriverForTest(Driver.Driver);
            Window.UseSpaceForTest(Space);
            Window.SelectMode(mode);
            if (Window.BobbingNow != bobbing) Window.Act(DashboardAction.IdleHoverBobbing);
            Window.SetBobInDriverForTest(bobInDriver);
            AppClock.TestNow = Now;
            lastSequence = Driver.FlightSequence;
        }

        /// <summary>The last tick's work threw (see <c>throwAfter</c> of <see cref="Tick"/>).</summary>
        public bool Threw;

        /// <summary>
        /// One tick of <paramref name="ms"/> milliseconds: the driver's poses up to now, then the path as Tick runs it (flush at the end). Returns how often the flight block was written.
        /// <paramref name="throwAfter"/>: the work throws after the path ran (the flush must still happen); <paramref name="real"/>: the path runs first, then the window's real Tick.
        /// </summary>
        public int Tick(Action path, int ms = 11, bool throwAfter = false, bool real = false)
        {
            Now += ms;
            AppClock.TestNow = Now;
            Driver.AdvanceTo(Now);
            Threw = false;
            if (real)
            {
                path();
                Window.TickForTest();
            }
            else
            {
                try { Window.BobTickForTest(throwAfter ? () => { path(); throw new InvalidOperationException("tick work failed"); } : path); }
                catch (InvalidOperationException) when (throwAfter) { Threw = true; }
            }
            int sequence = Driver.FlightSequence;
            int writes = (sequence - lastSequence) / 2;
            lastSequence = sequence;
            return writes;
        }

        /// <summary>How far the user has been moved up (and along), in the play space's own frame: what the play space holds plus what the driver holds.</summary>
        public Vector3 Moved => Space.Offset + Start.Origin.Unrotate(Driver.Total);

        public void Dispose()
        {
            AppClock.TestNow = null;
            Window.Dispose();
            Driver.Dispose();
        }
    }


    private static void TestBobDriver()
    {
        try
        {
            BobServoChecks();
            BobPathChecks();
            BobStopChecks();
            BobGlideChecks();
            BobFallbackChecks();
            BobStallChecks();
            BobSettleChecks();
            BobFarOffsetChecks();
            BobFallbackStopChecks();
            BobFrameChecks();
            BobTickWrapperChecks();
            BobReadChecks();
            BobCalibrationCacheChecks();
            BobSettingChecks();
        }
        finally { AppClock.TestNow = null; }
    }

    // (a) The servo against the integrator model.
    private static void BobServoChecks()
    {
        foreach (float up in new[] { 1f, -1f })
        {
            using var channel = new FlightStandIn();
            var servo = new BobServo();
            var random = new Random(7);
            float phase = 0, intensity = 10;
            int tenths = 60;
            long now = 10_000, hoverTick = 0;
            double sum = 0, worst = 0;
            long worstAt = 0;
            float BobStep()
            {
                float previous = FlightSteering.HoverOffset(phase, (int)intensity);
                if (hoverTick == 0) hoverTick = now;
                phase = (phase + Math.Clamp((now - hoverTick) / 1000f, 0, .06f) * 40f / tenths) % 4f;
                hoverTick = now;
                return up * (FlightSteering.HoverOffset(phase, (int)intensity) - previous);
            }
            int ticks = 60_000 / 11;
            for (int i = 0; i < ticks; i++)
            {
                now += i == 1500 ? 100 : random.Next(8, 15);
                if (i == 2000) intensity = 20;
                if (i == 3000) tenths = 30;
                if (i == 4000) { intensity = 5; tenths = 100; }
                channel.AdvanceTo(now);
                float d = BobStep();
                bool read = channel.Driver.TryReadFlightOffset(out var offset, out int sequence);
                if (!servo.Started) servo.Start(offset, now, sequence);
                channel.Driver.SetBob(servo.Step(now, Vector3.UnitY * d, read, offset, sequence));
                sum += d;
                double error = Math.Abs(channel.Total.Y - sum);
                if (error > worst) (worst, worstAt) = (error, i);
            }
            // The run stops (the app would write a zero velocity at once); first let the feedback settle on its own: no new step, only the missing distance.
                        for (int i = 0; i < 150; i++)
            {
                now += random.Next(8, 15);
                channel.AdvanceTo(now);
                bool read = channel.Driver.TryReadFlightOffset(out var offset, out int sequence);
                channel.Driver.SetBob(servo.Step(now, Vector3.Zero, read, offset, sequence));
            }
            channel.Driver.StopFlight();
            now += 50;
            channel.AdvanceTo(now);
            double endError = Math.Abs(channel.Total.Y - sum);
            Check(worst <= .003, $"Bob servo (Up {up}): over 60 s with 8-14 ms ticks, a 100 ms hitch and intensity/time changes the driven height follows the commanded one within 3 mm at every tick (worst {worst * 1000:0.00} mm at tick {worstAt})");
            Check(endError <= .002, $"Bob servo (Up {up}): after the run stops and the feedback settled the driven height is within 2 mm of the commanded one (off by {endError * 1000:0.000} mm)");
            Check(servo.Rebaselines == 0 && Math.Abs(sum) < 1, $"Bob servo (Up {up}): the baseline never had to move in a normal run");
        }

        // The pure rules: the speed is capped, a far-off read moves the baseline (no correction), an implausible or stale read is ignored, no read = feed-forward only.
        var baseOffset = new Vector3(1, 2, 3);
        BobServo Fresh() { var servo = new BobServo(); servo.Start(baseOffset, 100, 10); return servo; }
        // The first SettleReads usable reads only set the baseline; the rules below are about the reads after them.
        BobServo Settled()
        {
            var servo = Fresh();
            for (int i = 0; i < BobServo.SettleReads; i++) servo.Step(100, Vector3.Zero, true, baseOffset, 11 + i);
            return servo;
        }
        var fastServo = Fresh();
        var fast = fastServo.Step(100, new Vector3(0, 5, 0), false, default, 0);
        var plainServo = Fresh();
        var plain = plainServo.Step(100, new Vector3(0, .002f, 0), false, default, 0);
        var sameServo = Fresh();
        sameServo.Step(100, new Vector3(0, .03f, 0), false, default, 0);
        var sameSequence = sameServo.Step(111, Vector3.Zero, true, baseOffset, 10);
        var correctServo = Settled();
        correctServo.Step(100, new Vector3(0, .04f, 0), false, default, 0);
        var corrected = correctServo.Step(111, Vector3.Zero, true, baseOffset, 20);
        var farServo = Settled();
        farServo.Step(100, new Vector3(0, .04f, 0), false, default, 0);
        var far = farServo.Step(111, Vector3.Zero, true, baseOffset + new Vector3(0, .5f, 0), 20);
        var badServo = Settled();
        var implausible = badServo.Step(100, Vector3.Zero, true, new Vector3(1e6f, 0, 0), 20);
        var notFinite = badServo.Step(111, Vector3.Zero, true, new Vector3(float.NaN, 0, 0), 22);
        // An overshoot of 20 cm (a stalled app) is corrected, not adopted; one of 35 cm is another motion and moves the baseline.
        var overshootServo = Settled();
        var overshoot = overshootServo.Step(111, Vector3.Zero, true, baseOffset + new Vector3(0, .2f, 0), 20);
        var beyondServo = Settled();
        var beyond = beyondServo.Step(111, Vector3.Zero, true, baseOffset + new Vector3(0, .35f, 0), 20);
        // The settle reads: whatever the driver reports in the first three usable reads becomes the baseline (no correction, no rebaseline count), the fourth read is corrected again.
        var settleServo = Fresh();
        var settleVelocities = new List<Vector3>();
        for (int i = 0; i < BobServo.SettleReads; i++) settleVelocities.Add(settleServo.Step(100 + 11 * i, Vector3.Zero, true, baseOffset + new Vector3(0, .25f * (i + 1), 0), 20 + i));
        var afterSettle = settleServo.Step(150, Vector3.Zero, true, baseOffset + new Vector3(0, .25f * BobServo.SettleReads + .02f, 0), 30);
        // A read that is not usable (no new counter) is no settle read.
        var skipServo = Fresh();
        for (int i = 0; i < 5; i++) skipServo.Step(100 + 11 * i, Vector3.Zero, true, baseOffset + new Vector3(0, 1, 0), 10);
        var skipped = skipServo.Step(160, Vector3.Zero, true, baseOffset + new Vector3(0, .05f, 0), 20);
        // The feedback works far from the origin up to PlausibleOffset (2,000 m is data) and not beyond it (20,000 m is feed-forward only).
        Vector3 farAway = new(0, 2000, 0), tooFar = new(0, 20_000, 0);
        BobServo SettledAt(Vector3 at) { var servo = new BobServo(); servo.Start(at, 100, 10); for (int i = 0; i < BobServo.SettleReads; i++) servo.Step(100, Vector3.Zero, true, at, 11 + i); return servo; }
        var farAwayVelocity = SettledAt(farAway).Step(111, Vector3.Zero, true, farAway + new Vector3(0, .02f, 0), 20);
        var tooFarVelocity = SettledAt(tooFar).Step(111, Vector3.Zero, true, tooFar + new Vector3(0, .02f, 0), 20);
        Check(MathF.Abs(fast.Length() - BobServo.MaxSpeed) < 1e-4f && MathF.Abs(plain.Y - .002f / .011f) < 1e-3f && sameSequence == Vector3.Zero,
            "Bob servo: the speed is capped at 2 m/s, feed-forward is the step over the tick time, and a read whose counter did not move gives no feedback");
        Check(corrected.Y is > .09f and <= BobServo.FeedbackLimit + 1e-4f && far == Vector3.Zero && farServo.Rebaselines == 1 && implausible == Vector3.Zero && notFinite == Vector3.Zero && badServo.Rebaselines == 0,
            "Bob servo: feedback is limited to 0.1 m/s, an error beyond the rebaseline distance moves the baseline instead, an implausible or non-finite offset is ignored");
        Check(MathF.Abs(overshoot.Y + BobServo.FeedbackLimit) < 1e-4f && overshootServo.Rebaselines == 0 && beyond == Vector3.Zero && beyondServo.Rebaselines == 1,
            $"Bob servo: an error of 20 cm (a stalled app's overshoot, the rebaseline distance is {BobServo.RebaselineDistance} m) is corrected at the feedback limit, one of 35 cm moves the baseline");
        Check(settleVelocities.All(v => v == Vector3.Zero) && settleServo.Rebaselines == 0 && MathF.Abs(afterSettle.Y + .06f) < 1e-3f && skipped == Vector3.Zero && skipServo.Rebaselines == 0,
            "Bob servo: the first three usable reads only set the baseline (no velocity, no rebaseline count), the next one is corrected, and a read without a new counter is no settle read");
        Check(MathF.Abs(farAwayVelocity.Y + .06f) < 1e-3f && tooFarVelocity == Vector3.Zero,
            "Bob servo: the feedback works with the driver's offset at 2,000 m and is feed-forward only at 20,000 m (beyond float32's millimetre range)");
    }

    private static readonly (TeleportMode Mode, string Name)[] BobPaths =
    [
        (TeleportMode.SpaceDrag, "Space Drag idle"), (TeleportMode.Teleport, "Teleport (Normal) idle"), (TeleportMode.Circle, "Teleport (Circle) idle"),
        (TeleportMode.Sweep, "Teleport (Sweep) idle"), (TeleportMode.Teleport, "Keep Space Drag active idle"), (TeleportMode.Flight, "Flight idle"), (TeleportMode.Flight, "Flight idle after a glide")
    ];

    private static Action BobPathStep(BobRig rig, string name) => name switch
    {
        "Space Drag idle" => () => rig.Window.DragStepForTest(0, false),
        "Keep Space Drag active idle" => () => rig.Window.UpdateInputForTest(rig.Now),
        "Flight idle" or "Flight idle after a glide" => () => rig.Window.UpdateFlyForTest(0, false, rig.Now),
        _ => () => rig.Window.TeleportIdleBobForTest(rig.Now)
    };

    private static BobRig NewBobRig(TeleportMode mode, string name, bool bobInDriver = true, int size = 528, int version = 2)
    {
        var rig = new BobRig(mode, bobInDriver, size, version);
        if (name == "Keep Space Drag active idle") rig.Window.Act(DashboardAction.KeepDragActive);
        return rig;
    }

    // (b) (c) The in-scope paths: no chaperone setup calls, one flight-block write per tick, the same motion as today's path.
    private static void BobPathChecks()
    {
        foreach (var (mode, name) in BobPaths)
        {
            using var rig = NewBobRig(mode, name);
            using var reference = NewBobRig(mode, name, bobInDriver: false);
            var path = BobPathStep(rig, name);
            var referencePath = BobPathStep(reference, name);
            if (name == "Flight idle after a glide")
            {
                // A glide that has just ended in the driver (the idle StopFlight calls of GlideInDriverStep run on every tick of this state).
                rig.Window.SetGlideForTest(true, true);
                reference.Window.SetGlideForTest(true, true);
            }
            int ticks = 2000, badWrites = 0, firstOwned = -1;
            double worst = 0;
            bool ownedFromFirstWanted = true;
            for (int i = 0; i < ticks; i++)
            {
                int ms = 8 + i % 7;
                int writes = rig.Tick(path, ms);
                reference.Tick(referencePath, ms);
                var owns = rig.Window.BobStateForTest.Owns;
                if (owns && firstOwned < 0) firstOwned = i;
                if (firstOwned >= 0)
                {
                    if (writes != 1) badWrites++;
                    worst = Math.Max(worst, Vector3.Distance(rig.Moved, reference.Moved));
                }
                else if (writes != 0) ownedFromFirstWanted = false;
            }
            double seconds = (rig.Now - rig.StartedAt) / 1000.0;
            Check(firstOwned >= 0 && firstOwned < 60 && ownedFromFirstWanted, $"Bob in the driver ({name}): the run starts in the driver (first owned tick {firstOwned}) and nothing is written before it");
            Check(rig.Shown == 0, $"Bob in the driver ({name}): 2000 frames cause no showPreview call (the old path made {reference.Shown})");
            Check(reference.Shown > 500, $"Bob in the driver ({name}): the old path really calls showPreview every frame ({reference.Shown} calls), so the zero above means something");
            Check(rig.Reads <= seconds / .5 + 2, $"Bob in the driver ({name}): at most one live calibration read per 500 ms ({rig.Reads} reads in {seconds:0.0} s)");
            Check(badWrites == 0, $"Bob in the driver ({name}): exactly one flight-block write per tick from the first owned tick on, so no stop and restart in between ({badWrites} ticks off)");
            Check(worst < .002, $"Bob in the driver ({name}): the user ends up where the old path put them, within 2 mm at every tick (worst {worst * 1000:0.00} mm)");
        }
    }

    // (d) Starts and stops: a run starts on the first wanted tick even though the step is 0; every stop writes a zero velocity that same tick and the phase is kept.
    private static void BobStopChecks()
    {
        var stops = new (string Name, Func<BobRig, Action> Stop)[]
        {
            ("Action pressed", rig => () => { rig.Window.DragPosesForTest = (_, _) => new TrackedPose { Matrix = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new Vector3(.2f, 1.1f, -.4f)), TrackingResult = 200, Valid = 1, Connected = 1 }; rig.Window.DragStepForTest(1, false); }),
            ("dashboard open (CancelAction)", rig => () => rig.Window.CancelActionForTest()),
            ("Idle Bobbing off", rig => () => { rig.Window.Act(DashboardAction.IdleHoverBobbing); rig.Window.DragStepForTest(0, false); }),
            ("mode switch", rig => () => rig.Window.SelectMode(TeleportMode.Teleport)),
            ("no idle step this tick (placing walls, a pattern running)", rig => () => { }),
        };
        foreach (var (name, stop) in stops)
        {
            using var rig = new BobRig(TeleportMode.SpaceDrag);
            var idle = BobPathStep(rig, "Space Drag idle");
            int firstWrites = -1;
            // The first wanted tick: the step is exactly 0 and the run still starts (one write, owned).
            for (int i = 0; i < 80 && !rig.Window.BobStateForTest.Owns; i++) firstWrites = rig.Tick(idle);
            float phaseAtStart = rig.Window.HoverPhaseForTest;
            bool startedWithZeroStep = rig.Window.BobStateForTest.Owns && firstWrites == 1 && rig.Driver.Velocity == Vector3.Zero && phaseAtStart == 0;
            for (int i = 0; i < 100; i++) rig.Tick(idle);
            float phase = rig.Window.HoverPhaseForTest;
            bool moving = rig.Driver.Velocity.LengthSquared() > 0 && phase > 0;
            int stopWrites = rig.Tick(stop(rig));
            bool stopped = !rig.Window.BobStateForTest.Owns && stopWrites == 1 && rig.Driver.Velocity == Vector3.Zero;
            int quiet = rig.Tick(() => { });
            // The next run continues the phase (it does not start from 0) and starts on its first wanted tick again.
            if (name == "Idle Bobbing off") rig.Window.Act(DashboardAction.IdleHoverBobbing);
            if (name == "mode switch") rig.Window.SelectMode(TeleportMode.SpaceDrag);
            int resumeWrites = 0;
            for (int i = 0; i < 80 && !rig.Window.BobStateForTest.Owns; i++) resumeWrites = rig.Tick(idle);
            float phaseAtResume = rig.Window.HoverPhaseForTest;
            bool continued = rig.Window.BobStateForTest.Owns && resumeWrites == 1 && MathF.Abs(phaseAtResume - phase) < .1f && phaseAtResume != 0;
            Check(startedWithZeroStep, $"Bob run start ({name}): the run starts on the first wanted tick although the step there is exactly 0 (writes {firstWrites}, owned {rig.Window.BobStateForTest.Owns})");
            Check(moving && stopped && quiet == 0, $"Bob stop ({name}): a zero velocity is written that same tick (one write, owned {rig.Window.BobStateForTest.Owns}) and nothing is written after it ({quiet})");
            Check(continued, $"Bob stop ({name}): the phase is kept ({phase:0.000} -> {phaseAtResume:0.000}) and the next run starts on its first wanted tick");
        }
        // Paused (the Enable button off): UpdateInput returns before any idle step, so the bob stops with the press of the button and stays stopped.
        using (var paused = new BobRig(TeleportMode.Teleport))
        {
            for (int i = 0; i < 120; i++) paused.Tick(() => paused.Window.UpdateInputForTest(paused.Now));
            bool was = paused.Window.BobStateForTest.Owns;
            int writes = paused.Tick(() => paused.Window.Act(DashboardAction.Toggle));
            int later = 0;
            for (int i = 0; i < 60; i++) later += paused.Tick(() => paused.Window.UpdateInputForTest(paused.Now));
            Check(was && writes == 1 && later == 0 && !paused.Window.BobStateForTest.Owns && paused.Driver.Velocity == Vector3.Zero && paused.Shown == 0,
                "Bob stop (paused): the bob stops with the press of the Enable button (one zero write) and nothing is written while the app is paused");
        }
        // CancelAction, ResetPlaySpace and Disconnect all let go of the flight block (and Reset clears the driver's offset, so the next run starts from a clean servo).
        foreach (var (name, end) in new (string, Action<BobRig>)[] { ("Reset", rig => rig.Window.ResetPlaySpaceForTest()), ("Disconnect", rig => rig.Window.DisconnectForTest()) })
        {
            using var rig = new BobRig(TeleportMode.SpaceDrag);
            var idle = BobPathStep(rig, "Space Drag idle");
            for (int i = 0; i < 120; i++) rig.Tick(idle);
            bool was = rig.Window.BobStateForTest.Owns;
            end(rig);
            Check(was && !rig.Window.BobStateForTest.Owns && rig.Driver.Velocity == Vector3.Zero && !rig.Window.BobServoForTest.Started, $"Bob owner ({name}): the bob lets go of the flight block and the servo starts clean");
        }
        // A real flight takes the flight block without a write of the bob's own: the bob lets go (stop: false) and the flight's single write stays.
        using (var flying = new BobRig(TeleportMode.Flight))
        {
            var idle = BobPathStep(flying, "Flight idle");
            for (int i = 0; i < 120; i++) flying.Tick(idle);
            bool was = flying.Window.BobStateForTest.Owns;
            int sequence = flying.Driver.FlightSequence;
            flying.Window.YieldBobForTest();
            Check(was && !flying.Window.BobStateForTest.Owns && flying.Driver.FlightSequence == sequence, "Bob owner: another motion that takes the flight block makes the bob let go without writing (the motion's own write is the one of the tick)");
        }
    }

    // (e) The release glide of a fast flight keeps its block; the bob starts only after the glide ended in the driver.
    private static void BobGlideChecks()
    {
        using var rig = new BobRig(TeleportMode.Flight);
        using var reference = new BobRig(TeleportMode.Flight, bobInDriver: false);
        foreach (var r in new[] { rig, reference }) r.Window.SetGlideForTest(true, false, new Vector3(0, 0, -20));
        var path = BobPathStep(rig, "Flight idle");
        var referencePath = BobPathStep(reference, "Flight idle");
        // Bytes 432..520 of the flight block (pivot, velocity, turn, floor, epoch, speed, decay, fall, gravity); the stamp (428) and the counter (424) differ by nature.
        byte[] Block(BobRig r) { var bytes = new byte[88]; r.Driver.View.ReadArray(432, bytes, 0, bytes.Length); return bytes; }
        int glideTicks = 0, writesOff = 0, ownedDuringGlide = 0;
        bool blockSame = true, glideBlockSeen = false;
        for (int i = 0; i < 4000; i++)
        {
            int writes = rig.Tick(path, 11);
            reference.Tick(referencePath, 11);
            bool glide = rig.Driver.View.ReadSingle(508) > 0;
            if (glide)
            {
                glideTicks++;
                glideBlockSeen = true;
                if (writes != 1) writesOff++;
                if (rig.Window.BobStateForTest.Owns) ownedDuringGlide++;
                blockSame &= Block(rig).AsSpan().SequenceEqual(Block(reference));
            }
            else if (glideBlockSeen) break;
        }
        // From the first tick after the glide the bob is in the driver, and the old path stopped moving the play space.
        int shownAtEnd = rig.Shown;
        for (int i = 0; i < 300; i++) { rig.Tick(path, 11); reference.Tick(referencePath, 11); }
        Check(glideTicks > 50 && writesOff == 0 && blockSame, $"Bob and Flight glide: the release tick and the whole glide keep their own block (epoch, decay, fall, floor) byte for byte as without the bob ({glideTicks} glide ticks)");
        Check(ownedDuringGlide == 0 && shownAtEnd > 0, $"Bob and Flight glide: during the glide the bob is not in the driver (today's path: {shownAtEnd} showPreview calls) ");
        Check(rig.Window.BobStateForTest.Owns && rig.Shown == shownAtEnd, "Bob and Flight glide: once the glide ended in the driver the bob takes over and moves the play space through the driver (no more showPreview)");
        Check(Vector3.Distance(rig.Moved, reference.Moved) < .02f, $"Bob and Flight glide: the user ends up where the old path put them (off by {Vector3.Distance(rig.Moved, reference.Moved) * 1000:0.0} mm)");
    }

    // (f) Fallback matrix: whatever the driver can not do, today's path runs and the flight block is never written.
    private static void BobFallbackChecks()
    {
        var cases = new (string Name, int Size, int Version, TeleportMode Mode, Action<BobRig> Setup)[]
        {
            ("channel without a flight block", 420, 2, TeleportMode.SpaceDrag, _ => { }),
            ("flight version 0", 528, 0, TeleportMode.SpaceDrag, _ => { }),
            ("driver not ready", 528, 2, TeleportMode.SpaceDrag, rig => rig.Window.AssumeDriverReady(false)),
            ("command is a glide with gravity (negative)", 528, 2, TeleportMode.SpaceDrag, rig => { rig.Driver.View.Write(48, 100); rig.Driver.View.Write(4, -101); }),
            ("command is a hold (16 or more)", 528, 2, TeleportMode.SpaceDrag, rig => rig.Driver.View.Write(4, 18)),
            ("3D Space Drag", 528, 2, TeleportMode.SpaceDrag3D, _ => { }),
            ("a gimmick on", 528, 2, TeleportMode.SpaceDrag, rig => rig.Window.Act(DashboardAction.GimmickToggle)),
            ("a flip set", 528, 2, TeleportMode.SpaceDrag, rig => rig.Space.SetFlip(new SpaceFlip(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI)))),
            ("the setting off", 528, 2, TeleportMode.SpaceDrag, rig => rig.Window.SetBobInDriverForTest(false)),
        };
        foreach (var (name, size, version, mode, setup) in cases)
        {
            using var rig = new BobRig(mode, true, size, version);
            using var reference = new BobRig(mode, false, size, version);
            setup(rig);
            if (name == "a gimmick on") reference.Window.Act(DashboardAction.GimmickToggle);
            if (name == "a flip set") reference.Space.SetFlip(new SpaceFlip(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI)));
            if (name is "command is a glide with gravity (negative)") { reference.Driver.View.Write(48, 100); reference.Driver.View.Write(4, -101); }
            if (name is "command is a hold (16 or more)") reference.Driver.View.Write(4, 18);
            int before = rig.Shown, referenceBefore = reference.Shown, sequence = rig.Driver.FlightSequence, writes = 0;
            for (int i = 0; i < 400; i++)
            {
                int ms = 8 + i % 7;
                writes += rig.Tick(() => rig.Window.DragStepForTest(0, false), ms);
                reference.Tick(() => reference.Window.DragStepForTest(0, false), ms);
            }
            bool owned = rig.Window.BobStateForTest.Owns;
            // A glide command, a gimmick or a hold left a little bob in neither path: what the bob moved must equal what the old path moved.
            Vector3 mine = rig.Space.Offset, theirs = reference.Space.Offset;
            Check(!owned && writes == 0 && rig.Driver.FlightSequence == sequence, $"Bob fallback ({name}): the driver is not given the bob ({writes} writes)");
            Check(rig.Shown - before > 0 && rig.Shown - before == reference.Shown - referenceBefore, $"Bob fallback ({name}): today's path runs, showPreview calls as without the driver ({rig.Shown - before} vs {reference.Shown - referenceBefore})");
            Check(Vector3.Distance(mine, theirs) < 1e-5f, $"Bob fallback ({name}): the same height as before (off by {Vector3.Distance(mine, theirs) * 1000:0.000} mm)");
        }
        // Every caller without a driver path (3D Space Drag's app-gravity fallback in UpdateDrag among them) takes today's path even on a good driver.
        using (var turn = new BobRig(TeleportMode.SpaceDrag3D))
        {
            int sequenceBefore = turn.Driver.FlightSequence, turnWrites = 0;
            for (int i = 0; i < 100; i++) turnWrites += turn.Tick(() => turn.Window.IdleBobForTest(BobPath.None, turn.Now));
            Check(turn.Window.BobStateForTest == (false, false) && turnWrites == 0 && turn.Driver.FlightSequence == sequenceBefore, "Bob fallback (3D Space Drag and Custom 3D steps): a step with no driver path is never carried by the driver");
        }

        // (i) A path switch in the middle of a run (the driver's offset becomes unreadable, then readable again) loses no step and applies none twice.
        using var switching = new BobRig(TeleportMode.SpaceDrag);
        using var steady = new BobRig(TeleportMode.SpaceDrag, bobInDriver: false);
        var switchingIdle = BobPathStep(switching, "Space Drag idle");
        var steadyIdle = BobPathStep(steady, "Space Drag idle");
        double worstSwitch = 0;
        bool fellBack = false, wentBack = false, ownedBefore = false;
        int shownBefore = 0, shownInGap = 0;
        for (int i = 0; i < 1500; i++)
        {
            if (i == 500) { switching.Driver.Hang = true; shownBefore = switching.Shown; ownedBefore = switching.Window.BobStateForTest.Owns; }
            if (i == 800) { switching.Driver.Hang = false; shownInGap = switching.Shown - shownBefore; }
            int ms = 8 + i % 7;
            switching.Tick(switchingIdle, ms);
            steady.Tick(steadyIdle, ms);
            if (i == 560) fellBack = !switching.Window.BobStateForTest.Owns && switching.Shown > shownBefore;
            if (i == 900) wentBack = switching.Window.BobStateForTest.Owns;
            worstSwitch = Math.Max(worstSwitch, Vector3.Distance(switching.Moved, steady.Moved));
        }
        Check(ownedBefore && fellBack && wentBack && shownInGap > 100, $"Bob path switch: unreadable offset -> today's path ({shownInGap} previews in the gap), readable again -> the driver again");
        Check(worstSwitch < .005f, $"Bob path switch: no step lost or applied twice, the sum of both paths follows the old path within 5 mm (worst {worstSwitch * 1000:0.00} mm)");
    }

    // (g) TryReadFlightOffset.
    private static void BobReadChecks()
    {
        using var channel = new FlightStandIn();
        var view = channel.View;
        var driver = channel.Driver;
        bool noSequence = !driver.TryReadFlightOffset(out var zero, out int zeroSequence) && zero == Vector3.Zero && zeroSequence == 0;
        view.Write(464, 6); view.Write(468, 1f); view.Write(472, 20f); view.Write(476, -3f);
        bool good = driver.TryReadFlightOffset(out var offset, out int sequence) && offset == new Vector3(1, 20, -3) && sequence == 6 && driver.FlightOffsetSequence == 6;
        view.Write(464, 7);
        bool odd = !driver.TryReadFlightOffset(out var tornOffset, out int tornSequence) && tornOffset == Vector3.Zero && tornSequence == 0;
        view.Write(464, 8); view.Write(472, float.NaN);
        bool broken = !driver.TryReadFlightOffset(out var nanOffset, out _) && nanOffset == Vector3.Zero;
        view.Write(472, 20f); view.Write(464, 0);
        bool back = !driver.TryReadFlightOffset(out _, out _) && driver.FlightOffsetSequence == 0;
        Check(noSequence && good && odd && broken && back, "TryReadFlightOffset: counter 0, an odd counter and a non-finite value give false and no data (never a zero vector as data); a good copy reads with its counter");

        // The driver writes while the app reads: a read that returns true is always one whole copy (all three values belong to its counter), whatever the timing.
        view.Write(464, 2); view.Write(468, 2f); view.Write(472, 2f); view.Write(476, 2f);
        using var stop = new CancellationTokenSource();
        var writer = Task.Run(() =>
        {
            int counter = 2;
            while (!stop.IsCancellationRequested)
            {
                view.Write(464, counter + 1);
                Thread.MemoryBarrier();
                view.Write(468, (float)(counter + 2)); view.Write(472, (float)(counter + 2)); view.Write(476, (float)(counter + 2));
                Thread.MemoryBarrier();
                view.Write(464, counter += 2);
            }
        });
        int reads = 0, torn = 0, failed = 0;
        var until = Environment.TickCount64 + 300;
        while (Environment.TickCount64 < until)
        {
            if (driver.TryReadFlightOffset(out var value, out int counterRead))
            {
                reads++;
                if (value.X != value.Y || value.Y != value.Z || value.X != counterRead) torn++;
            }
            else failed++;
        }
        stop.Cancel();
        writer.Wait();
        Check(reads > 100 && torn == 0, $"TryReadFlightOffset: against a writer in another thread every successful read is one consistent copy ({reads} reads, {torn} torn, {failed} refused)");
    }

    // (h) The live calibration read is kept until a chaperone event says it may be old; then for at most 500 ms more.
    private static void BobCalibrationCacheChecks()
    {
        var origin = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new Vector3(.1f, 0, .2f));
        var corners = new Vector3[] { new(-1, 0, -1), new(1, 0, -1), new(1, 0, 1), new(-1, 0, 1) };
        var calibration = new CalibrationSnapshot(origin, corners);
        int reads = 0, shown = 0, hidden = 0;
        long clock = 1000;
        var readTimes = new List<long>();
        var space = new PlaySpace(() => { reads++; readTimes.Add(clock); return calibration; }, s => { shown++; calibration = s; }, () => hidden++);
        space.CacheClock = () => clock;
        // (a) 60 s of calls every 11 ms and no event: one live read, ever.
        for (long end = clock + 60000; clock < end; clock += 11) space.CurrentCalibration();
        bool within = reads == 1;
        // (b) One event: a young entry is still used, the next call after it is 500 ms old reads once, then no more reads.
        space.EndPreview();
        space.CurrentCalibration();
        int readsAtStart = reads;
        clock += 100;
        space.NoteChaperoneChanged();
        space.CurrentCalibration();
        bool young = reads == readsAtStart;
        clock += 399;
        space.CurrentCalibration();
        bool notYet = reads == readsAtStart;
        clock += 1;
        space.CurrentCalibration();
        bool afterEvent = reads == readsAtStart + 1;
        for (long end = clock + 10000; clock < end; clock += 11) space.CurrentCalibration();
        bool oneRead = reads == readsAtStart + 1;
        bool after = young && notYet && afterEvent && oneRead;
        // (c) An event on every tick for 10 s: never more than one read per 500 ms.
        readTimes.Clear();
        int readsBeforeStorm = reads;
        for (long end = clock + 10000; clock < end; clock += 11) { space.NoteChaperoneChanged(); space.CurrentCalibration(); }
        int stormReads = reads - readsBeforeStorm;
        bool spaced = true;
        for (int i = 1; i < readTimes.Count; i++) spaced &= readTimes[i] - readTimes[i - 1] >= PlaySpace.LiveReadCacheMs;
        bool storm = stormReads is >= 19 and <= 21 && spaced;
        // An event with nothing cached is no stale mark: the entry read afterwards is fresh.
        space.EndPreview();
        space.NoteChaperoneChanged();
        space.CurrentCalibration();
        int readsFresh = reads;
        clock += 5000;
        space.CurrentCalibration();
        bool freshAfterEvent = reads == readsFresh;
        // (d) A preview drops it and wins afterwards: no read at all, however long it takes.
        var shifted = calibration.Shift(new Vector3(0, .1f, 0), true);
        space.Drag(calibration, new Vector3(0, .1f, 0));
        clock += 5000;
        int readsBefore = reads;
        var current = space.CurrentCalibration();
        bool previewWins = reads == readsBefore && Vector3.Distance(current.Origin.Position, shifted.Origin.Position) < 1e-6f && shown == 1;
        // EndPreview: back to live reads, a fresh one at once.
        space.EndPreview();
        space.CurrentCalibration(); space.CurrentCalibration();
        bool ended = reads == readsBefore + 1 && hidden == 1;
        // SetFlip: dropped (the next read is fresh), and the flip is a preview again.
        clock += 100;
        space.SetFlip(new SpaceFlip(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI)));
        bool flipped = reads == readsBefore + 2 && space.Flip is not null;
        space.SetFlip(null);
        space.EndPreview();
        // Reset reads directly (no cache for its own reads) and drops what was cached.
        int beforeReset = reads;
        space.CurrentCalibration();
        space.Reset();
        clock += 10;
        space.CurrentCalibration();
        bool reset = reads >= beforeReset + 2;
        // The cache clock going backwards never serves a stale read.
        clock -= 5000;
        int beforeBack = reads;
        space.CurrentCalibration();
        bool backwards = reads == beforeBack + 1;
        Check(within, "Calibration cache: 60 s of asks every 11 ms without a chaperone event make exactly one live read");
        Check(after, $"Calibration cache: after one event a young entry is still used, the entry 500 ms old is read once, and then no more reads (young {young}, not yet {notYet}, read {afterEvent}, then quiet {oneRead})");
        Check(storm && freshAfterEvent, $"Calibration cache: an event on every tick for 10 s makes at most one read per 500 ms ({stormReads} reads, spaced {spaced}); an event with nothing cached marks nothing");
        Check(previewWins && ended && flipped && reset && backwards, "Calibration cache: a preview wins (no read), EndPreview, SetFlip and Reset drop the cache, and a clock that goes backwards is no hit");

        // (e) The window's tick glue: the event flag the SteamVR poll took reaches the play space.
        int glueReads = 0;
        long glueClock = 1000;
        var gluePlay = new PlaySpace(() => { glueReads++; return calibration; }, _ => { }, () => { });
        gluePlay.CacheClock = () => glueClock;
        using var window = new MainWindow(connectOnShow: false);
        window.ChaperoneEventForTest(true); // no play space yet: nothing happens
        window.UseSpaceForTest(gluePlay);
        gluePlay.CurrentCalibration();
        glueClock += 600;
        window.ChaperoneEventForTest(false);
        gluePlay.CurrentCalibration();
        bool noFlag = glueReads == 1;
        window.ChaperoneEventForTest(true);
        gluePlay.CurrentCalibration();
        gluePlay.CurrentCalibration();
        bool flagged = glueReads == 2;
        window.UseSpaceForTest(null!);
        Check(noFlag && flagged, $"Calibration cache: the window passes a taken chaperone event on to the play space (no flag: no read, flag: one read after 500 ms; {glueReads} reads)");
    }

    // (j) The hidden setting.
    private static void BobSettingChecks()
    {
        string path = Path.Combine(Path.GetTempPath(), $"space-teleporter-bobdriver-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            File.WriteAllText(path, "{\"Mode\":\"Fly\"}");
            var old = file.Load();
            file.Save(new AppSettings { Mode = TeleportMode.Flight, BobInDriver = false });
            string written = File.ReadAllText(path);
            var off = file.Load();
            file.Save(new AppSettings { Mode = TeleportMode.Flight });
            var on = file.Load();
            using var window = new MainWindow(connectOnShow: false);
            bool windowDefault = window.SettingsNow.BobInDriver;
            window.SetBobInDriverForTest(false);
            Check(old.BobInDriver && AppSettings.FreshDefaults.BobInDriver && !off.BobInDriver && written.Contains("BobInDriver") && on.BobInDriver && windowDefault && !window.SettingsNow.BobInDriver,
                "BobInDriver: default true (also in a file without the key and in a fresh window), false round trips through the file, and the window saves what it uses");
        }
        finally { File.Delete(path); }
    }
}
