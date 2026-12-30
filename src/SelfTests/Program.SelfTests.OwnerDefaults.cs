// Program: self-test of the owner's built-in defaults in every place that holds one (settings, window fields, panel state, stepper reset), and the opt-in dump OVR_SELFTEST_DUMP_DEFAULTS.

internal static partial class Program
{
    // OVR_SELFTEST_DUMP_DEFAULTS=<file>: writes what a fresh install would save (a window started from AppSettings.FreshDefaults) to <file>,
    // and what a window started from a loaded "{}" file would save to <file>.empty.json. Both go through SettingsFile.Save. Nothing is written without it.
    private static readonly string? DumpDefaultsPath = Environment.GetEnvironmentVariable("OVR_SELFTEST_DUMP_DEFAULTS") is { Length: > 0 } dump ? dump : null;

    private static readonly float[] OwnerLeftPose = [0.88250923f, -0.29107943f, -0.36939162f, -0.035188854f, 0.2608454f, -0.35060993f, 0.8994623f, 0.030813336f, -0.39132732f, -0.8901379f, -0.23348978f, 0.06905872f];
    private static readonly float[] OwnerRightPose = [0.9058363f, -0.012356594f, 0.42344773f, 0.03610009f, -0.4058119f, -0.31214374f, 0.85900116f, 0.015479431f, 0.121562235f, -0.94995457f, -0.28776556f, 0.06183994f];
    private static readonly string?[] OwnerSlots = ["SpaceDrag", "SpaceDrag3D", "Flight", "Teleport", "toggle:Walls", "toggle:IdleBobbing", "toggle:DirectWalk", "toggle:Australian", "toggle:Spiderman"];

    private static void TestOwnerDefaults()
    {
        // The settings: property initializers, a new AppSettings(), the fresh install and an empty file.
        string path = Path.Combine(Path.GetTempPath(), $"ovr-owner-defaults-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{}");
            var empty = new SettingsFile(path).Load();
            foreach (var (name, d) in new[] { ("new AppSettings()", new AppSettings()), ("fresh install", AppSettings.FreshDefaults), ("empty file", empty) })
                Check(d is { SpaceDragResistance: 99, SpaceDrag3DResistance: 99, FlightBoostSpeed: 10m, AustralianGravityDelayMs: 500, AccentColor1: 0x6000FF, AnimatePatterns: false,
                        WristMenuHideAngle: 60, WristMenuPointedTransparency: 10, DriverSetupAttempted: false },
                    $"Defaults of {name}: resistances 99, Boost 10, Australian delay 500, Color 1 6000FF, animation off, hide angle 60, pointed 10, driver setup not yet tried");
            var fresh = AppSettings.FreshDefaults;
            Check(fresh is { SpaceDrag3DTurnResistance: 99, FlightDirectionLineCm: 15, AccentColor2: 0xCC00FF, WindowPosition: { X: 1278, Y: 648 } } && fresh.WristMenuSlots!.SequenceEqual(OwnerSlots) &&
                fresh.WristMenuLeftPose is null && fresh.WristMenuRightPose is null && !fresh.DriverSetupAttempted,
                "A fresh install also has Rotation resistance 99, a 15 cm direction line, Color 2 CC00FF, the window at 1278, 648 and the owner's wrist menu items (null poses mean the default poses)");
            Check(empty.AccentColor2 is null && empty.ResolvedAccentColor2() == InterfaceStyle.AutoAccent2(0x6000FF) && empty.SpaceDrag3DTurnResistance is null && empty.FlightDirectionLineCm is null && empty.WindowPosition is null && empty.WristMenuSlots is null,
                "An empty file keeps the nullable settings null: Color 2 follows Color 1 (auto), the old direction line rule and no window position apply");
            Check(WristMenu.DefaultLeftPose.SequenceEqual(OwnerLeftPose) && WristMenu.DefaultRightPose.SequenceEqual(OwnerRightPose),
                "The default wrist menu placement is the owner's (all 24 numbers)");
            var wrist = WristMenuSettings.Reset(AppSettings.FreshDefaults with { WristMenuHideAngle = 5, WristMenuPointedTransparency = 0, WristMenuSlots = ["Flight"], WristMenuLeftPose = OwnerRightPose });
            Check(wrist is { WristMenuHideAngle: 60, WristMenuPointedTransparency: 10, WristMenuLeftPose: null } && wrist.WristMenuSlots!.SequenceEqual(OwnerSlots),
                "Reset settings on the wrist page gives hide angle 60, pointed 10, the owner's items and the default poses");
        }
        finally { try { File.Delete(path); } catch (IOException) { } }

        // Every mode is still on WristLayout.All; the default layout is the owner's.
        Check(WristLayout.All.Entries.Count == WristMenu.Count + 3 && WristMenu.Items.All(item => WristLayout.All.Entries.Any(entry => entry.Mode == item.Mode && !entry.IsToggle)) &&
            WristLayout.DefaultSlots().SequenceEqual(OwnerSlots) && WristLayout.Default.Entries.Count == OwnerSlots.Length,
            "WristLayout.All still holds every mode; the default layout is Space Drag, 3D Space Drag, Flight, Teleport, Place walls, Idle bobbing and the three gimmicks");

        // The panel state's default values mirror the settings.
        var panel = new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true);
        Check(panel is { Resistance: 99, SpinResistance: 99, FlightDirectionLineCm: 15, BoostSpeed: 10m, AustralianGravityDelayMs: 500, PlaySpaceCenterColor: 0x6000FF, AccentColor2: 0xCC00FF, AnimatePatterns: false,
                WristMenuHideAngle: 60, WristMenuPointedTransparency: 10 },
            "The panel state's default values are the same defaults");

        Check(panel is { SmoothResetOnController: false, SmoothResetSpeed: 10, SmoothResetAcceleration: 2, SmoothResetSmoothness: 100, SmoothResetMaxSeconds: 0, ResetOffsetFromHeadset: true },
            "The panel state's Smooth Reset defaults (Override off, 10 m/s, 2 m/s2, 100 %, time Off) and Reset Offset's Offset from Headset are the same defaults");
        using (var swingWindow = new MainWindow(connectOnShow: false))
            Check(!new AppSettings().SwingFromCenter && !AppSettings.FreshDefaults.SwingFromCenter && !panel.SwingFromCenter && !swingWindow.SettingsNow.SwingFromCenter,
                "Swing's Direction from is Headset in new settings, a fresh install, the panel state and a new window");

        // A window before any file is applied: its fields hold the defaults, and the stepper triple-press goes back to them.
        using var window = new MainWindow(connectOnShow: false);
        var settings = window.SettingsNow;
        Check(settings is { SpaceDragResistance: 99, SpaceDrag3DResistance: 99, SpaceDrag3DTurnResistance: 99, FlightBoostSpeed: 10m, FlightDirectionLineCm: 15, AustralianGravityDelayMs: 500, AccentColor1: 0x6000FF, AccentColor2: 0xCC00FF,
                AnimatePatterns: false, WristMenuHideAngle: 60, WristMenuPointedTransparency: 10, DriverSetupAttempted: false } && settings.WristMenuSlots!.SequenceEqual(OwnerSlots) &&
            window.WristLayoutNow.Key == WristLayout.Default.Key,
            "A new main window starts with the same defaults in its own fields");
        window.SelectMode(TeleportMode.SpaceDrag); // Resistance then edits Space Drag's own value
        for (int i = 0; i < 3; i++)
        {
            window.Act(DashboardAction.ResistanceDown); window.Act(DashboardAction.SpinDown); window.Act(DashboardAction.BoostSpeedUp); window.Act(DashboardAction.FlightLineUp);
            window.Act(DashboardAction.AustralianDelayUp); window.Act(DashboardAction.WristHideAngleDown); window.Act(DashboardAction.WristPointedUp);
        }
        var stepped = window.SettingsNow;
        Check(stepped.SpaceDragResistance < 99 && stepped.SpaceDrag3DTurnResistance < 99 && stepped.FlightBoostSpeed > 10m && stepped.FlightDirectionLineCm > 15 && stepped.AustralianGravityDelayMs > 500 &&
            stepped.WristMenuHideAngle < 60 && stepped.WristMenuPointedTransparency > 10, "The steppers move away from the defaults first (so the reset below proves something)");
        foreach (var action in new[] { DashboardAction.ResistanceDown, DashboardAction.SpinDown, DashboardAction.BoostSpeedDown, DashboardAction.FlightLineDown, DashboardAction.AustralianDelayDown, DashboardAction.WristHideAngleDown, DashboardAction.WristPointedDown })
            window.ResetStepper(action);
        var reset = window.SettingsNow;
        Check(reset is { SpaceDragResistance: 99, SpaceDrag3DTurnResistance: 99, SpaceDrag3DResistance: 99, FlightBoostSpeed: 10m, FlightDirectionLineCm: 15, AustralianGravityDelayMs: 500, WristMenuHideAngle: 60, WristMenuPointedTransparency: 10 },
            "The triple-press reset of every changed stepper gives the new default (resistance, rotation resistance, Boost speed, direction line, Australian delay, hide angle, pointed transparency)");

        // Smooth Reset: a new window holds the defaults, and the triple-press reset of every stepper brings them back.
        window.Act(DashboardAction.SmoothResetSpeedUp); window.Act(DashboardAction.SmoothResetAccelerationUp); window.Act(DashboardAction.SmoothResetSmoothnessDown); window.Act(DashboardAction.SmoothResetMaxTimeUp); // Off is the default: Down stays Off, so Up (to 3) moves it; Smoothness is at its top, so it steps down
        window.Act(DashboardAction.SmoothResetOnController); window.Act(DashboardAction.ResetOffsetFromHeadset);
        bool smoothMoved = window.SettingsNow is { SmoothResetOnController: true, ResetOffsetFromHeadset: false, SmoothResetSpeed: > 10, SmoothResetAcceleration: > 2, SmoothResetSmoothness: < 100, SmoothResetMaxSeconds: > 0 };
        window.Act(DashboardAction.SmoothResetOnController); window.Act(DashboardAction.ResetOffsetFromHeadset); // the switches go back by their own click (a switch has no stepper reset)
        foreach (var action in new[] { DashboardAction.SmoothResetSpeedDown, DashboardAction.SmoothResetAccelerationDown, DashboardAction.SmoothResetSmoothnessDown, DashboardAction.SmoothResetMaxTimeDown })
            window.ResetStepper(action);
        Check(settings is { SmoothResetOnController: false, SmoothResetSpeed: 10, SmoothResetAcceleration: 2, SmoothResetSmoothness: 100, SmoothResetMaxSeconds: 0, ResetOffsetFromHeadset: true } && smoothMoved &&
            window.SettingsNow is { SmoothResetOnController: false, SmoothResetSpeed: 10, SmoothResetAcceleration: 2, SmoothResetSmoothness: 100, SmoothResetMaxSeconds: 0, ResetOffsetFromHeadset: true },
            "A new window starts with the Smooth Reset defaults (Override off, 10 m/s, 2 m/s2, 100 %, time Off) and Offset from Headset, and the stepper reset gives them back");

        // Snap Roll: the panel state and a new window hold the defaults, and the triple-press reset of its stepper brings the roll time back.
        window.Act(DashboardAction.SnapRollTimeUp); window.Act(DashboardAction.SnapRollRotation); window.Act(DashboardAction.SnapRollDelayUp);
        window.Act(DashboardAction.SnapRollOffsetUp); window.Act(DashboardAction.SnapRollOffsetUp);
        bool snapRollMoved = window.SettingsNow is { SnapRollMs: > 2000, SnapRollInstant: true, SnapRollDelayMs: 1550, SnapRollOffsetCm: 2 };
        window.Act(DashboardAction.SnapRollRotation);
        window.ResetStepper(DashboardAction.SnapRollTimeDown);
        window.ResetStepper(DashboardAction.SnapRollDelayDown);
        window.ResetStepper(DashboardAction.SnapRollOffsetDown);
        Check(panel is { SnapRollPivot: DragPivot.Headset, SnapRollInstant: false, SnapRollMs: 2000, SnapRollDelayMs: 1500, SnapRollOffsetCm: 0 } && settings is { SnapRollPivot: DragPivot.Headset, SnapRollInstant: false, SnapRollMs: 2000, SnapRollDelayMs: 1500, SnapRollOffsetCm: 0 } && snapRollMoved &&
            window.SettingsNow is { SnapRollPivot: DragPivot.Headset, SnapRollInstant: false, SnapRollMs: 2000, SnapRollDelayMs: 1500, SnapRollOffsetCm: 0 },
            "A new window and the panel state start with Snap Roll's defaults (Headset, Smooth, 2000 ms, delay 1500 ms, offset 0), and the stepper reset gives the roll time, the delay and the offset back");

        // Rubber Band: the panel state and a new window hold the defaults, and the triple-press reset of every stepper brings them back.
        window.Act(DashboardAction.RubberBandSpringinessUp); window.Act(DashboardAction.RubberBandStrengthUp); window.Act(DashboardAction.RubberBandResistanceUp); window.Act(DashboardAction.RubberBandTurnResistanceUp); window.Act(DashboardAction.RubberBandGravityUp);
        window.Act(DashboardAction.RubberBandDragUp); window.Act(DashboardAction.RubberBandAccelerationUp); window.Act(DashboardAction.RubberBandFloor); window.Act(DashboardAction.RubberBand3D); window.Act(DashboardAction.RubberBandReturnRotation);
        bool bandMoved = window.SettingsNow is { RubberBandSpringiness: 55, RubberBandStrength: 55, RubberBandResistance: > 0, RubberBandTurnResistance: > 0, RubberBandGravity: > 0, RubberBandDragSteps: 9, RubberBandAcceleration: 2.25m, RubberBandFloor: false, RubberBand3D: true, RubberBandReturnRotation: false };
        window.Act(DashboardAction.RubberBandFloor); window.Act(DashboardAction.RubberBand3D); window.Act(DashboardAction.RubberBandReturnRotation);
        foreach (var action in new[] { DashboardAction.RubberBandSpringinessDown, DashboardAction.RubberBandStrengthDown, DashboardAction.RubberBandResistanceDown, DashboardAction.RubberBandTurnResistanceDown, DashboardAction.RubberBandGravityDown, DashboardAction.RubberBandDragDown, DashboardAction.RubberBandAccelerationDown })
            window.ResetStepper(action);
        Check(panel is { RubberBandSpringiness: 50, RubberBandStrength: 50, RubberBandResistance: 0, RubberBandTurnResistance: 0, RubberBandGravity: 0, RubberBandFloor: true, RubberBandDragSteps: 8, RubberBandAcceleration: 2m, RubberBand3D: false, RubberBandReturnRotation: true } &&
            settings is { RubberBandSpringiness: 50, RubberBandStrength: 50, RubberBandResistance: 0, RubberBandTurnResistance: 0, RubberBandGravity: 0, RubberBandFloor: true, RubberBandDragSteps: 8, RubberBandAcceleration: 2m, RubberBand3D: false, RubberBandReturnRotation: true } && bandMoved &&
            window.SettingsNow is { RubberBandSpringiness: 50, RubberBandStrength: 50, RubberBandResistance: 0, RubberBandTurnResistance: 0, RubberBandGravity: 0, RubberBandFloor: true, RubberBandDragSteps: 8, RubberBandAcceleration: 2m, RubberBand3D: false, RubberBandReturnRotation: true },
            "A new window and the panel state start with Rubber Band's defaults (50 %, 50 %, 0 %, 0 %, 0 %, floor on, 2x, 2, 3D off, Return rotation on), and the stepper reset gives every value back");

        // A window that takes the fresh settings or an empty file reports them back as the same defaults.
        AppSettings Reported(AppSettings from)
        {
            using var started = new MainWindow(connectOnShow: false);
            started.ApplySavedForTest(from);
            var now = started.SettingsNow;
            return now with { WristMenuLeftPose = now.WristMenuLeftPose ?? WristMenu.DefaultLeftPose, WristMenuRightPose = now.WristMenuRightPose ?? WristMenu.DefaultRightPose };
        }
        string emptyPath = Path.Combine(Path.GetTempPath(), $"ovr-owner-empty-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(emptyPath, "{}");
            var fromFresh = Reported(AppSettings.FreshDefaults);
            var fromEmpty = Reported(new SettingsFile(emptyPath).Load());
            Check(fromFresh is { SpaceDragResistance: 99, SpaceDrag3DResistance: 99, SpaceDrag3DTurnResistance: 99, FlightBoostSpeed: 10m, FlightDirectionLineCm: 15, AustralianGravityDelayMs: 500, AccentColor1: 0x6000FF, AccentColor2: 0xCC00FF,
                    AnimatePatterns: false, WristMenuHideAngle: 60, WristMenuPointedTransparency: 10, DriverSetupAttempted: false, WindowPosition: { X: 1278, Y: 648 } } &&
                fromFresh is { SnapRollPivot: DragPivot.Headset, SnapRollInstant: false, SnapRollMs: 2000, SnapRollDelayMs: 1500, SnapRollOffsetCm: 0, RubberBandSpringiness: 50, RubberBandStrength: 50, RubberBandFloor: true, RubberBandDragSteps: 8, RubberBandAcceleration: 2m, RubberBand3D: false, RubberBandReturnRotation: true, SmoothResetOnController: false, SmoothResetSpeed: 10, SmoothResetAcceleration: 2, SmoothResetSmoothness: 100, ResetOffsetFromHeadset: true } && fromFresh.WristMenuSlots!.SequenceEqual(OwnerSlots) && fromFresh.WristMenuLeftPose!.SequenceEqual(OwnerLeftPose) && fromFresh.WristMenuRightPose!.SequenceEqual(OwnerRightPose),
                "A window started from the fresh-install settings reports the owner's values for all 14 defaults and the new gimmick defaults");
            Check(fromEmpty is { SpaceDragResistance: 99, SpaceDrag3DResistance: 99, SpaceDrag3DTurnResistance: 99, FlightBoostSpeed: 10m, AustralianGravityDelayMs: 500, AccentColor1: 0x6000FF,
                    AnimatePatterns: false, WristMenuHideAngle: 60, WristMenuPointedTransparency: 10, DriverSetupAttempted: false } &&
                fromEmpty.AccentColor2 == InterfaceStyle.AutoAccent2(0x6000FF) && fromEmpty.WristMenuSlots!.SequenceEqual(OwnerSlots) && fromEmpty is { SnapRollPivot: DragPivot.Headset, SnapRollInstant: false, SnapRollMs: 2000, SnapRollDelayMs: 1500, SnapRollOffsetCm: 0, RubberBandSpringiness: 50, RubberBandStrength: 50, RubberBandFloor: true, RubberBandDragSteps: 8, RubberBandAcceleration: 2m, RubberBand3D: false, RubberBandReturnRotation: true, SmoothResetOnController: false, SmoothResetSpeed: 10, SmoothResetAcceleration: 2, SmoothResetSmoothness: 100, ResetOffsetFromHeadset: true },
                "A window started from an empty file reports the same defaults (Color 2 stays the automatic one, the old line length and window position rules apply)");
            if (DumpDefaultsPath is { } dumpPath)
            {
                new SettingsFile(dumpPath).Save(fromFresh);
                new SettingsFile(dumpPath + ".empty.json").Save(fromEmpty);
            }
        }
        finally
        {
            try { File.Delete(emptyPath); } catch (IOException) { }
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb); // the windows above applied an explicit Color 2 to the shared accent
        }
    }
}
