// Self-tests: Rubber Band turns you upright first (part of topic TestRubberBand, called by RubberBandLiveChecks): switching it on with a tilted offset turns the driver's offset upright about the head over a second (nothing folded), the band arms when that is over; tilts of 20, 90 and 175 degrees, and the running-thing, dashboard, tracking and cancel cases.
using System.Numerics;

internal static partial class Program
{
    private sealed record BandUprightFacts(bool Started, int Ticks, bool EarlyBlock, double MaxStepDegrees, double TurnDegrees, float HeadMoved);

    /// <summary>Switches the band on and ticks until the level is over (at most <paramref name="limit"/> ticks): what the turn did (block written early, biggest step of the offset between two driver poses, the turn's size, how far the seen head moved).</summary>
    private static BandUprightFacts BandUprightRun(SmoothResetRig rig, int limit = 400)
    {
        var head = rig.SeenHead;
        var from = rig.Rotation;
        rig.Poses.Clear();
        BandOn(rig);
        bool started = rig.Window.DriverLevellingNow && BandBlock(rig).Epoch == 0;
        int ticks = 0;
        bool early = false;
        float moved = 0;
        while (ticks < limit && rig.Window.DriverLevellingNow)
        {
            rig.Tick();
            ticks++;
            early |= rig.Window.DriverLevellingNow && BandBlock(rig).Epoch != 0;
            moved = MathF.Max(moved, Vector3.Distance(rig.SeenHead, head));
        }
        double maxStep = 0;
        for (int pose = 1; pose < rig.Poses.Count; pose++)
        {
            maxStep = Math.Max(maxStep, RotationDegrees(Quaternion.Normalize(rig.Poses[pose].Rotation * Quaternion.Inverse(rig.Poses[pose - 1].Rotation))));
            moved = MathF.Max(moved, Vector3.Distance(rig.Poses[pose].Head, head));
        }
        return new BandUprightFacts(started, ticks, early, maxStep, RotationDegrees(Quaternion.Normalize(rig.Rotation * Quaternion.Inverse(from))), moved);
    }

    private static float BandTiltDegrees(Quaternion rotation) => MainWindow.TiltAngle(Vector3.UnitY, rotation) * 180 / MathF.PI;

    /// <summary>The horizontal part of where the head looks (zero when it looks straight up or down).</summary>
    private static Vector3 BandFlatForward(SmoothResetRig rig)
    {
        var forward = Vector3.Transform(-Vector3.UnitZ, Quaternion.Normalize(rig.Rotation * rig.RawOrientation));
        forward.Y = 0;
        return forward.Length() < .3f ? Vector3.Zero : Vector3.Normalize(forward);
    }

    private static void BandUprightChecks()
    {
        BandUprightTiltChecks();
        BandUprightRunningChecks();
        BandUprightInterruptChecks();
        BandUprightMovingHeadChecks();
    }

    // The driver takes each step on its next headset pose and keeps the head looking the way the app saw it: a head that nods meanwhile leaves a tilt, and an app that stalls over the end takes the rest in one step. The band only anchors once the offset reads back upright.
    private static void BandUprightMovingHeadChecks()
    {
        foreach (float rate in new[] { 60f, -120f })
        {
            using var rig = BandUprightRig();
            BandOn(rig);
            int ticks = 0;
            float worstAtArm = -1;
            while (ticks < 200)
            {
                if (ticks < 110) rig.RawOrientation = Quaternion.Normalize(rig.RawOrientation * Quaternion.CreateFromAxisAngle(Vector3.UnitX, rate * .011f * MathF.PI / 180 * (ticks / 20 % 2 == 0 ? 1 : -1))); // nods up and down, every driver pose sees a newer head than the app did
                rig.Tick();
                ticks++;
                if (worstAtArm < 0 && BandBlock(rig).Epoch != 0) worstAtArm = BandTiltDegrees(rig.Rotation);
            }
            Check(worstAtArm is >= 0 and < .12f && BandTiltDegrees(rig.Rotation) < .12f && BandTiltDegrees(rig.BandAnchorNow.Rotation) < .12f && BandAtAnchor(rig) && rig.BandState == 3,
                $"Rubber Band's turn with a head that nods at {rate} degrees/s until after its end: the band waits until the offset is upright ({worstAtArm:0.00} degrees when it arms, {BandTiltDegrees(rig.BandAnchorNow.Rotation):0.00} in the anchor)");
        }
        // The head never stops nodding: the turn ends at its time limit anyway and the band works.
        using (var rig = BandUprightRig())
        {
            BandOn(rig);
            int ended = -1;
            for (int tick = 0; tick < 200; tick++)
            {
                rig.RawOrientation = Quaternion.Normalize(rig.RawOrientation * Quaternion.CreateFromAxisAngle(Vector3.UnitX, 120 * .011f * MathF.PI / 180 * (tick / 20 % 2 == 0 ? 1 : -1)));
                rig.Tick();
                if (ended < 0 && !rig.Window.DriverLevellingNow) ended = tick;
            }
            Check(ended * 11 is > 1400 and < 1600 && rig.BandIsOn && BandTiltDegrees(rig.BandAnchorNow.Rotation) < 2, $"Rubber Band's turn with a head that never stops nodding ends at its limit ({ended * 11} ms), the band is on ({BandTiltDegrees(rig.BandAnchorNow.Rotation):0.00} degrees in the anchor)");
        }
        // The app stalls from the middle of the turn past its end: the rest goes out as the last step, and the band block only after the driver has taken it.
        using (var rig = BandUprightRig())
        {
            BandOn(rig);
            BandTicks(rig, 50);
            rig.Tick(ms: 600);
            float left = BandTiltDegrees(rig.Rotation);
            bool waits = rig.Window.DriverLevellingNow && BandBlock(rig).Epoch == 0;
            BandTicks(rig, 20);
            Check(left > 5 && waits && !rig.Window.DriverLevellingNow && BandTiltDegrees(rig.BandAnchorNow.Rotation) < .05f && BandAtAnchor(rig) && rig.BandState == 3,
                $"Rubber Band's turn with an app stall over its end ({left:0.0} degrees left): the band block waits until the driver has taken the last step (waits {waits}), the anchor is upright");
        }
    }

    // 20, 90 and 175 degrees (pitch, roll and mixed, with a yaw and a moved offset): the turn about the head, eased, the band written only at the end, the anchor upright and at rest, no drift, a drag comes back to it.
    private static void BandUprightTiltChecks()
    {
        var where = new Vector3(1.2f, .5f, -.7f);
        foreach (float degrees in new[] { 20f, 90f, 175f })
        {
            foreach (var (kind, axis, yaw) in new[] { ("pitch", Vector3.UnitX, .6f), ("roll", Vector3.UnitZ, -1.1f), ("mixed", Vector3.Normalize(new Vector3(1, 0, 1)), 2f) })
            {
                var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw) * Quaternion.CreateFromAxisAngle(axis, degrees * MathF.PI / 180);
                using var rig = BandRig(tilt, where);
                float tiltBefore = BandTiltDegrees(rig.Rotation);
                var wanted = MainWindow.UprightTarget(Vector3.UnitY, rig.Rotation, Quaternion.Normalize(rig.Rotation * rig.RawOrientation));
                var facingBefore = BandFlatForward(rig);
                var run = BandUprightRun(rig);
                string name = $"Rubber Band switched on {degrees:0} degrees {kind}-tilted (yaw {yaw}, offset moved)";
                double bound = 2 * 1.5 * run.TurnDegrees * .011 + .05; // smoothstep: at most 1.5 times the average speed, a driver pose may see two writes
                Check(run.Started && tiltBefore > degrees - .5f && run.Ticks is > 85 and < 110 && !run.EarlyBlock && run.MaxStepDegrees <= bound && run.HeadMoved < .002f,
                    $"{name}: the turn starts, takes about a second ({run.Ticks} ticks), the band block waits for the end, the offset is eased (biggest step {run.MaxStepDegrees:0.00} of {run.TurnDegrees:0} degrees, bound {bound:0.00}) and the head stays ({run.HeadMoved * 1000:0.00} mm)");
                BandTicks(rig, 12);
                var anchor = rig.BandAnchorNow;
                var facingAfter = BandFlatForward(rig);
                double facing = facingBefore == Vector3.Zero || facingAfter == Vector3.Zero ? 0 : Math.Acos(Math.Clamp(Vector3.Dot(facingBefore, facingAfter), -1f, 1f)) * 180 / Math.PI;
                Check(BandTiltDegrees(rig.Rotation) < .05f && SnapSame(rig.Rotation, wanted, 2e-3f) && BandTiltDegrees(anchor.Rotation) < .05f && BandAtAnchor(rig, .0005f, .02) && rig.BandIsOn && rig.BandState == 3 && BandBlock(rig).Epoch != 0 && (degrees > 30 || facing < 12),
                    $"{name}: ends upright ({BandTiltDegrees(rig.Rotation):0.000} degrees left) on the Upright rule's heading (facing {facing:0.0} degrees off before), the anchor is that upright offset and the band rests there (state {rig.BandState})");
                var rest = (rig.Translation, rig.Rotation);
                BandSeconds(rig, 2);
                Check(Vector3.Distance(rig.Translation, rest.Translation) < 1e-4f && RotationDegrees(Quaternion.Normalize(rig.Rotation * Quaternion.Inverse(rest.Rotation))) < .01 && !rig.Window.FallingNow,
                    $"{name}: no drift in the 2 seconds after ({Vector3.Distance(rig.Translation, rest.Translation) * 1000:0.000} mm)");
                if (degrees != 90f && kind != "mixed") continue; // the drag round trip: the 90 degree runs of every kind and the other tilts once
                BandDrag(rig, new Vector3(.6f, .1f, -.2f), 1);
                rig.Tick();
                BandSeconds(rig, 14);
                Check(BandAtAnchor(rig, .002f, .1) && rig.BandAnchorNow == anchor && BandTiltDegrees(rig.Rotation) < .05f, $"{name}: a drag comes back to the upright anchor ({(rig.Translation - anchor.Translation).Length() * 1000:0.00} mm off)");
            }
        }
    }

    private static SmoothResetRig BandUprightRig(Quaternion? tilt = null, TeleportMode mode = TeleportMode.SpaceDrag, Func<AppSettings, AppSettings>? settings = null) =>
        BandRig(tilt ?? Quaternion.CreateFromYawPitchRoll(.5f, .9f, -.4f), new Vector3(.8f, .6f, -.3f), mode: mode, settings: settings);

    // Switched on while a Snap Roll, an Upright turn, a 3D glide or a gravity fall runs: the running thing stops, the turn starts from where the offset is, no fall starts after it.
    private static void BandUprightRunningChecks()
    {
        using (var rig = BandUprightRig(Quaternion.Identity, settings: s => s with { SnapRollInstant = false, SnapRollMs = 1000, SnapRollPivot = DragPivot.Headset }))
        {
            var head = rig.SeenHead;
            rig.Window.Act(DashboardAction.WristRollForward90);
            BandTicks(rig, 20);
            bool rolling = rig.Window.SnapRollerForTest.Busy;
            float tiltAtSwitch = BandTiltDegrees(rig.Rotation);
            var run = BandUprightRun(rig);
            BandTicks(rig, 12);
            Check(rolling && tiltAtSwitch > 5 && run.Started && !rig.Window.SnapRollerForTest.Busy && run.Ticks > 80 && BandTiltDegrees(rig.Rotation) < .01f && !run.EarlyBlock && Vector3.Distance(rig.SeenHead, head) < .002f && BandAtAnchor(rig) && rig.BandState == 3,
                $"Rubber Band switched on during a Snap Roll: the roll stops ({tiltAtSwitch:0} degrees of tilt so far), the turn waits for fresh publishes, runs upright ({run.Ticks} ticks), the head stays ({Vector3.Distance(rig.SeenHead, head) * 1000:0.00} mm) and the band rests there");
        }

        using (var rig = BandUprightRig())
        {
            rig.Window.Act(DashboardAction.WristUpright);
            BandTicks(rig, 10);
            bool wrist = rig.Window.DriverLevellingNow;
            float tiltAtSwitch = BandTiltDegrees(rig.Rotation);
            var run = BandUprightRun(rig);
            BandTicks(rig, 12);
            Check(wrist && run.Started && run.Ticks is > 85 and < 110 && BandTiltDegrees(rig.Rotation) < .01f && !run.EarlyBlock && run.HeadMoved < .002f && BandAtAnchor(rig) && rig.BandState == 3,
                $"Rubber Band switched on during a running Upright turn: it goes on from {tiltAtSwitch:0.0} degrees as the band's own second-long turn ({run.Ticks} ticks) and anchors upright");
        }

        // A 3D glide (throw with spin): the switch-on stops it, the turn starts where the offset is, the glide does not come back.
        using (var rig = BandUprightRig(Quaternion.CreateFromYawPitchRoll(.5f, .35f, 0), TeleportMode.SpaceDrag3D))
        {
            rig.StartGlide(new Vector3(4, 0, 0), new Vector3(0, 1.2f, 0), rig.RawHead + new Vector3(.4f, 0, 0), 20, 20);
            BandTicks(rig, 12);
            bool gliding = rig.Channel!.Driver.Command < 0;
            var run = BandUprightRun(rig);
            BandTicks(rig, 12);
            var rest = rig.Translation;
            BandSeconds(rig, 2);
            Check(gliding && run.Started && BandTiltDegrees(rig.Rotation) < .01f && !run.EarlyBlock && run.HeadMoved < .002f && Vector3.Distance(rig.Translation, rest) < 1e-4f && BandAtAnchor(rig) && rig.BandState == 3,
                $"Rubber Band switched on during a 3D glide: the glide stops, the head stays through the turn ({run.HeadMoved * 1000:0.00} mm), upright, no drift after ({Vector3.Distance(rig.Translation, rest) * 1000:0.000} mm)");
        }

        // A gravity fall of Space Drag (the app's own) and of the driver (3D Space Drag): no fall starts after the turn.
        foreach (var mode in new[] { TeleportMode.SpaceDrag, TeleportMode.SpaceDrag3D })
        {
            using var rig = BandUprightRig(Quaternion.CreateFromYawPitchRoll(.5f, .5f, 0), mode);
            rig.Window.Act(DashboardAction.GravityUp);
            if (mode == TeleportMode.SpaceDrag) rig.Space.Drag(rig.Space.CurrentCalibration(), Vector3.UnitY * 1.2f);
            bool fallStarted = rig.Window.ResumeFallForTest(1.2f);
            BandTicks(rig, 6);
            bool falling = mode == TeleportMode.SpaceDrag ? rig.Window.FallingNow : rig.Channel!.Driver.Command < 0;
            var run = BandUprightRun(rig);
            BandTicks(rig, 12);
            var rest = (rig.Translation, rig.Space.Offset);
            BandSeconds(rig, 2);
            bool still = Vector3.Distance(rig.Translation, rest.Translation) < 1e-4f && Vector3.Distance(rig.Space.Offset, rest.Offset) < 1e-4f;
            Check(fallStarted && falling && run.Started && BandTiltDegrees(rig.Rotation) < .01f && !rig.Window.FallingNow && rig.Channel!.Driver.Command >= 0 && still && BandAtAnchor(rig) && rig.BandState == 3,
                $"Rubber Band switched on during a {mode} gravity fall: the fall stops, the turn runs, no fall starts after it and nothing moves ({Vector3.Distance(rig.Translation, rest.Translation) * 1000:0.000} mm), the band rests (state {rig.BandState})");
        }

        // The floor with the head low after the turn: no jump (the floor limit is captured after the turn).
        using (var rig = BandRig(Quaternion.CreateFromYawPitchRoll(.3f, 1.2f, 0), new Vector3(0, -1.6f, 0), settings: s => s with { RubberBandFloor = true, RubberBandGravity = 100 }))
        {
            float lowest = float.MaxValue, highest = float.MinValue;
            var run = BandUprightRun(rig);
            BandSeconds(rig, 3, r => { lowest = MathF.Min(lowest, r.SeenHead.Y); highest = MathF.Max(highest, r.SeenHead.Y); });
            Check(run.Started && BandTiltDegrees(rig.Rotation) < .01f && highest - lowest < .02f && run.HeadMoved < .002f && rig.BandState == 3,
                $"Rubber Band with the floor on and the head low: the turn keeps the head ({run.HeadMoved * 1000:0.00} mm), the band arms after it with no jump ({(highest - lowest) * 1000:0.0} mm in 3 s)");
        }

        // No tilt: nothing levels, the band arms at once (the check of the start is in BandArmChecks); a roll that hardly began leaves no tilt but is still waited for.
        using (var rig = BandRig(Quaternion.CreateFromYawPitchRoll(1f, 0, 0), new Vector3(.4f, .3f, 0)))
        {
            BandOn(rig);
            Check(!rig.Window.DriverLevellingNow && rig.Window.RubberBandNow, "Rubber Band switched on with no tilt: no turn starts and the band runs at once");
        }
    }

    // The dashboard, a lost head, a silent driver, and the user taking the band away or choosing something else in the middle.
    private static void BandUprightInterruptChecks()
    {
        // The dashboard opens at tick 20 of the turn and stays open for 40 ticks.
        using (var rig = BandUprightRig())
        {
            var head = rig.SeenHead;
            BandOn(rig);
            BandTicks(rig, 20);
            float last = BandTiltDegrees(rig.Rotation);
            bool shrinks = true, stayed = true, noBlock = true;
            for (int tick = 0; tick < 40; tick++)
            {
                rig.Tick(dashboard: true);
                float tilt = BandTiltDegrees(rig.Rotation);
                shrinks &= tilt <= last + .01f;
                stayed &= rig.Window.DriverLevellingNow || tick >= 39;
                noBlock &= BandBlock(rig).Epoch == 0 || !rig.Window.DriverLevellingNow;
                last = tilt;
            }
            float midTilt = last;
            BandTicks(rig, 80);
            Check(shrinks && stayed && noBlock && midTilt < BandTiltDegrees(Quaternion.CreateFromYawPitchRoll(.5f, .9f, -.4f)) - 5 && BandTiltDegrees(rig.Rotation) < .01f && Vector3.Distance(rig.SeenHead, head) < .002f && BandAtAnchor(rig) && rig.BandState == 3,
                $"Rubber Band's turn goes on while the dashboard is open ({midTilt:0.0} degrees left after 60 ticks, never dropped, no block written), ends upright, the band rests (state {rig.BandState})");
        }

        // The head is lost in the middle: the turn waits; with it back the turn goes on and ends upright.
        using (var rig = BandUprightRig())
        {
            BandOn(rig);
            BandTicks(rig, 30);
            rig.HeadTracked = false;
            float held = BandTiltDegrees(rig.Rotation);
            BandTicks(rig, 40);
            bool waits = rig.Window.DriverLevellingNow && Math.Abs(BandTiltDegrees(rig.Rotation) - held) < .01f && BandBlock(rig).Epoch == 0;
            rig.HeadTracked = true;
            BandTicks(rig, 140);
            Check(waits && !rig.Window.DriverLevellingNow && BandTiltDegrees(rig.Rotation) < .01f && BandAtAnchor(rig) && rig.BandState == 3,
                "Rubber Band's turn waits while the head is lost (nothing written) and goes on and ends upright when it is back");
        }

        // The head stays lost: the Upright give-up applies and the band arms where the offset is.
        using (var rig = BandUprightRig())
        {
            BandOn(rig);
            BandTicks(rig, 30);
            rig.HeadTracked = false;
            BandSeconds(rig, 2.4);
            float left = BandTiltDegrees(rig.Rotation);
            bool dropped = !rig.Window.DriverLevellingNow && rig.Window.RubberBandNow;
            bool armed = BandBlock(rig).Epoch != 0 && BandAtAnchor(rig);
            string text = rig.Window.ReadyTextsForTest().Status;
            rig.HeadTracked = true;
            BandSeconds(rig, 4);
            Check(dropped && left > 5 && armed && text == "Upright stopped. Headset tracking was lost." && BandTiltDegrees(rig.Rotation) > left - .5f && BandAtAnchor(rig) && rig.BandState == 3,
                $"Rubber Band's turn gives up when the head stays lost: the band arms where the offset is ({left:0.0} degrees of tilt left, kept as the anchor: {BandTiltDegrees(rig.Rotation):0.0} later, state {rig.BandState})");
        }

        // The driver does not answer (no poses): the turn gives up like the wrist's Upright and the band arms.
        using (var rig = BandUprightRig())
        {
            BandOn(rig);
            BandTicks(rig, 30);
            rig.PosesRun = false;
            BandSeconds(rig, 2.4);
            Check(!rig.Window.DriverLevellingNow && rig.Window.RubberBandNow && BandBlock(rig).Epoch != 0, "Rubber Band's turn gives up when the driver does not answer: the band arms where the offset is");
        }

        // Action held during the turn does nothing and works after it.
        using (var rig = BandUprightRig())
        {
            BandOn(rig);
            BandTicks(rig, 10);
            long command = rig.Channel!.View.ReadInt32(4);
            var head = rig.SeenHead;
            for (int tick = 0; tick < 40; tick++) rig.Tick(PadHeld());
            bool nothing = rig.Window.DriverLevellingNow && !rig.Channel.Driver.Holding && rig.Channel.View.ReadInt32(4) == command;
            BandTicks(rig, 120, PadHeld());
            bool afterHeld = !rig.Window.DriverLevellingNow && rig.BandState == 1;
            rig.Tick();
            BandSeconds(rig, 14);
            Check(nothing && afterHeld && BandAtAnchor(rig) && BandTiltDegrees(rig.Rotation) < .01f, "Rubber Band: Action held during the turn does nothing, after it the press holds and the band brings you back to the upright anchor");
        }

        // Off again in the middle: the turn ends where it is, no stuck state, nothing jumps.
        using (var rig = BandUprightRig())
        {
            BandOn(rig);
            BandTicks(rig, 30);
            var mid = rig.Rotation;
            BandOn(rig); // the same button switches it off
            var at = rig.Rotation;
            BandTicks(rig, 60);
            Check(!rig.Window.RubberBandSwitchedOn && !rig.Window.DriverLevellingNow && RotationDegrees(Quaternion.Normalize(rig.Rotation * Quaternion.Inverse(at))) < .05 && BandBlock(rig).Epoch == 0 && !rig.BandIsOn && RotationDegrees(Quaternion.Normalize(at * Quaternion.Inverse(mid))) < 2,
                "Rubber Band switched off in the middle of the turn: the turn ends where it is, no block is written, nothing jumps");
        }

        // Another gimmick in the middle: Direct Walk's level takes over from where it is and folds; the band is off.
        using (var rig = BandUprightRig())
        {
            BandOn(rig);
            BandTicks(rig, 30);
            rig.Window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
            for (int tick = 0; tick < 200 && rig.Window.DriverLevellingNow; tick++) rig.Tick();
            BandTicks(rig, 30);
            Check(!rig.Window.RubberBandSwitchedOn && rig.Window.IsGimmickOn && !rig.Window.DriverLevellingNow && BandBlock(rig).Epoch == 0 && !rig.BandIsOn && rig.Translation.Length() < 1e-3f,
                "Another gimmick switched on in the middle of Rubber Band's turn: its own level takes over and folds, the band is off");
        }

        // Reset in the middle: the instant Reset wins, the band arms at the reset space.
        using (var rig = BandUprightRig())
        {
            BandOn(rig);
            BandTicks(rig, 30);
            rig.Tick(reset: PadPressed());
            BandTicks(rig, 40);
            Check(!rig.Window.DriverLevellingNow && rig.Window.RubberBandSwitchedOn && rig.Translation.Length() < 1e-3f && BandTiltDegrees(rig.Rotation) < .01f && rig.BandIsOn && rig.BandState == 3 && BandAtAnchor(rig),
                "Reset in the middle of Rubber Band's turn: the turn ends, the space is reset and the band rests at the start");
        }

        // Smooth Reset in the middle: the wrist button is not usable while the band arms; the turn goes on and ends upright.
        using (var rig = BandUprightRig())
        {
            BandOn(rig);
            BandTicks(rig, 30);
            rig.Window.Act(DashboardAction.WristSmoothReset);
            BandTicks(rig, 3);
            bool flying = rig.Window.SmoothResetRunning;
            BandTicks(rig, 120);
            Check(!rig.Window.DriverLevellingNow || flying, "Smooth Reset pressed in the middle of Rubber Band's turn leaves no stuck level");
            if (flying) SmoothFly(rig, press: false);
            BandTicks(rig, 20);
            Check(!rig.Window.DriverLevellingNow && !rig.Window.SmoothResetRunning && rig.Window.RubberBandSwitchedOn, "Smooth Reset pressed in the middle of Rubber Band's turn: nothing is stuck afterwards and the band is still on");
        }

        // A mode choice in the middle ends the gimmick: the turn ends, no stuck state.
        using (var rig = BandUprightRig())
        {
            BandOn(rig);
            BandTicks(rig, 30);
            rig.Window.SelectMode(TeleportMode.SpaceDrag3D);
            BandTicks(rig, 60);
            Check(!rig.Window.RubberBandSwitchedOn && !rig.Window.DriverLevellingNow && BandBlock(rig).Epoch == 0 && !rig.BandIsOn, "A mode choice in the middle of Rubber Band's turn ends the gimmick and the turn: no stuck state, no block");
        }
    }
}
