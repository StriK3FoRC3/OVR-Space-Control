// Main window: fields, constructor, tray, settings state, desktop hover and the per-frame Tick.
using System.Numerics;

internal sealed partial class MainWindow : Form
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 10 };
    private readonly AimGesture gesture = new();
    private bool routingDrag;
    private bool keepSpaceDragActive;
    private bool BackgroundDragEnabled => keepSpaceDragActive && mode is TeleportMode.Normal or TeleportMode.Circle or TeleportMode.Sweep;
    private readonly DashboardPanel panel = new();
    private readonly PictureBox screen = new() { SizeMode = PictureBoxSizeMode.StretchImage, Cursor = Cursors.Hand };
    private readonly SettingsFile? settingsFile;
    private long? saveSettingsAt;
    private Point? windowPosition;
    private string? settingsError;
    private bool teleportEnabled = true, closing, dashboardAvailable, dashboardDirty;
    private bool autoConnect, connecting;
    private long nextConnectAttempt;
    private TeleportMode mode;
    private CircleControls settings = CircleControls.Default;
    private int gravity3D, spaceDragGravity, ceilingCm = 300;
    private DragPivot rotationPivot = DragPivot.Headset;
    private Vector3 dragTranslationRemainder;
    private bool spaceDragRotate;
    private float dragHeading, dragYawVelocity;
    private Vector3 dragYawPivot;
    private bool spaceDragLockHeight, ceilingBounce, spaceDragFalling;
    private float verticalSpeed;
    private int spaceDragResistance = 100, flightResistance = 80, flightGravity;
    private Vector3 dragVelocity;
    private long gravityTick, ceilingPreviewUntil;
    private decimal turnStrength;
    private int turnDragSteps = 4;
    private int floorOffsetCm = 70, spaceDragFloorOffsetCm = 70, spaceDragCeilingCm = 300;
    private bool spaceDragFloorBounce, spaceDragCeilingBounce;
    private int ceilingPreviewCm;
    private readonly List<DragWall> walls = new(4);
    private bool placingWalls, showDragGrids;
    private bool showRegularDragCeiling;
    private long wallFadeUntil;
    private bool IsDragMode => mode is TeleportMode.SpaceDrag or TeleportMode.ControllerTurn or TeleportMode.Fly;
    private bool RegularDragSettings => mode == TeleportMode.SpaceDrag;
    private decimal flySpeed = 2m, flyTopSpeed = 5m, flyAcceleration;
    private DragPivot flyDirection = DragPivot.RightController;
    private long flyStarted, flySample, hoverTick;
    private float hoverPhase;
    private bool idleHoverBobbing, spaceDragBobbing, drag3DBobbing;
    private int hoverBobbingIntensity = 10, spaceDragBobbingIntensity = 10, drag3DBobbingIntensity = 10;
    private ref bool BobbingForMode => ref (mode == TeleportMode.Fly ? ref idleHoverBobbing : ref (mode == TeleportMode.ControllerTurn ? ref drag3DBobbing : ref spaceDragBobbing));
    private ref int BobbingIntensityForMode => ref (mode == TeleportMode.Fly ? ref hoverBobbingIntensity : ref (mode == TeleportMode.ControllerTurn ? ref drag3DBobbingIntensity : ref spaceDragBobbingIntensity));
    private Matrix34 bobPose;
    private long bobSample, bobStillSince;
    private decimal flyBoostSpeed = 5m;
    private float flyClimb, flyNormalSpeed, flySpeedNow, flyBoostGoal;
    private bool flyBoostHeld;
    private Quaternion? flyTiltStart;
    private float flyHeading;
    private Vector3 flyForward;
    private bool flyTurnTracked, directFlight;
    private bool flight3D;
    private Vector3 planeForwardAtNeutral;
    private bool driverSetupAttempted;
    private Vector3 flyNeutralForward;
    private float flyTurnRate, flyEntrySpeed;
    private int flyRotationSmoothing, flyPitchOffset = -15, flyYawOffset = -5;
    private int spaceDragBrakeStrength = 100, spaceDrag3DBrakeStrength = 100;
    private ref int BrakeStrengthForMode =>
        ref (mode == TeleportMode.ControllerTurn || mode == TeleportMode.Custom && editorDrag3D
            ? ref spaceDrag3DBrakeStrength : ref spaceDragBrakeStrength);
    private Vector3 previousMomentum, flightResumeVelocity;
    private float flightResumeWeight;
    private int flightDirectionLineCm = 20;
    private bool floorBounce;
    private bool resistanceLocked = true;
    private int spinResistance = 100;
    private int glideResistance = 100;
    private DragControls dragSettings = DragControls.Default;
    private (CalibrationSnapshot Anchor, Vector3 Movement, long Started, int DurationMs)? normalTransition;
    private bool normalTeleported;
    private TurnControls turnSettings = TurnControls.Default;
    private long lastTurnTick, nextOffsetSample;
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
    // The hidden Experimental page (opened by clicking the app icon; a sub page of Settings, never saved as open) and Australian mode:
    // the SteamVR driver turns the tracked space upside down so the user stands on a ceiling plane (see UpdateAustralian). While it is on the
    // mode is Space Drag; the mode chosen before is kept in australianPreviousMode and selected again when it goes off.
    private bool experimentalOpen, australianMode, australianInWrist, australianInvertLeftRight = true;
    private int stickAxes; // how many thumbstick axes the driver has seen (refreshed each tick by UpdateStickInvert), shown on the Experimental page
    private int australianCeilingCm = AppSettings.DefaultAustralianCeilingCm, australianGravity = AppSettings.DefaultAustralianGravity;
    private int australianFlipMs = AppSettings.DefaultAustralianFlipMs, australianGravityDelayMs = AppSettings.DefaultAustralianGravityDelayMs;
    private TeleportMode? australianPreviousMode;
    private readonly AustralianFlipper australian = new();
    private readonly Func<(Matrix34 Origin, Vector3 Head, float Heading, float Offset)?> australianStart;
    private bool australianNoticeShown;
    // Turning Australian mode off: after the gravity delay the user falls down to the real floor with Australian's gravity (see UpdateAustralian).
    private bool australianReturning;
    private long australianReturnTick;
    private float australianReturnSpeed;
    private bool? driverReadyForTests;
    // Wrist menu: which hand wears it, its width, and where it sits relative to each controller.
    private WristMenuHand wristMenuHand;
    private int wristMenuSizePercent = 70, wristMenuTransparency = 50, wristMenuHideAngle = 20;
    // Hide-at-angle fade (1 = fully shown), the "solid when pointed at" option and which modes the menu shows.
    private float wristFade = 1;
    private long wristFadeTick;
    private bool wristOutlineAlways = true, wristButtonBackground = true;
    private int wristMenuPointedVisibility = WristMenu.MaxPointedVisibility;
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
    private readonly SmoothScroll wristScroll = new(), pointScroll = new();
    private float pointOffsetSeen;
    private WristLayout wristLayout = WristLayout.All;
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
    private (TeleportMode? Mode, string Layout, int Accent, string? Pattern, bool OutlineOverlay, WristToggleState Toggles, bool Background)? wristImageKey;
    /// <summary>Shown as the status while the SteamVR dashboard is open and the pointer hand is at the wrist menu.</summary>
    private string? wristStatus;
    private OpenVr? wristImageOwner;
    private bool centerColorPickerOpen, colorDragInVr;
    // "Discard changes?" is asked on the accent picker or the point editor; the reset of the wrist settings is confirmed first.
    private bool discardPrompt, wristResetConfirm;
    // State when the accent picker / point editor opened, restored by Cancel; pointsChanged tells whether the pattern was edited since.
    private (int Color, int Transparency, int Size, bool Scale)? colorSnapshot;
    private SavedPattern? pointSnapshot;
    private bool pointsChanged;
    private int colorDragChannel = -1;
    private int playSpaceCenterColor = InterfaceStyle.DefaultAccentRgb;
    private int playSpaceCenterTransparency = 60;
    private int playSpaceCenterSize = 100;
    private bool scalePlaySpaceCenterWithDistance = true;
    private CustomPlayback? customPlayback;
    private DashboardAction repeatedStep;
    private bool repeatingInVr;
    private long repeatAt, desktopBindingsNoticeUntil;
    private (CalibrationSnapshot Anchor, Vector3 Previous, Vector3 Movement, long At)? drag;
    private readonly RotationDriver rotationDriver = new();
    private string connectionStatus = "Waiting for SteamVR.";
    private string ready = "Waiting for SteamVR.";
    private string status = "Waiting for SteamVR.";

    public MainWindow(bool connectOnShow = true)
    {
        australianStart = AustralianStart;
        if (connectOnShow)
        {
            settingsFile = SettingsFile.ForAppFolder();
            try
            {
                var saved = settingsFile.Load();
                driverSetupAttempted = saved.DriverSetupAttempted;
                mode = saved.Mode;
                teleportEnabled = saved.Enabled;
                settings = saved.Circle;
                sweepSettings = saved.Sweep;
                gravity3D = Math.Clamp(saved.Gravity3D ?? 0, -100, 100);
                spaceDragResistance = Math.Clamp(saved.SpaceDragResistance, 0, 100);
                spaceDragGravity = Math.Clamp(saved.SpaceDragGravity, -100, 100);
                flightGravity = Math.Clamp(saved.FlightGravity ?? spaceDragGravity, -100, 100);
                flightResistance = Math.Clamp(saved.FlightResistance ?? spaceDragResistance, 0, 100);
                flySpeed = Math.Clamp(saved.FlySpeed, .25m, 30m);
                flyTopSpeed = saved.FlyTopSpeed > 0 && saved.FlyTopSpeedEnabled != false
                    ? Math.Clamp(saved.FlyTopSpeed, flySpeed, 100m) : 0m;
                flyRotationSmoothing = Math.Clamp(saved.FlyRotationSmoothing, 0, 100);
                flyPitchOffset = Math.Clamp(saved.FlyPitchOffset, -FlightSteering.MaxOffset, FlightSteering.MaxOffset);
                flyYawOffset = Math.Clamp(saved.FlyYawOffset, -FlightSteering.MaxOffset, FlightSteering.MaxOffset);
                flightDirectionLineCm = Math.Clamp(saved.FlightDirectionLineCm ?? (saved.ShowFlightDirectionLine ? 40 : 0), 0, 200);
                spaceDragBrakeStrength = Math.Clamp(saved.SpaceDragBrakeStrength ?? saved.BrakeStrength ?? 100, 0, 100);
                spaceDrag3DBrakeStrength = Math.Clamp(saved.SpaceDrag3DBrakeStrength ?? saved.BrakeStrength ?? 100, 0, 100);
                directFlight = saved.DirectFlight;
                flight3D = saved.Flight3D;
                idleHoverBobbing = saved.IdleHoverBobbing;
                hoverBobbingIntensity = Math.Clamp(saved.HoverBobbingIntensity, 1, 20);
                spaceDragBobbing = saved.SpaceDragIdleHoverBobbing;
                spaceDragBobbingIntensity = Math.Clamp(saved.SpaceDragHoverBobbingIntensity, 1, 20);
                drag3DBobbing = saved.Drag3DIdleHoverBobbing;
                drag3DBobbingIntensity = Math.Clamp(saved.Drag3DHoverBobbingIntensity, 1, 20);
                flyBoostSpeed = Math.Clamp(saved.FlyBoostSpeed, 0m, 100m);
                flyAcceleration = Math.Clamp(saved.FlyAcceleration, 0m, 30m);
                flyDirection = saved.FlyDirection is >= DragPivot.RightController and <= DragPivot.Headset ? saved.FlyDirection : DragPivot.Headset;
                editorDrag = saved.EditorDrag;
                editorDrag3D = saved.EditorDrag3D;
                spaceDragLockHeight = saved.SpaceDragLockHeight;
                spaceDragRotate = saved.SpaceDragRotate;
                rotationPivot = saved.RotationPivot is >= DragPivot.RightController and < DragPivot.FirstTracker + 63 ? saved.RotationPivot : DragPivot.Headset;
                keepSpaceDragActive = saved.KeepSpaceDragActive;
                ceilingBounce = saved.CeilingBounce;
                ceilingCm = Math.Max(saved.CeilingCm, 50);
                turnStrength = Math.Clamp(saved.TurnStrength, 0m, int.MaxValue / 4m);
                turnDragSteps = Math.Clamp(saved.TurnDragSteps, 1, 400);
                floorOffsetCm = Math.Clamp(saved.FloorOffsetCm, 0, 300);
                floorBounce = saved.FloorBounce;
                spaceDragFloorBounce = saved.SpaceDragFloorBounce;
                spaceDragFloorOffsetCm = Math.Clamp(saved.SpaceDragFloorOffsetCm, 0, 300);
                spaceDragCeilingBounce = saved.SpaceDragCeilingBounce;
                spaceDragCeilingCm = Math.Max(saved.SpaceDragCeilingCm, 50);
                australianMode = saved.AustralianMode;
                australianCeilingCm = Math.Max(saved.AustralianCeilingCm, AppSettings.MinAustralianCeilingCm);
                australianInWrist = saved.ExperimentalAustralianInWrist;
                australianInvertLeftRight = saved.AustralianInvertLeftRight;
                australianGravity = Math.Clamp(saved.AustralianGravity, -100, 100);
                australianFlipMs = Math.Clamp(saved.AustralianFlipMs, 0, AppSettings.MaxAustralianFlipMs);
                australianGravityDelayMs = Math.Clamp(saved.AustralianGravityDelayMs, 0, AppSettings.MaxAustralianGravityDelayMs);
                if (australianMode)
                {
                    australianPreviousMode = saved.Mode;
                    mode = TeleportMode.SpaceDrag;
                }
                resistanceLocked = saved.ResistanceLocked;
                spinResistance = Math.Clamp(resistanceLocked ? saved.GlideResistance : saved.SpinResistance ?? saved.GlideResistance, 0, 100);
                glideResistance = Math.Clamp(saved.GlideResistance, 0, 100);
                dragSettings = saved.Drag;
                turnSettings = saved.Turn;
                startMinimized = saved.StartMinimized;
                windowPosition = saved.WindowPosition;
                closeToTray = saved.CloseToTray;
                minimizeToTray = saved.MinimizeToTray;
                showCoordinates = saved.ShowCoordinates;
        showPlaySpaceCenter = saved.ShowPlaySpaceCenter;
        scalePlaySpaceCenterWithDistance = saved.ScalePlaySpaceCenterWithDistance;
        playSpaceCenterColor = saved.PlaySpaceCenterColor & 0xffffff;
        InterfaceStyle.SetAccent(playSpaceCenterColor);
        playSpaceCenterTransparency = Math.Clamp(saved.PlaySpaceCenterTransparency, 0, 100);
        playSpaceCenterSize = Math.Clamp(saved.PlaySpaceCenterSize, DashboardPanel.MinCenterSize, DashboardPanel.MaxCenterSize);
                lockDragHeight = saved.LockDragHeight;
                wristMenuHand = Enum.IsDefined(saved.WristMenu) ? saved.WristMenu : WristMenuHand.Off;
                ApplyWristSettings(saved);
                if (saved.WristMenuSlots is null) saveSettingsAt = Environment.TickCount64 + 1000; // write the migrated grid
                saveRotation = saved.SaveRotation;
                saveHeight = saved.SaveHeight;
                debugLogging = saved.DebugLogging;
                DebugLog.SetEnabled(debugLogging);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                settingsError = "Could not load settings. Using defaults.";
            }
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
            if (!naming || settingsOpen || mode != TeleportMode.Custom) return;
            e.Handled = true;
            if (e.KeyChar == '\r') Run(() => HandleAction(DashboardAction.FinishName));
            else if (e.KeyChar == '\b') Run(() => HandleAction(DashboardAction.Backspace));
            else if (!char.IsControl(e.KeyChar) && EditingName.Length < 32) { EditingName += e.KeyChar; RefreshPanel(); }
        };
        Text = "OVR Space Control";
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(744, 566);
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
        screen.MouseMove += (_, e) =>
        {
            desktopPointer = e.Location;
            if (colorDragChannel >= 0 && !colorDragInVr)
                Run(() => HandleAction(DashboardPanel.CenterChannelAction(colorDragChannel, DesktopPanelPoint(e.Location).X)));
            if (WristEditorOpen || PointEditorOpen) Run(() => MoveScrollers(false, DesktopPanelPoint(e.Location).Y));
            if (wristDrag is not null) Run(() => MoveWristDrag(false));
            UpdateDesktopHover();
        };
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
        }
        MouseWheel += ScrollPointList;
        screen.MouseWheel += ScrollPointList;
        screen.MouseLeave += (_, _) => { desktopPointer = null; UpdateDesktopHover(); };
        screen.Paint += (_, e) =>
        {
            if (desktopHoverBounds.IsEmpty) return;
            e.Graphics.ScaleTransform(screen.Width / (float)DashboardPanel.Width, screen.Height / (float)DashboardPanel.Height);
            DashboardPanel.DrawHover(e.Graphics, desktopHoverBounds, desktopHoverOpacity);
        };
        screen.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            desktopPointer = e.Location;
            screen.Capture = true;
            Run(() => HandlePointer(DesktopAction(e.Location), down: true, inVr: false));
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
            if (!screen.Capture)
            {
                wristScroll.Cancel(false);
                pointScroll.Cancel(false);
                CancelWristDrag(false);
            }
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
                    saveSettingsAt = Environment.TickCount64;
                    SaveSettings();
                    _ = ChangeDriverRegistration(false, firstLaunch: true);
                }
                RememberWindowPosition();
                if (startMinimized && minimizeToTray) HideToTray();
                if (DebugLog.Enabled) LogSnapshot("App started");
            };
        }
        timer.Tick += (_, _) => Run(Tick);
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
            SaveSettings();
            Disconnect();
        };
    }

    private void RememberWindowPosition()
    {
        if (!autoConnect || !Visible || WindowState != FormWindowState.Normal) return;
        if (windowPosition == Location) return;
        windowPosition = Location;
        saveSettingsAt = Environment.TickCount64 + 250;
    }

    private void HideToTray()
    {
        tray.Visible = true;
        Hide();
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        RememberWindowPosition();
        tray.Visible = false;
    }

    private PanelState State => new(teleportEnabled, mode, settings, settingsError ?? status, vr is not null, dragSettings,
        displayedOffset, turnSettings, new CustomEditorState(recording, editorDrag, lockDragHeight, activePattern?.Points.Length ?? customPoints.Count,
            activePattern?.IntervalMs ?? SavedPattern.DefaultIntervalMs, naming ? EditingName : activePattern?.Name ?? draftName,
            naming, confirmDelete, patternPage, patternNames, selectedPattern, activePattern?.Repeat ?? true, activePattern?.RandomOrder ?? false, saveRotation, headsetPose, saveHeight, activePattern, editPoint < 0 ? -1 : pointScroll.Pixels, editorDrag3D), settingsOpen, showCoordinates, dashboardAvailable, autoLaunch, closeToTray, minimizeToTray, startMinimized, sweepSettings, rotationDriver.Ready, rotationDriver.Registered, rotationDriver.InstallMessage, rotationDriver.Busy, mode == TeleportMode.Fly ? flightResistance : RegularDragSettings ? spaceDragResistance : glideResistance, turnDragSteps, turnStrength, spinResistance, RegularDragSettings ? spaceDragFloorBounce : floorBounce, RegularDragSettings ? spaceDragFloorOffsetCm : floorOffsetCm, resistanceLocked, mode == TeleportMode.Fly ? flightGravity : RegularDragSettings ? spaceDragGravity : gravity3D, spaceDragLockHeight, RegularDragSettings ? spaceDragCeilingBounce : ceilingBounce, RegularDragSettings ? spaceDragCeilingCm : ceilingCm, displayedRotation, connectionStatus, spaceDragRotate, walls.Count, placingWalls, keepSpaceDragActive, showDragGrids, Environment.TickCount64 < desktopBindingsNoticeUntil, rotationPivot, showPlaySpaceCenter, playSpaceCenterColor, centerColorPickerOpen, playSpaceCenterTransparency, playSpaceCenterSize, scalePlaySpaceCenterWithDistance, flySpeed, flyDirection, flyTopSpeed, flyAcceleration, flyRotationSmoothing,
            flyPitchOffset, flyYawOffset, flightDirectionLineCm, directFlight, BobbingForMode, BobbingIntensityForMode, vr?.BindingLabels ?? default, BrakeStrengthForMode, flight3D, wristMenuHand, wristMenuSizePercent, wristSettingsOpen, wristMenuTransparency, wristMenuHideAngle, wristMenuPointedVisibility, wristSlots, flyBoostSpeed, wristColumns, wristLayoutOpen, vr is null ? null : trackerNames, wristRows, WristPatternList, wristScroll.Pixels, wristOutlineAlways, wristButtonBackground,
            debugPageOpen, debugLogging, debugStatus, debugExporting, wristResetConfirm, discardPrompt, WristEditorOpen ? wristDrag : null,
            experimentalOpen, australianMode, australianCeilingCm, australianInWrist, australianGravity, australianFlipMs, australianGravityDelayMs, australianInvertLeftRight, stickAxes);

    private string EditingName
    {
        get => activePattern is null ? draftName : renameName;
        set
        {
            if (activePattern is null) draftName = value;
            else renameName = value;
        }
    }

    private AppSettings CurrentSettings => new()
    {
        DriverSetupAttempted = driverSetupAttempted,
        DebugLogging = debugLogging,
        Mode = australianMode ? australianPreviousMode ?? mode : mode,
        Enabled = teleportEnabled,
        Circle = settings,
        Sweep = sweepSettings,
        Gravity3D = gravity3D,
        SpaceDragResistance = spaceDragResistance,
        SpaceDragGravity = spaceDragGravity,
        FlightGravity = flightGravity,
        FlightResistance = flightResistance,
            SpaceDragBrakeStrength = spaceDragBrakeStrength,
            SpaceDrag3DBrakeStrength = spaceDrag3DBrakeStrength,
            IdleHoverBobbing = idleHoverBobbing, HoverBobbingIntensity = hoverBobbingIntensity, SpaceDragIdleHoverBobbing = spaceDragBobbing, SpaceDragHoverBobbingIntensity = spaceDragBobbingIntensity,
            Drag3DIdleHoverBobbing = drag3DBobbing, Drag3DHoverBobbingIntensity = drag3DBobbingIntensity, FlyBoostSpeed = flyBoostSpeed, DirectFlight = directFlight, Flight3D = flight3D, FlyPitchOffset = flyPitchOffset, FlyYawOffset = flyYawOffset, FlightDirectionLineCm = flightDirectionLineCm,
            FlySpeed = flySpeed, FlyTopSpeed = flyTopSpeed, FlyAcceleration = flyAcceleration, FlyRotationSmoothing = flyRotationSmoothing, FlyDirection = flyDirection, EditorDrag = editorDrag, EditorDrag3D = editorDrag3D,
        KeepSpaceDragActive = keepSpaceDragActive,
        SpaceDragRotate = spaceDragRotate,
        RotationPivot = rotationPivot,
        SpaceDragLockHeight = spaceDragLockHeight,
        CeilingBounce = ceilingBounce,
        CeilingCm = ceilingCm,
        TurnStrength = turnStrength,
        TurnDragSteps = turnDragSteps,
        ResistanceLocked = resistanceLocked,
        FloorOffsetCm = floorOffsetCm,
        FloorBounce = floorBounce,
        SpaceDragFloorBounce = spaceDragFloorBounce,
        SpaceDragFloorOffsetCm = spaceDragFloorOffsetCm,
        SpaceDragCeilingBounce = spaceDragCeilingBounce,
        SpaceDragCeilingCm = spaceDragCeilingCm,
        AustralianMode = australianMode,
        AustralianCeilingCm = australianCeilingCm,
        AustralianGravity = australianGravity,
        AustralianFlipMs = australianFlipMs,
        AustralianGravityDelayMs = australianGravityDelayMs,
        ExperimentalAustralianInWrist = australianInWrist,
        AustralianInvertLeftRight = australianInvertLeftRight,
        SpinResistance = spinResistance,
        GlideResistance = glideResistance,
        Drag = dragSettings,
        Turn = turnSettings,
        StartMinimized = startMinimized,
        WindowPosition = windowPosition,
        CloseToTray = closeToTray,
        MinimizeToTray = minimizeToTray,
        ShowCoordinates = showCoordinates,
            ShowPlaySpaceCenter = showPlaySpaceCenter,
            PlaySpaceCenterColor = playSpaceCenterColor,
            PlaySpaceCenterTransparency = playSpaceCenterTransparency,
            PlaySpaceCenterSize = playSpaceCenterSize,
            ScalePlaySpaceCenterWithDistance = scalePlaySpaceCenterWithDistance,
        LockDragHeight = lockDragHeight,
        WristMenu = wristMenuHand,
        WristMenuSizePercent = wristMenuSizePercent,
        WristMenuTransparency = wristMenuTransparency,
        WristMenuHideAngle = wristMenuHideAngle,
        WristMenuPointedVisibility = wristMenuPointedVisibility,
        WristMenuOutlineAlwaysVisible = wristOutlineAlways,
        WristMenuButtonBackground = wristButtonBackground,
        WristMenuColumns = wristColumns,
        WristMenuRows = wristRows,
        WristMenuSlots = wristSlots,
        WristMenuLeftPose = wristLeftPose is Matrix34 left ? WristMenu.ToArray(left) : null,
        WristMenuRightPose = wristRightPose is Matrix34 right ? WristMenu.ToArray(right) : null,
        SaveRotation = saveRotation,
        SaveHeight = saveHeight,
    };

    private void SaveSettings()
    {
        if (settingsFile is null || saveSettingsAt is null) return;
        try
        {
            settingsFile.Save(CurrentSettings);
            saveSettingsAt = null;
            settingsError = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            settingsError = "Could not save settings. Retrying.";
            DebugLog.ErrorLimited("Could not save settings", exception);
            saveSettingsAt = Environment.TickCount64 + 2000;
        }
    }

    private PointF DesktopPanelPoint(Point position) => new(
        position.X * (float)DashboardPanel.Width / screen.Width,
        position.Y * (float)DashboardPanel.Height / screen.Height);

    private DashboardAction DesktopAction(Point position) => DashboardPanel.HitTest(DesktopPanelPoint(position), State);

    private static byte HoverOpacity(Rectangle bounds, long elapsed) =>
        bounds.IsEmpty ? (byte)0 : (byte)(90 + Math.Min(100, elapsed) * 130 / 100);

    private void UpdateDesktopHover()
    {
        var bounds = desktopPointer is Point point ? DashboardPanel.HitTarget(DesktopPanelPoint(point), State).Bounds : Rectangle.Empty;
        long now = Environment.TickCount64;
        bool changed = bounds != desktopHoverBounds;
        if (changed)
        {
            desktopHoverBounds = bounds;
            desktopHoverStarted = now;
        }
        byte opacity = HoverOpacity(bounds, now - desktopHoverStarted);
        if (!changed && opacity == desktopHoverOpacity) return;
        desktopHoverOpacity = opacity;
        screen.Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        InterfaceStyle.MatchTitleBar(Handle);
    }

    public void SavePanelPreview(string path) => panel.SavePreview(path);

    private void Tick()
    {
        if (autoConnect) rotationDriver.Poll();
        if (autoConnect && Environment.TickCount64 >= nextRuntimeCheck)
        {
            nextRuntimeCheck = Environment.TickCount64 + 1000;
            bool running = SteamVrServerRunning();
            if (runtimeSeen && !running)
            {
                quitRequested = true;
                Close();
                return;
            }
            runtimeSeen |= running;
        }
        AdvanceScrolls();
        UpdateDesktopHover();
        RepeatStep();
        if (Environment.TickCount64 >= saveSettingsAt) SaveSettings();
        if (vr is null || space is null)
        {
            if (autoConnect && !closing && !connecting && runtimeSeen && Environment.TickCount64 >= nextConnectAttempt)
                _ = ConnectAsync();
            return;
        }
        if (vr.QuitRequested())
        {
            quitRequested = true;
            Close();
            return;
        }
        if (DebugLog.Enabled) DebugTick();
        if (vr.RefreshBindingLabels(Environment.TickCount64)) RefreshPanel();
        if (Environment.TickCount64 >= nextTrackerScan)
        {
            // Trackers come and go while the app runs: keep the pivot list and its label current.
            nextTrackerScan = Environment.TickCount64 + 1000;
            var scanned = vr.ConnectedTrackerNames();
            if (!scanned.SequenceEqual(trackerNames))
            {
                trackerNames = scanned;
                RefreshPanel();
            }
        }
        vr.ShowPlaySpaceCenter(showPlaySpaceCenter, playSpaceCenterColor, playSpaceCenterTransparency, playSpaceCenterSize, scalePlaySpaceCenterWithDistance);
        UpdateAustralian();
        UpdateStickInvert();
        if (placingWalls ? vr.DashboardVisible || !IsDragMode : showDragGrids || wallFadeUntil != 0)
        {
            float opacity = placingWalls || showDragGrids ? 1 : Math.Clamp((wallFadeUntil - Environment.TickCount64) / 500f, 0, 1);
            vr.ShowWalls(walls, mode == TeleportMode.Fly ? 0 : opacity);
            if (opacity == 0) wallFadeUntil = 0;
        }
        // The Experimental page's ceiling preview shows in every mode (Flight Mode otherwise has no ceiling).
        bool australianPreview = experimentalOpen && ceilingPreviewUntil != 0;
        if (mode == TeleportMode.Fly && !australianPreview) vr.ShowCeiling(0, 0);
        if (showDragGrids && mode != TeleportMode.Fly)
        {
            // Upside down (Australian mode): the surface you stand on is the ceiling plane, the normal ceiling limit is off.
            int height = AustralianOn ? australianCeilingCm : showRegularDragCeiling ? spaceDragCeilingCm : ceilingCm;
            vr.ShowCeiling(height / 100f, 1);
            vr.ShowFloor(0f);
        }
        else
        {
            vr.ShowFloor(null);
        }
        if ((mode != TeleportMode.Fly || australianPreview) && !showDragGrids && ceilingPreviewUntil != 0)
        {
            long remaining = ceilingPreviewUntil - Environment.TickCount64;
            vr.ShowCeiling(ceilingPreviewCm / 100f, Math.Clamp(remaining / 500f, 0, 1));
            if (remaining <= 0) ceilingPreviewUntil = 0;
        }
        vr.ShowCustomGuide(recording && mode == TeleportMode.Custom && activePattern is null ? customPoints : null, null, clearAimOnly: true);
        UpdateWristMenu(vr, vr.DashboardVisible);
        if (vr.DashboardVisible)
        {
            vr.ReleaseTurn();
            lastTurnTick = Environment.TickCount64;
            CancelAction();
            status = wristStatus ?? (mode == TeleportMode.Custom ? ready : !teleportEnabled ? PausedStatus() : "Close the SteamVR dashboard to use Action.");
            if (dashboardAvailable && (vr.DashboardActive || vr.NameKeyboardOpen))
            {
                for (int i = 0; i < 128 && vr.TryReadDashboardPointer(out var point, out var down, out var name, out bool keyboardClosed); i++)
                {
                    if (keyboardClosed && editingCell.HasValue)
                        FinishPointInput(name);
                    else if (keyboardClosed && naming)
                    {
                        if (name is not null)
                        {
                            EditingName = name;
                            HandleAction(DashboardAction.FinishName);
                        }
                        else naming = false;
                    }
                    vrPointer = point is PointF p && p.X >= 0 && p.X < DashboardPanel.Width &&
                        p.Y >= 0 && p.Y < DashboardPanel.Height ? Point.Truncate(p) : null;
                    if (down is null && colorDragChannel >= 0 && colorDragInVr && vrPointer is Point colorPointer)
                        HandleAction(DashboardPanel.CenterChannelAction(colorDragChannel, colorPointer.X));
                    if (vrPointer is Point scrollPointer) MoveScrollers(true, scrollPointer.Y);
                    if (wristDrag is not null) MoveWristDrag(true);
                    if (point is PointF click && down is bool pressed)
                        HandlePointer(DashboardPanel.HitTest(click, State), pressed, inVr: true);
                }
                RefreshPanel();
                UploadPanel();
            }
            else vrPointer = null;
            return;
        }
        if (vr.NameKeyboardOpen)
        {
            vr.HideNameKeyboard();
            FinishPointInput(null);
            naming = false;
        }
        vrPointer = null;
        wristScroll.Cancel(true);
        pointScroll.Cancel(true);
        CancelWristDrag(true);
        long now = Environment.TickCount64;
        float turnSeconds = Math.Clamp((now - lastTurnTick) / 1000f, 0, .06f);
        lastTurnTick = now;
        bool turnActive = teleportEnabled && normalTeleported && turnSettings.Enabled;
        var (action, resetButton, stick, bound) = vr.ReadControls(turnActive);
        if (DebugLog.Enabled) LogInputs(action, resetButton);
        if (placingWalls && IsDragMode && mode != TeleportMode.Fly)
        {
            UpdateWallPlacement(action.Origin, action.JustPressed);
            return;
        }
        if (resetButton.Held)
        {
            if (resetButton.JustPressed && (action.Held || gesture.InProgress))
            {
                CancelAction();
                ready = status = "Action cancelled.";
            }
            else if (mode == TeleportMode.Custom && activePattern is null && recording)
            {
                if (resetButton.JustPressed) CaptureCustomPoint();
            }
            else if (resetButton.JustPressed) ResetPlaySpace();
            else CancelAction();
            return;
        }
        if (!teleportEnabled && mode != TeleportMode.Custom && !BackgroundDragEnabled)
        {
            status = PausedStatus();
            return;
        }
        if (normalTransition is { } transition)
        {
            if (action.Held || action.Active == 0 || !vr.RawHeadPose().Tracked)
            {
                CancelAction();
                status = ready;
                return;
            }

            float progress = Math.Clamp((now - transition.Started) / (float)transition.DurationMs, 0, 1);
            space.Drag(transition.Anchor, transition.Movement * progress);
            if (progress >= 1)
            {
                normalTransition = null;
                normalTeleported = true;
                ready = status = NormalLandingStatus();
            }
            return;
        }
        if (pattern is not null)
        {
            if (action.Held || action.Active == 0)
            {
                CancelAction();
                status = ready;
            }
            else AdvancePattern(Environment.TickCount64);
            return;
        }
        if (customPlayback is not null)
        {
            if (action.Held || action.Active == 0) { CancelAction(); status = ready; }
            else AdvanceCustom(now);
            return;
        }

        bool circle = mode == TeleportMode.Circle;
        bool sweep = mode == TeleportMode.Sweep;
        bool custom = mode == TeleportMode.Custom;
        bool wasAiming = gesture.InProgress;
        var (origin, release) = gesture.Update(action);
        if (BackgroundDragEnabled)
        {
            if (origin == 0)
            {
                if (routingDrag && drag.HasValue) UpdateDrag(0, false);
                routingDrag = false;
                ApplySpaceDragGravity();
            }
            else if (!release && !routingDrag && !wasAiming)
            {
                var (head, controller) = vr.Poses(origin);
                if (head.Tracked && controller.Tracked)
                    routingDrag = !teleportEnabled || PlaySpace.Aim(head.Matrix, controller.Matrix, circle || sweep) is not { CanTeleport: true };
                if (!routingDrag || BrakeStrengthForMode == 100) spaceDragFalling = false;
            }

            if (routingDrag)
            {
                HideTarget();
                UpdateDrag(origin, release);
                if (release) routingDrag = false;
                return;
            }
            if (!teleportEnabled)
            {
                status = PausedStatus();
                return;
            }
        }
        if (custom)
        {
            if (activePattern is { } saved && !confirmDelete && !naming && editPoint < 0)
            {
                if (release)
                {
                    Vector3? customStart = shownTarget;
                    HideTarget();
                    if (customStart is Vector3 start)
                    {
                        customPlayback = new CustomPlayback(saved, start);
                        AdvanceCustom(now);
                    }
                    else status = "Aim at the floor to place the pattern.";
                }
                else if (origin != 0)
                {
                    var (head, controller) = vr.Poses(origin);
                    var aim = head.Tracked && controller.Tracked ? PlaySpace.Aim(head.Matrix, controller.Matrix, true) : null;
                    vr.Preview(aim, head.Matrix.Position);
                    shownTarget = aim is { CanTeleport: true } valid ? valid.FloorPoint : null;
                    vr.ShowCustomGuide(shownTarget.HasValue ? saved.Points : null, shownTarget);
                    status = shownTarget.HasValue ? "Release to start the pattern." : "Aim at the floor to place the pattern.";
                }
                else { HideTarget(); status = ready; }
            }
            else if (activePattern is null && editorDrag && !naming)
            {
                if (editorDrag3D) UpdateControllerTurn(origin, release);
                else UpdateDrag(origin, release);
            }
            else status = ready;
            return;
        }
        if (mode == TeleportMode.Fly)
        {
            UpdateFly(origin, release, now);
            return;
        }
        if (mode == TeleportMode.SpaceDrag)
        {
            UpdateDrag(origin, release);
            return;
        }
        if (mode == TeleportMode.ControllerTurn)
        {
            UpdateControllerTurn(origin, release);
            return;
        }
        if (origin == 0)
        {
            HideTarget();
            if (turnActive && bound && !action.Held) UpdateSpaceTurn(stick, turnSeconds);
            status = action.Active == 0 ? "Waiting for a controller binding." : ready;
            return;
        }
        if (!release)
        {
            var (head, controller) = vr.Poses(origin);
            AimPreview? aim = head.Tracked && controller.Tracked ? PlaySpace.Aim(head.Matrix, controller.Matrix, circle || sweep) : null;
            vr.Preview(aim, head.Matrix.Position, circle ? settings : null, sweep ? sweepSettings : null);
            shownTarget = aim is { CanTeleport: true } valid ? valid.FloorPoint : null;
            shownHeadPosition = head.Matrix.Position;
            status = shownTarget.HasValue ? (circle || sweep ? "Release to start the pattern." : "Release to teleport.") :
                aim?.FloorPoint is not null ? "Aim farther from your feet." : "Aim down at the tracking floor.";
            return;
        }

        Vector3? previewed = shownTarget;
        HideTarget();
        if (previewed is Vector3 destination)
        {
            var (head, _) = vr.Poses(0);
            if (circle || sweep)
            {
                if (!head.Tracked)
                {
                    ready = status = "Pattern cancelled. Headset tracking was lost.";
                    return;
                }
                var anchor = space.CurrentCalibration();
                pattern = sweep
                    ? new FloorPattern(anchor, destination, shownHeadPosition, sweepSettings)
                    : new FloorPattern(anchor, destination, shownHeadPosition,
                        new CircleSettings((float)settings.Radius, settings.Points, settings.Random,
                            TimeSpan.FromMilliseconds(settings.IntervalMs), settings.SmoothTransition));
                AdvancePattern(Environment.TickCount64);
                return;
            }
            Vector3? movement = head.Tracked ? PlaySpace.ReleaseMovement(head.Matrix, destination) : null;
            if (movement is Vector3 jump)
            {
                if (turnSettings.SmoothTransition)
                {
                    EndSpaceTurn();
                    normalTransition = (space.CurrentCalibration(), jump, Environment.TickCount64, turnSettings.TransitionMs);
                    ready = "Moving to target. Press Action to stop.";
                }
                else
                {
                    space.Jump(jump);
                    normalTeleported = true;
                    ready = NormalLandingStatus();
                }
            }
            else ready = "Teleport cancelled. Tracking was lost or the destination is too close.";
        }
        status = ready;
    }
}
