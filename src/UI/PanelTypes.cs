// Dashboard enums and record structs: modes, actions, controls, panel state and pointer frame.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

internal enum TeleportMode { Teleport, Circle, SpaceDrag, Custom, Sweep, SpaceDrag3D, Flight }
internal enum DashboardAction
{
    None, Normal, Circle, SpaceDrag, Custom, Toggle, Reset, RadiusDown, RadiusUp, PointsDown, PointsUp,
    IntervalDown, IntervalUp, Order, MultiplierDown, MultiplierUp, StrengthDown, StrengthUp, TurnDown, TurnUp, ToggleTurn,
    SaveRotation, EditName, FinishName, CustomRecord, CustomDrag, LockHeight, CancelCustom, DeletePattern, ConfirmDelete, PageUp, PageDown, Backspace, CustomIntervalDown, CustomIntervalUp, Settings, Coordinates, SteamStartup, CloseToTray, MinimizeToTray, StartMinimized, CustomRepeat, CustomOrder, UndoPoint, Bindings, SaveHeight, Sweep, SweepPointsDown, SweepPointsUp, SweepDirection, RowDistanceDown, RowDistanceUp, ControllerTurn, DriverInstall, ResistanceDown, ResistanceUp, TurnDragDown, TurnDragUp, TurnStrengthDown, TurnStrengthUp, SpinDown, SpinUp, Bounce, FloorOffsetDown, FloorOffsetUp, ResistanceLock, GravityDown, GravityUp, CeilingToggle, CeilingDown, CeilingUp, DragHeightLock, DragRotate, DragWalls, KeepDragActive, ShowDragGrids, PatternTransition, Fly, FlySpeedDown, FlySpeedUp, FlyDirection, FlyTopSpeedDown, FlyTopSpeedUp, FlyAccelerationDown, FlyAccelerationUp, FlySmoothingDown, FlySmoothingUp, FlyPitchDown, FlyPitchUp, FlyYawDown, FlyYawUp, DirectFlight, IdleHoverBobbing, HoverIntensityDown, HoverIntensityUp, BobbingTimeDown, BobbingTimeUp, BrakeStrengthDown, BrakeStrengthUp, PatternRow = 100, CustomSmooth = 200, EditPoints, DonePoints, AddPoint, PointScroll, PlaySpaceCenter,
    WristTransparencyDown, WristTransparencyUp, WristHideAngleDown, WristHideAngleUp, WristPointedDown, WristPointedUp, BoostSpeedDown, BoostSpeedUp, FlightLineDown, FlightLineUp,
    Gimmicks, AustralianCeilingDown, AustralianCeilingUp, AustralianInvertLeftRight, AustralianGravityDown, AustralianGravityUp, AustralianFlipDown, AustralianFlipUp, AustralianDelayDown, AustralianDelayUp, // the Gimmicks tab and the Australian Mode page on it
    SpidermanWalls, SpidermanFlipDown, SpidermanFlipUp, SpidermanDelayDown, SpidermanDelayUp, SpidermanNextWall, SpidermanWallWalk, SpidermanWalkSpeedDown, SpidermanWalkSpeedUp, SpidermanLockSticks, SpidermanCeilingDown, SpidermanCeilingUp, // the Spiderman Mode page (and the wrist's Next wall button)
    DirectWalkSpeedDown, DirectWalkSpeedUp, DirectWalkTurnDown, DirectWalkTurnUp, DirectWalkLockSticks, // the Direct Walk page
    WristResetConfirm, WristResetCancel, CancelColorPicker, CancelPointEdit, DiscardChanges, KeepEditing,
    Info, // the logo: opens or closes the Info page (a view like Settings)
    WristPaletteItem = 2000, // + list index (up to WristMaxItems): an item that is not on the wrist menu; pressing it starts a drag
    WristGridCell = 2100, // + grid cell (row by row, up to WristLayout.MaxItems): an item on the wrist menu; pressing it starts a drag
    WristColumnsDown = 2200, WristColumnsUp, WristRowsDown, WristRowsUp, WristBobbingAll, WristFloorBounceAll, WristCeilingBounceAll, // grid size; global toggles pressed on the wrist menu
    GimmickItem = 2300, // + list index (up to DashboardPanel.MaxGimmicks): an entry of the Gimmicks list
    InfoScroll = 2440, // the Info page's scroll bar (only when the topic scrolls)
    WristUpright = 2450, // the wrist's Upright button: turns the driver's tilt upright (explicit value: the auto-numbered run above must not shift)
    WristSmoothReset = 2451, // the wrist's Smooth reset button (explicit values: the auto-numbered run above must not shift)
    SmoothResetOnController = 2460, SmoothResetSpeedDown = 2461, SmoothResetSpeedUp = 2462, SmoothResetAccelerationDown = 2463, SmoothResetAccelerationUp = 2464, SmoothResetSmoothnessDown = 2465, SmoothResetSmoothnessUp = 2466, // the Smooth Reset page
    SmoothResetMaxTimeDown = 2467, SmoothResetMaxTimeUp = 2468,
    SnapRollPivot = 2470, SnapRollRotation = 2471, SnapRollTimeDown = 2472, SnapRollTimeUp = 2473, // the Snap Roll page (explicit values: the auto-numbered run above must not shift)
    WristRollForward45 = 2474, WristRollBack45 = 2475, WristRollForward90 = 2476, WristRollBack90 = 2477, // the wrist's four Roll buttons (RollForward = "+", RollBack = "-")
    SnapRollDirection = 2478, // the Snap Roll page's Direction row
    SnapRollDelayDown = 2479, SnapRollDelayUp = 2480, // the Snap Roll page's Delay row
    SnapRollAbsolute = 2481, // the Snap Roll page's Direction from choice (Center = absolute, Headset)
    SnapRollOffsetDown = 2482, SnapRollOffsetUp = 2483, // the Snap Roll page's Offset down (cm) row
    WristResetOffset = 2452, // the wrist's Offset button: cycles the picked Reset Offset slot
    ResetOffset1Down = 2484, ResetOffset1Up = 2485, ResetOffset2Down = 2486, ResetOffset2Up = 2487, ResetOffset3Down = 2488, ResetOffset3Up = 2489, ResetOffset4Down = 2490, ResetOffset4Up = 2491, // the Reset Offset page's four height rows (with Advanced on its Height row: the edited slot's)
    ResetOffsetAdvanced = 2600, // the Reset Offset card's Advanced button
    ResetOffsetFromHeadset = 2605, // the Advanced page's Offset from choice (Center | Headset)
    ResetOffsetEdit1 = 2601, ResetOffsetEdit2 = 2602, ResetOffsetEdit3 = 2603, ResetOffsetEdit4 = 2604, // the Advanced page's Edit offset chips (1..4, consecutive: the chip's index is added to the first)
    ResetOffsetXDown = 2610, ResetOffsetXUp = 2611, ResetOffsetZDown = 2612, ResetOffsetZUp = 2613, ResetOffsetYawDown = 2614, ResetOffsetYawUp = 2615, ResetOffsetPitchDown = 2616, ResetOffsetPitchUp = 2617, ResetOffsetRollDown = 2618, ResetOffsetRollUp = 2619, // the Advanced page's coordinate rows
    RubberBandSpringinessDown = 2410, RubberBandSpringinessUp = 2411, RubberBandStrengthDown = 2412, RubberBandStrengthUp = 2413, RubberBandResistanceDown = 2414, RubberBandResistanceUp = 2415, // the Rubber Band page (free values between the GimmickToggle range, up to 2408, and InfoScroll)
    RubberBandGravityDown = 2416, RubberBandGravityUp = 2417, RubberBandFloor = 2418, RubberBandDragDown = 2419, RubberBandDragUp = 2420, RubberBandAccelerationDown = 2421, RubberBandAccelerationUp = 2422, RubberBand3D = 2423, RubberBandReturnRotation = 2424, RubberBandTurnResistanceDown = 2425, RubberBandTurnResistanceUp = 2426,
    FreezeHeight = 2427, SwingPivotDown = 2428, SwingPivotUp = 2429, SwingBoostDown = 2430, SwingBoostUp = 2431, SwingBrakeDown = 2432, SwingBrakeUp = 2433, // the Freeze and Swing pages
    SwingFromCenter = 2434, // the Swing page's Direction from choice (Center = the play space's directions, Headset)
    FreezeTrackers = 2435, // the Freeze page's Freeze trackers switch
    SwingKick = 2436, // the Swing page's Kick to push switch
    InfoItem = 2500, // + topic index (up to DashboardPanel.MaxInfoTopics): an entry of the Info page's topic list
    GimmickToggle = 2400, // + list index: turns that gimmick on or off. Only the wrist menu sends it; no panel button may (the Gimmicks page is settings only)
    WristLayoutEdit = 250, WristScroll = 251, WristOutlineAlways = 252, WristBackground = 253, WristLayoutCancel = 254,
    RotationPivot = 290, Flight3D, DriverRemove, WristMenu, WristSizeDown, WristSizeUp, WristSettings, WristResetSettings, DebugPage, DebugLogging, DebugExport, DebugClearPlaySpace, PointCell = 3000, PickCenterColor = 400, ScaleCenterWithDistance, AccentColorPick, AnimatePatterns, HexField1, HexField2, PatternSpeed, WristShowTime, WristShowCoordinates, CenterColorChannel = 500
}

internal enum DragPivot { RightController, LeftController, Headset, FirstTracker }

internal readonly record struct CircleControls(decimal Radius, int Points, int IntervalMs, bool Random, bool SmoothTransition = false)
{
    public static CircleControls Default => new(3, 10, 200, false);
}

internal readonly record struct SweepControls(decimal Width, int Rows, int IntervalMs, int PointsPerRow = 8, bool Random = false, bool Vertical = false, decimal? RowDistance = null, bool Stacked = false, bool SmoothTransition = false)
{
    public const int MaxRows = 7;
    public int Layers => Stacked ? Rows : 1;
    public const decimal RowDistanceStep = .25m;
    public decimal EffectiveRowDistance => RowDistance ?? 1.5m;

    public static decimal SnapRowDistance(decimal distance) =>
        Math.Round(Math.Clamp(distance, RowDistanceStep, 1000m) / RowDistanceStep, MidpointRounding.AwayFromZero)
            * RowDistanceStep;
    public static SweepControls Default => new(10, 2, 200, PointsPerRow: 5);
}

internal readonly record struct ControllerBindingLabels(string? Action, string? Reset, string? Boost = null);

internal readonly record struct PanelState(bool Enabled, TeleportMode Mode, CircleControls Settings, string Status,
    bool Connected, DragControls Drag = default, Vector3 Offset = default, TurnControls Turn = default,
    CustomEditorState Custom = default, bool SettingsOpen = false, bool ShowCoordinates = true, bool AutoLaunch = false, bool CloseToTray = false, bool MinimizeToTray = false, bool StartMinimized = false, SweepControls Sweep = default, bool DriverReady = false, bool DriverRegistered = false, string? DriverMessage = null, bool DriverBusy = false, int Resistance = AppSettings.DefaultResistance, int TurnDragSteps = 4, decimal TurnStrength = 0m, int SpinResistance = AppSettings.DefaultResistance, bool Bounce = false, int FloorOffsetCm = 70, bool ResistanceLocked = true, int Gravity = 0, bool HeightLocked = false, bool Ceiling = false, int CeilingCm = 300, Vector3? HeadRotation = null, string ConnectionStatus = "Waiting for SteamVR.", bool DragRotate = false, int WallCount = 0, bool PlacingWalls = false, bool KeepDragActive = false, bool ShowDragGrids = false, bool DesktopBindingsNotice = false, DragPivot RotationPivot = DragPivot.Headset, bool ShowPlaySpaceCenter = false, int PlaySpaceCenterColor = InterfaceStyle.DefaultAccentRgb, bool CenterColorPickerOpen = false, int PlaySpaceCenterTransparency = 60, int PlaySpaceCenterSize = 100, bool ScalePlaySpaceCenterWithDistance = true, decimal FlySpeed = 2m, DragPivot FlyDirection = DragPivot.RightController, decimal FlyTopSpeed = 5m, decimal FlyAcceleration = 0m, int FlyRotationSmoothing = 0, int FlyPitchOffset = -15, int FlyYawOffset = -5,
    int FlightDirectionLineCm = AppSettings.DefaultFlightDirectionLineCm, bool DirectFlight = false, bool IdleHoverBobbing = false, int HoverBobbingIntensity = 10, ControllerBindingLabels BindingLabels = default, int BrakeStrength = 100, bool Flight3D = false,
    WristMenuHand WristMenu = WristMenuHand.Off, int WristMenuSizePercent = 70, bool WristSettingsOpen = false,
    int WristMenuTransparency = 50, int WristMenuHideAngle = WristMenu.DefaultHideAngle, int WristMenuPointedTransparency = WristMenu.DefaultPointedTransparency, string?[]? WristSlots = null,
    decimal BoostSpeed = AppSettings.DefaultFlyBoostSpeed, int WristColumns = WristLayout.DefaultColumns, bool WristLayoutOpen = false, string[]? TrackerNames = null,
    int WristRows = WristLayout.DefaultRows, (string Key, string Name)[]? WristPatterns = null, int WristScroll = 0, bool WristMenuOutlineAlways = true, bool WristMenuBackground = true,
    bool DebugPageOpen = false, bool DebugLogging = false, string? DebugStatus = null, bool DebugExporting = false,
    bool WristResetConfirm = false, bool DiscardPrompt = false, WristDragState? WristDrag = null,
    bool GimmicksOpen = false, bool AustralianMode = false, int AustralianCeilingCm = AppSettings.DefaultCeilingCm,
    int AustralianGravity = AppSettings.DefaultAustralianGravity, int AustralianFlipMs = AppSettings.DefaultAustralianFlipMs, int AustralianGravityDelayMs = AppSettings.DefaultAustralianGravityDelayMs,
    bool AustralianInvertLeftRight = true, int StickAxes = 0, int Gimmick = 0, bool InfoOpen = false, int InfoTopic = 0,
    bool SpidermanMode = false, int SpidermanFlipMs = AppSettings.DefaultSpidermanFlipMs, int SpidermanGravityDelayMs = AppSettings.DefaultSpidermanGravityDelayMs,
    int SpidermanWallCount = 0, bool PlacingSpidermanWalls = false, bool SpidermanWallWalk = false,
    float SpidermanWalkSpeed = AppSettings.DefaultSpidermanWalkSpeed, bool SpidermanLockSticks = true, int SpidermanCeilingCm = AppSettings.DefaultCeilingCm,
    int BobbingTimeTenths = AppSettings.DefaultBobbingTimeTenths,
    bool DirectWalkMode = false, float DirectWalkSpeed = AppSettings.DefaultDirectWalkSpeed, decimal DirectWalkTurnMultiplier = AppSettings.DefaultDirectWalkTurnMultiplier, bool DirectWalkLockSticks = true,
    int InfoScroll = 0, bool FloorOffsetAuto = true, int? AccentColor2 = InterfaceStyle.DefaultAccent2Rgb, bool AccentColorPick2 = false, bool AnimatePatterns = AppSettings.DefaultAnimatePatterns,
    string? HexInput = null, int PatternSpeedPercent = PatternSpeed.Default, bool WristMenuShowTime = false, bool WristMenuShowCoordinates = false,
    bool EditingWalls = false, bool WallEditBlocked = false,
    bool SmoothResetOnController = AppSettings.DefaultSmoothResetOnController, int SmoothResetSpeed = AppSettings.DefaultSmoothResetSpeed, int SmoothResetAcceleration = AppSettings.DefaultSmoothResetAcceleration, int SmoothResetSmoothness = AppSettings.DefaultSmoothResetSmoothness,
    int SmoothResetMaxSeconds = AppSettings.DefaultSmoothResetMaxSeconds,
    DragPivot SnapRollPivot = DragPivot.Headset, bool SnapRollInstant = false, int SnapRollMs = AppSettings.DefaultSnapRollMs, SnapRollDirection SnapRollDirection = SnapRollDirection.ForwardBack,
    int SnapRollDelayMs = AppSettings.DefaultSnapRollDelayMs, bool SnapRollAbsolute = false, int SnapRollOffsetCm = AppSettings.DefaultSnapRollOffsetCm,
    int ResetOffset1Cm = AppSettings.DefaultResetOffsetCm, int ResetOffset2Cm = AppSettings.DefaultResetOffsetCm, int ResetOffset3Cm = AppSettings.DefaultResetOffsetCm, int ResetOffset4Cm = AppSettings.DefaultResetOffsetCm, int ResetOffsetSlot = AppSettings.DefaultResetOffsetSlot,
    int RubberBandSpringiness = AppSettings.DefaultRubberBandSpringiness, int RubberBandStrength = AppSettings.DefaultRubberBandStrength, int RubberBandResistance = AppSettings.DefaultRubberBandResistance,
    int RubberBandGravity = AppSettings.DefaultRubberBandGravity, bool RubberBandFloor = AppSettings.DefaultRubberBandFloor, int RubberBandDragSteps = AppSettings.DefaultRubberBandDragSteps,
    decimal RubberBandAcceleration = AppSettings.DefaultRubberBandAcceleration, bool RubberBand3D = AppSettings.DefaultRubberBand3D,
    bool RubberBandReturnRotation = AppSettings.DefaultRubberBandReturnRotation, int RubberBandTurnResistance = AppSettings.DefaultRubberBandTurnResistance,
    bool ResetOffsetAdvanced = false, int ResetOffsetEdit = 1, ResetOffsetValues ResetOffsetEditValues = default, bool ResetOffsetFromHeadset = AppSettings.DefaultResetOffsetFromHeadset,
    bool FreezeHeight = AppSettings.DefaultFreezeHeight, int SwingPivotCm = AppSettings.DefaultSwingPivotCm, int SwingBoostPercent = AppSettings.DefaultSwingBoostPercent, int SwingBrakePercent = AppSettings.DefaultSwingBrakePercent,
    RectangleF? WristPictureShown = null, // the wrist layout editor's menu picture in mid-glide (null = at rest)
    bool SwingFromCenter = false, bool FreezeTrackers = AppSettings.DefaultFreezeTrackers, bool SwingKick = false, bool SwingKickNoFeet = false);

/// <summary>The six numbers of the Reset Offset slot the Advanced page edits: X, height and Z in cm, yaw, pitch and roll in whole degrees.</summary>
internal readonly record struct ResetOffsetValues(int X, int Height, int Z, int Yaw, int Pitch, int Roll);

/// <summary>
/// An item being dragged in the wrist menu editor: its key, the grid cell it came from (-1 = the list), where the pointer is in panel
/// coordinates, and whether it moved far enough to count as a drag (a press that never does is a tap). From is the left cell of a wide button.
/// </summary>
internal readonly record struct WristDragState(string Key, int From, Point Pointer, bool Active);

/// <summary>Where a dragged item would land: the grid cell (-1 = off the grid) and whether it spans that cell and the one to its right.</summary>
internal readonly record struct WristDropTarget(int Cell, bool Wide);

internal readonly record struct DashboardPointerFrame(Point? Position, Rectangle HoverBounds, byte HoverOpacity, PanelBob Bob = default);
