// Program: self-test checks for the Upright turn and the gimmick level, part 2 (live path): easing shape, gimmick level fold content, shortest turn,dashboard hover, untracked head, main modes (Flight offset, tick wrapper with the bob, moving head).
using System.Numerics;

internal static partial class Program
{
    /// <summary>The head the apps see in play-space coordinates: the offset applied to the raw head (the rig's SeenHead), then the calibration.</summary>
    private static Vector3 UprightHeadInPlay(UprightRig rig) => rig.Calibration.Origin.Unrotate(rig.SeenHead - rig.Calibration.Origin.Position);

    /// <summary>What the Upright turn must end on: the offset's twist about up (tilt dropped, no extra turn).</summary>
    private static Quaternion UprightExpectedTarget(UprightRig rig) => MainWindow.UprightPart(Vector3.UnitY, rig.Rotation);

    // T1: the live turn follows the smoothstep closed form (3p^2 - 2p^3), off-centre; a linear turn fails.
    private static void UprightEasingChecks()
    {
        using var rig = new UprightRig(TeleportMode.ControllerTurn, UprightTilted, UprightLift);
        var wanted = UprightExpectedTarget(rig);
        rig.Window.Act(DashboardAction.WristUpright);
        long start = rig.Now;
        foreach (long ms in new long[] { 50, 250 })
        {
            while (rig.Now - start < ms) rig.Step();
            float p = ms / (float)MainWindow.UprightTurnMs;
            float s = 3 * p * p - 2 * p * p * p;
            var expected = Quaternion.Slerp(UprightTilted, wanted, s);
            var linear = Quaternion.Slerp(UprightTilted, wanted, p);
            float agree = MathF.Abs(Quaternion.Dot(rig.Rotation, expected));
            float linearAgree = MathF.Abs(Quaternion.Dot(rig.Rotation, linear));
            Check(agree > .99999f && linearAgree < .9999f && (ms == 50 ? MathF.Abs(s - .074f) < .002f : MathF.Abs(s - .926f) < .002f),
                $"The live Upright turn at {ms} ms is the smoothstep closed form (fraction {s:0.000}, agreement {agree:0.000000}); a linear turn would not agree ({linearAgree:0.0000})");
        }
    }

    // T2 + T3: the gimmick level runs eased over many steps and folds only at its end; the fold keeps the head in play-space coordinates and leaves the view upright.
    private static void UprightGimmickLevelChecks()
    {
        using var rig = new UprightRig(TeleportMode.ControllerTurn, UprightTilted, UprightLift);
        var headBefore = UprightHeadInPlay(rig);
        var upBefore = rig.Calibration.Origin.Unrotate(Vector3.Transform(Vector3.UnitY, rig.Rotation));
        long start = rig.Now;
        rig.Window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
        bool started = rig.Window.IsGimmickOn && rig.Window.DriverLevelling && rig.Window.LevelFoldForTest;
        float startAngle = MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation), midAngle = -1;
        float last = UprightTiltSine(rig.Rotation);
        int falling = 0;
        bool neverGrows = true, commandStays4 = true;
        long foldAt = -1;
        for (int step = 0; step < 300 && rig.Window.DriverLevelling; step++)
        {
            rig.Step();
            long elapsed = rig.Now - start;
            if (rig.Shown > 0)
            {
                if (foldAt < 0) foldAt = elapsed;
                continue;
            }
            commandStays4 &= rig.Channel.Driver.Command == 4;
            float tilt = UprightTiltSine(rig.Rotation);
            if (tilt < last - 1e-4f) falling++;
            neverGrows &= tilt <= last + 1e-4f;
            last = tilt;
            if (elapsed == 500) midAngle = MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation);
        }
        float ratio = midAngle / startAngle;
        Check(started && falling >= 20 && neverGrows && commandStays4 && ratio is > .3f and < .7f,
            $"The gimmick level is eased over many steps (tilt fell on {falling} steps, half at 500 ms: ratio {ratio:0.00}), the command stays 4 and nothing is folded before the planned end");
        Check(foldAt >= 1000 && foldAt <= 1050, $"The gimmick level folds at or after its 1000 ms (fold at {foldAt} ms) and not much later");
        var headAfter = UprightHeadInPlay(rig);
        var upAfter = rig.Calibration.Origin.Unrotate(Vector3.Transform(Vector3.UnitY, rig.Rotation));
        float drift = Vector3.Distance(headBefore, headAfter);
        Check(!rig.Window.DriverLevelling && rig.Shown >= 1 && drift < .001f && Vector3.Dot(upBefore, Vector3.UnitY) < .99f && Vector3.Dot(upAfter, Vector3.UnitY) > 1 - 1e-6f,
            $"After fold and clear the head in play-space coordinates is where it was ({drift * 1000:0.000} mm) and the view's up axis is the play space's up (before: {Vector3.Dot(upBefore, Vector3.UnitY):0.000}, after: {Vector3.Dot(upAfter, Vector3.UnitY):0.000000})");
    }

    // T5: an Upright turn is the shortest turn: D = end * conjugate(start) has the tilt's angle, maps the tilted up onto up, and its axis is at right angles to up.
    private static void UprightShortestTurnChecks()
    {
        var up = Vector3.UnitY;
        foreach (var (yaw, pitch, roll) in new[] { (30f, 20f, 40f), (-50f, 10f, -25f), (120f, -30f, 15f) })
        {
            var start = Quaternion.CreateFromYawPitchRoll(yaw * MathF.PI / 180, pitch * MathF.PI / 180, roll * MathF.PI / 180);
            using var rig = new UprightRig(TeleportMode.ControllerTurn, start, UprightLift);
            rig.Window.Act(DashboardAction.WristUpright);
            for (int step = 0; step < 40 && rig.Window.DriverLevelling; step++) rig.Step();
            var delta = Quaternion.Normalize(rig.Rotation * Quaternion.Conjugate(start));
            float angle = 2 * MathF.Acos(Math.Clamp(MathF.Abs(delta.W), 0, 1)) * 180 / MathF.PI;
            var tiltedUp = Vector3.Transform(up, start);
            float tiltAngle = MathF.Acos(Math.Clamp(Vector3.Dot(up, tiltedUp), -1, 1)) * 180 / MathF.PI;
            float mapError = (Vector3.Transform(tiltedUp, delta) - up).Length();
            var axisPart = new Vector3(delta.X, delta.Y, delta.Z);
            float axisDot = axisPart.LengthSquared() < 1e-12f ? 0 : MathF.Abs(Vector3.Dot(Vector3.Normalize(axisPart), up));
            Check(!rig.Window.DriverLevelling && MathF.Abs(angle - tiltAngle) < .05f && mapError < 1e-3f && axisDot < 1e-3f,
                $"An Upright turn is the shortest turn that brings up back to up (no extra turn about up): start yaw {yaw}, pitch {pitch}, roll {roll}: turn {angle:0.000} degrees vs tilt {tiltAngle:0.000}, up misses by {mapError:0.0000}, axis dot up {axisDot:0.0000}");
        }
    }

    // T7 (P2): the SteamVR dashboard opening (the one method Tick calls) takes the hover an Upright turn held and drops the turn.
    private static void UprightHoverStateChecks()
    {
        foreach (bool hovering in new[] { true, false })
        {
            using var rig = new UprightRig(TeleportMode.ControllerTurn, UprightTilted, UprightLift);
            rig.Window.Act(DashboardAction.GravityUp);
            if (hovering) rig.Window.BobStepForTest(rig.Now);
            bool hoverBefore = rig.Window.HoveringNow;
            rig.Window.Act(DashboardAction.WristUpright);
            for (int step = 0; step < 3; step++) rig.Step();
            bool during = rig.Window.DriverLevelling && !rig.Window.HoveringNow;
            rig.Window.DashboardTakesOverUprightForTest();
            bool dropped = !rig.Window.DriverLevelling && !rig.Window.UprightResumePendingForTest && !rig.Window.DashboardHoverCapture;
            int sequence = rig.ReplaySequence;
            rig.Step();
            rig.Step();
            Check(hoverBefore == hovering && during && dropped && rig.Window.DashboardHoveringForTest == hovering && rig.ReplaySequence == sequence,
                $"{(hovering ? "Hovering" : "Not hovering")}: the dashboard opening drops the running Upright turn (no resume, no more writes) and remembers the hover as {hovering}");
            rig.Window.Act(DashboardAction.WristUpright);
            for (int step = 0; step < 40 && rig.Window.DriverLevelling; step++) rig.Step();
            Check(!rig.Window.DriverLevelling && UprightTiltSine(rig.Rotation) < .001f, "After the dashboard dropped an Upright turn a new Upright press runs to the end");
        }
        using (var rig = new UprightRig(TeleportMode.ControllerTurn, UprightTilted, UprightLift))
        {
            rig.Window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
            bool levelling = rig.Window.DriverLevelling && rig.Window.LevelFoldForTest;
            rig.Step();
            rig.Window.DashboardTakesOverUprightForTest();
            Check(levelling && rig.Window.DriverLevelling && rig.Window.LevelFoldForTest, "The dashboard opening does not drop a gimmick level in progress");
        }
        using (var rig = new UprightRig(TeleportMode.ControllerTurn, UprightTilted, UprightLift))
        {
            rig.Window.BobStepForTest(rig.Now);
            rig.Window.Act(DashboardAction.WristUpright);
            bool kept = rig.Window.DashboardHoverCapture;
            rig.Window.StartDragForTest(rig.Calibration);
            rig.Step();
            Check(kept && !rig.Window.DashboardHoverCapture, "A drag that drops the Upright turn also drops the remembered hover");
        }
    }

    // T7 (P3): an untracked head.
    private static void UprightUntrackedChecks()
    {
        using (var rig = new UprightRig(TeleportMode.ControllerTurn, UprightTilted, UprightLift))
        {
            rig.Window.BobStepForTest(rig.Now);
            int sequence = rig.ReplaySequence, command = rig.Channel.Driver.Command;
            rig.HeadTracked = false;
            rig.Window.Act(DashboardAction.WristUpright);
            Check(rig.Window.PanelStateNow.Status == "Headset tracking is lost." && !rig.Window.DriverLevelling && rig.Window.HoveringNow && rig.ReplaySequence == sequence && rig.Channel.Driver.Command == command,
                "Upright with an untracked head says \"Headset tracking is lost.\" and changes nothing (the hover stays, no action was cancelled)");
            rig.HeadTracked = true;
            rig.Window.Act(DashboardAction.WristUpright);
            Check(rig.Window.DriverLevelling && rig.Window.PanelStateNow.Status == "Turning upright.", "With the head tracked again the same press turns upright");
        }
        using (var rig = new UprightRig(TeleportMode.ControllerTurn, UprightTilted, UprightLift))
        {
            rig.Window.Act(DashboardAction.GravityUp);
            rig.Window.BobStepForTest(rig.Now);
            rig.Window.Act(DashboardAction.WristUpright);
            int sequence = rig.ReplaySequence;
            rig.HeadTracked = false;
            bool levellingAt1300 = true;
            for (int step = 0; step < 130; step++) rig.Step();
            levellingAt1300 = rig.Window.DriverLevelling;
            rig.Step();
            bool dropped = !rig.Window.DriverLevelling && rig.Window.UprightResumePendingForTest;
            string giveUpStatus = rig.Window.PanelStateNow.Status;
            // A second press while the resume is still pending must not forget the hover the first press took over.
            rig.HeadTracked = true;
            rig.Window.Act(DashboardAction.WristUpright);
            bool secondPress = rig.Window.DriverLevelling && rig.Window.DashboardHoverCapture;
            rig.Step();
            Check(levellingAt1300 && dropped && rig.ReplaySequence >= sequence && giveUpStatus == "Upright stopped. Headset tracking was lost.",
                $"An Upright turn with the head untracked from its start waits 300 ms + 1000 ms, is then dropped (no write) with the status \"{giveUpStatus}\"");
            Check(secondPress, "A second Upright press while the resume is still pending keeps the remembered hover");
            for (int step = 0; step < 40 && rig.Window.DriverLevelling; step++) rig.Step();
            Check(!rig.Window.DriverLevelling && UprightTiltSine(rig.Rotation) < .001f, "After the give-up a later Upright press works again");
        }
        using (var rig = new UprightRig(TeleportMode.ControllerTurn, UprightTilted, UprightLift))
        {
            rig.Window.Act(DashboardAction.WristUpright);
            rig.Channel.View.Write(60, 7); // a copy the driver never finishes writing: every read is inconsistent
            for (int step = 0; step < 129; step++) { rig.Now += 10; AppClock.TestNow = rig.Now; rig.Window.StepDriverLevelForTest(rig.Now); }
            bool stillWaiting = rig.Window.DriverLevelling;
            for (int step = 0; step < 2; step++) { rig.Now += 10; AppClock.TestNow = rig.Now; rig.Window.StepDriverLevelForTest(rig.Now); }
            Check(stillWaiting && !rig.Window.DriverLevelling && rig.Window.PanelStateNow.Status == "Upright stopped. The driver did not answer.",
                $"An Upright turn whose driver offset cannot be read gives up after 300 ms + 1000 ms (status \"{rig.Window.PanelStateNow.Status}\")");
            bool pending = rig.Window.UprightResumePendingForTest;
            rig.Now += 10; AppClock.TestNow = rig.Now; rig.Window.StepDriverLevelForTest(rig.Now);
            Check(pending && !rig.Window.UprightResumePendingForTest, "After a give-up the resume is handled once");
        }
        using (var rig = new UprightRig(TeleportMode.ControllerTurn, UprightTilted, UprightLift))
        {
            rig.Channel.View.Write(60, 7); // unreadable from the start: the press is refused with a message
            rig.Window.Act(DashboardAction.WristUpright);
            Check(!rig.Window.DriverLevelling && rig.Window.PanelStateNow.Status == "Upright stopped. The driver did not answer.",
                $"An Upright press while the driver offset cannot be read is refused with a message (status \"{rig.Window.PanelStateNow.Status}\")");
        }
        using (var rig = new UprightRig(TeleportMode.ControllerTurn, UprightTilted, UprightLift))
        {
            rig.HeadTracked = false;
            rig.Window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
            int sequence = rig.ReplaySequence;
            for (int step = 0; step < 300; step++) rig.Step();
            Check(rig.Window.IsGimmickOn && rig.Window.DriverLevelling && rig.Window.LevelFoldForTest && rig.Shown == 0 && rig.ReplaySequence == sequence,
                "A gimmick level with an untracked head keeps waiting (3 s later: still levelling, nothing folded or written)");
        }
    }

    // T8: the main modes.
    private static void UprightMainModeChecks()
    {
        // Flight Mode with a flight offset: the turn ends upright, the flight offset is untouched, the driver is not reset.
        using (var rig = new UprightRig(TeleportMode.Fly, UprightTilted, UprightLift))
        {
            var flight = new Vector3(5, 2, -3);
            rig.Window.Act(DashboardAction.Flight3D);
            rig.SetFlightOffset(flight);
            var seenAtStart = rig.SeenHead;
            rig.Window.Act(DashboardAction.WristUpright);
            bool notReset = true;
            float worst = 0;
            for (int step = 0; step < 40 && rig.Window.DriverLevelling; step++)
            {
                rig.Step();
                notReset &= rig.Channel.Driver.Command != 0;
                worst = MathF.Max(worst, Vector3.Distance(rig.SeenHead, seenAtStart));
            }
            Check(!rig.Window.DriverLevelling && UprightTiltSine(rig.Rotation) < .001f && notReset && rig.Channel.Driver.ReadFlightOffset() == flight && rig.Shown == 0 && worst < .001f,
                "Flight Mode with a flight offset: the Upright turn ends upright, the flight offset is untouched, the driver is never reset, nothing is folded");
        }
        // Refusals: a running Custom playback and a smooth teleport move.
        foreach (var (name, start) in new (string, Action<UprightRig>)[]
        {
            ("a custom playback", rig => rig.Window.StartCustomPlaybackForTest(new SavedPattern([Vector3.Zero, Vector3.UnitX], 1000))),
            ("a smooth move", rig => rig.Window.StartTransitionForTest(rig.Calibration)),
        })
        {
            using var rig = new UprightRig(TeleportMode.ControllerTurn, UprightTilted, UprightLift);
            start(rig);
            int sequence = rig.ReplaySequence, command = rig.Channel.Driver.Command;
            rig.Window.Act(DashboardAction.WristUpright);
            Check(rig.Window.PanelStateNow.Status == "Stop the pattern to turn upright." && !rig.Window.DriverLevelling && rig.ReplaySequence == sequence && rig.Channel.Driver.Command == command,
                $"Upright while {name} runs says \"Stop the pattern to turn upright.\" and writes nothing");
        }
        // Through the shared tick wrapper with Idle Bobbing carried by the driver.
        foreach (var (name, mode, path) in new[] { ("3D Space Drag (Gravity 3D 0)", TeleportMode.ControllerTurn, BobPath.Turn3D), ("Flight Mode with 3D", TeleportMode.Fly, BobPath.Flight) })
        {
            using var rig = new UprightRig(mode, UprightTilted, UprightLift);
            if (mode == TeleportMode.Fly) rig.Window.Act(DashboardAction.Flight3D);
            rig.SetFlightOffset(Vector3.Zero);
            if (!rig.Window.BobbingNow) rig.Window.Act(DashboardAction.IdleHoverBobbing);
            if (mode == TeleportMode.ControllerTurn) rig.Window.Set3DReleaseForTest(0, 0, 0, false);
            bool levellingNow = false;
            string? blocker = null;
            Action work = () =>
            {
                levellingNow = rig.Window.DriverLevelling;
                blocker = rig.Window.BobBlockerForTest(path);
                rig.Window.IdleBobForTest(path, rig.Now);
            };
            for (int tick = 0; tick < 30; tick++) rig.Tick(work);
            bool bobbingBefore = rig.Window.BobStateForTest.Owns;
            rig.Window.Act(DashboardAction.WristUpright);
            bool started = rig.Window.DriverLevelling;
            bool blockedDuring = true, eligibleAfter = true, atMostOne = true;
            int duringTicks = 0, afterTicks = 0, writesDuring = 0, writesAfter = 0;
            for (int tick = 0; tick < 210; tick++)
            {
                int writes = rig.Tick(work);
                atMostOne &= writes <= 1;
                if (levellingNow)
                {
                    duringTicks++;
                    writesDuring += writes;
                    blockedDuring &= blocker == "driver levelling";
                }
                else if (tick > 40)
                {
                    afterTicks++;
                    writesAfter += writes;
                    eligibleAfter &= blocker is null;
                }
            }
            Check(bobbingBefore && started && duringTicks >= 20 && blockedDuring && writesDuring <= 1,
                $"{name} through the tick wrapper: the bob runs in the driver, during the Upright turn ({duringTicks} ticks) the driver says \"driver levelling\" and at most one stop write comes");
            Check(!rig.Window.DriverLevelling && UprightTiltSine(rig.Rotation) < .001f && eligibleAfter && afterTicks > 100 && writesAfter > 0 && rig.Window.BobStateForTest.Owns && atMostOne,
                $"{name}: after the turn the bob is carried by the driver again ({writesAfter} writes in {afterTicks} ticks, never more than one write per tick)");
        }
        // A head that moves between steps: the turn still ends upright with the offset's yaw kept.
        using (var rig = new UprightRig(TeleportMode.ControllerTurn, UprightTilted, UprightLift))
        {
            var wanted = UprightExpectedTarget(rig);
            rig.Jittery = true;
            rig.Window.Act(DashboardAction.WristUpright);
            for (int step = 0; step < 40 && rig.Window.DriverLevelling; step++) rig.Step();
            Check(!rig.Window.DriverLevelling && UprightTiltSine(rig.Rotation) < .001f && MathF.Abs(Quaternion.Dot(rig.Rotation, wanted)) > .99999f && rig.Shown == 0,
                "With a head that moves a few mm and about a degree per step the Upright turn still ends upright on the twist alone");
        }
    }
}
