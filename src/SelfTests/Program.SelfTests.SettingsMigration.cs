// Program: self-test for the settings file names: an old settings.json (no SettingsVersion) is converted to today's key and mode names (SettingsMigration), also at the start.
using System.Text.Json;
using System.Text.Json.Nodes;

internal static partial class Program
{
    /// <summary>A settings.json as V29 wrote it: every key with a value that is not the default, under the old names.</summary>
    private const string OldFullSettings = """
            {
              "Mode": "Fly",
              "Enabled": false,
              "Circle": {"Radius": 4.5, "Points": 12, "IntervalMs": 250, "Random": true, "SmoothTransition": true},
              "Sweep": {"Width": 2.5, "Rows": 3, "IntervalMs": 300, "PointsPerRow": 6, "Random": true, "Vertical": true, "RowDistance": 1.25, "Stacked": true, "SmoothTransition": true, "Layers": 3, "EffectiveRowDistance": 1.25},
              "Gravity3D": 35,
              "SpaceDragResistance": 80,
              "SpaceDragGravity": 20,
              "FlightGravity": 15,
              "FlightResistance": 70,
              "FlySpeed": 3.5,
              "FlyTopSpeed": 7.5,
              "FlyAcceleration": 1.25,
              "FlyRotationSmoothing": 40,
              "DriverSetupAttempted": true,
              "DebugLogging": true,
              "DirectFlight": true,
              "Flight3D": true,
              "IdleBobbing": true,
              "BobbingIntensity": 25,
              "BobbingTimeTenths": 45,
              "FlyBoostSpeed": 12.5,
              "FlyPitchOffset": -20,
              "FlyYawOffset": 10,
              "SpaceDragBrakeStrength": 60,
              "SpaceDrag3DBrakeStrength": 55,
              "ShowFlightDirectionLine": false,
              "FlightDirectionLineCm": 25,
              "FlyDirection": 2,
              "EditorDrag": true,
              "EditorDrag3D": true,
              "KeepSpaceDragActive": true,
              "RotationPivot": 0,
              "SpaceDragRotate": true,
              "SpaceDragLockHeight": true,
              "SpaceDragFloorBounce": true,
              "SpaceDragFloorOffsetCm": 55,
              "SpaceDragFloorOffsetAuto": false,
              "SpaceDragCeilingBounce": true,
              "CeilingBounce": true,
              "SharedCeilingCm": 300,
              "SpidermanCeilingOff": true,
              "Walls": [{"CenterX": 1, "CenterY": 1.5, "CenterZ": -2, "NormalX": 0, "NormalY": 0, "NormalZ": 1}],
              "TurnStrength": 1.5,
              "TurnDragSteps": 6,
              "ResistanceLocked": false,
              "AustralianMode": true,
              "AustralianGravity": 80,
              "AustralianFlipMs": 900,
              "AustralianGravityDelayMs": 1000,
              "AustralianInvertLeftRight": false,
              "SpidermanFlipMs": 800,
              "SpidermanGravityDelayMs": 900,
              "SpidermanWallWalk": false,
              "SpidermanWalkSpeed": 4.5,
              "SpidermanLockSticks": false,
              "DirectWalkSpeed": 5.5,
              "DirectWalkTurnMultiplier": 2.5,
              "DirectWalkLockSticks": false,
              "SmoothResetOnController": true,
              "SmoothResetSpeed": 20,
              "SmoothResetAcceleration": 5,
              "SmoothResetSmoothness": 60,
              "SmoothResetMaxSeconds": 30,
              "SnapRollPivot": 1,
              "SnapRollDirection": 1,
              "SnapRollInstant": true,
              "SnapRollAbsolute": true,
              "SnapRollOffsetCm": 40,
              "SnapRollMs": 1500,
              "SnapRollDelayMs": 500,
              "ResetOffset1Cm": 10,
              "ResetOffset2Cm": -20,
              "ResetOffset3Cm": 30,
              "ResetOffset4Cm": 40,
              "ResetOffsetSlot": 2,
              "ResetOffsetAdvanced": true,
              "ResetOffsetXCm": [1, 2, 3, 4],
              "ResetOffsetZCm": [5, 6, 7, 8],
              "ResetOffsetYawDeg": [10, 20, 30, 40],
              "ResetOffsetPitchDeg": [11, 12, 13, 14],
              "ResetOffsetRollDeg": [15, 16, 17, 18],
              "ResetOffsetFromHeadset": false,
              "FreezeHeight": true,
              "SwingPivotCm": 450,
              "SwingBoostPercent": 150,
              "SwingBrakePercent": 35,
              "RubberBandSpringiness": 35,
              "RubberBandPull": 35,
              "RubberBandResistance": 20,
              "RubberBandTurnResistance": 25,
              "RubberBandGravity": 10,
              "RubberBandFloor": false,
              "RubberBandDragSteps": 12,
              "RubberBandAcceleration": 3.5,
              "RubberBand3D": true,
              "RubberBandReturnRotation": false,
              "SpinResistance": 45,
              "FloorOffsetCm": 33,
              "FloorOffsetAuto": false,
              "FloorBounce": true,
              "GlideResistance": 85,
              "Drag": {"Multiplier": 1.5, "AccelerationStrength": 0.5},
              "Turn": {"Enabled": false, "Multiplier": 2.5, "SmoothTransition": true, "TransitionMs": 750},
              "ShowPlaySpaceCenter": true,
              "PlaySpaceCenterColor": 3386111,
              "AccentColor2": 16711680,
              "PlaySpaceCenterTransparency": 45,
              "PlaySpaceCenterSize": 80,
              "ScalePlaySpaceCenterWithDistance": false,
              "AnimatePatterns": true,
              "BobInDriver": false,
              "PatternSpeedPercent": 150,
              "PatternSpeedRescaled": true,
              "ShowCoordinates": false,
              "SaveHeight": true,
              "SaveRotation": true,
              "CloseToTray": true,
              "WindowPosition": {"X": 100, "Y": 200},
              "StartMinimized": true,
              "MinimizeToTray": true,
              "LockDragHeight": true,
              "WristMenu": 1,
              "WristMenuSizePercent": 80,
              "WristMenuTransparency": 60,
              "WristMenuHideAngle": 80,
              "WristMenuPointedTransparency": 35,
              "WristMenuOutlineAlwaysVisible": false,
              "WristMenuButtonBackground": false,
              "WristMenuShowTime": true,
              "WristMenuShowCoordinates": true,
              "WristMenuColumns": 4,
              "WristMenuRows": 2,
              "WristMenuSlots": ["Fly", "(span)", "ControllerTurn", "Normal", "pattern:Fly.json", "toggle:Walls", null, "SpaceDrag"],
              "WristMenuLeftPose": [1, 0, 0, 0.5, 0, 1, 0, 1.25, 0, 0, 1, -0.5],
              "WristMenuRightPose": [1, 0, 0, -0.5, 0, 1, 0, 1.25, 0, 0, 1, -0.5]
            }
            """;

    /// <summary>The same settings under today's names (what the first save after the conversion must write).</summary>
    private const string NewFullSettings = """
            {
              "SettingsVersion": 2,
              "Mode": "Flight",
              "Enabled": false,
              "Circle": {"Radius": 4.5, "Points": 12, "IntervalMs": 250, "Random": true, "SmoothTransition": true},
              "Sweep": {"Width": 2.5, "Rows": 3, "IntervalMs": 300, "PointsPerRow": 6, "Random": true, "Vertical": true, "RowDistance": 1.25, "Stacked": true, "SmoothTransition": true, "Layers": 3, "EffectiveRowDistance": 1.25},
              "SpaceDrag3DGravity": 35,
              "SpaceDragResistance": 80,
              "SpaceDragGravity": 20,
              "FlightGravity": 15,
              "FlightResistance": 70,
              "FlightSpeed": 3.5,
              "FlightTopSpeed": 7.5,
              "FlightAcceleration": 1.25,
              "FlightRotationSmoothing": 40,
              "DriverSetupAttempted": true,
              "DebugLogging": true,
              "DirectFlight": true,
              "Flight3D": true,
              "IdleBobbing": true,
              "BobbingIntensity": 25,
              "BobbingTimeTenths": 45,
              "FlightBoostSpeed": 12.5,
              "FlightPitchOffset": -20,
              "FlightYawOffset": 10,
              "SpaceDragBrakeStrength": 60,
              "SpaceDrag3DBrakeStrength": 55,
              "FlightDirectionLineCm": 25,
              "FlightDirection": 2,
              "CustomPatternDrag": true,
              "CustomPatternDrag3D": true,
              "KeepSpaceDragActive": true,
              "RotationPivot": 0,
              "SpaceDragRotate": true,
              "SpaceDragLockHeight": true,
              "SpaceDragFloorBounce": true,
              "SpaceDragFloorOffsetCm": 55,
              "SpaceDragFloorOffsetAuto": false,
              "SpaceDragCeilingBounce": true,
              "SpaceDrag3DCeilingBounce": true,
              "SharedCeilingCm": 300,
              "SpidermanCeilingOff": true,
              "Walls": [{"CenterX": 1, "CenterY": 1.5, "CenterZ": -2, "NormalX": 0, "NormalY": 0, "NormalZ": 1}],
              "SpaceDrag3DAcceleration": 1.5,
              "SpaceDrag3DDragSteps": 6,
              "SpaceDrag3DResistanceLocked": false,
              "AustralianMode": true,
              "AustralianGravity": 80,
              "AustralianFlipMs": 900,
              "AustralianGravityDelayMs": 1000,
              "AustralianInvertLeftRight": false,
              "SpidermanFlipMs": 800,
              "SpidermanGravityDelayMs": 900,
              "SpidermanWallWalk": false,
              "SpidermanWalkSpeed": 4.5,
              "SpidermanLockSticks": false,
              "DirectWalkSpeed": 5.5,
              "DirectWalkTurnMultiplier": 2.5,
              "DirectWalkLockSticks": false,
              "SmoothResetOnController": true,
              "SmoothResetSpeed": 20,
              "SmoothResetAcceleration": 5,
              "SmoothResetSmoothness": 60,
              "SmoothResetMaxSeconds": 30,
              "SnapRollPivot": 1,
              "SnapRollDirection": 1,
              "SnapRollInstant": true,
              "SnapRollAbsolute": true,
              "SnapRollOffsetCm": 40,
              "SnapRollMs": 1500,
              "SnapRollDelayMs": 500,
              "ResetOffset1Cm": 10,
              "ResetOffset2Cm": -20,
              "ResetOffset3Cm": 30,
              "ResetOffset4Cm": 40,
              "ResetOffsetSlot": 2,
              "ResetOffsetAdvanced": true,
              "ResetOffsetXCm": [1, 2, 3, 4],
              "ResetOffsetZCm": [5, 6, 7, 8],
              "ResetOffsetYawDeg": [10, 20, 30, 40],
              "ResetOffsetPitchDeg": [11, 12, 13, 14],
              "ResetOffsetRollDeg": [15, 16, 17, 18],
              "ResetOffsetFromHeadset": false,
              "FreezeHeight": true,
              "FreezeTrackers": false,
              "SwingPivotCm": 450,
              "SwingBoostPercent": 150,
              "SwingBrakePercent": 35,
              "SwingFromCenter": false,
              "SwingKick": false,
              "RubberBandSpringiness": 35,
              "RubberBandStrength": 35,
              "RubberBandResistance": 20,
              "RubberBandTurnResistance": 25,
              "RubberBandGravity": 10,
              "RubberBandFloor": false,
              "RubberBandDragSteps": 12,
              "RubberBandAcceleration": 3.5,
              "RubberBand3D": true,
              "RubberBandReturnRotation": false,
              "SpaceDrag3DTurnResistance": 45,
              "SpaceDrag3DFloorOffsetCm": 33,
              "SpaceDrag3DFloorOffsetAuto": false,
              "SpaceDrag3DFloorBounce": true,
              "SpaceDrag3DResistance": 85,
              "SpaceDrag": {"Multiplier": 1.5, "AccelerationStrength": 0.5},
              "SpaceTurn": {"Enabled": false, "Multiplier": 2.5, "SmoothTransition": true, "TransitionMs": 750},
              "ShowPlaySpaceCenter": true,
              "AccentColor1": 3386111,
              "AccentColor2": 16711680,
              "PlaySpaceCenterTransparency": 45,
              "PlaySpaceCenterSize": 80,
              "ScalePlaySpaceCenterWithDistance": false,
              "AnimatePatterns": true,
              "BobInDriver": false,
              "PatternSpeedPercent": 150,
              "ShowCoordinates": false,
              "CustomPatternSaveHeight": true,
              "CustomPatternSaveRotation": true,
              "CloseToTray": true,
              "WindowPosition": {"IsEmpty": false, "X": 100, "Y": 200},
              "StartMinimized": true,
              "MinimizeToTray": true,
              "CustomPatternLockHeight": true,
              "WristMenu": 1,
              "WristMenuSizePercent": 80,
              "WristMenuTransparency": 60,
              "WristMenuHideAngle": 80,
              "WristMenuPointedTransparency": 35,
              "WristMenuOutlineAlwaysVisible": false,
              "WristMenuButtonBackground": false,
              "WristMenuShowTime": true,
              "WristMenuShowCoordinates": true,
              "WristMenuColumns": 4,
              "WristMenuRows": 2,
              "WristMenuSlots": ["Flight", "(span)", "SpaceDrag3D", "Teleport", "pattern:Fly.json", "toggle:Walls", null, "SpaceDrag"],
              "WristMenuLeftPose": [1, 0, 0, 0.5, 0, 1, 0, 1.25, 0, 0, 1, -0.5],
              "WristMenuRightPose": [1, 0, 0, -0.5, 0, 1, 0, 1.25, 0, 0, 1, -0.5]
            }
            """;

    private static readonly string[] OldSettingsKeys =
    [
        "Gravity3D", "Drag", "Turn", "TurnDragSteps", "TurnStrength", "GlideResistance", "SpinResistance", "ResistanceLocked", "FloorOffsetCm", "FloorOffsetAuto", "FloorBounce", "CeilingBounce",
        "FlySpeed", "FlyTopSpeed", "FlyAcceleration", "FlyRotationSmoothing", "FlyBoostSpeed", "FlyPitchOffset", "FlyYawOffset", "FlyDirection", "PlaySpaceCenterColor",
        "EditorDrag", "EditorDrag3D", "LockDragHeight", "SaveHeight", "SaveRotation", "RubberBandPull", "ShowFlightDirectionLine", "PatternSpeedRescaled"
    ];

    private static void TestSettingsMigration(SelfTestContext ctx)
    {
        string folder = Path.Combine(Path.GetTempPath(), "ovr-settings-names-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            SettingsNamesFullFile(folder);
            SettingsNamesRubberBandAndSpeed(folder);
            SettingsNamesModes(folder);
            SettingsNamesTolerance(folder);
            SettingsNamesStart(folder);
        }
        finally { Directory.Delete(folder, true); }
    }

    private static string[] TopLevelKeys(string json) => [.. JsonNode.Parse(json)!.AsObject().Select(pair => pair.Key)];

    /// <summary>Loads a settings text through a file in <paramref name="folder"/>.</summary>
    private static AppSettings LoadSettingsText(string folder, string json)
    {
        string path = Path.Combine(folder, "text.json");
        File.WriteAllText(path, json);
        return new SettingsFile(path).Load();
    }

    /// <summary>The top-level keys of the file saved after loading <paramref name="json"/>.</summary>
    private static string[] SavedKeys(string folder, string json)
    {
        var file = new SettingsFile(Path.Combine(folder, "saved-keys.json"));
        file.Save(LoadSettingsText(folder, json));
        return TopLevelKeys(File.ReadAllText(file.FilePath));
    }

    /// <summary>The records are equal; their lists (walls, wrist slots, poses) are compared by their numbers, not by reference.</summary>
    private static bool SameSettings(AppSettings a, AppSettings b) =>
        (a with { Walls = null, WristMenuSlots = null, WristMenuLeftPose = null, WristMenuRightPose = null }) == (b with { Walls = null, WristMenuSlots = null, WristMenuLeftPose = null, WristMenuRightPose = null }) &&
        a.Walls!.SequenceEqual(b.Walls!) && a.WristMenuSlots!.SequenceEqual(b.WristMenuSlots!) && a.WristMenuLeftPose!.SequenceEqual(b.WristMenuLeftPose!) && a.WristMenuRightPose!.SequenceEqual(b.WristMenuRightPose!);

    private static void SettingsNamesFullFile(string folder)
    {
        string path = Path.Combine(folder, "full.json");
        var file = new SettingsFile(path);
        File.WriteAllText(path, OldFullSettings);
        var (loaded, wasOld) = file.LoadChecked();
        Check(wasOld && loaded.SettingsVersion == 2, "A file without SettingsVersion is an old file and loads as version 2");
        Check(loaded is { Mode: TeleportMode.Flight, Enabled: false, SpaceDrag3DGravity: 35, SpaceDragResistance: 80, FlightSpeed: 3.5m, FlightTopSpeed: 7.5m, FlightAcceleration: 1.25m, FlightRotationSmoothing: 40,
                FlightBoostSpeed: 12.5m, FlightPitchOffset: -20, FlightYawOffset: 10, FlightDirection: DragPivot.Headset, FlightDirectionLineCm: 25, CustomPatternDrag: true, CustomPatternDrag3D: true,
                SpaceDrag3DCeilingBounce: true, SpaceDrag3DAcceleration: 1.5m, SpaceDrag3DDragSteps: 6, SpaceDrag3DResistanceLocked: false, SpaceDrag3DTurnResistance: 45, SpaceDrag3DFloorOffsetCm: 33,
                SpaceDrag3DFloorOffsetAuto: false, SpaceDrag3DFloorBounce: true, SpaceDrag3DResistance: 85, AccentColor1: 3386111, CustomPatternSaveHeight: true, CustomPatternSaveRotation: true,
                CustomPatternLockHeight: true, RubberBandStrength: 35, PatternSpeedPercent: 150, ShowFlightDirectionLine: null }
            && loaded.SpaceDrag == new DragControls(1.5m) { AccelerationStrength = .5m } && loaded.SpaceTurn == new TurnControls(false, 2.5m, true, 750),
            "Every value of an old file is kept under its new name");

        file.Save(loaded);
        string saved = File.ReadAllText(path);
        string[] keys = TopLevelKeys(saved);
        var savedNode = JsonNode.Parse(saved)!.AsObject();
        var expectedNode = JsonNode.Parse(NewFullSettings)!.AsObject();
        string[] differing = [.. expectedNode.Select(pair => pair.Key).Where(key => savedNode[key]?.ToJsonString() != expectedNode[key]?.ToJsonString() && !JsonNode.DeepEquals(savedNode[key], expectedNode[key]))];
        Check(keys[0] == "SettingsVersion" && differing.Length == 0,
            $"The saved file starts with SettingsVersion 2 and holds every key and value under today's names (different: {string.Join(", ", differing.Select(key => $"{key} {savedNode[key]?.ToJsonString()} instead of {expectedNode[key]?.ToJsonString()}"))})");
        Check(keys.Length == TopLevelKeys(NewFullSettings).Length && !keys.Intersect(OldSettingsKeys).Any() && keys.Distinct().Count() == keys.Length,
            $"The saved file has no old key ({string.Join(", ", keys.Intersect(OldSettingsKeys))})");

        var (again, wasOldAgain) = file.LoadChecked();
        file.Save(again);
        Check(!wasOldAgain && SameSettings(loaded, again) && File.ReadAllText(path) == saved,
            "The saved file loads again as the same settings, is not an old file and is saved byte for byte the same");
    }

    private static void SettingsNamesRubberBandAndSpeed(string folder)
    {
        int Strength(string json) => LoadSettingsText(folder, json).RubberBandStrength;
        Check(Strength("""{"RubberBandStrength": 25}""") == 65 && Strength("""{"RubberBandPull": 25}""") == 25 && Strength("""{"RubberBandStrength": 25, "RubberBandPull": 40}""") == 40
            && Strength("""{"RubberBandPull": 40, "RubberBandStrength": 25}""") == 40 && Strength("""{"SettingsVersion": 2, "RubberBandStrength": 25}""") == 25,
            "Rubber Band strength: an old RubberBandStrength is converted (25 -> 65), RubberBandPull wins and keeps its number, a version 2 file keeps RubberBandStrength as it is");
        Check(Strength("""{"RubberBandStrength": null}""") == 50 && Strength("""{"RubberBandStrength": null, "RubberBandPull": 30}""") == 30 && Strength("""{"RubberBandStrength": 25, "RubberBandPull": null}""") == 65
            && Strength("""{"SettingsVersion": 2, "RubberBandPull": 77}""") == 50 && Strength("""{"SettingsVersion": 2, "RubberBandStrength": 4000}""") == 100 && Strength("{}") == 50,
            "Rubber Band strength: null counts as missing, a stale RubberBandPull in a version 2 file is ignored, a version 2 value is clamped as always");

        int Speed(string json) => LoadSettingsText(folder, json).PatternSpeedPercent;
        Check(Speed("""{"PatternSpeedPercent": 150}""") == 100 && Speed("""{"PatternSpeedPercent": 75}""") == 50 && Speed("""{"PatternSpeedPercent": 150, "PatternSpeedRescaled": true}""") == 150
            && Speed("""{"SettingsVersion": 2, "PatternSpeedPercent": 150}""") == 150 && Speed("""{"SettingsVersion": 2, "PatternSpeedPercent": 75, "PatternSpeedRescaled": false}""") == 75 && Speed("{}") == 100,
            "Pattern speed: an old file without the marker holds the old scale (x 2 / 3), with the marker or with a SettingsVersion it is kept");
    }

    private static void SettingsNamesModes(string folder)
    {
        TeleportMode ModeOf(string json) => LoadSettingsText(folder, json).Mode;
        Check(ModeOf("""{"Mode": "Fly"}""") == TeleportMode.Flight && ModeOf("""{"Mode": "fly"}""") == TeleportMode.Flight && ModeOf("""{"Mode": "ControllerTurn"}""") == TeleportMode.SpaceDrag3D
            && ModeOf("""{"Mode": "controllerturn"}""") == TeleportMode.SpaceDrag3D && ModeOf("""{"Mode": "Normal"}""") == TeleportMode.Teleport && ModeOf("""{"Mode": "NORMAL"}""") == TeleportMode.Teleport
            && ModeOf("""{"Mode": "Circle"}""") == TeleportMode.Circle && ModeOf("""{"Mode": "Sweep"}""") == TeleportMode.Sweep,
            "An old Mode name (any case) becomes the mode of today's name, the other names stay");
        Check(ModeOf("""{"Mode": 6}""") == TeleportMode.Flight && ModeOf("""{"Mode": 5}""") == TeleportMode.SpaceDrag3D && ModeOf("""{"Mode": 0}""") == TeleportMode.Teleport && ModeOf("""{"Mode": 2}""") == TeleportMode.SpaceDrag
            && ModeOf("""{"SettingsVersion": 2, "Mode": "Flight"}""") == TeleportMode.Flight && ModeOf("""{"SettingsVersion": 2, "Mode": "Fly"}""") == TeleportMode.Teleport,
            "A Mode number keeps its mode (the order did not change); a version 2 file is not converted, so its unknown name falls back to the default mode");

        string?[] slots = LoadSettingsText(folder, """{"WristMenuSlots": ["Fly", "(span)", null, "pattern:Fly.json", "toggle:RollRight45", "Normal", "ControllerTurn", "fly", "toggle:Fly", "Circle"]}""").WristMenuSlots!;
        Check(slots.SequenceEqual(["Flight", "(span)", null, "pattern:Fly.json", "toggle:RollForward45", "Teleport", "SpaceDrag3D", "Flight", "toggle:Fly", "Circle"]),
            $"Wrist slots: old mode names are renamed, (span), null, pattern:, toggle: keys are not (the old roll names still migrate): {string.Join("|", slots)}");
        Check(LoadSettingsText(folder, """{"SettingsVersion": 2, "WristMenuSlots": ["Fly", "Normal"]}""").WristMenuSlots!.SequenceEqual(["Fly", "Normal"]), "A version 2 file's wrist slots are not touched");

        var hidden = LoadSettingsText(folder, """{"WristMenuHiddenModes": ["Fly", "normal", 5, "Circle"]}""").WristMenuHiddenModes;
        Check(hidden is not null && hidden.SequenceEqual([TeleportMode.Flight, TeleportMode.Teleport, TeleportMode.SpaceDrag3D, TeleportMode.Circle]),
            "Hidden modes with old names load (an old name left in the list would fail the whole file)");
        Check(ModeOf("""{"Mode": " Fly "}""") == TeleportMode.Flight && LoadSettingsText(folder, """{"WristMenuHiddenModes": [" Normal"]}""").WristMenuHiddenModes is [TeleportMode.Teleport],
            "Spaces around an old mode name do not matter, as before");
        var order = LoadSettingsText(folder, """{"WristMenuOrder": ["Fly", "pattern:Fly.json", "Normal", "Custom", "ControllerTurn"]}""").WristMenuOrder;
        Check(order is not null && order.SequenceEqual(["Flight", "pattern:Fly.json", "Teleport", "Custom", "SpaceDrag3D"]), "The old wrist order list gets the new mode names");

        var grid = LoadSettingsText(folder, """{"WristMenuOrder": ["Fly", "Normal"], "WristMenuHiddenModes": ["Fly"]}""");
        var (_, _, migrated) = WristLayout.Restore(grid.WristMenuColumns, grid.WristMenuRows, grid.WristMenuSlots, grid.WristMenuOrder, grid.WristMenuHiddenModes, grid.WristMenuShownPatterns);
        Check(migrated.Contains("Teleport") && !migrated.Contains("Flight") && migrated.Contains("SpaceDrag3D"), "An old order and hidden list still make the wrist grid of the old settings");
    }

    private static void SettingsNamesTolerance(string folder)
    {
        string path = Path.Combine(folder, "tolerant.json");
        var file = new SettingsFile(path);
        File.WriteAllText(path, "{ // note\n \"Mode\": \"Fly\", /* x */ \"FlySpeed\": 2.00, \"Circle\": { /* c */ \"Radius\": 3, \"Radius\": 4, }, }");
        var loaded = file.Load();
        var (root, wasOld) = SettingsMigration.Read(File.ReadAllText(path));
        Check(loaded is { Mode: TeleportMode.Flight, FlightSpeed: 2.00m } && loaded.Circle.Radius == 4 && wasOld && root!["FlightSpeed"]!.ToJsonString() == "2.00",
            "Comments, trailing commas and a repeated nested key are tolerated, and 2.00 keeps its text through the conversion");

        Check(LoadSettingsText(folder, """{"FlySpeed": 3, "FlySpeed": 4}""").FlightSpeed == 4 && LoadSettingsText(folder, """{"FlySpeed": 3, "FlightSpeed": 9}""").FlightSpeed == 9
            && LoadSettingsText(folder, """{"FlightSpeed": 9, "FlySpeed": 3}""").FlightSpeed == 9 && SettingsMigration.Read("""{"FlightSpeed": 9, "FlySpeed": 3}""").Root!.ContainsKey("FlySpeed") == false,
            "A repeated key: the last one wins; an old file with both names keeps the new name's value and drops the old key");

        Check(LoadSettingsText(folder, "null") is { Mode: TeleportMode.SpaceDrag, FlightResistance: 80, SpaceDrag3DTurnResistance: 99, SettingsVersion: 2 } && SettingsMigration.Read("null") is (null, false), "A file that holds null loads as the fresh defaults and is not an old file");
        foreach (string broken in new[] { "[]", "\"x\"", "5", "", "{ \"Mode\": ", "{ \"FlySpeed\": \"fast\" }" })
        {
            bool threw = false;
            try { LoadSettingsText(folder, broken); } catch (JsonException) { threw = true; }
            Check(threw, $"A settings file that is no JSON object, or broken ({broken}), still throws a JsonException (the failed-load path needs it)");
        }

        string bomPath = Path.Combine(folder, "bom.json");
        File.WriteAllBytes(bomPath, [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes("""{"Mode": "Fly"}""")]);
        Check(new SettingsFile(bomPath).Load().Mode == TeleportMode.Flight, "A file with a BOM is converted too");

        var newer = new SettingsFile(Path.Combine(folder, "newer.json"));
        File.WriteAllText(newer.FilePath, """{"SettingsVersion": 99, "FlySpeed": 9, "FlightSpeed": 3, "Mode": "Fly"}""");
        var (v99, v99Old) = newer.LoadChecked();
        File.WriteAllText(newer.FilePath, """{"SettingsVersion": "x", "FlySpeed": 9, "FlightSpeed": 3}""");
        var (text, textOld) = newer.LoadChecked();
        File.WriteAllText(newer.FilePath, """{"SettingsVersion": 1.5, "FlySpeed": 9}""");
        var (fraction, fractionOld) = newer.LoadChecked();
        Check(LoadSettingsText(folder, """{"ShowFlightDirectionLine": false}""") is { FlightDirectionLineCm: 0, ShowFlightDirectionLine: null }
            && LoadSettingsText(folder, """{"ShowFlightDirectionLine": true}""") is { FlightDirectionLineCm: null, ShowFlightDirectionLine: null }
            && LoadSettingsText(folder, """{"ShowFlightDirectionLine": false, "FlightDirectionLineCm": 25}""").FlightDirectionLineCm == 25
            && !SavedKeys(folder, """{"ShowFlightDirectionLine": false}""").Contains("ShowFlightDirectionLine"),
            "The old direction line switch false becomes length 0 (true stays unset = default), and it is never written");
        Check(!v99Old && v99 is { SettingsVersion: 2, FlightSpeed: 3, Mode: TeleportMode.Teleport } && !textOld && text is { SettingsVersion: 2, FlightSpeed: 3 } && !fractionOld && fraction is { SettingsVersion: 2, FlightSpeed: 2m },
            "A file with a SettingsVersion is never converted (a newer number, a text or a fraction count as current) and loads as version 2");
    }

    private static void SettingsNamesStart(string folder)
    {
        string path = Path.Combine(folder, "start", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var file = new SettingsFile(path);
        const string oldText = """{ "Mode": "Fly", "FlySpeed": 4, "PlaySpaceCenterColor": 255, "RubberBandStrength": 25, "WristMenuSlots": ["Normal", "Fly"] }""";
        byte[] oldBytes = [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes(oldText)]; // with a BOM: the copy must keep it
        File.WriteAllBytes(path, oldBytes);
        string[] Copies() => [.. Directory.GetFiles(Path.GetDirectoryName(path)!, "settings.json.old-*")];

        using (var window = new MainWindow(connectOnShow: false))
        {
            window.StartOnFileForTest(file);
            string[] copies = Copies();
            Check(copies.Length == 1 && File.ReadAllBytes(copies[0]).SequenceEqual(oldBytes) && File.ReadAllBytes(path).SequenceEqual(oldBytes) && window.SaveScheduledNow,
                "The start with an old file keeps one copy settings.json.old-... (byte for byte the file as it was) and schedules a save");
            Check(window.PanelStateNow.Mode == TeleportMode.Flight && window.SettingsNow is { FlightSpeed: 4m, AccentColor1: 255, RubberBandStrength: 65 },
                "The start uses the converted values");
            window.SaveScheduledSettingsForTest();
            string written = File.ReadAllText(path);
            Check(!window.SaveScheduledNow && TopLevelKeys(written)[0] == "SettingsVersion" && JsonNode.Parse(written)!["SettingsVersion"]!.GetValue<int>() == 2 && !TopLevelKeys(written).Intersect(OldSettingsKeys).Any()
                && JsonNode.Parse(written)!["FlightSpeed"]!.GetValue<decimal>() == 4m && JsonNode.Parse(written)!["Mode"]!.GetValue<string>() == "Flight" && Copies().Length == 1,
                "The scheduled save writes the file with today's names");
        }
        string afterFirst = File.ReadAllText(path);
        using (var second = new MainWindow(connectOnShow: false))
        {
            second.StartOnFileForTest(file);
            Check(Copies().Length == 1 && !second.SaveScheduledNow && File.ReadAllText(path) == afterFirst && second.SettingsNow.FlightSpeed == 4m,
                "The second start makes no copy and no extra save");
        }

        string freshPath = Path.Combine(folder, "fresh", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(freshPath)!);
        using (var fresh = new MainWindow(connectOnShow: false))
        {
            fresh.StartOnFileForTest(new SettingsFile(freshPath));
            Check(!Directory.GetFiles(Path.GetDirectoryName(freshPath)!).Any() && !fresh.SaveScheduledNow, "A fresh install makes no copy and writes nothing at the start");
        }

        var named = new SettingsFile(path);
        string? one = named.BackUpOldFile(new DateTime(2026, 1, 2, 3, 4, 5)), two = named.BackUpOldFile(new DateTime(2026, 1, 2, 3, 4, 5));
        Check(one == "settings.json.old-20260102-030405" && two == "settings.json.old-20260102-030405-2" && File.ReadAllText(Path.Combine(Path.GetDirectoryName(path)!, one)) == afterFirst,
            "The copy of an old file is time-stamped and never overwrites an earlier one");

        // A copy that cannot be made (folders hold the names of the next seconds): the conversion goes on and the save is scheduled.
        string failPath = Path.Combine(folder, "failcopy", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(failPath)!);
        File.WriteAllText(failPath, oldText);
        using (var failed = new MainWindow(connectOnShow: false))
        {
            for (int second = -1; second <= 10; second++) Directory.CreateDirectory(failPath + ".old-" + DateTime.Now.AddSeconds(second).ToString("yyyyMMdd-HHmmss"));
            failed.StartOnFileForTest(new SettingsFile(failPath));
            Check(!Directory.GetFiles(Path.GetDirectoryName(failPath)!, "settings.json.old-*").Any() && File.ReadAllText(failPath) == oldText && failed.SaveScheduledNow && failed.SettingsNow is { FlightSpeed: 4m, AccentColor1: 255 },
                "A copy that cannot be made does not stop the conversion: the values are converted and the save is scheduled");
        }

        // A read-only old file cannot be saved over: it is converted in memory at every start, with no copy and no save.
        string lockedPath = Path.Combine(folder, "locked", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(lockedPath)!);
        File.WriteAllText(lockedPath, oldText);
        File.SetAttributes(lockedPath, FileAttributes.ReadOnly);
        try
        {
            for (int start = 0; start < 2; start++)
            {
                using var locked = new MainWindow(connectOnShow: false);
                locked.StartOnFileForTest(new SettingsFile(lockedPath));
                Check(!Directory.GetFiles(Path.GetDirectoryName(lockedPath)!, "settings.json.old-*").Any() && !locked.SaveScheduledNow && File.ReadAllText(lockedPath) == oldText && locked.SettingsNow is { FlightSpeed: 4m, AccentColor1: 255, RubberBandStrength: 65 },
                    $"A read-only old file starts converted in memory with no copy and no save (start {start + 1})");
            }
        }
        finally { File.SetAttributes(lockedPath, FileAttributes.Normal); }
    }
}
