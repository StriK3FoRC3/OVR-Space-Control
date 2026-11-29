// Program: self-test checks for the pattern library, settings file migration and debug logging.
using System.Numerics;

internal static partial class Program
{
    private static void SettingsChecks(string savedPath, PanelState panel, SavedPattern draft, Vector3 placed, Vector3 recordedPosition)
    {
        try
        {
            File.WriteAllText(savedPath, """{"1":{"Points":[{"X":1,"Y":2,"Z":3}],"IntervalMs":110}}""");
            var library = new PatternLibrary(savedPath);
            var timed = new SavedPattern([Vector3.UnitX, Vector3.UnitX * 3], 70)
                { Repeat = false, SmoothTransition = true, TravelTimesMs = [100, 300] };
            library.Save(4, timed);
            Check(library.Load(4) is { SmoothTransition: true, TravelTimesMs: [100, 300] },
                "Custom travel times and movement mode persist");
            var timedRun = new CustomPlayback(timed);
            var origin = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Zero);
            Check(timedRun.Sample(0, origin, origin).Point == Vector3.UnitX &&
                !timedRun.Sample(100, origin, origin).Complete &&
                timedRun.Sample(150, origin, origin).Point == Vector3.UnitX * 2 &&
                timedRun.Sample(300, origin, origin).Complete,
                "Smooth custom playback uses the destination's travel time and finishes on arrival");
            var flip = new CustomPlayback(timed with
            {
                EditedValues = [[1, null, 0, 0, 60, 0, 100], [3, null, 0, 180, 60, 180, 300]]
            });
            flip.Sample(0, origin, origin);
            Check(MathF.Abs(flip.Sample(150, origin, origin).Angles.X - MathF.PI / 2) < .001f,
                "Smooth custom playback pitches through vertical instead of turning sideways");
            var editedPanel = panel with { Mode = TeleportMode.Custom, Custom = panel.Custom with
                { Selected = 0, EditScroll = 0, Pattern = timed } };
            Check(DashboardPanel.HitTest(new Point(340, 300), editedPanel) == DashboardAction.PointCell &&
                DashboardPanel.HitTest(new Point(430, 344), editedPanel) ==
                    DashboardAction.PointCell + DashboardPanel.PointColumns + 1 &&
                timed.CellText(0, 1) == "-" && timed.CellText(0, 5) == "-",
                "Numbered point rows expose editable cells and show absent values as dashes");
            // The point table scrolls by pixels: cells hit at their scrolled position, clipped to the table; Add point and Save sit at the panel bottom.
            var bigPattern = new SavedPattern(Enumerable.Range(0, 20).Select(i => new Vector3(i, 0, 0)).ToArray(), 100);
            var bigPanel = editedPanel with { Custom = editedPanel.Custom with { Pattern = bigPattern } };
            var bigScrolled = bigPanel with { Custom = bigPanel.Custom with { EditScroll = 561 } };
            int Cell(int index) => (int)DashboardAction.PointCell + index * DashboardPanel.PointColumns;
            var tableThumb = DashboardPanel.PointScrollThumb(0, 20);
            Check(DashboardPanel.PointScrollMax(20) == 561 && DashboardPanel.PointScrollMax(7) == 0 &&
                (int)DashboardPanel.HitTest(new Point(340, 300), bigPanel) == Cell(0) &&
                (int)DashboardPanel.HitTest(new Point(340, 598), bigPanel) == Cell(7) &&
                DashboardPanel.HitTest(new Point(340, 601), bigPanel) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(880, 170), bigPanel) == DashboardAction.AddPoint &&
                DashboardPanel.HitTest(new Point(700, 640), bigPanel) == DashboardAction.CancelPointEdit &&
                DashboardPanel.HitTest(new Point(880, 640), bigPanel) == DashboardAction.DonePoints &&
                DashboardPanel.HitTest(new Point(955, 400), bigPanel) == DashboardAction.PointScroll &&
                DashboardPanel.HitTest(new Point(955, 400), editedPanel) == DashboardAction.None &&
                (int)DashboardPanel.HitTest(new Point(340, 580), bigScrolled) == Cell(19) &&
                (int)DashboardPanel.HitTest(new Point(340, 289), bigScrolled) == Cell(12) &&
                DashboardPanel.HitTest(new Point(340, 286), bigScrolled) == DashboardAction.None &&
                DashboardPanel.HitTarget(new PointF(340, 289), bigScrolled).Bounds.Top == DashboardPanel.PointListBounds.Top &&
                (int)DashboardPanel.HitTest(new Point(340, 580), bigPanel with { Custom = bigPanel.Custom with { EditScroll = 99999 } }) == Cell(19),
                "The point table scrolls by pixels: cells hit at their scrolled position and clipped at the table edges, Add point and Save sit at the bottom");
            Check(tableThumb.Top == DashboardPanel.PointScrollTrack.Top && tableThumb.Height < DashboardPanel.PointScrollTrack.Height &&
                DashboardPanel.PointScrollThumb(561, 20).Bottom == DashboardPanel.PointScrollTrack.Bottom &&
                DashboardPanel.PointScrollToShow(19, 0, 20) == 561 && DashboardPanel.PointScrollToShow(0, 561, 20) == 0 &&
                DashboardPanel.PointScrollToShow(5, 0, 20) == 0 && DashboardPanel.PointScrollToShow(8, 0, 20) == 77,
                "The point table thumb is proportional and edited or added points scroll into view");
            {
                // Shared scroll helper: eased glide, list drag only past 6 px (smaller moves stay clicks), thumb drag, wheel.
                var scroll = new SmoothScroll();
                var track = new Rectangle(0, 0, 14, 400);
                scroll.To(100, 500, false);
                scroll.PressList(false, 200);
                scroll.Move(false, 204, track, 100, 500);
                bool smallMove = scroll.Offset == 100 && !scroll.Release(false);
                scroll.PressList(false, 200);
                scroll.Move(true, 150, track, 100, 500);
                bool otherPointerIgnored = scroll.Offset == 100;
                scroll.Move(false, 180, track, 100, 500);
                bool listDrag = scroll.Offset == 120 && scroll.Release(false) && !scroll.Release(false);
                scroll.PressThumb(false, 50, new Rectangle(0, 40, 14, 100), track, 500);
                scroll.Move(false, 150, track, 100, 500);
                bool thumbDrag = MathF.Abs(scroll.Offset - 500 * 140f / 300) < .01f && scroll.Release(false);
                scroll.To(0, 500, false);
                scroll.PressThumb(false, 300, new Rectangle(0, 0, 14, 100), track, 500);
                bool glides = scroll.Offset == 0 && scroll.Target > 300;
                System.Threading.Thread.Sleep(SmoothScroll.GlideMs + 40);
                scroll.Advance(500);
                bool glided = scroll.Offset > 300 && scroll.Offset == scroll.Target;
                scroll.Wheel(120, 500);
                bool wheel = scroll.Target == scroll.Offset - SmoothScroll.WheelPixels;
                scroll.To(900, 500, false);
                scroll.Advance(200);
                Check(smallMove && otherPointerIgnored && listDrag && thumbDrag && glides && glided && wheel && scroll.Offset == 200,
                    "Smooth scrolling glides on track clicks and the wheel, drags with the thumb or the list past 6 px, and stays in range");
            }
            var onePass = new CustomPlayback(draft with { RandomOrder = true, Repeat = false });
            Check(onePass.TakePoint(0).Index != onePass.TakePoint(70).Index && onePass.Finished && !onePass.Due(140),
                "A shuffled single pass visits every point once and stops");
            var single = new CustomPlayback(new SavedPattern([placed], 10) { RandomOrder = true });
            Check(single.TakePoint(0).Index == 1 && !single.Due(9) && single.Due(10), "Single-point random repeat");
            Check(library.Load(1) is { Repeat: true, RandomOrder: false, IntervalMs: 110 }, "Legacy patterns repeat sequentially");
            library.Save(1, draft with { IntervalMs = 10, Repeat = false, RandomOrder = true });
            library.Save(2, new SavedPattern([Vector3.UnitZ], 100));
            SavedPattern? loaded = new PatternLibrary(savedPath).Read().Values.Single(p => p.IntervalMs == 10);
            Check(loaded is { Repeat: false, RandomOrder: true } && loaded.IntervalMs == 10 && loaded.Points.SequenceEqual(draft.Points),
                "Pattern slots persist the points and interval without overwriting other slots");
            library.Save(3, new SavedPattern([recordedPosition], 100, "Test pattern", [1.5f]));
            Check(library.Load(3) is { Name: "Test pattern", Yaws: [1.5f], UseRecordedHeight: true }, "Named patterns retain their heading");
            library.Save(3, library.Load(3)! with { UseRecordedHeight = false });
            Check(library.Load(3) is { UseRecordedHeight: false, Yaws: [1.5f] }, "Height off persists independently of rotation");
            library.Delete(3);
            Check(library.Load(3) is null && library.Load(1) is not null, "Deleting one pattern preserves other patterns");

            var preferences = new SettingsFile(savedPath + ".settings.json");
            Check(preferences.Load() == AppSettings.FreshDefaults, "Missing settings use the fresh-install defaults");
            var changed = new AppSettings
            {
                Mode = TeleportMode.Custom, Enabled = false, Circle = new(8.25m, 16, 10, true),
                Drag = new DragControls(20.75m) { AccelerationStrength = 8.25m },
                Turn = new(false, 15.25m), StartMinimized = true, CloseToTray = true, MinimizeToTray = true, ShowCoordinates = false, LockDragHeight = true, SaveRotation = false, SaveHeight = false,
                SpaceDragBrakeStrength = 20, SpaceDrag3DBrakeStrength = 45, FlightGravity = 30, FlightResistance = 40, SpaceDragGravity = 5, SpaceDragResistance = 80,
                FlyRotationSmoothing = 70, DirectFlight = true, IdleHoverBobbing = true, HoverBobbingIntensity = 12, SpaceDragIdleHoverBobbing = true, SpaceDragHoverBobbingIntensity = 7, Drag3DIdleHoverBobbing = true, Drag3DHoverBobbingIntensity = 9, FlyBoostSpeed = 25m, CeilingCm = 5000, AustralianMode = true, AustralianCeilingCm = 275, FlyPitchOffset = 12, FlyYawOffset = -8, FlightDirectionLineCm = 65, WindowPosition = new Point(-420, 135),
                WristMenu = WristMenuHand.Right, WristMenuSizePercent = 120
            };
            preferences.Save(changed);
            Check(new SettingsFile(savedPath + ".settings.json").Load() == changed,
                "Mode, switches and numeric preferences survive a reload");
            Check(preferences.Load() is { WristMenu: WristMenuHand.Right, WristMenuSizePercent: 120 } &&
                AppSettings.FreshDefaults.WristMenu == WristMenuHand.Off, "The wrist menu is off by default and its hand and size persist");
            var movedWrist = WristMenu.DefaultPose(WristMenuHand.Right).Translate(new Vector3(.01f, .02f, -.03f));
            preferences.Save(changed with { WristMenuRightPose = WristMenu.ToArray(movedWrist) });
            Check(WristMenu.Sanitize(preferences.Load().WristMenuRightPose) is Matrix34 reloadedWrist && reloadedWrist.Matches(movedWrist) &&
                WristMenu.Sanitize([1, 2, 3]) is null && WristMenu.Sanitize(null) is null,
                "A moved wrist menu position survives a reload and bad positions fall back to the default");

            // "Reset settings" restores every WristMenu* setting (including ones added later) but keeps the chosen hand.
            var customizedWrist = changed with
            {
                WristMenu = WristMenuHand.Left, WristMenuSizePercent = 10, WristMenuTransparency = 70, WristMenuHideAngle = 45,
                WristMenuLeftPose = WristMenu.ToArray(movedWrist), WristMenuRightPose = WristMenu.ToArray(movedWrist),
                WristMenuPointedVisibility = 35, WristMenuOutlineAlwaysVisible = false, WristMenuHiddenModes = [TeleportMode.Fly], WristMenuOrder = ["Custom", "Fly"], WristMenuShownPatterns = ["a.json"],
                WristMenuColumns = 6, WristMenuRows = 3, WristMenuSlots = ["Fly", null, "toggle:Walls", null, null, null, null, null, null, null, null, null, null, null, null, null, null, "Custom"]
            };
            preferences.Save(customizedWrist);
            preferences.Save(customizedWrist with { WristMenuPointedVisibility = 0, WristMenuHiddenModes = [TeleportMode.Sweep, TeleportMode.Custom] });
            Check(preferences.Load() is { WristMenuPointedVisibility: 0, WristMenuSolidWhenPointed: null, WristMenuHiddenModes: [TeleportMode.Sweep, TeleportMode.Custom] } &&
                AppSettings.FreshDefaults is { WristMenuPointedVisibility: 100, WristMenuSolidWhenPointed: null, WristMenuHiddenModes: null },
                "Wrist menu mode selection and visibility when pointed at survive a reload; defaults show every mode and 100%");
            // The old on/off setting migrates: on = 100%, off = 0 (Off, no change when pointed at); a file with neither is 100%.
            string settingsFile = savedPath + ".settings.json";
            int LoadPointed(string json) { File.WriteAllText(settingsFile, json); return preferences.Load().WristMenuPointedVisibility; }
            Check(LoadPointed("""{"WristMenuSolidWhenPointed":true}""") == 100 && LoadPointed("""{"WristMenuSolidWhenPointed":false}""") == 0 &&
                LoadPointed("{}") == 100 && LoadPointed("""{"WristMenuPointedVisibility":40}""") == 40 && LoadPointed("""{"WristMenuPointedVisibility":0}""") == 0 &&
                LoadPointed("""{"WristMenuPointedVisibility":250}""") == 100 && LoadPointed("""{"WristMenuPointedVisibility":-3}""") == 0 &&
                WristMenu.PointedVisibilityFor(77, null) == 77 && WristMenu.PointedVisibilityFor(77, false) == 0 && WristMenu.PointedVisibilityFor(0, true) == 100,
                "Visibility when pointed at migrates from the old on/off setting (on = 100%, off = 0) and is kept between 0 and 100%");
            preferences.Save(changed with { WristMenuPointedVisibility = 60 });
            Check(!File.ReadAllText(settingsFile).Contains("WristMenuSolidWhenPointed") && preferences.Load().WristMenuPointedVisibility == 60,
                "The old on/off setting is never written again");
            Check(Math.Abs(WristMenu.BaseOpacity(40, 100, true) - 1) < 1e-6f && Math.Abs(WristMenu.BaseOpacity(40, 100, false) - .6f) < 1e-6f &&
                Math.Abs(WristMenu.BaseOpacity(40, 0, true) - .6f) < 1e-6f && Math.Abs(WristMenu.BaseOpacity(40, 35, true) - .35f) < 1e-6f &&
                Math.Abs(WristMenu.BaseOpacity(0, 0, true) - 1) < 1e-6f &&
                MainWindow.PercentStep(100, true, 5, 0, WristMenu.MaxPointedVisibility) == 100 && MainWindow.PercentStep(100, false, 5, 0, 100) == 95 &&
                MainWindow.PercentStep(10, false, 5, 0, 100) == 9 && MainWindow.PercentStep(5, true, 5, 0, 100) == 6 && MainWindow.PercentStep(9, true, 5, 0, 100) == 10 &&
                MainWindow.PercentStep(10, true, 5, 0, 100) == 15 && MainWindow.PercentStep(1, false, 5, 0, 100) == 0 && MainWindow.PercentStep(0, false, 5, 0, 100) == 0,
                "The pointed-at opacity is the setting while pointed at (0 = Off keeps the normal transparency) and its stepper goes 1% below 10%, then 5%, from 0 to 100%");
            preferences.Save(customizedWrist);
            Check(preferences.Load() is { WristMenuSizePercent: 10, WristMenuTransparency: 70, WristMenuHideAngle: 45 },
                "Wrist menu size down to 10%, transparency and hide angle survive a reload");
            Check(preferences.Load() is { FlightDirectionLineCm: 65 } && new AppSettings().FlightDirectionLineCm is null && new AppSettings().ShowFlightDirectionLine,
                "The flight direction line length survives a reload; old files without it fall back to the old on/off setting");
            var wristReset = WristMenuSettings.Reset(customizedWrist);
            bool everyWristSettingReset = true;
            foreach (var property in typeof(AppSettings).GetProperties())
            {
                if (!property.Name.StartsWith("WristMenu", StringComparison.Ordinal)) continue;
                object? expected = property.Name == nameof(AppSettings.WristMenu) ? WristMenuHand.Left : property.GetValue(AppSettings.FreshDefaults);
                everyWristSettingReset &= Equals(property.GetValue(wristReset), expected);
            }
            Check(everyWristSettingReset && wristReset.Mode == customizedWrist.Mode && wristReset.FlySpeed == customizedWrist.FlySpeed,
                "Reset settings restores every wrist menu setting, keeps the chosen controller and leaves other settings alone");
            preferences.Save(changed with { Mode = TeleportMode.SpaceDrag, Drag = new(2) });
            Check(preferences.Load() == changed with { Mode = TeleportMode.SpaceDrag, Drag = new(2) },
                "Saving again replaces the stored settings");
            File.WriteAllText(savedPath + ".settings.json", """{"Drag":{"Multiplier":2.75,"Accelerate":true}}""");
            Check(preferences.Load() is { FlyRotationSmoothing: 0 } legacy && legacy.Drag == new DragControls(2.75m),
                "Settings without acceleration strength load at 0x");
            preferences.Save(changed with { WristMenuOutlineAlwaysVisible = false });
            bool outlineSaved = preferences.Load() is { WristMenuOutlineAlwaysVisible: false };
            File.WriteAllText(savedPath + ".settings.json", "{}");
            Check(outlineSaved && preferences.Load().WristMenuOutlineAlwaysVisible && AppSettings.FreshDefaults.WristMenuOutlineAlwaysVisible,
                "Outline always visible is on by default and for old settings files, and its choice survives a reload");
            preferences.Save(changed with { WristMenuButtonBackground = false });
            bool backgroundSaved = preferences.Load() is { WristMenuButtonBackground: false };
            bool backgroundResets = WristMenuSettings.Reset(changed with { WristMenuButtonBackground = false }).WristMenuButtonBackground;
            File.WriteAllText(savedPath + ".settings.json", "{}");
            Check(backgroundSaved && backgroundResets && preferences.Load().WristMenuButtonBackground && AppSettings.FreshDefaults.WristMenuButtonBackground,
                "Wrist menu button background is on by default and for old settings files, its choice survives a reload, and Reset settings turns it back on");
            Check(AppSettings.FreshDefaults.PlaySpaceCenterColor == InterfaceStyle.DefaultAccentRgb && new AppSettings().PlaySpaceCenterColor == InterfaceStyle.DefaultAccentRgb,
                "The accent color defaults to the original purple for new installs and unset values");
            File.WriteAllText(savedPath + ".settings.json", """{"PlaySpaceCenterColor":16777215,"WristMenuHiddenModes":["Sweep"]}""");
            Check(preferences.Load() is { PlaySpaceCenterColor: 0xffffff, WristMenuOrder: null, WristMenuHiddenModes: [TeleportMode.Sweep] },
                "A saved accent and the old hidden-modes list load unchanged; no saved order means the default order");
            preferences.Save(changed with { PlaySpaceCenterColor = 0x00ff00, WristMenuOrder = ["Custom", "pattern:b.json", "Sweep"], WristMenuShownPatterns = ["b.json"], WristMenuHiddenModes = [TeleportMode.Fly] });
            Check(preferences.Load() is { PlaySpaceCenterColor: 0x00ff00, WristMenuOrder: ["Custom", "pattern:b.json", "Sweep"], WristMenuShownPatterns: ["b.json"], WristMenuHiddenModes: [TeleportMode.Fly] },
                "The accent color and the wrist menu order and visibility survive a reload");
            // The wrist menu grid is saved as columns, rows and one key per cell (null = empty); files from before the grid migrate on load.
            string?[] savedSlots = ["Fly", null, "toggle:Walls", "pattern:b.json", null, "Sweep"];
            string?[] savedWide = ["Fly", WristLayout.SpanMarker, "toggle:Walls", "pattern:b.json", null, "Sweep"];
            preferences.Save(changed with { WristMenuColumns = 3, WristMenuRows = 2, WristMenuSlots = savedWide });
            var reloadedWide = preferences.Load();
            var reloadedWideLayout = WristLayout.Create(WristLayout.Restore(reloadedWide.WristMenuColumns, reloadedWide.WristMenuRows, reloadedWide.WristMenuSlots, null, null, null).Slots, 3, 2, [("b.json", "Pattern 2")]);
            Check(reloadedWide.WristMenuSlots!.SequenceEqual(savedWide) && reloadedWideLayout.SpanOfSlot(0) == 2 && reloadedWideLayout.Bounds(0).Width == 460 &&
                reloadedWideLayout.Entries.Count == 4 && reloadedWideLayout.SpanOfSlot(1) == 1,
                "A wide wrist menu button survives a save and reload; slot arrays from before wide buttons load unchanged");
            preferences.Save(changed with { WristMenuColumns = 3, WristMenuRows = 2, WristMenuSlots = savedSlots });
            var reloadedGrid = preferences.Load();
            string gridJson = File.ReadAllText(savedPath + ".settings.json");
            File.WriteAllText(savedPath + ".settings.json", """{"WristMenuOrder":["Custom","pattern:b.json","Sweep"],"WristMenuShownPatterns":["b.json"],"WristMenuHiddenModes":["Fly"]}""");
            var legacyFile = preferences.Load();
            var legacyGrid = WristLayout.Restore(legacyFile.WristMenuColumns, legacyFile.WristMenuRows, legacyFile.WristMenuSlots, legacyFile.WristMenuOrder, legacyFile.WristMenuHiddenModes, legacyFile.WristMenuShownPatterns);
            File.WriteAllText(savedPath + ".settings.json", "{}");
            var emptyFile = preferences.Load();
            var emptyGrid = WristLayout.Restore(emptyFile.WristMenuColumns, emptyFile.WristMenuRows, emptyFile.WristMenuSlots, emptyFile.WristMenuOrder, emptyFile.WristMenuHiddenModes, emptyFile.WristMenuShownPatterns);
            Check(reloadedGrid is { WristMenuColumns: 3, WristMenuRows: 2 } && reloadedGrid.WristMenuSlots!.SequenceEqual(savedSlots) && gridJson.Contains("null") &&
                legacyFile.WristMenuSlots is null && legacyGrid is { Columns: 4, Rows: 2 } &&
                legacyGrid.Slots.SequenceEqual(["pattern:b.json", "Sweep", "SpaceDrag", "ControllerTurn", "Normal", "Circle", null, null]) &&
                emptyGrid is { Columns: 3, Rows: 2 } && emptyGrid.Slots.SequenceEqual(WristLayout.DefaultSlots()) &&
                AppSettings.FreshDefaults is { WristMenuColumns: 3, WristMenuRows: 2 } && AppSettings.FreshDefaults.WristMenuSlots!.SequenceEqual(WristLayout.DefaultSlots()),
                "The wrist menu grid survives a reload with its empty cells; old order, hidden modes and shown patterns become the first cells, and no settings mean the default 3 x 2 menu");

            // The built-in defaults (fresh install, an empty file and Reset settings) are the owner's chosen values.
            string?[] ownerSlots = ["SpaceDrag", "ControllerTurn", "Fly", "Circle", "Sweep", "Normal"];
            File.WriteAllText(savedPath + ".settings.json", "{}");
            var emptyDefaults = preferences.Load();
            var freshDefaults = AppSettings.FreshDefaults;
            var resetDefaults = WristMenuSettings.Reset(customizedWrist);
            var emptyWrist = WristLayout.Restore(emptyDefaults.WristMenuColumns, emptyDefaults.WristMenuRows, emptyDefaults.WristMenuSlots, null, null, null);
            Check(new[] { emptyDefaults, freshDefaults, new AppSettings() }.All(d => d is { FlyTopSpeed: 5m, FlyAcceleration: 0m, FlyRotationSmoothing: 0, FlyBoostSpeed: 5m, FlyPitchOffset: -15, FlyYawOffset: -5,
                    HoverBobbingIntensity: 10, SpaceDragHoverBobbingIntensity: 10, Drag3DHoverBobbingIntensity: 10, FlyDirection: DragPivot.RightController, EditorDrag: false, ResistanceLocked: true,
                    AustralianFlipMs: 500, AustralianInvertLeftRight: true, PlaySpaceCenterColor: 7209215, PlaySpaceCenterTransparency: 60, ScalePlaySpaceCenterWithDistance: true, SaveRotation: false,
                    WristMenuSizePercent: 70, WristMenuTransparency: 50, WristMenuHideAngle: 20, WristMenuColumns: 3, WristMenuRows: 2 }) &&
                freshDefaults is { FlightResistance: 80, FlightGravity: 0, Gravity3D: 0, SpaceDragBrakeStrength: 100, SpaceDrag3DBrakeStrength: 100, FlightDirectionLineCm: 20, SpinResistance: 100 } &&
                freshDefaults.WristMenuSlots!.SequenceEqual(ownerSlots) && emptyWrist.Slots.SequenceEqual(ownerSlots) && resetDefaults.WristMenuSlots!.SequenceEqual(ownerSlots) &&
                resetDefaults.WristMenuSizePercent == 70 && resetDefaults.WristMenuLeftPose is null && resetDefaults.WristMenuRightPose is null &&
                WristMenu.DefaultLeftPose.Length == 12 && WristMenu.DefaultRightPose.Length == 12 &&
                WristMenu.DefaultPose(WristMenuHand.Left).XX == 0.99646646f && WristMenu.DefaultPose(WristMenuHand.Right).TZ == 0.10515612f,
                "Fresh installs, empty settings files and Reset settings all use the owner's default values and wrist menu placement");

            // Debug logging: off by default, saved with the settings, rotates at its size limit and costs nothing while off.
            preferences.Save(changed with { DebugLogging = true });
            Check(preferences.Load().DebugLogging && !AppSettings.FreshDefaults.DebugLogging && !new AppSettings().DebugLogging,
                "Debug logging is off by default and its choice survives a reload");
            string logFolder = Path.ChangeExtension(savedPath, null) + "-logs";
            try
            {
                DebugLog.Configure(logFolder, 2000);
                DebugLog.SetEnabled(false);
                DebugLog.Write("Test", "not written while off");
                Check(!File.Exists(DebugLog.FilePath), "Nothing is logged while debug logging is off");
                DebugLog.SetEnabled(true);
                for (int line = 0; line < 60; line++) DebugLog.Write("Test", $"line {line} " + new string('x', 60));
                long rotatedSize = File.Exists(DebugLog.OldFilePath) ? new FileInfo(DebugLog.OldFilePath).Length : -1;
                long currentSize = new FileInfo(DebugLog.FilePath).Length;
                string currentText = File.ReadAllText(DebugLog.FilePath);
                Check(rotatedSize > 0 && rotatedSize <= 2000 && currentSize > 0 && currentSize <= 2000 && currentText.Contains("line 59") &&
                    System.Text.RegularExpressions.Regex.IsMatch(currentText, @"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{3}[+-]\d\d:\d\d \[Test\] line "),
                    $"The debug log rotates to debug.old.log at its size limit and lines carry an ISO timestamp with milliseconds (old {rotatedSize}, current {currentSize})");

                // Scrubbing: user name and profile path, any case, also as JSON-escaped or forward-slash paths; other users become <other-user>.
                string scrubbed = LogExport.Scrub(@"open C:\Users\zoe3k\Documents\x.log, C:\\Users\\ZOE3K\\y, C:/Users/Zoe3k/z, owner=zOE3k, other C:\Users\Someone\q",
                    "Zoe3k", [@"C:\Users\Zoe3k"]);
                // Further identifiers: 8.3 and moved profiles, URL-encoded names, OneDrive organization, computer and Steam names,
                // Steam IDs, e-mail, MAC and IP addresses. Loopback, versions, times and words that merely contain a name stay.
                string identifiers = LogExport.Scrub(
                    @"a C:\Users\ZOEJOH~1\AppData b D:\Profiles\zoe.johnson.CORP\x c file:///D:/Profiles/zoe.johnson.CORP/y d C:\Users\zoe%20johnson\z e C:\Users\zoe johnson\w " +
                    @"f C:\Users\Public\p g C:\Users\Default\d h D:\Profiles\zoe.johnson.CORP\OneDrive - Contoso Ltd\Desktop i host DESKTOP-AB12CD connected, desktop-ab12cd.lan " +
                    "j steam user zj_gamer persona ZJ Gamer k 76561198012345678 [U:1:52079950] STEAM_0:1:26039975 l zoe@example.com m 00:1A:2B:3C:4D:5E " +
                    "n 192.168.1.20:27036 10.0.0.5 8.8.8.8 127.0.0.1 0.0.0.0 239.255.255.250 o fe80::1c2d:3e4f:5a6b:7c8d 2001:db8::1 ::1 " +
                    "p SteamVR 2.7.3, Windows 10.0.22635.0, 14:05:09.123, maxzoe johnsonville vr::IVRSystem",
                    "zoe johnson", [@"D:\Profiles\zoe.johnson.CORP", @"C:\Users\ZOEJOH~1"], ["DESKTOP-AB12CD"], ["zj_gamer", "ZJ Gamer"]);
                string expectedIdentifiers =
                    @"a <user>\AppData b <user>\x c file:///<user>/y d C:\Users\<user>\z e C:\Users\<user>\w " +
                    @"f C:\Users\Public\p g C:\Users\Default\d h <user>\OneDrive - <organization>\Desktop i host <computer> connected, <computer>.lan " +
                    "j steam user <steam-user> persona <steam-user> k <steamid> [U:1:<steamid>] STEAM_<steamid> l <email> m <mac> " +
                    "n <lan-ip>:27036 <lan-ip> <ip> 127.0.0.1 0.0.0.0 239.255.255.250 o <ip> <ip> ::1 " +
                    "p SteamVR 2.7.3, Windows 10.0.22635.0, 14:05:09.123, maxzoe johnsonville vr::IVRSystem";
                Check(identifiers == expectedIdentifiers, $"Export scrubbing removes profile variants, other names and addresses but keeps versions and times: {identifiers}");
                Check(LogExport.MaskSerial("LHR-1A2B3C4D") == "LHR-" && LogExport.MaskSerial("VRLINKHMD0123") == "VRLINKHMD" && LogExport.MaskSerial("1WMHH815J01234") == "1WMH" &&
                    LogExport.MaskSerial("") == "" && LogExport.MaskSerial("AB") == "AB",
                    "Headset serials keep only the type prefix (LHR-, VRLINKHMD) in the debug log");
                var (realUser, realProfiles) = LogExport.CurrentUser();
                string realScrubbed = LogExport.Scrub($"{Environment.GetEnvironmentVariable("USERPROFILE")} {Environment.UserName} {Environment.GetEnvironmentVariable("USERPROFILE")?.ToUpperInvariant()}", realUser, realProfiles);
                Check(scrubbed == @"open <user>\Documents\x.log, <user>\\y, <user>/z, owner=<user>, other C:\Users\<other-user>\q" &&
                    (realUser.Length < 3 || !realScrubbed.Contains(realUser, StringComparison.OrdinalIgnoreCase)) && realScrubbed.Contains("<user>"),
                    "Export scrubbing replaces the Windows user name and profile path with <user> in any case");

                // The export itself: zip name, files taken, SteamVR logs cut to their last 5 MB, and everything scrubbed.
                string desktop = Path.Combine(logFolder, "desktop"), steam = Path.Combine(logFolder, "steam");
                Directory.CreateDirectory(desktop);
                Directory.CreateDirectory(steam);
                string profileLine = Environment.GetEnvironmentVariable("USERPROFILE") + @"\AppData\steamvr " + Environment.UserName + "\n";
                using (var big = new StreamWriter(Path.Combine(steam, "vrserver.txt")))
                    for (int row = 0; row < 90000; row++) big.Write(profileLine + new string('y', 50) + "\n");
                File.WriteAllText(Path.Combine(steam, "vrmonitor.txt"), profileLine);
                File.WriteAllText(Path.Combine(steam, "readme.txt"), "not a SteamVR log");
                string zipPath = LogExport.Create("system " + profileLine, savedPath + ".settings.json", [], desktop, steam);
                using (var zip = System.IO.Compression.ZipFile.OpenRead(zipPath))
                {
                    var names = zip.Entries.Select(entry => entry.FullName).ToHashSet();
                    string ReadEntry(string name) { using var reader = new StreamReader(zip.GetEntry(name)!.Open()); return reader.ReadToEnd(); }
                    string server = ReadEntry("steamvr/vrserver.txt");
                    Check(System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(zipPath), @"^OVR Space Control logs \d{4}-\d\d-\d\d \d{6}\.zip$") && File.Exists(zipPath) && !File.Exists(zipPath + ".tmp") &&
                        names.IsSupersetOf(["system-info.txt", "debug.log", "debug.old.log", "settings.json", "steamvr/vrserver.txt", "steamvr/vrmonitor.txt"]) && !names.Contains("steamvr/readme.txt") &&
                        server.Length > 3_000_000 && server.Length < 5_300_000 && server.StartsWith("[OVR Space Control: only the last 5 MB") &&
                        !server.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase) && !ReadEntry("system-info.txt").Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase) && server.Contains("<user>"),
                        "The log export zip holds the app logs, settings and SteamVR logs (last 5 MB) with the user name removed");
                }
                File.Delete(zipPath);
            }
            finally
            {
                DebugLog.SetEnabled(false);
                DebugLog.Configure(Path.Combine(AppContext.BaseDirectory, "logs"), DebugLog.DefaultMaxBytes);
                if (Directory.Exists(logFolder)) Directory.Delete(logFolder, true);
            }
        }
        finally
        {
            File.Delete(savedPath);
            File.Delete(savedPath + ".migrated");
            string testFolder = Path.ChangeExtension(savedPath, null);
            if (Directory.Exists(testFolder))
            {
                foreach (string file in Directory.EnumerateFiles(testFolder)) File.Delete(file);
                Directory.Delete(testFolder);
            }
            File.Delete(savedPath + ".settings.json");
        }
    }
}
