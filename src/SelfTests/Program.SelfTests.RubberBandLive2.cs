// Self-tests: Rubber Band on the live path, part 2 (called by BandLiveChecks): a Reset with no driver pose in between, settings while on, off / mode choice / dashboard, Disconnect and a new driver generation, the re-send rule after a forgotten block, Idle Bobbing, inert wrist buttons, the debug lines.
using System.Numerics;

internal static partial class Program
{
    private static void BandLiveChecks2()
    {
        BandResetChecks();
        BandSettingsAndEndChecks();
        BandDriverChecks();
        BandBobAndInertChecks();
        BandReviewChecks();
        BandTextChecks();
    }

    // Reset while holding, the dashboard opening during a hold, another gimmick while the band returns, Keep Space Drag active, the 760-byte driver, the bob while a setting moves the band.
    private static void BandReviewChecks()
    {
        // A Reset pressed during a hold: the cleared offset, then the band anchored at the reset pose (the held press ends with it).
        using (var rig = BandRig())
        {
            BandOn(rig);
            BandTicks(rig, 4);
            BandDrag(rig, new Vector3(.6f, 0, 0), .5);
            float held = rig.Translation.X;
            rig.Window.Act(DashboardAction.Reset);
            BandTicks(rig, 40);
            var block = BandBlock(rig);
            Check(held > .55f && rig.Translation == Vector3.Zero && rig.Rotation == Quaternion.Identity && rig.Channel!.View.ReadInt32(4) == 2 && rig.BandState == 3 && block.Ack == block.Epoch && rig.BandAnchorNow == (Vector3.Zero, Quaternion.Identity),
                $"Rubber Band: a Reset during a hold ({held:0.00} m) clears the offset, the band rests at the reset pose (command {rig.Channel!.View.ReadInt32(4)}, state {rig.BandState}, offset {rig.Translation}, ack {block.Ack}/{block.Epoch})");
        }

        // An Action press right after a Reset waits until the driver has seen the Reset (no pose in between: command 0 is not replaced by a hold), then the hold starts.
        using (var rig = BandRig())
        {
            BandOn(rig);
            BandTicks(rig, 4);
            BandDrag(rig, new Vector3(.6f, 0, 0), .5);
            rig.Tick();
            BandTicks(rig, 10);
            rig.PosesRun = false;
            rig.Window.Act(DashboardAction.Reset);
            BandTicks(rig, 2); // a fresh press needs the press before the Reset to be over
            BandTicks(rig, 6, PadHeld());
            int waiting = rig.Channel!.View.ReadInt32(4);
            rig.PosesRun = true;
            BandTicks(rig, 30, PadHeld());
            Check(waiting == 0 && rig.Channel.View.ReadInt32(4) >= 16 && rig.Translation == Vector3.Zero,
                $"Rubber Band: a press right after a Reset waits for the driver to see it (command {waiting} meanwhile), then holds from the cleared offset (command {rig.Channel.View.ReadInt32(4)}, offset {rig.Translation})");
        }

        // (The dashboard opening during a hold, while the band pulls, falls, spins, with a Reset and with a changed setting: Program.SelfTests.RubberBandDashboard.cs.)

        // Another gimmick (Direct Walk) switched on while the band is returning (lifted, so the level has something to fold): the band is taken back (epoch 0) and the level runs (the offset is folded into the play space).
        using (var rig = BandRig())
        {
            BandOn(rig);
            BandTicks(rig, 4);
            BandDrag(rig, new Vector3(.5f, 1, 0), .5);
            rig.Tick();
            BandTicks(rig, 20);
            bool returning = rig.BandState == 2 && rig.Translation.Y > .05f;
            rig.Window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
            bool levelling = rig.Window.DriverLevellingNow;
            BandSeconds(rig, 3);
            Check(returning && levelling && !rig.Window.RubberBandSwitchedOn && rig.Window.IsGimmickOn && BandBlock(rig).Epoch == 0 && !rig.BandIsOn && !rig.Window.DriverLevellingNow && rig.Translation.Length() < 1e-3f,
                $"Rubber Band: Direct Walk switched on while the band returns takes the band back, the level runs and folds the offset ({rig.Translation.Length() * 1000:0.000} mm left in the driver; returning {returning}, levelling {levelling}, on {rig.Window.RubberBandSwitchedOn}, gimmick {rig.Window.IsGimmickOn}, epoch {BandBlock(rig).Epoch}, band on {rig.BandIsOn}, still levelling {rig.Window.DriverLevellingNow})");
        }

        // Keep Space Drag active ON with the band on: the band's own hold and return, no app-side drag (no preview shown by a drag).
        using (var rig = BandRig(settings: s => s with { KeepSpaceDragActive = true }))
        {
            BandOn(rig);
            BandTicks(rig, 4);
            int shown = rig.Shown;
            BandDrag(rig, new Vector3(1, 0, 0), .5);
            bool held = rig.BandState == 1 && rig.Translation.X > .45f;
            rig.Tick();
            BandSeconds(rig, 12);
            Check(held && rig.Shown == shown && BandAtAnchor(rig) && rig.Window.RubberBandSwitchedOn,
                $"Rubber Band: with Keep Space Drag active on, the drag is the driver's hold only (no app-side drag: {rig.Shown - shown} shows) and the band returns");
        }

        // The old 760-byte driver on the live rig (the rig assumes the driver ready, so the wrist press itself is not refused here; the refusal text is checked in the page test with a real 760-byte channel):
        // the band cannot run, so Action holds nothing, drags nothing in the app and says why.
        using (var rig = BandRig(channelBytes: 760))
        {
            BandOn(rig);
            int shown = rig.Shown;
            BandTicks(rig, 40, PadHeld());
            Check(rig.Channel!.View.ReadInt32(4) < 16 && rig.Translation == Vector3.Zero && rig.Shown == shown && !rig.Channel.Driver.SupportsBand && rig.Window.ReadyTextsForTest().Status == "Rubber Band needs the SteamVR driver.",
                $"Rubber Band: on a 760-byte driver Action holds nothing and drags nothing in the app, and the text says why (command {rig.Channel.View.ReadInt32(4)}, {rig.Shown - shown} shows)");
        }

        // A setting changed on the desktop while the band rests and bobs: the band then moves, and the bob stops until the driver says it rests again.
        using (var rig = BandRig(bobbing: true))
        {
            BandOn(rig);
            BandTicks(rig, 4);
            BandDrag(rig, new Vector3(.8f, 0, 0), .5);
            rig.Tick();
            BandSeconds(rig, 14); // at rest, the bob runs
            float last = rig.Space.Offset.Y;
            BandSeconds(rig, 1);
            bool bobbing = Math.Abs(rig.Space.Offset.Y - last) > 1e-6f;
            rig.Window.Act(DashboardAction.RubberBandFloor); // floor collision off: the sag below applies at once
            for (int press = 0; press < 20; press++) rig.Window.Act(DashboardAction.RubberBandGravityUp); // a big new sag: the driver moves the band to its new rest point
            int bobsWhileMoving = 0, movingTicks = 0;
            last = rig.Space.Offset.Y;
            BandSeconds(rig, 3, r =>
            {
                float y = r.Space.Offset.Y;
                bool moving = r.BandState != 3;
                if (moving) movingTicks++;
                if (Math.Abs(y - last) > 1e-7f && moving) bobsWhileMoving++;
                last = y;
            });
            Check(bobbing && movingTicks > 30 && bobsWhileMoving == 0, $"Rubber Band: the bob stops while a changed setting moves the band ({bobsWhileMoving} bob steps in {movingTicks} ticks while the driver was not at rest)");
        }
    }

    // The status texts: the release says the band pulls back; the "needs the driver" text goes away again with the driver back, the on text returns.
    private static void BandTextChecks()
    {
        using (var rig = BandRig())
        {
            BandOn(rig);
            BandTicks(rig, 4);
            BandDrag(rig, new Vector3(.4f, 0, 0), .3);
            string held = rig.Window.ReadyTextsForTest().Status;
            rig.Tick(); // let go
            string released = rig.Window.ReadyTextsForTest().Status;
            Check(held == "Rubber Band drag active." && released == "Released. The band pulls you back.", $"Rubber Band: letting go replaces the drag text (held \"{held}\", released \"{released}\")");
        }
        using (var rig = BandRig())
        {
            BandOn(rig);
            BandTicks(rig, 4);
            rig.Window.AssumeDriverReady(false);
            BandTicks(rig, 3);
            var gone = rig.Window.ReadyTextsForTest();
            rig.Window.AssumeDriverReady(true);
            BandTicks(rig, 3);
            var back = rig.Window.ReadyTextsForTest();
            Check(gone.Status == "Rubber Band needs the SteamVR driver." && gone.Ready == gone.Status && back.Status == "Rubber Band on. You are anchored here." && back.Ready == back.Status,
                $"Rubber Band: with the driver back the \"needs the driver\" text is replaced by the on text (gone \"{gone.Status}\", back \"{back.Status}\")");
        }
    }

    // A Reset (instant, also the controller's with a gimmick on) clears the driver's offset and anchors the band there: command 0 is not replaced before the driver has run poses with it.
    private static void BandResetChecks()
    {
        foreach (bool controller in new[] { false, true })
        {
            using var rig = BandRig();
            BandOn(rig);
            BandTicks(rig, 4);
            BandDrag(rig, new Vector3(1, 0, 0), 1);
            rig.Tick();
            BandTicks(rig, 30);
            var before = BandBlock(rig);
            float displaced = rig.Translation.X;
            rig.PosesRun = false; // the driver runs no pose between the Reset and the next ticks
            if (controller) rig.Tick(reset: PadPressed());
            else rig.Window.Act(DashboardAction.Reset);
            BandTicks(rig, 8);
            int command = rig.Channel!.View.ReadInt32(4);
            bool waiting = command == 0 && rig.Translation.X == displaced;
            rig.PosesRun = true;
            float most = 0;
            BandTicks(rig, 40, each: r => most = MathF.Max(most, MathF.Abs(r.Translation.X)));
            var after = BandBlock(rig);
            Check(displaced > .3f && waiting && rig.Translation == Vector3.Zero && rig.Rotation == Quaternion.Identity && most < 1e-6f && rig.Channel.View.ReadInt32(4) == 2 && rig.BandState == 3,
                $"Rubber Band: a {(controller ? "controller" : "dashboard")} Reset with no driver pose in between is not lost: command {command} while waiting, then the offset is cleared ({rig.Translation.X * 1000:0.000} mm) and the band rests there (command {rig.Channel.View.ReadInt32(4)}, state {rig.BandState})");
            Check(after.Epoch != before.Epoch && after.Ack == after.Epoch && rig.BandAnchorNow == (Vector3.Zero, Quaternion.Identity) && rig.Window.RubberBandSwitchedOn,
                $"Rubber Band: the Reset arms a new epoch ({before.Epoch} -> {after.Epoch}, acked {after.Ack}) and the anchor is the identity");
            // and a drag after that goes back to the reset pose
            BandDrag(rig, new Vector3(0, 0, .8f), 1);
            rig.Tick();
            BandSeconds(rig, 12);
            Check(BandAtAnchor(rig) && rig.Translation.Length() < .001f, "Rubber Band: after a Reset a drag returns to the reset pose");
        }
    }

    private static void BandSettingsAndEndChecks()
    {
        // A setting changed while it is on: the same epoch, new values, no new anchor (the offset keeps being pulled to the old anchor).
        using (var rig = BandRig())
        {
            BandOn(rig);
            BandTicks(rig, 4);
            var first = BandBlock(rig);
            BandDrag(rig, new Vector3(1, 0, 0), .5);
            rig.Tick();
            BandTicks(rig, 10);
            rig.Window.Act(DashboardAction.RubberBandStrengthDown); // 100 -> 99
            rig.Window.Act(DashboardAction.RubberBand3D);
            BandTicks(rig, 4);
            var second = BandBlock(rig);
            Check(second.Epoch == first.Epoch && second.Sequence > first.Sequence && Math.Abs(second.Omega - RubberBand.Omega(BandTestStrength - 1)) < 1e-5 && second.Flags == 3 && rig.BandEpochSeenNow == first.Epoch,
                $"Rubber Band: a setting changed while on is written with the same epoch ({first.Epoch}), new values (omega {second.Omega}, flags {second.Flags})");
            BandSeconds(rig, 12);
            Check(BandAtAnchor(rig) && rig.BandAnchorNow.Translation == Vector3.Zero, "Rubber Band: the old anchor still holds after a setting change");
        }

        // Off: epoch 0, the offset stays where it is (a dead stop), the text.
        using (var rig = BandRig())
        {
            BandOn(rig);
            BandTicks(rig, 4);
            BandDrag(rig, new Vector3(1, 0, 0), .5);
            rig.Tick();
            BandTicks(rig, 15);
            var stopped = rig.Translation;
            BandOn(rig); // the same wrist button: off
            var block = BandBlock(rig);
            BandSeconds(rig, 8);
            Check(!rig.Window.RubberBandSwitchedOn && block.Epoch == 0 && block.Flags == 0 && !rig.BandIsOn && rig.BandState == 0 && Vector3.Distance(rig.Translation, stopped) < 1e-5f && stopped.X > .1f && rig.Window.ReadyTextsForTest().Status == "Rubber Band off.",
                $"Rubber Band: off writes epoch 0 at once and the offset stays where it is ({stopped.X:0.00} m, moved {Vector3.Distance(rig.Translation, stopped) * 1000:0.000} mm)");
        }

        // A hold that is still down when it is switched off (wrist), another gimmick takes over, or a mode is chosen is let go into nothing (no band to take it): the user stays where the hand took them,
        // CancelAction's command 3 must not restore the offset from before the hold.
        for (int how = 0; how < 3; how++)
        {
            using var rig = BandRig();
            BandOn(rig);
            BandTicks(rig, 4);
            BandDrag(rig, new Vector3(.5f, 0, 0), .5);
            float held = rig.Translation.X;
            if (how == 0) BandOn(rig);
            else if (how == 1) rig.Window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
            else rig.Window.SelectMode(TeleportMode.Flight);
            string name = how == 0 ? "switched off" : how == 1 ? "Direct Walk switched on" : "a mode choice";
            if (how == 1) // the other gimmick's own level then folds the offset, so only the command is checked: no command 3 (restore) was written after the let-go
            {
                Check(!rig.Window.RubberBandSwitchedOn && rig.Channel!.View.ReadInt32(4) != 3 && BandBlock(rig).Epoch == 0, $"Rubber Band: {name} while Action is held, no restore command is written");
                continue;
            }
            BandTicks(rig, 8);
            Check(!rig.Window.RubberBandSwitchedOn && rig.Channel!.View.ReadInt32(4) < 16 && BandBlock(rig).Epoch == 0 && !rig.Window.DriverLevellingNow && held > .45f && MathF.Abs(rig.Translation.X - held) < 1e-4f,
                $"Rubber Band: {name} while Action is held, the hold ends and the offset stays at the held position ({held:0.000} m -> {rig.Translation.X:0.000} m)");
        }

        // A mode choice ends it.
        using (var rig = BandRig())
        {
            BandOn(rig);
            BandTicks(rig, 4);
            rig.Window.SelectMode(TeleportMode.Flight);
            Check(!rig.Window.RubberBandSwitchedOn && BandBlock(rig).Epoch == 0, "Rubber Band: a mode choice ends it and takes the band back");
        }

        // (The dashboard open: the band waits, see Program.SelfTests.RubberBandDashboard.cs.)
    }

    // Disconnect, a new driver generation, and the driver forgetting the block after a heartbeat gap (the re-send rule).
    private static void BandDriverChecks()
    {
        using (var rig = BandRig())
        {
            BandOn(rig);
            BandTicks(rig, 4);
            int epoch = BandBlock(rig).Epoch;
            rig.Window.DisconnectForTest();
            Check(rig.Window.RubberBandSwitchedOn && BandBlock(rig).Epoch == 0 && BandBlock(rig).Flags == 0, "Rubber Band: Disconnect takes the band back (epoch 0), the gimmick stays on");
            rig.Window.UseSpaceForTest(rig.Space); // the next connection
            BandTicks(rig, 6);
            var again = BandBlock(rig);
            Check(again.Epoch != 0 && again.Epoch != epoch && again.Ack == again.Epoch && rig.BandIsOn, $"Rubber Band: after a reconnect it arms again with a new epoch ({epoch} -> {again.Epoch})");
        }
        using (var rig = BandRig())
        {
            BandOn(rig);
            BandTicks(rig, 4);
            int epoch = BandBlock(rig).Epoch, generation = rig.Channel!.Driver.Generation;
            rig.Channel.View.Write(0, 0); // the driver is unloaded (SteamVR restarts) and loaded again
            rig.Channel.Driver.PollNow();
            rig.Channel.View.Write(0, 4321);
            rig.Channel.Driver.PollNow();
            bool reopened = rig.Channel.Driver.Generation == generation + 1 && BandBlock(rig).Epoch == 0; // the open takes a left band back
            BandTicks(rig, 8);
            var again = BandBlock(rig);
            Check(reopened && again.Epoch != 0 && again.Epoch != epoch && again.Ack == again.Epoch && rig.BandIsOn,
                $"Rubber Band: a new driver generation: the open takes the band back, the next tick arms a new epoch ({epoch} -> {again.Epoch}) and writes the block");
        }

        // The driver forgets the block when the app's heartbeat lapsed (and clears the offset), then takes only a block with a changed sequence: the app writes the SAME epoch again after 500 ms without an ack.
        using (var rig = BandRig())
        {
            BandOn(rig);
            BandTicks(rig, 4);
            var before = BandBlock(rig);
            rig.BandAppDead = true;
            rig.DriverRuns(8);
            bool forgot = BandBlock(rig).Ack == 0 && !rig.BandIsOn;
            rig.BandAppDead = false;
            rig.PosesRun = false; // the driver answers nothing yet: the writes are paced
            BandTicks(rig, 100);
            var paced = BandBlock(rig);
            int writes = (paced.Sequence - before.Sequence) / 2;
            rig.PosesRun = true;
            BandTicks(rig, 12);
            var back = BandBlock(rig);
            Check(forgot && writes is >= 2 and <= 3 && paced.Epoch == before.Epoch && back.Epoch == before.Epoch && back.Ack == before.Epoch && rig.BandIsOn && rig.Window.RubberBandArmForTest.Epoch == before.Epoch,
                $"Rubber Band: after the driver forgot the block it is written again with the same epoch {before.Epoch}, at most every 500 ms without an ack ({writes} writes in 1.1 s) and the driver takes it (ack {back.Ack})");
        }
    }

    // Idle Bobbing only while the band rests (never held, never returning) and only on the calibration layer; Snap Roll and Upright do nothing (Smooth Reset works: Program.SelfTests.RubberBandSmoothReset.cs).
    private static void BandBobAndInertChecks()
    {
        using (var rig = BandRig(bobbing: true))
        {
            BandOn(rig);
            BandTicks(rig, 4);
            int bobsAtRest = 0, bobsWhileMoving = 0;
            float last = rig.Space.Offset.Y;
            void Watch(SmoothResetRig r)
            {
                float y = r.Space.Offset.Y;
                if (Math.Abs(y - last) > 1e-7f)
                {
                    if (r.BandState == 3 && r.Channel!.View.ReadInt32(4) < 16) bobsAtRest++;
                    else bobsWhileMoving++;
                }
                last = y;
            }
            BandSeconds(rig, 2, Watch);
            int restingBobs = bobsAtRest;
            BandDrag(rig, new Vector3(.8f, 0, 0), 1);
            BandTicks(rig, 30, PadHeld(), Watch);
            rig.Tick(); // let go
            BandSeconds(rig, 1, Watch);
            Check(restingBobs > 50 && bobsWhileMoving == 0 && rig.Channel!.View.ReadInt32(4) == 2,
                $"Rubber Band: Idle Bobbing runs only while the band rests ({restingBobs} steps at rest, {bobsWhileMoving} while held or returning)");
            BandSeconds(rig, 12);
            float resumed = 0;
            last = rig.Space.Offset.Y;
            BandSeconds(rig, 2, r => { resumed += MathF.Abs(r.Space.Offset.Y - last); last = r.Space.Offset.Y; });
            Check(BandAtAnchor(rig) && resumed > .005f, $"Rubber Band: the bob starts again once the band rests ({resumed * 1000:0.0} mm in 2 s), the driver offset is untouched");
        }

        var tilt = Quaternion.CreateFromYawPitchRoll(.2f, .4f, 0);
        using (var rig = BandRigTiltedAnchor(tilt, new Vector3(0, .3f, 0)))
        {
            int flights = rig.Channel!.FlightSequence;
            rig.Window.Act(DashboardAction.WristRollForward90);
            rig.Window.Act(DashboardAction.WristRollBack45);
            rig.Window.Act(DashboardAction.WristUpright);
            BandTicks(rig, 60);
            float tiltLeft = MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation);
            Check(!rig.Window.SmoothResetRunning && rig.Channel.FlightSequence == flights && !rig.Window.SnapRollerForTest.Busy && SnapBlockEpoch(rig) == 0 && !rig.Window.DriverLevellingNow && tiltLeft > .3f && RotationDegrees(Quaternion.Normalize(rig.Rotation * Quaternion.Inverse(tilt))) < 1e-3 && rig.BandState == 3,
                $"Rubber Band: the Roll buttons and Upright do nothing while it is on (tilt kept: {tiltLeft * 180 / MathF.PI:0.0} degrees); Smooth Reset works with it (Program.SelfTests.RubberBandSmoothReset.cs)");
        }

        // The debug report names the band and the Reset Offset.
        using (var rig = BandRig())
        {
            ResetOffsetPick(rig, 2, 0, 150);
            BandOn(rig);
            BandTicks(rig, 4);
            string info = rig.Window.SystemInfoForTest();
            var block = BandBlock(rig);
            Check(info.Contains($"Rubber Band: on True, running True, driver supports it True, driver state {block.State} (0 off, 1 held, 2 returning, 3 at rest, 4 paused), epoch {block.Epoch}, driver ack {block.Ack}") && info.Contains($"strength {BandTestStrength} %, return rotation True") && info.Contains("Reset offset: picked slot 2, slots 0/150/0/0 cm, picked height 1.50 m"),
                "The debug report has a Rubber Band line (state, epoch, ack) and a Reset offset line (slot, the four heights, the last reset height)");
        }
    }
}
