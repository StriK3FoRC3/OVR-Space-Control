// Self-tests: Freeze (topic TestFreeze): the freeze block's interop, arm / re-send / re-arm / off on SmoothResetRig's driver model, the old-driver refusal, the idle bob's stillness rule, the page, the settings and the wrist button.
using System.IO.MemoryMappedFiles;
using System.Numerics;

internal static partial class Program
{
    private static void TestFreeze()
    {
        FreezeChannelChecks();
        FreezeArmChecks();
        FreezeRearmChecks();
        FreezeStillChecks();
        FreezeBigBobChecks();
        FreezeDragHeightChecks();
        FreezeOldDriverChecks();
        FreezeUiChecks();
        FreezeTextChecks();
        FreezeWristChecks();
        FreezeDeviceChecks();
    }

    private static void FreezeTextChecks()
    {
        var gimmicks = InfoPages.Topics.First(topic => topic.Title == "Gimmicks");
        Check(gimmicks.Paragraphs.Any(p => p.StartsWith("Freeze keeps your headset") && p.Contains("Freeze height") && p.Contains("SteamVR cannot see you walk") && p.Contains("boundary may not warn you")),
            "The Info page tells about Freeze in the Gimmicks topic, with the boundary warning");

        using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero);
        rig.Window.Act(FreezeToggle);
        FreezeTicks(rig, 3);
        FreezeWalk(rig, new(.5f, 0, -.25f));
        int epoch = rig.Channel!.View.ReadInt32(848);
        string line = rig.Window.SystemInfoForTest().Split('\n').First(text => text.StartsWith("Freeze: ")).Trim();
        Check(line.StartsWith("Freeze: on True, running True,") && line.Contains($"epoch {epoch}, driver ack {epoch}, shift (0.500, 0.000, -0.250) m"), "The debug report has a Freeze line with epoch, ack and shift: " + line);
    }

    /// <summary>A stand-in driver channel of <paramref name="size"/> bytes with a current driver's version words up to the band; <paramref name="view"/> is always 984 bytes (a mapping is rounded up to a page).</summary>
    private static MemoryMappedFile MotionChannel(int size, int freezeVersion, int swingVersion, out string name, out MemoryMappedViewAccessor view)
    {
        name = @"Local\OVRSpaceControl.Poses.test" + Guid.NewGuid().ToString("N");
        var shared = MemoryMappedFile.CreateNew(name, size);
        view = shared.CreateViewAccessor(0, 984);
        view.Write(0, 1234);
        view.Write(12, Environment.TickCount);
        view.Write(524, Environment.TickCount);
        view.Write(376, 1);
        view.Write(420, 3);
        view.Write(704, 4);
        view.Write(760, 3);
        if (freezeVersion != 0) view.Write(840, freezeVersion);
        if (swingVersion != 0) view.Write(888, swingVersion);
        return shared;
    }

    private static bool ZeroBlocks(MemoryMappedViewAccessor view)
    {
        bool zero = true;
        for (int at = 840; at < 984; at += 4) zero &= view.ReadInt32(at) == 0;
        return zero;
    }

    private static void FreezeChannelChecks()
    {
        // The current driver: both blocks are found by their version words, and what an earlier app left in them is cleared on the open.
        using var shared = MotionChannel(984, 3, 1, out var name, out var view);
        view.Write(844, 4); view.Write(848, 77); view.Write(892, 6); view.Write(896, 88);
        var driver = new RotationDriver(name);
        driver.Poll();
        Check(driver.Ready && driver.SupportsFreeze && driver.SupportsSwing && driver.ViewSize == 984 && !driver.Outdated && driver.StateNote is null &&
            view.ReadInt32(848) == 0 && view.ReadInt32(844) == 6 && view.ReadInt32(896) == 0 && view.ReadInt32(892) == 8,
            "The current driver's channel (984 bytes, freeze version 3, swing version 1) supports both blocks; the open clears them inside their sequence pairs");

        // SetFreeze: epoch, flags and the unit up between even sequence numbers, and nothing on a bad call.
        bool set = driver.SetFreeze(3, true, new Vector3(0, 2, 0));
        Check(set && view.ReadInt32(844) == 8 && view.ReadInt32(848) == 3 && view.ReadInt32(852) == 1 && view.ReadSingle(856) == 0 && view.ReadSingle(860) == 1 && view.ReadSingle(864) == 0 && view.ReadInt32(868) == 0,
            "SetFreeze writes epoch, height flag and the unit up axis inside the sequence pair and leaves the driver's fields alone");
        Check(driver.SetFreeze(3, false, Vector3.UnitX) && view.ReadInt32(852) == 0 && view.ReadSingle(856) == 1 && view.ReadInt32(844) == 10 &&
            !driver.SetFreeze(0, true, Vector3.UnitY) && !driver.SetFreeze(4, true, Vector3.Zero) && !driver.SetFreeze(4, true, new Vector3(float.NaN, 0, 0)) && view.ReadInt32(844) == 10 && view.ReadInt32(848) == 3,
            "SetFreeze without the height flag writes 0; epoch 0, a zero axis and a NaN axis write nothing");
        driver.StopFreeze();
        Check(view.ReadInt32(844) == 12 && view.ReadInt32(848) == 0 && view.ReadInt32(852) == 0 && view.ReadSingle(856) == 0, "StopFreeze writes epoch 0 inside the sequence pair");

        // ReadFreeze and the unfrozen offset: from the pose seqlock's copy, the last good one while the driver writes.
        Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        view.Write(64, 1f); view.Write(68, 0f); view.Write(72, 0f);
        view.Write(76, turn.X); view.Write(80, turn.Y); view.Write(84, turn.Z); view.Write(88, turn.W);
        view.Write(868, 5); view.Write(872, 0f); view.Write(876, .25f); view.Write(880, 1f);
        view.Write(60, 2);
        var read = driver.ReadFreeze();
        var unfrozen = driver.ReadUnfrozenOffset();
        view.Write(60, 3); view.Write(868, 9); view.Write(880, 4f);
        var during = driver.ReadFreeze();
        Check(read == (5, new Vector3(0, .25f, 1)) && during == read && Vector3.Distance(unfrozen.Translation, new Vector3(2, .25f, 0)) < 1e-5f && unfrozen.Rotation == turn &&
            driver.ReadOffset().Translation == Vector3.UnitX,
            "ReadFreeze gives the ack and the shift of one publish (the last good copy while one is being written); the unfrozen offset puts rotate(rotation, shift) back");

        // A shift out of range (or not finite) in any component is not believed: the last good one stays; the limit itself is.
        view.Write(60, 4); view.Write(868, 5); view.Write(880, 1f);
        bool good = driver.ReadFreeze() == read, kept = true;
        foreach (int at in new[] { 872, 876, 880 })
            foreach (float bad in new[] { 100100f, -100100f, 1e30f, float.NaN, float.NegativeInfinity })
            {
                float before = view.ReadSingle(at);
                view.Write(868, 11); view.Write(at, bad);
                kept &= driver.ReadFreeze() == read;
                view.Write(at, before);
            }
        view.Write(872, -100000f);
        Check(good && kept && driver.ReadFreeze() == (11, new Vector3(-100000, .25f, 1)), "ReadFreeze keeps the last good copy when a component of the shift is beyond 100000 m or not finite");

        // Closing takes both blocks back.
        driver.SetFreeze(6, false, Vector3.UnitY);
        driver.SetSwing(new(7, false, false, Vector3.UnitY, Vector3.UnitZ, 3, 0, 0, 0, .5f, 0, .2f, 0));
        bool written = view.ReadInt32(848) == 6 && view.ReadInt32(896) == 7;
        driver.Dispose();
        Check(written && view.ReadInt32(848) == 0 && view.ReadInt32(896) == 0, "Closing the channel writes epoch 0 into both blocks");
        view.Dispose();

        // An older driver (840 bytes): the 984-byte view opens on it too, only the version words say no; not one byte of the new blocks is written.
        using var olderShared = MotionChannel(840, 0, 0, out var olderName, out var older);
        using (var oldDriver = new RotationDriver(olderName))
        {
            oldDriver.Poll();
            bool refused = !oldDriver.SetFreeze(1, true, Vector3.UnitY) && !oldDriver.SetSwing(new(1, false, false, Vector3.UnitY, Vector3.UnitZ, 3, 0, 0, 0, .5f, 0, .2f, 0));
            oldDriver.StopFreeze(); oldDriver.StopSwing();
            Check(oldDriver.Ready && oldDriver.SupportsBand && !oldDriver.SupportsFreeze && !oldDriver.SupportsSwing && oldDriver.ViewSize == 984 && oldDriver.Outdated &&
                oldDriver.StateNote is { } note && note.Contains("older") && refused && oldDriver.ReadFreeze() == default && oldDriver.ReadSwing() == default && ZeroBlocks(older),
                "An 840-byte driver opens with the 984-byte view but has no freeze and no swing block: it is reported as older and nothing is written there");
        }
        older.Dispose();

        // A window: the refusals.
        using var oldStand = new FlightStandIn(840, 3, 4, 3);
        using var refusedWindow = new MainWindow(connectOnShow: false);
        refusedWindow.UseDriverForTest(oldStand.Driver);
        refusedWindow.Act(DashboardAction.GimmickToggle + Gimmicks.FreezePage);
        using var noDriver = new MainWindow(connectOnShow: false);
        noDriver.Act(DashboardAction.GimmickToggle + Gimmicks.FreezePage);
        Check(!refusedWindow.IsGimmickOn && refusedWindow.PanelStateNow.Status == "Freeze needs the updated driver. Restart SteamVR." &&
            !noDriver.IsGimmickOn && noDriver.PanelStateNow.Status == "Freeze needs the SteamVR driver.",
            "Freeze is refused with its own text on an old driver and without a driver");
    }

    private static void FreezeTicks(SmoothResetRig rig, int ticks, bool dashboard = false)
    {
        for (int i = 0; i < ticks; i++) rig.Tick(dashboard: dashboard);
    }

    /// <summary>The user walks in the real room by <paramref name="by"/> over 20 ticks, then stands for a few.</summary>
    private static void FreezeWalk(SmoothResetRig rig, Vector3 by, bool dashboard = false)
    {
        for (int i = 0; i < 20; i++)
        {
            rig.RawHead += by / 20;
            rig.Tick(dashboard: dashboard);
        }
        FreezeTicks(rig, 3, dashboard);
    }

    private static readonly DashboardAction FreezeToggle = DashboardAction.GimmickToggle + Gimmicks.FreezePage;

    private static void FreezeArmChecks()
    {
        static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < .001f;
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, Quaternion.Identity, Vector3.Zero))
        {
            var view = rig.Channel!.View;
            var window = rig.Window;
            FreezeTicks(rig, 2);
            bool idle = view.ReadInt32(848) == 0;
            window.Act(FreezeToggle);
            FreezeTicks(rig, 5);
            int epoch = view.ReadInt32(848);
            Check(idle && window.IsGimmickOn && window.PanelStateNow.Mode == TeleportMode.SpaceDrag && epoch != 0 && view.ReadInt32(852) == 0 &&
                Near(new(view.ReadSingle(856), view.ReadSingle(860), view.ReadSingle(864)), Vector3.UnitY) && view.ReadInt32(4) == 2 && rig.Channel.Driver.ReadFreeze().AckEpoch == epoch,
                "Freeze arms with a new epoch and the play space up, keeps the offset with command 2, and the driver acks it");

            var seen = rig.SeenHead;
            FreezeWalk(rig, new(.6f, .3f, -.4f));
            Check(Near(rig.SeenHead, seen + new Vector3(0, .3f, 0)) && Near(rig.Channel.Driver.ReadFreeze().Shift, new(.6f, 0, -.4f)) && view.ReadInt32(848) == epoch,
                "Walking while frozen leaves the head where it is in the play space; crouching and jumping pass through");

            window.Act(DashboardAction.FreezeHeight);
            FreezeTicks(rig, 2);
            bool switched = view.ReadInt32(848) == epoch && view.ReadInt32(852) == 1;
            seen = rig.SeenHead;
            FreezeWalk(rig, new(.1f, -.5f, 0));
            Check(switched && Near(rig.SeenHead, seen), "The Freeze height switch is written with the same epoch and pins the height too");
            window.Act(DashboardAction.FreezeHeight);
            FreezeTicks(rig, 2);
            Check(view.ReadInt32(852) == 0 && view.ReadInt32(848) == epoch, "Switching the height off again keeps the epoch");

            seen = rig.SeenHead;
            FreezeWalk(rig, new(-.3f, 0, .2f), dashboard: true);
            Check(!Near(rig.SeenHead, seen) && window.FreezeSwitchedOn && view.ReadInt32(848) == 0 && view.ReadInt32(4) != 0, "With the SteamVR dashboard open Freeze is paused (epoch 0, walking moves you) and stays switched on");
            FreezeTicks(rig, 3); // closed: armed again
            epoch = view.ReadInt32(848);

            seen = rig.SeenHead;
            var offset = rig.Translation;
            window.Act(FreezeToggle);
            FreezeTicks(rig, 3);
            bool stayed = view.ReadInt32(848) == 0 && !window.IsGimmickOn && window.PanelStateNow.Mode == TeleportMode.SpaceDrag3D && Near(rig.SeenHead, seen) && Near(rig.Translation, offset);
            FreezeWalk(rig, new(.3f, 0, 0));
            Check(stayed && Near(rig.SeenHead, seen + new Vector3(.3f, 0, 0)), "Off: epoch 0, nothing jumps, and from then on walking moves you again (the mode is back)");

            window.Act(FreezeToggle);
            FreezeTicks(rig, 3);
            bool again = view.ReadInt32(848) > epoch;
            window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
            bool bySwitch = !window.FreezeSwitchedOn && view.ReadInt32(848) == 0;
            window.Act(FreezeToggle);
            FreezeTicks(rig, 3);
            window.SelectMode(TeleportMode.Flight);
            Check(again && bySwitch && !window.FreezeSwitchedOn && view.ReadInt32(848) == 0, "Another gimmick and a mode choice turn Freeze off with epoch 0");
        }

        // No ack (the driver runs no pose): the same block is sent again after 500 ms; with an ack nothing is written again.
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            var view = rig.Channel!.View;
            rig.PosesRun = false;
            rig.Window.Act(FreezeToggle);
            FreezeTicks(rig, 1);
            int sequence = view.ReadInt32(844), epoch = view.ReadInt32(848);
            FreezeTicks(rig, 40); // 440 ms
            bool waited = view.ReadInt32(844) == sequence;
            FreezeTicks(rig, 10);
            bool sent = view.ReadInt32(844) == sequence + 2 && view.ReadInt32(848) == epoch;
            rig.PosesRun = true;
            FreezeTicks(rig, 3);
            sequence = view.ReadInt32(844);
            FreezeTicks(rig, 100);
            Check(epoch != 0 && waited && sent && view.ReadInt32(844) == sequence, "A block the driver does not ack for 500 ms is sent again with the same epoch; an acked one is not");
        }

        // A tilted offset is levelled first: nothing is armed while the level runs.
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, Quaternion.CreateFromAxisAngle(Vector3.UnitX, .3f), new Vector3(.2f, .4f, 0)))
        {
            var view = rig.Channel!.View;
            FreezeTicks(rig, 2);
            rig.Window.Act(FreezeToggle);
            FreezeTicks(rig, 30);
            bool waits = rig.Window.DriverLevellingNow && view.ReadInt32(848) == 0;
            FreezeTicks(rig, 100);
            Check(waits && !rig.Window.DriverLevellingNow && view.ReadInt32(848) != 0 && view.ReadInt32(4) == 2 && Math.Abs(rig.Rotation.X) < .001f,
                "A tilted offset is turned upright and folded first: Freeze arms after the level");
        }
    }

    private static void FreezeRearmChecks()
    {
        static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < .001f;
        using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero);
        var view = rig.Channel!.View;
        var window = rig.Window;
        var driver = rig.Channel.Driver;
        window.Act(FreezeToggle);
        FreezeTicks(rig, 3);
        FreezeWalk(rig, new(.5f, 0, .5f));
        int epoch = view.ReadInt32(848);
        bool shifted = !Near(rig.SeenHead, rig.RawHead);

        window.Act(DashboardAction.Reset);
        FreezeTicks(rig, 1);
        bool waits = view.ReadInt32(848) == epoch && view.ReadInt32(4) == 0;
        FreezeTicks(rig, 6);
        bool armed = view.ReadInt32(848) == epoch + 1 && view.ReadInt32(4) == 2 && Near(rig.SeenHead, rig.RawHead);
        var seen = rig.SeenHead;
        FreezeWalk(rig, new(.4f, 0, 0));
        Check(shifted && waits && armed && Near(rig.SeenHead, seen), "Reset while frozen: the driver sees the Reset first, then Freeze arms with a new epoch and pins you where your body stands");

        epoch = view.ReadInt32(848);
        int generation = driver.Generation;
        view.Write(524, Environment.TickCount - 10000);
        driver.PollNow();
        FreezeTicks(rig, 2);
        bool lost = !driver.Connected && window.FreezeSwitchedOn;
        view.Write(524, Environment.TickCount);
        driver.PollNow();
        bool cleared = view.ReadInt32(848) == 0;
        FreezeTicks(rig, 4);
        seen = rig.SeenHead;
        bool rearmed = driver.Generation == generation + 1 && view.ReadInt32(848) == epoch + 1;
        FreezeWalk(rig, new(0, 0, .3f));
        Check(lost && cleared && rearmed && Near(rig.SeenHead, seen), "A lost driver leaves Freeze on; the reopened channel is cleared and Freeze arms again with a new epoch");

        epoch = view.ReadInt32(848);
        view.Write(896, 5); // a swing block the Clear must take back too
        window.Act(DashboardAction.DebugClearPlaySpace);
        bool both = view.ReadInt32(848) == 0 && view.ReadInt32(896) == 0;
        FreezeTicks(rig, 8);
        Check(both && window.FreezeSwitchedOn && view.ReadInt32(848) == epoch + 1, "Clear play space takes both new blocks back; Freeze stays on and arms again");
    }

    private static void FreezeStillChecks()
    {
        // Without Freeze an offset that keeps moving holds the idle bob back; with Freeze the walk the driver takes off does the same to the offset but is no movement.
        float Highest(bool freeze)
        {
            using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, bobbing: true);
            if (freeze) rig.Window.Act(FreezeToggle);
            float highest = 0;
            for (int i = 0; i < 150; i++)
            {
                if (freeze) rig.RawHead.X += .006f;
                else rig.Translation.X -= .006f;
                rig.Tick();
                highest = Math.Max(highest, Math.Abs(rig.Space.Offset.Y));
            }
            return highest;
        }
        float moving = Highest(freeze: false), frozen = Highest(freeze: true);
        Check(moving == 0 && frozen > .01f, $"Walking while frozen does not count as movement: the idle bob starts (moving offset {moving:0.000} m, frozen walk {frozen:0.000} m)");
    }

    // Sitting down or standing up while Freeze pins the height is no movement: a big idle bob keeps its place across each stop.
    private static void FreezeBigBobChecks()
    {
        using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, bobbing: true);
        rig.Window.SetBobSettingsForTest(100, 40);
        rig.Window.Act(FreezeToggle);
        rig.Window.Act(DashboardAction.FreezeHeight);
        float low = 0, high = 0;
        void Watch()
        {
            float height = rig.Space.Offset.Y + rig.Channel!.Driver.ReadUnfrozenOffset().Translation.Y;
            (low, high) = (Math.Min(low, height), Math.Max(high, height));
        }
        int tops = 0;
        for (int visit = 0; visit < 5; visit++)
        {
            for (int i = 0; i < 1000 && !(i > 100 && MathF.Abs(rig.Window.HoverPhaseForTest - 2) < .05f); i++)
            {
                rig.Tick();
                Watch();
            }
            if (MathF.Abs(rig.Window.HoverPhaseForTest - 2) < .05f) tops++;
            for (int i = 0; i < 100; i++) // the dashboard: the bob stops, the user sits down or stands up
            {
                if (i < 20) rig.RawHead.Y += visit % 2 == 0 ? -.025f : .025f;
                rig.Tick(dashboard: true);
                Watch();
            }
        }
        Check(tops == 5 && high > .9f && high < 1.05f && low > -.05f,
            $"Freeze height with a 100 cm bob: sitting and standing in the dashboard does not move the bob's place (play space {low:0.00} .. {high:0.00} m)");
    }

    // The driver's 3D drag height leaves Freeze's share of the offset out (without SteamVR: the offset's own height).
    private static void FreezeDragHeightChecks()
    {
        using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero);
        rig.Window.Act(FreezeToggle);
        rig.Window.Act(DashboardAction.FreezeHeight);
        FreezeTicks(rig, 3);
        FreezeWalk(rig, new(0, -.5f, 0));
        float height = rig.Window.DriverDragHeightForTest;
        Check(MathF.Abs(rig.Translation.Y - .5f) < .001f && MathF.Abs(height) < .001f,
            $"Crouching while Freeze pins the height does not lift the driver's drag height (offset {rig.Translation.Y:0.000} m, drag height {height:0.000} m)");
    }

    // The previous driver (840 bytes, no freeze or swing version) under this app: the older motions work, the new gimmicks refuse, and not one byte of the new blocks is written.
    private static void FreezeOldDriverChecks()
    {
        using (var rig = BandRig(channelBytes: 840))
        {
            rig.Window.AssumeDriverReady(null); // the channel's own answer, not the test's
            using var mapping = MemoryMappedFile.OpenExisting(rig.Channel!.Driver.Channel);
            using var whole = mapping.CreateViewAccessor(0, 984);
            BandOn(rig);
            BandTicks(rig, 4);
            BandDrag(rig, new Vector3(1, 0, 0), .5);
            bool away = !BandAtAnchor(rig, .3f);
            BandSeconds(rig, 8);
            bool back = BandAtAnchor(rig, .01f, .5);
            rig.Window.Act(FreezeToggle);
            bool freeze = !rig.Window.FreezeSwitchedOn && rig.Window.PanelStateNow.Status == "Freeze needs the updated driver. Restart SteamVR.";
            rig.Window.Act(SwingToggle);
            bool swing = !rig.Window.SwingSwitchedOn && rig.Window.PanelStateNow.Status == "Swing needs the updated driver. Restart SteamVR.";
            BandOn(rig); // off
            BandTicks(rig, 4);
            Check(rig.Channel.Driver.SupportsBand && !rig.Channel.Driver.SupportsFreeze && away && back && freeze && swing && !rig.Window.IsGimmickOn && ZeroBlocks(whole),
                $"Old driver: Rubber Band pulls back (away {away}, back {back}), Freeze and Swing refuse ({freeze}, {swing}), nothing past byte 840");
        }

        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, channelBytes: 840))
        {
            rig.Window.AssumeDriverReady(null);
            using var mapping = MemoryMappedFile.OpenExisting(rig.Channel!.Driver.Channel);
            using var whole = mapping.CreateViewAccessor(0, 984);
            rig.Tick();
            var run = SmoothFly(rig);
            Check(run is not null && SmoothAtStart(rig) && ZeroBlocks(whole), $"Old driver: a Smooth Reset flies and lands at the start, nothing past byte 840 (flew {run is not null})");
        }
    }

    private static void FreezeUiChecks()
    {
        int page = Gimmicks.FreezePage;
        var gimmick = Gimmicks.All[page];
        Check(page == 4 && gimmick.Name == "Freeze" && gimmick.Toggle == WristToggle.Freeze && gimmick.WristLabel == "Freeze" && gimmick.StandInMode == TeleportMode.SpaceDrag &&
            gimmick.OnText == "Freeze on. Walking in your room no longer moves you." && gimmick.OffText == "Freeze off." && Gimmicks.Pages[page] == gimmick && Gimmicks.IsGimmickToggle(WristToggle.Freeze),
            "Freeze is the fifth gimmick (after Direct Walk), with its name, wrist label, stand-in mode and texts");

        using var window = new MainWindow(connectOnShow: false);
        window.ApplySavedForTest(new AppSettings { KeepSpaceDragActive = true });
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + Gimmicks.SpidermanPage);
        bool surfacePage = window.PageDragNow;
        window.Act(DashboardAction.GimmickItem + page);
        Check(surfacePage && !window.PageDragNow, "With Keep Space Drag active the Freeze page is no surface page: the selected mode keeps working there");

        var shown = window.PanelStateNow;
        var rows = DashboardPanel.GimmickRows(shown);
        Check(shown.Gimmick == page && !shown.FreezeHeight && rows.Count == 2 && rows[0] is { Label: "Freeze height", On: false, Action: DashboardAction.FreezeHeight } &&
            ClickCentreGives(shown, DashboardAction.FreezeHeight) && !HasTarget(shown, FreezeToggle),
            "The Freeze page has two switch rows, Freeze height first, off by default, and no button that turns the gimmick on");
        window.Act(DashboardAction.FreezeHeight);
        var on = window.PanelStateNow;
        Check(on.FreezeHeight && window.SettingsNow.FreezeHeight && DashboardPanel.GimmickRows(on)[0].On, "A click switches Freeze height on, in the panel and in the settings");
        DashboardPanel.TextOverflows.Clear();
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            DashboardPanel.DrawFreezePage(graphics, on);
        var fit = DashboardPanel.GimmickPageFit(on);
        Check(DashboardPanel.TextOverflows.Count == 0 && fit.Bottom <= DashboardPanel.GimmickPageBottom && !fit.HintInSidebar,
            $"The Freeze page's texts fit (bottom {fit.Bottom}): " + string.Join("; ", DashboardPanel.TextOverflows.Distinct()));

        var panel = new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true);
        Check(!new AppSettings().FreezeHeight && !AppSettings.FreshDefaults.FreezeHeight && !panel.FreezeHeight, "Freeze height is off in new settings, a fresh install and the panel state");
        string path = Path.Combine(Path.GetTempPath(), $"ovr-freeze-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            file.Save(new AppSettings { FreezeHeight = true });
            var saved = file.Load();
            using var started = new MainWindow(connectOnShow: false);
            started.ApplySavedForTest(saved);
            bool roundTrip = saved.FreezeHeight && started.PanelStateNow.FreezeHeight && started.SettingsNow.FreezeHeight && !started.FreezeSwitchedOn;
            File.WriteAllText(path, "{}");
            Check(roundTrip && !file.Load().FreezeHeight, "Freeze height survives a reload (the gimmick itself starts off); a file without the key loads it off");
        }
        finally { try { File.Delete(path); } catch (IOException) { } }

        using var wrist = new MainWindow(connectOnShow: false);
        wrist.AssumeDriverReady(true);
        wrist.SetWristGrid(4, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:Freeze", "toggle:Swing"]);
        var entry = wrist.WristLayoutNow.Entries.First(item => item.Toggle == WristToggle.Freeze);
        wrist.ActivateWrist(entry);
        bool lit = wrist.FreezeSwitchedOn && wrist.WristToggles().IsOn(WristToggle.Freeze) && !wrist.WristToggles().IsOn(WristToggle.Swing);
        wrist.ActivateWrist(entry);
        int at = Array.FindIndex(WristMenu.Toggles, item => item.Toggle == WristToggle.Freeze);
        Check(lit && !wrist.IsGimmickOn && !wrist.WristToggles().IsOn(WristToggle.Freeze) && entry.Label == "Freeze" && at > 0 && WristMenu.Toggles[at - 1].Toggle == WristToggle.DirectWalk &&
            WristMenu.Toggles[at + 1].Toggle == WristToggle.Swing && WristMenu.Toggles[at + 2].Toggle == WristToggle.NextWall && WristEntry.ForToggle(at).Key == "toggle:Freeze" &&
            !WristLayout.DefaultSlots().Contains("toggle:Freeze") && (int)WristToggle.Freeze == 17 && (int)WristToggle.Swing == 18,
            "The wrist's Freeze button turns the gimmick on and off; it is optional, listed after Direct walk and saved as toggle:Freeze");
    }
}
