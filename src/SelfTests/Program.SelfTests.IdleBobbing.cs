// Program: self-test checks for Idle Bobbing: the global switch, its migration, its Gimmicks page, the wrist toggle and the bobbing time.

internal static partial class Program
{
    private static void TestIdleBobbing(SelfTestContext ctx)
    {
        var room = new DragWall[]
        {
            new(new(0, 4, -2), new(0, 0, 1)), new(new(2, 4, 0), new(-1, 0, 0)), new(new(0, 4, 2), new(0, 0, -1)), new(new(-2, 4, 0), new(1, 0, 0))
        };
        var panel = ctx.Panel;

        // Migration: an old file's three per-mode switches and intensities become the one switch (on when any was) and the saved mode's intensity; time is 6.0 s.
        string path = Path.Combine(Path.GetTempPath(), $"space-teleporter-bobbing-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            File.WriteAllText(path, "{\"Mode\":\"Fly\",\"IdleHoverBobbing\":true,\"HoverBobbingIntensity\":15,\"SpaceDragIdleHoverBobbing\":true,\"SpaceDragHoverBobbingIntensity\":10,\"Drag3DIdleHoverBobbing\":true,\"Drag3DHoverBobbingIntensity\":10}");
            var owner = file.Load();
            File.WriteAllText(path, "{\"Mode\":\"ControllerTurn\",\"SpaceDragIdleHoverBobbing\":false,\"Drag3DIdleHoverBobbing\":true,\"Drag3DHoverBobbingIntensity\":7,\"SpaceDragHoverBobbingIntensity\":3,\"HoverBobbingIntensity\":12}");
            var turn = file.Load();
            File.WriteAllText(path, "{\"Mode\":\"Normal\",\"SpaceDragHoverBobbingIntensity\":4}");
            var normal = file.Load();
            File.WriteAllText(path, "{\"Mode\":\"Fly\",\"IdleBobbing\":false,\"BobbingIntensity\":1500,\"BobbingTimeTenths\":0,\"IdleHoverBobbing\":true}");
            var newer = file.Load();
            // What the app saves after loading it: the new values only (its settings never set the old ones).
            file.Save(new AppSettings { Mode = owner.Mode, IdleBobbing = owner.IdleBobbingSaved, BobbingIntensity = owner.BobbingIntensitySaved, BobbingTimeTenths = owner.BobbingTimeTenthsSaved });
            string written = File.ReadAllText(path);
            Check(owner is { IdleBobbingSaved: true, BobbingIntensitySaved: 15, BobbingTimeTenthsSaved: 60 } && turn is { IdleBobbingSaved: true, BobbingIntensitySaved: 7 } &&
                normal is { IdleBobbingSaved: false, BobbingIntensitySaved: 4, BobbingTimeTenthsSaved: 60 } && newer is { IdleBobbingSaved: false, BobbingIntensitySaved: 1000, BobbingTimeTenthsSaved: 1 } &&
                AppSettings.FreshDefaults is { IdleBobbingSaved: false, BobbingIntensitySaved: 10, BobbingTimeTenthsSaved: 60 } &&
                !written.Contains("HoverBobbing") && file.Load() is { IdleBobbing: true, BobbingIntensity: 15, BobbingTimeTenths: 60 },
                "Old per-mode bobbing settings migrate to one switch (on when any was on), the saved mode's intensity and 6.0 s; new values are clamped and the old names are never written");
        }
        finally { File.Delete(path); }

        // Idle bobbing is one switch, whatever the mode or gimmick; it is no gimmick (not in the exclusive set) and its wrist toggle is never greyed.
        using var window = new MainWindow(connectOnShow: false);
        window.AssumeDriverReady(true);
        window.SetSpidermanWalls(room);
        window.SetWristGrid(4, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:Australian", "toggle:IdleBobbing"]);
        var australianEntry = window.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Australian);
        var bobbingEntry = window.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.IdleBobbing);
        bool notAGimmick = Gimmicks.For(WristToggle.IdleBobbing) is null && !Gimmicks.All.Any(gimmick => gimmick.Toggle == WristToggle.IdleBobbing) &&
            Gimmicks.Pages.Length == Gimmicks.All.Length + 4 && Gimmicks.Pages[Gimmicks.BobbingPage].Name == "Idle Bobbing" && Gimmicks.All[0].Toggle == WristToggle.Australian &&
            Gimmicks.All[1].Toggle == WristToggle.Spiderman && !window.IsGimmickOn && window.ActiveGimmick is null;
        window.ActivateWrist(bobbingEntry);
        bool onAlone = window.BobbingNow && window.WristToggles().IsOn(WristToggle.IdleBobbing) && !window.IsGimmickOn && window.ActiveGimmick is null && window.SettingsNow.IdleBobbing == true;
        window.Act(DashboardAction.GimmickToggle + Gimmicks.BobbingPage); // not a gimmick: nothing happens
        bool pressDoesNothing = !window.IsGimmickOn && window.BobbingNow;

        // With Australian on (Keep Space Drag active off) bobbing stays on, the wrist button stays usable and turns it off and on; Australian stays on.
        window.ActivateWrist(australianEntry);
        bool australianKeeps = window.IsGimmickOn && !window.KeepSpaceDragActiveNow && window.BobbingNow && !window.WristToggles().IsUnavailable(WristToggle.IdleBobbing) && window.WristToggles().IsOn(WristToggle.IdleBobbing);
        window.ActivateWrist(bobbingEntry);
        bool australianOff = window.AustralianSwitchedOn && !window.BobbingNow && !window.WristToggles().IsOn(WristToggle.IdleBobbing) && !window.WristToggles().IsUnavailable(WristToggle.IdleBobbing);
        window.Act(DashboardAction.WristBobbingAll);
        bool australianOn = window.AustralianSwitchedOn && window.BobbingNow && window.ActiveGimmick == Gimmicks.All[0];

        // Spiderman replaces Australian; bobbing stays on and turning it off leaves Spiderman on.
        window.Act(DashboardAction.GimmickToggle + 1);
        bool spiderman = window.SpidermanSwitchedOn && !window.AustralianSwitchedOn && window.BobbingNow && !window.KeepSpaceDragActiveNow && !window.WristToggles().IsUnavailable(WristToggle.IdleBobbing);
        window.ActivateWrist(bobbingEntry);
        bool spidermanStill = window.SpidermanSwitchedOn && !window.BobbingNow;
        window.ActivateWrist(bobbingEntry);
        window.Act(DashboardAction.GimmickToggle + 1);
        Check(notAGimmick && onAlone && pressDoesNothing && australianKeeps && australianOff && australianOn && spiderman && spidermanStill && !window.IsGimmickOn,
            "Idle Bobbing is not an exclusive gimmick: it is on or off with every mode and with Australian or Spiderman mode (Keep active off), never greyed, and turns no gimmick on or off");

        // The Idle Bobbing page (seventh in the list): its button, then both steppers (never grey, also while off), clamping and the triple-press reset.
        using var page = new MainWindow(connectOnShow: false);
        page.SelectMode(TeleportMode.Flight);
        page.Act(DashboardAction.Gimmicks);
        page.Act(DashboardAction.GimmickItem + Gimmicks.BobbingPage);
        var off = page.PanelStateNow;
        bool pageOpen = off is { GimmicksOpen: true, Gimmick: 6, IdleHoverBobbing: false, HoverBobbingIntensity: 10, BobbingTimeTenths: 60, Mode: TeleportMode.Flight };
        bool buttonHits = ClickCentreGives(off, DashboardAction.IdleHoverBobbing);
        bool notGreyedOff = HasTarget(off, DashboardAction.HoverIntensityDown) && HasTarget(off, DashboardAction.HoverIntensityUp) && HasTarget(off, DashboardAction.BobbingTimeDown) && HasTarget(off, DashboardAction.BobbingTimeUp) &&
            page.RepeatAllowedNow(DashboardAction.HoverIntensityUp) && page.RepeatAllowedNow(DashboardAction.BobbingTimeUp);
        page.Act(DashboardAction.IdleHoverBobbing);
        var on = page.PanelStateNow;
        bool stepperHits = ClickCentreGives(on, DashboardAction.HoverIntensityDown) && ClickCentreGives(on, DashboardAction.HoverIntensityUp) &&
            ClickCentreGives(on, DashboardAction.BobbingTimeDown) && ClickCentreGives(on, DashboardAction.BobbingTimeUp) &&
            page.RepeatAllowedNow(DashboardAction.HoverIntensityUp) && page.RepeatAllowedNow(DashboardAction.BobbingTimeDown) && page.BobbingNow && page.SettingsNow.IdleBobbing == true;
        page.Act(DashboardAction.HoverIntensityUp);
        page.Act(DashboardAction.BobbingTimeUp);
        bool stepped = page.PanelStateNow is { HoverBobbingIntensity: 11, BobbingTimeTenths: 61 } && page.SettingsNow is { BobbingIntensity: 11, BobbingTimeTenths: 61 };
        for (int i = 0; i < 40; i++) { page.Act(DashboardAction.HoverIntensityUp); page.Act(DashboardAction.BobbingTimeUp); }
        bool top = page.PanelStateNow is { HoverBobbingIntensity: 250, BobbingTimeTenths: 110 };
        for (int i = 0; i < 300; i++) page.Act(DashboardAction.BobbingTimeUp);
        bool timeTop = page.PanelStateNow.BobbingTimeTenths == 1000;
        for (int i = 0; i < 300; i++) { page.Act(DashboardAction.HoverIntensityDown); page.Act(DashboardAction.BobbingTimeDown); }
        bool bottom = page.PanelStateNow is { HoverBobbingIntensity: 1, BobbingTimeTenths: 1 };
        page.ResetStepper(DashboardAction.HoverIntensityDown);
        page.ResetStepper(DashboardAction.BobbingTimeDown);
        bool reset = page.PanelStateNow is { HoverBobbingIntensity: 10, BobbingTimeTenths: 60 };
        // The value areas answer a triple press, and with Keep active on this page still takes the selected mode's input (not Space Drag's stand-in).
        bool values = DashboardPanel.StepperValueAt(GimmickValuePoint(on, DashboardAction.HoverIntensityDown), on) == DashboardAction.HoverIntensityDown && DashboardPanel.StepperValueAt(GimmickValuePoint(on, DashboardAction.BobbingTimeDown), on) == DashboardAction.BobbingTimeDown;
        page.Act(DashboardAction.KeepDragActive);
        bool selectedMode = page.PanelStateNow is { GimmicksOpen: true, Mode: TeleportMode.Flight } && !page.PageDragNow;
        page.Act(DashboardAction.GimmickItem);
        bool otherPageStandsIn = page.PageDragNow;
        Check(pageOpen && buttonHits && notGreyedOff && stepperHits && stepped && top && timeTop && bottom && reset && values && selectedMode && otherPageStandsIn,
            "The Idle Bobbing page has its own on/off button and, on or off, an intensity (1-1000 cm) and a time (0.1-100.0 s) stepper that repeat, clamp and reset to 10 cm and 6.0 s; input stays the selected mode's");

        // The mode tabs no longer have a bobbing button or stepper.
        bool noBobbingOnTabs = true;
        foreach (var mode in new[] { TeleportMode.SpaceDrag, TeleportMode.SpaceDrag3D, TeleportMode.Flight })
        {
            var tab = panel with { Mode = mode, IdleHoverBobbing = true };
            for (int y = 140; y < 700; y += 6)
                for (int x = 250; x < 990; x += 6)
                    if (DashboardPanel.HitTest(new Point(x, y), tab) is DashboardAction.IdleHoverBobbing or DashboardAction.HoverIntensityDown or DashboardAction.HoverIntensityUp or DashboardAction.BobbingTimeDown or DashboardAction.BobbingTimeUp)
                        noBobbingOnTabs = false;
        }
        Check(noBobbingOnTabs, "Space Drag, 3D Space Drag and Flight Mode have no Idle bobbing button or stepper any more");

        // Bobbing time: one full up and down takes exactly that long (the phase advances 4 / seconds per second).
        // The soft start lags the phase by 0.5 s in total (FlightSteering.BobEaseSeconds / 2), so the run is 500 ms longer than the bob time measured.
        float Cycle(int tenths, int ms)
        {
            ms += 500;
            using var timed = new MainWindow(connectOnShow: false);
            timed.Act(DashboardAction.IdleHoverBobbing);
            while (timed.PanelStateNow.BobbingTimeTenths > tenths) timed.Act(DashboardAction.BobbingTimeDown);
            while (timed.PanelStateNow.BobbingTimeTenths < tenths) timed.Act(DashboardAction.BobbingTimeUp);
            float offset = 0;
            for (long now = 1000; now <= 1000 + ms; now += 20) offset += timed.BobStepForTest(now);
            return offset;
        }
        float atTwoSeconds = Cycle(20, 2000), halfway = Cycle(20, 1000), defaultAtTwo = Cycle(60, 2000), defaultAtCycle = Cycle(60, 6000);
        Check(Math.Abs(atTwoSeconds) < .0005f && Math.Abs(halfway - .10f) < .0005f && Math.Abs(defaultAtTwo) > .03f && Math.Abs(defaultAtCycle) < .001f,
            "Bobbing time sets the cycle: at 2.0 s the height is back at the start after 2 s (10 cm up after 1 s); at the default 6.0 s it is back after 6.0 s");

        // The Teleport tab bobs too (Single, Circle, Sweep, Custom Patterns), but not while falling back to the floor after a gimmick,
        // and with Keep Space Drag active its Lock height stops it as in Space Drag. The other modes bob in their own code.
        bool teleportTabBobs = new[] { TeleportMode.Teleport, TeleportMode.Circle, TeleportMode.Sweep, TeleportMode.Custom }
            .All(mode => MainWindow.TeleportBobs(mode, bobbing: true, returningToFloor: false, keepActive: false, lockHeight: false)
                && MainWindow.TeleportBobs(mode, true, false, keepActive: false, lockHeight: true)
                && MainWindow.TeleportBobs(mode, true, false, keepActive: true, lockHeight: false));
        bool teleportStops = !MainWindow.TeleportBobs(TeleportMode.Teleport, bobbing: false, false, false, false)
            && !MainWindow.TeleportBobs(TeleportMode.Teleport, true, returningToFloor: true, false, false)
            && !MainWindow.TeleportBobs(TeleportMode.Sweep, true, false, keepActive: true, lockHeight: true);
        bool otherModesNot = new[] { TeleportMode.SpaceDrag, TeleportMode.SpaceDrag3D, TeleportMode.Flight }
            .All(mode => !MainWindow.TeleportBobs(mode, true, false, false, false));
        Check(teleportTabBobs && teleportStops && otherModesNot,
            "Idle bobbing works in the Teleport tab (Single, Circle, Sweep, Custom), stops when off or falling to the floor, and Lock height stops it only with Keep Space Drag active");
        IdleBobbingSwitchOffChecks();
    }

    /// <summary>The Idle Bobbing page's steppers never depend on the switch: with it off they are drawn enabled, answer a click, repeat while held, reset on a triple press, and the value is saved.</summary>
    private static void IdleBobbingSwitchOffChecks()
    {
        using var page = new MainWindow(connectOnShow: false);
        page.SelectMode(TeleportMode.Flight);
        page.Act(DashboardAction.Gimmicks);
        page.Act(DashboardAction.GimmickItem + Gimmicks.BobbingPage);
        var off = page.PanelStateNow;
        var downs = new[] { DashboardAction.HoverIntensityDown, DashboardAction.BobbingTimeDown };
        var all = new[] { DashboardAction.HoverIntensityDown, DashboardAction.HoverIntensityUp, DashboardAction.BobbingTimeDown, DashboardAction.BobbingTimeUp };
        bool rowsEnabled = !off.IdleHoverBobbing && DashboardPanel.GimmickRows(off).Where(row => row.Kind == RowKind.Stepper).All(row => row.Enabled) &&
            DashboardPanel.GimmickRows(off).Count(row => row.Kind == RowKind.Stepper) == 2 && DashboardPanel.GimmickRows(off).Where(row => row.Kind != RowKind.Main).All(row => row.Enabled);
        bool clicks = all.All(action => ClickCentreGives(off, action));
        bool values = downs.All(down => DashboardPanel.StepperValueAt(GimmickValuePoint(off, down), off) == down);
        bool repeat = all.All(page.RepeatAllowedNow);
        // A click on the plus buttons really steps the value, with the switch still off, and it is saved.
        page.Act(DashboardAction.HoverIntensityUp);
        page.Act(DashboardAction.BobbingTimeUp);
        bool stepped = !page.PanelStateNow.IdleHoverBobbing && page.PanelStateNow is { HoverBobbingIntensity: 11, BobbingTimeTenths: 61 } && page.SettingsNow is { BobbingIntensity: 11, BobbingTimeTenths: 61 };
        // Hold repeat: one press steps once and the repeat is on (the timing itself is the shared stepper rule).
        page.HoldStepper(DashboardAction.HoverIntensityDown);
        page.ReleaseStepper();
        bool held = page.PanelStateNow.HoverBobbingIntensity == 10;
        // The triple press on the value areas sets 10 cm and 6.0 s again.
        page.Act(DashboardAction.HoverIntensityUp);
        page.Act(DashboardAction.BobbingTimeUp);
        foreach (var down in downs)
            for (int press = 0; press < 3; press++)
            {
                var point = GimmickValuePoint(page.PanelStateNow, down);
                page.PointerAt(point, true);
                page.PointerAt(point, false);
            }
        bool reset = page.PanelStateNow is { HoverBobbingIntensity: 10, BobbingTimeTenths: 60, IdleHoverBobbing: false } && page.SettingsNow is { BobbingIntensity: 10, BobbingTimeTenths: 60 };
        // The limits clamp with the switch off.
        for (int i = 0; i < 40; i++) { page.Act(DashboardAction.HoverIntensityUp); page.Act(DashboardAction.BobbingTimeUp); }
        bool top = page.PanelStateNow is { HoverBobbingIntensity: 240, BobbingTimeTenths: 100 } && !page.PanelStateNow.IdleHoverBobbing;
        Check(rowsEnabled && clicks && values && repeat && stepped && held && reset && top,
            "Idle Bobbing page with the switch off: both steppers are enabled, hit by a click, repeat, step and are saved, reset on a triple press and clamp, and the switch stays off");
    }
}
