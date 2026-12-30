// Self-tests: Swing's scaffolding (topic TestSwingPage): the swing block's interop, the registry, the page and its steppers, the action numbers, the settings, and the skeleton's on / off.
using System.Numerics;

internal static partial class Program
{
    private static void TestSwingPage()
    {
        SwingBlockChecks();
        SwingPageChecks();
        SwingSettingsChecks();
        SwingOnOffChecks();
    }

    private static void SwingBlockChecks()
    {
        using var shared = MotionChannel(984, 3, 1, out var name, out var view);
        using var driver = new RotationDriver(name);
        driver.Poll();
        float F(int at) => view.ReadSingle(at);
        int sequence = view.ReadInt32(892);
        var block = new RotationDriver.SwingBlock(7, true, true, new(1, 2, 3), new(0, 0, 2), 3.27f, .03f, 1.5f, 20, .4f, 5, .35f, 9);
        Check(driver.SetSwing(block) && view.ReadInt32(892) == sequence + 2 && view.ReadInt32(896) == 7 && view.ReadInt32(900) == 3 && F(904) == 1 && F(908) == 2 && F(912) == 3 &&
            F(916) == 0 && F(920) == 0 && F(924) == 1 && F(928) == 3.27f && F(932) == .03f && F(936) == 1.5f && F(940) == 20 && F(944) == .4f && view.ReadInt32(948) == 5 && F(952) == .35f && view.ReadInt32(956) == 9 &&
            view.ReadInt32(960) == 0 && view.ReadInt32(964) == 0,
            "SetSwing writes every app field of the swing block at its offset inside the sequence pair, with the axis made a unit vector");
        bool settle = driver.SetSwing(block with { Pause = false }) && view.ReadInt32(900) == 1;
        bool pause = driver.SetSwing(block with { Settle = false }) && view.ReadInt32(900) == 2;
        Check(settle && pause, "The flags are bit 0 settle and bit 1 pause");
        Check(driver.SetSwing(block with { Omega2 = 5000, Drag = -1, Brake = 99, BrakeFriction = 999, BrakeZone = 0, PushRate = 99 }) &&
            F(928) == 1000 && F(932) == 0 && F(936) == 50 && F(940) == 200 && F(944) == .01f && F(952) == 50,
            "SetSwing clamps every number into the driver's range");
        sequence = view.ReadInt32(892);
        Check(!driver.SetSwing(block with { Epoch = 0 }) && !driver.SetSwing(block with { Axis = Vector3.Zero }) && !driver.SetSwing(block with { Point = new(float.NaN, 0, 0) }) &&
            !driver.SetSwing(block with { Point = new(0, 200000, 0) }) && !driver.SetSwing(block with { Omega2 = float.NaN }) && !driver.SetSwing(block with { PushRate = float.PositiveInfinity }) &&
            view.ReadInt32(892) == sequence, "SetSwing writes nothing for epoch 0, no axis, a bad point or a value that is not finite");
        driver.StopSwing();
        bool zero = true;
        for (int at = 896; at < 960; at += 4) zero &= view.ReadInt32(at) == 0;
        Check(zero && view.ReadInt32(892) == sequence + 2, "StopSwing writes epoch 0 and zeros inside the sequence pair");

        view.Write(960, 7); view.Write(964, 1); view.Write(968, .5f); view.Write(972, -.25f);
        view.Write(60, 2);
        var read = driver.ReadSwing();
        view.Write(60, 3); view.Write(964, 4);
        Check(read == (7, 1, .5f, -.25f) && driver.ReadSwing() == read, "ReadSwing gives ack, state, angle and rate of one publish, the last good copy while one is being written");

        // A state, angle or rate the driver cannot have is not believed: the last good copy stays; the limits themselves are.
        view.Write(60, 4);
        string wrong = "";
        void Refused(int state, float angle, float rate)
        {
            view.Write(960, 8); view.Write(964, state); view.Write(968, angle); view.Write(972, rate);
            if (driver.ReadSwing() != read) wrong += $" ({state}, {angle}, {rate})";
        }
        foreach (int state in new[] { -1, 5, int.MinValue, int.MaxValue }) Refused(state, .5f, 1);
        foreach (float angle in new[] { 1000100f, -1000100f, float.NaN, float.PositiveInfinity }) Refused(1, angle, 1);
        foreach (float rate in new[] { 21.1f, -21.1f, 1e30f, float.NaN, float.NegativeInfinity }) Refused(1, .5f, rate);
        view.Write(964, 4); view.Write(968, -1000000f); view.Write(972, 21f);
        Check(wrong == "" && driver.ReadSwing() == (8, 4, -1000000f, 21f), "ReadSwing keeps the last good copy for a state outside 0..4, an angle beyond 1000000 rad or a rate beyond 21 rad/s; believed:" + wrong);
        view.Dispose();
    }

    private static readonly DashboardAction[] SwingSteps =
        [DashboardAction.SwingPivotDown, DashboardAction.SwingPivotUp, DashboardAction.SwingBoostDown, DashboardAction.SwingBoostUp, DashboardAction.SwingBrakeDown, DashboardAction.SwingBrakeUp];

    private static void SwingPageChecks()
    {
        int page = Gimmicks.SwingPage;
        var gimmick = Gimmicks.All[page];
        Check(page == 5 && page == Gimmicks.All.Length - 1 && gimmick.Name == "Swing" && gimmick.Toggle == WristToggle.Swing && gimmick.WristLabel == "Swing" && gimmick.StandInMode == TeleportMode.SpaceDrag &&
            gimmick.OffText == "Swing off." && Gimmicks.Pages.Length == 10 && Gimmicks.Pages.Length == DashboardPanel.MaxGimmicks &&
            Gimmicks.FreezePage == 4 && Gimmicks.BobbingPage == 6 && Gimmicks.SmoothResetPage == 7 && Gimmicks.ResetOffsetPage == 8 && Gimmicks.SnapRollPage == 9,
            "Swing is the sixth gimmick; the list holds ten pages, exactly MaxGimmicks");

        Check(SwingSteps.Select(action => (int)action).SequenceEqual(Enumerable.Range(2428, 6)) && (int)DashboardAction.FreezeHeight == 2427 &&
            SwingSteps.All(action => MainWindow.IsStepAction(action) && MainWindow.IsSwingStep(action)) && !MainWindow.IsStepAction(DashboardAction.FreezeHeight) && !MainWindow.IsSwingStep(DashboardAction.FreezeHeight),
            "Freeze's and Swing's actions are 2427..2433; the six Swing steppers are step actions, the switch is not");

        using var window = new MainWindow(connectOnShow: false);
        window.ApplySavedForTest(new AppSettings { KeepSpaceDragActive = true });
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + page);
        var shown = window.PanelStateNow;
        var rows = DashboardPanel.GimmickRows(shown);
        Check(!window.PageDragNow && shown.Gimmick == page && rows.Select(row => (row.Label, row.Value, row.Action, row.Up)).SequenceEqual([
                ("Pivot height (cm)", "300", SwingSteps[0], SwingSteps[1]), ("Boost strength (%)", "100", SwingSteps[2], SwingSteps[3]), ("Brake strength (%)", "50", SwingSteps[4], SwingSteps[5]),
                ("Direction from", "Center|Headset", DashboardAction.SwingFromCenter, DashboardAction.None), ("Kick to push", "", DashboardAction.SwingKick, DashboardAction.None)]) &&
            SwingSteps.All(action => ClickCentreGives(shown, action)) && !HasTarget(shown, DashboardAction.GimmickToggle + page),
            "The Swing page has the three steppers with their defaults, Direction from and Kick to push, every stepper answers a click, no button turns the gimmick on, and it is no surface page");
        SwingDirectionRowChecks(window, shown);
        var last = TargetOf(shown, DashboardAction.GimmickItem + Gimmicks.SnapRollPage);
        DashboardPanel.TextOverflows.Clear();
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            DashboardPanel.DrawSwingPage(graphics, shown with { SwingPivotCm = 2000, SwingBoostPercent = 300, SwingBrakePercent = 100 });
        var fit = DashboardPanel.GimmickPageFit(shown);
        Check(DashboardPanel.TextOverflows.Count == 0 && fit.Bottom <= DashboardPanel.GimmickPageBottom && !fit.HintInSidebar && last.Bottom <= 704,
            $"The Swing page's texts fit (bottom {fit.Bottom}) and ten sidebar items fit (last ends at {last.Bottom}): " + string.Join("; ", DashboardPanel.TextOverflows.Distinct()));

        (int Pivot, int Boost, int Brake) Now() => (window.SettingsNow.SwingPivotCm, window.SettingsNow.SwingBoostPercent, window.SettingsNow.SwingBrakePercent);
        window.Act(SwingSteps[1]); window.Act(SwingSteps[3]); window.Act(SwingSteps[5]);
        bool up = Now() == (310, 110, 55) && window.PanelStateNow is { SwingPivotCm: 310, SwingBoostPercent: 110, SwingBrakePercent: 55 };
        window.Act(SwingSteps[0]); window.Act(SwingSteps[2]); window.Act(SwingSteps[4]);
        bool down = Now() == (300, 100, 50);
        for (int i = 0; i < 200; i++) { window.Act(SwingSteps[0]); window.Act(SwingSteps[2]); window.Act(SwingSteps[4]); }
        bool low = Now() == (200, 10, 0);
        for (int i = 0; i < 200; i++) { window.Act(SwingSteps[1]); window.Act(SwingSteps[3]); window.Act(SwingSteps[5]); }
        bool high = Now() == (2000, 300, 100);
        window.ResetStepper(SwingSteps[0]); window.ResetStepper(SwingSteps[2]); window.ResetStepper(SwingSteps[4]);
        Check(up && down && low && high && Now() == (300, 100, 50), "The steppers step by 10 cm, 10 % and 5 %, stop at 200..2000, 10..300 and 0..100, and the triple press gives the defaults back");
        bool repeats = SwingSteps.All(window.RepeatAllowedNow);
        window.Act(DashboardAction.GimmickItem + Gimmicks.BobbingPage);
        Check(repeats && !SwingSteps.Any(window.RepeatAllowedNow), "Holding a Swing stepper repeats on its page only");
    }

    /// <summary>The Direction from row in both states, its chips, hints and fit, and the press with its save. Leaves Headset picked.</summary>
    private static void SwingDirectionRowChecks(MainWindow window, PanelState headset)
    {
        var center = headset with { SwingFromCenter = true };
        PanelRow head = DashboardPanel.GimmickRows(headset)[3], middle = DashboardPanel.GimmickRows(center)[3];
        DashboardAction Click(PanelState state, PanelRow row, int chip) => DashboardPanel.HitTest(Centre(row.Chip(chip)), state);
        Check((int)DashboardAction.SwingFromCenter == 2434 && Enum.GetValues<DashboardAction>().Count(action => (int)action == 2434) == 1 &&
            head.Kind == RowKind.Segment && head.Label == "Direction from" && head is { On: true, PickedChip: 1, Enabled: true } && middle is { On: false, PickedChip: 0, Enabled: true } &&
            Click(headset, head, 0) == DashboardAction.SwingFromCenter && Click(center, middle, 1) == DashboardAction.SwingFromCenter && Click(headset, head, 1) == DashboardAction.None && Click(center, middle, 0) == DashboardAction.None,
            "Direction from is Center | Headset: Headset is picked by default, the chip that is not picked answers with the action (2434, its own number)");
        Check(DashboardPanel.GimmickHintText(headset).Contains("Swings toward where you look when you turn it on.") && DashboardPanel.GimmickHintText(center).Contains("Swings along the play space, not where you look.") &&
            !DashboardPanel.GimmickHintText(center).Contains("Swings toward"), "Direction from's hint says which way the swing goes");
        DashboardPanel.TextOverflows.Clear();
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            DashboardPanel.DrawSwingPage(graphics, center);
        var fit = DashboardPanel.GimmickPageFit(center);
        Check(DashboardPanel.TextOverflows.Count == 0 && fit.Bottom <= DashboardPanel.GimmickPageBottom && !fit.HintInSidebar,
            $"The Swing page fits with Center picked (bottom {fit.Bottom}): " + string.Join("; ", DashboardPanel.TextOverflows.Distinct()));

        string path = Path.Combine(Path.GetTempPath(), $"ovr-swing-from-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            window.UseSettingsFileForTest(file);
            window.ClearSaveScheduleForTest();
            window.Act(DashboardAction.SwingFromCenter);
            bool on = window.SettingsNow.SwingFromCenter && window.PanelStateNow.SwingFromCenter && window.SaveScheduledNow;
            window.SaveScheduledSettingsForTest();
            bool saved = file.Load().SwingFromCenter;
            window.Act(DashboardAction.SwingFromCenter);
            bool off = !window.SettingsNow.SwingFromCenter && !window.PanelStateNow.SwingFromCenter && window.SaveScheduledNow;
            window.SaveScheduledSettingsForTest();
            Check(on && saved && off && !file.Load().SwingFromCenter, $"A press flips Direction from and saves it, and back (on {on}, saved {saved}, off {off})");
        }
        finally
        {
            window.UseSettingsFileForTest(null!);
            try { File.Delete(path); } catch (IOException) { }
        }
    }

    private static void SwingSettingsChecks()
    {
        var panel = new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true);
        Check(new AppSettings() is { SwingPivotCm: 300, SwingBoostPercent: 100, SwingBrakePercent: 50 } && AppSettings.FreshDefaults is { SwingPivotCm: 300, SwingBoostPercent: 100, SwingBrakePercent: 50 } &&
            panel is { SwingPivotCm: 300, SwingBoostPercent: 100, SwingBrakePercent: 50 }, "Swing's defaults (300 cm, 100 %, 50 %) are the same in new settings, a fresh install and the panel state");
        using (var fresh = new MainWindow(connectOnShow: false))
            Check(fresh.SettingsNow is { SwingPivotCm: 300, SwingBoostPercent: 100, SwingBrakePercent: 50 }, "A new window starts with Swing's defaults in its own fields");

        AppSettings Loaded(AppSettings from)
        {
            using var started = new MainWindow(connectOnShow: false);
            started.ApplySavedForTest(from);
            return started.SettingsNow;
        }
        Check(Loaded(new AppSettings { SwingPivotCm = 5, SwingBoostPercent = 0, SwingBrakePercent = -5 }) is { SwingPivotCm: 200, SwingBoostPercent: 10, SwingBrakePercent: 0 } &&
            Loaded(new AppSettings { SwingPivotCm = 99999, SwingBoostPercent = 999, SwingBrakePercent = 500 }) is { SwingPivotCm: 2000, SwingBoostPercent: 300, SwingBrakePercent: 100 },
            "The window clamps Swing's saved values");
        string path = Path.Combine(Path.GetTempPath(), $"ovr-swing-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            file.Save(new AppSettings { SwingPivotCm = 450, SwingBoostPercent = 150, SwingBrakePercent = 0 });
            bool roundTrip = file.Load() is { SwingPivotCm: 450, SwingBoostPercent: 150, SwingBrakePercent: 0 } && Loaded(file.Load()) is { SwingPivotCm: 450, SwingBoostPercent: 150, SwingBrakePercent: 0 };
            File.WriteAllText(path, "{\"SwingPivotCm\": 5, \"SwingBoostPercent\": 999, \"SwingBrakePercent\": -1}");
            bool clamped = file.Load() is { SwingPivotCm: 200, SwingBoostPercent: 300, SwingBrakePercent: 0 };
            File.WriteAllText(path, "{}");
            Check(roundTrip && clamped && file.Load() is { SwingPivotCm: 300, SwingBoostPercent: 100, SwingBrakePercent: 50 },
                "Swing's settings survive a reload, are clamped when the file is read, and a file without the keys gets the defaults");
            file.Save(new AppSettings { SwingFromCenter = true });
            bool center = file.Load().SwingFromCenter && Loaded(file.Load()) is { SwingFromCenter: true };
            File.WriteAllText(path, "{\"SwingPivotCm\": 450, \"SwingBoostPercent\": 150, \"SwingBrakePercent\": 0}"); // written before the choice
            var old = file.Load();
            Check(!new AppSettings().SwingFromCenter && !AppSettings.FreshDefaults.SwingFromCenter && !panel.SwingFromCenter && center && !old.SwingFromCenter && Loaded(old) is { SwingFromCenter: false, SwingPivotCm: 450 },
                "Direction from is Headset by default, Center survives a reload, and a file without the key gives Headset");
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
    }

    private static void SwingOnOffChecks()
    {
        var toggle = DashboardAction.GimmickToggle + Gimmicks.SwingPage;
        using var stand = new FlightStandIn(984, 3, 4, 3, 2, 1);
        using var window = new MainWindow(connectOnShow: false);
        window.UseDriverForTest(stand.Driver);
        window.SetWristGrid(4, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:Swing", "toggle:Freeze"]);
        var entry = window.WristLayoutNow.Entries.First(item => item.Toggle == WristToggle.Swing);
        window.ActivateWrist(entry);
        bool on = window.SwingSwitchedOn && window.IsGimmickOn && window.WristToggles().IsOn(WristToggle.Swing) && window.PanelStateNow.Mode == TeleportMode.SpaceDrag;
        stand.View.Write(896, 5); // a running swing epoch
        window.ActivateWrist(entry);
        Check(on && !window.SwingSwitchedOn && !window.IsGimmickOn && stand.View.ReadInt32(896) == 0, "The wrist's Swing button turns the gimmick on and off; off writes epoch 0");

        window.Act(toggle);
        stand.View.Write(896, 5);
        window.Act(DashboardAction.GimmickToggle + Gimmicks.FreezePage);
        bool toFreeze = !window.SwingSwitchedOn && window.FreezeSwitchedOn && stand.View.ReadInt32(896) == 0;
        window.Act(toggle);
        stand.View.Write(896, 5);
        window.SelectMode(TeleportMode.Flight);
        Check(toFreeze && !window.FreezeSwitchedOn && !window.IsGimmickOn && stand.View.ReadInt32(896) == 0, "Another gimmick and a mode choice end Swing with epoch 0");

        using var oldStand = new FlightStandIn(840, 3, 4, 3);
        using var refused = new MainWindow(connectOnShow: false);
        refused.UseDriverForTest(oldStand.Driver);
        refused.Act(toggle);
        using var noDriver = new MainWindow(connectOnShow: false);
        noDriver.Act(toggle);
        Check(!refused.IsGimmickOn && refused.PanelStateNow.Status == "Swing needs the updated driver. Restart SteamVR." &&
            !noDriver.IsGimmickOn && noDriver.PanelStateNow.Status == "Swing needs the SteamVR driver.", "Swing is refused with its own text on an old driver and without a driver");
    }
}
