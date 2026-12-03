using System.Numerics;
using System.Text;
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

    /// <summary>The one ceiling height every mode shares (Space Drag, 3D Space Drag, Australian, Spiderman), in cm.</summary>
    public const int DefaultCeilingCm = 250, MinCeilingCm = 100;
    public const int DefaultAustralianGravity = 100, DefaultAustralianFlipMs = 500, MaxAustralianFlipMs = 3000, DefaultAustralianGravityDelayMs = 1000, MaxAustralianGravityDelayMs = 5000;
    public const int DefaultSpidermanFlipMs = 500, MaxSpidermanFlipMs = 3000, DefaultSpidermanGravityDelayMs = 1000, MaxSpidermanGravityDelayMs = 5000;
    public const int DefaultBobbingIntensity = 10, MinBobbingIntensity = 1, MaxBobbingIntensity = 20, DefaultBobbingTimeTenths = 57, MinBobbingTimeTenths = 10, MaxBobbingTimeTenths = 200;
    public const float DefaultSpidermanWalkSpeed = 1.5f, MinSpidermanWalkSpeed = .1f, MaxSpidermanWalkSpeed = 5f;
    public const float DefaultDirectWalkSpeed = 5f, MinDirectWalkSpeed = .1f, MaxDirectWalkSpeed = 10f;
    public const decimal DefaultDirectWalkTurnMultiplier = 1m, MinDirectWalkTurnMultiplier = .25m, MaxDirectWalkTurnMultiplier = 10m;

    [JsonConverter(typeof(TolerantEnumConverter<TeleportMode>))]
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
    /// <summary>Idle bobbing (one switch for every mode and gimmick). Null in old files: <see cref="IdleBobbingSaved"/> migrates the three per-mode switches.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IdleBobbing { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? BobbingIntensity { get; init; }
    /// <summary>One full up and down in tenths of a second (57 = 5.7 s).</summary>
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
    /// <summary>Gimmicks page (Spiderman Mode): the left stick walks and the right stick turns while Spiderman mode is on (the game gets neither stick then). Off by default.</summary>
    public bool SpidermanWallWalk { get; init; }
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
