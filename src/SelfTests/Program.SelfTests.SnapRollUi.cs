// Self-tests: Snap Roll settings (defaults, round trip, clamps, the three-generation migration), its Gimmicks page and the wrist buttons.
using System.Numerics;

internal static partial class Program
{
    private static void SnapRollSettingsChecks()
    {
        Check(new AppSettings() is { SnapRollPivot: DragPivot.Headset, SnapRollInstant: false, SnapRollMs: 2000, SomersaultPivot: null, SomersaultInstant: null, SomersaultMs: null, BarrelRollPivot: null } &&
            AppSettings.FreshDefaults is { SnapRollPivot: DragPivot.Headset, SnapRollInstant: false, SnapRollMs: 2000 } &&
            new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true) is { SnapRollPivot: DragPivot.Headset, SnapRollInstant: false, SnapRollMs: 2000 } &&
            AppSettings.DefaultSnapRollMs == 2000 && AppSettings.MinSnapRollMs == 50 && AppSettings.MaxSnapRollMs == 600000 && AppSettings.SnapRollStepMs == 50 &&
            new AppSettings().SnapRollDelayMs == 1500 && AppSettings.FreshDefaults.SnapRollDelayMs == 1500 && new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true).SnapRollDelayMs == 1500 && AppSettings.DefaultSnapRollDelayMs == 1500 && AppSettings.MaxSnapRollDelayMs == 600000,
            "Snap Roll's defaults (rotation point Headset, Smooth, roll time 2000 ms, delay 1500 ms) are the same in the settings, a fresh install and the panel state; the roll time goes up to 600000 ms");

        string path = Path.Combine(Path.GetTempPath(), $"space-teleporter-snaproll-{Guid.NewGuid():N}.json");
        try
        {
            // The user's real file (from the Somersault days): Tracker 3, Smooth, 500 ms and the wrist slots Somersault, Roll forward 90, Roll back 90.
            File.WriteAllText(path, """
                {
                  "SomersaultPivot": 5, "SomersaultInstant": false, "SomersaultMs": 500,
                  "WristMenuSlots": ["SpaceDrag", "Fly", "toggle:Somersault", "toggle:RollForward90", "toggle:RollBack90", null, "toggle:Walls"]
                }
                """);
            var migrated = new SettingsFile(path).Load();
            using var window = new MainWindow(connectOnShow: false);
            window.ApplySavedForTest(migrated);
            var kinds = window.WristLayoutNow.Entries.Where(entry => entry.Toggle is not null).Select(entry => entry.Toggle!.Value).ToArray();
            Check(migrated.SnapRollPivot == DragPivot.FirstTracker + 2 && !migrated.SnapRollInstant && migrated.SnapRollMs == 500 && migrated.SomersaultPivot is null && migrated.SomersaultMs is null && migrated.SomersaultInstant is null &&
                migrated.WristMenuSlots!.SequenceEqual(["SpaceDrag", "Flight", null, "toggle:RollForward90", "toggle:RollBack90", null, "toggle:Walls"]) &&
                window.SettingsNow.SnapRollPivot == DragPivot.FirstTracker + 2 && window.SettingsNow is { SnapRollInstant: false, SnapRollMs: 500 } && kinds.SequenceEqual([WristToggle.RollForward90, WristToggle.RollBack90, WristToggle.Walls]),
                "The Somersault settings file loads as Snap Roll with Tracker 3, Smooth, 500 ms; the Somersault wrist button is dropped (its slot is empty) and the Roll buttons stay");
            new SettingsFile(path).Save(migrated);
            string written = File.ReadAllText(path);
            Check(!written.Contains("Somersault") && !written.Contains("BarrelRoll") && written.Contains("SnapRollPivot") && written.Contains("SnapRollMs"), "A migrated file is written with the Snap Roll names only (no Somersault or Barrel Roll key comes back)");

            // The oldest generation: Barrel Roll keys and buttons (Roll right / left became forward / back, its on/off button is dropped).
            File.WriteAllText(path, """
                {
                  "BarrelRollPivot": 5, "BarrelRollInstant": true, "BarrelRollMs": 700,
                  "WristMenuSlots": ["SpaceDrag", "toggle:BarrelRoll", "toggle:RollRight90", "toggle:RollLeft90", "toggle:RollRight45", "toggle:RollLeft45"]
                }
                """);
            var oldest = new SettingsFile(path).Load();
            Check(oldest is { SnapRollInstant: true, SnapRollMs: 700, BarrelRollPivot: null, BarrelRollMs: null, SomersaultMs: null } && oldest.SnapRollPivot == DragPivot.FirstTracker + 2 &&
                oldest.WristMenuSlots!.SequenceEqual(["SpaceDrag", null, "toggle:RollForward90", "toggle:RollBack90", "toggle:RollForward45", "toggle:RollBack45"]),
                "A Barrel Roll file loads as Snap Roll too (keys and Roll right / left buttons), its on/off button is dropped");

            // Precedence: Snap Roll keys win over Somersault keys, which win over Barrel Roll keys.
            File.WriteAllText(path, "{ \"SnapRollMs\": 900, \"SnapRollPivot\": 2, \"SnapRollInstant\": false, \"SomersaultMs\": 100, \"SomersaultPivot\": 5, \"SomersaultInstant\": true, \"BarrelRollMs\": 200, \"BarrelRollPivot\": 4, \"BarrelRollInstant\": true }");
            var all = new SettingsFile(path).Load();
            File.WriteAllText(path, "{ \"SomersaultMs\": 1100, \"SomersaultPivot\": 2, \"SomersaultInstant\": true, \"BarrelRollMs\": 200, \"BarrelRollPivot\": 5, \"BarrelRollInstant\": false }");
            var two = new SettingsFile(path).Load();
            Check(all is { SnapRollMs: 900, SnapRollInstant: false } && all.SnapRollPivot == DragPivot.Headset && two is { SnapRollMs: 1100, SnapRollInstant: true } && two.SnapRollPivot == DragPivot.Headset,
                "Snap Roll keys win over Somersault keys, and those over Barrel Roll keys");
        }
        finally { File.Delete(path); }

        string roundPath = Path.Combine(Path.GetTempPath(), $"space-teleporter-snaproll-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(roundPath);
            file.Save(new AppSettings { SnapRollPivot = DragPivot.FirstTracker + 2, SnapRollInstant = true, SnapRollMs = 1250 });
            bool roundTrip = file.Load() is { SnapRollPivot: var pivot, SnapRollInstant: true, SnapRollMs: 1250 } && pivot == DragPivot.FirstTracker + 2;
            using var loaded = new MainWindow(connectOnShow: false);
            loaded.ApplySavedForTest(file.Load());
            bool applied = loaded.SettingsNow is { SnapRollInstant: true, SnapRollMs: 1250 } && loaded.SettingsNow.SnapRollPivot == DragPivot.FirstTracker + 2 && loaded.PanelStateNow is { SnapRollInstant: true, SnapRollMs: 1250 };
            using var clamped = new MainWindow(connectOnShow: false);
            clamped.ApplySavedForTest(AppSettings.FreshDefaults with { SnapRollMs = 9999999, SnapRollPivot = (DragPivot)9999 });
            using var tooLow = new MainWindow(connectOnShow: false);
            tooLow.ApplySavedForTest(AppSettings.FreshDefaults with { SnapRollMs = -5 });
            file.Save(new AppSettings());
            Check(roundTrip && applied && clamped.SettingsNow is { SnapRollMs: 600000, SnapRollPivot: DragPivot.Headset } && tooLow.SettingsNow.SnapRollMs == 50 &&
                file.Load() is { SnapRollPivot: DragPivot.Headset, SnapRollInstant: false, SnapRollMs: 2000 } && typeof(AppSettings).GetProperties().All(property => property.Name is not ("SnapRollMode" or "SomersaultMode")),
                "Snap Roll's rotation point, rotation and roll time survive a reload, bad values are clamped when the window loads them, and there is no on-state to save");
        }
        finally { File.Delete(roundPath); }

        using var window2 = new MainWindow(connectOnShow: false);
        int page = Gimmicks.SnapRollPage;
        window2.Act(DashboardAction.Gimmicks);
        window2.Act(DashboardAction.GimmickItem + page);
        window2.Act(DashboardAction.SnapRollTimeUp);
        bool up = window2.PanelStateNow.SnapRollMs == 2050;
        for (int i = 0; i < 100; i++) window2.Act(DashboardAction.SnapRollTimeUp);
        bool past3000 = window2.PanelStateNow.SnapRollMs == 7050; // no 3000 ms cap any more
        window2.ApplySavedForTest(window2.SettingsNow with { SnapRollMs = 599950 });
        window2.Act(DashboardAction.SnapRollTimeUp);
        bool atTop = window2.PanelStateNow.SnapRollMs == 600000;
        window2.Act(DashboardAction.SnapRollTimeUp);
        bool top = past3000 && atTop && window2.PanelStateNow.SnapRollMs == 600000 && window2.SettingsNow.SnapRollMs == 600000;
        window2.ApplySavedForTest(window2.SettingsNow with { SnapRollMs = 3000 });
        window2.Act(DashboardAction.SnapRollTimeUp);
        top &= window2.PanelStateNow.SnapRollMs == 3050;
        window2.ApplySavedForTest(window2.SettingsNow with { SnapRollMs = 5000 });
        for (int i = 0; i < 100; i++) window2.Act(DashboardAction.SnapRollTimeDown);
        bool bottom = window2.PanelStateNow.SnapRollMs == 50;
        window2.Act(DashboardAction.SnapRollTimeUp);
        var value = GimmickValuePoint(window2.PanelStateNow, DashboardAction.SnapRollTimeDown);
        for (int press = 0; press < 3; press++)
        {
            window2.PointerAt(value, true);
            window2.PointerAt(value, false);
        }
        bool reset = window2.PanelStateNow.SnapRollMs == 2000;
        bool repeats = MainWindow.IsStepAction(DashboardAction.SnapRollTimeDown) && MainWindow.IsStepAction(DashboardAction.SnapRollTimeUp) &&
            window2.RepeatAllowedNow(DashboardAction.SnapRollTimeUp) && window2.RepeatAllowedNow(DashboardAction.SnapRollTimeDown);
        window2.Act(DashboardAction.SnapRollRotation);
        bool instantStops = window2.PanelStateNow.SnapRollInstant && !window2.RepeatAllowedNow(DashboardAction.SnapRollTimeUp);
        window2.Act(DashboardAction.SnapRollRotation);
        window2.Act(DashboardAction.GimmickItem);
        bool onlyOnItsPage = !window2.RepeatAllowedNow(DashboardAction.SnapRollTimeUp) && window2.PanelStateNow.SnapRollInstant == false;
        Check(up && top && bottom && reset && repeats && instantStops && onlyOnItsPage,
            "Roll time steps by 50 ms between 50 and 600000 (3000 up gives 3050), resets to 2000 by three presses, repeats while held on its page (not while Rotation is Instant), and Rotation toggles Smooth and Instant");

        window2.Act(DashboardAction.GimmickItem + page);
        var before = window2.PanelStateNow.RotationPivot;
        window2.Act(DashboardAction.SnapRollPivot);
        var first = window2.PanelStateNow.SnapRollPivot;
        window2.Act(DashboardAction.SnapRollPivot);
        var second = window2.PanelStateNow.SnapRollPivot;
        window2.Act(DashboardAction.SnapRollPivot);
        Check(first == DragPivot.RightController && second == DragPivot.LeftController && window2.PanelStateNow.SnapRollPivot == DragPivot.Headset && window2.PanelStateNow.RotationPivot == before,
            "Snap Roll's rotation point cycles through the controllers (and any trackers) and never touches the Space Drag rotation pivot");
    }

    private static void SnapRollPageChecks()
    {
        int page = Gimmicks.SnapRollPage;
        Check(page == Gimmicks.All.Length + 3 && page == Gimmicks.Pages.Length - 1 && Gimmicks.BobbingPage == Gimmicks.All.Length && Gimmicks.SmoothResetPage == Gimmicks.All.Length + 1 && Gimmicks.ResetOffsetPage == Gimmicks.All.Length + 2 && Gimmicks.Pages.Length == Gimmicks.All.Length + 4 &&
            Gimmicks.Pages[page].Name == "Snap Roll" && Gimmicks.Pages[Gimmicks.BobbingPage].Name == "Idle Bobbing" && Gimmicks.Pages[Gimmicks.SmoothResetPage].Name == "Smooth Reset" &&
            Gimmicks.For(WristToggle.RollForward90) is null && !Gimmicks.All.Any(gimmick => gimmick.Name.Contains("Roll") || gimmick.Name.Contains("Somersault")) && Gimmicks.Pages.Length <= DashboardPanel.MaxGimmicks &&
            Gimmicks.Pages[page].Description == "Rotates you around your headset, a controller or a tracker: 45° or 90° per press of a wrist + / − button. Works in every mode, and presses add up. Reset or the wrist Upright button puts you level again." &&
            Gimmicks.Pages[page].WristHint == "Add the +45°, −45°, +90° and −90° buttons in Settings > Wrist menu settings > Customize > Edit layout.",
            "Snap Roll is the last page of the Gimmicks list (after Reset Offset), not a gimmick, with the agreed description and hint; Idle Bobbing and Smooth Reset have their old places");

        using var window = new MainWindow(connectOnShow: false);
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + page);
        var shown = window.PanelStateNow with { TrackerNames = ["Vive Tracker 3.0 (LHR-0A1B2C3D)", "Tundra Tracker (LHR-9F8E7D6C)"] };
        var instant = shown with { SnapRollInstant = true };
        bool hits = new[] { DashboardAction.SnapRollPivot, DashboardAction.SnapRollRotation, DashboardAction.SnapRollTimeDown, DashboardAction.SnapRollTimeUp, DashboardAction.GimmickItem + page, DashboardAction.GimmickItem + Gimmicks.SmoothResetPage }
            .All(action => ClickCentreGives(shown, action));
        bool noToggleButton = true;
        foreach (var state in new[] { shown, instant })
            for (int y = 0; y < 800 && noToggleButton; y += 6)
                for (int x = 0; x < DashboardPanel.Width; x += 6)
                    if (DashboardPanel.HitTest(new PointF(x, y), state) is >= DashboardAction.GimmickToggle and < DashboardAction.GimmickToggle + DashboardPanel.MaxGimmicks) { noToggleButton = false; break; }
        bool dimmed = !HasTarget(instant, DashboardAction.SnapRollTimeDown) && !HasTarget(instant, DashboardAction.SnapRollTimeUp) && HasTarget(instant, DashboardAction.SnapRollRotation) && HasTarget(instant, DashboardAction.SnapRollPivot);
        var rows = DashboardPanel.GimmickRows(shown);
        bool own = rows.Count == 7 && rows[0].Action == DashboardAction.SnapRollDirection && rows[1].Action == DashboardAction.SnapRollAbsolute && rows[2].Action == DashboardAction.SnapRollPivot && rows[3].Action == DashboardAction.SnapRollOffsetDown && rows[4].Action == DashboardAction.SnapRollRotation && rows[5].Kind == RowKind.Stepper && rows[5].Label == "Roll time (ms)" &&
            rows[6].Kind == RowKind.Stepper && rows[6].Label == "Delay (ms)" &&!rows.Any(row => row.Label.Contains("bobbing", StringComparison.OrdinalIgnoreCase));
        bool segment = rows.Any(row => row.Kind == RowKind.Segment && row.Value == "Smooth|Instant" && !row.On) && DashboardPanel.GimmickRows(instant).Any(row => row.Kind == RowKind.Segment && row.On) &&
            rows.Any(row => row.Kind == RowKind.Stepper && row.Enabled) && DashboardPanel.GimmickRows(instant).Any(row => row.Kind == RowKind.Stepper && !row.Enabled);
        string hint = DashboardPanel.GimmickHintText(shown) + " | " + DashboardPanel.GimmickHintText(shown with { SnapRollPivot = DragPivot.FirstTracker + 1 }) + " | " + DashboardPanel.GimmickHintText(shown with { SnapRollPivot = DragPivot.FirstTracker + 5 }) +
            " | " + DashboardPanel.GimmickHintText(shown with { TrackerNames = [] });
        bool hints = hint.Contains("Tracker 2: Tundra Tracker (LHR-9F8E7D6C)") && hint.Contains("Tracker 6 is not connected. Rolls are refused until it is connected.") && hint.Contains("2 SteamVR trackers connected. Click to cycle.") &&
            hint.Contains("No SteamVR trackers connected.");
        DashboardPanel.TextOverflows.Clear();
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            foreach (var state in new[] { shown, instant, shown with { SnapRollPivot = DragPivot.FirstTracker + 1, SnapRollMs = 600000, SnapRollDelayMs = 600000 }, shown with { SnapRollPivot = DragPivot.LeftController }, shown with { SnapRollPivot = DragPivot.RightController },
                shown with { SnapRollPivot = DragPivot.FirstTracker + 40, TrackerNames = [] } })
                DashboardPanel.DrawSnapRollPage(graphics, state);
        Check(hits && noToggleButton && dimmed && own && segment && hints && DashboardPanel.TextOverflows.Count == 0,
            "Snap Roll's page has its own rows (rotation point, the Smooth / Instant chips, Roll time dimmed and silent while Instant), the tracker hints, no on/off button, and every text fits: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(6)));

        DashboardPanel.TextOverflows.Clear();
        using (var panelBitmap = new DashboardPanel())
            for (int i = 0; i < Gimmicks.Pages.Length; i++)
                panelBitmap.Render(shown with { Gimmick = i });
        Check(DashboardPanel.TextOverflows.Count == 0, "The Gimmicks page with eight entries fits on every page (the wrist hint stands in the top block): " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(6)));
    }

    private static void SnapRollWristChecks()
    {
        WristToggle[] rolls = [WristToggle.RollForward45, WristToggle.RollBack45, WristToggle.RollForward90, WristToggle.RollBack90];
        string[] labels = ["+45°", "−45°", "+90°", "−90°"];
        string[] names = ["Roll +45°", "Roll −45°", "Roll +90°", "Roll −90°"];
        bool enumShape = (int)WristToggle.SmoothReset == 10 && (int)WristToggle.RollForward45 == 11 && (int)WristToggle.RollBack45 == 12 && (int)WristToggle.RollForward90 == 13 && (int)WristToggle.RollBack90 == 14 &&
            !Enum.GetNames<WristToggle>().Any(name => name.Contains("Somersault")) && (int)WristToggle.Australian == 5 && (int)WristToggle.DirectWalk == 8;
        var catalog = WristLayout.Catalog(null);
        bool listed = !catalog.Any(entry => entry.Key.Contains("Somersault")) && rolls.Select((toggle, i) => catalog.Any(entry => entry.Toggle == toggle && entry.Label == labels[i] && entry.Key == "toggle:" + toggle)).All(found => found) &&
            rolls.Select((toggle, i) => WristMenu.Toggles.Any(item => item.Toggle == toggle && item.Label == labels[i] && item.Name == names[i])).All(found => found) &&
            WristMenu.Toggles[^4..].Select(item => item.Toggle).SequenceEqual(rolls) && WristLayout.DefaultSlots().All(key => key is null || !key.Contains("Roll")) && Gimmicks.For(WristToggle.RollForward45) is null;
        Check(enumShape && listed, "The wrist catalog has no Somersault button, the four Roll buttons come last with their labels, are in the editor list and not in the default layout");

        // IsUsable: usable in every mode with no gimmick on (teleport modes and modes without walls too), greyed with any gimmick on.
        bool usable = rolls.All(toggle => Gimmicks.IsUsable(toggle, false, false) && Gimmicks.IsUsable(toggle, false, false, wallsMode: false, teleportMode: true) && Gimmicks.IsUsable(toggle, false, false, wallsMode: true, placing: true) &&
            !Gimmicks.IsUsable(toggle, true, false) && !Gimmicks.IsUsable(toggle, true, true));
        Check(usable, "The Roll buttons are usable in every mode with no gimmick on (the teleport modes too) and greyed with a gimmick on");

        using var rig = SnapRig();
        var window = rig.Window;
        window.SetWristGrid(4, 2, ["SpaceDrag", "toggle:Australian", "toggle:Walls", "toggle:FloorBounce", "toggle:RollForward45", "toggle:RollBack45", "toggle:RollForward90", "toggle:RollBack90"]);
        foreach (var mode in Enum.GetValues<TeleportMode>())
        {
            window.SelectMode(mode);
            var toggles = window.WristToggles();
            Check(rolls.All(toggle => !toggles.IsUnavailable(toggle) && !toggles.IsOn(toggle)), $"{mode}: the Roll buttons are usable and never lit");
        }
        window.SelectMode(TeleportMode.SpaceDrag);
        var entry = window.WristLayoutNow.Entries.First(e => e.Toggle == WristToggle.RollForward90);
        window.ActivateWrist(entry);
        window.ActivateWrist(window.WristLayoutNow.Entries.First(e => e.Toggle == WristToggle.RollBack45));
        bool queued = window.SnapRollerForTest.Queued == 2;
        SnapRun(rig);
        window.ActivateWrist(window.WristLayoutNow.Entries.First(e => e.Toggle == WristToggle.Australian));
        var on = window.WristToggles();
        bool greyWithGimmick = rolls.All(toggle => on.IsUnavailable(toggle) && !on.IsOn(toggle));
        window.ActivateWrist(entry);
        Check(queued && greyWithGimmick && window.SnapRollerForTest.Queued == 0 && !window.SnapRollerForTest.Busy, "On the wrist a Roll press queues that roll, and with a gimmick on the buttons are grey and a press does nothing");
    }
}
