// Program: self-test checks for the Upright turn and the gimmick level on the live path (BeginUprightTurn / StepDriverLevel against a stand-in driver that models the replay of Driver.cpp): full run, timing, refusals, drops, gimmick take-over, hover kept.
using System.Numerics;

internal static partial class Program
{
    /// <summary>
    /// A window on a stand-in driver channel (the channel of <see cref="FlightStandIn"/>) with a model of Driver.cpp's replay: on a headset pose with the command 4 and a new even replay sequence the rotation becomes
    /// target times the inverse of the raw head orientation (target = the channel's replayRotation [x, y, z, w]) and the translation keeps the raw head in place; command 0 clears the offset. The offset is
    /// published where RotationDriver.ReadOffset reads it, and the window sees the head the apps see (offset applied to the raw head) through its head pose seam.
    /// </summary>
    private sealed class UprightRig : IDisposable
    {
        public readonly FlightStandIn Channel = new();
        public readonly MainWindow Window;
        public readonly PlaySpace Space;
        public CalibrationSnapshot Calibration;
        public int Shown, Replays;
        public Vector3 Translation, RawHead = new(.1f, 1.7f, -.3f);
        public Quaternion Rotation = Quaternion.Identity, RawOrientation = Quaternion.CreateFromYawPitchRoll(.3f, .1f, 0);
        public long Now = 2_000_000;
        private int poseSequence, lastReplay, flightSequence;
        private Vector3? flightOffset;
        private readonly Random jitter = new(5);
        /// <summary>False = the headset pose is not tracked (the app's head seam reports it so).</summary>
        public bool HeadTracked = true;
        /// <summary>True = before every step the real head moves a little (a few mm and about a degree), as the app reads it.</summary>
        public bool Jittery;
        /// <summary>The head turns by this between the app's step and the driver's next pose: the driver works with a newer head than the app saw.</summary>
        public Quaternion HeadTurnsMeanwhile = Quaternion.Identity;

        public UprightRig(TeleportMode mode, Quaternion rotation, Vector3 translation)
        {
            Calibration = NewUprightCalibration();
            Space = new PlaySpace(() => Calibration, shown => { Shown++; Calibration = shown; }, () => { });
            Window = new MainWindow(connectOnShow: false);
            Window.UseNeutralGimmickValuesForTest();
            Window.UseDriverForTest(Channel.Driver);
            Window.UseSpaceForTest(Space);
            Window.HeadPoseForTest = SeenPose;
            Window.SelectMode(mode);
            AppClock.TestNow = Now;
            SetOffset(rotation, translation);
        }

        /// <summary>The head the apps see: the offset applied to the raw head.</summary>
        public Vector3 SeenHead => Vector3.Transform(RawHead, Rotation) + Translation;
        public int ReplaySequence => Channel.View.ReadInt32(172);

        private TrackedPose SeenPose()
        {
            var turn = Quaternion.Normalize(Rotation * RawOrientation);
            return new TrackedPose
            {
                Matrix = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, turn), Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn), SeenHead),
                Valid = (byte)(HeadTracked ? 1 : 0), Connected = 1, TrackingResult = 200,
            };
        }

        /// <summary>The flight offset the driver reports (Flight Mode's motion); it is republished on every pose with a moving counter.</summary>
        public void SetFlightOffset(Vector3 offset)
        {
            flightOffset = offset;
            PublishFlight();
        }

        private void PublishFlight()
        {
            if (flightOffset is not { } offset) return;
            var view = Channel.View;
            view.Write(464, flightSequence + 1);
            Thread.MemoryBarrier();
            view.Write(468, offset.X); view.Write(472, offset.Y); view.Write(476, offset.Z);
            Thread.MemoryBarrier();
            view.Write(464, flightSequence += 2);
        }

        /// <summary>Puts an offset into the driver (command 2: a 3D drag was let go and keeps its offset).</summary>
        public void SetOffset(Quaternion rotation, Vector3 translation, int command = 2)
        {
            (Rotation, Translation) = (rotation, translation);
            Channel.View.Write(4, command);
            Publish();
        }

        /// <summary>One tick of <paramref name="ms"/>: the app's StepDriverLevel, then the driver's next headset pose.</summary>
        public void Step(int ms = 10)
        {
            Now += ms;
            AppClock.TestNow = Now;
            if (Jittery)
            {
                RawHead += new Vector3(jitter.NextSingle() - .5f, jitter.NextSingle() - .5f, jitter.NextSingle() - .5f) * .006f;
                RawOrientation = Quaternion.Normalize(RawOrientation * Quaternion.CreateFromYawPitchRoll((jitter.NextSingle() - .5f) * .03f, (jitter.NextSingle() - .5f) * .03f, (jitter.NextSingle() - .5f) * .03f));
            }
            Window.StepDriverLevelForTest(Now);
            RawOrientation = Quaternion.Normalize(RawOrientation * HeadTurnsMeanwhile);
            Pose();
        }

        /// <summary>
        /// One tick of <paramref name="ms"/> through the shared tick wrapper (the flush at its end): the level step, then <paramref name="path"/>, then the driver's next pose.
        /// Returns how often the flight block was written.
        /// </summary>
        public int Tick(Action path, int ms = 11)
        {
            int before = Channel.FlightSequence;
            Now += ms;
            AppClock.TestNow = Now;
            Window.BobTickForTest(() =>
            {
                Window.StepDriverLevelForTest(Now);
                path();
            });
            Pose();
            return (Channel.FlightSequence - before) / 2;
        }

        private void Pose()
        {
            var view = Channel.View;
            if (view.ReadInt32(4) == 0)
            {
                (Translation, Rotation) = (Vector3.Zero, Quaternion.Identity);
                if (flightOffset is not null) flightOffset = Vector3.Zero; // a reset clears the flight offset too
            }
            int sequence = view.ReadInt32(172);
            if (view.ReadInt32(4) == 4 && (sequence & 1) == 0 && sequence != lastReplay)
            {
                var target = new Quaternion(view.ReadSingle(176), view.ReadSingle(180), view.ReadSingle(184), view.ReadSingle(188));
                var next = Quaternion.Normalize(target * Quaternion.Inverse(RawOrientation));
                Translation += Vector3.Transform(RawHead, Rotation) - Vector3.Transform(RawHead, next);
                Rotation = next;
                lastReplay = sequence;
                Replays++;
            }
            Publish();
            PublishFlight();
        }

        private void Publish()
        {
            var view = Channel.View;
            view.Write(60, poseSequence + 1);
            Thread.MemoryBarrier();
            view.Write(64, Translation.X); view.Write(68, Translation.Y); view.Write(72, Translation.Z);
            view.Write(76, Rotation.X); view.Write(80, Rotation.Y); view.Write(84, Rotation.Z); view.Write(88, Rotation.W);
            Thread.MemoryBarrier();
            view.Write(60, poseSequence += 2);
        }

        public void Dispose()
        {
            AppClock.TestNow = null;
            Window.Dispose();
            Channel.Dispose();
        }
    }

    private static CalibrationSnapshot NewUprightCalibration()
    {
        var turn = Quaternion.CreateFromYawPitchRoll(.4f, 0, 0);
        var origin = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, turn), Vector3.UnitY, Vector3.Transform(Vector3.UnitZ, turn), new Vector3(.3f, 0, -.2f));
        return new CalibrationSnapshot(origin, [new(-1, 0, -1), new(1, 0, -1), new(1, 0, 1), new(-1, 0, 1)]);
    }

    private static void TestUprightLive()
    {
        try
        {
            UprightFullRunChecks();
            UprightRefusalChecks();
            UprightDropChecks();
            UprightResumeActionChecks();
            UprightEasingChecks();
            UprightGimmickLevelChecks();
            UprightShortestTurnChecks();
            UprightHoverStateChecks();
            UprightUntrackedChecks();
            UprightMainModeChecks();
            UprightGimmickChecks();
            UprightHoverChecks();
        }
        finally { AppClock.TestNow = null; }
    }

    private static readonly Quaternion UprightTilted = Quaternion.CreateFromYawPitchRoll(30 * MathF.PI / 180, 20 * MathF.PI / 180, 40 * MathF.PI / 180);
    private static readonly Vector3 UprightLift = new(.3f, 1.2f, -.5f);

    /// <summary>The tilt as the sine of its angle (the arc cosine of a float dot product is too coarse near 0).</summary>
    private static float UprightTiltSine(Quaternion rotation) => Vector3.Cross(Vector3.UnitY, Vector3.Transform(Vector3.UnitY, rotation)).Length();

    // (a) and (b): the whole Upright run and its timing.
    private static void UprightFullRunChecks()
    {
        var up = Vector3.UnitY;
        float startTilt = MainWindow.TiltAngle(up, UprightTilted);
        using var rig = new UprightRig(TeleportMode.SpaceDrag3D, UprightTilted, UprightLift);
        var wanted = UprightExpectedTarget(rig);
        var seenAtStart = rig.SeenHead;
        var calibration = rig.Calibration;
        rig.Window.Act(DashboardAction.WristUpright);
        bool startedOk = rig.Window.DriverLevelling && !rig.Window.LevelFoldForTest && rig.Window.PanelStateNow.Status == "Turning upright.";
        bool levelling = true, tiltNeverGrows = true, headStays = true, notReset = true, noFold = true;
        float lastTilt = UprightTiltSine(rig.Rotation), halfTilt = -1, worstHead = 0;
        bool notDoneAt290 = false;
        for (int step = 1; step <= 30; step++)
        {
            rig.Step();
            float tilt = UprightTiltSine(rig.Rotation);
            tiltNeverGrows &= tilt <= lastTilt + 1e-4f;
            lastTilt = tilt;
            worstHead = MathF.Max(worstHead, Vector3.Distance(rig.SeenHead, seenAtStart));
            headStays &= worstHead < .001f;
            notReset &= rig.Channel.Driver.Command != 0;
            noFold &= ReferenceEquals(rig.Calibration, calibration) && rig.Shown == 0;
            if (step < 30) levelling &= rig.Window.DriverLevelling;
            if (step == 15) halfTilt = MainWindow.TiltAngle(up, rig.Rotation);
            if (step == 29) notDoneAt290 = rig.Window.DriverLevelling && UprightTiltSine(rig.Rotation) > 1e-3f;
        }
        Check(startedOk && rig.Replays > 0, "A click on Upright with a tilted offset starts the turn (status, level running, no fold)");
        Check(levelling && tiltNeverGrows, "While the Upright turn runs the level is running and the tilt never grows");
        Check(headStays && notReset && noFold, $"The head the apps see stays within 1 mm (worst {worstHead * 1000:0.000} mm), the driver is never reset and the play space is not folded or committed");
        bool atTarget = UprightTiltSine(rig.Rotation) < MathF.Sin(.01f * MathF.PI / 180) && MathF.Abs(Quaternion.Dot(rig.Rotation, wanted)) > .99999f;
        int sequenceAtEnd = rig.ReplaySequence, commandAtEnd = rig.Channel.Driver.Command;
        rig.Step(); // the offset reads back upright: the turn is over, nothing more is written
        Check(atTarget && !rig.Window.DriverLevelling && rig.ReplaySequence == sequenceAtEnd,
            "After 300 ms the driver's rotation is the upright target (tilt under 0.01 degrees, the twist alone), and the level is done on the next tick, when that reads back (no further write)");
        Check(rig.Window.UprightResumePendingForTest && !rig.Window.FallingNow, "The turn's end asks for the resume");
        rig.Step();
        bool once = !rig.Window.UprightResumePendingForTest && rig.ReplaySequence == sequenceAtEnd && rig.Channel.Driver.Command == commandAtEnd;
        rig.Step();
        Check(once && !rig.Window.UprightResumePendingForTest && rig.ReplaySequence == sequenceAtEnd && rig.Channel.Driver.Command == commandAtEnd && commandAtEnd == 4,
            "The resume flag is cleared by the next tick, and neither that tick nor a second idle tick writes a replay or changes the driver command");
        // A head that nods during the turn and 100 ms past its end (each driver pose sees a newer head than the app did): no tilt is left, and the turn ends soon after the head is calm; a head that never stops ends it at the limit.
        foreach (float rate in new[] { 60f, -120f })
        {
            using var nod = new UprightRig(TeleportMode.SpaceDrag3D, UprightTilted, UprightLift);
            nod.Window.Act(DashboardAction.WristUpright);
            nod.HeadTurnsMeanwhile = Quaternion.CreateFromAxisAngle(Vector3.UnitX, rate * .01f * MathF.PI / 180);
            for (int step = 0; step < 40; step++) nod.Step();
            bool waits = nod.Window.DriverLevelling;
            nod.HeadTurnsMeanwhile = Quaternion.Identity;
            for (int step = 0; step < 3; step++) nod.Step();
            float left = MainWindow.TiltAngle(up, nod.Rotation) * 180 / MathF.PI;
            Check(waits && !nod.Window.DriverLevelling && left < .05f, $"Upright with a head that nods at {rate} degrees/s past the turn's end: the turn waits for it (waits {waits}) and leaves no tilt ({left:0.00} degrees)");
        }
        using (var nod = new UprightRig(TeleportMode.SpaceDrag3D, UprightTilted, UprightLift))
        {
            nod.Window.Act(DashboardAction.WristUpright);
            nod.HeadTurnsMeanwhile = Quaternion.CreateFromAxisAngle(Vector3.UnitX, .012f);
            int ended = 0;
            for (int step = 1; step <= 120 && ended == 0; step++)
            {
                nod.Step();
                if (!nod.Window.DriverLevelling) ended = step * 10;
            }
            Check(ended == MainWindow.UprightTurnMs + MainWindow.UprightRestMs && nod.Window.UprightResumePendingForTest, $"Upright with a head that never stops nodding ends at its limit ({ended} ms) and asks for the resume");
        }
        float ratio = halfTilt / startTilt;
        Check(ratio is > .3f and < .7f && notDoneAt290, $"At 150 ms the tilt is about half of the start tilt (ratio {ratio:0.00}) and at 290 ms the turn is not done: 300 ms, smoothstep");

        // The same rotation as the pure easing says at 150 ms.
        using var timing = new UprightRig(TeleportMode.SpaceDrag3D, UprightTilted, UprightLift);
        timing.Window.Act(DashboardAction.WristUpright);
        wanted = UprightExpectedTarget(timing);
        for (int step = 0; step < 15; step++) timing.Step();
        var expected = MainWindow.EasedTurn(UprightTilted, wanted, 150, MainWindow.UprightTurnMs);
        Check(MathF.Abs(Quaternion.Dot(timing.Rotation, expected)) > .9999f, "At 150 ms the driver's rotation is the eased turn of the pure rule (smoothstep at one half)");
    }

    // (c): refusals on the live path, each with its text and no side effect.
    private static void UprightRefusalChecks()
    {
        var yawOnly = Quaternion.CreateFromYawPitchRoll(.5f, 0, 0);
        using (var rig = new UprightRig(TeleportMode.SpaceDrag3D, yawOnly, new Vector3(0, 1, 0)))
        {
            rig.Window.BobStepForTest(rig.Now);
            int sequence = rig.ReplaySequence, command = rig.Channel.Driver.Command;
            rig.Window.Act(DashboardAction.WristUpright);
            Check(rig.Window.PanelStateNow.Status == "Already upright." && !rig.Window.DriverLevelling && rig.Window.HoveringNow && rig.ReplaySequence == sequence && rig.Channel.Driver.Command == command,
                "Upright with no tilt says \"Already upright.\" and changes nothing (the hover stays: no action was cancelled)");
        }
        using (var rig = new UprightRig(TeleportMode.SpaceDrag3D, UprightTilted, UprightLift))
        {
            rig.Channel.Driver.Hold(5, 1, 4, 0, 100);
            int sequence = rig.ReplaySequence, command = rig.Channel.Driver.Command;
            rig.Window.Act(DashboardAction.WristUpright);
            Check(rig.Window.PanelStateNow.Status == "Release Action to turn upright." && !rig.Window.DriverLevelling && rig.Channel.Driver.Holding && rig.Channel.Driver.Command == command && rig.ReplaySequence == sequence,
                "Upright while the driver holds a drag says \"Release Action to turn upright.\" and the hold stays");
        }
        using (var rig = new UprightRig(TeleportMode.Circle, UprightTilted, UprightLift))
        {
            rig.Window.StartPatternForTest(new FloorPattern(rig.Calibration, Vector3.Zero, Vector3.UnitX, new CircleSettings(5, 4, false, TimeSpan.FromSeconds(1))));
            int sequence = rig.ReplaySequence, command = rig.Channel.Driver.Command;
            rig.Window.Act(DashboardAction.WristUpright);
            Check(rig.Window.PanelStateNow.Status == "Stop the pattern to turn upright." && !rig.Window.DriverLevelling && rig.Window.PatternRunningNow && rig.ReplaySequence == sequence && rig.Channel.Driver.Command == command,
                "Upright while a pattern runs says \"Stop the pattern to turn upright.\" and the pattern keeps running");
        }
        using (var window = new MainWindow(connectOnShow: false))
        {
            var space = new PlaySpace(() => NewUprightCalibration(), _ => { }, () => { });
            window.UseSpaceForTest(space);
            window.HeadPoseForTest = () => default;
            window.SelectMode(TeleportMode.SpaceDrag3D);
            window.Act(DashboardAction.WristUpright);
            Check(window.PanelStateNow.Status == "Upright needs the SteamVR driver." && !window.DriverLevelling, "With a play space and a head but no driver, Upright says it needs the SteamVR driver and starts nothing");
        }
        using (var bare = new MainWindow(connectOnShow: false))
        {
            bare.SelectMode(TeleportMode.SpaceDrag3D);
            bare.Act(DashboardAction.WristUpright);
            Check(!bare.DriverLevelling && !bare.IsGimmickOn, "With no play space and no head the Upright button starts nothing and the level is not stuck");
        }
    }

    // (d): an action started during the turn wins.
    private static void UprightDropChecks()
    {
        foreach (var (name, start) in new (string, Action<UprightRig>)[]
        {
            ("a hold", rig => rig.Channel.Driver.Hold(5, 1, 4, 0, 100)),
            ("a drag", rig => rig.Window.StartDragForTest(rig.Calibration)),
            ("a flight", rig => rig.Window.StartFlyForTest(rig.Now)),
        })
        {
            using var rig = new UprightRig(TeleportMode.SpaceDrag3D, UprightTilted, UprightLift);
            rig.Window.Act(DashboardAction.WristUpright);
            for (int step = 0; step < 3; step++) rig.Step();
            bool running = rig.Window.DriverLevelling;
            int sequence = rig.ReplaySequence;
            start(rig);
            rig.Step();
            rig.Step();
            Check(running && !rig.Window.DriverLevelling && rig.ReplaySequence == sequence,
                $"{name} started during the Upright turn drops it: the level stops, no further replay write");
        }
    }

    // (d2): an action started after the turn's end (resume pending) is in charge: the fall does not start; without it the fall starts.
    private static void UprightResumeActionChecks()
    {
        foreach (var (name, start) in new (string, Action<UprightRig>?)[]
        {
            ("no action", null),
            ("a flight", rig => rig.Window.StartFlyForTest(rig.Now)),
            ("a hold", rig => rig.Channel.Driver.Hold(5, 1, 4, 0, 100)),
        }) // no drag case: in Space Drag TryResumeFall refuses while a drag runs by itself, so it could not show the guard
        {
            using var rig = new UprightRig(TeleportMode.SpaceDrag, UprightTilted, UprightLift);
            rig.Window.Act(DashboardAction.GravityUp);
            rig.Space.Drag(rig.Space.CurrentCalibration(), Vector3.UnitY * 1.2f);
            rig.Window.Act(DashboardAction.WristUpright);
            for (int step = 0; step < 40 && rig.Window.DriverLevelling; step++) rig.Step();
            bool pending = rig.Window.UprightResumePendingForTest && !rig.Window.FallingNow;
            start?.Invoke(rig);
            rig.Step();
            bool fell = rig.Window.FallingNow;
            Check(pending && !rig.Window.UprightResumePendingForTest && fell == (start is null),
                start is null ? "At the end of an Upright turn above the floor with gravity, without a new action, the resume starts the fall"
                              : $"{name} started after the Upright turn's end: no fall starts and the resume flag is cleared");
        }
    }

    // (e) and (f): gimmicks.
    private static void UprightGimmickChecks()
    {
        string?[] slots = [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:Walls", "toggle:Upright"];
        using (var rig = new UprightRig(TeleportMode.Flight, Quaternion.Identity, Vector3.Zero))
        {
            rig.Window.SetWristGrid(5, 2, slots);
            int uprightSlot = Array.FindIndex(rig.Window.WristSlotsNow, key => key == "toggle:Upright");
            rig.Window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
            rig.SetOffset(UprightTilted, UprightLift); // tilted only after the gimmick started (a level offset needed no level)
            bool on = rig.Window.IsGimmickOn && !rig.Window.DriverLevelling;
            int sequence = rig.ReplaySequence, replays = rig.Replays, command = rig.Channel.Driver.Command;
            string status = rig.Window.PanelStateNow.Status;
            rig.Window.ClickWristSlotForTest(uprightSlot);
            rig.Window.Act(DashboardAction.WristUpright);
            rig.Step();
            Check(on && !rig.Window.DriverLevelling && rig.ReplaySequence == sequence && rig.Replays == replays && rig.Window.PanelStateNow.Status == status && rig.Channel.Driver.Command == command,
                "With a gimmick on and a tilted offset, a click on the wrist Upright slot and Act(WristUpright) start nothing and write nothing");
        }
        // (f) A gimmick that starts during an Upright turn takes the level over and ends it as before: fold and driver reset.
        using (var rig = new UprightRig(TeleportMode.SpaceDrag3D, UprightTilted, UprightLift))
        {
            var seenAtStart = rig.SeenHead;
            rig.Window.Act(DashboardAction.WristUpright);
            for (int step = 0; step < 5; step++) rig.Step();
            rig.Window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
            bool tookOver = rig.Window.IsGimmickOn && rig.Window.DriverLevelling && rig.Window.LevelFoldForTest;
            UprightRunToEnd(rig, seenAtStart, out bool headStays, out bool foldedAtEnd, out bool wasCleared);
            Check(tookOver && headStays && foldedAtEnd && wasCleared && !rig.Window.DriverLevelling && rig.Channel.Driver.Command == 0,
                "A gimmick started during an Upright turn takes the level over (fold), folds into the play space at the end and resets the driver");
        }
        using (var rig = new UprightRig(TeleportMode.SpaceDrag3D, UprightTilted, UprightLift))
        {
            var seenAtStart = rig.SeenHead;
            rig.Window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
            bool started = rig.Window.IsGimmickOn && rig.Window.DriverLevelling && rig.Window.LevelFoldForTest;
            UprightRunToEnd(rig, seenAtStart, out bool headStays, out bool foldedAtEnd, out bool wasCleared);
            Check(started && headStays && foldedAtEnd && wasCleared && !rig.Window.DriverLevelling && rig.Channel.Driver.Command == 0 && rig.Window.IsGimmickOn,
                "A gimmick turned on with a tilted offset levels it (eased turn, no fold before the end), folds it into the play space and clears the driver");
        }
    }

    /// <summary>Steps a gimmick level to its end (at most 3 s): the head the apps see stays while the driver turns, the fold comes only at the end, and the driver ends cleared.</summary>
    private static void UprightRunToEnd(UprightRig rig, Vector3 seenAtStart, out bool headStays, out bool foldedAtEnd, out bool wasCleared)
    {
        headStays = true;
        float lastTilt = UprightTiltSine(rig.Rotation);
        bool shrinking = true;
        for (int step = 0; step < 300 && rig.Window.DriverLevelling; step++)
        {
            bool turning = rig.Channel.Driver.Command == 4;
            rig.Step();
            if (turning && rig.Shown == 0) headStays &= Vector3.Distance(rig.SeenHead, seenAtStart) < .001f;
            float tilt = UprightTiltSine(rig.Rotation);
            shrinking &= rig.Shown > 0 || tilt <= lastTilt + 1e-4f;
            lastTilt = tilt;
        }
        bool foldEarly = !shrinking;
        foldedAtEnd = rig.Shown >= 1 && !foldEarly;
        wasCleared = rig.Rotation == Quaternion.Identity && rig.Translation == Vector3.Zero;
    }

    // (g): the hover from before the turn is kept (no fall), without it the fall starts.
    private static void UprightHoverChecks()
    {
        foreach (var mode in new[] { TeleportMode.SpaceDrag, TeleportMode.SpaceDrag3D })
        {
            foreach (bool hovering in new[] { true, false })
            {
                using var rig = new UprightRig(mode, UprightTilted, UprightLift);
                rig.Window.Act(DashboardAction.GravityUp);
                if (mode == TeleportMode.SpaceDrag) rig.Space.Drag(rig.Space.CurrentCalibration(), Vector3.UnitY * 1.2f);
                if (hovering) rig.Window.BobStepForTest(rig.Now);
                rig.Window.Act(DashboardAction.WristUpright);
                bool turned = rig.Window.DriverLevelling;
                for (int step = 0; step < 33 && (rig.Window.DriverLevelling || rig.Window.UprightResumePendingForTest); step++) rig.Step();
                rig.Step();
                bool fell = mode == TeleportMode.SpaceDrag ? rig.Window.FallingNow : rig.Channel.Driver.Command < 0;
                Check(turned && !rig.Window.DriverLevelling && fell == !hovering,
                    $"{mode}, gravity above 0, above the floor, {(hovering ? "hovering: the Upright turn keeps the hover, no fall starts" : "not hovering: the fall starts after the Upright turn")}");
            }
        }
    }
}
