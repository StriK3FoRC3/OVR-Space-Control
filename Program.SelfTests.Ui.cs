// Program: self-test checks driving the main window UI (settings, point editor, repeat, Experimental page).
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

            WristEditorChecks(ui);
            ExperimentalChecks(ui, savedPath);
            AustralianChecks(ui);
        }
        finally
        {
            File.Delete(uiLibraryPath);
            string uiLibraryFolder = Path.ChangeExtension(uiLibraryPath, null);
            if (Directory.Exists(uiLibraryFolder)) Directory.Delete(uiLibraryFolder, true);
        }
    }

    private static void ExperimentalChecks(MainWindow ui, string savedPath)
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
            repeat.Act(DashboardAction.Experimental);
            repeat.Act(DashboardAction.Experimental);
            repeat.Act(DashboardAction.Experimental);
            Visit();
            var neverRepeats = steppers.Where(action => !allowed.Contains(action)).ToArray();
            Check(neverRepeats.Length == 0, "Every stepper can repeat on its own page: " + string.Join(", ", neverRepeats));
        }

        // Experimental page: the app icon opens and closes it, nothing lights up under it, Settings and the mode tabs close it, and it is never saved as open.
        {
            using var experimental = new MainWindow(connectOnShow: false);
            experimental.SelectMode(TeleportMode.SpaceDrag);
            var logoPoint = new PointF(60, 50);
            var iconHit = DashboardPanel.HitTarget(logoPoint, experimental.PanelStateNow);
            experimental.Act(iconHit.Action);
            var opened = experimental.PanelStateNow;
            bool openedByIcon = iconHit.Action == DashboardAction.Experimental && iconHit.Bounds.IsEmpty && opened is { ExperimentalOpen: true, SettingsOpen: true };
            var openIcon = DashboardPanel.HitTarget(logoPoint, opened);
            experimental.Act(openIcon.Action);
            bool closedByIcon = openIcon.Action == DashboardAction.Experimental && openIcon.Bounds.IsEmpty && experimental.PanelStateNow is { ExperimentalOpen: false, SettingsOpen: false };
            experimental.Act(DashboardAction.Experimental);
            experimental.Act(DashboardPanel.HitTest(new PointF(900, 730), experimental.PanelStateNow));
            bool closedBySettings = experimental.PanelStateNow is { ExperimentalOpen: false, SettingsOpen: false };
            experimental.Act(DashboardAction.Experimental);
            experimental.Act(DashboardPanel.HitTest(new PointF(150, 110), experimental.PanelStateNow));
            bool closedByTab = experimental.PanelStateNow is { ExperimentalOpen: false, SettingsOpen: false, Mode: TeleportMode.SpaceDrag };
            experimental.Act(DashboardAction.Experimental);
            experimental.Act(DashboardPanel.HitTest(new PointF(870, 110), experimental.PanelStateNow));
            bool closedByTeleportTab = experimental.PanelStateNow is { ExperimentalOpen: false, SettingsOpen: false, Mode: TeleportMode.Normal };
            Check(openedByIcon && closedByIcon && closedBySettings && closedByTab && closedByTeleportTab &&
                typeof(AppSettings).GetProperties().All(property => !property.Name.Contains("ExperimentalOpen")),
                "The app icon opens and closes the hidden Experimental page without a hover; Settings and the mode tabs close it; the page being open is not a saved setting");

            experimental.SelectMode(TeleportMode.Fly);
            experimental.Act(DashboardAction.GravityUp);
            experimental.Act(DashboardAction.GravityUp);
            int flightGravityShown = experimental.PanelStateNow.Gravity;
            experimental.Act(DashboardAction.Experimental);
            var page = experimental.PanelStateNow;
            Check(DashboardPanel.HitTest(new PointF(100, 250), page) == DashboardAction.AustralianMode &&
                DashboardPanel.HitTest(new PointF(78, 450), page) == DashboardAction.AustralianCeilingDown &&
                DashboardPanel.HitTest(new PointF(236, 450), page) == DashboardAction.AustralianCeilingUp &&
                DashboardPanel.HitTest(new PointF(100, 630), page) == DashboardAction.AustralianInWrist &&
                DashboardPanel.HitTest(new PointF(540, 430), page) == DashboardAction.AustralianGravityDown && DashboardPanel.HitTest(new PointF(700, 430), page) == DashboardAction.AustralianGravityUp &&
                DashboardPanel.HitTest(new PointF(78, 530), page) == DashboardAction.AustralianFlipDown && DashboardPanel.HitTest(new PointF(236, 530), page) == DashboardAction.AustralianFlipUp &&
                DashboardPanel.HitTest(new PointF(540, 530), page) == DashboardAction.AustralianDelayDown && DashboardPanel.HitTest(new PointF(700, 530), page) == DashboardAction.AustralianDelayUp &&
                DashboardPanel.HitTest(new PointF(100, 250), page with { ExperimentalOpen = false }) != DashboardAction.AustralianMode,
                "The Experimental page has the Australian mode toggle, the ceiling, gravity, flip time and gravity delay buttons and the wrist menu editor toggle");
            Check(DashboardPanel.HitTest(new PointF(100, 310), page) == DashboardAction.AustralianInvertLeftRight && page.AustralianInvertLeftRight &&
                DashboardPanel.HitTest(new PointF(100, 310), page with { ExperimentalOpen = false }) != DashboardAction.AustralianInvertLeftRight,
                "The Experimental page has the Invert left/right toggle (on by default)");
            experimental.Act(DashboardAction.AustralianInvertLeftRight);
            bool invertOn = !experimental.PanelStateNow.AustralianInvertLeftRight && !experimental.SettingsNow.AustralianInvertLeftRight;
            var invertFile = new SettingsFile(savedPath + ".invert.json");
            invertFile.Save(new AppSettings { AustralianInvertLeftRight = false });
            bool invertSaved = invertFile.Load() is { AustralianInvertLeftRight: false } && AppSettings.FreshDefaults.AustralianInvertLeftRight;
            File.Delete(savedPath + ".invert.json");
            experimental.Act(DashboardAction.AustralianInvertLeftRight);
            Check(invertOn && invertSaved && experimental.PanelStateNow.AustralianInvertLeftRight, "Invert left/right toggles, is saved and reloaded, and is on by default");
            experimental.Act(DashboardAction.AustralianMode);
            bool refused = !experimental.PanelStateNow.AustralianMode && experimental.PanelStateNow.Mode == TeleportMode.Fly &&
                experimental.PanelStateNow.Status == "Australian mode needs the SteamVR driver (install it in Settings, then restart SteamVR).";
            experimental.AssumeDriverReady(true);
            experimental.Act(DashboardAction.AustralianMode);
            var australianOn = experimental.PanelStateNow;
            bool replaces = australianOn is { AustralianMode: true, Mode: TeleportMode.SpaceDrag } && flightGravityShown > 0 && australianOn.Gravity == 0 &&
                experimental.SettingsNow is { AustralianMode: true, Mode: TeleportMode.Fly };
            for (int i = 0; i < 3; i++) experimental.Act(DashboardAction.AustralianCeilingUp);
            int raised = experimental.PanelStateNow.AustralianCeilingCm;
            for (int i = 0; i < 100; i++) experimental.Act(DashboardAction.AustralianCeilingDown);
            int lowest = experimental.PanelStateNow.AustralianCeilingCm;
            experimental.Act(DashboardAction.AustralianMode);
            bool backToFlight = experimental.PanelStateNow is { AustralianMode: false, Mode: TeleportMode.Fly } && experimental.PanelStateNow.Gravity == flightGravityShown &&
                experimental.SettingsNow is { AustralianMode: false, Mode: TeleportMode.Fly };
            Check(refused && raised == AppSettings.DefaultAustralianCeilingCm + 30 && lowest == AppSettings.MinAustralianCeilingCm,
                "Australian mode is refused with a clear message without the new driver, and its ceiling steps by 10 cm down to 100 cm");
            Check(replaces && backToFlight,
                "While Australian mode is on the mode is Space Drag with its own settings (the saved mode stays), and turning it off selects the previous mode again");
            experimental.Act(DashboardAction.AustralianMode);
            experimental.SelectMode(TeleportMode.Circle);
            Check(experimental.PanelStateNow is { AustralianMode: false, Mode: TeleportMode.Circle } && experimental.SettingsNow is { AustralianMode: false, Mode: TeleportMode.Circle },
                "Choosing a mode while Australian mode is on ends it and selects that mode");
            var australianFile = new SettingsFile(savedPath + ".australian.json");
            australianFile.Save(new AppSettings { AustralianMode = true, AustralianCeilingCm = 320, ExperimentalAustralianInWrist = true, Mode = TeleportMode.Fly });
            Check(australianFile.Load() is { AustralianMode: true, AustralianCeilingCm: 320, ExperimentalAustralianInWrist: true, Mode: TeleportMode.Fly } &&
                AppSettings.FreshDefaults is { AustralianMode: false, AustralianCeilingCm: 250, ExperimentalAustralianInWrist: false } &&
                WristMenuSettings.Reset(new AppSettings { ExperimentalAustralianInWrist = true }).ExperimentalAustralianInWrist,
                "Australian mode, its ceiling height and the wrist editor toggle survive a reload (off and 250 cm by default), and the wrist Reset settings leaves the experimental toggle alone");
            File.Delete(savedPath + ".australian.json");

            // Gravity, flip time and gravity delay: defaults, steps (5 %, 50 ms, 100 ms), limits, and they survive a reload.
            var australianSteps = experimental.PanelStateNow;
            bool stepDefaults = australianSteps is { AustralianGravity: 100, AustralianFlipMs: 500, AustralianGravityDelayMs: 1000 } &&
                AppSettings.FreshDefaults is { AustralianGravity: 100, AustralianFlipMs: 500, AustralianGravityDelayMs: 1000 };
            experimental.Act(DashboardAction.AustralianGravityUp);
            bool gravityTop = experimental.PanelStateNow.AustralianGravity == 100;
            experimental.Act(DashboardAction.AustralianGravityDown);
            bool gravityStep = experimental.PanelStateNow.AustralianGravity == 95;
            for (int i = 0; i < 100; i++) experimental.Act(DashboardAction.AustralianGravityDown);
            bool gravityBottom = experimental.PanelStateNow.AustralianGravity == -100;
            for (int i = 0; i < 3; i++) experimental.Act(DashboardAction.AustralianFlipUp);
            bool flipStep = experimental.PanelStateNow.AustralianFlipMs == 650;
            for (int i = 0; i < 100; i++) experimental.Act(DashboardAction.AustralianFlipUp);
            bool flipTop = experimental.PanelStateNow.AustralianFlipMs == 3000;
            for (int i = 0; i < 100; i++) experimental.Act(DashboardAction.AustralianFlipDown);
            bool flipBottom = experimental.PanelStateNow.AustralianFlipMs == 0;
            experimental.Act(DashboardAction.AustralianDelayUp);
            bool delayStep = experimental.PanelStateNow.AustralianGravityDelayMs == 1100;
            for (int i = 0; i < 100; i++) experimental.Act(DashboardAction.AustralianDelayUp);
            bool delayTop = experimental.PanelStateNow.AustralianGravityDelayMs == 5000;
            for (int i = 0; i < 100; i++) experimental.Act(DashboardAction.AustralianDelayDown);
            bool delayBottom = experimental.PanelStateNow.AustralianGravityDelayMs == 0;
            Check(stepDefaults && gravityTop && gravityStep && gravityBottom && flipStep && flipTop && flipBottom && delayStep && delayTop && delayBottom &&
                experimental.SettingsNow is { AustralianGravity: -100, AustralianFlipMs: 0, AustralianGravityDelayMs: 0 },
                "Australian gravity steps by 5 % within -100..100 (100 by default), the flip time by 50 ms within 0..3000 (500 by default), the gravity delay by 100 ms within 0..5000 (1000 by default)");
            var australianTimes = new SettingsFile(savedPath + ".australian.json");
            australianTimes.Save(new AppSettings { AustralianGravity = -40, AustralianFlipMs = 1250, AustralianGravityDelayMs = 2500 });
            Check(australianTimes.Load() is { AustralianGravity: -40, AustralianFlipMs: 1250, AustralianGravityDelayMs: 2500 },
                "Australian gravity, flip time and gravity delay survive a reload");
            File.Delete(savedPath + ".australian.json");

            // The Australian item in the wrist menu editor: listed only while the Experimental toggle is on, placed like any item, switches Australian mode,
            // and hiding it takes it off the wrist menu again (its cell stays empty).
            using var wrist = new MainWindow(connectOnShow: false);
            wrist.AssumeDriverReady(true);
            wrist.SetWristGrid(4, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), null, null]); // room for a seventh item
            void OpenEditor() { wrist.Act(DashboardAction.Settings); wrist.Act(DashboardAction.WristSettings); wrist.Act(DashboardAction.WristLayoutEdit); }
            void ToggleInWrist() { wrist.Act(DashboardAction.Experimental); wrist.Act(DashboardAction.AustralianInWrist); wrist.Act(DashboardAction.Experimental); }
            OpenEditor();
            int paletteBefore = DashboardPanel.WristItemCount(wrist.PanelStateNow);
            bool absentFirst = DashboardPanel.WristPalette(wrist.PanelStateNow).All(entry => entry.Toggle != WristToggle.Australian) && !wrist.PanelStateNow.AustralianInWrist;
            wrist.Act(DashboardAction.Settings);
            ToggleInWrist();
            OpenEditor();
            var listed = DashboardPanel.WristPalette(wrist.PanelStateNow);
            int australianRow = listed.FindIndex(entry => entry.Key == "toggle:Australian");
            var australianCard = DashboardPanel.WristCard(australianRow, 0);
            var cardMiddle = new Point(australianCard.X + australianCard.Width / 2, australianCard.Y + australianCard.Height / 2);
            bool listedAfter = australianRow >= 0 && listed[australianRow].Label == "Australian" && DashboardPanel.WristItemCount(wrist.PanelStateNow) == paletteBefore + 1;
            wrist.PointerAt(cardMiddle, true);
            wrist.PointerAt(cardMiddle, false);
            bool onTheGrid = wrist.WristSlotsNow[6] == "toggle:Australian" && wrist.WristLayoutNow.Entries.Any(entry => entry.Toggle == WristToggle.Australian);
            Check(absentFirst && listedAfter && onTheGrid,
                "The Australian item is missing from the wrist menu editor's list until the Experimental toggle is on, and then it can be placed on the grid");
            var australianEntry = wrist.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Australian);
            wrist.ActivateWrist(australianEntry);
            bool wristOn = wrist.PanelStateNow is { AustralianMode: true, Mode: TeleportMode.SpaceDrag } && wrist.WristToggles().IsOn(WristToggle.Australian);
            var outlined = new int[WristLayout.MaxOutlines];
            int outlineCount = WristMenu.SelectedSlots(outlined, null, wrist.WristLayoutNow, null, wrist.WristToggles());
            wrist.ActivateWrist(australianEntry);
            bool wristOff = wrist.PanelStateNow is { AustralianMode: false, Mode: TeleportMode.Normal } && !wrist.WristToggles().IsOn(WristToggle.Australian);
            Check(wristOn && wristOff && outlineCount == 1 && wrist.WristLayoutNow.Entries[outlined[0]].Toggle == WristToggle.Australian,
                "The wrist item turns Australian mode on (outlined, and no mode is) and off again (the previous mode returns)");
            wrist.Act(DashboardAction.Settings);
            ToggleInWrist();
            OpenEditor();
            bool removed = !wrist.PanelStateNow.AustralianInWrist && wrist.WristSlotsNow.All(key => key != "toggle:Australian") && wrist.WristSlotsNow[6] is null &&
                wrist.WristLayoutNow.Entries.All(entry => entry.Toggle != WristToggle.Australian) && DashboardPanel.WristItemCount(wrist.PanelStateNow) == paletteBefore;
            wrist.Act(DashboardAction.Settings);
            ToggleInWrist();
            OpenEditor();
            bool backInList = DashboardPanel.WristPalette(wrist.PanelStateNow).Any(entry => entry.Key == "toggle:Australian") && wrist.WristSlotsNow[6] is null;
            wrist.Act(DashboardAction.WristResetSettings);
            wrist.Act(DashboardAction.WristResetConfirm);
            Check(removed && backInList && wrist.PanelStateNow.AustralianInWrist,
                "Hiding the Australian item takes it off the wrist menu and out of the list (its cell stays empty); showing it again lists it; wrist Reset settings keeps the toggle");
        }

    }
}
