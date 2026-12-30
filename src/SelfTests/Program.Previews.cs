// Program: --preview-ui rendering of the dashboard panel states to PNG files.
using System.Numerics;
using System.Runtime.InteropServices;

internal static partial class Program
{
    private static int PreviewUi(string folder)
    {
        ApplicationConfiguration.Initialize();
        Directory.CreateDirectory(folder);
        using var window = new MainWindow(connectOnShow: false);
        window.SelectMode(TeleportMode.Circle);
        window.Show();
        Application.DoEvents();
        using var desktop = new Bitmap(window.Width, window.Height);
        window.DrawToBitmap(desktop, new Rectangle(Point.Empty, desktop.Size));
        desktop.Save(Path.Combine(folder, "desktop.png"));
        window.SavePanelPreview(Path.Combine(folder, "dashboard.png"));
        window.SelectMode(TeleportMode.Sweep);
        window.SavePanelPreview(Path.Combine(folder, "sweep.png"));
        window.SelectMode(TeleportMode.SpaceDrag);
        window.SavePanelPreview(Path.Combine(folder, "space-drag.png"));
        window.SelectMode(TeleportMode.SpaceDrag3D);
        window.SavePanelPreview(Path.Combine(folder, "space-drag-3d.png"));
        window.SelectMode(TeleportMode.Flight);
        window.SavePanelPreview(Path.Combine(folder, "flight.png"));
        window.SelectMode(TeleportMode.Teleport);
        window.SavePanelPreview(Path.Combine(folder, "normal.png"));
        window.SelectMode(TeleportMode.Custom);
        window.SavePanelPreview(Path.Combine(folder, "custom.png"));
        using var settingsPreview = new DashboardPanel();
        settingsPreview.Render(new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", false, SettingsOpen: true));
        settingsPreview.SavePreview(Path.Combine(folder, "settings.png"));
        PreviewTeleportPages(settingsPreview, folder);
        PreviewPatternAnimation(folder);
        PreviewPressBob(folder);
        PreviewWristGlide(folder);
        // The Gimmicks tab (Australian Mode): off and on, then Invert left/right with no stick axes found and with four.
        var gimmicksPage = new PanelState(true, TeleportMode.SpaceDrag, CircleControls.Default, "Australian mode on. You are standing on the ceiling.", true, GimmicksOpen: true);
        settingsPreview.Render(gimmicksPage);
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks.png"));
        settingsPreview.Render(gimmicksPage with { AustralianMode = true, AustralianCeilingCm = 275 });
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-australian.png"));
        settingsPreview.Render(gimmicksPage with { AustralianInvertLeftRight = true, StickAxes = 4 });
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-invert-axes.png"));
        settingsPreview.Render(gimmicksPage with { AustralianInvertLeftRight = true });
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-invert-none.png"));
        // Spiderman Mode (the second gimmick): no walls yet, walls being placed with an instant flip, and four walls with it on.
        var spidermanPage = gimmicksPage with { Gimmick = 1, Status = "Spiderman mode on. Place walls, then walk to one or press Next wall." };
        settingsPreview.Render(spidermanPage);
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-spiderman.png"));
        settingsPreview.Render(spidermanPage with { PlacingSpidermanWalls = true, SpidermanWallCount = 2, SpidermanFlipMs = 0, Status = "Wall 2 of 4 placed." });
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-spiderman-placing.png"));
        settingsPreview.Render(spidermanPage with { SpidermanMode = true, SpidermanWallCount = 4, SpidermanFlipMs = 1250, SpidermanGravityDelayMs = 2500, SpidermanWallWalk = true, SpidermanWalkSpeed = 3.5f, SpidermanLockSticks = false, Status = "Spiderman mode on. Walk to a wall or press Next wall." });
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-spiderman-on.png"));
        // Direct Walk (the fourth gimmick): off, and on with other values.
        var directWalkPage = gimmicksPage with { Gimmick = Gimmicks.DirectWalkPage, Status = "Direct Walk off." };
        settingsPreview.Render(directWalkPage);
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-direct-walk.png"));
        settingsPreview.Render(directWalkPage with { DirectWalkMode = true, DirectWalkSpeed = 7.5f, DirectWalkTurnMultiplier = 2.25m, DirectWalkLockSticks = false, Status = "Direct Walk on. Left stick walks, right stick turns." });
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-direct-walk-on.png"));
        // Rubber Band (the third gimmick): the defaults, then other values (3D mode on, the floor off, the biggest multiplier).
        var rubberBandPage = gimmicksPage with { Gimmick = Gimmicks.RubberBandPage, Status = "Rubber Band off." };
        settingsPreview.Render(rubberBandPage);
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-rubber-band.png"));
        settingsPreview.Render(rubberBandPage with { RubberBandSpringiness = 100, RubberBandStrength = 100, RubberBandResistance = 99, RubberBandTurnResistance = 100, RubberBandGravity = 100, RubberBandFloor = false, RubberBandDragSteps = 400, RubberBandAcceleration = 12.75m, RubberBand3D = true, RubberBandReturnRotation = false, Status = "Rubber Band on. You are anchored here." });
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-rubber-band-custom.png"));
        // Freeze and Swing (the fifth and sixth gimmick): their pages with the defaults.
        settingsPreview.Render(gimmicksPage with { Gimmick = Gimmicks.FreezePage, Status = "Freeze off." });
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-freeze.png"));
        settingsPreview.Render(gimmicksPage with { Gimmick = Gimmicks.SwingPage, Status = "Swing off." });
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-swing.png"));
        settingsPreview.Render(gimmicksPage with { Gimmick = Gimmicks.SwingPage, SwingFromCenter = true, Status = "Swing off." });
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-swing-center.png"));
        // Snap Roll (the last Gimmicks page, not a gimmick): the defaults, a tracker as the rotation point (named), and Instant rotation (Roll time dimmed).
        var snapRollPage = gimmicksPage with { Gimmick = Gimmicks.SnapRollPage, Status = "Ready." };
        settingsPreview.Render(snapRollPage);
        settingsPreview.SavePreview(Path.Combine(folder, "snap-roll-page.png"));
        settingsPreview.Render(snapRollPage with { SnapRollDirection = SnapRollDirection.Sideways });
        settingsPreview.SavePreview(Path.Combine(folder, "snap-roll-direction-sideways.png"));
        settingsPreview.Render(snapRollPage with { SnapRollDirection = SnapRollDirection.Turn });
        settingsPreview.SavePreview(Path.Combine(folder, "snap-roll-direction-turn.png"));
        settingsPreview.Render(snapRollPage with { SnapRollPivot = DragPivot.FirstTracker + 1, TrackerNames = ["Vive Tracker 3.0 (LHR-0A1B2C3D)", "Tundra Tracker (LHR-9F8E7D6C)"], SnapRollMs = 1250 });
        settingsPreview.SavePreview(Path.Combine(folder, "snap-roll-tracker.png"));
        settingsPreview.Render(snapRollPage with { SnapRollPivot = DragPivot.LeftController, SnapRollInstant = true });
        settingsPreview.SavePreview(Path.Combine(folder, "snap-roll-instant.png"));
        settingsPreview.Render(snapRollPage with { SnapRollMs = 120000, SnapRollDelayMs = 250 });
        settingsPreview.SavePreview(Path.Combine(folder, "snap-roll-delay.png"));
        settingsPreview.Render(snapRollPage with { SnapRollAbsolute = true, SnapRollPivot = DragPivot.FirstTracker + 1 });
        settingsPreview.SavePreview(Path.Combine(folder, "snap-roll-absolute.png"));
        settingsPreview.Render(snapRollPage with { SnapRollAbsolute = true, SnapRollInstant = true, SnapRollDelayMs = 1500, SnapRollDirection = SnapRollDirection.Sideways });
        settingsPreview.SavePreview(Path.Combine(folder, "snap-roll-absolute-instant-delay.png"));
        settingsPreview.Render(snapRollPage with { SnapRollAbsolute = true, SnapRollOffsetCm = 80 });
        settingsPreview.SavePreview(Path.Combine(folder, "snap-roll-absolute-offset-80.png"));
        settingsPreview.Render(snapRollPage with { SnapRollOffsetCm = AppSettings.SnapRollOffsetFloor });
        settingsPreview.SavePreview(Path.Combine(folder, "snap-roll-offset-floor.png"));
        settingsPreview.Render(snapRollPage with { SnapRollPivot = DragPivot.RightController, SnapRollOffsetCm = 120 });
        settingsPreview.SavePreview(Path.Combine(folder, "snap-roll-controller-offset-dimmed.png"));
        // Snap Roll on the wrist: the Roll buttons are usable in every mode and never lit; with a gimmick on they are greyed.
        var snapRollWrist = WristLayout.Create(["SpaceDrag", "Flight", "toggle:Australian", "toggle:Walls", "toggle:RollForward45", "toggle:RollBack45", "toggle:RollForward90", "toggle:RollBack90"], 4, 2, null);
        SaveWrist(WristMenu.Render(TeleportMode.Flight, snapRollWrist, null, true, new WristToggleState(0, "Place walls")), snapRollWrist, "snap-roll-wrist-usable.png");
        SaveWrist(WristMenu.Render(null, snapRollWrist, null, true, new WristToggleState(WristToggleState.Bit(WristToggle.Australian), "Place walls", WristToggleState.Bit(WristToggle.Walls) | WristToggleState.Bit(WristToggle.RollForward45) | WristToggleState.Bit(WristToggle.RollBack45) | WristToggleState.Bit(WristToggle.RollForward90) | WristToggleState.Bit(WristToggle.RollBack90))), snapRollWrist, "snap-roll-wrist-greyed.png");
        // Idle Bobbing (the fifth entry, not a gimmick): off (steppers enabled), then on with other values, and with Australian mode on.
        var bobbingPage = gimmicksPage with { Gimmick = Gimmicks.BobbingPage, Status = "Idle bobbing off." };
        settingsPreview.Render(bobbingPage);
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-bobbing-off.png"));
        settingsPreview.Render(bobbingPage with { IdleHoverBobbing = true, HoverBobbingIntensity = 1000, BobbingTimeTenths = 1000, Status = "Idle bobbing on." });
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-bobbing-on.png"));
        // Smooth Reset (the sixth entry, not a gimmick): the defaults, then the override on with the biggest values and no time limit.
        var smoothResetPage = gimmicksPage with { Gimmick = Gimmicks.SmoothResetPage, Status = "Ready." };
        settingsPreview.Render(smoothResetPage);
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-smooth-reset.png"));
        settingsPreview.Render(smoothResetPage with { SmoothResetOnController = true, SmoothResetSpeed = 1000, SmoothResetAcceleration = 50, SmoothResetSmoothness = 100, SmoothResetMaxSeconds = 0 });
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-smooth-reset-custom.png"));
        // Reset Offset (between Smooth Reset and Snap Roll): all Off, then four heights with the second one picked and the biggest value.
        var resetOffsetPage = gimmicksPage with { Gimmick = Gimmicks.ResetOffsetPage, Status = "Ready." };
        settingsPreview.Render(resetOffsetPage);
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-reset-offset.png"));
        settingsPreview.Render(resetOffsetPage with { ResetOffset1Cm = 150, ResetOffset2Cm = 35, ResetOffset3Cm = 0, ResetOffset4Cm = 1000, ResetOffsetSlot = 2 });
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-reset-offset-set.png"));
        settingsPreview.Render(resetOffsetPage with { ResetOffset1Cm = -35, ResetOffset2Cm = 150, ResetOffset3Cm = 0, ResetOffset4Cm = -1000, ResetOffsetSlot = 1 });
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-reset-offset-negative.png"));
        // Advanced: the button lit, the Edit offset chips (slot 2) and the six rows; then the widest values (-1000 cm, -180 degrees); the button also shows on the simple page above.
        var advancedPage = resetOffsetPage with { ResetOffsetAdvanced = true, ResetOffsetEdit = 2, ResetOffsetSlot = 2, ResetOffset2Cm = 50, ResetOffsetEditValues = new ResetOffsetValues(30, 50, -40, -70, 25, 15) };
        settingsPreview.Render(advancedPage);
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-reset-offset-advanced.png"));
        settingsPreview.Render(advancedPage with { ResetOffsetFromHeadset = true });
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-reset-offset-advanced-headset.png"));
        settingsPreview.Render(advancedPage with { ResetOffsetEdit = 4, ResetOffsetEditValues = new ResetOffsetValues(-1000, -1000, -1000, -180, -180, -180) });
        settingsPreview.SavePreview(Path.Combine(folder, "gimmicks-reset-offset-advanced-widest.png"));
        // Huge flight speeds still fit their value boxes.
        settingsPreview.Render(new PanelState(true, TeleportMode.Flight, CircleControls.Default, "", true, FlySpeed: 99999.75m, FlyTopSpeed: 1234567m, BoostSpeed: 2500000000m));
        settingsPreview.SavePreview(Path.Combine(folder, "flight-huge-speeds.png"));
        // 3D Space Drag with the resistance lock on (the main switch off) and off, walls placed; Flight with the headset steering (offsets unavailable) and with Direct flight and 3D Flight on.
        var drag3D = new PanelState(true, TeleportMode.SpaceDrag3D, CircleControls.Default, "", true);
        settingsPreview.Render(drag3D with { Enabled = false, ResistanceLocked = true });
        settingsPreview.SavePreview(Path.Combine(folder, "space-drag-3d-lock-on.png"));
        settingsPreview.Render(drag3D with { ResistanceLocked = false, WallCount = 4, Bounce = true });
        settingsPreview.SavePreview(Path.Combine(folder, "space-drag-3d-lock-off.png"));
        var flightPage = new PanelState(true, TeleportMode.Flight, CircleControls.Default, "", true);
        settingsPreview.Render(flightPage with { FlyDirection = DragPivot.Headset });
        settingsPreview.SavePreview(Path.Combine(folder, "flight-headset.png"));
        settingsPreview.Render(flightPage with { DirectFlight = true, Flight3D = true, FlyDirection = DragPivot.LeftController });
        settingsPreview.SavePreview(Path.Combine(folder, "flight-direct-3d.png"));
        // Australian mode on and the panel at rest: Space Drag's settings do not apply, so the Gimmicks page shows (tab lit, Australian Mode picked, header says so).
        settingsPreview.Render(new PanelState(true, TeleportMode.SpaceDrag, CircleControls.Default, "Aim the laser at the floor and press Action to place a wall.", true, PlacingWalls: true));
        settingsPreview.SavePreview(Path.Combine(folder, "space-drag-placing-walls.png"));
        settingsPreview.Render(new PanelState(true, TeleportMode.SpaceDrag, CircleControls.Default, "Australian mode on. You are standing on the ceiling.", true, GimmicksOpen: true, AustralianMode: true));
        settingsPreview.SavePreview(Path.Combine(folder, "space-drag-australian.png"));
        settingsPreview.Render(new PanelState(true, TeleportMode.SpaceDrag, CircleControls.Default, "Spiderman mode on. You are standing on the wall.", true, GimmicksOpen: true, Gimmick: 1, SpidermanMode: true, SpidermanWallCount: 4));
        settingsPreview.SavePreview(Path.Combine(folder, "space-drag-spiderman.png"));
        var pickerBase = new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true, SettingsOpen: true, PlaySpaceCenterColor: 0x00C0A0);
        settingsPreview.Render(pickerBase with { RotationPivot = DragPivot.FirstTracker + 1, TrackerNames = ["Vive Tracker 3.0 (LHR-ABCDEF12)", "Vive Tracker Pro MV (LHR-12345678)"] });
        settingsPreview.SavePreview(Path.Combine(folder, "settings-accent.png"));
        settingsPreview.Render(pickerBase with { CenterColorPickerOpen = true });
        settingsPreview.SavePreview(Path.Combine(folder, "color-picker.png"));
        settingsPreview.Render(pickerBase with { CenterColorPickerOpen = true, DiscardPrompt = true });
        settingsPreview.SavePreview(Path.Combine(folder, "color-picker-discard.png"));
        // Animation off: the Speed tile is greyed.
        settingsPreview.Render(pickerBase with { CenterColorPickerOpen = true, AnimatePatterns = false, PatternSpeedPercent = 150 });
        settingsPreview.SavePreview(Path.Combine(folder, "color-picker-animation-off.png"));
        // An explicit Color 2: the picker with Color 2 picked, and a normal page whose lit parts (active tab, a switch) fade from Color 1 to Color 2.
        var color2Base = pickerBase with { AccentColor2 = 0xFF4080 };
        settingsPreview.Render(color2Base with { CenterColorPickerOpen = true, AccentColorPick2 = true });
        settingsPreview.SavePreview(Path.Combine(folder, "color-picker-color2.png"));
        // Typing a hex code: the empty chip shows the current code (placeholder), then typed digits; both with the accent ring.
        settingsPreview.Render(pickerBase with { CenterColorPickerOpen = true, HexInput = "" });
        settingsPreview.SavePreview(Path.Combine(folder, "color-picker-hex-empty.png"));
        settingsPreview.Render(color2Base with { CenterColorPickerOpen = true, AccentColorPick2 = true, HexInput = "FF40" });
        settingsPreview.SavePreview(Path.Combine(folder, "color-picker-hex-typing.png"));
        settingsPreview.Render(pickerBase with { PlaySpaceCenterColor = 0xDDDDDD, AccentColor2 = 0x888888, CenterColorPickerOpen = true });
        settingsPreview.SavePreview(Path.Combine(folder, "color-picker-hex-wide.png"));
        settingsPreview.Render(color2Base with { SettingsOpen = false, ShowPlaySpaceCenter = true });
        settingsPreview.SavePreview(Path.Combine(folder, "normal-color2.png"));
        settingsPreview.Render(color2Base with { AutoLaunch = true, CloseToTray = true });
        settingsPreview.SavePreview(Path.Combine(folder, "settings-color2.png"));
        settingsPreview.Render(pickerBase with { WristSettingsOpen = true, WristResetConfirm = true, WristMenu = WristMenuHand.Right });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-reset-confirm.png"));
        settingsPreview.Render(pickerBase with { DebugPageOpen = true, DebugLogging = true, DebugStatus = "Logs saved to Desktop: " + LogExport.DestinationFileName(new DateTime(2026, 11, 28, 14, 5, 9)) });
        settingsPreview.SavePreview(Path.Combine(folder, "settings-debug.png"));
        // Not connected (Start with SteamVR says Offline), a registered driver and a long driver message (two lines); the Debug page while exporting.
        settingsPreview.Render(pickerBase with { Connected = false, DriverRegistered = true, AutoLaunch = true, DriverMessage = "Could not read SteamVR driver registrations. The SteamVR configuration file is missing or locked by another program. Close SteamVR, wait a few seconds and try Repair driver again." });
        settingsPreview.SavePreview(Path.Combine(folder, "settings-offline.png"));
        settingsPreview.Render(pickerBase with { DebugPageOpen = true, DebugLogging = true, DebugExporting = true, DebugStatus = "Exporting logs to your Desktop..." });
        settingsPreview.SavePreview(Path.Combine(folder, "settings-debug-exporting.png"));
        settingsPreview.Render(pickerBase with { WristSettingsOpen = true, WristMenu = WristMenuHand.Right });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-settings.png"));
        // Right controller on the Flight page (Fly direction) and the Settings page (rotation pivot): one line.
        settingsPreview.Render(pickerBase with { SettingsOpen = false, Mode = TeleportMode.Flight, FlyDirection = DragPivot.RightController });
        settingsPreview.SavePreview(Path.Combine(folder, "flight-right-controller.png"));
        settingsPreview.Render(pickerBase with { RotationPivot = DragPivot.RightController });
        settingsPreview.SavePreview(Path.Combine(folder, "settings-right-controller.png"));
        PreviewWristInfoBar(settingsPreview, pickerBase, folder);
        // Wrist menu editor: the default grid, a 5 x 3 grid with empty cells and toggles, and items in the middle of a drag.
        var editorPatterns = new[] { ("Pattern 1.json", "Pattern 1"), ("Pattern 2.json", "Corkscrew dive") };
        var editorBase = pickerBase with { WristSettingsOpen = true, WristLayoutOpen = true, WristPatterns = editorPatterns };
        settingsPreview.Render(editorBase);
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout.png"));
        // The Australian item is always in the list; placed, it sits on the grid and on the wrist (outlined while on).
        var australianSlots = WristLayout.DefaultSlots();
        australianSlots[^1] = "toggle:Australian";
        settingsPreview.Render(editorBase with { AustralianMode = true, WristSlots = australianSlots });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-australian-placed.png"));
        var australianWrist = WristLayout.Create(australianSlots, WristLayout.DefaultColumns, WristLayout.DefaultRows, null);
        SaveWrist(WristMenu.Render(null, australianWrist, null, true, new WristToggleState(WristToggleState.Bit(WristToggle.Australian), null)), australianWrist, "wrist-menu-australian-on.png");
        // Australian on with the feature toggles placed too: they are greyed (unavailable); the Australian button and Idle bobbing (global) stay usable and lit.
        var greyed = WristLayout.Create(["SpaceDrag", "Flight", "Teleport", "toggle:IdleBobbing", "toggle:FloorBounce", "toggle:Walls", "toggle:Boundaries", "toggle:Australian"], 4, 2, null);
        int featureBits = WristToggleState.Bit(WristToggle.FloorBounce) | WristToggleState.Bit(WristToggle.Walls) | WristToggleState.Bit(WristToggle.Boundaries);
        SaveWrist(WristMenu.Render(null, greyed, null, true, new WristToggleState(WristToggleState.Bit(WristToggle.Australian) | WristToggleState.Bit(WristToggle.IdleBobbing), "Place walls", featureBits)), greyed, "wrist-menu-australian-toggles-greyed.png");
        // Lit pattern: a wrist menu with several lit buttons (each its own pattern) next to idle ones.
        var litWrist = WristLayout.Create(["SpaceDrag", "Flight", "Teleport", "Circle", "toggle:IdleBobbing", "toggle:Walls", "toggle:Boundaries", "toggle:Australian"], 4, 2, null);
        int litBits = WristToggleState.Bit(WristToggle.IdleBobbing) | WristToggleState.Bit(WristToggle.Walls) | WristToggleState.Bit(WristToggle.Boundaries);
        SaveWrist(WristMenu.Render(TeleportMode.Flight, litWrist, null, true, new WristToggleState(litBits, null)), litWrist, "wrist-menu-lit-pattern.png");
        // Spiderman mode on the wrist: its button is lit, Next wall is usable, the other toggles are greyed; off, Next wall is greyed.
        var spidermanWrist = WristLayout.Create(["SpaceDrag", "Flight", "Teleport", "toggle:Boundaries", "toggle:Australian", "toggle:Spiderman", "toggle:NextWall", null], 4, 2, null);
        SaveWrist(WristMenu.Render(null, spidermanWrist, null, true, new WristToggleState(WristToggleState.Bit(WristToggle.Spiderman), "Place walls", WristToggleState.Bit(WristToggle.Boundaries))), spidermanWrist, "wrist-menu-spiderman-on.png");
        SaveWrist(WristMenu.Render(TeleportMode.Flight, spidermanWrist, null, true, new WristToggleState(0, "Place walls", WristToggleState.Bit(WristToggle.NextWall))), spidermanWrist, "wrist-menu-spiderman-off.png");
        // Freeze on: the modes and the other gimmicks are greyed; Freeze is lit, Idle bobbing, Show boundaries and Offset work as usual.
        var frozenWrist = WristLayout.Create(["SpaceDrag", "Flight", "Teleport", "toggle:Australian", "toggle:DirectWalk", "toggle:Swing", "toggle:Freeze", "toggle:IdleBobbing", "toggle:Boundaries", "toggle:ResetOffset"], 4, 3, null);
        int frozenBits = WristToggleState.Bit(WristToggle.Australian) | WristToggleState.Bit(WristToggle.DirectWalk) | WristToggleState.Bit(WristToggle.Swing);
        SaveWrist(WristMenu.Render(null, frozenWrist, null, true, new WristToggleState(WristToggleState.Bit(WristToggle.Freeze) | WristToggleState.Bit(WristToggle.Boundaries), "Place walls", frozenBits, "Offset", ModesUnavailable: true)), frozenWrist, "wrist-menu-freeze-on.png");
        var editorWide = editorBase with { WristColumns = 5, WristRows = 3, WristSlots =
            ["Flight", "toggle:IdleBobbing", null, "pattern:Pattern 2.json", "toggle:Walls",
             null, "SpaceDrag", "toggle:Boundaries", null, null,
             "SpaceDrag3D", null, "toggle:CeilingBounce", null, "Teleport"] };
        settingsPreview.Render(editorWide);
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-5x3.png"));
        static Point CellCenter(int cell, int columns, int rows) { var b = DashboardPanel.WristPictureCell(cell, columns, rows); return new Point(b.X + b.Width / 2, b.Y + b.Height / 2); }
        // The line between a cell and the one to its right.
        static Point EdgePoint(int cell, int columns, int rows) { var a = DashboardPanel.WristPictureCell(cell, columns, rows); var b = DashboardPanel.WristPictureCell(cell + 1, columns, rows); return new Point((a.Right + b.Left) / 2, a.Y + a.Height / 2); }
        settingsPreview.Render(editorWide with { WristDrag = new WristDragState("toggle:FloorBounce", -1, CellCenter(2, 5, 3) + new Size(14, 8), true) });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-drag-new.png"));
        settingsPreview.Render(editorWide with { WristDrag = new WristDragState("Flight", 0, CellCenter(8, 5, 3) + new Size(-10, 6), true) });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-drag-move.png"));
        string?[] slots6x4 =
            ["Flight", "toggle:IdleBobbing", null, "pattern:Pattern 2.json", "toggle:Walls", null,
             null, "SpaceDrag", "toggle:Boundaries", null, null, null,
             "SpaceDrag3D", null, "toggle:CeilingBounce", null, "Teleport", "Circle",
             null, null, null, "Sweep", null, "pattern:Pattern 1.json"];
        settingsPreview.Render(editorWide with { WristColumns = 6, WristRows = 4, WristSlots = slots6x4,
            WristDrag = new WristDragState("pattern:Pattern 2.json", 3, new Point(820, 420), true) });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-6x4-drag-off.png"));
        settingsPreview.Render(editorBase with { WristColumns = 1, WristRows = 1, WristSlots = [null] });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-1x1-empty.png"));
        settingsPreview.Render(editorBase with { WristColumns = 2, WristRows = 1, WristSlots = ["SpaceDrag", "Flight"] });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-2x1.png"));
        // How the picture and the list share the width: a tall grid, the two extreme shapes, a square one and an empty menu.
        string?[] slots4x6 = [.. WristLayout.Catalog(editorPatterns).Take(20).Select(entry => entry.Key), .. new string?[4]];
        foreach (var (name, columns, rows, slots) in new (string, int, int, string?[])[]
        {
            ("4x6", 4, 6, slots4x6), ("4x6-empty", 4, 6, new string?[24]),
            ("1x10", 1, 10, ["SpaceDrag", null, "Flight", "toggle:Walls", null, "Teleport", null, null, "Circle", null]),
            ("10x1", 10, 1, ["SpaceDrag", null, "Flight", "toggle:Walls", null, "Teleport", null, null, "Circle", null]),
            ("3x3", 3, 3, WristLayout.DefaultSlots())
        })
        {
            settingsPreview.Render(editorBase with { WristColumns = columns, WristRows = rows, WristSlots = slots });
            settingsPreview.SavePreview(Path.Combine(folder, $"wrist-layout-{name}.png"));
        }
        // Wide buttons: a full 6 x 4 grid with two of them, and a drag held over the line between two cells (both cells light up).
        string? span = WristLayout.SpanMarker;
        string?[] wideSlots6x4 =
            ["Flight", span, "toggle:IdleBobbing", null, "pattern:Pattern 2.json", "toggle:Walls",
             null, "SpaceDrag", "toggle:Boundaries", null, null, span,
             "SpaceDrag3D", null, "toggle:CeilingBounce", null, "Teleport", "Circle",
             null, null, null, "Sweep", null, "pattern:Pattern 1.json"];
        settingsPreview.Render(editorBase with { WristColumns = 6, WristRows = 4, WristSlots = wideSlots6x4 });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-6x4-wide.png"));
        settingsPreview.Render(editorBase with { WristColumns = 6, WristRows = 4, WristSlots = wideSlots6x4,
            WristDrag = new WristDragState("toggle:FloorBounce", -1, EdgePoint(12, 6, 4) + new Size(6, 4), true) });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-6x4-drag-wide.png"));
        // The biggest grid (10 x 10): a mix of filled cells, one wide button, the rest empty.
        var slots10x10 = new string?[WristLayout.MaxItems];
        slots10x10[0] = "SpaceDrag"; slots10x10[1] = "SpaceDrag3D"; slots10x10[2] = "Flight";
        slots10x10[3] = "toggle:IdleBobbing"; slots10x10[4] = span;
        slots10x10[10] = "Teleport"; slots10x10[11] = "Circle"; slots10x10[12] = "Sweep";
        slots10x10[25] = "toggle:Walls"; slots10x10[37] = "pattern:Pattern 1.json"; slots10x10[55] = "toggle:Boundaries";
        slots10x10[99] = "pattern:Pattern 2.json";
        settingsPreview.Render(editorBase with { WristColumns = 10, WristRows = 10, WristSlots = slots10x10 });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-10x10.png"));
        settingsPreview.Render(editorBase with { WristColumns = 4, WristRows = 2, WristDrag = new WristDragState("toggle:FloorBounce", -1, EdgePoint(6, 4, 2) - new Size(8, 0), true) });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-drag-wide.png"));
        settingsPreview.Render(editorBase with { WristColumns = 4, WristRows = 2, WristSlots = ["SpaceDrag", span, "Flight", "Teleport", "Circle", "Sweep", null, null],
            WristDrag = new WristDragState("SpaceDrag", 0, CellCenter(7, 4, 2), true) });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-drag-wide-single.png"));
        settingsPreview.Render(pickerBase with { Mode = TeleportMode.Custom, SettingsOpen = false, Custom = new CustomEditorState(true, true, false, 3, 1000, Selected: -1) });
        settingsPreview.SavePreview(Path.Combine(folder, "custom-editor-purple.png"));
        // The Custom Patterns pages: recording with a typed name, a saved pattern, rename and the delete question.
        var smoothPattern = new SavedPattern(Enumerable.Range(0, 6).Select(i => new Vector3(i * .5f, 1.2f, 2f)).ToArray(), 500, "Preview pattern") { SmoothTransition = true };
        var savedPage = new CustomEditorState(false, true, false, 6, 500, Name: "Preview pattern", Names: ["Preview pattern"], Selected: 0, Repeat: true, RandomOrder: true, Pattern: smoothPattern);
        foreach (var (customPage, customFile) in new[]
        {
            (new CustomEditorState(true, true, false, 3, 1000, Name: "Corkscrew dive", Naming: true, Selected: -1), "custom-record-typing.png"),
            (new CustomEditorState(true, true, false, 3, 1000, HeadsetPose: DashboardPanel.HeadsetPoseLine(new Vector3(-99.999f), new Vector3(-89.999f, -179.999f, -179.999f)), Selected: -1), "custom-record-headset.png"),
            (savedPage, "custom-saved-pattern.png"),
            (savedPage with { Naming = true }, "custom-rename.png"),
            (savedPage with { ConfirmDelete = true }, "custom-delete-question.png")
        })
        {
            settingsPreview.Render(pickerBase with { Mode = TeleportMode.Custom, SettingsOpen = false, Custom = customPage });
            settingsPreview.SavePreview(Path.Combine(folder, customFile));
        }
        var tablePattern = new SavedPattern(Enumerable.Range(0, 24).Select(i => new Vector3(-1.5f + i * .25f, 1.2f, 2f - i * .1f)).ToArray(), 500, "Preview pattern", Enumerable.Range(0, 24).Select(i => i * .1f).ToArray());
        foreach (var (tableScroll, tableFile) in new[] { (0, "point-table-top.png"), (260, "point-table-scrolled.png") })
        {
            settingsPreview.Render(pickerBase with { Mode = TeleportMode.Custom, SettingsOpen = false,
                Custom = new CustomEditorState(false, true, false, 24, 500, Names: ["Preview pattern"], Selected: 0, Pattern: tablePattern, EditScroll: tableScroll) });
            settingsPreview.SavePreview(Path.Combine(folder, tableFile));
        }
        settingsPreview.Render(pickerBase with { Mode = TeleportMode.Custom, SettingsOpen = false, DiscardPrompt = true,
            Custom = new CustomEditorState(false, true, false, 24, 500, Names: ["Preview pattern"], Selected: 0, Pattern: tablePattern, EditScroll: 0) });
        settingsPreview.SavePreview(Path.Combine(folder, "point-table-discard.png"));
        // Hover on Reset settings (red) and on its Confirm reset button.
        var resetState = pickerBase with { WristSettingsOpen = true, WristMenu = WristMenuHand.Right };
        foreach (var (resetPage, resetFile) in new[] { (resetState, "wrist-reset-hover.png"), (resetState with { WristResetConfirm = true }, "wrist-reset-confirm-hover.png") })
        {
            settingsPreview.Render(resetPage);
            var resetBounds = DashboardPanel.WristSettingsRows(resetPage)[0].Tile; // Reset settings, or Confirm reset in its place
            byte[] resetPixels = settingsPreview.CopyBgra(new DashboardPointerFrame(Centre(resetBounds), resetBounds, 220));
            using var resetImage = new Bitmap(DashboardPanel.Width, DashboardPanel.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var resetData = resetImage.LockBits(new Rectangle(Point.Empty, resetImage.Size), System.Drawing.Imaging.ImageLockMode.WriteOnly, resetImage.PixelFormat);
            try { Marshal.Copy(resetPixels, 0, resetData.Scan0, resetPixels.Length); }
            finally { resetImage.UnlockBits(resetData); }
            resetImage.Save(Path.Combine(folder, resetFile));
        }
        // Header worst case: long live coordinates and binding names.
        var longLabels = new ControllerBindingLabels("Right Trigger / Left Trigger", "Right B Button / Left B Button");
        var headerState = new PanelState(true, TeleportMode.Circle, CircleControls.Default, "", true,
            Offset: new Vector3(-12.34f, -1.23f, -12.34f), HeadRotation: new Vector3(-89.9f, -179.9f, -179.9f), BindingLabels: longLabels);
        settingsPreview.Render(headerState);
        settingsPreview.SavePreview(Path.Combine(folder, "header-live.png"));
        settingsPreview.Render(headerState with { Mode = TeleportMode.Teleport, Turn = new TurnControls(true, 1m) });
        settingsPreview.SavePreview(Path.Combine(folder, "header-turn.png"));
        // Header with typical one-hand binding names: two lines, and three in Flight Mode.
        var handLabels = new ControllerBindingLabels("Right Hand Joystick", "Left Hand Joystick", "Right Hand Trigger");
        settingsPreview.Render(headerState with { BindingLabels = handLabels });
        settingsPreview.SavePreview(Path.Combine(folder, "header-bindings.png"));
        settingsPreview.Render(headerState with { Mode = TeleportMode.Flight, BindingLabels = handLabels });
        settingsPreview.SavePreview(Path.Combine(folder, "header-bindings-flight.png"));
        using var guide = new Bitmap(CircleGuide.Size, CircleGuide.Size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        byte[] pixels = CircleGuide.MakeTexture(CircleControls.Default.Points);
        for (int i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
        var bounds = new Rectangle(Point.Empty, guide.Size);
        var data = guide.LockBits(bounds, System.Drawing.Imaging.ImageLockMode.WriteOnly, guide.PixelFormat);
        try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
        finally { guide.UnlockBits(data); }
        guide.Save(Path.Combine(folder, "circle-guide.png"));
        // Wrist menus: Space Drag active in the default grid, a few modes only, saved patterns among the modes, and a wide grid with toggles.
        void SaveWrist(byte[] wristPixels, WristLayout wristGrid, string file)
        {
            using var wrist = new Bitmap(wristGrid.UploadSize.Width, wristGrid.UploadSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            for (int i = 0; i < wristPixels.Length; i += 4) (wristPixels[i], wristPixels[i + 2]) = (wristPixels[i + 2], wristPixels[i]);
            var wristData = wrist.LockBits(new Rectangle(Point.Empty, wrist.Size), System.Drawing.Imaging.ImageLockMode.WriteOnly, wrist.PixelFormat);
            try { Marshal.Copy(wristPixels, 0, wristData.Scan0, wristPixels.Length); }
            finally { wrist.UnlockBits(wristData); }
            wrist.Save(Path.Combine(folder, file));
        }
        SaveWrist(WristMenu.Render(TeleportMode.SpaceDrag, WristLayout.All), WristLayout.All, "wrist-menu.png");
        var subsetGrid = WristLayout.Create(["SpaceDrag", "Flight", "Teleport", "Circle"], 2, 2);
        SaveWrist(WristMenu.Render(TeleportMode.Flight, subsetGrid), subsetGrid, "wrist-menu-subset.png");
        var previewPatterns = new[] { ("Pattern 1.json", "Pattern 1"), ("Corkscrew dive.json", "Corkscrew dive"), ("Very long recorded pattern name.json", "Very long recorded pattern name") };
        var patternGrid = WristLayout.Create(["pattern:Pattern 1.json", null, "pattern:Corkscrew dive.json", "pattern:Very long recorded pattern name.json"], 2, 2, previewPatterns);
        SaveWrist(WristMenu.Render(TeleportMode.Custom, patternGrid, "Corkscrew dive.json"), patternGrid, "wrist-menu-patterns.png");
        string?[] wideSlots = ["SpaceDrag", "SpaceDrag3D", "Flight", "toggle:IdleBobbing", "toggle:FloorBounce", "toggle:CeilingBounce",
            "Teleport", "Circle", "Sweep", null, "toggle:Walls", "toggle:Boundaries", null, null, null, null, null, null];
        var wideGrid = WristLayout.Create(wideSlots, 6, 3);
        SaveWrist(WristMenu.Render(TeleportMode.SpaceDrag, wideGrid, null, true, new WristToggleState(0, "Place walls")), wideGrid, "wrist-menu-wide-off.png");
        SaveWrist(WristMenu.Render(TeleportMode.SpaceDrag, wideGrid, null, true, new WristToggleState(WristToggleState.Bit(WristToggle.IdleBobbing) | WristToggleState.Bit(WristToggle.CeilingBounce) | WristToggleState.Bit(WristToggle.Boundaries), "Place walls")), wideGrid, "wrist-menu-wide-on.png");
        SaveWrist(WristMenu.Render(TeleportMode.Flight, wideGrid, null, true, new WristToggleState(WristToggleState.Bit(WristToggle.Walls) | WristToggleState.Bit(WristToggle.FloorBounce), "Cancel")), wideGrid, "wrist-menu-wide-placing.png");
        var tallGrid = WristLayout.Create(["SpaceDrag", null, "Flight", null, null, null, null, "Teleport"], 2, 4);
        SaveWrist(WristMenu.Render(TeleportMode.Teleport, tallGrid), tallGrid, "wrist-menu-tall.png");
        var spanGrid = WristLayout.Create(["SpaceDrag", span, "Flight", "Teleport", null, span, "Circle", "Sweep"], 4, 2);
        SaveWrist(WristMenu.Render(TeleportMode.Custom, spanGrid), spanGrid, "wrist-menu-wide-card.png");
        // A 10 x 10 menu is drawn scaled down to fit the 2048 pixel upload limit.
        var fullGrid = WristLayout.Create(slots10x10, 10, 10, [("Pattern 1.json", "Pattern 1"), ("Pattern 2.json", "Pattern 2")]);
        SaveWrist(WristMenu.Render(TeleportMode.SpaceDrag, fullGrid), fullGrid, "wrist-menu-10x10.png");
        // The menu as it looks in VR with the default "Outline always visible": scene colour, panel (selected buttons lit, without their frame), each selected frame overlay (ring and glow only), hover highlight, pointer dot.
        static Bitmap RgbaLayer(byte[] rgba, int layerWidth, int layerHeight, float opacity)
        {
            var bgra = new byte[rgba.Length];
            for (int i = 0; i < rgba.Length; i += 4)
            {
                bgra[i] = rgba[i + 2];
                bgra[i + 1] = rgba[i + 1];
                bgra[i + 2] = rgba[i];
                bgra[i + 3] = (byte)(rgba[i + 3] * opacity);
            }
            var layer = new Bitmap(layerWidth, layerHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var layerData = layer.LockBits(new Rectangle(Point.Empty, layer.Size), System.Drawing.Imaging.ImageLockMode.WriteOnly, layer.PixelFormat);
            try { Marshal.Copy(bgra, 0, layerData.Scan0, bgra.Length); }
            finally { layer.UnlockBits(layerData); }
            return layer;
        }
        Bitmap WristScene(WristLayout sceneGrid, TeleportMode? sceneMode, WristToggleState sceneToggles, int hoverSlot, Color sceneColor, float panelOpacity)
        {
            const int sceneBorder = 40;
            var panelSize = sceneGrid.UploadSize;
            var scene = new Bitmap(panelSize.Width + 2 * sceneBorder, panelSize.Height + 2 * sceneBorder, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using var sceneGraphics = Graphics.FromImage(scene);
            sceneGraphics.Clear(sceneColor);
            sceneGraphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            sceneGraphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            void Put(byte[] rgba, int layerWidth, int layerHeight, int x, int y, float opacity = 1)
            {
                using var layer = RgbaLayer(rgba, layerWidth, layerHeight, opacity);
                sceneGraphics.DrawImage(layer, new Rectangle(sceneBorder + x, sceneBorder + y, layerWidth, layerHeight));
            }
            Put(WristMenu.Render(sceneMode, sceneGrid, null, false, sceneToggles), panelSize.Width, panelSize.Height, 0, 0, panelOpacity);
            var selectedSlots = new int[WristLayout.MaxOutlines];
            int selectedCount = WristMenu.SelectedSlots(selectedSlots, sceneMode, sceneGrid, null, sceneToggles);
            for (int i = 0; i < selectedCount; i++)
            {
                var button = sceneGrid.Bounds(selectedSlots[i]);
                Put(WristMenu.RenderSelectedOutline(button.Size),
                    button.Width + 2 * WristMenu.OutlinePad, button.Height + 2 * WristMenu.OutlinePad, button.X - WristMenu.OutlinePad, button.Y - WristMenu.OutlinePad);
            }
            if (hoverSlot >= 0)
            {
                var hovered = sceneGrid.Bounds(hoverSlot);
                Put(WristMenu.RenderHighlight(hovered.Size), hovered.Width, hovered.Height, hovered.X, hovered.Y);
                Put(WristMenu.RenderCursor(), WristMenu.CursorTextureSize, WristMenu.CursorTextureSize,
                    hovered.X + hovered.Width / 2 - WristMenu.CursorTextureSize / 2, hovered.Y + hovered.Height / 2 - WristMenu.CursorTextureSize / 2);
            }
            return scene;
        }
        int FlightSlot(WristLayout flightGrid) => Enumerable.Range(0, flightGrid.Entries.Count).First(i => flightGrid.Entries[i].Mode == TeleportMode.Flight && !flightGrid.Entries[i].IsToggle);
        var darkScene = Color.FromArgb(0x20, 0x24, 0x2C);
        using (var scene = WristScene(WristLayout.All, TeleportMode.SpaceDrag, default, FlightSlot(WristLayout.All), darkScene, 1))
            scene.Save(Path.Combine(folder, "wrist-vr-default.png"));
        string?[] toggleSlots = ["SpaceDrag", "Flight", "Teleport", "Circle", "toggle:IdleBobbing", "toggle:Walls", "toggle:NextWall", "toggle:Boundaries",
            "toggle:Australian", span, "toggle:FloorBounce", "toggle:CeilingBounce"];
        var toggleGrid = WristLayout.Create(toggleSlots, 4, 3);
        var toggleState = new WristToggleState(WristToggleState.Bit(WristToggle.IdleBobbing) | WristToggleState.Bit(WristToggle.Boundaries) | WristToggleState.Bit(WristToggle.FloorBounce), "Place walls", WristToggleState.Bit(WristToggle.FloorBounce));
        using (var scene = WristScene(toggleGrid, TeleportMode.SpaceDrag, toggleState, FlightSlot(toggleGrid), darkScene, 1))
            scene.Save(Path.Combine(folder, "wrist-vr-toggles.png"));
        using (var scene = WristScene(WristLayout.All, TeleportMode.SpaceDrag, default, FlightSlot(WristLayout.All), Color.FromArgb(0x6A, 0x70, 0x78), .5f))
            scene.Save(Path.Combine(folder, "wrist-vr-transparent.png"));
        // Panel at 35 % while the frame overlays stay at 100 %: only the outline of the selected buttons stays fully visible.
        using (var scene = WristScene(WristLayout.All, TeleportMode.SpaceDrag, default, FlightSlot(WristLayout.All), Color.FromArgb(0x6A, 0x70, 0x78), .35f))
            scene.Save(Path.Combine(folder, "wrist-vr-transparent-35.png"));
        var accentScenes = new List<Bitmap>();
        try
        {
            foreach (int accent in new[] { 0x00E5FF, 0x39FF14, 0xFF6A00, 0xFFFFFF })
            {
                InterfaceStyle.SetAccent(accent);
                accentScenes.Add(WristScene(WristLayout.All, TeleportMode.SpaceDrag, default, FlightSlot(WristLayout.All), darkScene, 1));
            }
            int cellWidth = accentScenes[0].Width, cellHeight = accentScenes[0].Height;
            using var sheet = new Bitmap(cellWidth * 2, cellHeight * 2, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var sheetGraphics = Graphics.FromImage(sheet))
                for (int i = 0; i < accentScenes.Count; i++)
                    sheetGraphics.DrawImage(accentScenes[i], new Rectangle(i % 2 * cellWidth, i / 2 * cellHeight, cellWidth, cellHeight));
            sheet.Save(Path.Combine(folder, "wrist-vr-accents.png"));
        }
        finally
        {
            foreach (var scene in accentScenes) scene.Dispose();
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        }
        settingsPreview.Render(pickerBase with { WristSettingsOpen = true, WristMenu = WristMenuHand.Left, WristMenuPointedTransparency = 0, WristMenuTransparency = 40 });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-settings-pointed-0.png"));
        settingsPreview.Render(pickerBase with { WristSettingsOpen = true, WristMenu = WristMenuHand.Left, WristMenuPointedTransparency = 40, WristMenuTransparency = 40 });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-settings-pointed-40.png"));
        settingsPreview.Render(pickerBase with { WristSettingsOpen = true, WristLayoutOpen = true, WristScroll = 110, WristPatterns = Enumerable.Range(1, 12).Select(i => ($"Pattern {i}.json", i == 4 ? "Very long recorded pattern name" : $"Pattern {i}")).ToArray() });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-scrolled.png"));
        using var wristSettingsPreview = new DashboardPanel();
        wristSettingsPreview.Render(new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true, SettingsOpen: true,
            DriverRegistered: true, WristMenu: WristMenuHand.Left, WristMenuSizePercent: 120, WristSettingsOpen: true,
            WristMenuTransparency: 40, WristMenuHideAngle: 45, WristSlots: ["SpaceDrag", "Flight", "Teleport", "Circle", "toggle:Walls", null, null, null]));
        wristSettingsPreview.SavePreview(Path.Combine(folder, "settings-wrist.png"));
        // VR pointer hovering "Uninstall driver" (red button, white text).
        var uninstallState = new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true, SettingsOpen: true, DriverRegistered: true);
        wristSettingsPreview.Render(uninstallState);
        var uninstallTarget = DashboardPanel.SettingsRows(uninstallState).First(row => row.Label == "Uninstall driver").Tile;
        byte[] hoverPixels = wristSettingsPreview.CopyBgra(new DashboardPointerFrame(new Point(uninstallTarget.X + uninstallTarget.Width / 2, uninstallTarget.Y + uninstallTarget.Height / 2), uninstallTarget, 220));
        using (var hoverImage = new Bitmap(DashboardPanel.Width, DashboardPanel.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            var hoverData = hoverImage.LockBits(new Rectangle(Point.Empty, hoverImage.Size), System.Drawing.Imaging.ImageLockMode.WriteOnly, hoverImage.PixelFormat);
            try { Marshal.Copy(hoverPixels, 0, hoverData.Scan0, hoverPixels.Length); }
            finally { hoverImage.UnlockBits(hoverData); }
            hoverImage.Save(Path.Combine(folder, "settings-uninstall-hover.png"));
        }
        // Button background off: the settings page toggle, and the VR wrist menu drawn with only its buttons.
        settingsPreview.Render(pickerBase with { WristSettingsOpen = true, WristMenu = WristMenuHand.Right, WristMenuBackground = false });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-settings-background-off.png"));
        SaveWrist(WristMenu.Render(TeleportMode.SpaceDrag, WristLayout.All, drawBackground: false), WristLayout.All, "wrist-menu-no-background.png");
        // VR pointer hovering the red Delete button on a saved pattern: the trash icon and label stay on top of the red fill.
        void SaveHover(DashboardPanel hoverPanel, PanelState hoverState, Point at, string file)
        {
            hoverPanel.Render(hoverState);
            var target = DashboardPanel.HitTarget(at, hoverState).Bounds;
            byte[] pixels = hoverPanel.CopyBgra(new DashboardPointerFrame(at, target, 220));
            using var image = new Bitmap(DashboardPanel.Width, DashboardPanel.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var data = image.LockBits(new Rectangle(Point.Empty, image.Size), System.Drawing.Imaging.ImageLockMode.WriteOnly, image.PixelFormat);
            try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
            finally { image.UnlockBits(data); }
            image.Save(Path.Combine(folder, file));
        }
        var deletePage = new PanelState(true, TeleportMode.Custom, CircleControls.Default, "", true,
            Custom: new CustomEditorState(false, true, false, 24, 500, Name: "Preview pattern", Names: ["Preview pattern"], Selected: 0, Pattern: tablePattern));
        SaveHover(wristSettingsPreview, deletePage, new Point(842, 545), "custom-delete-hover.png");
        SaveHover(wristSettingsPreview, deletePage with { Custom = deletePage.Custom with { ConfirmDelete = true } }, new Point(390, 347), "custom-confirm-delete-hover.png");
        var confirmPage = pickerBase with { WristSettingsOpen = true, WristResetConfirm = true, WristMenu = WristMenuHand.Right };
        SaveHover(wristSettingsPreview, confirmPage, Centre(DashboardPanel.WristSettingsRows(confirmPage)[0].Tile), "wrist-reset-confirm-hover.png");
        // The Info page: one picture per topic, the logo hovered (also closed, and with the Australian subtitle under the title).
        var infoPage = new PanelState(true, TeleportMode.SpaceDrag, CircleControls.Default, "", true, InfoOpen: true);
        for (int topic = 0; topic < InfoPages.Topics.Count; topic++)
        {
            settingsPreview.Render(infoPage with { InfoTopic = topic });
            settingsPreview.SavePreview(Path.Combine(folder, $"info-{topic + 1:00}.png"));
        }
        // A long topic scrolled to the middle (the scroll bar shows).
        var shortTopic = InfoPages.Topics[0];
        InfoPages.Topics[0] = LongInfoTopic();
        settingsPreview.Render(infoPage with { InfoTopic = 0, InfoScroll = DashboardPanel.InfoScrollMax(0) / 2 });
        settingsPreview.SavePreview(Path.Combine(folder, "info-long-scrolled.png"));
        InfoPages.Topics[0] = shortTopic;
        SaveHover(wristSettingsPreview, infoPage, new Point(40, 34), "info-logo-hover.png");
        SaveHover(wristSettingsPreview, infoPage with { InfoOpen = false }, new Point(40, 34), "logo-hover-closed.png");
        settingsPreview.Render(infoPage with { InfoOpen = false, AustralianMode = true, GimmicksOpen = true });
        settingsPreview.SavePreview(Path.Combine(folder, "logo-australian-subtitle.png"));
        settingsPreview.Render(infoPage with { InfoOpen = false });
        settingsPreview.SavePreview(Path.Combine(folder, "logo-plain.png"));
        // The Space Drag page in the state of the soft glass mockup: pointer on the "Use rotation" tile.
        var mockupState = new PanelState(true, TeleportMode.SpaceDrag, CircleControls.Default, "Ready.", true, Drag: DragControls.Default,
            Bounce: true, CeilingCm: 250, BrakeStrength: 90, BindingLabels: new ControllerBindingLabels("Trigger (right)", "B (right)"));
        SaveHover(wristSettingsPreview, mockupState, new Point(420, 527), "space-drag-mockup-state.png");
        return 0;
    }
}
