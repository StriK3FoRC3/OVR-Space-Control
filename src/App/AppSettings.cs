// AppSettings (the built-in defaults), WristMenuSettings and SettingsFile (JSON load/save).
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

internal sealed record AppSettings
{
    /// <summary>
    /// What a fresh install (no settings file) and "Reset settings" use. The property initializers below hold the same values;
    /// this only adds the ones that stay null there so old files can still migrate (see MainWindow's load code), plus the window position.
    /// The wrist menu poses stay null too: null means <see cref="global::WristMenu.DefaultLeftPose"/> / <see cref="global::WristMenu.DefaultRightPose"/>. A file without AccentColor2 keeps the automatic Color 2.
    /// </summary>
    public static AppSettings FreshDefaults => new()
    {
        Mode = TeleportMode.SpaceDrag,
        Gravity3D = 0,
        FlightGravity = 0,
        FlightResistance = 80,
        SpaceDragBrakeStrength = DefaultBrakeStrength,
        SpaceDrag3DBrakeStrength = DefaultBrakeStrength,
        FlightDirectionLineCm = DefaultFlightDirectionLineCm,
        SpinResistance = DefaultResistance,
        AccentColor2 = InterfaceStyle.DefaultAccent2Rgb,
        WristMenuSlots = DefaultWristSlots,
        WindowPosition = new Point(1278, 648)
    };

    private static readonly string?[] DefaultWristSlots = WristLayout.DefaultSlots();

    /// <summary>The one ceiling height every mode shares (Space Drag, 3D Space Drag, Australian, Spiderman), in cm.</summary>
    public const int DefaultCeilingCm = 250, MinCeilingCm = 100;
    public const int DefaultAustralianGravity = 100, DefaultAustralianFlipMs = 500, MaxAustralianFlipMs = 3000, DefaultAustralianGravityDelayMs = 500, MaxAustralianGravityDelayMs = 5000;
    public const int DefaultSpidermanFlipMs = 500, MaxSpidermanFlipMs = 3000, DefaultSpidermanGravityDelayMs = 500, MaxSpidermanGravityDelayMs = 5000;
    /// <summary>Resistance (percent) of Space Drag, the glide and the spin when nothing is saved; also the flight direction line length (cm), the Boost speed and whether the lit patterns move.</summary>
    public const int DefaultResistance = 99, DefaultFlightDirectionLineCm = 15;
    public const decimal DefaultFlyBoostSpeed = 10m;
    public const bool DefaultAnimatePatterns = false;
    /// <summary>Air brake strength (percent) that Space Drag and 3D Space Drag start with.</summary>
    public const int DefaultBrakeStrength = 90;
    public const int DefaultBobbingIntensity = 10, MinBobbingIntensity = 1, MaxBobbingIntensity = 20, DefaultBobbingTimeTenths = 60, MinBobbingTimeTenths = 10, MaxBobbingTimeTenths = 200;
    public const float DefaultSpidermanWalkSpeed = 6f, MinSpidermanWalkSpeed = .1f;
    public const float DefaultDirectWalkSpeed = 6f, MinDirectWalkSpeed = .1f;
    /// <summary>Technical limit of both walk speeds (m/s), not a design limit: the float still holds 0.1 steps and the text stays plain.</summary>
    public const float MaxWalkSpeed = 99999.9f;
    public const decimal DefaultDirectWalkTurnMultiplier = 1m, MinDirectWalkTurnMultiplier = .25m, MaxDirectWalkTurnMultiplier = 10m;

    [JsonConverter(typeof(TolerantEnumConverter<TeleportMode>))]
    public TeleportMode Mode { get; init; }
    public bool Enabled { get; init; } = true;
    public CircleControls Circle { get; init; } = CircleControls.Default;
    public SweepControls Sweep { get; init; } = SweepControls.Default;
    public int? Gravity3D { get; init; }
    public int SpaceDragResistance { get; init; } = DefaultResistance;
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
    /// <summary>Idle bobbing (one switch for every mode and gimmick). Null in old files: <see cref="IdleBobbingSaved"/> migrates the three per-mode switches.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IdleBobbing { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? BobbingIntensity { get; init; }
    /// <summary>One full up and down in tenths of a second (60 = 6.0 s).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? BobbingTimeTenths { get; init; }
    // Only read to migrate old files (they had a bobbing switch and intensity per mode); never written.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IdleHoverBobbing { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? HoverBobbingIntensity { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? SpaceDragIdleHoverBobbing { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? SpaceDragHoverBobbingIntensity { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Drag3DIdleHoverBobbing { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Drag3DHoverBobbingIntensity { get; init; }

    /// <summary>Idle bobbing as saved; an old file counts as on when any of its three per-mode switches was.</summary>
    [JsonIgnore]
    public bool IdleBobbingSaved => IdleBobbing ?? (IdleHoverBobbing == true || SpaceDragIdleHoverBobbing == true || Drag3DIdleHoverBobbing == true);
    /// <summary>The bobbing intensity (cm) as saved; an old file gives the one of its saved mode (Flight, 3D Space Drag, else Space Drag).</summary>
    [JsonIgnore]
    public int BobbingIntensitySaved => Math.Clamp(BobbingIntensity ??
        (Mode == TeleportMode.Fly ? HoverBobbingIntensity : Mode == TeleportMode.ControllerTurn ? Drag3DHoverBobbingIntensity : SpaceDragHoverBobbingIntensity) ?? DefaultBobbingIntensity, MinBobbingIntensity, MaxBobbingIntensity);
    [JsonIgnore]
    public int BobbingTimeTenthsSaved => Math.Clamp(BobbingTimeTenths ?? DefaultBobbingTimeTenths, MinBobbingTimeTenths, MaxBobbingTimeTenths);
    public decimal FlyBoostSpeed { get; init; } = DefaultFlyBoostSpeed;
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
    /// <summary>Space Drag's floor bounce happens where the feet reach the floor, whatever the head height; the cm value above is used when this is off. A file without it loads as Auto.</summary>
    public bool SpaceDragFloorOffsetAuto { get; init; } = true;
    public bool SpaceDragCeilingBounce { get; init; }
    public bool CeilingBounce { get; init; }
    /// <summary>The one ceiling height all modes share, in cm (at least MinCeilingCm). Null in old files: <see cref="SharedCeilingCmSaved"/> migrates the four old heights.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? SharedCeilingCm { get; init; }
    /// <summary>Spiderman Mode's ceiling is off (it has no ceiling to stand on); the shared height stays. Null in old files: <see cref="SpidermanCeilingOffSaved"/> reads the old 0.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? SpidermanCeilingOff { get; init; }
    // Only read to migrate old files (each mode had its own ceiling height); never written.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? SpaceDragCeilingCm { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? CeilingCm { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? AustralianCeilingCm { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? SpidermanCeilingCm { get; init; }
    /// <summary>The shared ceiling height as saved; an old file gives the first of Spiderman's (when above 0), Australian's, Space Drag's, 3D Space Drag's height, else the default.</summary>
    [JsonIgnore]
    public int SharedCeilingCmSaved => Math.Max(SharedCeilingCm ??
        (SpidermanCeilingCm > 0 ? SpidermanCeilingCm : null) ?? AustralianCeilingCm ?? SpaceDragCeilingCm ?? CeilingCm ?? DefaultCeilingCm, MinCeilingCm);
    [JsonIgnore]
    public bool SpidermanCeilingOffSaved => SpidermanCeilingOff ?? SpidermanCeilingCm == 0;
    /// <summary>The placed walls (at most 4, standing coordinates), shared by every mode and kept until the user removes them. Null in old files: no walls.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SavedWall[]? Walls { get; init; }
    public decimal TurnStrength { get; init; }
    public int TurnDragSteps { get; init; } = 4;
    public bool ResistanceLocked { get; init; } = true;
    /// <summary>Gimmicks page (Australian Mode): the SteamVR driver turns you upside down so you stand on the ceiling at the shared ceiling height, in Space Drag whatever mode was selected.</summary>
    public bool AustralianMode { get; init; }
    /// <summary>Gimmicks page (Australian Mode): gravity (percent, -100..100) toward the ceiling surface while Australian mode is on. Space Drag's own gravity is not used.</summary>
    public int AustralianGravity { get; init; } = DefaultAustralianGravity;
    /// <summary>Gimmicks page (Australian Mode): how long the roll takes in ms (0 = instant), on and off.</summary>
    public int AustralianFlipMs { get; init; } = DefaultAustralianFlipMs;
    /// <summary>Gimmicks page (Australian Mode): ms after the button press before gravity acts (at least the flip time), on and off.</summary>
    public int AustralianGravityDelayMs { get; init; } = DefaultAustralianGravityDelayMs;
    /// <summary>Gimmicks page (Australian Mode): while Australian mode has the world at least 90 degrees over, left and right turning (grab-turn and its glide, Space Turn) and sideways Space Drag movement swap.</summary>
    public bool AustralianInvertLeftRight { get; init; } = true;
    /// <summary>Gimmicks page (Spiderman Mode): how long a turn takes in ms (0 = instant), on, off and every wall switch. Its on-state is not saved, so it cannot start by itself.</summary>
    public int SpidermanFlipMs { get; init; } = DefaultSpidermanFlipMs;
    /// <summary>Gimmicks page (Spiderman Mode): ms after the button press before gravity acts (at least the flip time).</summary>
    public int SpidermanGravityDelayMs { get; init; } = DefaultSpidermanGravityDelayMs;
    /// <summary>Gimmicks page (Spiderman Mode): the left stick walks and the right stick turns while Spiderman mode is on (the game gets neither stick then). On by default.</summary>
    public bool SpidermanWallWalk { get; init; } = true;
    /// <summary>Gimmicks page (Spiderman Mode): how fast the left stick walks you on a wall or the floor, in m/s at full deflection (0.1..5.0).</summary>
    public float SpidermanWalkSpeed { get; init; } = DefaultSpidermanWalkSpeed;
    /// <summary>Gimmicks page (Spiderman Mode): while the wall walk acts, the game does not get either stick (on by default). Off: the sticks still walk and turn you, but the game also gets them.</summary>
    public bool SpidermanLockSticks { get; init; } = true;
    /// <summary>Gimmicks page (Direct Walk): how fast the left stick walks you, in m/s at full deflection (0.1..10.0).</summary>
    public float DirectWalkSpeed { get; init; } = DefaultDirectWalkSpeed;
    /// <summary>Gimmicks page (Direct Walk): how fast the right stick turns you, as a multiplier of Space Turn's rate (0.25..10).</summary>
    public decimal DirectWalkTurnMultiplier { get; init; } = DefaultDirectWalkTurnMultiplier;
    /// <summary>Gimmicks page (Direct Walk): while it is on, the game does not get either stick (on by default). Off: the sticks still walk and turn you, but the game also gets them.</summary>
    public bool DirectWalkLockSticks { get; init; } = true;
    public int? SpinResistance { get; init; }
    public int FloorOffsetCm { get; init; } = 70;
    /// <summary>3D Space Drag's own Auto floor offset (see <see cref="SpaceDragFloorOffsetAuto"/>).</summary>
    public bool FloorOffsetAuto { get; init; } = true;
    public bool FloorBounce { get; init; }
    public int GlideResistance { get; init; } = DefaultResistance;
    public DragControls Drag { get; init; } = DragControls.Default;
    public TurnControls Turn { get; init; } = TurnControls.Default;
    public bool ShowPlaySpaceCenter { get; init; }
    /// <summary>The accent color of the whole interface (also the play space center dot and flight line); purple (<see cref="InterfaceStyle.DefaultAccentRgb"/>) when unset.</summary>
    public int PlaySpaceCenterColor { get; init; } = InterfaceStyle.DefaultAccentRgb;
    /// <summary>The second accent colour (end of the gradient on selected buttons); null (not saved yet, an old file) = Color 1 with its hue turned 20 degrees. A fresh install gets <see cref="InterfaceStyle.DefaultAccent2Rgb"/> through <see cref="FreshDefaults"/>.</summary>
    public int? AccentColor2 { get; init; }
    /// <summary>Color 2 as the app uses it: the saved value, or (none saved yet) Color 1 with its hue turned 20 degrees.</summary>
    public int ResolvedAccentColor2() => (AccentColor2 ?? InterfaceStyle.AutoAccent2(PlaySpaceCenterColor & 0xffffff)) & 0xffffff;
    public int PlaySpaceCenterTransparency { get; init; } = 60;
    public int PlaySpaceCenterSize { get; init; } = 100;
    public bool ScalePlaySpaceCenterWithDistance { get; init; } = true;
    /// <summary>The lit patterns move slowly like a lava lamp (a file without the value means off).</summary>
    public bool AnimatePatterns { get; init; } = DefaultAnimatePatterns;
    /// <summary>Hidden kill switch (no UI): Idle Bobbing moves the play space through the driver's flight block (no chaperone setup calls per frame). Off = the old path everywhere; a file without the value means on.</summary>
    public bool BobInDriver { get; init; } = true;
    /// <summary>How fast the lit patterns move, in percent (one of <see cref="PatternSpeed.Values"/>; a file without the value means 100, another value is snapped on load; an old-scale file is converted once, see <see cref="PatternSpeedRescaled"/>).</summary>
    public int PatternSpeedPercent { get; init; } = PatternSpeed.Default;
    /// <summary>Marker written by every save: the speed above is on the current scale (100% = 1.5 x real time). A file that has the speed but not this marker holds the old scale and is converted once on load (new = old x 2 / 3, snapped).</summary>
    public bool PatternSpeedRescaled { get; init; } = true;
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
    public int WristMenuHideAngle { get; init; } = global::WristMenu.DefaultHideAngle;
    /// <summary>Menu transparency in percent while the other hand points at it (0 = solid); never more than WristMenuTransparency.</summary>
    public int WristMenuPointedTransparency { get; init; } = global::WristMenu.DefaultPointedTransparency;
    /// <summary>Only read, to migrate files from before the transparency value (0 = Off, else visibility %). Never written any more.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? WristMenuPointedVisibility { get; init; }
    /// <summary>Only read, to migrate older files: true = solid, false = pointing changes nothing. Never written any more.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? WristMenuSolidWhenPointed { get; init; }
    /// <summary>The selected mode's outline ignores the menu's Transparency setting (it still fades with hide-at-angle).</summary>
    public bool WristMenuOutlineAlwaysVisible { get; init; } = true;
    /// <summary>The wrist menu draws its panel behind the buttons; off = only the buttons are drawn.</summary>
    public bool WristMenuButtonBackground { get; init; } = true;
    /// <summary>A slim bar above the wrist menu shows the current time.</summary>
    public bool WristMenuShowTime { get; init; }
    /// <summary>A slim bar above the wrist menu shows the coordinates (the same two lines as the app header).</summary>
    public bool WristMenuShowCoordinates { get; init; }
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

/// <summary>One placed wall as saved in settings.json.</summary>
internal readonly record struct SavedWall(float CenterX, float CenterY, float CenterZ, float NormalX, float NormalY, float NormalZ)
{
    /// <summary>The walls to save: at most 4, finite numbers only.</summary>
    public static SavedWall[] From(IEnumerable<DragWall> walls) => walls.Take(4)
        .Where(wall => float.IsFinite(wall.Center.X + wall.Center.Y + wall.Center.Z + wall.Normal.X + wall.Normal.Y + wall.Normal.Z))
        .Select(wall => new SavedWall(wall.Center.X, wall.Center.Y, wall.Center.Z, wall.Normal.X, wall.Normal.Y, wall.Normal.Z)).ToArray();

    /// <summary>The walls to use: at most 4, entries with a non-finite number or a normal of about zero dropped, normals normalized.</summary>
    public static List<DragWall> ToWalls(SavedWall[]? saved)
    {
        var walls = new List<DragWall>(4);
        foreach (var wall in saved ?? [])
        {
            if (walls.Count == 4) break;
            var center = new Vector3(wall.CenterX, wall.CenterY, wall.CenterZ);
            var normal = new Vector3(wall.NormalX, wall.NormalY, wall.NormalZ);
            if (!float.IsFinite(center.X + center.Y + center.Z) || !float.IsFinite(normal.X + normal.Y + normal.Z)) continue;
            float length = normal.Length();
            if (!float.IsFinite(length) || length < 1e-3f) continue;
            walls.Add(new DragWall(center, normal / length));
        }
        return walls;
    }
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

/// <summary>Reads an enum by name or number; a name or number it does not know gives the default value instead of failing the whole file. Writes the name.</summary>
internal sealed class TolerantEnumConverter<T> : JsonConverter<T> where T : struct, Enum
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && Enum.TryParse(reader.GetString(), true, out T named) && Enum.IsDefined(named)) return named;
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int number) && Enum.ToObject(typeof(T), number) is T numbered && Enum.IsDefined(numbered)) return numbered;
        if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray) reader.Skip();
        return default;
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}

internal sealed class SettingsFile(string path)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new JsonStringEnumConverter<TeleportMode>() }
    };

    private static readonly JsonSerializerOptions CompactJson = new() { Converters = { new JsonStringEnumConverter<TeleportMode>() } };

    public static SettingsFile ForAppFolder() => new(Path.Combine(AppContext.BaseDirectory, "settings.json"));

    public string FilePath => path;
    /// <summary>One line, for the debug log.</summary>
    public static string ToCompactJson(AppSettings settings) => JsonSerializer.Serialize(settings, CompactJson);

    private static bool Has(string text, string property)
    {
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty(property, out _);
    }

    public AppSettings Load()
    {
        AppSettings settings;
        bool oldSpeed, newPointed;
        try
        {
            string text = File.ReadAllText(path);
            settings = JsonSerializer.Deserialize<AppSettings>(text, Json) ?? AppSettings.FreshDefaults;
            // An old file (no marker) that holds a speed: that speed is on the old scale.
            oldSpeed = Has(text, nameof(AppSettings.PatternSpeedPercent)) && !Has(text, nameof(AppSettings.PatternSpeedRescaled));
            newPointed = Has(text, nameof(AppSettings.WristMenuPointedTransparency));
        }
        catch (FileNotFoundException) { return AppSettings.FreshDefaults; }
        catch (DirectoryNotFoundException) { return AppSettings.FreshDefaults; }

        return settings with
        {
            Mode = Enum.IsDefined(settings.Mode) ? settings.Mode : TeleportMode.Normal,
            WristMenuPointedTransparency = WristMenu.PointedTransparencyFor(settings.WristMenuTransparency,
                newPointed ? settings.WristMenuPointedTransparency : null, settings.WristMenuPointedVisibility, settings.WristMenuSolidWhenPointed),
            WristMenuPointedVisibility = null,
            WristMenuSolidWhenPointed = null,
            PatternSpeedPercent = PatternSpeed.Snap(oldSpeed ? settings.PatternSpeedPercent * 2 / 3 : settings.PatternSpeedPercent),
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

    /// <summary>
    /// Copies an unreadable settings file to "settings.json.bad-yyyyMMdd-HHmmss" next to it and never overwrites an existing file.
    /// Returns the backup file name, or null when the copy failed.
    /// </summary>
    public string? BackUpBadFile(DateTime? now = null)
    {
        string stamp = (now ?? DateTime.Now).ToString("yyyyMMdd-HHmmss");
        for (int attempt = 1; attempt <= 100; attempt++)
        {
            string backup = path + ".bad-" + stamp + (attempt == 1 ? "" : "-" + attempt);
            if (File.Exists(backup)) continue;
            try
            {
                File.Copy(path, backup, overwrite: false);
                return Path.GetFileName(backup);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return null; }
        }
        return null;
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(settings, Json)));
                file.Flush(flushToDisk: true); // data must be on disk before the rename can commit
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
