using System.Text.Json;
using System.Text.Json.Serialization;

internal sealed record AppSettings
{
    /// <summary>
    /// What a fresh install (no settings file) and "Reset settings" use. The property initializers below hold the same values;
    /// this only adds the ones that stay null there so old files can still migrate (see MainWindow's load code), plus the window position.
    /// </summary>
    public static AppSettings FreshDefaults => new()
    {
        Mode = TeleportMode.SpaceDrag,
        Gravity3D = 0,
        FlightGravity = 0,
        FlightResistance = 80,
        SpaceDragBrakeStrength = 100,
        SpaceDrag3DBrakeStrength = 100,
        FlightDirectionLineCm = 20,
        SpinResistance = 100,
        WristMenuSlots = DefaultWristSlots,
        WindowPosition = new Point(1768, 195)
    };

    private static readonly string?[] DefaultWristSlots = WristLayout.DefaultSlots();

    public const int DefaultAustralianCeilingCm = 250, MinAustralianCeilingCm = 100;
    public const int DefaultAustralianGravity = 100, DefaultAustralianFlipMs = 500, MaxAustralianFlipMs = 3000, DefaultAustralianGravityDelayMs = 1000, MaxAustralianGravityDelayMs = 5000;

    public TeleportMode Mode { get; init; }
    public bool Enabled { get; init; } = true;
    public CircleControls Circle { get; init; } = CircleControls.Default;
    public SweepControls Sweep { get; init; } = SweepControls.Default;
    public int? Gravity3D { get; init; }
    public int SpaceDragResistance { get; init; } = 100;
    public int SpaceDragGravity { get; init; }
    public int? FlightGravity { get; init; }
    public int? FlightResistance { get; init; }
    public decimal FlySpeed { get; init; } = 2m;
    public decimal FlyTopSpeed { get; init; } = 5m;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? FlyTopSpeedEnabled { get; init; }
    public decimal FlyAcceleration { get; init; }
    public int FlyRotationSmoothing { get; init; }
    public bool DriverSetupAttempted { get; init; }
    /// <summary>Write the troubleshooting log (Settings > Debug). Off unless the user turns it on.</summary>
    public bool DebugLogging { get; init; }
    public bool DirectFlight { get; init; }
    public bool Flight3D { get; init; }
    public bool IdleHoverBobbing { get; init; }
    public int HoverBobbingIntensity { get; init; } = 10;
    public bool SpaceDragIdleHoverBobbing { get; init; }
    public int SpaceDragHoverBobbingIntensity { get; init; } = 10;
    public bool Drag3DIdleHoverBobbing { get; init; }
    public int Drag3DHoverBobbingIntensity { get; init; } = 10;
    public decimal FlyBoostSpeed { get; init; } = 5m;
    public int FlyPitchOffset { get; init; } = -15;
    public int FlyYawOffset { get; init; } = -5;
    public int? SpaceDragBrakeStrength { get; init; }
    public int? SpaceDrag3DBrakeStrength { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? BrakeStrength { get; init; }
    /// <summary>Only read to migrate old files (false becomes 0 cm); FlightDirectionLineCm replaces it.</summary>
    public bool ShowFlightDirectionLine { get; init; } = true;
    public int? FlightDirectionLineCm { get; init; }
    public DragPivot FlyDirection { get; init; } = DragPivot.RightController;
    public bool EditorDrag { get; init; }
    public bool EditorDrag3D { get; init; }
    public bool KeepSpaceDragActive { get; init; }
    public DragPivot RotationPivot { get; init; } = DragPivot.Headset;
    public bool SpaceDragRotate { get; init; }
    public bool SpaceDragLockHeight { get; init; }
    public bool SpaceDragFloorBounce { get; init; }
    public int SpaceDragFloorOffsetCm { get; init; } = 70;
    public bool SpaceDragCeilingBounce { get; init; }
    public int SpaceDragCeilingCm { get; init; } = 300;
    public bool CeilingBounce { get; init; }
    public int CeilingCm { get; init; } = 300;
    public decimal TurnStrength { get; init; }
    public int TurnDragSteps { get; init; } = 4;
    public bool ResistanceLocked { get; init; } = true;
    /// <summary>Experimental page: the SteamVR driver turns you upside down so you stand on the ceiling at AustralianCeilingCm, in Space Drag whatever mode was selected.</summary>
    public bool AustralianMode { get; init; }
    public int AustralianCeilingCm { get; init; } = DefaultAustralianCeilingCm;
    /// <summary>Experimental page: gravity (percent, -100..100) toward the ceiling surface while Australian mode is on. Space Drag's own gravity is not used.</summary>
    public int AustralianGravity { get; init; } = DefaultAustralianGravity;
    /// <summary>Experimental page: how long the roll takes in ms (0 = instant), on and off.</summary>
    public int AustralianFlipMs { get; init; } = DefaultAustralianFlipMs;
    /// <summary>Experimental page: ms after the button press before gravity acts (at least the flip time), on and off.</summary>
    public int AustralianGravityDelayMs { get; init; } = DefaultAustralianGravityDelayMs;
    /// <summary>Experimental page: lists the Australian item in the wrist menu editor. Not a WristMenu setting, so the wrist Reset settings leaves it alone.</summary>
    public bool ExperimentalAustralianInWrist { get; init; }
    /// <summary>Experimental page: while Australian mode has the world at least 90 degrees over, left and right turning (grab-turn and its glide, Space Turn) and sideways Space Drag movement swap.</summary>
    public bool AustralianInvertLeftRight { get; init; } = true;
    public int? SpinResistance { get; init; }
    public int FloorOffsetCm { get; init; } = 70;
    public bool FloorBounce { get; init; }
    public int GlideResistance { get; init; } = 100;
    public DragControls Drag { get; init; } = DragControls.Default;
    public TurnControls Turn { get; init; } = TurnControls.Default;
    public bool ShowPlaySpaceCenter { get; init; }
    /// <summary>The accent color of the whole interface (also the play space center dot and flight line); purple when unset.</summary>
    public int PlaySpaceCenterColor { get; init; } = InterfaceStyle.DefaultAccentRgb;
    public int PlaySpaceCenterTransparency { get; init; } = 60;
    public int PlaySpaceCenterSize { get; init; } = 100;
    public bool ScalePlaySpaceCenterWithDistance { get; init; } = true;
    public bool ShowCoordinates { get; init; } = true;
    public bool SaveHeight { get; init; }
    public bool SaveRotation { get; init; }
    public bool CloseToTray { get; init; }
    public Point? WindowPosition { get; init; }
    public bool StartMinimized { get; init; }
    public bool MinimizeToTray { get; init; }
    public bool LockDragHeight { get; init; }
    public WristMenuHand WristMenu { get; init; }
    public int WristMenuSizePercent { get; init; } = 70;
    public int WristMenuTransparency { get; init; } = 50;
    /// <summary>Hide when turned away from the eyes by more than this many degrees; 0 = never.</summary>
    public int WristMenuHideAngle { get; init; } = 20;
    /// <summary>Menu opacity in percent while the other hand points at it (100 = fully visible); 0 = Off: pointing changes nothing.</summary>
    public int WristMenuPointedVisibility { get; init; } = 100;
    /// <summary>Only read, to migrate files from before the percentage: true = 100, false = 0. Never written any more.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? WristMenuSolidWhenPointed { get; init; }
    /// <summary>The selected mode's outline ignores the menu's Transparency setting (it still fades with hide-at-angle).</summary>
    public bool WristMenuOutlineAlwaysVisible { get; init; } = true;
    /// <summary>The wrist menu draws its panel behind the buttons; off = only the buttons are drawn.</summary>
    public bool WristMenuButtonBackground { get; init; } = true;
    /// <summary>Only read, to migrate files from before the wrist menu grid: modes left off the menu. Never written any more.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TeleportMode[]? WristMenuHiddenModes { get; init; }
    /// <summary>Only read, to migrate: order of the wrist menu items (mode names, "pattern:" plus a pattern file name). Never written any more.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? WristMenuOrder { get; init; }
    /// <summary>Only read, to migrate: file names of the saved patterns shown on the wrist menu. Never written any more.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? WristMenuShownPatterns { get; init; }
    /// <summary>Size of the wrist menu grid; every button keeps its size, so the overlay grows with it.</summary>
    public int WristMenuColumns { get; init; } = WristLayout.DefaultColumns;
    public int WristMenuRows { get; init; } = WristLayout.DefaultRows;
    /// <summary>
    /// What sits in each grid cell, row by row (columns x rows keys): a mode name such as "Fly", "pattern:" plus a pattern file name,
    /// or "toggle:" plus a toggle name; null = empty cell. Null means the file predates the grid: it is migrated from the three old settings above.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string?[]? WristMenuSlots { get; init; }
    /// <summary>Placement relative to the left/right controller, as a row-major 3x4 matrix; null uses WristMenu.DefaultLeftPose/DefaultRightPose.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float[]? WristMenuLeftPose { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float[]? WristMenuRightPose { get; init; }
}

internal static class WristMenuSettings
{
    /// <summary>
    /// "Reset settings" on the wrist menu page: every setting whose name starts with WristMenu goes back to its default,
    /// except WristMenu itself (which controller wears it). New wrist settings are covered automatically by naming.
    /// </summary>
    public static AppSettings Reset(AppSettings settings)
    {
        var defaults = AppSettings.FreshDefaults;
        var reset = settings with { };
        foreach (var property in typeof(AppSettings).GetProperties())
            if (property.Name.StartsWith(nameof(AppSettings.WristMenu), StringComparison.Ordinal) &&
                property.Name != nameof(AppSettings.WristMenu) && property.CanWrite)
                property.SetValue(reset, property.GetValue(defaults));
        return reset;
    }
}

internal sealed class SettingsFile(string path)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter<TeleportMode>() }
    };

    private static readonly JsonSerializerOptions CompactJson = new() { Converters = { new JsonStringEnumConverter<TeleportMode>() } };

    public static SettingsFile ForAppFolder() => new(Path.Combine(AppContext.BaseDirectory, "settings.json"));

    public string FilePath => path;
    /// <summary>One line, for the debug log.</summary>
    public static string ToCompactJson(AppSettings settings) => JsonSerializer.Serialize(settings, CompactJson);

    public AppSettings Load()
    {
        AppSettings settings;
        try { settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json) ?? AppSettings.FreshDefaults; }
        catch (FileNotFoundException) { return AppSettings.FreshDefaults; }
        catch (DirectoryNotFoundException) { return AppSettings.FreshDefaults; }

        return settings with
        {
            Mode = Enum.IsDefined(settings.Mode) ? settings.Mode : TeleportMode.Normal,
            WristMenuPointedVisibility = WristMenu.PointedVisibilityFor(settings.WristMenuPointedVisibility, settings.WristMenuSolidWhenPointed),
            WristMenuSolidWhenPointed = null,
            Circle = settings.Circle with
            {
                Radius = Math.Clamp(settings.Circle.Radius, .25m, 1000m),
                Points = Math.Clamp(settings.Circle.Points, 3, 360),
                IntervalMs = Math.Clamp(settings.Circle.IntervalMs, 10, 60000)
            },
            Sweep = settings.Sweep with
            {
                Width = Math.Clamp(settings.Sweep.Width, .25m, 1000m),
                Rows = Math.Clamp(settings.Sweep.Rows, 1, SweepControls.MaxRows),
                RowDistance = settings.Sweep.RowDistance is decimal distance ? SweepControls.SnapRowDistance(distance) : null,
                PointsPerRow = Math.Clamp(settings.Sweep.PointsPerRow, 2, 32),
                IntervalMs = Math.Clamp(settings.Sweep.IntervalMs, 10, 60000)
            },
            Drag = settings.Drag with
            {
                Multiplier = Math.Max(.25m, settings.Drag.Multiplier),
                AccelerationStrength = Math.Max(0m, settings.Drag.AccelerationStrength)
            },
            Turn = settings.Turn with { Multiplier = Math.Max(.25m, settings.Turn.Multiplier),
                TransitionMs = Math.Clamp(settings.Turn.TransitionMs <= 0 ? TurnControls.Default.TransitionMs : settings.Turn.TransitionMs, 10, 60000) },
        };
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Json));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
