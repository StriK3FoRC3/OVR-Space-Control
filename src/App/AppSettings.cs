// AppSettings (the built-in defaults), WristMenuSettings and SettingsFile (JSON load/save).
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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
        SpaceDrag3DGravity = 0,
        FlightGravity = 0,
        FlightResistance = 80,
        SpaceDragBrakeStrength = DefaultBrakeStrength,
        SpaceDrag3DBrakeStrength = DefaultBrakeStrength,
        FlightDirectionLineCm = DefaultFlightDirectionLineCm,
        SpaceDrag3DTurnResistance = DefaultResistance,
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
    public const int DefaultBobbingIntensity = 10, MinBobbingIntensity = 1, MaxBobbingIntensity = 1000, DefaultBobbingTimeTenths = 60, MinBobbingTimeTenths = 1, MaxBobbingTimeTenths = 1000;
    public const float DefaultSpidermanWalkSpeed = 6f, MinSpidermanWalkSpeed = .1f;
    public const float DefaultDirectWalkSpeed = 6f, MinDirectWalkSpeed = .1f;
    /// <summary>Technical limit of both walk speeds (m/s), not a design limit: the float still holds 0.1 steps and the text stays plain.</summary>
    public const float MaxWalkSpeed = 99999.9f;
    public const decimal DefaultDirectWalkTurnMultiplier = 1m, MinDirectWalkTurnMultiplier = .25m, MaxDirectWalkTurnMultiplier = 10m;
    public const int DefaultSmoothResetSpeed = 10, MinSmoothResetSpeed = 1, MaxSmoothResetSpeed = 1000;
    public const int DefaultSmoothResetAcceleration = 2, MinSmoothResetAcceleration = 1, MaxSmoothResetAcceleration = 50;
    public const int DefaultSmoothResetSmoothness = 100;
    public const bool DefaultSmoothResetOnController = false;
    /// <summary>Longest Smooth Reset flight in seconds (0 = no limit).</summary>
    public const int DefaultSmoothResetMaxSeconds = 0, MinSmoothResetMaxSeconds = 3, MaxSmoothResetMaxSeconds = 300;
    /// <summary>Snap Roll's roll time in ms (Smooth rotation): steps of 50, never 0 (Instant is its own choice), up to 10 minutes (a technical limit). Its Delay (ms): how long a press waits before its roll starts (0 = none, same step and top).</summary>
    public const int DefaultSnapRollMs = 2000, MinSnapRollMs = 50, MaxSnapRollMs = 600000, SnapRollStepMs = 50;
    public const int DefaultSnapRollDelayMs = 1500, MaxSnapRollDelayMs = 600000;
    public const int DefaultSnapRollOffsetCm = 0, MaxSnapRollOffsetCm = 300, SnapRollOffsetFloor = -1;
    /// <summary>Reset Offset: four saved heights in cm (0 = that slot is off, -1000..-1 = below the start, 1..1000 = above it); the picked slot (0 = none, 1..4).</summary>
    public const int DefaultResetOffsetCm = 0, MinResetOffsetCm = -1000, MaxResetOffsetCm = 1000, ResetOffsetSlots = 4, DefaultResetOffsetSlot = 0;
    public const bool DefaultResetOffsetFromHeadset = true;
    /// <summary>Reset Offset, Advanced: a slot also holds X and Z in cm (-1000..1000, the same limit as the height) and Yaw, Pitch and Roll in whole degrees (-180..180), 0 = not used.</summary>
    public const int MaxResetOffsetDegrees = 180;
    /// <summary>Rubber Band: springiness in percent (0..100: the first overshoot as a share of the release distance, 100 = swings on for ever), band strength in percent (1..100), both in steps of 1 up to 10 and from 90, steps of 5 between (the FineLow / FineHigh / Step numbers), movement resistance and gravity in percent (0..100), the drag multiplier in quarter steps (1..400, 4 = 1x), the acceleration strength (0..int.MaxValue / 4, step .25).</summary>
    public const int DefaultRubberBandSpringiness = 50, MaxRubberBandSpringiness = 100;
    public const int DefaultRubberBandStrength = 50, MinRubberBandStrength = 1, MaxRubberBandStrength = 100, RubberBandLadderStep = 5, RubberBandFineLow = 10, RubberBandFineHigh = 90;
    public const int DefaultRubberBandResistance = 0, DefaultRubberBandTurnResistance = 0, DefaultRubberBandGravity = 0, MaxRubberBandPercent = 100;
    /// <summary>The drag multiplier (quarter steps) and acceleration strength limits of 3D Space Drag's rows; Rubber Band's own rows use the very same ones.</summary>
    public const int MinTurnDragSteps = 1, MaxTurnDragSteps = 400;
    public const decimal MaxTurnStrength = int.MaxValue / 4m;
    public const int DefaultRubberBandDragSteps = 8, MinRubberBandDragSteps = MinTurnDragSteps, MaxRubberBandDragSteps = MaxTurnDragSteps;
    public const decimal DefaultRubberBandAcceleration = 2m, MaxRubberBandAcceleration = MaxTurnStrength;
    public const bool DefaultRubberBandFloor = true, DefaultRubberBand3D = false, DefaultRubberBandReturnRotation = true;
    // Freeze and Swing (their Gimmicks pages): the Freeze height switch, the pivot height in cm, the Boost and brake strength in percent.
    public const bool DefaultFreezeHeight = false, DefaultFreezeTrackers = false;
    public const int DefaultSwingPivotCm = 300, MinSwingPivotCm = 200, MaxSwingPivotCm = 2000, SwingPivotStepCm = 10;
    public const int DefaultSwingBoostPercent = 100, MinSwingBoostPercent = 10, MaxSwingBoostPercent = 300, SwingBoostStepPercent = 10;
    public const int DefaultSwingBrakePercent = 50, MaxSwingBrakePercent = 100, SwingBrakeStepPercent = 5;

    /// <summary>A saved Rubber Band springiness: 0..100; any whole number inside 0..10 and 90..100, the nearest multiple of 5 between.</summary>
    public static int ClampRubberBandSpringiness(int percent) => ClampToLadder(percent, 0, MaxRubberBandSpringiness);

    /// <summary>A saved Rubber Band strength: 1..100; any whole number inside 1..10 and 90..100, the nearest multiple of 5 between.</summary>
    public static int ClampRubberBandStrength(int percent) => ClampToLadder(percent, MinRubberBandStrength, MaxRubberBandStrength);

    private static int ClampToLadder(int percent, int min, int max)
    {
        int value = Math.Clamp(percent, min, max);
        return value > RubberBandFineLow && value < RubberBandFineHigh ? SnapToStep(value, RubberBandLadderStep) : value;
    }

    /// <summary>A Band strength saved on the first scale (omega 0.12 per percent, the key RubberBandStrength of a version 1 file) as the same pull on today's (0.0468 per percent: 39 % and up are 100 %): divided by 0.39, rounded, then on the stepper's grid (25 gives 65, 10 gives 25, 5 gives 15, 1 gives 3). A strength saved as "RubberBandPull" from before V20 (0.036 per percent) keeps its number on purpose: it pulls 1.3 times as hard.</summary>
    public static int ConvertOldRubberBandStrength(int old) =>
        ClampRubberBandStrength((int)Math.Clamp(Math.Round(old / 0.39, MidpointRounding.AwayFromZero), MinRubberBandStrength, MaxRubberBandStrength));

    /// <summary>One press of the Band strength stepper: the ladder 1, 2 .. 10, 15, 20 .. 85, 90, 91 .. 100 (a value off the ladder goes to the next rung in that direction).</summary>
    public static int StepRubberBandStrength(int value, bool up) => StepOnLadder(value, up, MinRubberBandStrength, MaxRubberBandStrength);

    /// <summary>One press of the Springiness stepper: the same ladder from 0 (0, 1 .. 10, 15 .. 85, 90, 91 .. 100).</summary>
    public static int StepRubberBandSpringiness(int value, bool up) => StepOnLadder(value, up, 0, MaxRubberBandSpringiness);

    private static int StepOnLadder(int value, bool up, int min, int max)
    {
        if (up)
        {
            if (value < RubberBandFineLow) return Math.Max(min, value + 1);
            if (value < RubberBandFineHigh) return (value / RubberBandLadderStep + 1) * RubberBandLadderStep;
            return Math.Min(max, value + 1);
        }
        if (value <= RubberBandFineLow) return Math.Max(min, value - 1);
        if (value <= RubberBandFineHigh) return (value - 1) / RubberBandLadderStep * RubberBandLadderStep;
        return value - 1;
    }

    /// <summary>The nearest multiple of <paramref name="step"/>, so a hand-edited value that is off the stepper's grid cannot stay off it for good.</summary>
    private static int SnapToStep(int value, int step) => (int)(Math.Round(value / (double)step, MidpointRounding.AwayFromZero) * step);

    /// <summary>A saved Reset Offset height: -1000..1000 cm.</summary>
    public static int ClampResetOffsetCm(int cm) => Math.Clamp(cm, MinResetOffsetCm, MaxResetOffsetCm);

    /// <summary>A saved picked slot: 0..4, and 0 again when that slot's height is 0 (<paramref name="cm"/> = the four heights).</summary>
    public static int FixResetOffsetSlot(int slot, IReadOnlyList<int> cm) =>
        slot is >= 1 and <= ResetOffsetSlots && cm[slot - 1] != 0 ? slot : 0;

    /// <summary>A saved picked slot: 0..4, and 0 again when <paramref name="isSet"/> says that slot has nothing set (with Advanced on any of its six values counts, off only the height).</summary>
    public static int FixResetOffsetSlot(int slot, Func<int, bool> isSet) => slot is >= 1 and <= ResetOffsetSlots && isSet(slot - 1) ? slot : 0;

    /// <summary>The four saved values of one Advanced coordinate as the window takes them: each clamped to +-<paramref name="limit"/>; a missing, null or short array gives 0 for what is not there.</summary>
    public static int[] FixResetOffsetValues(SlotInts? values, int limit)
    {
        var fixedValues = new int[ResetOffsetSlots];
        for (int i = 0; i < ResetOffsetSlots; i++) fixedValues[i] = values is not null && i < values.Count ? Math.Clamp(values[i], -limit, limit) : 0;
        return fixedValues;
    }

    /// <summary>Which names the file uses (see <see cref="SettingsMigration"/>): 2 = today's. Written first; Load turns an old file (no key) into version 2 and always returns the current number.</summary>
    public int SettingsVersion { get; init; } = SettingsMigration.CurrentVersion;
    [JsonConverter(typeof(TolerantEnumConverter<TeleportMode>))]
    public TeleportMode Mode { get; init; }
    public bool Enabled { get; init; } = true;
    public CircleControls Circle { get; init; } = CircleControls.Default;
    public SweepControls Sweep { get; init; } = SweepControls.Default;
    public int? SpaceDrag3DGravity { get; init; }
    public int SpaceDragResistance { get; init; } = DefaultResistance;
    public int SpaceDragGravity { get; init; }
    public int? FlightGravity { get; init; }
    public int? FlightResistance { get; init; }
    public decimal FlightSpeed { get; init; } = 2m;
    public decimal FlightTopSpeed { get; init; } = 5m;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? FlyTopSpeedEnabled { get; init; }
    public decimal FlightAcceleration { get; init; }
    public int FlightRotationSmoothing { get; init; }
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
        (Mode == TeleportMode.Flight ? HoverBobbingIntensity : Mode == TeleportMode.SpaceDrag3D ? Drag3DHoverBobbingIntensity : SpaceDragHoverBobbingIntensity) ?? DefaultBobbingIntensity, MinBobbingIntensity, MaxBobbingIntensity);
    [JsonIgnore]
    public int BobbingTimeTenthsSaved => Math.Clamp(BobbingTimeTenths ?? DefaultBobbingTimeTenths, MinBobbingTimeTenths, MaxBobbingTimeTenths);
    public decimal FlightBoostSpeed { get; init; } = DefaultFlyBoostSpeed;
    public int FlightPitchOffset { get; init; } = -15;
    public int FlightYawOffset { get; init; } = -5;
    public int? SpaceDragBrakeStrength { get; init; }
    public int? SpaceDrag3DBrakeStrength { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? BrakeStrength { get; init; }
    /// <summary>Only read to migrate old files (false becomes 0 cm, null counts as true); FlightDirectionLineCm replaces it. Never written.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ShowFlightDirectionLine { get; init; }
    public int? FlightDirectionLineCm { get; init; }
    public DragPivot FlightDirection { get; init; } = DragPivot.RightController;
    public bool CustomPatternDrag { get; init; }
    public bool CustomPatternDrag3D { get; init; }
    public bool KeepSpaceDragActive { get; init; }
    public DragPivot RotationPivot { get; init; } = DragPivot.Headset;
    public bool SpaceDragRotate { get; init; }
    public bool SpaceDragLockHeight { get; init; }
    public bool SpaceDragFloorBounce { get; init; }
    public int SpaceDragFloorOffsetCm { get; init; } = 70;
    /// <summary>Space Drag's floor bounce happens where the feet reach the floor, whatever the head height; the cm value above is used when this is off. A file without it loads as Auto.</summary>
    public bool SpaceDragFloorOffsetAuto { get; init; } = true;
    public bool SpaceDragCeilingBounce { get; init; }
    public bool SpaceDrag3DCeilingBounce { get; init; }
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
    public decimal SpaceDrag3DAcceleration { get; init; }
    public int SpaceDrag3DDragSteps { get; init; } = 4;
    public bool SpaceDrag3DResistanceLocked { get; init; } = true;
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
    /// <summary>Gimmicks page (Smooth Reset): the Reset button on the controller flies back instead of resetting at once.</summary>
    public bool SmoothResetOnController { get; init; } = DefaultSmoothResetOnController;
    /// <summary>Gimmicks page (Smooth Reset): top speed on the way back, in m/s (1..1000).</summary>
    public int SmoothResetSpeed { get; init; } = DefaultSmoothResetSpeed;
    /// <summary>Gimmicks page (Smooth Reset): how fast the flight speeds up and slows down, in m/s² (1..50).</summary>
    public int SmoothResetAcceleration { get; init; } = DefaultSmoothResetAcceleration;
    /// <summary>Gimmicks page (Smooth Reset): how slow and soft the turn back is, in percent (0..100).</summary>
    public int SmoothResetSmoothness { get; init; } = DefaultSmoothResetSmoothness;
    /// <summary>Gimmicks page (Smooth Reset): the longest flight in seconds (3..300, 0 = no limit).</summary>
    public int SmoothResetMaxSeconds { get; init; } = DefaultSmoothResetMaxSeconds;
    /// <summary>Gimmicks page (Snap Roll): the point the roll turns around (its own setting, not the Settings page's 3D rotation point): headset, a controller or a tracker.</summary>
    public DragPivot SnapRollPivot { get; init; } = DragPivot.Headset;
    /// <summary>Gimmicks page (Snap Roll): which way the wrist's + / - Roll buttons turn you (forward / back, sideways, turn); a value outside the enum loads as forward / back.</summary>
    public SnapRollDirection SnapRollDirection { get; init; } = SnapRollDirection.ForwardBack;
    /// <summary>Gimmicks page (Snap Roll): Rotation Instant (true) or Smooth (false, the default).</summary>
    public bool SnapRollInstant { get; init; }
    /// <summary>Gimmicks page (Snap Roll), Direction from: Center (true) rolls about the play space's own axes (the starting calibration: its front, back, left and right) instead of the way you look, still about the Rotation point; Headset (false, the default, also for a file without the key) is the head roll.</summary>
    public bool SnapRollAbsolute { get; init; }
    /// <summary>Gimmicks page (Snap Roll): how far below the headset the rotation point is, in cm (0..300, 0 = at the headset, -1 = Floor: on the floor straight below the headset). Only used with the Headset as Rotation point; a file without the key gives 0, below 0 loads as Floor, above 300 as 300.</summary>
    public int SnapRollOffsetCm { get; init; } = DefaultSnapRollOffsetCm;
    /// <summary>Gimmicks page (Snap Roll): how long a smooth roll takes in ms (50..600000).</summary>
    public int SnapRollMs { get; init; } = DefaultSnapRollMs;
    /// <summary>Gimmicks page (Snap Roll): how long a press waits before its roll starts, in ms (0..600000, 0 = no delay; a file without the key gives the default).</summary>
    public int SnapRollDelayMs { get; init; } = DefaultSnapRollDelayMs;
    /// <summary>Gimmicks page (Reset Offset): saved height 1 in cm (0..1000, 0 = off). Reset and Smooth Reset end this far above the start while this slot is picked.</summary>
    public int ResetOffset1Cm { get; init; } = DefaultResetOffsetCm;
    /// <summary>Gimmicks page (Reset Offset): saved height 2 in cm (0..1000, 0 = off).</summary>
    public int ResetOffset2Cm { get; init; } = DefaultResetOffsetCm;
    /// <summary>Gimmicks page (Reset Offset): saved height 3 in cm (0..1000, 0 = off).</summary>
    public int ResetOffset3Cm { get; init; } = DefaultResetOffsetCm;
    /// <summary>Gimmicks page (Reset Offset): saved height 4 in cm (0..1000, 0 = off).</summary>
    public int ResetOffset4Cm { get; init; } = DefaultResetOffsetCm;
    /// <summary>Wrist Offset button: the picked slot (0 = none, 1..4; a slot with nothing set loads as none: with Advanced off that is a height of 0).</summary>
    public int ResetOffsetSlot { get; init; } = DefaultResetOffsetSlot;
    /// <summary>Gimmicks page (Reset Offset): the Advanced switch. On, every slot also sets X, Z, Yaw, Pitch and Roll (the arrays below); off, only the heights count (the other values are kept, not used).</summary>
    public bool ResetOffsetAdvanced { get; init; }
    /// <summary>Gimmicks page (Reset Offset, Advanced): X per slot in cm (+ = right), -1000..1000. A file without the key gives 0s; a short or null list is filled with 0.</summary>
    public SlotInts ResetOffsetXCm { get; init; } = SlotInts.Zero;
    /// <summary>Gimmicks page (Reset Offset, Advanced): Z per slot in cm (+ = back), -1000..1000.</summary>
    public SlotInts ResetOffsetZCm { get; init; } = SlotInts.Zero;
    /// <summary>Gimmicks page (Reset Offset, Advanced): Yaw per slot in whole degrees (+ = left), -180..180.</summary>
    public SlotInts ResetOffsetYawDeg { get; init; } = SlotInts.Zero;
    /// <summary>Gimmicks page (Reset Offset, Advanced): Pitch per slot in whole degrees (+ = looking up), -180..180.</summary>
    public SlotInts ResetOffsetPitchDeg { get; init; } = SlotInts.Zero;
    /// <summary>Gimmicks page (Reset Offset, Advanced): Roll per slot in whole degrees (+ = head tilted left), -180..180.</summary>
    public SlotInts ResetOffsetRollDeg { get; init; } = SlotInts.Zero;
    /// <summary>Gimmicks page (Reset Offset, Advanced): Offset from. False = Center (the play space centre and its directions, as always); true = Headset (the head and where it looks at the Reset). One choice for all four slots; it only counts while Advanced is on.</summary>
    public bool ResetOffsetFromHeadset { get; init; } = DefaultResetOffsetFromHeadset;
    /// <summary>Gimmicks page (Rubber Band): how far the band overshoots on its way back, in percent of the release distance (0..95, step 5).</summary>
    public int RubberBandSpringiness { get; init; } = DefaultRubberBandSpringiness;
    /// <summary>Gimmicks page (Rubber Band): how hard the band pulls, in percent (1..100, single steps at both ends, 5 between; 100 % is the first scale's 39 %). A file from before version 2 held the old scale under this key (see <see cref="SettingsMigration"/>).</summary>
    public int RubberBandStrength { get; init; } = DefaultRubberBandStrength;
    /// <summary>Gimmicks page (Rubber Band): movement resistance in percent (0..100), like Space Drag's; it slows the position only.</summary>
    public int RubberBandResistance { get; init; } = DefaultRubberBandResistance;
    /// <summary>Gimmicks page (Rubber Band): rotation resistance in percent (0..100): with 3D mode it slows the turn (100 stops it at once). An old file without the key loads as 0.</summary>
    public int RubberBandTurnResistance { get; init; } = DefaultRubberBandTurnResistance;
    /// <summary>Gimmicks page (Rubber Band): gravity in percent (0..100) that sags the band's rest point.</summary>
    public int RubberBandGravity { get; init; } = DefaultRubberBandGravity;
    /// <summary>Gimmicks page (Rubber Band): the floor stops the band from pulling you below the anchor's floor (on by default).</summary>
    public bool RubberBandFloor { get; init; } = DefaultRubberBandFloor;
    /// <summary>Gimmicks page (Rubber Band): the drag multiplier in quarter steps (1..400, 4 = 1x), like 3D Space Drag's.</summary>
    public int RubberBandDragSteps { get; init; } = DefaultRubberBandDragSteps;
    /// <summary>Gimmicks page (Rubber Band): the acceleration strength (0..int.MaxValue / 4, step .25), like 3D Space Drag's.</summary>
    public decimal RubberBandAcceleration { get; init; } = DefaultRubberBandAcceleration;
    /// <summary>Gimmicks page (Rubber Band): the drag also rotates you like 3D Space Drag (off: it only moves you).</summary>
    public bool RubberBand3D { get; init; } = DefaultRubberBand3D;
    /// <summary>Gimmicks page (Rubber Band): the band also turns you back (on, today's behaviour). Off: it pulls only the position back and the turn you made stays. An old file without the key loads as on.</summary>
    public bool RubberBandReturnRotation { get; init; } = DefaultRubberBandReturnRotation;
    /// <summary>Gimmicks page (Freeze): the height is pinned too (off: crouching and jumping still work).</summary>
    public bool FreezeHeight { get; init; } = DefaultFreezeHeight;
    /// <summary>Gimmicks page (Freeze): the trackers keep their place while Freeze runs (they still turn).</summary>
    public bool FreezeTrackers { get; init; } = DefaultFreezeTrackers;
    /// <summary>Gimmicks page (Swing): the pivot's height above the real floor in cm (200..2000, step 10).</summary>
    public int SwingPivotCm { get; init; } = DefaultSwingPivotCm;
    /// <summary>Gimmicks page (Swing): the strength of one Boost push in percent (10..300, step 10; 100 is about 0.7 m/s at the seat).</summary>
    public int SwingBoostPercent { get; init; } = DefaultSwingBoostPercent;
    /// <summary>Gimmicks page (Swing): the foot brake's strength in percent (0..100, step 5; 0 = no braking).</summary>
    public int SwingBrakePercent { get; init; } = DefaultSwingBrakePercent;
    /// <summary>Gimmicks page (Swing): Direction from. True = Center: the swing goes along the play space's front-back line; false = Headset: toward where you look when it starts.</summary>
    public bool SwingFromCenter { get; init; }
    /// <summary>Gimmicks page (Swing): Kick to push. A leg kick along the swing is one push (needs foot trackers).</summary>
    public bool SwingKick { get; init; }
    /// <summary>Only read to migrate files from when Snap Roll was the Somersault gimmick: they become <see cref="SnapRollPivot"/>, <see cref="SnapRollInstant"/> and <see cref="SnapRollMs"/> (a file with Snap Roll keys keeps those), then these stay null and are never written again.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DragPivot? SomersaultPivot { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? SomersaultInstant { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? SomersaultMs { get; init; }
    /// <summary>Only read to migrate files from when Somersault was called Barrel Roll (and rolled sideways): the same keys as above, the oldest generation, then these stay null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DragPivot? BarrelRollPivot { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? BarrelRollInstant { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? BarrelRollMs { get; init; }
    public int? SpaceDrag3DTurnResistance { get; init; }
    public int SpaceDrag3DFloorOffsetCm { get; init; } = 70;
    /// <summary>3D Space Drag's own Auto floor offset (see <see cref="SpaceDragFloorOffsetAuto"/>).</summary>
    public bool SpaceDrag3DFloorOffsetAuto { get; init; } = true;
    public bool SpaceDrag3DFloorBounce { get; init; }
    public int SpaceDrag3DResistance { get; init; } = DefaultResistance;
    public DragControls SpaceDrag { get; init; } = DragControls.Default;
    public TurnControls SpaceTurn { get; init; } = TurnControls.Default;
    public bool ShowPlaySpaceCenter { get; init; }
    /// <summary>The accent color of the whole interface (also the play space center dot and flight line); purple (<see cref="InterfaceStyle.DefaultAccentRgb"/>) when unset.</summary>
    public int AccentColor1 { get; init; } = InterfaceStyle.DefaultAccentRgb;
    /// <summary>The second accent colour (end of the gradient on selected buttons); null (not saved yet, an old file) = Color 1 with its hue turned 20 degrees. A fresh install gets <see cref="InterfaceStyle.DefaultAccent2Rgb"/> through <see cref="FreshDefaults"/>.</summary>
    public int? AccentColor2 { get; init; }
    /// <summary>Color 2 as the app uses it: the saved value, or (none saved yet) Color 1 with its hue turned 20 degrees.</summary>
    public int ResolvedAccentColor2() => (AccentColor2 ?? InterfaceStyle.AutoAccent2(AccentColor1 & 0xffffff)) & 0xffffff;
    public int PlaySpaceCenterTransparency { get; init; } = 60;
    public int PlaySpaceCenterSize { get; init; } = 100;
    public bool ScalePlaySpaceCenterWithDistance { get; init; } = true;
    /// <summary>The lit patterns move slowly like a lava lamp (a file without the value means off).</summary>
    public bool AnimatePatterns { get; init; } = DefaultAnimatePatterns;
    /// <summary>Hidden kill switch (no UI): Idle Bobbing moves the play space through the driver's flight block (no chaperone setup calls per frame). Off = the old path everywhere; a file without the value means on.</summary>
    public bool BobInDriver { get; init; } = true;
    /// <summary>How fast the lit patterns move, in percent (one of <see cref="PatternSpeed.Values"/>; a file without the value means 100, another value is snapped on load; an old-scale file is converted once, see <see cref="SettingsMigration"/>).</summary>
    public int PatternSpeedPercent { get; init; } = PatternSpeed.Default;
    public bool ShowCoordinates { get; init; } = true;
    public bool CustomPatternSaveHeight { get; init; }
    public bool CustomPatternSaveRotation { get; init; }
    public bool CloseToTray { get; init; }
    public Point? WindowPosition { get; init; }
    public bool StartMinimized { get; init; }
    public bool MinimizeToTray { get; init; }
    public bool CustomPatternLockHeight { get; init; }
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
    /// What sits in each grid cell, row by row (columns x rows keys): a mode name such as "Flight", "pattern:" plus a pattern file name,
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

/// <summary>One whole number per Reset Offset slot, saved as a JSON list. A record, so two settings with the same numbers are equal (an int[] would compare by reference).</summary>
[JsonConverter(typeof(SlotIntsConverter))]
internal sealed record SlotInts(int First, int Second, int Third, int Fourth)
{
    public static readonly SlotInts Zero = new(0, 0, 0, 0);
    public int Count => 4;
    public int this[int index] => index switch { 0 => First, 1 => Second, 2 => Third, 3 => Fourth, _ => throw new ArgumentOutOfRangeException(nameof(index)) };
    public int[] ToArray() => [First, Second, Third, Fourth];
    /// <summary>The first four numbers of <paramref name="values"/>, 0 for what is missing.</summary>
    public static SlotInts Of(IReadOnlyList<int>? values) => new(values is { Count: > 0 } ? values[0] : 0, values is { Count: > 1 } ? values[1] : 0, values is { Count: > 2 } ? values[2] : 0, values is { Count: > 3 } ? values[3] : 0);
}

/// <summary>Reads and writes <see cref="SlotInts"/> as a plain list; a missing, short or odd list (a number that is not whole, a null) gives 0 for what cannot be read.</summary>
internal sealed class SlotIntsConverter : JsonConverter<SlotInts>
{
    public override SlotInts Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var values = new List<int>();
        if (reader.TokenType != JsonTokenType.StartArray) { reader.Skip(); return SlotInts.Zero; }
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType is JsonTokenType.StartArray or JsonTokenType.StartObject) { reader.Skip(); values.Add(0); }
            else values.Add(reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int value) ? value : 0);
        }
        return SlotInts.Of(values);
    }

    public override void Write(Utf8JsonWriter writer, SlotInts value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (int number in value.ToArray()) writer.WriteNumberValue(number);
        writer.WriteEndArray();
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

    /// <summary>The wrist button keys of Barrel Roll (sideways rolls) and Somersault under their new names; the Somersault on/off button is gone (null = the slot becomes empty).</summary>
    internal static string? MigrateWristKey(string? key) => key switch
    {
        "toggle:BarrelRoll" or "toggle:Somersault" => null,
        "toggle:RollRight45" => "toggle:RollForward45",
        "toggle:RollRight90" => "toggle:RollForward90",
        "toggle:RollLeft45" => "toggle:RollBack45",
        "toggle:RollLeft90" => "toggle:RollBack90",
        _ => key
    };

    public AppSettings Load() => LoadChecked().Settings;

    /// <summary>Load, and whether the file was an old one: its names were converted to today's (see <see cref="SettingsMigration"/>), so it should be saved again.</summary>
    internal (AppSettings Settings, bool WasOld) LoadChecked()
    {
        AppSettings settings;
        bool wasOld, newPointed, hasSnapRoll, hasSomersault;
        try
        {
            var (root, old) = SettingsMigration.Read(File.ReadAllText(path));
            wasOld = old;
            settings = root?.Deserialize<AppSettings>(Json) ?? AppSettings.FreshDefaults;
            newPointed = root?.ContainsKey(nameof(AppSettings.WristMenuPointedTransparency)) == true;
            hasSnapRoll = root?.ContainsKey(nameof(AppSettings.SnapRollPivot)) == true;
            hasSomersault = root?.ContainsKey(nameof(AppSettings.SomersaultPivot)) == true;
        }
        catch (FileNotFoundException) { return (AppSettings.FreshDefaults, false); }
        catch (DirectoryNotFoundException) { return (AppSettings.FreshDefaults, false); }

        int[] heights = [AppSettings.ClampResetOffsetCm(settings.ResetOffset1Cm), AppSettings.ClampResetOffsetCm(settings.ResetOffset2Cm), AppSettings.ClampResetOffsetCm(settings.ResetOffset3Cm), AppSettings.ClampResetOffsetCm(settings.ResetOffset4Cm)];
        int[] xs = AppSettings.FixResetOffsetValues(settings.ResetOffsetXCm, AppSettings.MaxResetOffsetCm), zs = AppSettings.FixResetOffsetValues(settings.ResetOffsetZCm, AppSettings.MaxResetOffsetCm);
        int[] yaws = AppSettings.FixResetOffsetValues(settings.ResetOffsetYawDeg, AppSettings.MaxResetOffsetDegrees), pitches = AppSettings.FixResetOffsetValues(settings.ResetOffsetPitchDeg, AppSettings.MaxResetOffsetDegrees);
        int[] rolls = AppSettings.FixResetOffsetValues(settings.ResetOffsetRollDeg, AppSettings.MaxResetOffsetDegrees);
        return (settings with
        {
            SettingsVersion = SettingsMigration.CurrentVersion,
            // The old on/off switch of the direction line: kept as its length, never written again.
            FlightDirectionLineCm = settings.FlightDirectionLineCm ?? (settings.ShowFlightDirectionLine == false ? 0 : null),
            ShowFlightDirectionLine = null,
            Mode = Enum.IsDefined(settings.Mode) ? settings.Mode : TeleportMode.Teleport,
            WristMenuPointedTransparency = WristMenu.PointedTransparencyFor(settings.WristMenuTransparency,
                newPointed ? settings.WristMenuPointedTransparency : null, settings.WristMenuPointedVisibility, settings.WristMenuSolidWhenPointed),
            WristMenuPointedVisibility = null,
            WristMenuSolidWhenPointed = null,
            // Barrel Roll became Somersault, Somersault became Snap Roll: the newest keys that are in the file win (Snap Roll, then Somersault, then Barrel Roll); the wrist buttons carry over (Roll right / left became Roll forward / back).
            SnapRollPivot = hasSnapRoll ? settings.SnapRollPivot : hasSomersault && settings.SomersaultPivot is DragPivot somersaultPivot ? somersaultPivot : settings.BarrelRollPivot is DragPivot oldPivot ? oldPivot : settings.SnapRollPivot,
            SnapRollInstant = hasSnapRoll ? settings.SnapRollInstant : hasSomersault && settings.SomersaultInstant is bool somersaultInstant ? somersaultInstant : settings.BarrelRollInstant is bool oldInstant ? oldInstant : settings.SnapRollInstant,
            SnapRollMs = hasSnapRoll ? settings.SnapRollMs : hasSomersault && settings.SomersaultMs is int somersaultMs ? somersaultMs : settings.BarrelRollMs is int oldMs ? oldMs : settings.SnapRollMs,
            SnapRollDirection = Enum.IsDefined(settings.SnapRollDirection) ? settings.SnapRollDirection : SnapRollDirection.ForwardBack,
            ResetOffset1Cm = AppSettings.ClampResetOffsetCm(settings.ResetOffset1Cm),
            ResetOffset2Cm = AppSettings.ClampResetOffsetCm(settings.ResetOffset2Cm),
            ResetOffset3Cm = AppSettings.ClampResetOffsetCm(settings.ResetOffset3Cm),
            ResetOffset4Cm = AppSettings.ClampResetOffsetCm(settings.ResetOffset4Cm),
            ResetOffsetSlot = AppSettings.FixResetOffsetSlot(settings.ResetOffsetSlot, slot => heights[slot] != 0 || settings.ResetOffsetAdvanced && (xs[slot] != 0 || zs[slot] != 0 || yaws[slot] != 0 || pitches[slot] != 0 || rolls[slot] != 0)),
            ResetOffsetXCm = SlotInts.Of(xs),
            ResetOffsetZCm = SlotInts.Of(zs),
            ResetOffsetYawDeg = SlotInts.Of(yaws),
            ResetOffsetPitchDeg = SlotInts.Of(pitches),
            ResetOffsetRollDeg = SlotInts.Of(rolls),
            RubberBandSpringiness = AppSettings.ClampRubberBandSpringiness(settings.RubberBandSpringiness),
            RubberBandStrength = AppSettings.ClampRubberBandStrength(settings.RubberBandStrength),
            RubberBandResistance = Math.Clamp(settings.RubberBandResistance, 0, AppSettings.MaxRubberBandPercent),
            RubberBandTurnResistance = Math.Clamp(settings.RubberBandTurnResistance, 0, AppSettings.MaxRubberBandPercent),
            RubberBandGravity = Math.Clamp(settings.RubberBandGravity, 0, AppSettings.MaxRubberBandPercent),
            RubberBandDragSteps = Math.Clamp(settings.RubberBandDragSteps, AppSettings.MinRubberBandDragSteps, AppSettings.MaxRubberBandDragSteps),
            RubberBandAcceleration = Math.Clamp(settings.RubberBandAcceleration, 0m, AppSettings.MaxRubberBandAcceleration),
            SwingPivotCm = Math.Clamp(settings.SwingPivotCm, AppSettings.MinSwingPivotCm, AppSettings.MaxSwingPivotCm),
            SwingBoostPercent = Math.Clamp(settings.SwingBoostPercent, AppSettings.MinSwingBoostPercent, AppSettings.MaxSwingBoostPercent),
            SwingBrakePercent = Math.Clamp(settings.SwingBrakePercent, 0, AppSettings.MaxSwingBrakePercent),
            SomersaultPivot = null,
            SomersaultInstant = null,
            SomersaultMs = null,
            BarrelRollPivot = null,
            BarrelRollInstant = null,
            BarrelRollMs = null,
            WristMenuSlots = settings.WristMenuSlots?.Select(MigrateWristKey).ToArray(),
            PatternSpeedPercent = PatternSpeed.Snap(settings.PatternSpeedPercent),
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
            SpaceDrag = settings.SpaceDrag with
            {
                Multiplier = Math.Max(.25m, settings.SpaceDrag.Multiplier),
                AccelerationStrength = Math.Max(0m, settings.SpaceDrag.AccelerationStrength)
            },
            SpaceTurn = settings.SpaceTurn with { Multiplier = Math.Max(.25m, settings.SpaceTurn.Multiplier),
                TransitionMs = Math.Clamp(settings.SpaceTurn.TransitionMs <= 0 ? TurnControls.Default.TransitionMs : settings.SpaceTurn.TransitionMs, 10, 60000) },
        }, wasOld);
    }

    /// <summary>
    /// Copies an unreadable settings file to "settings.json.bad-yyyyMMdd-HHmmss" next to it and never overwrites an existing file.
    /// Returns the backup file name, or null when the copy failed.
    /// </summary>
    public string? BackUpBadFile(DateTime? now = null) => BackUpFile(".bad-", now);

    /// <summary>The same for a settings file of an older version that is about to be saved with today's names: "settings.json.old-yyyyMMdd-HHmmss".</summary>
    public string? BackUpOldFile(DateTime? now = null) => BackUpFile(".old-", now);

    /// <summary>settings.json has the read-only flag: it cannot be saved over, so an old one is converted in memory only (no copy, no save at the start).</summary>
    public bool IsReadOnly => File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly);

    private string? BackUpFile(string kind, DateTime? now)
    {
        string stamp = (now ?? DateTime.Now).ToString("yyyyMMdd-HHmmss");
        for (int attempt = 1; attempt <= 100; attempt++)
        {
            string backup = path + kind + stamp + (attempt == 1 ? "" : "-" + attempt);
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
