// Self-tests: Smooth Reset on the live path (SmoothResetRig: Driver.cpp flight model with the turn about the head): full runs, end = instant Reset, stops, finishes, refusals, bob, stalls.
using System.Numerics;

internal static partial class Program
{
    /// <summary>
    /// A window on a stand-in driver channel with a model of Driver.cpp's flight code including the turn: on every headset pose (90 per second) it takes a new flight block when the sequence moved
    /// (velocity, turn axis and rate), moves the offset by the velocity, then turns it about the raw head (the seen head stays), fades a write older than 250 ms (e^-8t), stops one older than 1500 ms,
    /// clears everything on command 0 and publishes the offset (and the flight offset) on tracked head poses. The window sees the head the apps see (the offset applied to the raw head).
    /// With the current driver (channel 704 bytes, flightVersion 3) the model also has the command glide (cmd below 0: coast and spin about a pivot, headset poses only), the flight's own decay, fall and floor
    /// (epoch rules), and the hand-over: its own capture of glide + flight + carry into a twist at the head, the smooth braking of it on the driver's clock (its own H, no call into SmoothReturn) and the carry
    /// published with the offset (carryEpoch, left, turn left, seconds, velocity, spin). <c>legacyDriver</c> = an older driver (636 bytes, version 2) with the plain model above.
    /// </summary>
    private sealed partial class SmoothResetRig : IDisposable
    {
        public readonly FlightStandIn? Channel;
        public readonly MainWindow Window;
        public readonly PlaySpace Space;
        public readonly CalibrationSnapshot Start;
        public CalibrationSnapshot Calibration;
        public int Shown, Reads;
        public Vector3 Translation, RawHead = new(.1f, 1.7f, -.3f), Total;
        public Quaternion Rotation = Quaternion.Identity, RawOrientation = Quaternion.CreateFromYawPitchRoll(.3f, .1f, 0);
        public long Now = 2_000_000;
        /// <summary>False = the headset is not tracked (no offset is published, the head seam says so). <see cref="PosesRun"/> false = no pose at all (the counter stands still).</summary>
        public bool HeadTracked = true, PosesRun = true, Jittery;
        /// <summary>The head the apps see and the offset rotation, at every pose.</summary>
        public readonly List<(double Time, Vector3 Head, Quaternion Rotation)> Poses = [];
        private double nextPose = -1, last = -1, lastWriteAt;
        private Vector3 velocity, axis;
        private float spin;
        private int seen, poseSequence, offsetSequence;
        private readonly Random random = new(7);

        public readonly bool Legacy;
        public SmoothResetRig(TeleportMode mode, Quaternion rotation, Vector3 translation, bool withDriver = true, bool bobbing = false, bool legacyDriver = false, int channelBytes = 0, int turnVersion = 4, CalibrationSnapshot? start = null)
        {
            legacyDriver |= SmoothLegacyDriver;
            Legacy = legacyDriver;
            Start = Calibration = start ?? NewUprightCalibration();
            Space = new PlaySpace(() => { Reads++; return Calibration; }, shown => { Shown++; Calibration = shown; }, () => { });
            Window = new MainWindow(connectOnShow: false);
            Window.UseNeutralGimmickValuesForTest();
            if (withDriver)
            {
                Channel = legacyDriver ? new FlightStandIn(636, 2) : channelBytes == 704 ? new FlightStandIn(704, 3) : channelBytes == 748 ? new FlightStandIn(748, 3, 1) : channelBytes == 760 ? new FlightStandIn(760, 3, 2) : channelBytes == 840 ? new FlightStandIn(840, 3, turnVersion, 3) : new FlightStandIn(984, 3, turnVersion, 3, 3, 1);
                Window.UseDriverForTest(Channel.Driver);
                Window.AssumeDriverReady(true);
            }
            Window.UseSpaceForTest(Space);
            Window.HeadPoseForTest = SeenPose;
            Window.SnapRollPivotForTest = PivotPose;
            Window.SelectMode(mode);
            if (Window.BobbingNow != bobbing) Window.Act(DashboardAction.IdleHoverBobbing);
            Window.Set3DReleaseForTest(0, 0, 0, false);
            AppClock.TestNow = Now;
            if (translation != Vector3.Zero || rotation != Quaternion.Identity) SetOffset(rotation, translation);
        }

        /// <summary>The head as SteamVR gives it to the app (the driver's offset applied to the raw head, no play space calibration).</summary>
        public Vector3 SeenHead => Vector3.Transform(RawHead, Rotation) + Translation;
        /// <summary>The head as the apps see it: through the shown calibration.</summary>
        public Vector3 AppSeen => Calibration.Origin.Unrotate(SeenHead - Calibration.Origin.Position);

        /// <summary>The apps read the head from SteamVR this many driver publishes late (0 = the pose of the latest one): the offset the app reads from the channel is newer than the head it sees.</summary>
        public int HeadLag;
        private readonly List<(Vector3 Head, Quaternion Turn)> headHistory = [];

        private TrackedPose SeenPose()
        {
            var turn = Quaternion.Normalize(Rotation * RawOrientation);
            var head = SeenHead;
            if (HeadLag > 0 && headHistory.Count > 0) (head, turn) = headHistory[Math.Max(0, headHistory.Count - 1 - HeadLag)];
            return new TrackedPose
            {
                Matrix = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, turn), Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn), head),
                Valid = (byte)(HeadTracked ? 1 : 0), Connected = 1, TrackingResult = 200,
            };
        }

        /// <summary>What a driver publish does for the head the apps see: one more pose in the history (<see cref="HeadLag"/> reads from it).</summary>
        private void RememberHead() => headHistory.Add((SeenHead, Quaternion.Normalize(Rotation * RawOrientation)));

        /// <summary>Puts an offset into the driver (command 2: a 3D drag was let go and keeps its offset).</summary>
        public void SetOffset(Quaternion rotation, Vector3 translation)
        {
            (Rotation, Translation) = (rotation, translation);
            Channel?.View.Write(4, 2);
            Publish();
        }

        /// <summary>One tick: the driver's poses up to now, then the window's tick as Tick runs it (the step, then the controller input, the bob flush at the end). Returns how often the flight block was written.</summary>
        public int Tick(DigitalAction action = default, DigitalAction reset = default, int ms = 0, float stick = 0, bool turnActive = false, bool dashboard = false)
        {
            if (action.Active == 0) action.Active = 1; // an idle Action button (a controller that is there), not a missing one
            int before = Channel?.FlightSequence ?? 0;
            Now += ms > 0 ? ms : Jittery ? 8 + random.Next(7) : 11;
            AppClock.TestNow = Now;
            if (Jittery)
            {
                RawHead += new Vector3(random.NextSingle() - .5f, random.NextSingle() - .5f, random.NextSingle() - .5f) * .006f;
                RawOrientation = Quaternion.Normalize(RawOrientation * Quaternion.CreateFromYawPitchRoll((random.NextSingle() - .5f) * .03f, (random.NextSingle() - .5f) * .03f, (random.NextSingle() - .5f) * .03f));
            }
            AdvanceTo(Now);
            Window.SmoothResetInputForTest(Now, action, reset, stick, turnActive, dashboard);
            return Channel is null ? 0 : (Channel.FlightSequence - before) / 2;
        }

        /// <summary>Only the driver runs for this many ticks (a glide that goes on in the driver while the app does nothing).</summary>
        public void DriverRuns(int ticks)
        {
            for (int tick = 0; tick < ticks; tick++)
            {
                Now += 11;
                AppClock.TestNow = Now;
                AdvanceTo(Now);
            }
        }

        private void AdvanceTo(long nowMs)
        {
            if (Channel is null || !PosesRun) return;
            double t = nowMs / 1000.0;
            if (nextPose < 0) nextPose = t;
            while (nextPose <= t)
            {
                Pose(nextPose);
                nextPose += FlightStandIn.PoseEvery;
            }
        }

        private void Pose(double t)
        {
            if (!Legacy)
            {
                PoseCurrent(t);
                return;
            }
            var view = Channel!.View;
            if (view.ReadInt32(4) == 0)
            {
                (Translation, Rotation, Total, velocity, spin, seen, last) = (Vector3.Zero, Quaternion.Identity, Vector3.Zero, Vector3.Zero, 0f, 0, -1);
            }
            else
            {
                int sequence = view.ReadInt32(424);
                if (sequence != 0 && (sequence & 1) == 0 && sequence != seen)
                {
                    seen = sequence;
                    lastWriteAt = t;
                    velocity = new(view.ReadSingle(436), view.ReadSingle(440), view.ReadSingle(444));
                    var direction = new Vector3(view.ReadSingle(448), view.ReadSingle(452), view.ReadSingle(456));
                    float rate = view.ReadSingle(460);
                    (axis, spin) = direction.Length() > .5f ? (Vector3.Normalize(direction), rate) : (Vector3.Zero, 0f);
                }
                bool moving = (velocity.LengthSquared() > 1e-12f || MathF.Abs(spin) > 1e-9f) && t - lastWriteAt <= 1.5;
                if (!moving) last = -1;
                else
                {
                    if (last >= 0)
                    {
                        double seconds = Math.Min(t - last, .1);
                        bool stale = t - lastWriteAt > .25;
                        double fade = stale ? Math.Exp(-8 * seconds) : 1, mean = stale ? (1 - fade) / (8 * seconds) : 1;
                        var step = velocity * (float)(seconds * mean);
                        Translation += step;
                        Total += step;
                        float angle = (float)(spin * seconds * mean);
                        if (angle != 0)
                        {
                            var previous = Rotation;
                            Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axis, angle) * previous);
                            Translation += Vector3.Transform(RawHead, previous) - Vector3.Transform(RawHead, Rotation); // the turn is about the raw head: the seen head stays
                        }
                        velocity *= (float)fade;
                        spin *= (float)fade;
                        if (velocity.Length() < 1e-5f) velocity = Vector3.Zero;
                        if (MathF.Abs(spin) < 1e-7f) spin = 0;
                    }
                    last = t;
                }
            }
            if (HeadTracked) Publish();
            Poses.Add((t, SeenHead, Rotation));
        }

        private void Publish()
        {
            if (Channel is null) return;
            var view = Channel.View;
            view.Write(60, poseSequence + 1);
            Thread.MemoryBarrier();
            view.Write(64, Translation.X); view.Write(68, Translation.Y); view.Write(72, Translation.Z);
            view.Write(76, Rotation.X); view.Write(80, Rotation.Y); view.Write(84, Rotation.Z); view.Write(88, Rotation.W);
            Thread.MemoryBarrier();
            view.Write(60, poseSequence += 2);
            view.Write(464, offsetSequence + 1);
            Thread.MemoryBarrier();
            view.Write(468, Total.X); view.Write(472, Total.Y); view.Write(476, Total.Z);
            Thread.MemoryBarrier();
            view.Write(464, offsetSequence += 2);
        }

        public void Dispose()
        {
            AppClock.TestNow = null;
            Window.Dispose();
            Channel?.Dispose();
        }
    }

    /// <summary>True while the checks run against an earlier driver (636 bytes, flight version 2: no hand-over): every rig made then is one.</summary>
    private static bool SmoothLegacyDriver;

    private static readonly Quaternion SmoothTurned = Quaternion.CreateFromYawPitchRoll(150 * MathF.PI / 180, 20 * MathF.PI / 180, 0);
    private static readonly Vector3 SmoothFar = new(12, 2, -1);

    private static DigitalAction PadHeld() => new() { Active = 1, Pressed = 1, Origin = 1 };
    private static DigitalAction PadPressed() => new() { Active = 1, Pressed = 1, Changed = 1, Origin = 1 };

    private static double RotationDegrees(Quaternion q) => 2 * Math.Atan2(new Vector3(q.X, q.Y, q.Z).Length(), Math.Abs(q.W)) * 180 / Math.PI;

    private static float SegmentDistance(Vector3 point, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        float length = ab.LengthSquared();
        float along = length < 1e-12f ? 0 : Math.Clamp(Vector3.Dot(point - a, ab) / length, 0, 1);
        return (point - (a + ab * along)).Length();
    }

    private sealed record SmoothRun(long StartAt, long EndAt, SmoothReturn Plan, int MaxWrites, int Reads, int Shows, int StartingTicks);

    /// <summary>Presses the wrist button and ticks until the flight ended (null when it ended before it flew, or never ended). <paramref name="each"/> runs after every flying tick.</summary>
    private static SmoothRun? SmoothFly(SmoothResetRig rig, Action<SmoothResetRig>? each = null, long limitMs = 120_000, bool press = true)
    {
        if (press) rig.Window.Act(DashboardAction.WristSmoothReset);
        SmoothReturn? plan = null;
        long startAt = 0, spent = 0;
        int maxWrites = 0, readsBase = 0, showsBase = 0, readsEnd = 0, showsEnd = 0, startingTicks = 0;
        while (spent < limitMs)
        {
            long before = rig.Now;
            int writes = rig.Tick();
            spent += rig.Now - before;
            bool running = rig.Window.SmoothResetRunning;
            if (plan is null)
            {
                if (rig.Window.SmoothResetPhaseForTest == "Flying")
                {
                    (plan, startAt, readsBase, showsBase) = (rig.Window.SmoothReturnForTest, rig.Now, rig.Reads, rig.Shown);
                    (readsEnd, showsEnd) = (readsBase, showsBase);
                    // With the hand-over the flying step already ran in this tick (its one write and one preview).
                    maxWrites = Math.Max(maxWrites, writes);
                    each?.Invoke(rig);
                }
                else if (running) startingTicks++;
                else return null;
                continue;
            }
            maxWrites = Math.Max(maxWrites, writes);
            if (!running) return new SmoothRun(startAt, rig.Now, plan, maxWrites, readsEnd - readsBase, showsEnd - showsBase, startingTicks);
            (readsEnd, showsEnd) = (rig.Reads, rig.Shown);
            each?.Invoke(rig);
        }
        return null;
    }

    /// <summary>Presses the wrist button and ticks until the plan is made (the flight starts at this tick). False when it ended before.</summary>
    private static bool SmoothBegin(SmoothResetRig rig, out long startAt, out SmoothReturn? plan)
    {
        rig.Window.Act(DashboardAction.WristSmoothReset);
        (startAt, plan) = (0, null);
        for (int tick = 0; tick < 60; tick++)
        {
            rig.Tick();
            if (rig.Window.SmoothResetPhaseForTest == "Flying")
            {
                (startAt, plan) = (rig.Now, rig.Window.SmoothReturnForTest);
                return true;
            }
            if (!rig.Window.SmoothResetRunning) return false;
        }
        return false;
    }

    /// <summary>Ticks until this much of the planned time has passed.</summary>
    private static void SmoothTickUntil(SmoothResetRig rig, long startAt, double seconds)
    {
        for (int tick = 0; tick < 5000 && rig.Window.SmoothResetRunning && (rig.Now - startAt) / 1000.0 < seconds; tick++) rig.Tick();
    }

    private static bool SmoothAtStart(SmoothResetRig rig) => rig.Calibration.Matches(rig.Start) && rig.Channel!.View.ReadInt32(4) == 0;

    private static void TestSmoothResetLive()
    {
        try
        {
            // The core runs on the current driver (the hand-over) and again on an earlier one (636 bytes, version 2): the same results.
            foreach (bool legacy in new[] { false, true })
            {
                SmoothLegacyDriver = legacy;
                SmoothFullRunChecks();
                SmoothBothLayersChecks();
                SmoothStopChecks();
                SmoothFinishChecks();
                SmoothRobustChecks();
            }
            SmoothLegacyDriver = false;
            SmoothLandingPressChecks();
            SmoothControllerChecks();
            SmoothRefusalChecks();
            SmoothBobChecks();
            SmoothGlideChecks();
            SmoothTextChecks();
        }
        finally { AppClock.TestNow = null; SmoothLegacyDriver = false; }
    }

    // 1, 2, 3, 13: whole run (driver only) in the user's two main modes and Space Drag: the end is the instant Reset, the feel, the duration, the cost per tick.
    private static void SmoothFullRunChecks()
    {
        foreach (var (name, mode) in new[] { ("3D Space Drag", TeleportMode.SpaceDrag3D), ("Flight Mode with 3D", TeleportMode.Flight), ("Space Drag", TeleportMode.SpaceDrag) })
        {
            using var rig = new SmoothResetRig(mode, SmoothTurned, SmoothFar, bobbing: mode != TeleportMode.SpaceDrag);
            using var twin = new SmoothResetRig(mode, SmoothTurned, SmoothFar, bobbing: mode != TeleportMode.SpaceDrag);
            if (mode == TeleportMode.Flight)
            {
                rig.Window.Act(DashboardAction.Flight3D);
                twin.Window.Act(DashboardAction.Flight3D);
            }
            rig.Tick();
            var run = SmoothFly(rig);
            Check(run is not null, $"{name}: the Smooth Reset starts, flies and lands (ran {run?.EndAt - run?.StartAt} ms)");
            if (run is null) continue;
            twin.Window.ResetPlaySpaceForTest();
            bool endIsReset = rig.Calibration.Matches(twin.Calibration) && rig.Channel!.View.ReadInt32(4) == 0 && twin.Channel!.View.ReadInt32(4) == 0 &&
                rig.Channel.Velocity == Vector3.Zero && rig.Window.ReadyTextsForTest().Ready == twin.Window.ReadyTextsForTest().Ready &&
                rig.Window.BobStateForTest == twin.Window.BobStateForTest && rig.Window.FlightMotionKindForTest == 0 && twin.Window.FlightMotionKindForTest == 0;
            Check(endIsReset, $"{name}: the touchdown is an instant Reset in every way (calibration, driver command 0, flight block zero, text \"{rig.Window.ReadyTextsForTest().Ready}\", bob state, motion kind)");
            rig.Tick();
            Check(RotationDegrees(rig.Rotation) < .01 && rig.Translation.Length() < .01f && rig.Calibration.Matches(rig.Start), $"{name}: level and at the start after the touchdown ({RotationDegrees(rig.Rotation):0.000} degrees, {rig.Translation.Length():0.0000} m)");

            // Feel: the seen head's speed per pose.
            double t0 = run.StartAt / 1000.0, duration = run.Plan.Duration;
            var flying = rig.Poses.Where(pose => pose.Time >= t0 && pose.Time <= t0 + duration).ToList();
            double maxSpeed = 0, maxJump = 0, early = 0, previousSpeed = 0;
            // The speed is taken over 3 poses: the ticks (11 ms) and the poses (11.1 ms) beat, so one pose now and then meets two new writes (or none), which doubles one single step of the acceleration.
            for (int i = 3; i < flying.Count; i++)
            {
                double speed = (flying[i].Head - flying[i - 3].Head).Length() / (flying[i].Time - flying[i - 3].Time);
                if (flying[i].Time < t0 + .15) early = Math.Max(early, speed);
                if (i > 3) maxJump = Math.Max(maxJump, Math.Abs(speed - previousSpeed));
                maxSpeed = Math.Max(maxSpeed, speed);
                previousSpeed = speed;
            }
            Check(early < .3 && maxSpeed <= 50 * 1.05, $"{name}: the seen head starts from standing (first 150 ms: {early:0.000} m/s) and stays under the set speed (peak {maxSpeed:0.00} m/s)");
            // The way now runs at the full Acceleration (the default turn is shorter than the way), so the pose beat measures up to 0.1323 m/s: 1.5 instead of 1.3.
            Check(maxJump <= 8.0 / 90 * 1.5 + .01, $"{name}: no speed jump from pose to pose (over 3 poses) above Acceleration x dt x 1.5 + 1 cm/s (largest {maxJump:0.0000} m/s)");
            var lateTurn = flying.Where(pose => pose.Time >= t0 + .86 * duration).Select(pose => RotationDegrees(pose.Rotation)).DefaultIfEmpty(0).Max();
            double bank = 0;
            for (double t = 0; t < duration; t += .01) bank = Math.Max(bank, Math.Abs(run.Plan.BankAngle(t)) * 180 / Math.PI);
            Check(run.Plan.TurnEnd <= .85 * duration && lateTurn < .5 && bank <= 5.0001, $"{name}: the turn and the tilt are finished before 0.85 T (still {lateTurn:0.00} degrees at 0.86 T) and the bank stays within 5 degrees ({bank:0.00})");
            double flown = (run.EndAt - run.StartAt) / 1000.0;
            Check(flown >= duration - .001 && flown <= duration + .15, $"{name}: touchdown within T + 2 frames and a bit (T {duration:0.000} s, flew {flown:0.000} s)");
            Check(run.MaxWrites <= 1 && run.Reads == 0 && run.Shows == 0, $"{name}: a flying tick makes at most one flight-block write ({run.MaxWrites}), no live calibration read ({run.Reads}) and no preview ({run.Shows}); {run.StartingTicks} ticks settled the driver");
        }
    }

    // 4, 5, 13: the two layers together (a driver offset and a shown preview), and no driver at all.
    private static void SmoothBothLayersChecks()
    {
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.CreateFromYawPitchRoll(.6f, 0, 0), new Vector3(1.2f, 0, .3f)))
        {
            rig.Space.Jump(new Vector3(.9f, 0, .1f));
            rig.Space.Turn(rig.SeenHead, .5f);
            rig.Tick();
            Vector3 from = rig.AppSeen, to = rig.Start.Origin.Unrotate(rig.RawHead - rig.Start.Origin.Position);
            float worst = 0;
            int showsInTick = 0, shownBefore = rig.Shown;
            bool oneShowPerTick = true, firstStep = true;
            var run = SmoothFly(rig, r =>
            {
                worst = Math.Max(worst, SegmentDistance(r.AppSeen, from, to));
                // The Smooth Reset's start check (SyncStart under the held preview) shows once more (R5), in the same tick as the first flying step.
                oneShowPerTick &= r.Shown - shownBefore <= (firstStep ? 2 : 1);
                firstStep = false;
                showsInTick += r.Shown - shownBefore;
                shownBefore = r.Shown;
            });
            Check(run is not null && run.Plan.UsesDriver && run.Plan.UsesCalibration && SmoothAtStart(rig) && worst < .02f,
                $"Both layers (driver offset and shown preview): the flight ends at the start and the head path stays on the straight line (worst {worst * 100:0.0} cm)");
            Check(oneShowPerTick && showsInTick > 5 && run!.MaxWrites <= 1, $"Both layers: at most one preview and one flight-block write per tick ({showsInTick} previews in all)");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, withDriver: false))
        {
            rig.Space.Jump(new Vector3(2.5f, 0, 1));
            rig.Space.Turn(rig.SeenHead, -.8f);
            bool onlyCalibration = true;
            var run = SmoothFly(rig, r => onlyCalibration &= r.Window.SmoothReturnForTest is { UsesDriver: false, UsesCalibration: true });
            Check(run is not null && onlyCalibration && rig.Calibration.Matches(rig.Start) && rig.Shown > 10 && run.EndAt - run.StartAt >= run.Plan.Duration * 1000 - 1,
                $"No driver: the preview does the whole trip ({rig.Shown} previews), no flight writes, and it ends at the start");
        }
    }

    // 6: stops. Action stops where you are and starts the mode's own action; a mode change, a gimmick, wall placing and a running move stop it too.
    private static void SmoothStopChecks()
    {
        foreach (var (name, mode) in new[] { ("3D Space Drag", TeleportMode.SpaceDrag3D), ("Space Drag", TeleportMode.SpaceDrag), ("Flight Mode", TeleportMode.Flight) })
        {
            using var rig = new SmoothResetRig(mode, SmoothTurned, SmoothFar);
            if (mode == TeleportMode.Flight) rig.Window.Act(DashboardAction.Flight3D);
            ulong held = 0;
            rig.Window.HoldForTest = origin => held = origin;
            rig.Tick();
            Check(SmoothBegin(rig, out long startAt, out var plan), $"{name}: the flight starts for the Action stop");
            SmoothTickUntil(rig, startAt, plan!.Duration / 2);
            bool threw = false;
            string trace = "";
            try { rig.Tick(PadPressed()); }
            catch (NullReferenceException e) { threw = true; trace = e.StackTrace ?? ""; } // the mode's own action needs SteamVR (vr is null here): the throw coming out of the mode's own method is the proof that the same press went on
            double stoppedAt = (rig.Now - startAt) / 1000.0;
            bool stopped = !rig.Window.SmoothResetRunning && rig.Window.FlightMotionKindForTest == 0 && rig.Window.ReadyTextsForTest().Ready == "Smooth Reset stopped.";
            bool pressWentOn = mode == TeleportMode.SpaceDrag3D ? held == 1 : threw && trace.Contains(mode == TeleportMode.Flight ? "UpdateFly" : "UpdateDrag");
            for (int tick = 0; tick < 30; tick++) rig.Tick();
            var (planned, plannedRotation) = plan.DriverAt(stoppedAt);
            Vector3 plannedHead = planned + Vector3.Transform(rig.RawHead, plannedRotation);
            float offPlan = (rig.SeenHead - plannedHead).Length(), left = (rig.SeenHead - rig.RawHead).Length();
            Check(stopped && pressWentOn, $"{name}: Action stops the flight (\"{rig.Window.ReadyTextsForTest().Ready}\", running {rig.Window.SmoothResetRunning}, kind {rig.Window.FlightMotionKindForTest}, held {held}, threw {threw}) and the same press goes on to the mode's own action");
            Check(rig.Channel!.View.ReadInt32(4) != 0 && rig.Channel.Velocity == Vector3.Zero && offPlan < .15f && left > 2f,
                $"{name}: the driver keeps the offset reached ({offPlan * 100:0.0} cm from the plan, {left:0.0} m still to the start)");
        }
        var causes = new (string Name, Action<SmoothResetRig> Cause)[]
        {
            ("a mode change", rig => rig.Window.SelectMode(TeleportMode.Flight)),
            ("a gimmick turned on", rig => rig.Window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage)),
            ("wall placing", rig => rig.Window.Act(DashboardAction.DragWalls)),
            ("a custom playback", rig => rig.Window.StartCustomPlaybackForTest(new SavedPattern([Vector3.Zero, Vector3.UnitX], 1000))),
        };
        foreach (var (name, cause) in causes)
        {
            using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, SmoothTurned, SmoothFar);
            rig.Tick();
            bool began = SmoothBegin(rig, out long startAt, out var plan);
            SmoothTickUntil(rig, startAt, plan!.Duration / 3);
            cause(rig);
            for (int tick = 0; tick < 5; tick++)
            {
                try { rig.Tick(); }
                catch (NullReferenceException) { } // placing walls needs SteamVR (vr is null here); the flight is stopped by the step, which runs before it
            }
            Check(began && !rig.Window.SmoothResetRunning && rig.Channel!.Velocity == Vector3.Zero, $"{name} stops the flight where it is (no stuck state, flight block zero)");
        }
    }

    // 7b: Action pressed in the very tick the flight lands: that tick must not run the mode path (no hold or flight write after the Reset's command 0); the next press starts the mode's action as usual.
    private static void SmoothLandingPressChecks()
    {
        foreach (var (name, mode) in new[] { ("3D Space Drag", TeleportMode.SpaceDrag3D), ("Flight Mode", TeleportMode.Flight) })
        {
            int landingTick = 0;
            using (var probe = new SmoothResetRig(mode, SmoothTurned, SmoothFar)) // the same flight without a press: how many ticks it takes to land
            {
                if (mode == TeleportMode.Flight) probe.Window.Act(DashboardAction.Flight3D);
                probe.Tick();
                probe.Window.Act(DashboardAction.WristSmoothReset);
                while (landingTick < 5000)
                {
                    landingTick++;
                    probe.Tick();
                    if (!probe.Window.SmoothResetRunning) break;
                }
            }
            using var rig = new SmoothResetRig(mode, SmoothTurned, SmoothFar);
            using var twin = new SmoothResetRig(mode, SmoothTurned, SmoothFar);
            if (mode == TeleportMode.Flight) { rig.Window.Act(DashboardAction.Flight3D); twin.Window.Act(DashboardAction.Flight3D); }
            ulong held = 0;
            rig.Window.HoldForTest = origin => held = origin;
            rig.Tick();
            rig.Window.Act(DashboardAction.WristSmoothReset);
            for (int tick = 1; tick < landingTick; tick++) rig.Tick();
            bool flying = rig.Window.SmoothResetRunning;
            bool threw = false;
            int writes = -1;
            try { writes = rig.Tick(PadPressed()); }
            catch (NullReferenceException) { threw = true; }
            twin.Window.ResetPlaySpaceForTest();
            Check(flying && !threw && writes <= 1 && held == 0 && !rig.Window.SmoothResetRunning && SmoothAtStart(rig) && rig.Calibration.Matches(twin.Calibration) && rig.Channel!.Velocity == Vector3.Zero &&
                rig.Window.FlightMotionKindForTest == 0 && rig.Window.BobStateForTest == twin.Window.BobStateForTest,
                $"{name}: Action pressed in the landing tick runs no mode path (flying {flying}, flight-block writes {writes}, held {held}, threw {threw}, command {rig.Channel!.View.ReadInt32(4)}) and the end state is the instant Reset's");
            string trace = "";
            threw = false;
            foreach (var next in new[] { default, PadPressed() }) // the landing Reset cancelled the Action gesture (as any Reset does): a release and a new press start the action, in a tick that is no longer the landing one
            {
                try { rig.Tick(next); }
                catch (NullReferenceException e) { threw = true; trace = e.StackTrace ?? ""; } // as in the stop checks: the mode's own action needs SteamVR, its throw is the proof
            }
            bool started = mode == TeleportMode.SpaceDrag3D ? held == 1 : threw && trace.Contains("UpdateFly");
            Check(started, $"{name}: after the landing tick the next press starts the mode's action as usual (held {held}, threw {threw})");
        }
    }

    // 7: landing at once: a second Reset, a second wrist press, the SteamVR dashboard opening. The end state is the instant Reset's.
    private static void SmoothFinishChecks()
    {
        foreach (var (name, land) in new (string, Action<SmoothResetRig>)[]
        {
            ("a second Reset press", rig => rig.Tick(reset: PadPressed())),
            ("a second wrist press", rig => rig.Window.Act(DashboardAction.WristSmoothReset)),
            ("the dashboard opening", rig => rig.Window.DashboardOpenedForTest()),
        })
        {
            using var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar);
            using var twin = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar);
            rig.Tick();
            bool began = SmoothBegin(rig, out long startAt, out var plan);
            SmoothTickUntil(rig, startAt, plan!.Duration / 2);
            bool flying = rig.Window.SmoothResetRunning;
            land(rig);
            twin.Window.ResetPlaySpaceForTest();
            Check(began && flying && !rig.Window.SmoothResetRunning && SmoothAtStart(rig) && rig.Calibration.Matches(twin.Calibration) && rig.Channel!.Velocity == Vector3.Zero &&
                rig.Window.ReadyTextsForTest().Ready == twin.Window.ReadyTextsForTest().Ready && rig.Window.BobStateForTest == twin.Window.BobStateForTest && rig.Window.FlightMotionKindForTest == 0,
                $"{name} lands at once: the end state is the instant Reset's (\"{rig.Window.ReadyTextsForTest().Ready}\")");
            rig.Tick();
            Check(RotationDegrees(rig.Rotation) < .01 && rig.Translation.Length() < .001f, $"{name}: the driver is cleared");
        }
        // Starting (still settling) is landed by the dashboard too.
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            rig.Tick();
            rig.Window.Act(DashboardAction.WristSmoothReset);
            bool settling = rig.Window.SmoothResetPhaseForTest == "Starting";
            rig.Window.DashboardOpenedForTest();
            Check(settling && !rig.Window.SmoothResetRunning && SmoothAtStart(rig), "The dashboard opening while the driver still settles lands at once too");
        }
    }

    // 8: the controller's Reset button.
    private static void SmoothControllerChecks()
    {
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            rig.Tick();
            rig.Tick(reset: PadPressed());
            Check(!rig.Window.SmoothResetRunning && SmoothAtStart(rig), "Override Reset button off: the Reset button resets at once");
            rig.Tick();
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            rig.Window.Act(DashboardAction.SmoothResetOnController);
            rig.Tick();
            rig.Tick(reset: PadPressed());
            bool started = rig.Window.SmoothResetRunning && rig.Window.ReadyTextsForTest().Ready == "Flying back to your start position.";
            // Reset held on: the flight keeps going (holding Reset must not cancel the flight it started).
            for (int tick = 0; tick < 10; tick++) rig.Tick(reset: PadHeld());
            bool goesOn = rig.Window.SmoothResetRunning;
            for (int tick = 0; tick < 30; tick++) rig.Tick();
            bool flies = rig.Window.SmoothResetPhaseForTest == "Flying";
            Check(started && goesOn && flies, "Override Reset button on: Reset starts the flight and holding Reset for 10 ticks does not cancel it");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, Quaternion.CreateFromYawPitchRoll(.5f, 0, 0), new Vector3(2, 0, 1)))
        {
            rig.Window.Act(DashboardAction.SmoothResetOnController);
            rig.Window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
            rig.Tick();
            rig.Tick(reset: PadPressed());
            Check(rig.Window.IsGimmickOn && !rig.Window.SmoothResetRunning && rig.Channel!.View.ReadInt32(4) == 0, "Override on with a gimmick on: the Reset button is instant");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            rig.Window.Act(DashboardAction.SmoothResetOnController);
            rig.Tick();
            rig.Tick(PadHeld(), PadPressed());
            Check(!rig.Window.SmoothResetRunning && rig.Window.ReadyTextsForTest().Ready == "Action cancelled.", "Reset + Action cancels the Action and starts no flight");
        }
    }

    // 9: refusals on the wrist.
    private static void SmoothRefusalChecks()
    {
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, SmoothTurned, SmoothFar))
        {
            rig.Tick();
            rig.Window.StartDragForTest(rig.Calibration);
            rig.Window.Act(DashboardAction.WristSmoothReset);
            Check(!rig.Window.SmoothResetRunning && rig.Window.ReadyTextsForTest().Ready == "Release Action to fly back.", "A running drag refuses: \"Release Action to fly back.\"");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, SmoothTurned, SmoothFar))
        {
            rig.Tick();
            rig.Space.SetFlip(new SpaceFlip(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI)));
            rig.Window.Act(DashboardAction.WristSmoothReset);
            Check(!rig.Window.SmoothResetRunning && rig.Window.ReadyTextsForTest().Ready == "Wait until the space is turned back.", "A flipped space refuses: \"Wait until the space is turned back.\"");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, SmoothTurned, SmoothFar))
        {
            rig.Tick();
            rig.Window.Act(DashboardAction.DragWalls);
            rig.Window.Act(DashboardAction.WristSmoothReset);
            Check(!rig.Window.SmoothResetRunning && rig.Window.ReadyTextsForTest().Ready == "Finish placing walls first.", "Wall placing refuses: \"Finish placing walls first.\"");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, Quaternion.Identity, Vector3.Zero))
        {
            rig.Tick();
            var run = SmoothFly(rig);
            Check(run is null && !rig.Window.SmoothResetRunning && SmoothAtStart(rig) && rig.Window.ReadyTextsForTest().Ready == "Play space is already at its original position.",
                $"Nothing to fly: an instant Reset, \"{rig.Window.ReadyTextsForTest().Ready}\"");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            rig.Tick();
            Check(SmoothBegin(rig, out _, out _), "Upright test setup: the flight started");
            rig.Window.Act(DashboardAction.WristUpright);
            Check(rig.Window.SmoothResetRunning && !rig.Window.DriverLevelling && rig.Window.ReadyTextsForTest().Ready == "Smooth Reset turns you upright on the way.",
                "The Upright button during the flight only says that Smooth Reset turns you upright, and starts no level");
        }
    }

    // 10: Idle Bobbing in the user's two main modes: it pauses during the flight and carries on after the touchdown.
    private static void SmoothBobChecks()
    {
        foreach (var (name, mode) in new[] { ("3D Space Drag", TeleportMode.SpaceDrag3D), ("Flight Mode with 3D", TeleportMode.Flight) })
        {
            using var rig = new SmoothResetRig(mode, SmoothTurned, SmoothFar, bobbing: true);
            if (mode == TeleportMode.Flight) rig.Window.Act(DashboardAction.Flight3D);
            bool owned = false;
            for (int tick = 0; tick < 250; tick++)
            {
                rig.Tick();
                owned |= rig.Window.BobStateForTest.Owns;
            }
            bool bobbedBefore = owned && rig.Window.BobStateForTest.Owns;
            bool quiet = true;
            var run = SmoothFly(rig, r => quiet &= r.Window.BobStateForTest is { Owns: false, Wanted: false });
            Check(bobbedBefore && run is not null && quiet && run.MaxWrites <= 1, $"{name} with Idle Bobbing in the driver: no bob write during the flight and at most one write per tick");
            int delayMs = -1;
            for (int tick = 0; tick < 300 && delayMs < 0; tick++)
                if (rig.Tick() > 0) delayMs = (int)(rig.Now - run!.EndAt);
            Check(delayMs >= (mode == TeleportMode.SpaceDrag3D ? 200 : 0) && delayMs <= 2500 && rig.Window.BobStateForTest.Owns, $"{name}: the bob writes again after the touchdown ({delayMs} ms later)");
        }
    }

    // 11: robustness: stalls, a lost head, frozen poses.
    private static void SmoothRobustChecks()
    {
        var yaw = Quaternion.CreateFromYawPitchRoll(1f, 0, 0);
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar) { Jittery = true })
        {
            rig.Tick();
            var run = SmoothFly(rig);
            Check(run is not null && SmoothAtStart(rig) && run.EndAt - run.StartAt <= run.Plan.Duration * 1000 + 200, "Uneven ticks (8-14 ms) and a head that shakes: the flight still ends at the start on time");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, yaw, new Vector3(2.5f, 0, 1)))
        {
            rig.Tick();
            bool began = SmoothBegin(rig, out long startAt, out var plan);
            SmoothTickUntil(rig, startAt, plan!.Duration * .3);
            rig.Tick(ms: 400);
            double stalledAt = rig.Now / 1000.0;
            bool replans = rig.Window.SmoothResetPhaseForTest == "Starting";
            for (int tick = 0; tick < 3000 && rig.Window.SmoothResetRunning; tick++) rig.Tick();
            double jump = 0;
            var after = rig.Poses.Where(pose => pose.Time >= stalledAt).ToList();
            for (int i = 1; i < after.Count; i++) jump = Math.Max(jump, (after[i].Head - after[i - 1].Head).Length());
            Check(began && replans && !rig.Window.SmoothResetRunning && SmoothAtStart(rig) && jump <= .05, $"A 400 ms app stall plans again and still ends at the start (largest step after the stall {jump * 100:0.0} cm per pose)");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, yaw, new Vector3(6, 0, 1)))
        {
            rig.Tick();
            rig.Window.Act(DashboardAction.WristSmoothReset);
            int stalls = 0;
            for (int tick = 0; tick < 400 && rig.Window.SmoothResetRunning && stalls < 4; tick++)
            {
                rig.Tick();
                if (rig.Window.SmoothResetPhaseForTest == "Flying" && tick % 8 == 7)
                {
                    rig.Tick(ms: 400);
                    stalls++;
                }
            }
            Check(stalls == 4 && !rig.Window.SmoothResetRunning && SmoothAtStart(rig), $"The 4th stall finishes at once ({stalls} stalls)");
        }
        foreach (int blindTicks in new[] { 45, 100 })
        {
            using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, yaw, new Vector3(8, 0, 1));
            rig.Tick();
            bool began = SmoothBegin(rig, out long startAt, out var plan);
            SmoothTickUntil(rig, startAt, plan!.Duration * .2);
            rig.HeadTracked = false;
            for (int tick = 0; tick < blindTicks; tick++) rig.Tick();
            bool stillFlying = rig.Window.SmoothResetPhaseForTest == "Flying";
            rig.HeadTracked = true;
            for (int tick = 0; tick < 3000 && rig.Window.SmoothResetRunning; tick++) rig.Tick();
            bool atStart = SmoothAtStart(rig);
            if (blindTicks == 45) Check(began && stillFlying && atStart, "A head untracked for 500 ms: the flight keeps going and ends at the start");
            else Check(began && !stillFlying && atStart, "A head untracked for more than 1 s finishes at once");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, yaw, new Vector3(3, 0, 1)))
        {
            rig.Tick();
            rig.PosesRun = false;
            rig.Window.Act(DashboardAction.WristSmoothReset);
            for (int tick = 0; tick < 18; tick++) rig.Tick();
            bool waiting = rig.Window.SmoothResetPhaseForTest == "Starting";
            for (int tick = 0; tick < 12; tick++) rig.Tick();
            Check(waiting && !rig.Window.SmoothResetRunning && rig.Channel!.View.ReadInt32(4) == 0 && rig.Calibration.Matches(rig.Start), "A driver whose pose counter stands still: instant Reset after 250 ms");
        }
    }

    // 14: the user's main modes: the flight starts right after a glide.
    private static void SmoothGlideChecks()
    {
        // An earlier driver cannot take a running motion over: the flight stops it first and waits for the driver (the hand-over checks are in SmoothHandoverChecks).
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, bobbing: true, legacyDriver: true))
        {
            rig.Tick();
            rig.Channel!.View.Write(4, -51); // 3D Space Drag's release glide (kind 2): the driver coasts
            rig.Tick();
            rig.Window.Act(DashboardAction.WristSmoothReset);
            bool glideStopped = rig.Channel.View.ReadInt32(4) == 3;
            var run = SmoothFly(rig, press: false);
            Check(glideStopped && run is not null && run.StartingTicks >= 2 && SmoothAtStart(rig), $"3D Space Drag: a flight right after the glide stops it, waits for the driver ({run?.StartingTicks} ticks) and lands at the start");
        }
        using (var rig = new SmoothResetRig(TeleportMode.Flight, SmoothTurned, SmoothFar, legacyDriver: true))
        {
            rig.Window.Act(DashboardAction.Flight3D);
            rig.Tick();
            rig.Channel!.Driver.SetFlight(new RotationDriver.FlightMotion(new Vector3(4, 0, 0), 0, Vector3.UnitY, 0, Epoch: 1, Decay: 2)); // Flight Mode's release glide in the driver
            rig.DriverRuns(10);
            Vector3 gliding = rig.Translation;
            rig.Window.Act(DashboardAction.WristSmoothReset);
            Check(rig.Channel.Velocity == Vector3.Zero, "Flight Mode: a flight right after the glide stops the glide");
            var run = SmoothFly(rig, press: false);
            Check(run is not null && gliding != SmoothFar && SmoothAtStart(rig), $"Flight Mode with 3D: the flight after a glide ({(gliding - SmoothFar).Length():0.00} m flown) lands at the start ({run?.StartingTicks} settle ticks)");
        }
    }

    // A2 (status text).
    private static void SmoothTextChecks()
    {
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            rig.Tick();
            rig.Window.ResetPlaySpaceForTest();
            Check(rig.Window.ReadyTextsForTest().Ready == "Play space restored.", "An instant Reset that clears a driver offset says \"Play space restored.\" (3D Space Drag keeps its offset only in the driver)");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, Quaternion.Identity, Vector3.Zero))
        {
            rig.Tick();
            rig.Window.ResetPlaySpaceForTest();
            Check(rig.Window.ReadyTextsForTest().Ready == "Play space is already at its original position.", "An instant Reset with nothing to restore says it is already at its original position");
        }
    }
}
