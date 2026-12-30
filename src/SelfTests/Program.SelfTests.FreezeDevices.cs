// Self-tests: Freeze trackers, the dashboard pause and no Space Drag under Freeze (part of TestFreeze): device words of the freeze block, the tracker mask, the debug line, the page, the settings, the Info text.
using System.Numerics;

internal static partial class Program
{
    private static void FreezeDeviceChecks()
    {
        FreezeDeviceChannelChecks();
        FreezeTrackerGlueChecks();
        FreezeDashboardChecks();
        FreezeNoDragChecks();
        FreezeTrackerPageChecks();
    }

    private static void FreezeDeviceChannelChecks()
    {
        ulong bits = 1UL | 1UL << 1 | 1UL << 31 | 1UL << 32 | 1UL << 63;
        using (var shared = MotionChannel(984, 3, 1, out var name, out var view))
        {
            view.Write(884, 55);
            using var driver = new RotationDriver(name);
            driver.Poll();
            bool cleared = view.ReadInt32(884) == 0;
            int sequence = view.ReadInt32(844);
            bool set = driver.SetFreeze(3, false, Vector3.UnitY, bits);
            bool low = view.ReadInt32(852) == unchecked((int)0x80000002u), high = view.ReadInt32(884) == unchecked((int)0x80000001u);
            bool height = driver.SetFreeze(3, true, Vector3.UnitY, bits) && view.ReadInt32(852) == unchecked((int)0x80000003u);
            Check(driver.SupportsFreezeDevices && !driver.Outdated && cleared && set && low && high && height && view.ReadInt32(844) == sequence + 4,
                "SetFreeze puts devices 1 and 31 in the flags, 32 and 63 in the word at 884, inside the sequence pair; bit 0 is never a device");
            driver.StopFreeze();
            Check(view.ReadInt32(852) == 0 && view.ReadInt32(884) == 0, "StopFreeze clears both device words");
            driver.SetFreeze(4, false, Vector3.UnitY, bits);
            driver.Dispose();
            Check(view.ReadInt32(884) == 0, "Closing the channel clears the high device word");
            view.Dispose();
        }

        using var olderShared = MotionChannel(984, 2, 1, out var olderName, out var older);
        using var oldDriver = new RotationDriver(olderName);
        oldDriver.Poll();
        bool written = oldDriver.SetFreeze(3, true, Vector3.UnitY, bits);
        Check(oldDriver.SupportsFreeze && !oldDriver.SupportsFreezeDevices && oldDriver.Outdated && written && older.ReadInt32(852) == 1 && older.ReadInt32(884) == 0,
            "A freeze version 2 driver is older than the app: the height flag is written, the device bits are zeros");
        older.Dispose();
    }

    private static ulong FreezeHeld(SmoothResetRig rig) => (uint)rig.Channel!.View.ReadInt32(852) & ~1u | (ulong)(uint)rig.Channel.View.ReadInt32(884) << 32;

    private static void FreezeTrackerGlueChecks()
    {
        const ulong trackers = 1UL << 3 | 1UL << 40;
        Check(OpenVr.TrackerMask(_ => 2) == 0 && OpenVr.TrackerMask(_ => 3) == ~1UL, "The tracker mask takes class 3 only, never a controller and never the headset");
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            var view = rig.Channel!.View;
            var window = rig.Window;
            uint added = 0;
            int reads = 0;
            window.DeviceClassForTest = index =>
            {
                if (index == 1) reads++;
                return index is 1 or 33 ? 2 : index is 3 or 40 || index == added ? 3 : 0;
            };
            window.Act(FreezeToggle);
            FreezeTicks(rig, 3);
            int epoch = view.ReadInt32(848);
            bool none = epoch != 0 && FreezeHeld(rig) == 0 && reads == 0;
            window.Act(DashboardAction.FreezeTrackers);
            FreezeTicks(rig, 1);
            Check(none && FreezeHeld(rig) == trackers && reads == 1 && view.ReadInt32(848) == epoch, "The switch holds the trackers at once with the same epoch; controllers are never in the mask");

            // A new tracker is picked up by the next timed read, not before.
            added = 5;
            FreezeTicks(rig, 10);
            bool waits = FreezeHeld(rig) == trackers && reads == 1;
            FreezeTicks(rig, 50);
            Check(waits && FreezeHeld(rig) == (trackers | 1UL << 5) && view.ReadInt32(848) == epoch, "A changed device set is written within 500 ms with the same epoch");

            string line = window.SystemInfoForTest().Split('\n').First(text => text.StartsWith("Freeze: ")).Trim();
            Check(line.EndsWith($"trackers True, held devices 0x{trackers | 1UL << 5:X}, driver holds devices True, paused by dashboard False"), "The debug report's Freeze line names the switch and the held devices: " + line);
            window.SetDashboardVisibleSourceForTest(() => true);
            line = window.SystemInfoForTest().Split('\n').First(text => text.StartsWith("Freeze: ")).Trim();
            window.SetDashboardVisibleSourceForTest(null);
            Check(line.Contains("running False,") && line.EndsWith("paused by dashboard True"), "The debug report says when the dashboard pauses Freeze: " + line);

            window.Act(DashboardAction.FreezeTrackers);
            FreezeTicks(rig, 1);
            bool released = FreezeHeld(rig) == 0 && view.ReadInt32(848) == epoch;
            window.Act(FreezeToggle);
            Check(released && FreezeHeld(rig) == 0 && view.ReadInt32(848) == 0, "Switch off and Freeze off hold nothing");
        }

        // A version 2 driver: nothing is held and no device class is read; Freeze itself runs.
        using var older = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero);
        older.Channel!.View.Write(840, 2);
        int asked = 0;
        older.Window.DeviceClassForTest = _ => { asked++; return 3; };
        older.Window.Act(DashboardAction.FreezeTrackers);
        older.Window.Act(FreezeToggle);
        FreezeTicks(older, 60);
        Check(older.Window.FreezeSwitchedOn && older.Channel.View.ReadInt32(848) != 0 && FreezeHeld(older) == 0 && asked == 0,
            "With a freeze version 2 driver the switch holds nothing and reads no device; Freeze runs");
    }

    private static void FreezeDashboardChecks()
    {
        using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero);
        var view = rig.Channel!.View;
        var window = rig.Window;
        window.DeviceClassForTest = index => index == 3 ? 3 : 0;
        window.Act(DashboardAction.FreezeTrackers);
        window.Act(FreezeToggle);
        FreezeTicks(rig, 3);
        int epoch = view.ReadInt32(848);
        FreezeTicks(rig, 1, dashboard: true);
        bool paused = epoch != 0 && view.ReadInt32(848) == 0 && FreezeHeld(rig) == 0 && window.FreezeSwitchedOn && window.WristToggles().IsOn(WristToggle.Freeze);
        int sequence = view.ReadInt32(844);
        FreezeTicks(rig, 100, dashboard: true);
        Check(paused && view.ReadInt32(844) == sequence, "The open dashboard writes epoch 0 once and holds nothing; Freeze stays switched on");
        FreezeTicks(rig, 3);
        Check(view.ReadInt32(848) != 0 && view.ReadInt32(848) != epoch && FreezeHeld(rig) == 1UL << 3, "Closing the dashboard arms with a new epoch and holds the trackers again");
    }

    private static void FreezeNoDragChecks()
    {
        using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero);
        var window = rig.Window;
        var hand = new Vector3(.2f, 1.1f, -.4f);
        window.DragPosesForTest = (_, _) => new() { Matrix = new Matrix34(1, 0, 0, hand.X, 0, 1, 0, hand.Y, 0, 0, 1, hand.Z), TrackingResult = 200, Valid = 1, Connected = 1 };
        var held = new DigitalAction { Active = 1, Pressed = 1, Origin = 5 };

        // Presses (first tick) or keeps holding while the hand moves 20 cm; returns how far the play space moved.
        float Drag(bool press)
        {
            var before = rig.Space.Offset; // the drag moves the app's play space
            if (press) rig.Tick(new DigitalAction { Active = 1, Pressed = 1, Changed = 1, Origin = 5 });
            for (int i = 0; i < 20; i++)
            {
                hand.X += .01f;
                rig.Tick(held);
            }
            return Vector3.Distance(before, rig.Space.Offset);
        }
        void Release()
        {
            rig.Tick(new DigitalAction { Active = 1, Changed = 1 });
            FreezeTicks(rig, 100);
        }

        window.Act(FreezeToggle);
        FreezeTicks(rig, 3);
        float frozen = Drag(press: true);
        string status = window.PanelStateNow.Status;
        var rest = rig.Space.Offset;
        Release();
        Check(frozen < .001f && Vector3.Distance(rest, rig.Space.Offset) < .001f && status == "Freeze is on. Space Drag is off.", $"Freeze on: a drag does not move the play space ({frozen:0.000} m, \"{status}\")");

        window.Act(FreezeToggle);
        FreezeTicks(rig, 3);
        float free = Drag(press: true);
        Check(free > .1f, $"Freeze off: Space Drag moves the play space as before ({free:0.000} m)");
        window.Act(FreezeToggle); // switched on in the middle of the drag
        rest = rig.Space.Offset;
        float running = Drag(press: false);
        Release();
        Check(running < .001f && Vector3.Distance(rest, rig.Space.Offset) < .001f, $"Switching Freeze on cancels a running drag, without momentum ({running:0.000} m)");
    }

    private static void FreezeTrackerPageChecks()
    {
        using var window = new MainWindow(connectOnShow: false);
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + Gimmicks.FreezePage);
        var shown = window.PanelStateNow;
        var rows = DashboardPanel.GimmickRows(shown);
        Check(rows.Count == 2 && rows[1] is { Label: "Freeze trackers", On: false, Action: DashboardAction.FreezeTrackers } && ClickCentreGives(shown, DashboardAction.FreezeTrackers),
            "The Freeze page has the switch row Freeze trackers, off by default, and none for controllers");
        window.Act(DashboardAction.FreezeTrackers);
        var on = window.PanelStateNow;
        Check(on.FreezeTrackers && window.SettingsNow.FreezeTrackers, "A click switches it on, in the panel and in the settings");
        DashboardPanel.TextOverflows.Clear();
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            DashboardPanel.DrawFreezePage(graphics, on);
        Check(DashboardPanel.TextOverflows.Count == 0 && DashboardPanel.GimmickPageFit(on).Bottom <= DashboardPanel.GimmickPageBottom,
            "The Freeze page's texts fit with the switch on: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct()));

        var panel = new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true);
        Check(!new AppSettings().FreezeTrackers && !AppSettings.FreshDefaults.FreezeTrackers && !panel.FreezeTrackers, "Freeze trackers is off in new settings, a fresh install and the panel state");
        string path = Path.Combine(Path.GetTempPath(), $"ovr-freeze-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            file.Save(window.SettingsNow);
            using var started = new MainWindow(connectOnShow: false);
            started.ApplySavedForTest(file.Load());
            bool roundTrip = started.PanelStateNow.FreezeTrackers;
            File.WriteAllText(path, "{}");
            Check(roundTrip && !file.Load().FreezeTrackers, "Freeze trackers survives a reload; a file without the key loads it off");
        }
        finally { try { File.Delete(path); } catch (IOException) { } }

        var gimmicks = InfoPages.Topics.First(topic => topic.Title == "Gimmicks");
        Check(gimmicks.Paragraphs.Any(p => p.StartsWith("Freeze keeps your headset") && p.Contains("Space Drag is off while Freeze is on.") && p.Contains("pauses while the SteamVR dashboard is open") &&
            p.Contains("Freeze trackers holds your trackers' place too.") && !p.Contains("controllers")), "The Info page tells about Freeze trackers, the dashboard pause and Space Drag");
    }
}
