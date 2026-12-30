// Self-tests: Reset Offset (topic TestResetOffset): saved settings, its Gimmicks page, the wrist Offset button, PlaySpace.Reset(raise), ResetPlaySpace; the live runs are in Program.SelfTests.ResetOffsetLive.cs.
using System.Numerics;

internal static partial class Program
{
    private static void TestResetOffset(SelfTestContext ctx)
    {
        ResetOffsetSettingsChecks();
        ResetOffsetPageChecks();
        ResetOffsetWristChecks();
        ResetOffsetPlaySpaceChecks();
        ResetOffsetWindowChecks();
        ResetOffsetLiveChecks();
        ResetOffsetNegativeChecks();
    }

    /// <summary>A window that has the settings applied (the load path: clamps and the slot fix-up).</summary>
    private static AppSettings ResetOffsetLoaded(AppSettings from)
    {
        using var started = new MainWindow(connectOnShow: false);
        started.ApplySavedForTest(from);
        return started.SettingsNow;
    }

    private static void ResetOffsetSettingsChecks()
    {
        // Defaults in every place.
        var panel = new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true);
        Check(new AppSettings() is { ResetOffset1Cm: 0, ResetOffset2Cm: 0, ResetOffset3Cm: 0, ResetOffset4Cm: 0, ResetOffsetSlot: 0 } &&
            AppSettings.FreshDefaults is { ResetOffset1Cm: 0, ResetOffset2Cm: 0, ResetOffset3Cm: 0, ResetOffset4Cm: 0, ResetOffsetSlot: 0 } &&
            panel is { ResetOffset1Cm: 0, ResetOffset2Cm: 0, ResetOffset3Cm: 0, ResetOffset4Cm: 0, ResetOffsetSlot: 0 } &&
            AppSettings.MaxResetOffsetCm == 1000 && AppSettings.ResetOffsetSlots == 4 && AppSettings.DefaultResetOffsetCm == 0 && AppSettings.DefaultResetOffsetSlot == 0,
            "Reset Offset defaults: four heights of 0 (Off), no slot picked, at most 1000 cm");
        using (var window = new MainWindow(connectOnShow: false))
            Check(window.SettingsNow is { ResetOffset1Cm: 0, ResetOffset2Cm: 0, ResetOffset3Cm: 0, ResetOffset4Cm: 0, ResetOffsetSlot: 0 } && window.PanelStateNow is { ResetOffset1Cm: 0, ResetOffsetSlot: 0 } &&
                window.ResetOffsetMetersNow == 0 && window.ResetOffsetLabel == "Offset",
                "A new window starts with no Reset Offset");

        // Round trip, old file, load clamps and the slot fix-up.
        string path = Path.Combine(Path.GetTempPath(), $"ovr-resetoffset-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            file.Save(new AppSettings { ResetOffset1Cm = 150, ResetOffset2Cm = 0, ResetOffset3Cm = 1000, ResetOffset4Cm = 7, ResetOffsetSlot = 3 });
            bool roundTrip = file.Load() is { ResetOffset1Cm: 150, ResetOffset2Cm: 0, ResetOffset3Cm: 1000, ResetOffset4Cm: 7, ResetOffsetSlot: 3 };
            using (var loaded = new MainWindow(connectOnShow: false))
            {
                loaded.ApplySavedForTest(file.Load());
                roundTrip &= loaded.PanelStateNow is { ResetOffset1Cm: 150, ResetOffset2Cm: 0, ResetOffset3Cm: 1000, ResetOffset4Cm: 7, ResetOffsetSlot: 3 } && loaded.ResetOffsetMetersNow == 10f;
            }
            File.WriteAllText(path, "{ \"SnapRollMs\": 900 }");
            bool oldFile = file.Load() is { ResetOffset1Cm: 0, ResetOffset4Cm: 0, ResetOffsetSlot: 0, SnapRollMs: 900 };
            File.WriteAllText(path, "{ \"ResetOffset1Cm\": 5000, \"ResetOffset2Cm\": -4, \"ResetOffset3Cm\": 20, \"ResetOffset4Cm\": -5000, \"ResetOffsetSlot\": 9 }");
            bool fileClamps = file.Load() is { ResetOffset1Cm: 1000, ResetOffset2Cm: -4, ResetOffset3Cm: 20, ResetOffset4Cm: -1000, ResetOffsetSlot: 0 };
            File.WriteAllText(path, "{ \"ResetOffset2Cm\": 0, \"ResetOffset4Cm\": 20, \"ResetOffsetSlot\": 2 }");
            bool zeroSlot = file.Load() is { ResetOffset2Cm: 0, ResetOffsetSlot: 0 };
            File.WriteAllText(path, "{ \"ResetOffset4Cm\": 20, \"ResetOffsetSlot\": 4 }");
            bool goodSlot = file.Load() is { ResetOffset4Cm: 20, ResetOffsetSlot: 4 };
            Check(roundTrip && oldFile && fileClamps && zeroSlot && goodSlot,
                "Reset Offset settings survive a reload (0 stays Off); an old file gets the defaults; the file load clamps the heights to -1000..1000 and the slot to 0..4; a slot whose height is 0 loads as none");
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
        Check(ResetOffsetLoaded(new AppSettings { ResetOffset1Cm = 5000, ResetOffset2Cm = -4, ResetOffset3Cm = 20, ResetOffset4Cm = 1000, ResetOffsetSlot = 1 }) is { ResetOffset1Cm: 1000, ResetOffset2Cm: -4, ResetOffset3Cm: 20, ResetOffset4Cm: 1000, ResetOffsetSlot: 1 } &&
            ResetOffsetLoaded(new AppSettings { ResetOffset1Cm = 30, ResetOffsetSlot = 2 }).ResetOffsetSlot == 0 &&
            ResetOffsetLoaded(new AppSettings { ResetOffset1Cm = 30, ResetOffsetSlot = 5 }).ResetOffsetSlot == 0 &&
            ResetOffsetLoaded(new AppSettings { ResetOffset1Cm = 30, ResetOffsetSlot = -1 }).ResetOffsetSlot == 0 &&
            ResetOffsetLoaded(new AppSettings { ResetOffset1Cm = -9, ResetOffsetSlot = 1 }).ResetOffsetSlot == 1 &&
            ResetOffsetLoaded(new AppSettings { ResetOffset1Cm = 0, ResetOffsetSlot = 1 }).ResetOffsetSlot == 0 &&
            ResetOffsetLoaded(new AppSettings { ResetOffset3Cm = 1, ResetOffsetSlot = 3 }).ResetOffsetSlot == 3,
            "The window clamps loaded Reset Offset heights to -1000..1000 and a picked slot to 0..4, and a slot with no height is none");
    }

    private static void ResetOffsetPageChecks()
    {
        int page = Gimmicks.ResetOffsetPage;
        var entry = Gimmicks.Pages[page];
        Check(page == Gimmicks.All.Length + 2 && page == Gimmicks.SmoothResetPage + 1 && Gimmicks.SnapRollPage == page + 1 && Gimmicks.SnapRollPage == Gimmicks.Pages.Length - 1 &&
            entry.Name == "Reset Offset" && entry.WristLabel == "Offset" && entry.Toggle == WristToggle.ResetOffset && entry.StandInMode == TeleportMode.SpaceDrag &&
            entry.Description == "Reset and Smooth Reset bring you to a set height instead of the floor. The wrist Offset button picks which one. 0 = off, below 0 = under the floor." &&
            entry.WristHint == "Pick an offset with the Offset button on the wrist menu (add it in Settings > Wrist menu settings > Customize > Edit layout)." &&
            Gimmicks.For(WristToggle.ResetOffset) is null && !Gimmicks.IsGimmickToggle(WristToggle.ResetOffset) && !Gimmicks.All.Any(gimmick => gimmick.Toggle == WristToggle.ResetOffset) &&
            !entry.IsOn(null!) && Gimmicks.Pages.Length <= DashboardPanel.MaxGimmicks,
            "Reset Offset is a Gimmicks page after Smooth Reset and before Snap Roll, not a gimmick, with its text and hint");

        using var window = new MainWindow(connectOnShow: false);
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + page);
        var shown = window.PanelStateNow;
        var rows = DashboardPanel.GimmickRows(shown);
        Check(shown.Gimmick == page && rows.Count == 4 && rows.All(row => row.Kind == RowKind.Stepper) &&
            rows.Select(row => row.Label).SequenceEqual(["Offset 1 (cm)", "Offset 2 (cm)", "Offset 3 (cm)", "Offset 4 (cm)"]) && rows.All(row => row.Value == "Off") &&
            DashboardPanel.GimmickHintText(shown) == "",
            "Reset Offset's page has four steppers, Offset 1 to Offset 4 (cm), all Off at the start");
        var big = shown with { ResetOffset1Cm = 150, ResetOffset2Cm = 0, ResetOffset3Cm = 1000, ResetOffset4Cm = 7, ResetOffsetSlot = 1 };
        Check(DashboardPanel.GimmickRows(big).Select(row => row.Value).SequenceEqual(["150", "Off", "1000", "7"]) && DashboardPanel.ResetOffsetText(0) == "Off" && DashboardPanel.ResetOffsetText(-3) == "-3" && DashboardPanel.ResetOffsetText(12) == "12",
            "Reset Offset's value texts: Off at 0, else the number (negative with a plain minus)");
        var actions = new[] { DashboardAction.ResetOffset1Down, DashboardAction.ResetOffset1Up, DashboardAction.ResetOffset2Down, DashboardAction.ResetOffset2Up,
            DashboardAction.ResetOffset3Down, DashboardAction.ResetOffset3Up, DashboardAction.ResetOffset4Down, DashboardAction.ResetOffset4Up };
        Check(actions.All(action => ClickCentreGives(shown, action)) && actions.All(action => ClickCentreGives(big, action)) &&
            (int)DashboardAction.WristResetOffset == 2452 && (int)DashboardAction.ResetOffset1Down == 2484 && (int)DashboardAction.ResetOffset4Up == 2491 &&
            actions.Select(action => (int)action).SequenceEqual(Enumerable.Range(2484, 8)) && actions.All(action => MainWindow.IsStepAction(action)) && !MainWindow.IsStepAction(DashboardAction.WristResetOffset) &&
            rows.Select(row => (row.Action, row.Up)).SequenceEqual([(actions[0], actions[1]), (actions[2], actions[3]), (actions[4], actions[5]), (actions[6], actions[7])]),
            "Every control of Reset Offset's page answers a click in its middle; the action numbers are the explicit ones; every stepper is a step action");
        DashboardPanel.TextOverflows.Clear();
        var widest = shown with { ResetOffset1Cm = 1000, ResetOffset2Cm = 1000, ResetOffset3Cm = 1000, ResetOffset4Cm = 1000, ResetOffsetSlot = 4 };
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            foreach (var state in new[] { shown, big, widest })
                DashboardPanel.DrawResetOffsetPage(graphics, state);
        Check(DashboardPanel.TextOverflows.Count == 0, "Reset Offset's page texts fit: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct()));
        // The page itself fits (card bottom against the page limit). With ten pages the sidebar holds at most three hint lines, so no page keeps its wrist hint there: it stands in the top block on every page.
        var fits = Enumerable.Range(0, Gimmicks.Pages.Length).Select(i => (Page: Gimmicks.Pages[i].Name, Fit: DashboardPanel.GimmickPageFit(shown with { Gimmick = i }))).ToList();
        Check(Gimmicks.Pages.Length == 10 && fits.All(f => f.Fit.Bottom <= DashboardPanel.GimmickPageBottom && !f.Fit.HintInSidebar),
            $"Every Gimmicks page fits above y {DashboardPanel.GimmickPageBottom} with ten pages and has its wrist hint in the top block, the same place on every page (bottoms: " +
            string.Join(", ", fits.Select(f => $"{f.Page} {f.Fit.Bottom}")) + ")");

        // Steppers by one over the whole range, the saved copy, limits.
        window.Act(DashboardAction.ResetOffset1Down);
        bool stays = window.PanelStateNow.ResetOffset1Cm == -1 && window.SettingsNow.ResetOffset1Cm == -1; // from Off the minus goes to -1 now
        window.Act(DashboardAction.ResetOffset1Up);
        window.Act(DashboardAction.ResetOffset1Up);
        window.Act(DashboardAction.ResetOffset1Up);
        window.Act(DashboardAction.ResetOffset2Up);
        window.Act(DashboardAction.ResetOffset4Up);
        window.Act(DashboardAction.ResetOffset4Up);
        window.Act(DashboardAction.ResetOffset4Up);
        window.Act(DashboardAction.ResetOffset4Down);
        bool steps = window.PanelStateNow is { ResetOffset1Cm: 2, ResetOffset2Cm: 1, ResetOffset3Cm: 0, ResetOffset4Cm: 2 } && window.SettingsNow is { ResetOffset1Cm: 2, ResetOffset2Cm: 1, ResetOffset3Cm: 0, ResetOffset4Cm: 2 };
        for (int press = 0; press < 1100; press++) window.Act(DashboardAction.ResetOffset3Up);
        bool top = window.PanelStateNow.ResetOffset3Cm == 1000 && DashboardPanel.GimmickRows(window.PanelStateNow)[2].Value == "1000" && window.SettingsNow.ResetOffset3Cm == 1000;
        window.Act(DashboardAction.ResetOffset3Down);
        bool down = window.PanelStateNow.ResetOffset3Cm == 999;
        Check(stays && steps && top && down, "Reset Offset steppers move by 1 from Off (the minus goes to -1) up to 1000 and stop at the top, and the settings follow");

        // A picked slot whose height goes to 0 is not picked any more.
        window.ApplySavedForTest(AppSettings.FreshDefaults with { ResetOffset1Cm = 2, ResetOffset2Cm = 5, ResetOffsetSlot = 1 });
        window.Act(DashboardAction.ResetOffset2Down);
        bool otherKeeps = window.PanelStateNow.ResetOffsetSlot == 1 && window.PanelStateNow.ResetOffset2Cm == 4;
        window.Act(DashboardAction.ResetOffset1Down);
        bool stillPicked = window.PanelStateNow.ResetOffsetSlot == 1 && window.PanelStateNow.ResetOffset1Cm == 1;
        window.Act(DashboardAction.ResetOffset1Down);
        bool unpicked = window.PanelStateNow is { ResetOffsetSlot: 0, ResetOffset1Cm: 0 } && window.SettingsNow.ResetOffsetSlot == 0 && window.ResetOffsetMetersNow == 0;
        Check(otherKeeps && stillPicked && unpicked, "Setting the picked slot's height to 0 unpicks it; another slot going down does not");

        // Triple press on a value sets it to 0; hold repeat only on this page.
        window.ApplySavedForTest(AppSettings.FreshDefaults with { ResetOffset1Cm = 150, ResetOffset2Cm = 20, ResetOffset3Cm = 300, ResetOffset4Cm = 1000, ResetOffsetSlot = 3 });
        foreach (var minus in new[] { DashboardAction.ResetOffset1Down, DashboardAction.ResetOffset2Down, DashboardAction.ResetOffset3Down, DashboardAction.ResetOffset4Down })
            for (int press = 0; press < 3; press++)
            {
                var point = GimmickValuePoint(window.PanelStateNow, minus);
                window.PointerAt(point, true);
                window.PointerAt(point, false);
            }
        bool reset = window.PanelStateNow is { ResetOffset1Cm: 0, ResetOffset2Cm: 0, ResetOffset3Cm: 0, ResetOffset4Cm: 0, ResetOffsetSlot: 0 };
        bool repeats = actions.All(action => window.RepeatAllowedNow(action));
        window.Act(DashboardAction.GimmickItem + Gimmicks.BobbingPage);
        bool onlyOnItsPage = actions.All(action => !window.RepeatAllowedNow(action));
        Check(reset && repeats && onlyOnItsPage, "Reset Offset: three presses on a value set it to 0 (and unpick it); hold repeat works on its page only");
        window.Act(DashboardAction.GimmickItem + page);
        window.ApplySavedForTest(AppSettings.FreshDefaults with { ResetOffset2Cm = 20 });
        window.HoldStepper(DashboardAction.ResetOffset2Up);
        window.ReleaseStepper();
        Check(window.PanelStateNow.ResetOffset2Cm == 21, "A press on a Reset Offset stepper steps once");
    }

    private static string?[] ResetOffsetWristSlots() => [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:ResetOffset", "toggle:Boundaries"];

    private static void ResetOffsetWristChecks()
    {
        // Catalog, enum, layout.
        int at = Array.FindIndex(WristMenu.Toggles, item => item.Toggle == WristToggle.ResetOffset);
        var values = Enum.GetValues<WristToggle>();
        Check(at == Array.FindIndex(WristMenu.Toggles, item => item.Toggle == WristToggle.SmoothReset) + 1 && WristMenu.Toggles[at] == (WristToggle.ResetOffset, "Offset", "Reset offset") &&
            WristMenu.Toggles[(at + 1)..].Select(item => item.Toggle).SequenceEqual([WristToggle.RollForward45, WristToggle.RollBack45, WristToggle.RollForward90, WristToggle.RollBack90]) &&
            WristEntry.ForToggle(at).Key == "toggle:ResetOffset" && WristEntry.ForToggle(at).Label == "Offset" &&
            values[^4] == WristToggle.RubberBand && values[^3] == WristToggle.ResetOffset && values[^2] == WristToggle.Freeze && values[^1] == WristToggle.Swing && (int)WristToggle.RollBack90 == 14 && (int)WristToggle.RubberBand == 15 && (int)WristToggle.ResetOffset == 16 &&
            WristMenu.Toggles.Any(item => item.Toggle == WristToggle.RubberBand) &&
            !WristLayout.DefaultSlots().Contains("toggle:ResetOffset") && !WristLayout.All.Entries.Any(e => e.Toggle == WristToggle.ResetOffset) &&
            WristLayout.Palette(WristLayout.DefaultSlots(), null).Any(e => e.Toggle == WristToggle.ResetOffset),
            "The Offset button is in the wrist catalog after Smooth reset and before the four Roll buttons, saved as toggle:ResetOffset, optional, and in the editor list; RubberBand (a gimmick toggle, in the catalog) and ResetOffset come before Freeze and Swing, which end the enum");

        using var window = new MainWindow(connectOnShow: false);
        window.AssumeDriverReady(true);
        window.SetWristGrid(4, 2, ResetOffsetWristSlots());
        void Apply(AppSettings saved) // the load puts the saved wrist layout back: the Offset button stays on the menu
        {
            window.ApplySavedForTest(saved);
            window.SetWristGrid(4, 2, ResetOffsetWristSlots());
        }
        var entryOffset = window.WristLayoutNow.Entries.First(e => e.Toggle == WristToggle.ResetOffset);
        int slotOffset = Array.IndexOf(window.WristSlotsNow, "toggle:ResetOffset");
        Check(entryOffset.Label == "Offset" && window.WristToggles().LabelFor(entryOffset) == "Offset" && !window.WristToggles().IsOn(WristToggle.ResetOffset) && !window.WristToggles().IsUnavailable(WristToggle.ResetOffset),
            "The Offset button reads Offset, is not lit and is not grey with nothing set");

        // Nothing set: a press changes nothing and says so.
        window.ActivateWrist(entryOffset);
        Check(window.PanelStateNow.ResetOffsetSlot == 0 && window.ReadyTextsForTest() == ("Set an offset on the Gimmicks page first.", "Set an offset on the Gimmicks page first."),
            "With no height set the Offset button changes nothing and says to set one on the Gimmicks page");

        // One slot: label stays Offset, texts say "on".
        Apply(AppSettings.FreshDefaults with { ResetOffset3Cm = 150 });
        window.ActivateWrist(entryOffset);
        bool oneOn = window.PanelStateNow.ResetOffsetSlot == 3 && window.ReadyTextsForTest().Ready == "Reset offset on: 150 cm. Reset to go there." && window.WristToggles().IsOn(WristToggle.ResetOffset) &&
            window.WristToggles().LabelFor(entryOffset) == "Offset" && window.ResetOffsetMetersNow == 1.5f;
        window.ActivateWrist(entryOffset);
        bool oneOff = window.PanelStateNow.ResetOffsetSlot == 0 && window.ReadyTextsForTest().Ready == "Reset offset off." && !window.WristToggles().IsOn(WristToggle.ResetOffset) && window.ResetOffsetMetersNow == 0;
        Check(oneOn && oneOff, "With one height set the Offset button turns it on and off, keeps the label Offset and lights while it is on");

        // Several slots: cycle skips zeros, label has the slot number, saved.
        Apply(AppSettings.FreshDefaults with { ResetOffset1Cm = 0, ResetOffset2Cm = 120, ResetOffset3Cm = 0, ResetOffset4Cm = 80 });
        var order = new List<(int Slot, string Label, bool On, string Text)>();
        for (int press = 0; press < 4; press++)
        {
            window.ActivateWrist(entryOffset);
            order.Add((window.PanelStateNow.ResetOffsetSlot, window.WristToggles().LabelFor(entryOffset), window.WristToggles().IsOn(WristToggle.ResetOffset), window.ReadyTextsForTest().Ready));
        }
        Check(order[0] == (2, "Offset 2", true, "Reset offset 2: 120 cm. Reset to go there.") && order[1] == (4, "Offset 4", true, "Reset offset 4: 80 cm. Reset to go there.") &&
            order[2] == (0, "Offset", false, "Reset offset off.") && order[3].Slot == 2 && window.SettingsNow.ResetOffsetSlot == 2,
            "The Offset button cycles none, the first height, the next one, none; zero heights are skipped; the label has the slot number; the pick is saved");
        Apply(AppSettings.FreshDefaults with { ResetOffset1Cm = 10, ResetOffset2Cm = 20, ResetOffset3Cm = 30, ResetOffset4Cm = 40 });
        var all = new List<int>();
        for (int press = 0; press < 5; press++)
        {
            window.ActivateWrist(entryOffset);
            all.Add(window.PanelStateNow.ResetOffsetSlot);
        }
        Check(all.SequenceEqual([1, 2, 3, 4, 0]), "With four heights set the Offset button visits 1, 2, 3, 4, none");

        // The picked slot's height going to 0 on the page changes the label back.
        Apply(AppSettings.FreshDefaults with { ResetOffset1Cm = 5, ResetOffset2Cm = 6, ResetOffsetSlot = 2 });
        bool labelTwo = window.WristToggles().LabelFor(entryOffset) == "Offset 2";
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + Gimmicks.ResetOffsetPage);
        window.ApplySavedForTest(window.SettingsNow with { ResetOffset1Cm = 0 });
        bool labelOne = window.WristToggles().LabelFor(entryOffset) == "Offset" && window.WristToggles().IsOn(WristToggle.ResetOffset);
        Check(labelTwo && labelOne, "The label is Offset N only while one is picked and more than one height is set");

        // Show boundaries does not light it.
        Apply(AppSettings.FreshDefaults with { ResetOffset1Cm = 5 });
        window.Act(DashboardAction.ShowDragGrids);
        Check(window.WristToggles().IsOn(WristToggle.Boundaries) && !window.WristToggles().IsOn(WristToggle.ResetOffset) && window.WristToggleOn(WristToggle.ResetOffset) == false,
            "Show boundaries lights the boundaries button, not the Offset button");
        window.Act(DashboardAction.ShowDragGrids);

        // The wrist image key changes with the label and the lit bit.
        Apply(AppSettings.FreshDefaults with { ResetOffset1Cm = 5, ResetOffset2Cm = 6, ResetOffset3Cm = 7, ResetOffsetSlot = 2 });
        var keyTwo = window.WristImageKeyForTest();
        window.ApplySavedForTest(window.SettingsNow with { ResetOffsetSlot = 3 });
        var keyThree = window.WristImageKeyForTest();
        window.ApplySavedForTest(window.SettingsNow with { ResetOffsetSlot = 0 });
        var keyNone = window.WristImageKeyForTest();
        Check(!keyTwo.Equals(keyThree) && !keyThree.Equals(keyNone) && keyTwo.Equals(window.WristImageKeyForTest()) == false && keyNone.Equals(window.WristImageKeyForTest()),
            "A new label (Offset 2 to Offset 3) and the lit bit change the wrist picture key, so the panel redraws");

        // Greyed with Australian / Spiderman switched on (before they are active), not with Direct Walk; a greyed press does nothing.
        Apply(AppSettings.FreshDefaults with { ResetOffset1Cm = 40, ResetOffset2Cm = 90, ResetOffsetSlot = 1 });
        Check(!window.ResetOffsetFlipOn && window.ResetOffsetMetersNow == .4f && Gimmicks.IsUsable(WristToggle.ResetOffset, false, false) && Gimmicks.IsUsable(WristToggle.ResetOffset, true, false) &&
            Gimmicks.IsUsable(WristToggle.ResetOffset, true, true, teleportMode: true) && !Gimmicks.IsUsable(WristToggle.ResetOffset, true, false, flipOn: true) && !Gimmicks.IsUsable(WristToggle.ResetOffset, false, false, flipOn: true) &&
            Gimmicks.IsUsable(WristToggle.SmoothReset, false, false, flipOn: true),
            "Gimmicks.IsUsable: the Offset button works in every mode and with every gimmick but the flip ones (flipOn), the other rules ignore flipOn");
        window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
        bool directWalkOn = window.DirectWalkSwitchedOn && window.IsGimmickOn;
        bool directWalkNotGrey = !window.ResetOffsetFlipOn && !window.WristToggles().IsUnavailable(WristToggle.ResetOffset) && window.WristToggles().IsOn(WristToggle.ResetOffset) && window.ResetOffsetMetersNow == .4f &&
            window.WristHoverable(slotOffset, window.WristToggles()) == slotOffset;
        window.ActivateWrist(entryOffset);
        bool directWalkCycles = window.PanelStateNow.ResetOffsetSlot == 2 && window.ResetOffsetMetersNow == .9f;
        window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
        Check(directWalkOn && directWalkNotGrey && directWalkCycles && !window.IsGimmickOn, "Direct Walk does not grey the Offset button: it still cycles and the raise stays");

        foreach (var (name, index) in new[] { ("Australian", Gimmicks.AustralianPage), ("Spiderman", Gimmicks.SpidermanPage) })
        {
            Apply(AppSettings.FreshDefaults with { ResetOffset1Cm = 40, ResetOffset2Cm = 90, ResetOffsetSlot = 1 });
            window.Act(DashboardAction.GimmickToggle + index);
            var toggles = window.WristToggles();
            bool switchedOn = window.IsGimmickOn && !window.AustralianActiveForTest && !window.SpidermanForTest.Active; // switched on, no tick has made it active yet
            bool grey = window.ResetOffsetFlipOn && toggles.IsUnavailable(WristToggle.ResetOffset) && !toggles.IsOn(WristToggle.ResetOffset) && window.ResetOffsetMetersNow == 0 && window.FloorRaiseForTest == 0 &&
                window.WristHoverable(slotOffset, toggles) == -1;
            window.ActivateWrist(entryOffset);
            window.Act(DashboardAction.WristResetOffset);
            bool inert = window.PanelStateNow.ResetOffsetSlot == 1;
            window.Act(DashboardAction.GimmickToggle + index);
            Check(switchedOn && grey && inert && !window.IsGimmickOn && !window.ResetOffsetFlipOn && window.ResetOffsetMetersNow == .4f && !window.WristToggles().IsUnavailable(WristToggle.ResetOffset),
                $"{name} mode switched on (not active yet) greys the Offset button, a press does nothing, the raise is 0; off again and it works");
        }
        window.SetSpidermanReturningForTest(true);
        bool returningGrey = window.ResetOffsetFlipOn && window.ResetOffsetMetersNow == 0 && window.WristToggles().IsUnavailable(WristToggle.ResetOffset);
        window.SetSpidermanReturningForTest(false);
        Check(returningGrey && !window.ResetOffsetFlipOn, "A flip gimmick that is still rolling back counts as the flip rule too");
    }

    /// <summary>A play space that reads and shows the same calibration (a driver-less SteamVR): the shown list is what reached SteamVR.</summary>
    private sealed class ResetOffsetSpace
    {
        public CalibrationSnapshot Read;
        public readonly List<CalibrationSnapshot> Shown = [];
        public readonly PlaySpace Space;

        public ResetOffsetSpace(CalibrationSnapshot start)
        {
            Read = start;
            Space = new PlaySpace(() => Read, shown => { Shown.Add(shown); Read = shown; }, () => { });
        }
    }

    private static bool NearCalibration(CalibrationSnapshot a, CalibrationSnapshot b) => Vector3.Distance(a.Origin.Position, b.Origin.Position) < 1e-4f && a.Origin.Matches(b.Origin);

    private static void ResetOffsetPlaySpaceChecks()
    {
        var start = NewUprightCalibration();
        var raised = (float meters) => start.Shift(Vector3.UnitY * meters, allowHeight: true);

        // No start yet.
        var fresh = new ResetOffsetSpace(start);
        bool noStart = fresh.Space.Reset() is null && fresh.Space.Reset(0) is null && fresh.Space.Reset(float.NaN) is null && fresh.Space.Reset(float.NegativeInfinity) is null && fresh.Space.Reset(float.PositiveInfinity) is null &&
            fresh.Shown.Count == 0 && fresh.Space.StartingCalibration is null;
        bool targets = fresh.Space.ResetTarget(0) is null && fresh.Space.ResetTarget(float.NaN) is null && fresh.Space.ResetTarget(float.NegativeInfinity) is null &&
            fresh.Space.ResetTarget(1) is { } target && NearCalibration(target, raised(1)) && fresh.Space.StartingCalibration is null && fresh.Shown.Count == 0;
        Check(noStart && targets, "PlaySpace.Reset with no start and no raise shows nothing; a raise that is not finite or exactly 0 counts as 0; ResetTarget(raise) is never null for a raise and changes nothing");

        // No start, a raise: the calibration now becomes the start, the raised one is shown.
        string? text = fresh.Space.Reset(1f);
        Check(text == "Play space restored." && fresh.Shown.Count == 1 && NearCalibration(fresh.Shown[0], raised(1)) && fresh.Space.StartingCalibration is { } kept && NearCalibration(kept, start) &&
            MathF.Abs(fresh.Space.Offset.Y - 1f) < 1e-4f && MathF.Abs(fresh.Space.Offset.X) < 1e-4f && MathF.Abs(fresh.Space.Offset.Z) < 1e-4f &&
            MathF.Abs(fresh.Space.AppliedPose(Vector3.Zero, Quaternion.Identity).Position.Y - 1f) < 1e-4f,
            "Reset(1) on a play space that never previewed shows the start raised by 1 m, keeps the start, and Offset.Y and the applied pose Y are +1");

        // A start exists: the raise goes on the start, whatever the shown state is; the start never changes.
        fresh.Space.Drag(fresh.Read, new Vector3(2, -.3f, 1));
        fresh.Shown.Clear();
        fresh.Space.Reset(.5f);
        bool fromMoved = fresh.Shown.Count == 1 && NearCalibration(fresh.Shown[0], raised(.5f)) && MathF.Abs(fresh.Space.Offset.Y - .5f) < 1e-4f;
        fresh.Space.Reset(2f);
        bool notFromRaised = NearCalibration(fresh.Shown[^1], raised(2)) && MathF.Abs(fresh.Space.Offset.Y - 2f) < 1e-4f;
        fresh.Space.Reset();
        bool back = NearCalibration(fresh.Shown[^1], start) && ReferenceEquals(fresh.Shown[^1], fresh.Space.StartingCalibration) && fresh.Space.Offset == Vector3.Zero;
        fresh.Space.Reset(float.NaN);
        fresh.Space.Reset(float.NegativeInfinity);
        bool junk = fresh.Shown.Count == 5 && fresh.Shown.TakeLast(2).All(shown => ReferenceEquals(shown, fresh.Space.StartingCalibration));
        Check(fromMoved && notFromRaised && back && junk && NearCalibration(fresh.Space.StartingCalibration!, start),
            "With a start, Reset(raise) shows the start raised (from a moved or a raised state alike), Reset() shows the start itself, a non-finite raise is 0, the start is never changed");

        // A recenter then Reset: the raise goes on the new start.
        var recentred = new ResetOffsetSpace(start);
        recentred.Space.Reset(.25f); // starts the preview
        var moved = start.Shift(new Vector3(.7f, 0, -.2f));
        recentred.Read = moved; // SteamVR's own calibration moved (a recenter)
        recentred.Shown.Clear();
        recentred.Space.Reset(1f);
        Check(recentred.Shown.Count == 1 && NearCalibration(recentred.Shown[0], moved.Shift(Vector3.UnitY, allowHeight: true)) && recentred.Space.StartingCalibration is { } newStart && NearCalibration(newStart, moved),
            "A recenter then Reset(raise) goes to the new start plus the raise");

        // A raise that is not finite never reaches SteamVR (also with no start).
        var junkRaise = new ResetOffsetSpace(start);
        junkRaise.Space.Reset(float.NaN);
        junkRaise.Space.Reset(float.PositiveInfinity);
        Check(junkRaise.Shown.Count == 0, "A non-finite raise is never shown");
    }

    private static void ResetOffsetWindowChecks()
    {
        // ResetPlaySpace: the text, the displayed Y, the raise it used.
        var model = new ResetOffsetSpace(NewUprightCalibration());
        using var window = new MainWindow(connectOnShow: false);
        window.UseSpaceForTest(model.Space);
        window.ApplySavedForTest(AppSettings.FreshDefaults with { ResetOffset1Cm = 150, ResetOffset2Cm = 20, ResetOffsetSlot = 1 });
        window.ResetPlaySpaceForTest();
        var shown = window.PanelStateNow;
        Check(window.ReadyTextsForTest() == ("Play space restored at 150 cm.", "Play space restored at 150 cm.") && MathF.Abs(shown.Offset.Y - 1.5f) < 1e-4f && shown.Offset.X == 0 && shown.Offset.Z == 0 &&
            MathF.Abs(window.ResetRaiseAppliedForTest - 1.5f) < 1e-6f && MathF.Abs(window.FloorRaiseForTest - 1.5f) < 1e-6f && MathF.Abs(model.Space.Offset.Y - 1.5f) < 1e-4f,
            "The instant Reset with a slot picked ends at its height: text with the cm, the displayed height, the raised floor remembered");
        window.Act(DashboardAction.WristResetOffset);
        window.ResetPlaySpaceForTest();
        Check(window.ReadyTextsForTest().Ready == "Play space restored at 20 cm." && MathF.Abs(window.PanelStateNow.Offset.Y - .2f) < 1e-4f && MathF.Abs(window.FloorRaiseForTest - .2f) < 1e-6f &&
            window.ReadyTextsForTest().Ready.Length > 0,
            "A new pick changes where the next Reset goes (the floor raise follows only that Reset)");
        window.Act(DashboardAction.WristResetOffset);
        bool picked = window.PanelStateNow.ResetOffsetSlot == 0;
        window.ResetPlaySpaceForTest();
        Check(picked && window.ReadyTextsForTest().Ready == "Play space restored." && window.PanelStateNow.Offset == Vector3.Zero && window.FloorRaiseForTest == 0 && window.ResetRaiseAppliedForTest == 0 && model.Space.Offset == Vector3.Zero,
            "A Reset with none picked ends at the start, with the normal text, and puts the floor back to 0");
        window.ResetPlaySpaceForTest(.75f);
        Check(window.ReadyTextsForTest().Ready == "Play space restored at 75 cm." && MathF.Abs(window.FloorRaiseForTest - .75f) < 1e-6f && MathF.Abs(model.Space.Offset.Y - .75f) < 1e-4f,
            "A Reset told the height (a Smooth Reset's frozen one) uses it, not the pick");
        window.ResetPlaySpaceForTest(float.NaN);
        Check(window.ReadyTextsForTest().Ready == "Play space restored." && window.FloorRaiseForTest == 0 && window.PanelStateNow.Offset == Vector3.Zero, "A raise that is not a number counts as 0");

        // No play space: nothing to raise, the old text, zero.
        using var alone = new MainWindow(connectOnShow: false);
        alone.ApplySavedForTest(AppSettings.FreshDefaults with { ResetOffset1Cm = 150, ResetOffsetSlot = 1 });
        alone.ResetPlaySpaceForTest();
        alone.ResetPlaySpaceForTest(2f);
        Check(alone.ReadyTextsForTest().Ready == "Play space is already at its original position." && alone.PanelStateNow.Offset == Vector3.Zero && alone.FloorRaiseForTest == 0 && alone.ResetRaiseAppliedForTest == 0,
            "Without a play space a Reset says the old text, shows zero and raises nothing");

        // The raise is forgotten on Disconnect and when a flip gimmick starts.
        var space2 = new ResetOffsetSpace(NewUprightCalibration());
        using var rig = new MainWindow(connectOnShow: false);
        rig.AssumeDriverReady(true);
        rig.UseSpaceForTest(space2.Space);
        rig.ApplySavedForTest(AppSettings.FreshDefaults with { ResetOffset1Cm = 100, ResetOffsetSlot = 1 });
        rig.ResetPlaySpaceForTest();
        bool raised = rig.FloorRaiseForTest == 1f;
        rig.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
        bool directWalkKeeps = rig.FloorRaiseForTest == 1f;
        rig.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
        rig.Act(DashboardAction.GimmickToggle + Gimmicks.SpidermanPage);
        bool flipClears = rig.ResetRaiseAppliedForTest == 0 && rig.FloorRaiseForTest == 0;
        rig.Act(DashboardAction.GimmickToggle + Gimmicks.SpidermanPage);
        bool staysCleared = rig.ResetRaiseAppliedForTest == 0 && rig.FloorRaiseForTest == 0;
        rig.ResetPlaySpaceForTest();
        bool again = rig.FloorRaiseForTest == 1f;
        rig.DisconnectForTest();
        Check(raised && directWalkKeeps && flipClears && staysCleared && again && rig.ResetRaiseAppliedForTest == 0 && rig.FloorRaiseForTest == 0,
            "The raised floor stays with Direct Walk, is cleared when a flip gimmick starts (and does not come back when it ends), and on Disconnect");
    }
}
