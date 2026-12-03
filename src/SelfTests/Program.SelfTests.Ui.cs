// Program: self-test checks driving the main window UI (settings, point editor, repeat, Gimmicks tab, stepper reset).
using System.Numerics;

internal static partial class Program
{
    private static void UiChecks(string savedPath)
    {
        // Reset needs a confirmation; Cancel on the accent picker and the point editor restores what was there, and asks nothing when nothing changed.
        string uiLibraryPath = Path.Combine(Path.GetTempPath(), $"ovr-ui-test-{Guid.NewGuid():N}.json");
        try
        {
            using var ui = new MainWindow(connectOnShow: false);
            ui.Act(DashboardAction.Settings);
            ui.Act(DashboardAction.PickCenterColor);
            var pickerOriginal = ui.PanelStateNow;
            ui.Act(DashboardAction.CancelColorPicker);
            Check(pickerOriginal.CenterColorPickerOpen && !ui.PanelStateNow.CenterColorPickerOpen && !ui.PanelStateNow.DiscardPrompt,
                "Cancel on the accent picker with nothing changed closes it without asking");
            ui.Act(DashboardAction.PickCenterColor);
            ui.Act(DashboardAction.CenterColorChannel + 0 * DashboardPanel.ColorChannelValues + 17);
            ui.Act(DashboardAction.CenterColorChannel + DashboardPanel.TransparencyChannel * DashboardPanel.ColorChannelValues + 40);
            ui.Act(DashboardAction.CenterColorChannel + DashboardPanel.SizeChannel * DashboardPanel.ColorChannelValues + 10);
            var pickerChanged = ui.PanelStateNow;
            Check(pickerChanged.PlaySpaceCenterColor != pickerOriginal.PlaySpaceCenterColor && pickerChanged.PlaySpaceCenterTransparency == 40 && pickerChanged.PlaySpaceCenterSize == 35,
                "The accent sliders change the colour, transparency and size live");
            ui.Act(DashboardAction.CancelColorPicker);
            Check(ui.PanelStateNow.DiscardPrompt && ui.PanelStateNow.CenterColorPickerOpen && ui.PanelStateNow.PlaySpaceCenterColor == pickerChanged.PlaySpaceCenterColor,
                "Cancel on a changed accent picker asks first and changes nothing yet");
            ui.Act(DashboardAction.KeepEditing);
            Check(!ui.PanelStateNow.DiscardPrompt && ui.PanelStateNow.CenterColorPickerOpen && ui.PanelStateNow.PlaySpaceCenterSize == 35, "Keep editing goes back to the accent picker");
            ui.Act(DashboardAction.CancelColorPicker);
            ui.Act(DashboardAction.DiscardChanges);
            var pickerDiscarded = ui.PanelStateNow;
            Check(!pickerDiscarded.CenterColorPickerOpen && !pickerDiscarded.DiscardPrompt && pickerDiscarded.PlaySpaceCenterColor == pickerOriginal.PlaySpaceCenterColor &&
                pickerDiscarded.PlaySpaceCenterTransparency == pickerOriginal.PlaySpaceCenterTransparency && pickerDiscarded.PlaySpaceCenterSize == pickerOriginal.PlaySpaceCenterSize,
                "Discarding the accent picker restores the colour, transparency and size");
            ui.Act(DashboardAction.PickCenterColor);
            ui.Act(DashboardAction.CenterColorChannel + 0 * DashboardPanel.ColorChannelValues + 17);
            ui.Act(DashboardAction.PickCenterColor);
            Check(!ui.PanelStateNow.CenterColorPickerOpen && ui.PanelStateNow.PlaySpaceCenterColor == pickerChanged.PlaySpaceCenterColor,
                "Save on the accent picker keeps the new colour");

            // Reset settings on the wrist page: first click only asks.
            ui.Act(DashboardAction.WristSettings);
            ui.Act(DashboardAction.WristSizeUp);
            int wristSize = ui.PanelStateNow.WristMenuSizePercent;
            ui.Act(DashboardAction.WristResetSettings);
            var wristAsking = ui.PanelStateNow with { Connected = true };
            Check(wristSize != 100 && wristAsking.WristResetConfirm && wristAsking.WristMenuSizePercent == wristSize &&
                DashboardPanel.HitTest(new Point(600, 177), wristAsking) == DashboardAction.WristResetConfirm &&
                DashboardPanel.HitTest(new Point(850, 177), wristAsking) == DashboardAction.WristResetCancel &&
                DashboardPanel.HitTest(new Point(150, 350), wristAsking) == DashboardAction.None,
                "Reset settings only asks to confirm; nothing is reset and only Confirm reset and Cancel answer");
            ui.Act(DashboardAction.WristResetCancel);
            Check(!ui.PanelStateNow.WristResetConfirm && ui.PanelStateNow.WristMenuSizePercent == wristSize, "Cancel on the reset confirmation keeps the wrist settings");
            ui.Act(DashboardAction.WristResetSettings);
            ui.Act(DashboardAction.WristResetConfirm);
            Check(!ui.PanelStateNow.WristResetConfirm && ui.PanelStateNow.WristMenuSizePercent == 70, "Confirm reset puts the wrist settings back to their defaults");
            using (var hoverPanel = new DashboardPanel())
            {
                var resetPage = new PanelState(true, TeleportMode.Normal, CircleControls.Default, "", true, SettingsOpen: true, WristSettingsOpen: true);
                hoverPanel.Render(resetPage);
                var resetTarget = DashboardPanel.HitTarget(new PointF(600, 177), resetPage).Bounds;
                byte[] hovered = hoverPanel.CopyBgra(new DashboardPointerFrame(new Point(900, 400), resetTarget, 220));
                int at = (resetTarget.Top + 6) * DashboardPanel.Width * 4 + (resetTarget.Left + 8) * 4;
                Check(hovered[at + 2] > 150 && hovered[at + 1] < 90, "Hovering Reset settings turns the button red like Uninstall driver");
            }

            // Point editor: Save and Cancel; the edits are saved as they are made, Cancel puts the snapshot back.
            var library = new PatternLibrary(uiLibraryPath);
            library.Save(1, new SavedPattern([new Vector3(1, 0, 2), new Vector3(3, 0, 4)], 100, "Test pattern"));
            ui.UsePatternLibrary(library);
            ui.Act(DashboardAction.Custom);
            ui.Act(DashboardAction.PatternRow);
            ui.Act(DashboardAction.EditPoints);
            Check(ui.PanelStateNow.Custom.EditScroll >= 0 && ui.OpenedPattern is { Points.Length: 2 }, "The point editor opens on the chosen pattern");
            ui.Act(DashboardAction.CancelPointEdit);
            Check(ui.PanelStateNow.Custom.EditScroll < 0 && !ui.PanelStateNow.DiscardPrompt, "Cancel in the point editor with nothing changed closes it without asking");
            ui.Act(DashboardAction.EditPoints);
            ui.FinishCell(0, 0, "9.5");
            ui.Act(DashboardAction.AddPoint);
            Check(ui.OpenedPattern is { Points.Length: 3 } edited && edited.Points[0].X == 9.5f && library.Load(1) is { Points.Length: 3 },
                "Point edits are saved as they are made");
            ui.Act(DashboardAction.CancelPointEdit);
            var pointPrompt = ui.PanelStateNow;
            Check(pointPrompt.DiscardPrompt && pointPrompt.Custom.EditScroll >= 0 && ui.OpenedPattern!.Points.Length == 3 &&
                DashboardPanel.HitTest(new Point(700, 640), pointPrompt with { Mode = TeleportMode.Custom }) == DashboardAction.DiscardChanges &&
                DashboardPanel.HitTest(new Point(880, 640), pointPrompt with { Mode = TeleportMode.Custom }) == DashboardAction.KeepEditing &&
                DashboardPanel.HitTest(new Point(340, 300), pointPrompt with { Mode = TeleportMode.Custom }) == DashboardAction.None,
                "Cancel on an edited pattern asks first; only Discard and Keep editing answer");
            ui.Act(DashboardAction.KeepEditing);
            Check(!ui.PanelStateNow.DiscardPrompt && ui.PanelStateNow.Custom.EditScroll >= 0, "Keep editing goes back to the point editor");
            ui.Act(DashboardAction.CancelPointEdit);
            ui.Act(DashboardAction.DiscardChanges);
            Check(ui.PanelStateNow.Custom.EditScroll < 0 && !ui.PanelStateNow.DiscardPrompt && ui.OpenedPattern is { Points.Length: 2 } restored && restored.Points[0].X == 1f &&
                library.Load(1) is { Points.Length: 2 } stored && stored.Points[0].X == 1f,
                "Discarding the point editor restores the points, on screen and in the saved pattern");

            PointEditorFixChecks(ui, library);
            MainLoopChecks(ui);
            WristEditorChecks(ui);
            GimmickChecks(ui, savedPath);
            StepperResetChecks();
            AustralianChecks(ui);
            GimmickRuleChecks();
            SpidermanChecks();
            SpidermanWindowChecks(savedPath);
            SpidermanRound2Checks(savedPath);
            SpidermanCeilingChecks(savedPath);
            SharedCeilingAndWallChecks(savedPath);
            WallRemovalChecks();
            SpidermanPlacingChecks();
            FlightChecks();
            DriverAliveChecks();
        }
        finally
        {
            File.Delete(uiLibraryPath);
            string uiLibraryFolder = Path.ChangeExtension(uiLibraryPath, null);
            if (Directory.Exists(uiLibraryFolder)) Directory.Delete(uiLibraryFolder, true);
        }
    }

    /// <summary>Main loop fixes: settings compare equal with a wrist pose, steady walls are not re-sent, the panel is only drawn while shown.</summary>
    private static void MainLoopChecks(MainWindow ui)
    {
        ui.SetWristPosesForTest(WristMenu.DefaultPose(WristMenuHand.Left), WristMenu.DefaultPose(WristMenuHand.Right));
        Check(ui.SettingsNow.WristMenuLeftPose is not null && ui.SettingsNow == ui.SettingsNow, "Settings with a wrist pose compare equal when nothing changed");
        var before = ui.SettingsNow;
        ui.SetWristPosesForTest(WristMenu.DefaultPose(WristMenuHand.Left), null);
        Check(before != ui.SettingsNow, "Settings with a wrist pose differ once a pose is cleared");
        ui.SetWristPosesForTest(null, null);

        var walls = new List<DragWall> { new(new System.Numerics.Vector3(1, 0, 2), System.Numerics.Vector3.UnitX) };
        var sent = new MainWindow.WallsSent(walls.ToArray(), 1);
        Check(MainWindow.WallsUnchanged(sent, walls, 1), "Same walls at the same opacity are not sent again");
        Check(!MainWindow.WallsUnchanged(sent, walls, .5f) && !MainWindow.WallsUnchanged(null, walls, 1), "A new opacity or no earlier send sends the walls");
        walls.Add(new DragWall(System.Numerics.Vector3.Zero, System.Numerics.Vector3.UnitZ));
        Check(!MainWindow.WallsUnchanged(sent, walls, 1), "A changed wall list is sent again");

        Check(!MainWindow.PanelVisible(true, false, () => false) && MainWindow.PanelVisible(true, true, () => false) &&
            MainWindow.PanelVisible(true, false, () => true) && MainWindow.PanelVisible(false, false, () => false),
            "The panel is drawn only while the window or the dashboard shows it (always without SteamVR)");
    }

    /// <summary>Point editor: untouched times follow the Interval stepper, a held stepper writes once on release, Done and page switches take the typed cell value.</summary>
    private static void PointEditorFixChecks(MainWindow ui, PatternLibrary library)
    {
        void Reopen()
        {
            ui.Act(DashboardAction.Custom);
            ui.Act(DashboardAction.PatternRow);
        }
        Reopen();
        ui.Act(DashboardAction.EditPoints);
        ui.FinishCell(0, 0, "4");
        ui.Act(DashboardAction.AddPoint);
        ui.Act(DashboardAction.DonePoints);
        int before = ui.OpenedPattern!.IntervalMs;
        Check(Enumerable.Range(0, 3).All(i => ui.OpenedPattern!.RawTravelTime(i) is null), "Editing a point and adding one leave the travel times unset");
        ui.Act(DashboardAction.CustomIntervalUp);
        Check(ui.OpenedPattern!.IntervalMs == before + 10 && ui.OpenedPattern.TravelTimeAt(0) == before + 10 && ui.OpenedPattern.TravelTimeAt(2) == before + 10 &&
            library.Load(1)!.IntervalMs == before + 10, "The Interval stepper still moves the travel times of an edited pattern, and a single step is saved at once");
        ui.Act(DashboardAction.EditPoints);
        ui.FinishCell(1, 6, "250");
        ui.Act(DashboardAction.DonePoints);
        ui.Act(DashboardAction.CustomIntervalUp);
        Check(ui.OpenedPattern!.RawTravelTime(0) is null && ui.OpenedPattern.RawTravelTime(1) == 250 &&
            ui.OpenedPattern.TravelTimeAt(0) == before + 20 && ui.OpenedPattern.TravelTimeAt(1) == 250,
            "An edited Time cell is kept while the other points follow the interval");

        // Held stepper: memory only, one write on release.
        int onDisk = library.Load(1)!.IntervalMs, reads = library.ReadCount;
        ui.HoldStepper(DashboardAction.CustomIntervalUp);
        for (int i = 0; i < 30; i++) ui.Act(DashboardAction.CustomIntervalUp);
        ui.TickPatternSave();
        int held = ui.OpenedPattern!.IntervalMs;
        Check(held == onDisk + 310 && ui.PatternSavePendingNow && library.ReadCount == reads, "While a stepper is held, pattern changes stay in memory and the folder is not read");
        ui.ReleaseStepper();
        ui.TickPatternSave();
        Check(!ui.PatternSavePendingNow && library.Load(1)!.IntervalMs == held, "The pattern is saved once when the stepper is released");

        ui.HoldStepper(DashboardAction.CustomIntervalDown);
        ui.Act(DashboardAction.CustomIntervalDown);
        int down = ui.OpenedPattern!.IntervalMs;
        ui.FlushPatternSaveForClose();
        Check(!ui.PatternSavePendingNow && library.Load(1)!.IntervalMs == down, "Closing the app saves a change that is still held in memory");
        ui.ReleaseStepper();

        ui.HoldStepper(DashboardAction.CustomIntervalDown);
        int changing = ui.OpenedPattern!.IntervalMs;
        ui.SelectMode(TeleportMode.Normal);
        Check(!ui.PatternSavePendingNow && library.Load(1)!.IntervalMs == changing, "Leaving the pattern before the release still saves the change");
        Reopen();

        // Done points commits the typed value; page switches and mode changes close the cell too.
        ui.Act(DashboardAction.EditPoints);
        ui.TypeInCell(0, 0, "7.25");
        ui.Act(DashboardAction.DonePoints);
        Check(!ui.CellOpenNow && ui.OpenedPattern!.Points[0].X == 7.25f && library.Load(1)!.Points[0].X == 7.25f &&
            ui.PanelStateNow.Custom.EditScroll < 0, "Done points saves the value typed in the open cell");
        ui.Act(DashboardAction.EditPoints);
        ui.TypeInCell(0, 0, "abc");
        ui.Act(DashboardAction.DonePoints);
        Check(!ui.CellOpenNow && ui.OpenedPattern!.Points[0].X == 7.25f && ui.PanelStateNow.Custom.EditScroll < 0, "Done points closes the cell and keeps the point when the typed text is not a number");
        float typed = 20;
        foreach (var page in new[] { DashboardAction.Settings, DashboardAction.Gimmicks, DashboardAction.Info })
        {
            ui.Act(DashboardAction.EditPoints);
            typed++;
            ui.TypeInCell(1, 0, typed.ToString(System.Globalization.CultureInfo.InvariantCulture));
            ui.Act(page);
            Check(!ui.CellOpenNow && ui.OpenedPattern!.Points[1].X == typed, $"Opening the {page} page closes the open cell and saves the typed value");
            Reopen();
        }
        ui.Act(DashboardAction.EditPoints);
        ui.TypeInCell(1, 0, "9");
        ui.SelectMode(TeleportMode.Normal);
        Check(!ui.CellOpenNow && library.Load(1)!.Points[1].X == 9f, "Choosing another mode closes the open cell and saves the typed value");
        Reopen();
    }

    private static void GimmickChecks(MainWindow ui, string savedPath)
    {
        // Hold-to-repeat: every +/- stepper repeats. The only actions named ...Up / ...Down that are not steppers are the page turners.
        {
            var notSteppers = new HashSet<DashboardAction> { DashboardAction.PageUp, DashboardAction.PageDown };
            var steppers = Enum.GetNames<DashboardAction>().Where(name => name.EndsWith("Up") || name.EndsWith("Down"))
                .Select(Enum.Parse<DashboardAction>).Where(action => !notSteppers.Contains(action)).ToArray();
            var missing = steppers.Where(action => !MainWindow.IsStepAction(action)).ToArray();
            Check(steppers.Length >= 60 && missing.Length == 0 && notSteppers.All(action => !MainWindow.IsStepAction(action)),
                "Every +/- stepper repeats while held (steppers without it: " + string.Join(", ", missing) + ")");
            // And each one is actually allowed to repeat somewhere: its page and mode check does not reject it everywhere.
            using var repeat = new MainWindow(connectOnShow: false);
            var allowed = new HashSet<DashboardAction>();
            void Visit() { foreach (var action in steppers) if (repeat.RepeatAllowedNow(action)) allowed.Add(action); }
            foreach (var mode in Enum.GetValues<TeleportMode>())
            {
                repeat.SelectMode(mode);
                if (mode == TeleportMode.Fly) { repeat.Act(DashboardAction.FlyDirection); repeat.Act(DashboardAction.IdleHoverBobbing); }
                Visit();
            }
            repeat.Act(DashboardAction.Settings);
            Visit();
            repeat.Act(DashboardAction.WristMenu);
            repeat.Act(DashboardAction.WristSettings);
            Visit();
            repeat.Act(DashboardAction.WristLayoutEdit);
            Visit();
            repeat.Act(DashboardAction.Gimmicks);
            Visit();
            repeat.Act(DashboardAction.GimmickItem + 1); // Spiderman Mode's page
            Visit();
            repeat.Act(DashboardAction.GimmickItem + 2); // Direct Walk's page
            Visit();
            repeat.Act(DashboardAction.GimmickItem + Gimmicks.BobbingPage); // Idle Bobbing's page (bobbing is on from the Flight Mode step above)
            Visit();
            var neverRepeats = steppers.Where(action => !allowed.Contains(action)).ToArray();
            Check(neverRepeats.Length == 0, "Every stepper can repeat on its own page: " + string.Join(", ", neverRepeats));
        }

        // Info page: the logo is a real button (hover rectangle on the drawn image), the page is a view that changes no mode or setting, Settings, the tabs and
        // the Gimmicks tab leave it, the logo closes it, every topic fits its page, and only a start without a settings file opens on it.
        {
            using var info = new MainWindow(connectOnShow: false);
            info.SelectMode(TeleportMode.Fly);
            var before = info.SettingsNow;
            var logoHit = DashboardPanel.HitTarget(new PointF(60, 45), info.PanelStateNow);
            bool logoButton = logoHit.Action == DashboardAction.Info && logoHit.Bounds is { IsEmpty: false, X: 34, Y: 12, Width: 66, Height: 66 } &&
                DashboardPanel.HitTest(new PointF(logoHit.Bounds.Left - 1, logoHit.Bounds.Top + 30), info.PanelStateNow) != DashboardAction.Info;
            info.Act(logoHit.Action);
            var shown = info.PanelStateNow;
            bool opens = shown is { InfoOpen: true, InfoTopic: 0, Mode: TeleportMode.Fly, SettingsOpen: false } && info.SettingsNow == before;
            bool logoCloses = DashboardPanel.HitTest(new PointF(60, 45), shown) == DashboardAction.Info;
            var firstTopic = DashboardPanel.HitTarget(new PointF(100, 170), shown);
            int last = InfoPages.Topics.Count - 1;
            var lastTopic = DashboardPanel.HitTarget(new PointF(100, 153 + last * 44 + 20), shown);
            bool topicHits = firstTopic.Action == DashboardAction.InfoItem && lastTopic.Action == DashboardAction.InfoItem + last &&
                lastTopic.Bounds.Bottom <= 677 && last < DashboardPanel.MaxInfoTopics &&
                DashboardPanel.HitTest(new PointF(500, 400), shown) == DashboardAction.None && DashboardPanel.HitTest(new PointF(100, 153 + (last + 1) * 44 + 20), shown) == DashboardAction.None;
            info.Act(DashboardAction.InfoItem + 2);
            bool picks = info.PanelStateNow is { InfoOpen: true, InfoTopic: 2, Mode: TeleportMode.Fly } && info.SettingsNow == before;
            bool noTabLit = Enumerable.Range(0, 5).All(tab => DashboardPanel.HitTest(new PointF(32 + tab * 192 + 96, 110), shown) != DashboardAction.None);
            info.Act(DashboardAction.Info);
            bool closedByLogo = info.PanelStateNow is { InfoOpen: false, Mode: TeleportMode.Fly };
            info.Act(DashboardAction.Info);
            info.Act(DashboardAction.Settings);
            bool leftBySettings = info.PanelStateNow is { InfoOpen: false, SettingsOpen: true };
            info.Act(DashboardAction.Info);
            bool settingsLeftByInfo = info.PanelStateNow is { InfoOpen: true, SettingsOpen: false };
            info.Act(DashboardAction.Gimmicks);
            bool leftByGimmicks = info.PanelStateNow is { InfoOpen: false, GimmicksOpen: true };
            info.Act(DashboardAction.Info);
            info.Act(DashboardAction.Normal);
            bool leftByTab = info.PanelStateNow is { InfoOpen: false, Mode: TeleportMode.Normal };
            Check(logoButton && opens && logoCloses && topicHits && picks && noTabLit && closedByLogo && leftBySettings && settingsLeftByInfo && leftByGimmicks && leftByTab &&
                typeof(AppSettings).GetProperties().All(property => !property.Name.Contains("Info")),
                "The logo is a button with hover bounds that opens the Info page (no mode or setting changes, never saved); the topic list answers; Settings, the tabs and the Gimmicks tab leave it; the logo closes it");

            using var preview = new DashboardPanel();
            DashboardPanel.TextOverflows.Clear();
            for (int topic = 0; topic <= last; topic++)
                preview.Render(info.PanelStateNow with { InfoOpen = true, InfoTopic = topic, SettingsOpen = false, GimmicksOpen = false });
            Check(DashboardPanel.TextOverflows.Count == 0 && InfoPages.Topics.Count >= 7 && InfoPages.Topics.All(topic => topic.Title.Length > 0 && topic.Paragraphs.Length > 0),
                "Every Info topic and list entry fits its page without scrolling: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(8)));

            string folder = Path.Combine(Path.GetTempPath(), "ovr-first-start-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string missing = Path.Combine(folder, "settings.json"), existing = Path.Combine(folder, "old.json");
                File.WriteAllText(existing, "{}");
                using var firstStart = new MainWindow(connectOnShow: false);
                using var returning = new MainWindow(connectOnShow: false);
                firstStart.ApplyFirstStart(missing);
                returning.ApplyFirstStart(existing);
                Check(InfoPages.IsFirstStart(missing) && !InfoPages.IsFirstStart(existing) && firstStart.PanelStateNow is { InfoOpen: true, InfoTopic: 0 } && returning.PanelStateNow.InfoOpen == false,
                    "The very first start (no settings file) opens on the first Info topic; a start with a settings file does not");
            }
            finally { Directory.Delete(folder, true); }
        }

        // Gimmicks tab: the fifth top tab shares the row evenly, is a view (the selected mode stays), is lit while open, and Settings, the other tabs and picking a mode leave it.
        {
            using var gimmicks = new MainWindow(connectOnShow: false);
            gimmicks.SelectMode(TeleportMode.SpaceDrag);
            var tabs = Enumerable.Range(0, 5).Select(tab => DashboardPanel.HitTarget(new PointF(32 + tab * 192 + 96, 110), gimmicks.PanelStateNow).Bounds).ToArray();
            bool evenTabs = tabs[0].Left == 32 && tabs[4].Right == 992 && Enumerable.Range(0, 4).All(tab => tabs[tab + 1].Left - tabs[tab].Right == 4) &&
                tabs.All(tab => tab.Width is 188 or 189 && tab.Top == 88 && tab.Height == 53);
            var tabHit = DashboardPanel.HitTarget(new PointF(900, 110), gimmicks.PanelStateNow);
            gimmicks.Act(tabHit.Action);
            var opened = gimmicks.PanelStateNow;
            bool openedByTab = tabHit.Action == DashboardAction.Gimmicks && tabHit.Bounds == tabs[4] && opened is { GimmicksOpen: true, SettingsOpen: false, Mode: TeleportMode.SpaceDrag };
            bool litTabDoesNothing = DashboardPanel.HitTest(new PointF(900, 110), opened) == DashboardAction.None;
            gimmicks.Act(DashboardAction.Settings);
            bool closedBySettings = gimmicks.PanelStateNow is { GimmicksOpen: false, SettingsOpen: true };
            gimmicks.Act(DashboardAction.Settings);
            gimmicks.Act(DashboardAction.Gimmicks);
            gimmicks.Act(DashboardPanel.HitTest(new PointF(900, 730), gimmicks.PanelStateNow)); // the Settings button
            bool settingsButtonCloses = gimmicks.PanelStateNow is { GimmicksOpen: false, SettingsOpen: true };
            gimmicks.Act(DashboardAction.Settings);
            gimmicks.Act(DashboardAction.Gimmicks);
            gimmicks.Act(DashboardPanel.HitTest(new PointF(100, 110), gimmicks.PanelStateNow));
            bool closedByTab = gimmicks.PanelStateNow is { GimmicksOpen: false, SettingsOpen: false, Mode: TeleportMode.SpaceDrag };
            gimmicks.SelectMode(TeleportMode.Normal);
            gimmicks.Act(DashboardAction.Gimmicks);
            var teleportTab = DashboardPanel.HitTest(new PointF(705, 110), gimmicks.PanelStateNow);
            gimmicks.Act(teleportTab);
            bool closedByTeleportTab = teleportTab == DashboardAction.Normal && gimmicks.PanelStateNow is { GimmicksOpen: false, SettingsOpen: false, Mode: TeleportMode.Normal };
            gimmicks.Act(DashboardAction.Gimmicks);
            gimmicks.SelectMode(TeleportMode.Fly); // what the wrist menu does when a mode is picked
            bool closedByMode = gimmicks.PanelStateNow is { GimmicksOpen: false, Mode: TeleportMode.Fly };
            Check(evenTabs && openedByTab && litTabDoesNothing && closedBySettings && settingsButtonCloses && closedByTab && closedByTeleportTab && closedByMode &&
                typeof(AppSettings).GetProperties().All(property => !property.Name.Contains("Gimmicks")),
                "Five top tabs share the row; Gimmicks opens as a view (the mode stays), does nothing while open, and Settings, the other tabs and picking a mode leave it; it is never saved as open");

            // While Gimmicks is open the selected mode's controls neither draw nor answer; the list and the rail answer instead.
            gimmicks.Act(DashboardAction.Gimmicks);
            var flyOpen = gimmicks.PanelStateNow;
            Check(DashboardPanel.HitTest(new PointF(75, 350), flyOpen with { GimmicksOpen = false }) == DashboardAction.FlySpeedDown &&
                DashboardPanel.HitTest(new PointF(75, 350), flyOpen) == DashboardAction.GimmickItem + 3 && DashboardPanel.HitTest(new PointF(75, 440), flyOpen) == DashboardAction.None &&
                DashboardPanel.HitTest(new PointF(100, 177), flyOpen) == DashboardAction.GimmickItem && DashboardPanel.HitTest(new PointF(100, 235), flyOpen) == DashboardAction.GimmickItem + 1 && DashboardPanel.HitTest(new PointF(100, 300), flyOpen) == DashboardAction.GimmickItem + 2 && DashboardPanel.HitTest(new PointF(100, 360), flyOpen) == DashboardAction.GimmickItem + 3 && DashboardPanel.HitTest(new PointF(100, 400), flyOpen) == DashboardAction.None &&
                DashboardPanel.HitTest(new PointF(100, 177), flyOpen with { GimmicksOpen = false, Mode = TeleportMode.Normal }) == DashboardAction.Normal,
                "The Gimmicks page lists Australian Mode, Spiderman Mode, Direct Walk and Idle Bobbing where the Teleport list sits, and the mode's own controls do not answer behind it");
            gimmicks.Act(DashboardAction.GimmickItem);
            gimmicks.Act(DashboardAction.Gimmicks);

            gimmicks.SelectMode(TeleportMode.Fly);
            gimmicks.Act(DashboardAction.GravityUp);
            gimmicks.Act(DashboardAction.GravityUp);
            int flightGravityShown = gimmicks.PanelStateNow.Gravity;
            gimmicks.Act(DashboardAction.Gimmicks);
            var page = gimmicks.PanelStateNow;
            Check(DashboardPanel.HitTest(new PointF(800, 177), page) == DashboardAction.None &&
                DashboardPanel.HitTest(new PointF(310, 354), page) == DashboardAction.AustralianCeilingDown && DashboardPanel.HitTest(new PointF(468, 354), page) == DashboardAction.AustralianCeilingUp &&
                DashboardPanel.HitTest(new PointF(544, 354), page) == DashboardAction.AustralianGravityDown && DashboardPanel.HitTest(new PointF(702, 354), page) == DashboardAction.AustralianGravityUp &&
                DashboardPanel.HitTest(new PointF(778, 354), page) == DashboardAction.AustralianFlipDown && DashboardPanel.HitTest(new PointF(936, 354), page) == DashboardAction.AustralianFlipUp &&
                DashboardPanel.HitTest(new PointF(310, 522), page) == DashboardAction.AustralianDelayDown && DashboardPanel.HitTest(new PointF(468, 522), page) == DashboardAction.AustralianDelayUp,
                "The Gimmicks page has the ceiling, gravity, flip time and gravity delay buttons and no on/off button (the old toggle spot answers nothing)");
            // Rule: no panel button (desktop or VR dashboard share the hit test) may turn a gimmick on or off, on any page.
            bool noGimmickButton = true;
            foreach (var shown in new[] { page, page with { GimmicksOpen = false }, page with { AustralianMode = true }, page with { SettingsOpen = true }, page with { SettingsOpen = true, WristSettingsOpen = true }, page with { SettingsOpen = true, WristSettingsOpen = true, WristLayoutOpen = true } })
                for (int y = 0; y < 800 && noGimmickButton; y += 6)
                    for (int x = 0; x < 1024; x += 6)
                        if (DashboardPanel.HitTest(new PointF(x, y), shown) is >= DashboardAction.GimmickToggle and < DashboardAction.GimmickToggle + DashboardPanel.MaxGimmicks) { noGimmickButton = false; break; }
            Check(noGimmickButton && Gimmicks.All.Length <= DashboardPanel.MaxGimmicks, "No button anywhere in the panel turns a gimmick on or off");
            Check(DashboardPanel.HitTest(new PointF(600, 522), page) == DashboardAction.AustralianInvertLeftRight && page.AustralianInvertLeftRight &&
                DashboardPanel.HitTest(new PointF(600, 522), page with { GimmicksOpen = false }) != DashboardAction.AustralianInvertLeftRight &&
                DashboardPanel.StepperValueAt(new PointF(400, 354), page) == DashboardAction.AustralianCeilingDown && DashboardPanel.StepperValueAt(new PointF(620, 354), page) == DashboardAction.AustralianGravityDown &&
                DashboardPanel.StepperValueAt(new PointF(860, 354), page) == DashboardAction.AustralianFlipDown && DashboardPanel.StepperValueAt(new PointF(400, 522), page) == DashboardAction.AustralianDelayDown,
                "The Gimmicks page has the Invert left/right toggle (on by default), and each Australian stepper has a value area");
            gimmicks.Act(DashboardAction.AustralianInvertLeftRight);
            bool invertOn = !gimmicks.PanelStateNow.AustralianInvertLeftRight && !gimmicks.SettingsNow.AustralianInvertLeftRight;
            var invertFile = new SettingsFile(savedPath + ".invert.json");
            invertFile.Save(new AppSettings { AustralianInvertLeftRight = false });
            bool invertSaved = invertFile.Load() is { AustralianInvertLeftRight: false } && AppSettings.FreshDefaults.AustralianInvertLeftRight;
            File.Delete(savedPath + ".invert.json");
            gimmicks.Act(DashboardAction.AustralianInvertLeftRight);
            Check(invertOn && invertSaved && gimmicks.PanelStateNow.AustralianInvertLeftRight, "Invert left/right toggles, is saved and reloaded, and is on by default");
            gimmicks.Act(DashboardAction.GimmickToggle);
            bool refused = !gimmicks.PanelStateNow.AustralianMode && gimmicks.PanelStateNow.Mode == TeleportMode.Fly &&
                gimmicks.PanelStateNow.Status == "Australian mode needs the SteamVR driver (install it in Settings, then restart SteamVR).";
            gimmicks.AssumeDriverReady(true);
            gimmicks.Act(DashboardAction.GimmickToggle);
            var australianOn = gimmicks.PanelStateNow;
            bool replaces = australianOn is { AustralianMode: true, Mode: TeleportMode.SpaceDrag } && flightGravityShown > 0 && australianOn.Gravity == 0 &&
                gimmicks.SettingsNow is { AustralianMode: true, Mode: TeleportMode.Fly };
            for (int i = 0; i < 3; i++) gimmicks.Act(DashboardAction.AustralianCeilingUp);
            int raised = gimmicks.PanelStateNow.AustralianCeilingCm;
            for (int i = 0; i < 100; i++) gimmicks.Act(DashboardAction.AustralianCeilingDown);
            int lowest = gimmicks.PanelStateNow.AustralianCeilingCm;
            gimmicks.Act(DashboardAction.GimmickToggle);
            bool backToFlight = gimmicks.PanelStateNow is { AustralianMode: false, Mode: TeleportMode.Fly } && gimmicks.PanelStateNow.Gravity == flightGravityShown &&
                gimmicks.SettingsNow is { AustralianMode: false, Mode: TeleportMode.Fly };
            Check(refused && raised == AppSettings.DefaultCeilingCm + 30 && lowest == AppSettings.MinCeilingCm,
                "Australian mode is refused with a clear message without the new driver, and its ceiling steps by 10 cm down to 100 cm");
            Check(replaces && backToFlight,
                "While Australian mode is on the mode is Space Drag with its own settings (the saved mode stays), and turning it off selects the previous mode again");
            gimmicks.Act(DashboardAction.GimmickToggle);
            gimmicks.SelectMode(TeleportMode.Circle);
            Check(gimmicks.PanelStateNow is { AustralianMode: false, Mode: TeleportMode.Circle } && gimmicks.SettingsNow is { AustralianMode: false, Mode: TeleportMode.Circle },
                "Choosing a mode while Australian mode is on ends it and selects that mode");
            var australianFile = new SettingsFile(savedPath + ".australian.json");
            australianFile.Save(new AppSettings { AustralianMode = true, SharedCeilingCm = 320, Mode = TeleportMode.Fly });
            File.WriteAllText(savedPath + ".australian.json", File.ReadAllText(savedPath + ".australian.json").Replace("\"AustralianMode\"", "\"ExperimentalAustralianInWrist\": true,\n  \"AustralianMode\""));
            Check(australianFile.Load() is { AustralianMode: true, SharedCeilingCm: 320, Mode: TeleportMode.Fly } &&
                AppSettings.FreshDefaults is { AustralianMode: false, SharedCeilingCmSaved: 250 } &&
                typeof(AppSettings).GetProperties().All(property => !property.Name.Contains("AustralianInWrist")),
                "Australian mode and its ceiling height survive a reload (off and 250 cm by default); an old settings file that still has the wrist editor toggle loads fine");
            File.Delete(savedPath + ".australian.json");

            // Gravity, flip time and gravity delay: defaults, steps (5 %, 50 ms, 100 ms), limits, and they survive a reload.
            var australianSteps = gimmicks.PanelStateNow;
            bool stepDefaults = australianSteps is { AustralianGravity: 100, AustralianFlipMs: 500, AustralianGravityDelayMs: 1000 } &&
                AppSettings.FreshDefaults is { AustralianGravity: 100, AustralianFlipMs: 500, AustralianGravityDelayMs: 1000 };
            gimmicks.Act(DashboardAction.AustralianGravityUp);
            bool gravityTop = gimmicks.PanelStateNow.AustralianGravity == 100;
            gimmicks.Act(DashboardAction.AustralianGravityDown);
            bool gravityStep = gimmicks.PanelStateNow.AustralianGravity == 95;
            for (int i = 0; i < 100; i++) gimmicks.Act(DashboardAction.AustralianGravityDown);
            bool gravityBottom = gimmicks.PanelStateNow.AustralianGravity == -100;
            for (int i = 0; i < 3; i++) gimmicks.Act(DashboardAction.AustralianFlipUp);
            bool flipStep = gimmicks.PanelStateNow.AustralianFlipMs == 650;
            for (int i = 0; i < 100; i++) gimmicks.Act(DashboardAction.AustralianFlipUp);
            bool flipTop = gimmicks.PanelStateNow.AustralianFlipMs == 3000;
            for (int i = 0; i < 100; i++) gimmicks.Act(DashboardAction.AustralianFlipDown);
            bool flipBottom = gimmicks.PanelStateNow.AustralianFlipMs == 0;
            gimmicks.Act(DashboardAction.AustralianDelayUp);
            bool delayStep = gimmicks.PanelStateNow.AustralianGravityDelayMs == 1100;
            for (int i = 0; i < 100; i++) gimmicks.Act(DashboardAction.AustralianDelayUp);
            bool delayTop = gimmicks.PanelStateNow.AustralianGravityDelayMs == 5000;
            for (int i = 0; i < 100; i++) gimmicks.Act(DashboardAction.AustralianDelayDown);
            bool delayBottom = gimmicks.PanelStateNow.AustralianGravityDelayMs == 0;
            Check(stepDefaults && gravityTop && gravityStep && gravityBottom && flipStep && flipTop && flipBottom && delayStep && delayTop && delayBottom &&
                gimmicks.SettingsNow is { AustralianGravity: -100, AustralianFlipMs: 0, AustralianGravityDelayMs: 0 },
                "Australian gravity steps by 5 % within -100..100 (100 by default), the flip time by 50 ms within 0..3000 (500 by default), the gravity delay by 100 ms within 0..5000 (1000 by default)");
            var australianTimes = new SettingsFile(savedPath + ".australian.json");
            australianTimes.Save(new AppSettings { AustralianGravity = -40, AustralianFlipMs = 1250, AustralianGravityDelayMs = 2500 });
            Check(australianTimes.Load() is { AustralianGravity: -40, AustralianFlipMs: 1250, AustralianGravityDelayMs: 2500 },
                "Australian gravity, flip time and gravity delay survive a reload");
            File.Delete(savedPath + ".australian.json");

            // The Australian item is always in the wrist menu editor's list (not on the menu until placed), is placed like any item, switches Australian mode,
            // and a layout that has it placed keeps it.
            using var wrist = new MainWindow(connectOnShow: false);
            wrist.AssumeDriverReady(true);
            bool notByDefault = wrist.WristSlotsNow.All(key => key != "toggle:Australian") && !WristLayout.DefaultSlots().Contains("toggle:Australian");
            wrist.SetWristGrid(4, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), null, null]); // room for a seventh item
            wrist.Act(DashboardAction.Settings);
            wrist.Act(DashboardAction.WristSettings);
            wrist.Act(DashboardAction.WristLayoutEdit);
            var listed = DashboardPanel.WristPalette(wrist.PanelStateNow);
            int australianRow = listed.FindIndex(entry => entry.Key == "toggle:Australian");
            var australianCard = DashboardPanel.WristCard(australianRow, 0);
            var cardMiddle = new Point(australianCard.X + australianCard.Width / 2, australianCard.Y + australianCard.Height / 2);
            bool inList = australianRow >= 0 && listed[australianRow].Label == "Australian";
            wrist.PointerAt(cardMiddle, true);
            wrist.PointerAt(cardMiddle, false);
            bool onTheGrid = wrist.WristSlotsNow[6] == "toggle:Australian" && wrist.WristLayoutNow.Entries.Any(entry => entry.Toggle == WristToggle.Australian);
            Check(notByDefault && inList && onTheGrid && WristLayout.Catalog(null).Any(entry => entry.Key == "toggle:Australian") &&
                WristLayout.Create(["toggle:Australian", "Fly"], 4, 2).Entries.Count == 2,
                "The Australian item is always in the wrist menu editor's list without being on the menu, it can be placed on the grid, and a layout with it placed keeps it");
            var australianEntry = wrist.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Australian);
            wrist.ActivateWrist(australianEntry);
            bool wristOn = wrist.PanelStateNow is { AustralianMode: true, Mode: TeleportMode.SpaceDrag } && wrist.WristToggles().IsOn(WristToggle.Australian);
            var outlined = new int[WristLayout.MaxOutlines];
            int outlineCount = WristMenu.SelectedSlots(outlined, null, wrist.WristLayoutNow, null, wrist.WristToggles());
            wrist.ActivateWrist(australianEntry);
            bool wristOff = wrist.PanelStateNow is { AustralianMode: false, Mode: TeleportMode.Normal } && !wrist.WristToggles().IsOn(WristToggle.Australian);
            Check(wristOn && wristOff && outlineCount == 1 && wrist.WristLayoutNow.Entries[outlined[0]].Toggle == WristToggle.Australian,
                "The wrist item turns Australian mode on (outlined, and no mode is) and off again (the previous mode returns)");
            wrist.Act(DashboardAction.WristResetSettings);
            wrist.Act(DashboardAction.WristResetConfirm);
            Check(wrist.WristSlotsNow.All(key => key != "toggle:Australian") && DashboardPanel.WristPalette(wrist.PanelStateNow).Any(entry => entry.Key == "toggle:Australian"),
                "Wrist Reset settings takes the Australian item off the menu, and it stays in the list");
        }

    }

    /// <summary>Triple press on a stepper's value resets it; held steppers repeat twice as fast after 3 s; flight speeds have no upper limit.</summary>
    private static void StepperResetChecks()
    {
        var panel = new PanelState(true, TeleportMode.Circle, CircleControls.Default, "", true);
        var fly = panel with { Mode = TeleportMode.Fly, FlyDirection = DragPivot.Headset, IdleHoverBobbing = true };
        var sweep = panel with { Mode = TeleportMode.Sweep };
        var bobbing = panel with { GimmicksOpen = true, Gimmick = Gimmicks.BobbingPage, IdleHoverBobbing = true };
        var wristPage = panel with { SettingsOpen = true, WristSettingsOpen = true, WristMenu = WristMenuHand.Right };
        var wristEditor = wristPage with { WristLayoutOpen = true };
        var settingsPage = panel with { SettingsOpen = true };
        bool Value(PanelState state, int x, int y, DashboardAction expected) => DashboardPanel.StepperValueAt(new PointF(x, y), state) == expected;
        Check(Value(panel, 390, 354, DashboardAction.RadiusDown) && Value(panel, 624, 354, DashboardAction.PointsDown) && Value(panel, 860, 354, DashboardAction.IntervalDown) &&
            Value(sweep, 390, 447, DashboardAction.RowDistanceDown) && Value(sweep, 860, 354, DashboardAction.SweepPointsDown) &&
            Value(fly, 160, 353, DashboardAction.FlySpeedDown) && Value(fly, 390, 445, DashboardAction.FlyTopSpeedDown) && Value(fly, 624, 353, DashboardAction.BoostSpeedDown) &&
            Value(fly, 160, 445, DashboardAction.GravityDown) && Value(fly, 860, 353, DashboardAction.ResistanceDown) && Value(bobbing, 623, 346, DashboardAction.HoverIntensityDown) && Value(bobbing, 859, 346, DashboardAction.BobbingTimeDown) &&
            Value(settingsPage, 860, 390, DashboardAction.FlightLineDown) && Value(wristPage, 390, 353, DashboardAction.WristSizeDown) && Value(wristEditor, 260, 320, DashboardAction.WristColumnsDown),
            "Every stepper's value area finds its stepper (pattern, sweep, flight, Settings, wrist pages)");
        Check(Value(bobbing with { IdleHoverBobbing = false }, 623, 346, DashboardAction.None) && Value(bobbing with { IdleHoverBobbing = false }, 859, 346, DashboardAction.None) && Value(fly with { FlyDirection = DragPivot.Headset }, 390, 537, DashboardAction.None) &&
            Value(panel, 305, 354, DashboardAction.None) && Value(panel, 520, 140, DashboardAction.None) && Value(panel, 900, 730, DashboardAction.None) &&
            Value(fly with { GimmicksOpen = true }, 160, 353, DashboardAction.None) && Value(panel with { Mode = TeleportMode.Normal }, 390, 354, DashboardAction.None), // Space Turn is off here, so its stepper is not active
            "A point on a button, off a row, on a disabled stepper or under the Gimmicks page is not a stepper value");
        using var taps = new MainWindow(connectOnShow: false);
        taps.SelectMode(TeleportMode.Circle);
        for (int i = 0; i < 3; i++) taps.Act(DashboardAction.RadiusUp);
        void Press(int x, int y) { taps.PointerAt(new Point(x, y), true); taps.PointerAt(new Point(x, y), false); }
        decimal Radius() => taps.PanelStateNow.Settings.Radius;
        Press(390, 354); Press(390, 354);
        bool twoDoNothing = Radius() == CircleControls.Default.Radius + .75m;
        Press(390, 354);
        bool threeReset = Radius() == CircleControls.Default.Radius && taps.SettingsNow.Circle.Radius == CircleControls.Default.Radius;
        taps.Act(DashboardAction.RadiusUp);
        Press(390, 354); Press(390, 354); Press(100, 700); Press(390, 354);
        bool otherPressBreaks = Radius() == CircleControls.Default.Radius + .25m;
        Press(100, 700);
        Press(390, 354); Press(390, 354);
        Thread.Sleep(MainWindow.TripleTapMs + 50);
        Press(390, 354);
        bool slowBreaks = Radius() == CircleControls.Default.Radius + .25m;
        Press(100, 700);
        Press(390, 354); Press(624, 354); Press(390, 354);
        bool otherStepperBreaks = Radius() == CircleControls.Default.Radius + .25m;
        Press(100, 700);
        Press(390, 354); Press(390, 354); Press(390, 354);
        bool fourthCounts = Radius() == CircleControls.Default.Radius;
        Check(twoDoNothing && threeReset && otherPressBreaks && slowBreaks && otherStepperBreaks && fourthCounts,
            "Three presses within 600 ms on a stepper's value reset it to its default; fewer, slower ones, or another press in between do not");
        // Shared actions reset what the stepper shows now: Sweep width is not the circle radius; Flight gravity is not Space Drag's.
        taps.SelectMode(TeleportMode.Sweep);
        for (int i = 0; i < 2; i++) taps.Act(DashboardAction.RadiusUp);
        taps.Act(DashboardAction.PointsUp);
        Press(390, 354); Press(390, 354); Press(390, 354);
        bool sweepWidth = taps.PanelStateNow.Sweep.Width == SweepControls.Default.Width && taps.PanelStateNow.Sweep.Rows == SweepControls.Default.Rows + 1 && taps.PanelStateNow.Settings.Radius == CircleControls.Default.Radius;
        taps.SelectMode(TeleportMode.SpaceDrag);
        for (int i = 0; i < 3; i++) taps.Act(DashboardAction.GravityUp);
        int dragGravity = taps.PanelStateNow.Gravity;
        taps.SelectMode(TeleportMode.Fly);
        for (int i = 0; i < 3; i++) { taps.Act(DashboardAction.GravityUp); taps.Act(DashboardAction.FlySpeedUp); taps.Act(DashboardAction.FlyTopSpeedUp); taps.Act(DashboardAction.BoostSpeedUp); }
        Press(160, 445); Press(160, 445); Press(160, 445); // Gravity
        Press(160, 353); Press(160, 353); Press(160, 353); // Speed
        Press(390, 445); Press(390, 445); Press(390, 445); // Top speed
        Press(624, 353); Press(624, 353); Press(624, 353); // Boost speed
        var flown = taps.PanelStateNow;
        taps.SelectMode(TeleportMode.SpaceDrag);
        bool gravityPerMode = dragGravity > 0 && flown.Gravity == 0 && taps.PanelStateNow.Gravity == dragGravity;
        bool flightDefaults = flown is { FlySpeed: 2m, FlyTopSpeed: 5m, BoostSpeed: 5m } && taps.SettingsNow is { FlySpeed: 2m, FlyTopSpeed: 5m, FlyBoostSpeed: 5m };
        Check(sweepWidth && gravityPerMode && flightDefaults,
            "Shared steppers reset the value they show now (Sweep width, Flight gravity); the other mode's value stays; the speeds go back to 2, 5 and 5 m/s");
        // Settings and the wrist grid steppers use the same path.
        taps.Act(DashboardAction.Settings);
        for (int i = 0; i < 5; i++) taps.Act(DashboardAction.FlightLineUp);
        int lineBefore = taps.SettingsNow.FlightDirectionLineCm ?? 0;
        Press(860, 390); Press(860, 390); Press(860, 390);
        Check(lineBefore == 25 && taps.SettingsNow.FlightDirectionLineCm == AppSettings.FreshDefaults.FlightDirectionLineCm, "The flight direction line stepper resets to its default on the Settings page");

        // Fast advance: a held stepper repeats at 90 ms (45 ms for the percentage ones) and doubles its speed every 3 s it stays held.
        Check(MainWindow.RepeatIntervalMs(DashboardAction.FlySpeedUp, 0) == 90 && MainWindow.RepeatIntervalMs(DashboardAction.FlySpeedUp, 3000) == 90 &&
            MainWindow.RepeatIntervalMs(DashboardAction.FlySpeedUp, 3001) == 45 && MainWindow.RepeatIntervalMs(DashboardAction.FlySpeedUp, 6000) == 45 &&
            MainWindow.RepeatIntervalMs(DashboardAction.FlySpeedUp, 6001) == 22.5 && MainWindow.RepeatIntervalMs(DashboardAction.GravityDown, 2000) == 45 &&
            MainWindow.RepeatIntervalMs(DashboardAction.GravityDown, 5000) == 22.5 && MainWindow.RepeatIntervalMs(DashboardAction.AustralianCeilingUp, 10000) == 11.25 &&
            MainWindow.RepeatIntervalMs(DashboardAction.FlySpeedUp, long.MaxValue) > 0,
            "A held stepper doubles its repeat speed every 3 seconds, and a hold of any length keeps a valid interval");

        // Flight speeds have no upper limit, and a huge value still fits its box.
        using var speeds = new MainWindow(connectOnShow: false);
        speeds.SelectMode(TeleportMode.Fly);
        for (int i = 0; i < 150; i++) { speeds.Act(DashboardAction.FlySpeedUp); speeds.Act(DashboardAction.FlyTopSpeedUp); speeds.Act(DashboardAction.BoostSpeedUp); }
        var fast = speeds.PanelStateNow;
        Check(fast.FlySpeed == 2m + 150 * .25m && fast.FlyTopSpeed == 5m + 150 * .5m && fast.BoostSpeed > 100m && FlightSteering.AdjustBoostSpeed(100, true) == 101 &&
            FlightSteering.AdjustTopSpeed(100, 2, true) == 100.5m && FlightSteering.AdjustTopSpeed(100, 2, false) == 99.5m &&
            new[] { 99999.75m, 100000m, 1234567m, 2500000000m, 7.9e28m }.All(speed => DashboardPanel.SpeedText(speed).Length <= 8),
            "Speed, top speed and boost speed have no upper limit and huge values stay short enough to read");
        TextOverflowCheck(new PanelState(true, TeleportMode.Fly, CircleControls.Default, "", true, FlySpeed: 99999.75m, FlyTopSpeed: 1234567m, BoostSpeed: 2500000000m));
    }

    private static void TextOverflowCheck(PanelState state)
    {
        using var panel = new DashboardPanel();
        DashboardPanel.TextOverflows.Clear();
        panel.Render(state);
        Check(DashboardPanel.TextOverflows.Count == 0, "Huge speed values do not overflow their boxes: " + string.Join("; ", DashboardPanel.TextOverflows));
    }
}
