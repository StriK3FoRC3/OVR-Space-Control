// Main window: fields, constructor, handle creation and the preview hook.
using System.Numerics;

internal sealed partial class MainWindow : Form
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 10 };
    private readonly AimGesture gesture = new();
    private bool routingDrag;
    private bool keepSpaceDragActive;
    private bool BackgroundDragEnabled => KeepSpaceDragActiveNow && mode is TeleportMode.Teleport or TeleportMode.Circle or TeleportMode.Sweep;
    private readonly DashboardPanel panel = new();
    private readonly PictureBox screen = new() { SizeMode = PictureBoxSizeMode.StretchImage, Cursor = Cursors.Hand };
    private SettingsFile? settingsFile;
    private long? saveSettingsAt;
    private Point? windowPosition;
    private string? settingsError;
    private bool teleportEnabled = true, closing, dashboardAvailable, dashboardDirty;
    private bool autoConnect, connecting;
    private long nextConnectAttempt;
    private TeleportMode mode;
    private CircleControls settings = CircleControls.Default;
    private int gravity3D, spaceDragGravity;
    /// <summary>The one ceiling height every mode shares (Space Drag, 3D Space Drag, Australian, Spiderman), in cm.</summary>
    private int ceilingCm = AppSettings.DefaultCeilingCm;
    private DragPivot rotationPivot = DragPivot.Headset;
    private Vector3 dragTranslationRemainder;
    private bool spaceDragRotate;
    private float dragHeading, dragYawVelocity;
    private Vector3 dragYawPivot;
    private bool spaceDragLockHeight, ceilingBounce, spaceDragFalling;
    private float verticalSpeed;
    private int spaceDragResistance = AppSettings.DefaultResistance, flightResistance = 80, flightGravity;
    private Vector3 dragVelocity;
    private long gravityTick, ceilingPreviewUntil;
    private decimal turnStrength;
    private int turnDragSteps = 4;
    private int floorOffsetCm = 70, spaceDragFloorOffsetCm = 70;
    private bool floorOffsetAuto = true, spaceDragFloorOffsetAuto = true;
    private bool spaceDragFloorBounce, spaceDragCeilingBounce;
    private int ceilingPreviewCm;
    /// <summary>The placed walls (at most 4, standing coordinates): one list for Space Drag, 3D Space Drag and Spiderman, saved in settings.json and only removed by the Place walls buttons.</summary>
    private readonly List<DragWall> walls = new(4);
    private bool placingWalls, showDragGrids;
    private long wallFadeUntil;
    private bool IsDragMode => mode is TeleportMode.SpaceDrag or TeleportMode.SpaceDrag3D or TeleportMode.Flight;
    private bool RegularDragSettings => mode == TeleportMode.SpaceDrag;
    private decimal flySpeed = 2m, flyTopSpeed = 5m, flyAcceleration;
    private DragPivot flyDirection = DragPivot.RightController;
    private long flyStarted, flySample, hoverTick;
    private float hoverPhase, bobRunSeconds;
    // Idle bobbing: one switch for every mode and gimmick; one full up and down takes bobbingTimeTenths / 10 seconds.
    private bool idleBobbing;
    private int bobbingIntensity = AppSettings.DefaultBobbingIntensity, bobbingTimeTenths = AppSettings.DefaultBobbingTimeTenths;
    private Matrix34 bobPose;
    private long bobSample, bobStillSince;
    private decimal flyBoostSpeed = AppSettings.DefaultFlyBoostSpeed;
    private float flyClimb, flyNormalSpeed, flySpeedNow, flyBoostGoal;
    private bool flyBoostHeld;
    private Quaternion? flyTiltStart;
    private Quaternion flightStartTurn = Quaternion.Identity;
    private bool flightInDriver, glideActive;
    // What the driver is told to keep doing by itself (see RotationDriver.FlightMotion): the epoch tells it when the app's numbers are new rather than a late repeat.
    private int flightEpoch, flightMotionKind;
    private uint flightPivotIndex;
    private DriverDiagnostics? flightLogPrevious;
    private long flightLogAt;
    private float flyHeading;
    private Vector3 flyForward;
    private bool flyTurnTracked, directFlight;
    private bool flight3D;
    private Vector3 planeForwardAtNeutral;
    private bool driverSetupAttempted;
    private bool settingsLoadFailed, settingsSaveBlocked;
    private Vector3 flyNeutralForward;
    private float flyTurnRate, flyEntrySpeed;
    private int flyRotationSmoothing, flyPitchOffset = -15, flyYawOffset = -5;
    private int spaceDragBrakeStrength = AppSettings.DefaultBrakeStrength, spaceDrag3DBrakeStrength = AppSettings.DefaultBrakeStrength;
    private ref int BrakeStrengthForMode =>
        ref (mode == TeleportMode.SpaceDrag3D || mode == TeleportMode.Custom && editorDrag3D
            ? ref spaceDrag3DBrakeStrength : ref spaceDragBrakeStrength);
    private Vector3 previousMomentum, flightResumeVelocity;
    private float flightResumeWeight;
    private int flightDirectionLineCm = AppSettings.DefaultFlightDirectionLineCm;
    private bool floorBounce;
    private bool resistanceLocked = true;
    private int spinResistance = AppSettings.DefaultResistance;
    private int glideResistance = AppSettings.DefaultResistance;
    private DragControls dragSettings = DragControls.Default;
    private (CalibrationSnapshot Anchor, Vector3 Movement, long Started, int DurationMs)? normalTransition;
    private bool normalTeleported;
    private TurnControls turnSettings = TurnControls.Default;
    private long lastTurnTick, nextOffsetSample;
    private bool dashboardWasVisible, dashboardHovering;
    private long dashboardClosedAt;
    private int turnReasserts = StickLock.ReassertCount; // none pending until the dashboard has closed once
    // The stick block (see StickLock): it ran as a capture last tick, the turn set ran last tick, a capture is waiting for centered sticks, and the sticks read last tick.
    private bool stickCaptured, turnWasActive, stickPending;
    // The driver's stick lock was in use last tick, and why a wanted lock was not usable (logged only on a change).
    private bool driverLockOn;
    private string? driverLockWhy;
    // The last good driver stick values and when they were read (0 = none), see StickLock.HoldStick.
    private Vector2 heldLeftStick, heldRightStick;
    private long heldLeftAt, heldRightAt;
    private float lastTurnStick;
    private bool lastDelivered;
    private long undeliveredSince; // 0 = the sticks were delivered (or the set is off)
    private Vector2 lastWalkStick;
    private Vector3 displayedOffset;
    private Vector3? displayedRotation;
    private PanelState? rendered;
    private Point? vrPointer;
    private DashboardPointerFrame uploadedPointer;
    private Rectangle hoverBounds;
    private long hoverStarted;
    private Point? desktopPointer;
    private Rectangle desktopHoverBounds;
    private long desktopHoverStarted;
    private byte desktopHoverOpacity;
    private OpenVr? vr;
    private PlaySpace? space;
    private Vector3? shownTarget;
    private Vector3 shownHeadPosition;
    private FloorPattern? pattern;
    private SweepControls sweepSettings = SweepControls.Default;
    private PatternLibrary patternLibrary = PatternLibrary.ForAppFolder();
    private readonly List<Vector3> customPoints = [];
    private readonly List<Vector3> customAngles = [];
    private int[] patternIds = [];
    private string[] patternNames = [];
    private int patternPage, selectedPattern = -1;
    private SavedPattern? activePattern;
    private int editPoint = -1;
    private (int Point, int Field)? editingCell;
    private bool cellInTextBox; // the open point cell is the desktop text box (not the SteamVR keyboard)
    private bool patternSavePending; // a pattern setting changed during a stepper hold and is not written yet (SavePendingPattern)
    private readonly TextBox pointInput = new() { Visible = false, TextAlign = HorizontalAlignment.Center, MaxLength = 32 };
    private bool recording, lockDragHeight, naming, confirmDelete;
    private bool editorDrag, editorDrag3D;
    private string? headsetPose;
    private bool saveRotation, saveHeight;
    private string draftName = "", renameName = "";
    private readonly NotifyIcon tray = new();
    private readonly ContextMenuStrip trayMenu = new()
    {
        BackColor = InterfaceStyle.Card,
        ForeColor = InterfaceStyle.Text,
        Padding = new Padding(5),
        ShowImageMargin = false,
        Renderer = new TrayMenuRenderer()
    };
    private long nextRuntimeCheck;
    private bool runtimeSeen, startMinimized, closeToTray, minimizeToTray, autoLaunch, quitRequested;
    private bool settingsOpen, showCoordinates = true, showPlaySpaceCenter;
    // The Gimmicks page (a top tab that is only a view, never saved as open; gimmickIndex is the entry picked in its list) and Australian mode, its first gimmick:
    // the SteamVR driver turns the tracked space upside down so the user stands on a ceiling plane (see UpdateAustralian). While it is on the
    // mode is Space Drag; the mode chosen before is kept in gimmickPreviousMode and selected again when it goes off.
    private bool gimmicksOpen, australianMode, australianInvertLeftRight = true;
    private int gimmickIndex;
    // The Info page (opened by the logo, a view like Settings; never saved) and its picked topic. The very first start (no settings file) opens on it.
    private bool infoOpen;
    private int infoTopic;
    private int stickAxes; // how many thumbstick axes the driver has seen (refreshed each tick by UpdateStickInvert), shown on the Gimmicks page
    private int australianGravity = AppSettings.DefaultAustralianGravity;
    private int australianFlipMs = AppSettings.DefaultAustralianFlipMs, australianGravityDelayMs = AppSettings.DefaultAustralianGravityDelayMs;
    private readonly AustralianFlipper australian = new();
    private readonly Func<(Matrix34 Origin, Vector3 Head, float Heading, float Offset)?> australianStart;
    private bool australianNoticeShown;
    // Turning Australian mode off: after the gravity delay the user falls down to the real floor with Australian's gravity (see UpdateAustralian).
    private bool australianReturning;
    // The fall to the real floor after a gimmick turned off (shared by Australian and Spiderman mode, see StepFloorReturn).
    private long floorReturnTick;
    private float floorReturnSpeed;
    // Spiderman mode (see MainWindow.Spiderman.cs): its flip time and gravity delay, the turn state, and the fall along its wall.
    private List<DragWall> spidermanWalls => walls; // the same shared list
    private bool spidermanMode, placingSpidermanWalls, spidermanNoticeShown, spidermanReturning, flipWritten, spidermanWallWalk = true, placeDragging, pageDragActive;
    private int spidermanFlipMs = AppSettings.DefaultSpidermanFlipMs, spidermanGravityDelayMs = AppSettings.DefaultSpidermanGravityDelayMs;
    private bool spidermanCeilingOff; // Spiderman has no ceiling to stand on (the shared ceilingCm stays)
    private float spidermanWalkSpeed = AppSettings.DefaultSpidermanWalkSpeed;
    private bool spidermanLockSticks = true;
    // Direct Walk (see MainWindow.DirectWalk.cs): its walk speed, turn speed and lock sticks. It has no on-state of its own to save (like the other gimmicks it starts off).
    private bool directWalkMode, directWalkLockSticks = true;
    private float directWalkSpeed = AppSettings.DefaultDirectWalkSpeed;
    private decimal directWalkTurnMultiplier = AppSettings.DefaultDirectWalkTurnMultiplier;
    // Smooth Reset (see MainWindow.SmoothReset.cs): the controller override and the four stepper values (MaxSeconds 0 = no limit).
    private bool smoothResetOnController = AppSettings.DefaultSmoothResetOnController;
    private int smoothResetSpeed = AppSettings.DefaultSmoothResetSpeed, smoothResetAcceleration = AppSettings.DefaultSmoothResetAcceleration, smoothResetSmoothness = AppSettings.DefaultSmoothResetSmoothness, smoothResetMaxSeconds = AppSettings.DefaultSmoothResetMaxSeconds;
    private bool dragGridsWereShown; // last tick's ShowDragGridsNow, to fade Space Drag's boundaries when they stop showing
    private readonly SpidermanFlipper spiderman = new();
    private readonly Func<SpidermanView?> spidermanView;
    private long spidermanWallFadeUntil;
    private bool spidermanWallsShown, australianSurfaceShown;
    private bool spidermanSettled; // on a wall, not turning, no gravity delay pending and standing on it (idle bobbing may run)
    private bool? driverReadyForTests;
    // Wrist menu: which hand wears it, its width, and where it sits relative to each controller.
    private WristMenuHand wristMenuHand;
    private int wristMenuSizePercent = 70, wristMenuTransparency = 50, wristMenuHideAngle = WristMenu.DefaultHideAngle;
    // Hide-at-angle fade (1 = fully shown), the "transparency when pointed at" option and which modes the menu shows.
    private float wristFade = 1;
    private readonly WristPressBob wristBob = new();
    private long wristBobStamp;
    private long wristFadeTick;
    private bool wristOutlineAlways = true, wristButtonBackground = true, wristShowTime, wristShowCoordinates;
    private int wristMenuPointedTransparency = WristMenu.DefaultPointedTransparency;
    private float wristPointedBlend; // 0 = normal opacity, 1 = pointed-at opacity (250 ms between)
    // Wrist menu grid: columns x rows cells, row by row, each an item key (mode, "pattern:file" or "toggle:name") or null for an empty cell.
    private int wristColumns = WristLayout.DefaultColumns, wristRows = WristLayout.DefaultRows;
    private string?[] wristSlots = WristLayout.DefaultSlots();
    // The item being dragged in the wrist menu editor (desktop mouse or VR laser): where the press began, and which pointer holds it.
    private WristDragState? wristDrag;
    private Point wristDragStart;
    private bool wristDragInVr;
    private int wristPaletteCount;
    private readonly int[] wristOutlineSlots = new int[WristLayout.MaxOutlines];
    private string[] patternKeys = [];
    // Pixel scrolling of the wrist item list and the point table (UI state only, never saved).
    private readonly SmoothScroll wristScroll = new(), pointScroll = new(), infoScroll = new();
    // The wrist layout editor's menu picture on its way to its place for a new grid size (UI state only).
    private readonly WristPictureGlide wristGlide = new();
    private int infoScrollTopic = -1;
    private float pointOffsetSeen;
    private WristLayout wristLayout = WristLayout.Default;
    private bool wristSettingsOpen, wristLayoutOpen;
    private (int Columns, int Rows, string?[] Slots)? wristLayoutSnapshot; // the layout when the editor opened: what Cancel restores
    // Connected SteamVR trackers (display names, in pivot order), rescanned about once a second.
    private string[] trackerNames = [];
    private long nextTrackerScan;
    private Matrix34? wristLeftPose, wristRightPose;
    private Matrix34? wristGrabOffset;
    private bool wristGrabByLaser;
    // Joystick resizing in the dashboard (scroll events under the laser): fixed slow speed, any whole percent.
    private const float WristResizePercentPerSecond = 30;
    private float wristSizeExact = 70;
    private int wristResizeDirection;
    private long wristResizeUntil, wristResizeTick;
    private uint wristGrabDevice = uint.MaxValue;
    private bool wristSelectWasHeld = true, wristGrabWasHeld = true, wristFailed;
    private readonly WristAccentGate wristAccentGate = new();
    /// <summary>The wrist panel picture and what is under each lit button, so a pattern step draws only the lit buttons (see WristMenu.RenderLitStep).</summary>
    private readonly WristPanelCache wristPanelCache = new();
    private long wristImageTime;
    private readonly WristRetry wristRetry = new();
    private (TeleportMode? Mode, string Layout, int Accent, string? Pattern, bool OutlineOverlay, WristToggleState Toggles, bool Background, int BobSlot, int LitVersion)? wristImageKey;
    /// <summary>Shown as the status while the SteamVR dashboard is open and the pointer hand is at the wrist menu.</summary>
    private string? wristStatus;
    private OpenVr? wristImageOwner;
    private bool centerColorPickerOpen, colorDragInVr;
    // "Discard changes?" is asked on the accent picker or the point editor; the reset of the wrist settings is confirmed first.
    private bool discardPrompt, wristResetConfirm;
    // State when the accent picker / point editor opened, restored by Cancel; pointsChanged tells whether the pattern was edited since.
    private (int Color, int Color2, int Transparency, int Size, bool Scale)? colorSnapshot;
    private SavedPattern? pointSnapshot;
    private bool pointsChanged;
    private int colorDragChannel = -1;
    private readonly DesktopMoveGate desktopMoveGate = new();
    private int panelRenders;
    private long? moveClockForTest;
    private int playSpaceCenterColor = InterfaceStyle.DefaultAccentRgb;
    /// <summary>The second accent colour (end of the gradient on selected buttons); always a real colour. <see cref="accentColorPick2"/>: the picker's sliders edit it.</summary>
    private int accentColor2 = InterfaceStyle.DefaultAccent2Rgb;
    private bool accentColorPick2;
    private int playSpaceCenterTransparency = 60;
    private int playSpaceCenterSize = 100;
    private bool scalePlaySpaceCenterWithDistance = true;
    private bool animatePatterns = AppSettings.DefaultAnimatePatterns;    private int patternSpeedPercent = PatternSpeed.Default;
    private CustomPlayback? customPlayback;
    private DashboardAction repeatedStep;
    private bool repeatingInVr;
    /// <summary>When the held stepper repeats next (fractional ms: a long hold repeats faster than the frame rate).</summary>
    private double repeatAt;
    private long repeatPressedAt, desktopBindingsNoticeUntil;
    // Triple press on a stepper's value resets it: the stepper (its "-" action) last pressed on, when, and how many presses in a row.
    private DashboardAction lastValueTap;
    private long lastValueTapAt;
    private int valueTaps;
    private (CalibrationSnapshot Anchor, Vector3 Previous, Vector3 Movement, long At)? drag;
    private RotationDriver rotationDriver = new(); // not readonly: the self-tests put a driver on a stand-in channel here (UseDriverForTest)
    private string connectionStatus = "Waiting for SteamVR.";
    private string ready = "Waiting for SteamVR.";
    private string status = "Waiting for SteamVR.";

    /// <summary>Takes every saved setting into the fields (the constructor calls it with the loaded file; the self-tests call it with the settings they want to start from).</summary>
    private void ApplySaved(AppSettings saved)
    {
        driverSetupAttempted = saved.DriverSetupAttempted;
        mode = saved.Mode;
        teleportEnabled = saved.Enabled;
        settings = saved.Circle;
        sweepSettings = saved.Sweep;
        gravity3D = Math.Clamp(saved.SpaceDrag3DGravity ?? 0, -100, 100);
        spaceDragResistance = Math.Clamp(saved.SpaceDragResistance, 0, 100);
        spaceDragGravity = Math.Clamp(saved.SpaceDragGravity, -100, 100);
        flightGravity = Math.Clamp(saved.FlightGravity ?? spaceDragGravity, -100, 100);
        flightResistance = Math.Clamp(saved.FlightResistance ?? spaceDragResistance, 0, 100);
        flySpeed = Math.Max(saved.FlightSpeed, .25m);
        flyTopSpeed = saved.FlightTopSpeed > 0 && saved.FlyTopSpeedEnabled != false
            ? Math.Max(saved.FlightTopSpeed, flySpeed) : 0m;
        flyRotationSmoothing = Math.Clamp(saved.FlightRotationSmoothing, 0, 100);
        flyPitchOffset = Math.Clamp(saved.FlightPitchOffset, -FlightSteering.MaxOffset, FlightSteering.MaxOffset);
        flyYawOffset = Math.Clamp(saved.FlightYawOffset, -FlightSteering.MaxOffset, FlightSteering.MaxOffset);
        flightDirectionLineCm = Math.Clamp(saved.FlightDirectionLineCm ?? (saved.ShowFlightDirectionLine ?? true ? 40 : 0), 0, 200);
        spaceDragBrakeStrength = Math.Clamp(saved.SpaceDragBrakeStrength ?? saved.BrakeStrength ?? AppSettings.DefaultBrakeStrength, 0, 100);
        spaceDrag3DBrakeStrength = Math.Clamp(saved.SpaceDrag3DBrakeStrength ?? saved.BrakeStrength ?? AppSettings.DefaultBrakeStrength, 0, 100);
        directFlight = saved.DirectFlight;
        flight3D = saved.Flight3D;
        idleBobbing = saved.IdleBobbingSaved;
        bobbingIntensity = saved.BobbingIntensitySaved;
        bobbingTimeTenths = saved.BobbingTimeTenthsSaved;
        flyBoostSpeed = Math.Max(saved.FlightBoostSpeed, 0m);
        flyAcceleration = Math.Clamp(saved.FlightAcceleration, 0m, 30m);
        flyDirection = saved.FlightDirection is >= DragPivot.RightController and <= DragPivot.Headset ? saved.FlightDirection : DragPivot.Headset;
        editorDrag = saved.CustomPatternDrag;
        editorDrag3D = saved.CustomPatternDrag3D;
        spaceDragLockHeight = saved.SpaceDragLockHeight;
        spaceDragRotate = saved.SpaceDragRotate;
        rotationPivot = saved.RotationPivot is >= DragPivot.RightController and < DragPivot.FirstTracker + 63 ? saved.RotationPivot : DragPivot.Headset;
        keepSpaceDragActive = saved.KeepSpaceDragActive;
        ceilingBounce = saved.SpaceDrag3DCeilingBounce;
        ceilingCm = saved.SharedCeilingCmSaved;
        spidermanCeilingOff = saved.SpidermanCeilingOffSaved;
        walls.Clear();
        walls.AddRange(SavedWall.ToWalls(saved.Walls));
        turnStrength = Math.Clamp(saved.SpaceDrag3DAcceleration, 0m, AppSettings.MaxTurnStrength);
        turnDragSteps = Math.Clamp(saved.SpaceDrag3DDragSteps, AppSettings.MinTurnDragSteps, AppSettings.MaxTurnDragSteps);
        floorOffsetCm = Math.Clamp(saved.SpaceDrag3DFloorOffsetCm, 0, 300);
        floorOffsetAuto = saved.SpaceDrag3DFloorOffsetAuto;
        floorBounce = saved.SpaceDrag3DFloorBounce;
        spaceDragFloorBounce = saved.SpaceDragFloorBounce;
        spaceDragFloorOffsetCm = Math.Clamp(saved.SpaceDragFloorOffsetCm, 0, 300);
        spaceDragFloorOffsetAuto = saved.SpaceDragFloorOffsetAuto;
        spaceDragCeilingBounce = saved.SpaceDragCeilingBounce;
        australianMode = saved.AustralianMode;
        australianInvertLeftRight = saved.AustralianInvertLeftRight;
        australianGravity = Math.Clamp(saved.AustralianGravity, -100, 100);
        australianFlipMs = Math.Clamp(saved.AustralianFlipMs, 0, AppSettings.MaxAustralianFlipMs);
        australianGravityDelayMs = Math.Clamp(saved.AustralianGravityDelayMs, 0, AppSettings.MaxAustralianGravityDelayMs);
        spidermanFlipMs = Math.Clamp(saved.SpidermanFlipMs, 0, AppSettings.MaxSpidermanFlipMs);
        spidermanGravityDelayMs = Math.Clamp(saved.SpidermanGravityDelayMs, 0, AppSettings.MaxSpidermanGravityDelayMs);
        spidermanWallWalk = saved.SpidermanWallWalk;
        spidermanWalkSpeed = float.IsFinite(saved.SpidermanWalkSpeed) ? Math.Clamp(saved.SpidermanWalkSpeed, AppSettings.MinSpidermanWalkSpeed, AppSettings.MaxWalkSpeed) : AppSettings.DefaultSpidermanWalkSpeed;
        spidermanLockSticks = saved.SpidermanLockSticks;
        directWalkSpeed = float.IsFinite(saved.DirectWalkSpeed) ? Math.Clamp(saved.DirectWalkSpeed, AppSettings.MinDirectWalkSpeed, AppSettings.MaxWalkSpeed) : AppSettings.DefaultDirectWalkSpeed;
        directWalkTurnMultiplier = Math.Clamp(saved.DirectWalkTurnMultiplier, AppSettings.MinDirectWalkTurnMultiplier, AppSettings.MaxDirectWalkTurnMultiplier);
        directWalkLockSticks = saved.DirectWalkLockSticks;
        smoothResetOnController = saved.SmoothResetOnController;
        smoothResetSpeed = Math.Clamp(saved.SmoothResetSpeed, AppSettings.MinSmoothResetSpeed, AppSettings.MaxSmoothResetSpeed);
        smoothResetAcceleration = Math.Clamp(saved.SmoothResetAcceleration, AppSettings.MinSmoothResetAcceleration, AppSettings.MaxSmoothResetAcceleration);
        smoothResetSmoothness = Math.Clamp(saved.SmoothResetSmoothness, 0, 100);
        smoothResetMaxSeconds = saved.SmoothResetMaxSeconds <= 0 ? 0 : Math.Clamp(saved.SmoothResetMaxSeconds, AppSettings.MinSmoothResetMaxSeconds, AppSettings.MaxSmoothResetMaxSeconds);
        snapRollPivot = saved.SnapRollPivot is >= DragPivot.RightController and < DragPivot.FirstTracker + 63 ? saved.SnapRollPivot : DragPivot.Headset;
        snapRollDirection = Enum.IsDefined(saved.SnapRollDirection) ? saved.SnapRollDirection : SnapRollDirection.ForwardBack;
        snapRollInstant = saved.SnapRollInstant;
        snapRollAbsolute = saved.SnapRollAbsolute;
        snapRollOffsetCm = ClampSnapRollOffset(saved.SnapRollOffsetCm);
        snapRollMs = Math.Clamp(saved.SnapRollMs, AppSettings.MinSnapRollMs, AppSettings.MaxSnapRollMs);
        snapRollDelayMs = Math.Clamp(saved.SnapRollDelayMs, 0, AppSettings.MaxSnapRollDelayMs);
        LoadResetOffset(saved);
        LoadRubberBand(saved);
        LoadFreeze(saved);
        LoadSwing(saved);
        if (australianMode)
        {
            gimmickPreviousMode = saved.Mode;
            mode = TeleportMode.SpaceDrag;
        }
        resistanceLocked = saved.SpaceDrag3DResistanceLocked;
        spinResistance = Math.Clamp(resistanceLocked ? saved.SpaceDrag3DResistance : saved.SpaceDrag3DTurnResistance ?? saved.SpaceDrag3DResistance, 0, 100);
        glideResistance = Math.Clamp(saved.SpaceDrag3DResistance, 0, 100);
        dragSettings = saved.SpaceDrag;
        turnSettings = saved.SpaceTurn;
        startMinimized = saved.StartMinimized;
        windowPosition = saved.WindowPosition;
        closeToTray = saved.CloseToTray;
        minimizeToTray = saved.MinimizeToTray;
        showCoordinates = saved.ShowCoordinates;
        showPlaySpaceCenter = saved.ShowPlaySpaceCenter;
        scalePlaySpaceCenterWithDistance = saved.ScalePlaySpaceCenterWithDistance;
        animatePatterns = saved.AnimatePatterns;
        bobInDriver = saved.BobInDriver;
        patternSpeedPercent = PatternSpeed.Snap(saved.PatternSpeedPercent);
        playSpaceCenterColor = saved.AccentColor1 & 0xffffff;
        accentColor2 = saved.ResolvedAccentColor2();
        InterfaceStyle.SetAccent(playSpaceCenterColor, accentColor2);
        playSpaceCenterTransparency = Math.Clamp(saved.PlaySpaceCenterTransparency, 0, 100);
        playSpaceCenterSize = Math.Clamp(saved.PlaySpaceCenterSize, DashboardPanel.MinCenterSize, DashboardPanel.MaxCenterSize);
        lockDragHeight = saved.CustomPatternLockHeight;
        wristMenuHand = Enum.IsDefined(saved.WristMenu) ? saved.WristMenu : WristMenuHand.Off;
        ApplyWristSettings(saved);
        if (saved.WristMenuSlots is null) saveSettingsAt = AppClock.Ms + 1000; // write the migrated grid
        saveRotation = saved.CustomPatternSaveRotation;
        saveHeight = saved.CustomPatternSaveHeight;
        debugLogging = saved.DebugLogging;
        DebugLog.SetEnabled(debugLogging);
    }

    public MainWindow(bool connectOnShow = true)
    {
        australianStart = AustralianStart;
        spidermanView = SpidermanViewNow;
        if (connectOnShow)
        {
            settingsFile = SettingsFile.ForAppFolder();
            ApplyFirstStart(settingsFile.FilePath);
            LoadSettingsAtStart(settingsFile);
        }
        try { RefreshPatterns(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            ready = status = "Could not read saved patterns.";
            DebugLog.Error("Could not read saved patterns", ex);
        }
        KeyPreview = true;
        KeyPress += (_, e) =>
        {
            if (hexTyping)
            {
                // Hex typing owns the keys (the pattern name never types at the same time).
                e.Handled = true;
                Run(() => HexKey(e.KeyChar));
                return;
            }
            if (!naming || settingsOpen || infoOpen || GimmicksViewOpen || mode != TeleportMode.Custom) return;
            e.Handled = true;
            if (e.KeyChar == '\r') Run(() => HandleAction(DashboardAction.FinishName));
            else if (e.KeyChar == '\b') Run(() => HandleAction(DashboardAction.Backspace));
            else if (!char.IsControl(e.KeyChar) && EditingName.Length < 32) { EditingName += e.KeyChar; RefreshPanel(); }
        };
        Text = "OVR Space Control";
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(822, 566);
        BackColor = InterfaceStyle.Background;
        using var iconStream = typeof(MainWindow).Assembly.GetManifestResourceStream("AppIcon.ico")!;
        Icon = new Icon(iconStream);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        if (windowPosition is Point savedPosition)
        {
            StartPosition = FormStartPosition.Manual;
            Rectangle area = Screen.FromRectangle(new Rectangle(savedPosition, Size)).WorkingArea;
            Location = new Point(
                Math.Clamp(savedPosition.X, area.Left, Math.Max(area.Left, area.Right - Width)),
                Math.Clamp(savedPosition.Y, area.Top, Math.Max(area.Top, area.Bottom - Height)));
        }

        screen.Controls.Add(pointInput);
        pointInput.KeyDown += (_, e) =>
        {
            if (e.KeyCode is not (Keys.Enter or Keys.Escape)) return;
            e.SuppressKeyPress = true;
            Run(() => FinishPointInput(e.KeyCode == Keys.Enter ? pointInput.Text : null));
        };
        pointInput.Leave += (_, _) =>
        {
            if (pointInput.Visible) Run(() => FinishPointInput(pointInput.Text));
        };

        screen.Dock = DockStyle.Fill;
        screen.Image = panel.Frame;
        screen.MouseMove += (_, e) => DesktopMouseMove(e.Location);
        void ScrollPointList(object? sender, MouseEventArgs e)
        {
            if (e is HandledMouseEventArgs { Handled: true }) return;
            Point location = screen.PointToClient(Cursor.Position);
            if (!screen.ClientRectangle.Contains(location)) return;
            var panelPoint = DesktopPanelPoint(location);
            // Mouse wheel on the wrist item list or the point table: a glide of one and a half rows per notch.
            if (WristEditorOpen)
            {
                if (e is HandledMouseEventArgs wheel) wheel.Handled = true;
                Run(() => wristScroll.Wheel(e.Delta, WristScrollMax));
            }
            else if (PointEditorOpen && panelPoint.X >= DashboardPanel.PointListBounds.Left)
            {
                if (e is HandledMouseEventArgs wheel) wheel.Handled = true;
                Run(() => pointScroll.Wheel(e.Delta, PointScrollMax));
            }
            else if (InfoScrollOpen)
            {
                if (e is HandledMouseEventArgs wheel) wheel.Handled = true;
                Run(() => infoScroll.Wheel(e.Delta, InfoScrollMax));
            }
        }
        MouseWheel += ScrollPointList;
        screen.MouseWheel += ScrollPointList;
        screen.MouseLeave += (_, _) => { desktopPointer = null; UpdateDesktopHover(); };
        screen.Paint += (_, e) => PaintScreenOverlay(e.Graphics);
        screen.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            desktopPointer = e.Location;
            screen.Capture = true;
            Run(() => PointerPress(DesktopPanelPoint(e.Location), down: true, inVr: false));
        };
        screen.MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            desktopPointer = e.Location;
            Run(() => HandlePointer(DesktopAction(e.Location), down: false, inVr: false));
            screen.Capture = false;
        };
        screen.MouseCaptureChanged += (_, _) =>
        {
            if (!screen.Capture) CancelDesktopDrags();
            if (!screen.Capture && !repeatingInVr) repeatedStep = DashboardAction.None;
        };
        Controls.Add(screen);
        RefreshPanel();

        if (connectOnShow)
        {
            if (startMinimized) WindowState = FormWindowState.Minimized;
            Shown += (_, _) =>
            {
                autoConnect = true;
                if (!driverSetupAttempted)
                {
                    driverSetupAttempted = true;
                    saveSettingsAt = AppClock.Ms;
                    SaveSettings();
                    _ = ChangeDriverRegistration(false, firstLaunch: true);
                }
                RememberWindowPosition();
                if (startMinimized && minimizeToTray) HideToTray();
                if (DebugLog.Enabled) LogSnapshot("App started");
            };
        }
        timer.Tick += (_, _) => TimerTick();
        timer.Start();
        tray.Text = Text;
        tray.Icon = Icon ?? SystemIcons.Application;
        tray.ContextMenuStrip = trayMenu;
        tray.DoubleClick += (_, _) => RestoreFromTray();
        trayMenu.Items.Add(new ToolStripMenuItem("Open OVR Space Control", null, (_, _) => RestoreFromTray())
        {
            Padding = new Padding(12, 6, 12, 6)
        });
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add(new ToolStripMenuItem("Quit", null, (_, _) => { quitRequested = true; Close(); })
        {
            Padding = new Padding(12, 6, 12, 6), ForeColor = Color.FromArgb(255, 133, 141)
        });
        LocationChanged += (_, _) => RememberWindowPosition();
        Resize += (_, _) =>
        {
            if (autoConnect && minimizeToTray && WindowState == FormWindowState.Minimized) HideToTray();
        };
        FormClosing += (_, e) =>
        {
            if (closeToTray && !quitRequested && e.CloseReason == CloseReason.UserClosing && connectOnShow)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            closing = true;
            StopFramePump();
            SavePendingPattern(force: true);
            SaveSettings();
            Disconnect();
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        InterfaceStyle.MatchTitleBar(Handle);
    }

    public void SavePanelPreview(string path) => panel.SavePreview(path);
}
