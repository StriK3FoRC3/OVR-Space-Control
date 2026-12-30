// Self-tests: Rubber Band's settings, registry, Gimmicks page, steppers, wrist button and on / off (part of topic TestRubberBand, called from Program.SelfTests.RubberBand.cs). The driver glue and the live runs are in Program.SelfTests.RubberBandLive.cs and Program.SelfTests.RubberBandLive2.cs.
internal static partial class Program
{
    private static readonly DashboardAction[] RubberBandStepActions =
    [
        DashboardAction.RubberBandSpringinessDown, DashboardAction.RubberBandSpringinessUp, DashboardAction.RubberBandStrengthDown, DashboardAction.RubberBandStrengthUp,
        DashboardAction.RubberBandResistanceDown, DashboardAction.RubberBandResistanceUp, DashboardAction.RubberBandTurnResistanceDown, DashboardAction.RubberBandTurnResistanceUp, DashboardAction.RubberBandGravityDown, DashboardAction.RubberBandGravityUp,
        DashboardAction.RubberBandDragDown, DashboardAction.RubberBandDragUp, DashboardAction.RubberBandAccelerationDown, DashboardAction.RubberBandAccelerationUp
    ];

    /// <summary>A window that has the settings applied (the load path: the clamps).</summary>
    private static AppSettings RubberBandLoaded(AppSettings from)
    {
        using var started = new MainWindow(connectOnShow: false);
        started.ApplySavedForTest(from);
        return started.SettingsNow;
    }

    private static void RubberBandSettingsChecks()
    {
        // Defaults in every place.
        var panel = new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true);
        Check(new AppSettings() is { RubberBandSpringiness: 50, RubberBandStrength: 50, RubberBandResistance: 0, RubberBandTurnResistance: 0, RubberBandGravity: 0, RubberBandFloor: true, RubberBandDragSteps: 8, RubberBandAcceleration: 2m, RubberBand3D: false, RubberBandReturnRotation: true } &&
            AppSettings.FreshDefaults is { RubberBandSpringiness: 50, RubberBandStrength: 50, RubberBandResistance: 0, RubberBandTurnResistance: 0, RubberBandGravity: 0, RubberBandFloor: true, RubberBandDragSteps: 8, RubberBandAcceleration: 2m, RubberBand3D: false, RubberBandReturnRotation: true } &&
            panel is { RubberBandSpringiness: 50, RubberBandStrength: 50, RubberBandResistance: 0, RubberBandTurnResistance: 0, RubberBandGravity: 0, RubberBandFloor: true, RubberBandDragSteps: 8, RubberBandAcceleration: 2m, RubberBand3D: false, RubberBandReturnRotation: true } &&
            AppSettings.DefaultRubberBandSpringiness == 50 && AppSettings.MaxRubberBandSpringiness == 100 && AppSettings.DefaultRubberBandStrength == 50 && AppSettings.DefaultRubberBandTurnResistance == 0 && AppSettings.MinRubberBandStrength == 1 && AppSettings.MaxRubberBandStrength == 100,
            "Rubber Band defaults: Springiness 50 %, Band strength 50 %, Movement resistance 0 %, Rotation resistance 0 %, gravity 0 %, floor on, multiplier 2x (8 quarter steps), acceleration 2, 3D mode off, Return rotation on");
        using (var window = new MainWindow(connectOnShow: false))
            Check(window.SettingsNow is { RubberBandSpringiness: 50, RubberBandStrength: 50, RubberBandResistance: 0, RubberBandTurnResistance: 0, RubberBandGravity: 0, RubberBandFloor: true, RubberBandDragSteps: 8, RubberBandAcceleration: 2m, RubberBand3D: false, RubberBandReturnRotation: true } &&
                window.PanelStateNow is { RubberBandSpringiness: 50, RubberBandStrength: 50, RubberBandTurnResistance: 0, RubberBandFloor: true, RubberBandDragSteps: 8, RubberBand3D: false, RubberBandReturnRotation: true } && !window.RubberBandSwitchedOn,
                "A new window starts with the default Rubber Band settings and the gimmick off");

        // Round trip, old file, load clamps.
        string path = Path.Combine(Path.GetTempPath(), $"ovr-rubberband-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            file.Save(new AppSettings { RubberBandSpringiness = 55, RubberBandStrength = 80, RubberBandResistance = 40, RubberBandTurnResistance = 65, RubberBandGravity = 25, RubberBandFloor = false, RubberBandDragSteps = 10, RubberBandAcceleration = 1.5m, RubberBand3D = true, RubberBandReturnRotation = false });
            bool roundTrip = file.Load() is { RubberBandSpringiness: 55, RubberBandStrength: 80, RubberBandResistance: 40, RubberBandTurnResistance: 65, RubberBandGravity: 25, RubberBandFloor: false, RubberBandDragSteps: 10, RubberBandAcceleration: 1.5m, RubberBand3D: true, RubberBandReturnRotation: false };
            using (var loaded = new MainWindow(connectOnShow: false))
            {
                loaded.ApplySavedForTest(file.Load());
                roundTrip &= loaded.PanelStateNow is { RubberBandSpringiness: 55, RubberBandStrength: 80, RubberBandResistance: 40, RubberBandTurnResistance: 65, RubberBandGravity: 25, RubberBandFloor: false, RubberBandDragSteps: 10, RubberBandAcceleration: 1.5m, RubberBand3D: true, RubberBandReturnRotation: false } &&
                    loaded.SettingsNow is { RubberBandSpringiness: 55, RubberBandStrength: 80, RubberBandResistance: 40, RubberBandTurnResistance: 65, RubberBandGravity: 25, RubberBandFloor: false, RubberBandDragSteps: 10, RubberBandAcceleration: 1.5m, RubberBand3D: true, RubberBandReturnRotation: false };
            }
            // a saved strength (new scale, key "RubberBandStrength") keeps its number (a 30 stays 30), a fine one (3, 97) too
            file.Save(new AppSettings { RubberBandStrength = 30 });
            bool keepsNumber = file.Load() is { RubberBandStrength: 30 };
            file.Save(new AppSettings { RubberBandStrength = 3 });
            keepsNumber &= file.Load() is { RubberBandStrength: 3 };
            file.Save(new AppSettings { RubberBandStrength = 97 });
            keepsNumber &= file.Load() is { RubberBandStrength: 97 };
            string saved = File.ReadAllText(path);
            keepsNumber &= saved.Contains("\"RubberBandStrength\": 97") && !saved.Contains("\"RubberBandPull\"");
            File.WriteAllText(path, "{ \"SnapRollMs\": 900 }");
            bool oldFile = file.Load() is { RubberBandSpringiness: 50, RubberBandStrength: 50, RubberBandResistance: 0, RubberBandTurnResistance: 0, RubberBandGravity: 0, RubberBandFloor: true, RubberBandDragSteps: 8, RubberBandAcceleration: 2m, RubberBand3D: false, RubberBandReturnRotation: true, SnapRollMs: 900 };
            File.WriteAllText(path, "{ \"RubberBandSpringiness\": 500, \"RubberBandPull\": 1, \"RubberBandResistance\": 150, \"RubberBandTurnResistance\": 250, \"RubberBandGravity\": -4, \"RubberBandDragSteps\": 9000, \"RubberBandAcceleration\": -3 }");
            bool fileClamps = file.Load() is { RubberBandSpringiness: 100, RubberBandStrength: 1, RubberBandResistance: 100, RubberBandTurnResistance: 100, RubberBandGravity: 0, RubberBandDragSteps: 400, RubberBandAcceleration: 0m };
            File.WriteAllText(path, "{ \"RubberBandSpringiness\": -20, \"RubberBandPull\": 4000, \"RubberBandResistance\": -1, \"RubberBandTurnResistance\": -7, \"RubberBandGravity\": 999, \"RubberBandDragSteps\": 0, \"RubberBandAcceleration\": 999999999999 }");
            bool fileClamps2 = file.Load() is { RubberBandSpringiness: 0, RubberBandStrength: 100, RubberBandResistance: 0, RubberBandTurnResistance: 0, RubberBandGravity: 100, RubberBandDragSteps: 1 } loaded2 && loaded2.RubberBandAcceleration == AppSettings.MaxRubberBandAcceleration;
            Check(roundTrip && keepsNumber && oldFile && fileClamps && fileClamps2,
                $"Rubber Band settings survive a reload (Return rotation and Rotation resistance too); a saved strength keeps its number under the key RubberBandStrength and RubberBandPull is not written; an old file gets the defaults (Return rotation on, Rotation resistance 0); the file load clamps Springiness 0..100, Band strength 1..100, both resistances and gravity 0..100, the multiplier 1..400 quarter steps and the acceleration 0..max (round {roundTrip}, keeps {keepsNumber}, old {oldFile}, clamps {fileClamps} {fileClamps2})");

            // The strength scale changed (100 % is the first scale's 39 %): a file with only the old key is converted once, a file with the new key keeps it.
            string oldKey(int value) => "{ \"RubberBandStrength\": " + value + " }";
            string wrongPairs = "";
            foreach (var (old, wanted) in new[] { (25, 65), (10, 25), (5, 15), (1, 3), (30, 75), (39, 100), (100, 100), (31, 80), (50, 100), (20, 50), (8, 20), (2, 5), (3, 8), (0, 1), (-4, 1) })
            {
                File.WriteAllText(path, oldKey(old));
                if (file.Load().RubberBandStrength != wanted || AppSettings.ConvertOldRubberBandStrength(old) != wanted) wrongPairs += $" {old}->{file.Load().RubberBandStrength} (wanted {wanted});";
            }
            File.WriteAllText(path, "{ \"RubberBandStrength\": 25, \"RubberBandPull\": 40 }");
            bool bothKeys = file.Load() is { RubberBandStrength: 40 };
            File.WriteAllText(path, "{ \"RubberBandPull\": 25, \"RubberBandStrength\": 10 }");
            bothKeys &= file.Load() is { RubberBandStrength: 25 };
            // load - save - load converts once: 25 -> 65, and the saved file carries the new key only
            File.WriteAllText(path, oldKey(25));
            var first = file.Load();
            file.Save(first);
            string savedAfter = File.ReadAllText(path);
            var second = file.Load();
            file.Save(second);
            var third = file.Load();
            bool once = first.RubberBandStrength == 65 && second.RubberBandStrength == 65 && third.RubberBandStrength == 65 && savedAfter.Contains("\"RubberBandStrength\": 65") && !savedAfter.Contains("\"RubberBandPull\"");
            // the window path: a converted file reaches the window as 65, and what the window saves loads as 65 again
            File.WriteAllText(path, oldKey(25));
            using (var viaWindow = new MainWindow(connectOnShow: false))
            {
                viaWindow.ApplySavedForTest(file.Load());
                file.Save(viaWindow.SettingsNow);
                once &= viaWindow.PanelStateNow.RubberBandStrength == 65 && file.Load().RubberBandStrength == 65;
            }
            Check(wrongPairs.Length == 0 && bothKeys && once,
                $"A saved Band strength from before the new scale is converted once (divided by 0.39: 25 -> 65, 10 -> 25, 5 -> 15, 1 -> 3, 39 and up -> 100); an old file with the key RubberBandPull keeps that number; load, save, load does not convert twice:{wrongPairs} both {bothKeys} once {once}");
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
        var windowClamps = RubberBandLoaded(new AppSettings { RubberBandSpringiness = 500, RubberBandStrength = -3, RubberBandResistance = 101, RubberBandTurnResistance = 400, RubberBandGravity = -9, RubberBandDragSteps = 0, RubberBandAcceleration = -1m });
        Check(windowClamps is { RubberBandSpringiness: 100, RubberBandStrength: 1, RubberBandResistance: 100, RubberBandTurnResistance: 100, RubberBandGravity: 0, RubberBandDragSteps: 1, RubberBandAcceleration: 0m } &&
            RubberBandLoaded(new AppSettings { RubberBandTurnResistance = -9 }) is { RubberBandTurnResistance: 0 } &&
            RubberBandLoaded(new AppSettings { RubberBandSpringiness = -1, RubberBandStrength = 999, RubberBandDragSteps = 10_000, RubberBandAcceleration = decimal.MaxValue }) is { RubberBandSpringiness: 0, RubberBandStrength: 100, RubberBandDragSteps: 400 } clampedHigh &&
            clampedHigh.RubberBandAcceleration == AppSettings.MaxRubberBandAcceleration,
            "The window clamps loaded Rubber Band values to their ranges");
        // Springiness and Band strength stay on their ladder (any whole number up to 10 and from 90, the 5 % grid between): a hand-edited value off it loads on the nearest rung, so the steppers never walk an off-ladder one.
        Check(RubberBandLoaded(new AppSettings { RubberBandSpringiness = 33, RubberBandStrength = 33 }) is { RubberBandSpringiness: 35, RubberBandStrength: 35 } &&
            RubberBandLoaded(new AppSettings { RubberBandSpringiness = 32, RubberBandStrength = 7 }) is { RubberBandSpringiness: 30, RubberBandStrength: 7 } &&
            RubberBandLoaded(new AppSettings { RubberBandSpringiness = 97, RubberBandStrength = 98 }) is { RubberBandSpringiness: 97, RubberBandStrength: 98 } &&
            RubberBandLoaded(new AppSettings { RubberBandSpringiness = 55, RubberBandStrength = 80 }) is { RubberBandSpringiness: 55, RubberBandStrength: 80 } &&
            new[] { (10, 10), (11, 10), (12, 10), (13, 15), (14, 15), (87, 85), (88, 90), (89, 90), (90, 90), (91, 91), (9, 9), (1, 1), (100, 100), (0, 1), (-5, 1), (101, 100) }.All(pair => AppSettings.ClampRubberBandStrength(pair.Item1) == pair.Item2 && AppSettings.ClampRubberBandSpringiness(pair.Item1) == (pair.Item1 <= 0 ? 0 : pair.Item2)),
            "Loaded Rubber Band springiness (from 0) and strength (from 1) keep any whole number up to 10 and from 90 (7, 97, 98), snap to the 5 % grid between (11 -> 10, 13 -> 15, 88 -> 90), grid values stay");
        // The on / off state is not saved (no property for it), and the gimmick changes no saved setting.
        Check(typeof(AppSettings).GetProperties().All(property => !property.Name.Contains("RubberBandMode") && property.Name is not ("RubberBandOn" or "RubberBandActive")),
            "Rubber Band's on / off state is not a saved setting");
    }

    private static void RubberBandRegistryChecks()
    {
        int page = Gimmicks.RubberBandPage;
        var gimmick = Gimmicks.All[page];
        Check(page == 2 && page == Gimmicks.All.Length - 4 && Gimmicks.All.Length == 6 && gimmick.Name == "Rubber Band" && gimmick.Toggle == WristToggle.RubberBand && gimmick.WristLabel == "Rubber band" &&
            gimmick.StandInMode == TeleportMode.SpaceDrag && gimmick.OnText == "Rubber Band on. You are anchored here." && gimmick.OffText == "Rubber Band off." &&
            gimmick.Description == "Anchors you where you are. Drag away with Action, let go and the band pulls you back." &&
            gimmick.WristHint == "Turn it on or off with the Rubber band button on the wrist menu. Add it in Edit layout." &&
            Gimmicks.For(WristToggle.RubberBand) == gimmick && Gimmicks.IndexOf(gimmick) == 2 && Gimmicks.Pages[page] == gimmick && Gimmicks.IsGimmickToggle(WristToggle.RubberBand),
            "Rubber Band is the third gimmick (after Spiderman Mode, before Direct Walk), with its name, wrist label, stand-in mode, texts and wrist hint");
        Check(Gimmicks.Pages.Length == 10 && Gimmicks.Pages.Length == DashboardPanel.MaxGimmicks &&
            Gimmicks.Pages.Select(entry => entry.Name).SequenceEqual(["Australian Mode", "Spiderman Mode", "Rubber Band", "Direct Walk", "Freeze", "Swing", "Idle Bobbing", "Smooth Reset", "Reset Offset", "Snap Roll"]) &&
            Gimmicks.AustralianPage == 0 && Gimmicks.SpidermanPage == 1 && Gimmicks.DirectWalkPage == 3 && Gimmicks.RubberBandPage == 2 && Gimmicks.BobbingPage == 6 && Gimmicks.SmoothResetPage == 7 && Gimmicks.ResetOffsetPage == 8 && Gimmicks.SnapRollPage == 9,
            "The Gimmicks list holds ten pages, exactly MaxGimmicks, and the page indices follow the registry (Idle Bobbing 6, Smooth Reset 7, Reset Offset 8, Snap Roll 9)");
        // At the limit: the last tab still selects its page, and the page shown there is the last one.
        using var limit = new MainWindow(connectOnShow: false);
        limit.Act(DashboardAction.Gimmicks);
        limit.Act(DashboardAction.GimmickItem + 9);
        bool lastTab = limit.PanelStateNow.Gimmick == Gimmicks.SnapRollPage;
        limit.Act(DashboardAction.GimmickItem + page);
        Check(lastTab && limit.PanelStateNow.Gimmick == page, "With ten entries the last tab (Snap Roll) and the Rubber Band tab both select their page");
        // The new action numbers are explicit, distinct from every other action and outside the Gimmicks list ranges.
        var rubberBandActions = RubberBandStepActions.Concat([DashboardAction.RubberBandFloor, DashboardAction.RubberBand3D, DashboardAction.RubberBandReturnRotation]).ToArray();
        var others = Enum.GetValues<DashboardAction>().Where(action => !rubberBandActions.Contains(action)).Select(action => (int)action).ToHashSet();
        Check(rubberBandActions.Select(action => (int)action).Order().SequenceEqual(Enumerable.Range(2410, 17)) && rubberBandActions.All(action => !others.Contains((int)action)) &&
            rubberBandActions.All(action => (int)action is not (>= (int)DashboardAction.GimmickItem and < (int)DashboardAction.GimmickItem + DashboardPanel.MaxGimmicks)
                and not (>= (int)DashboardAction.GimmickToggle and < (int)DashboardAction.GimmickToggle + DashboardPanel.MaxGimmicks)),
            "The Rubber Band actions are 2410..2426, shared with no other action and outside the Gimmicks item and toggle ranges");
    }

    private static void RubberBandPageChecks()
    {
        int page = Gimmicks.RubberBandPage;
        using var window = new MainWindow(connectOnShow: false);
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + page);
        var shown = window.PanelStateNow;
        var rows = DashboardPanel.GimmickRows(shown);
        // Row order = the grid order, left then right: Springiness | Band strength, Movement resistance | Rotation resistance, Gravity | Floor collision, Drag multiplier | Acceleration strength, 3D mode | Return rotation.
        Check(shown.Gimmick == page && rows.Count == 10 &&
            rows.Select(row => row.Kind).SequenceEqual([RowKind.Stepper, RowKind.Stepper, RowKind.Stepper, RowKind.Stepper, RowKind.Stepper, RowKind.Switch, RowKind.Stepper, RowKind.Stepper, RowKind.Switch, RowKind.Switch]) &&
            rows.Select(row => row.Label).SequenceEqual(["Springiness", "Band strength", "Movement resistance", "Rotation resistance", "Gravity", "Floor collision", "Drag multiplier", "Acceleration strength", "3D mode", "Return rotation"]) &&
            rows.Select(row => row.Value).SequenceEqual(["50%", "50%", "0%", "0%", "0%", "", "2x", "2x", "", ""]) && rows[5].On && !rows[8].On && rows[9].On &&
            rows.Where(row => row.Kind == RowKind.Stepper).Select(row => (row.Action, row.Up)).SequenceEqual(
                [(RubberBandStepActions[0], RubberBandStepActions[1]), (RubberBandStepActions[2], RubberBandStepActions[3]), (RubberBandStepActions[4], RubberBandStepActions[5]),
                 (RubberBandStepActions[6], RubberBandStepActions[7]), (RubberBandStepActions[8], RubberBandStepActions[9]), (RubberBandStepActions[10], RubberBandStepActions[11]), (RubberBandStepActions[12], RubberBandStepActions[13])]) &&
            rows[5].Action == DashboardAction.RubberBandFloor && rows[8].Action == DashboardAction.RubberBand3D && rows[9].Action == DashboardAction.RubberBandReturnRotation &&
            rows[3].Action == DashboardAction.RubberBandTurnResistanceDown && rows[3].Up == DashboardAction.RubberBandTurnResistanceUp && rows.All(row => row.Enabled),
            "Rubber Band's page has ten cells in five rows: Springiness | Band strength, Movement resistance | Rotation resistance, Gravity | Floor collision, Drag multiplier | Acceleration strength, 3D mode | Return rotation, with their default values, none dimmed");
        var hints = DashboardPanel.GimmickHintLines(shown);
        string[] wantedHints = ["3D mode: slows your turn. 100% stops it.", "Off: the band doesn't turn you back.", "You can't go through the floor."];
        Check(hints.Count == 10 && hints.Select(hint => hint.Bounds.Y).Distinct().Count() == 5 && hints.All(hint => hint.Text.Length <= 50) && wantedHints.All(wanted => hints.Any(hint => hint.Text == wanted)),
            "Rubber Band's page has one short hint line under each of its ten cells (Rotation resistance, Return rotation and Floor collision have their new texts)");
        // Return rotation is never dimmed: not with 3D mode off, not with 3D mode on, not in any state of the other switches.
        Check(rows[9].Enabled && DashboardPanel.GimmickRows(shown with { RubberBand3D = true })[9].Enabled && DashboardPanel.GimmickRows(shown with { RubberBand3D = false, RubberBandReturnRotation = false })[9] is { Enabled: true, On: false } &&
            DashboardPanel.GimmickRows(shown with { RubberBandFloor = false, RubberBand3D = true, RubberBandReturnRotation = false })[9] is { Enabled: true, On: false } &&
            DashboardPanel.GimmickRows(shown with { RubberBand3D = false, RubberBandTurnResistance = 40 })[3].Enabled,
            "The Return rotation switch and the Rotation resistance stepper are never dimmed: with 3D mode off or on, on or off itself");
        var changed = shown with { RubberBandSpringiness = 55, RubberBandStrength = 80, RubberBandResistance = 40, RubberBandTurnResistance = 65, RubberBandGravity = 25, RubberBandFloor = false, RubberBandDragSteps = 10, RubberBandAcceleration = 1.5m, RubberBand3D = true, RubberBandReturnRotation = false };
        var changedRows = DashboardPanel.GimmickRows(changed);
        Check(changedRows.Select(row => row.Value).SequenceEqual(["55%", "80%", "40%", "65%", "25%", "", "2.5x", "1.5x", "", ""]) && !changedRows[5].On && changedRows[8].On && !changedRows[9].On,
            "Rubber Band's page shows the changed values (percent with %, multiplier and acceleration with x, switches on / off)");
        // The value texts are exactly those of the Space Drag and 3D Space Drag rows they stand for.
        var space = shown with { GimmicksOpen = false, Mode = TeleportMode.SpaceDrag, Resistance = 40, Gravity = 25 };
        var turn = shown with { GimmicksOpen = false, Mode = TeleportMode.SpaceDrag3D, TurnDragSteps = 10, TurnStrength = 1.5m, Resistance = 40, Gravity = 25 };
        string SpaceValue(PanelState state, string label) => DashboardPanel.ModeRows(state).First(row => row.Label == label).Value;
        Check(SpaceValue(space, "Movement resistance") == changedRows[2].Value && SpaceValue(space, "Gravity") == changedRows[4].Value &&
            SpaceValue(turn, "Drag multiplier") == changedRows[6].Value && SpaceValue(turn, "Acceleration strength") == changedRows[7].Value &&
            DashboardPanel.QuarterStepsText(4) == SpaceValue(turn with { TurnDragSteps = 4 }, "Drag multiplier") && DashboardPanel.MultiplierText(0m) == SpaceValue(turn with { TurnStrength = 0m }, "Acceleration strength") &&
            DashboardPanel.PercentText(40) == SpaceValue(space, "Movement resistance") && DashboardPanel.MultiplierText(space.Drag.Multiplier) == SpaceValue(space, "Drag multiplier"),
            "Rubber Band's resistance, gravity, multiplier and acceleration rows show the same texts as Space Drag's and 3D Space Drag's rows (one shared text helper each)");
        // The limits are shared too: Rubber Band's multiplier / acceleration limits are 3D Space Drag's.
        Check(AppSettings.MinRubberBandDragSteps == AppSettings.MinTurnDragSteps && AppSettings.MaxRubberBandDragSteps == AppSettings.MaxTurnDragSteps && AppSettings.MaxRubberBandAcceleration == AppSettings.MaxTurnStrength,
            "Rubber Band's multiplier and acceleration limits are the 3D Space Drag constants");
        // Hits: every control answers a click in its middle (the "+" side too), and no on / off button for the gimmick itself.
        Check(rows.All(row => ClickCentreGives(shown, row.Action) && (row.Kind != RowKind.Stepper || ClickCentreGives(shown, row.Up))) && rows.All(row => ClickCentreGives(changed, row.Action)) &&
            !Enumerable.Range(0, Gimmicks.Pages.Length).Any(i => HasTarget(shown, DashboardAction.GimmickToggle + i)),
            "Every control of Rubber Band's page answers a click in its middle, and the page has no on / off button");
        // Text fit with the widest values, and every page's card ends above the limit (the wrist hint stands in the top block on all of them).
        DashboardPanel.TextOverflows.Clear();
        var widest = shown with { RubberBandSpringiness = 100, RubberBandStrength = 100, RubberBandResistance = 100, RubberBandTurnResistance = 100, RubberBandGravity = 100, RubberBandDragSteps = 400, RubberBandAcceleration = 100.75m, RubberBandFloor = false, RubberBand3D = true };
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            foreach (var state in new[] { shown, changed, widest })
                DashboardPanel.DrawRubberBandPage(graphics, state);
        Check(DashboardPanel.TextOverflows.Count == 0, "Rubber Band's page texts fit, also with the widest values: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(6)));
        DashboardPanel.TextOverflows.Clear();
        var fits = Enumerable.Range(0, Gimmicks.Pages.Length).Select(i => (Page: Gimmicks.Pages[i].Name, Fit: DashboardPanel.GimmickPageFit(shown with { Gimmick = i }))).ToList();
        BobQuietLines.Add($"Gimmicks page bottoms (limit {DashboardPanel.GimmickPageBottom}): " + string.Join(", ", fits.Select(f => $"{f.Page} {f.Fit.Bottom}")));
        using (var panelBitmap = new DashboardPanel())
            for (int i = 0; i < Gimmicks.Pages.Length; i++)
                panelBitmap.Render(widest with { Gimmick = i });
        Check(fits.All(f => f.Fit.Bottom <= DashboardPanel.GimmickPageBottom && !f.Fit.HintInSidebar) && DashboardPanel.TextOverflows.Count == 0,
            "All eight Gimmicks pages end above y " + DashboardPanel.GimmickPageBottom + " with the wrist hint in the top block and no text cut off (bottoms: " + string.Join(", ", fits.Select(f => $"{f.Page} {f.Fit.Bottom}")) + "): " +
            string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(6)));
    }

    private static void RubberBandStepperChecks()
    {
        int page = Gimmicks.RubberBandPage;
        using var window = new MainWindow(connectOnShow: false);
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + page);
        PanelState Press(DashboardAction action, int times)
        {
            for (int i = 0; i < times; i++) window.Act(action);
            return window.PanelStateNow;
        }
        // Springiness: the ladder 0, 1 .. 10, 15 .. 85, 90, 91 .. 100, stops at both ends, the settings follow.
        var s = Press(DashboardAction.RubberBandSpringinessDown, 1);
        bool springDown = s.RubberBandSpringiness == 45 && window.SettingsNow.RubberBandSpringiness == 45;
        var springLadder = Enumerable.Range(0, 11).Concat(Enumerable.Range(3, 15).Select(i => i * 5)).Concat(Enumerable.Range(90, 11)).ToList();
        bool springBottom = Press(DashboardAction.RubberBandSpringinessDown, 60).RubberBandSpringiness == 0;
        bool springUp = springLadder.Skip(1).All(rung => Press(DashboardAction.RubberBandSpringinessUp, 1).RubberBandSpringiness == rung && window.SettingsNow.RubberBandSpringiness == rung);
        bool springTop = Press(DashboardAction.RubberBandSpringinessUp, 5).RubberBandSpringiness == 100 && window.SettingsNow.RubberBandSpringiness == 100;
        bool springWalkDown = Enumerable.Reverse(springLadder).Skip(1).All(rung => Press(DashboardAction.RubberBandSpringinessDown, 1).RubberBandSpringiness == rung);
        Check(springDown && springBottom && springUp && springTop && springWalkDown, $"Springiness steps by 1 up to 10 and from 90 and by 5 between, 0 to 100 and back, stops at the ends, and the settings follow ({springDown}, {springBottom}, {springUp}, {springTop}, {springWalkDown})");
        // Band strength: the ladder 1, 2 .. 10, 15, 20 .. 85, 90, 91 .. 100 (default 10): single steps in the first and the last 10, 5 between, stops at 1 and 100, the settings follow.
        var ladder = new List<int> { 1 };
        for (int i = 2; i <= 10; i++) ladder.Add(i);
        for (int i = 15; i <= 85; i += 5) ladder.Add(i);
        for (int i = 90; i <= 100; i++) ladder.Add(i);
        int at = Press(DashboardAction.RubberBandStrengthDown, 200).RubberBandStrength;
        bool ladderUp = at == 1 && window.SettingsNow.RubberBandStrength == 1;
        for (int i = 1; i < ladder.Count; i++) ladderUp &= Press(DashboardAction.RubberBandStrengthUp, 1).RubberBandStrength == ladder[i] && window.SettingsNow.RubberBandStrength == ladder[i];
        bool strengthTop = Press(DashboardAction.RubberBandStrengthUp, 5).RubberBandStrength == 100 && window.SettingsNow.RubberBandStrength == 100;
        bool ladderDown = true;
        for (int i = ladder.Count - 2; i >= 0; i--) ladderDown &= Press(DashboardAction.RubberBandStrengthDown, 1).RubberBandStrength == ladder[i];
        bool strengthBottom = Press(DashboardAction.RubberBandStrengthDown, 5).RubberBandStrength == 1;
        var ten = Press(DashboardAction.RubberBandStrengthUp, 9);
        bool turn10 = ten.RubberBandStrength == 10 && Press(DashboardAction.RubberBandStrengthUp, 1).RubberBandStrength == 15 && Press(DashboardAction.RubberBandStrengthDown, 1).RubberBandStrength == 10 && Press(DashboardAction.RubberBandStrengthDown, 1).RubberBandStrength == 9;
        Press(DashboardAction.RubberBandStrengthUp, 1);
        Press(DashboardAction.RubberBandStrengthUp, 16); // 10 -> 90
        bool turn90 = window.PanelStateNow.RubberBandStrength == 90 && Press(DashboardAction.RubberBandStrengthUp, 1).RubberBandStrength == 91 && Press(DashboardAction.RubberBandStrengthDown, 1).RubberBandStrength == 90 && Press(DashboardAction.RubberBandStrengthDown, 1).RubberBandStrength == 85;
        // the pure helper alone, also off the ladder (a value that is not on it goes to the next rung in the direction)
        bool pure = AppSettings.StepRubberBandStrength(10, true) == 15 && AppSettings.StepRubberBandStrength(15, false) == 10 && AppSettings.StepRubberBandStrength(10, false) == 9 && AppSettings.StepRubberBandStrength(90, true) == 91 &&
            AppSettings.StepRubberBandStrength(91, false) == 90 && AppSettings.StepRubberBandStrength(90, false) == 85 && AppSettings.StepRubberBandStrength(1, false) == 1 && AppSettings.StepRubberBandStrength(100, true) == 100 &&
            AppSettings.StepRubberBandStrength(12, true) == 15 && AppSettings.StepRubberBandStrength(12, false) == 10 && AppSettings.StepRubberBandStrength(0, true) == 1;
        Check(ladderUp && strengthTop && ladderDown && strengthBottom && turn10 && turn90 && pure,
            $"Band strength steps by 1 inside 1..10 and 90..100 and by 5 between (1 .. 10, 15 .. 85, 90 .. 100, 10 <-> 15 and 90 <-> 91 included), stops at 1 and 100, and the settings follow (up {ladderUp}, top {strengthTop}, down {ladderDown}, bottom {strengthBottom}, 10 {turn10}, 90 {turn90}, pure {pure})");
        // Resistance and Gravity step like Space Drag's rows (same ResistanceStep / PercentStep rules; gravity only upward from 0, since the band has no upward pull).
        using var drag = new MainWindow(connectOnShow: false);
        drag.ApplySavedForTest(AppSettings.FreshDefaults with { Mode = TeleportMode.SpaceDrag, SpaceDragResistance = 0, SpaceDragGravity = 0 });
        var band = new MainWindow(connectOnShow: false);
        band.Act(DashboardAction.Gimmicks);
        band.Act(DashboardAction.GimmickItem + page);
        bool resistanceSame = true, gravitySame = true;
        for (int press = 0; press < 130; press++)
        {
            drag.Act(DashboardAction.ResistanceUp);
            band.Act(DashboardAction.RubberBandResistanceUp);
            band.Act(DashboardAction.RubberBandTurnResistanceUp);
            resistanceSame &= drag.PanelStateNow.Resistance == band.PanelStateNow.RubberBandResistance && drag.PanelStateNow.Resistance == band.PanelStateNow.RubberBandTurnResistance;
            drag.Act(DashboardAction.GravityUp);
            band.Act(DashboardAction.RubberBandGravityUp);
            gravitySame &= drag.PanelStateNow.Gravity == band.PanelStateNow.RubberBandGravity;
        }
        bool topsStay = band.PanelStateNow is { RubberBandResistance: 100, RubberBandTurnResistance: 100, RubberBandGravity: 100 } && band.SettingsNow is { RubberBandResistance: 100, RubberBandTurnResistance: 100, RubberBandGravity: 100 };
        for (int press = 0; press < 130; press++)
        {
            drag.Act(DashboardAction.ResistanceDown);
            band.Act(DashboardAction.RubberBandResistanceDown);
            band.Act(DashboardAction.RubberBandTurnResistanceDown);
            resistanceSame &= drag.PanelStateNow.Resistance == band.PanelStateNow.RubberBandResistance && drag.PanelStateNow.Resistance == band.PanelStateNow.RubberBandTurnResistance;
            drag.Act(DashboardAction.GravityDown);
            band.Act(DashboardAction.RubberBandGravityDown);
            gravitySame &= band.PanelStateNow.RubberBandGravity == Math.Max(0, drag.PanelStateNow.Gravity);
        }
        Check(resistanceSame && gravitySame && topsStay && band.PanelStateNow is { RubberBandResistance: 0, RubberBandTurnResistance: 0, RubberBandGravity: 0 },
            "Movement resistance, Rotation resistance and Gravity step exactly like Space Drag's rows (up to 100, down to 0) and stop at both ends");
        band.Dispose();
        drag.Dispose();
        // Drag multiplier in quarter steps (1..400, text like 3D Space Drag's), Acceleration strength by .25 (0 up).
        var dm = Press(DashboardAction.RubberBandDragUp, 1);
        bool dragUp = dm.RubberBandDragSteps == 9 && DashboardPanel.GimmickRows(dm)[6].Value == "2.25x" && window.SettingsNow.RubberBandDragSteps == 9;
        bool dragBottom = Press(DashboardAction.RubberBandDragDown, 20).RubberBandDragSteps == 1 && DashboardPanel.GimmickRows(window.PanelStateNow)[6].Value == "0.25x";
        bool dragTop = Press(DashboardAction.RubberBandDragUp, 500).RubberBandDragSteps == 400 && DashboardPanel.GimmickRows(window.PanelStateNow)[6].Value == "100x";
        bool accelBottom = Press(DashboardAction.RubberBandAccelerationDown, 9).RubberBandAcceleration == 0m;
        var ac = Press(DashboardAction.RubberBandAccelerationUp, 5);
        bool accelUp = ac.RubberBandAcceleration == 1.25m && DashboardPanel.GimmickRows(ac)[7].Value == "1.25x" && window.SettingsNow.RubberBandAcceleration == 1.25m;
        Check(dragUp && dragBottom && dragTop && accelBottom && accelUp, "Drag multiplier steps by a quarter between 0.25x and 100x, Acceleration strength by 0.25 from 0, and the settings follow");
        // The switches.
        window.Act(DashboardAction.RubberBandFloor);
        bool floorOff = window.PanelStateNow is { RubberBandFloor: false } && window.SettingsNow is { RubberBandFloor: false };
        window.Act(DashboardAction.RubberBandFloor);
        window.Act(DashboardAction.RubberBand3D);
        bool threeDOn = window.PanelStateNow is { RubberBandFloor: true, RubberBand3D: true } && window.SettingsNow is { RubberBandFloor: true, RubberBand3D: true };
        window.Act(DashboardAction.RubberBand3D);
        window.Act(DashboardAction.RubberBandReturnRotation);
        bool returnOff = window.PanelStateNow is { RubberBandReturnRotation: false } && window.SettingsNow is { RubberBandReturnRotation: false } && DashboardPanel.GimmickRows(window.PanelStateNow)[9] is { Enabled: true, On: false, Action: DashboardAction.RubberBandReturnRotation };
        window.Act(DashboardAction.RubberBandReturnRotation);
        bool returnOn = window.PanelStateNow is { RubberBandReturnRotation: true } && window.SettingsNow is { RubberBandReturnRotation: true };
        Check(floorOff && threeDOn && returnOff && returnOn && window.PanelStateNow is { RubberBand3D: false }, "The Floor collision, 3D mode and Return rotation switches flip their saved settings");
        // The band's steppers are its own: Space Drag's and 3D Space Drag's saved values stay.
        var own = window.SettingsNow;
        Check(own.SpaceDragResistance == AppSettings.FreshDefaults.SpaceDragResistance && own.SpaceDragGravity == AppSettings.FreshDefaults.SpaceDragGravity && own.SpaceDrag3DDragSteps == AppSettings.FreshDefaults.SpaceDrag3DDragSteps &&
            own.SpaceDrag3DAcceleration == AppSettings.FreshDefaults.SpaceDrag3DAcceleration && own.SpaceDrag == DragControls.Default,
            "Rubber Band's steppers change no Space Drag or 3D Space Drag value");

        // Triple press on a value: that stepper goes back to its default (the switches stay as they are).
        window.ApplySavedForTest(AppSettings.FreshDefaults with { RubberBandSpringiness = 60, RubberBandStrength = 90, RubberBandResistance = 50, RubberBandTurnResistance = 70, RubberBandGravity = 40, RubberBandFloor = false, RubberBandDragSteps = 20, RubberBandAcceleration = 3m, RubberBand3D = true });
        foreach (var minus in RubberBandStepActions.Where((_, i) => i % 2 == 0))
            for (int press = 0; press < 3; press++)
            {
                var point = GimmickValuePoint(window.PanelStateNow, minus);
                window.PointerAt(point, true);
                window.PointerAt(point, false);
            }
        Check(window.PanelStateNow is { RubberBandSpringiness: 50, RubberBandStrength: 50, RubberBandResistance: 0, RubberBandTurnResistance: 0, RubberBandGravity: 0, RubberBandDragSteps: 8, RubberBandAcceleration: 2m, RubberBandFloor: false, RubberBand3D: true, RubberBandReturnRotation: true } &&
            window.SettingsNow is { RubberBandSpringiness: 50, RubberBandStrength: 50, RubberBandResistance: 0, RubberBandTurnResistance: 0, RubberBandGravity: 0, RubberBandDragSteps: 8, RubberBandAcceleration: 2m },
            "Three presses on a Rubber Band value set that stepper back to its default (50 %, 50 %, 0 %, 0 %, 0 %, 2x, 2x) and leave the switches alone");

        // Hold repeat: every stepper is a step action, repeats on its own page only; Resistance and Gravity repeat at the percentage rate; a press steps once.
        bool repeats = RubberBandStepActions.All(action => MainWindow.IsStepAction(action) && window.RepeatAllowedNow(action));
        window.Act(DashboardAction.GimmickItem + Gimmicks.BobbingPage);
        bool onlyOnItsPage = RubberBandStepActions.All(action => !window.RepeatAllowedNow(action));
        window.Act(DashboardAction.GimmickItem + page);
        window.Act(DashboardAction.Settings);
        bool notInSettings = RubberBandStepActions.All(action => !window.RepeatAllowedNow(action));
        window.Act(DashboardAction.Settings);
        bool rates = new[] { DashboardAction.RubberBandResistanceDown, DashboardAction.RubberBandResistanceUp, DashboardAction.RubberBandTurnResistanceDown, DashboardAction.RubberBandTurnResistanceUp, DashboardAction.RubberBandGravityDown, DashboardAction.RubberBandGravityUp }.All(action => MainWindow.RepeatIntervalMs(action, 0) == 45) &&
            new[] { DashboardAction.RubberBandSpringinessUp, DashboardAction.RubberBandStrengthDown, DashboardAction.RubberBandDragUp, DashboardAction.RubberBandAccelerationUp }.All(action => MainWindow.RepeatIntervalMs(action, 0) == 90);
        window.HoldStepper(DashboardAction.RubberBandSpringinessUp);
        window.ReleaseStepper();
        Check(repeats && onlyOnItsPage && notInSettings && rates && window.PanelStateNow.RubberBandSpringiness == 55,
            "Rubber Band's steppers repeat while held on their own page only, both resistances and Gravity at the percentage rate, and one press steps once");
    }

    private static void RubberBandWristChecks()
    {
        int page = Gimmicks.RubberBandPage;
        int at = Array.FindIndex(WristMenu.Toggles, item => item.Toggle == WristToggle.RubberBand);
        Check(at == Array.FindIndex(WristMenu.Toggles, item => item.Toggle == WristToggle.Spiderman) + 1 && WristMenu.Toggles[at] == (WristToggle.RubberBand, "Rubber band", "Rubber band") &&
            WristMenu.Toggles[at + 1].Toggle == WristToggle.DirectWalk && WristMenu.Toggles[at + 2].Toggle == WristToggle.Freeze && WristMenu.Toggles[at + 3].Toggle == WristToggle.Swing && WristMenu.Toggles[at + 4].Toggle == WristToggle.NextWall && WristEntry.ForToggle(at).Key == "toggle:RubberBand" && WristEntry.ForToggle(at).Label == "Rubber band" &&
            !WristLayout.DefaultSlots().Contains("toggle:RubberBand") && !WristLayout.All.Entries.Any(entry => entry.Toggle == WristToggle.RubberBand) &&
            WristLayout.Palette(WristLayout.DefaultSlots(), null).Any(entry => entry.Toggle == WristToggle.RubberBand) && WristLayout.Catalog(null).Any(entry => entry.Key == "toggle:RubberBand") &&
            WristMenu.Toggles.Length == 19 && Enum.GetValues<WristToggle>().Length == 19,
            "The Rubber band button is in the wrist catalog right after Spiderman, before Direct walk, saved as toggle:RubberBand, optional (not in the default menu), and in the editor list");

        using var window = new MainWindow(connectOnShow: false);
        window.AssumeDriverReady(true);
        window.SetWristGrid(4, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:RubberBand", "toggle:Boundaries"]);
        var entry = window.WristLayoutNow.Entries.First(e => e.Toggle == WristToggle.RubberBand);
        bool offStart = !window.WristToggles().IsOn(WristToggle.RubberBand) && !window.WristToggles().IsUnavailable(WristToggle.RubberBand);
        window.Act(DashboardAction.ShowDragGrids);
        bool notBoundaries = !window.WristToggles().IsOn(WristToggle.RubberBand) && window.WristToggles().IsOn(WristToggle.Boundaries); // Show boundaries must not light it
        window.Act(DashboardAction.ShowDragGrids);
        var imageOff = window.WristImageKeyForTest();
        window.ActivateWrist(entry);
        var toggles = window.WristToggles();
        Check(offStart && notBoundaries && window.RubberBandSwitchedOn && window.IsGimmickOn && window.ActiveGimmick == Gimmicks.All[page] && toggles.IsOn(WristToggle.RubberBand) && !toggles.IsUnavailable(WristToggle.RubberBand) &&
            window.ReadyTextsForTest().Status == "Rubber Band on. You are anchored here." && !window.WristImageKeyForTest().Equals(imageOff),
            "The wrist Rubber band button turns it on and is lit while it is on (not by Show boundaries), with the on text and a new wrist picture");
        // Greyed by the same rules as the other gimmick toggles: the other features are unavailable, Show boundaries, Idle bobbing, the gimmick's own button and the Offset button are not.
        Check(new[] { WristToggle.FloorBounce, WristToggle.CeilingBounce, WristToggle.Walls, WristToggle.Upright, WristToggle.SmoothReset, WristToggle.RollForward45, WristToggle.RollBack45, WristToggle.RollForward90, WristToggle.RollBack90 }.All(toggles.IsUnavailable) &&
            !toggles.IsUnavailable(WristToggle.Boundaries) && !toggles.IsUnavailable(WristToggle.IdleBobbing) && !toggles.IsUnavailable(WristToggle.ResetOffset) && !toggles.IsUnavailable(WristToggle.DirectWalk) && !toggles.IsUnavailable(WristToggle.Australian),
            "While Rubber Band is on the other wrist features are greyed like for every gimmick (not Show boundaries, Idle bobbing, the gimmick buttons and Offset)");
        Check(Gimmicks.IsUsable(WristToggle.RubberBand, false, false) && Gimmicks.IsUsable(WristToggle.RubberBand, true, false) && Gimmicks.IsUsable(WristToggle.RubberBand, false, false, teleportMode: true) && Gimmicks.IsUsable(WristToggle.RubberBand, true, false, wallsMode: false),
            "The Rubber band button itself is always usable");
        window.ActivateWrist(entry);
        Check(!window.RubberBandSwitchedOn && !window.IsGimmickOn && !window.WristToggles().IsOn(WristToggle.RubberBand) && window.WristToggles().UnavailableMask == 0 && window.ReadyTextsForTest().Status == "Rubber Band off." &&
            window.WristImageKeyForTest().Equals(imageOff),
            "A second press turns Rubber Band off again (off text, nothing greyed, the old wrist picture)");

        // Exclusive with the other gimmicks: switching one on turns the other off.
        window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
        bool directOn = window.DirectWalkSwitchedOn && !window.RubberBandSwitchedOn;
        window.ActivateWrist(entry);
        bool bandTakesOver = window.RubberBandSwitchedOn && !window.DirectWalkSwitchedOn && window.ActiveGimmick == Gimmicks.All[page];
        window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
        bool directTakesBack = window.DirectWalkSwitchedOn && !window.RubberBandSwitchedOn && window.ReadyTextsForTest().Status == "Direct Walk on. Left stick walks, right stick turns.";
        Check(directOn && bandTakesOver && directTakesBack, "Rubber Band and Direct Walk are exclusive: each press turns the other one off");
    }

    private static void RubberBandOnOffChecks()
    {
        int page = Gimmicks.RubberBandPage;
        // On and off: stands in as Space Drag, uses no Space Drag tab value even with Keep active, turning it off brings the previous mode back, and it changes no saved setting.
        using var run = new MainWindow(connectOnShow: false);
        run.AssumeDriverReady(true);
        run.SelectMode(TeleportMode.SpaceDrag); // Space Drag's own values are the ones the tab holds
        run.Act(DashboardAction.KeepDragActive);
        for (int i = 0; i < 3; i++) { run.Act(DashboardAction.MultiplierUp); run.Act(DashboardAction.GravityUp); }
        run.SelectMode(TeleportMode.Flight);
        var before = run.SettingsNow;
        bool keepOn = before.KeepSpaceDragActive && before.SpaceDrag.Multiplier > DragControls.Default.Multiplier && before.SpaceDragGravity > 0 && !run.RubberBandSwitchedOn;
        run.Act(DashboardAction.GimmickToggle + page);
        bool on = run.RubberBandSwitchedOn && run.IsGimmickOn && run.ActiveGimmick == Gimmicks.All[page] && run.SettingsNow == before && run.SettingsNow.Mode == TeleportMode.Flight && run.PanelStateNow.Mode == TeleportMode.SpaceDrag &&
            run.ReadyTextsForTest() == ("Rubber Band on. You are anchored here.", "Rubber Band on. You are anchored here.") && !run.ShowDragGridsNow && !run.PageDragNow;
        bool noTabValues = !run.GimmickUsesDragTab && run.DragNow == DragControls.Default && run.SpaceDragGravityNow == AppSettings.FreshDefaults.SpaceDragGravity && run.SpaceDragResistanceNow == AppSettings.FreshDefaults.SpaceDragResistance &&
            !run.SpaceDragLockHeightNow && !run.KeepSpaceDragActiveNow;
        run.Act(DashboardAction.GimmickToggle + page);
        bool off = !run.RubberBandSwitchedOn && !run.IsGimmickOn && run.PanelStateNow.Mode == TeleportMode.Flight && run.SettingsNow == before && run.ReadyTextsForTest().Status == "Rubber Band off." &&
            run.DragNow == run.SettingsNow.SpaceDrag && run.SpaceDragGravityNow == before.SpaceDragGravity;
        Check(keepOn && on && noTabValues && off,
            $"Rubber Band stands in as Space Drag, changes no saved setting, ignores the Space Drag tab's values even with Keep active, and turning it off brings the previous mode back (keep {keepOn}, on {on}, tab {noTabValues}, off {off})");
        // Contrast: Australian mode with Keep active does use the tab's values.
        run.Act(DashboardAction.GimmickToggle + Gimmicks.AustralianPage);
        bool australianUsesTab = run.GimmickUsesDragTab && run.DragNow == run.SettingsNow.SpaceDrag;
        run.Act(DashboardAction.GimmickToggle + Gimmicks.AustralianPage);
        Check(australianUsesTab, "The other gimmicks still use the Space Drag tab's values with Keep active on");
        // Its page with the gimmick off works like the selected mode (like Direct Walk's): no Space Drag is forced there, no Space Drag boundaries are hidden.
        run.Act(DashboardAction.Gimmicks);
        run.Act(DashboardAction.GimmickItem + page);
        bool pageLikeMode = !run.PageDragNow && run.PanelStateNow.Mode == TeleportMode.Flight;
        Check(pageLikeMode, "Rubber Band's page leaves the selected mode in charge while the gimmick is off, even with Keep Space Drag active");

        // A mode choice or another gimmick ends it; Stop is safe to call again.
        using var ends = new MainWindow(connectOnShow: false);
        ends.AssumeDriverReady(true);
        ends.Act(DashboardAction.GimmickToggle + page);
        ends.SelectMode(TeleportMode.Circle);
        bool modeEnds = !ends.RubberBandSwitchedOn && !ends.IsGimmickOn && ends.PanelStateNow.Mode == TeleportMode.Circle && ends.ReadyTextsForTest().Status == "Rubber Band off.";
        ends.Act(DashboardAction.GimmickToggle + page);
        ends.Act(DashboardAction.GimmickToggle + Gimmicks.AustralianPage);
        bool gimmickEnds = !ends.RubberBandSwitchedOn && ends.AustralianSwitchedOn && ends.ActiveGimmick == Gimmicks.All[Gimmicks.AustralianPage];
        ends.StopRubberBand();
        ends.StopRubberBand();
        Check(modeEnds && gimmickEnds && !ends.RubberBandSwitchedOn && ends.AustralianSwitchedOn, "Picking a mode or switching another gimmick on ends Rubber Band; stopping it twice changes nothing");

        // CannotStart: no driver, then a driver without the band block (refused with the update text), then one with it.
        using var noDriver = new MainWindow(connectOnShow: false);
        bool noText = noDriver.RubberBandCannotStart == "Rubber Band needs the SteamVR driver.";
        noDriver.Act(DashboardAction.GimmickToggle + page);
        bool refused = !noDriver.RubberBandSwitchedOn && !noDriver.IsGimmickOn && noDriver.ReadyTextsForTest() == ("Rubber Band needs the SteamVR driver.", "Rubber Band needs the SteamVR driver.");
        noDriver.AssumeDriverReady(false);
        bool notReady = noDriver.RubberBandCannotStart == "Rubber Band needs the SteamVR driver.";
        noDriver.AssumeDriverReady(true);
        bool assumed = noDriver.RubberBandCannotStart is null && Gimmicks.All[page].CannotStart(noDriver) is null;
        Check(noText && refused && notReady && assumed, "Rubber Band refuses to start without the SteamVR driver (\"Rubber Band needs the SteamVR driver.\") and starts when the driver is ready");
        using var older = new FlightStandIn(size: 760, flightVersion: 3, turnVersion: 2);
        using var olderWindow = new MainWindow(connectOnShow: false);
        olderWindow.UseDriverForTest(older.Driver);
        olderWindow.Act(DashboardAction.GimmickToggle + page);
        const string updateText = "Rubber Band needs the updated driver. Restart SteamVR.";
        Check(older.Driver.Ready && !older.Driver.SupportsBand && olderWindow.RubberBandCannotStart == updateText && !olderWindow.RubberBandSwitchedOn && !olderWindow.IsGimmickOn &&
            olderWindow.ReadyTextsForTest() == (updateText, updateText),
            "A driver without the band block (the 760-byte channel) is refused with \"Rubber Band needs the updated driver. Restart SteamVR.\"");
        using var current = new FlightStandIn(size: 840, flightVersion: 3, turnVersion: 4, bandVersion: 3);
        using var currentWindow = new MainWindow(connectOnShow: false);
        currentWindow.UseDriverForTest(current.Driver);
        bool canStart = current.Driver.Ready && current.Driver.SupportsBand && currentWindow.RubberBandCannotStart is null;
        currentWindow.Act(DashboardAction.GimmickToggle + page);
        // The block is first written by the tick, so without a tick the epoch is still 0 at the start and after the stop, and the stop takes the band back (zeros).
        bool started = currentWindow.RubberBandSwitchedOn && currentWindow.IsGimmickOn && current.View.ReadInt32(768) == 0;
        currentWindow.Act(DashboardAction.GimmickToggle + page);
        Check(canStart && started && !currentWindow.RubberBandSwitchedOn && current.View.ReadInt32(768) == 0 && current.View.ReadInt32(772) == 0,
            "With the 840-byte channel Rubber Band starts and stops; the stop leaves the band block at epoch 0");
    }
}
