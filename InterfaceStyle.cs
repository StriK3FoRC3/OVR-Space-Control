using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

internal static class InterfaceStyle
{
    public static readonly Color Background = Color.FromArgb(17, 17, 17);
    public static readonly Color Card = Color.FromArgb(28, 28, 28);
    public static readonly Color Button = Color.FromArgb(43, 43, 43);
    public static readonly Color Text = Color.FromArgb(255, 255, 255);
    public static readonly Color Muted = Color.FromArgb(163, 163, 163);
    /// <summary>The original purple: default accent for new installs, and the fixed colour of the custom pattern editor.</summary>
    public static readonly Color Purple = Color.FromArgb(114, 0, 211);
    public const int DefaultAccentRgb = 0x6E00FF;
    /// <summary>The user's accent colour (settings "Accent color"): outlines, selected buttons, pointer rings. Never carries transparency.</summary>
    public static Color Accent { get; private set; } = Purple;
    /// <summary>Lighter accent for the pointer ring.</summary>
    public static Color PointerAccent { get; private set; } = Blend(Purple, Color.White, .5f);
    /// <summary>Subtle accent tint over the dark surface (menu hover).</summary>
    public static Color AccentDim { get; private set; } = Blend(Card, Purple, .3f);
    /// <summary>Black or white, whichever reads better on a surface filled with the accent.</summary>
    public static Color AccentText { get; private set; } = Color.White;
    /// <summary>Raised on every accent change; cached textures compare it to know when to re-render.</summary>
    public static int AccentVersion { get; private set; }
    public static readonly Color PointerRed = Color.FromArgb(255, 65, 76);
    public static readonly string LogoPath = Path.Combine(AppContext.BaseDirectory, "SteamVR", "dashboard-icon.png");

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, in int value, int size);

    public static void MatchTitleBar(nint window)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10)) return;
        const int useImmersiveDarkMode = 20;
        DwmSetWindowAttribute(window, useImmersiveDarkMode, 1, sizeof(int));
    }

    public static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float diameter = radius * 2;
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Color Blend(Color from, Color to, float amount) => Color.FromArgb(
        (int)MathF.Round(from.R + (to.R - from.R) * amount), (int)MathF.Round(from.G + (to.G - from.G) * amount),
        (int)MathF.Round(from.B + (to.B - from.B) * amount));

    public static float Luminance(Color color) => (.299f * color.R + .587f * color.G + .114f * color.B) / 255f;

    /// <summary>
    /// Applies the chosen accent (RGB). Near-black picks are lifted until they show on the dark UI.
    /// Returns true when the accent changed.
    /// </summary>
    public static bool SetAccent(int rgb)
    {
        var chosen = Color.FromArgb(0xff, (rgb >> 16) & 0xff, (rgb >> 8) & 0xff, rgb & 0xff);
        var accent = chosen;
        for (int step = 1; step <= 10 && Luminance(accent) < .16f; step++) accent = Blend(chosen, Color.White, step * .05f);
        if (accent == Accent) return false;
        Accent = accent;
        PointerAccent = Blend(accent, Color.White, .5f);
        AccentDim = Blend(Card, accent, .3f);
        AccentText = Luminance(accent) > .55f ? Color.Black : Color.White;
        AccentVersion++;
        return true;
    }

    public static void FillRounded(Graphics graphics, RectangleF bounds, float radius, Color color)
    {
        using var path = Rounded(bounds, radius);
        using var brush = new SolidBrush(color);
        graphics.FillPath(brush, path);
    }


}

internal sealed class TrayMenuRenderer() : ToolStripProfessionalRenderer(new TrayMenuColors())
{
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected && !e.Item.Pressed) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        InterfaceStyle.FillRounded(e.Graphics, new RectangleF(0, 0, e.Item.Width - 1, e.Item.Height - 1), 5,
            InterfaceStyle.AccentDim);
    }

    private sealed class TrayMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => InterfaceStyle.Card;
        public override Color MenuBorder => Color.FromArgb(66, 61, 72);
        public override Color SeparatorDark => Color.FromArgb(66, 61, 72);
        public override Color SeparatorLight => InterfaceStyle.Card;
    }
}

internal enum TeleportMode { Normal, Circle, SpaceDrag, Custom, Sweep, ControllerTurn, Fly }
internal enum DashboardAction
{
    None, Normal, Circle, SpaceDrag, Custom, Toggle, Reset, RadiusDown, RadiusUp, PointsDown, PointsUp,
    IntervalDown, IntervalUp, Order, MultiplierDown, MultiplierUp, StrengthDown, StrengthUp, TurnDown, TurnUp, ToggleTurn,
    SaveRotation, EditName, FinishName, CustomRecord, CustomDrag, LockHeight, CancelCustom, DeletePattern, ConfirmDelete, PageUp, PageDown, Backspace, CustomIntervalDown, CustomIntervalUp, Settings, Coordinates, SteamStartup, CloseToTray, MinimizeToTray, StartMinimized, CustomRepeat, CustomOrder, UndoPoint, OpenDashboard, Bindings, SaveHeight, Sweep, SweepPointsDown, SweepPointsUp, SweepDirection, RowDistanceDown, RowDistanceUp, ControllerTurn, DriverInstall, ResistanceDown, ResistanceUp, TurnDragDown, TurnDragUp, TurnStrengthDown, TurnStrengthUp, SpinDown, SpinUp, Bounce, FloorOffsetDown, FloorOffsetUp, ResistanceLock, GravityDown, GravityUp, CeilingToggle, CeilingDown, CeilingUp, DragHeightLock, DragRotate, DragWalls, KeepDragActive, ShowDragGrids, PatternTransition, Fly, FlySpeedDown, FlySpeedUp, FlyDirection, FlyTopSpeedDown, FlyTopSpeedUp, FlyAccelerationDown, FlyAccelerationUp, FlySmoothingDown, FlySmoothingUp, FlyPitchDown, FlyPitchUp, FlyYawDown, FlyYawUp, DirectFlight, IdleHoverBobbing, HoverIntensityDown, HoverIntensityUp, BrakeStrengthDown, BrakeStrengthUp, PatternRow = 100, CustomSmooth = 200, EditPoints, DonePoints, AddPoint, PointScroll, PlaySpaceCenter,
    WristTransparencyDown, WristTransparencyUp, WristHideAngleDown, WristHideAngleUp, WristPointedDown, WristPointedUp, BoostSpeedDown, BoostSpeedUp, FlightLineDown, FlightLineUp,
    Experimental, AustralianMode, AustralianCeilingDown, AustralianCeilingUp, AustralianInWrist, AustralianInvertLeftRight, AustralianGravityDown, AustralianGravityUp, AustralianFlipDown, AustralianFlipUp, AustralianDelayDown, AustralianDelayUp, // the hidden Experimental page (opened by the app icon)
    WristResetConfirm, WristResetCancel, CancelColorPicker, CancelPointEdit, DiscardChanges, KeepEditing,
    WristPaletteItem = 2000, // + list index (up to WristMaxItems): an item that is not on the wrist menu; pressing it starts a drag
    WristGridCell = 2100, // + grid cell (row by row, up to WristLayout.MaxItems): an item on the wrist menu; pressing it starts a drag
    WristColumnsDown = 2200, WristColumnsUp, WristRowsDown, WristRowsUp, WristBobbingAll, WristFloorBounceAll, WristCeilingBounceAll, // grid size; global toggles pressed on the wrist menu
    WristLayoutEdit = 250, WristScroll = 251, WristOutlineAlways = 252, WristBackground = 253, WristLayoutCancel = 254,
    RotationPivot = 290, Flight3D, DriverRemove, WristMenu, WristSizeDown, WristSizeUp, WristSettings, WristResetSettings, DebugPage, DebugLogging, DebugExport, PointCell = 3000, PickCenterColor = 400, ScaleCenterWithDistance, CenterColorChannel = 500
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
    CustomEditorState Custom = default, bool SettingsOpen = false, bool ShowCoordinates = true, bool DashboardAvailable = false, bool AutoLaunch = false, bool CloseToTray = false, bool MinimizeToTray = false, bool StartMinimized = false, SweepControls Sweep = default, bool DriverReady = false, bool DriverRegistered = false, string? DriverMessage = null, bool DriverBusy = false, int Resistance = 100, int TurnDragSteps = 4, decimal TurnStrength = 0m, int SpinResistance = 100, bool Bounce = false, int FloorOffsetCm = 70, bool ResistanceLocked = true, int Gravity = 0, bool HeightLocked = false, bool Ceiling = false, int CeilingCm = 300, Vector3? HeadRotation = null, string ConnectionStatus = "Waiting for SteamVR.", bool DragRotate = false, int WallCount = 0, bool PlacingWalls = false, bool KeepDragActive = false, bool ShowDragGrids = false, bool DesktopBindingsNotice = false, DragPivot RotationPivot = DragPivot.Headset, bool ShowPlaySpaceCenter = false, int PlaySpaceCenterColor = InterfaceStyle.DefaultAccentRgb, bool CenterColorPickerOpen = false, int PlaySpaceCenterTransparency = 60, int PlaySpaceCenterSize = 100, bool ScalePlaySpaceCenterWithDistance = true, decimal FlySpeed = 2m, DragPivot FlyDirection = DragPivot.RightController, decimal FlyTopSpeed = 5m, decimal FlyAcceleration = 0m, int FlyRotationSmoothing = 0, int FlyPitchOffset = -15, int FlyYawOffset = -5,
    int FlightDirectionLineCm = 20, bool DirectFlight = false, bool IdleHoverBobbing = false, int HoverBobbingIntensity = 10, ControllerBindingLabels BindingLabels = default, int BrakeStrength = 100, bool Flight3D = false,
    WristMenuHand WristMenu = WristMenuHand.Off, int WristMenuSizePercent = 70, bool WristSettingsOpen = false,
    int WristMenuTransparency = 50, int WristMenuHideAngle = 20, int WristMenuPointedVisibility = WristMenu.MaxPointedVisibility, string?[]? WristSlots = null,
    decimal BoostSpeed = 5m, int WristColumns = WristLayout.DefaultColumns, bool WristLayoutOpen = false, string[]? TrackerNames = null,
    int WristRows = WristLayout.DefaultRows, (string Key, string Name)[]? WristPatterns = null, int WristScroll = 0, bool WristMenuOutlineAlways = true, bool WristMenuBackground = true,
    bool DebugPageOpen = false, bool DebugLogging = false, string? DebugStatus = null, bool DebugExporting = false,
    bool WristResetConfirm = false, bool DiscardPrompt = false, WristDragState? WristDrag = null,
    bool ExperimentalOpen = false, bool AustralianMode = false, int AustralianCeilingCm = AppSettings.DefaultAustralianCeilingCm, bool AustralianInWrist = false,
    int AustralianGravity = AppSettings.DefaultAustralianGravity, int AustralianFlipMs = AppSettings.DefaultAustralianFlipMs, int AustralianGravityDelayMs = AppSettings.DefaultAustralianGravityDelayMs,
    bool AustralianInvertLeftRight = true, int StickAxes = 0);

/// <summary>
/// An item being dragged in the wrist menu editor: its key, the grid cell it came from (-1 = the list), where the pointer is in panel
/// coordinates, and whether it moved far enough to count as a drag (a press that never does is a tap). From is the left cell of a wide button.
/// </summary>
internal readonly record struct WristDragState(string Key, int From, Point Pointer, bool Active);

/// <summary>Where a dragged item would land: the grid cell (-1 = off the grid) and whether it spans that cell and the one to its right.</summary>
internal readonly record struct WristDropTarget(int Cell, bool Wide);

internal readonly record struct DashboardPointerFrame(Point? Position, Rectangle HoverBounds, byte HoverOpacity);

internal sealed class DashboardPanel : IDisposable
{
    public const int Width = 1024, Height = 780;
    private static readonly Rectangle Preferences = new(822, Height - 72, 170, 48);
    private static readonly Rectangle Bindings = new(32, Height - 72, 215, 48);
    // Settings page grid: two equal columns, rows on shared lines, controls flush with each column's right edge.
    private const int SettingsColumnWidth = 434, SettingsRowTop = 300, SettingsRowStep = 66, SettingsRowHeight = 48, SettingsToggleWidth = 92;
    private static Rectangle SettingsRow(int column, int row) =>
        new(column == 0 ? 54 : 526, SettingsRowTop + row * SettingsRowStep, SettingsColumnWidth, SettingsRowHeight);
    private static Rectangle SettingsControl(int column, int row, int width = SettingsToggleWidth)
    {
        var line = SettingsRow(column, row);
        return new(line.Right - width, line.Y, width, line.Height);
    }
    private static readonly (string Label, DashboardAction Action, Rectangle Bounds)[] StartupSettings =
    [
        ("Start with SteamVR", DashboardAction.SteamStartup, SettingsControl(0, 0)),
        ("Close to tray", DashboardAction.CloseToTray, SettingsControl(0, 1)),
        ("Minimize to tray", DashboardAction.MinimizeToTray, SettingsControl(0, 2)),
        ("Start minimized", DashboardAction.StartMinimized, SettingsControl(0, 3))
    ];
    // Same top line as the mode on/off buttons on the other tabs.
    private static readonly Rectangle DriverInstall = new(740, 153, 220, 48);
    private static readonly Rectangle DriverRemove = new(505, 153, 220, 48);
    private static readonly Rectangle WristCustomize = SettingsControl(0, 4, 190);
    // The Debug button sits left of the driver buttons on the same line; its page reuses the Done position and has a toggle and an export button on one row.
    private static readonly Rectangle DebugOpen = new(270, 153, 220, 48);
    private static readonly Rectangle DebugDone = DriverInstall;
    private static readonly Rectangle DebugToggle = new(54, 284, 206, ModeControlHeight);
    private static readonly Rectangle DebugExport = new(286, 284, 206, ModeControlHeight);
    // The app icon in the header opens the hidden Experimental page (no hover, no other hint). That page: a toggle with its info text
    // beside it, and four steppers (same layout as the mode tabs' steppers: label above, "-" value "+", a short hint beside) for Australian mode:
    // ceiling and gravity in the top row, flip time and gravity delay below.
    private static readonly Rectangle Logo = new(34, 19, 66, 66);
    private static readonly Rectangle AustralianToggle = new(54, 226, 206, ModeControlHeight);
    private const int AustralianStepperX = 54, AustralianStepperY = 376, AustralianStepperX2 = 520, AustralianStepperY2 = 476;
    private static readonly Rectangle AustralianMinus = new(AustralianStepperX, AustralianStepperY + 31, 48, ModeControlHeight);
    private static readonly Rectangle AustralianPlus = new(AustralianStepperX + 158, AustralianStepperY + 31, 48, ModeControlHeight);
    private static readonly Rectangle AustralianGravityMinus = new(AustralianStepperX2, AustralianStepperY + 31, 48, ModeControlHeight);
    private static readonly Rectangle AustralianGravityPlus = new(AustralianStepperX2 + 158, AustralianStepperY + 31, 48, ModeControlHeight);
    private static readonly Rectangle AustralianFlipMinus = new(AustralianStepperX, AustralianStepperY2 + 31, 48, ModeControlHeight);
    private static readonly Rectangle AustralianFlipPlus = new(AustralianStepperX + 158, AustralianStepperY2 + 31, 48, ModeControlHeight);
    private static readonly Rectangle AustralianDelayMinus = new(AustralianStepperX2, AustralianStepperY2 + 31, 48, ModeControlHeight);
    private static readonly Rectangle AustralianDelayPlus = new(AustralianStepperX2 + 158, AustralianStepperY2 + 31, 48, ModeControlHeight);
    private static readonly Rectangle AustralianWristToggle = new(54, 606, 330, ModeControlHeight);
    private static readonly Rectangle AustralianInvertToggle = new(54, 286, 206, ModeControlHeight);
    // Wrist menu settings page: same grid as the mode tabs (206-wide columns at 54/286/520/754, label row 298, controls 329).
    private static readonly Rectangle WristDone = DriverInstall;
    private static readonly Rectangle WristMenuToggle = new(54, 329, 206, ModeControlHeight);
    private static readonly Rectangle WristSizeLabel = new(286, 295, 206, 30);
    private static readonly Rectangle WristSizeMinus = new(286, 329, 48, ModeControlHeight);
    private static readonly Rectangle WristSizePlus = new(444, 329, 48, ModeControlHeight);
    private static readonly Rectangle WristReset = DriverRemove;
    private static readonly Rectangle WristLayoutSave = DriverInstall, WristLayoutCancel = DriverRemove;
    private const int WristFirstRowTop = 329, WristSecondRowTop = 421;
    private static Rectangle WristStepperLabel(int x, int top = WristFirstRowTop) => new(x, top - 34, 206, 30);
    private static Rectangle WristStepperMinus(int x, int top = WristFirstRowTop) => new(x, top, 48, ModeControlHeight);
    private static Rectangle WristStepperPlus(int x, int top = WristFirstRowTop) => new(x + 158, top, 48, ModeControlHeight);
    private const int WristTransparencyX = 520, WristHideAngleX = 754, WristPointedX = 54;
    // Second row of the wrist page grid: the visibility stepper and the outline toggle.
    private static readonly Rectangle WristOutlineToggle = new(520, WristSecondRowTop, 206, ModeControlHeight);
    private static readonly Rectangle WristBackgroundToggle = new(754, WristSecondRowTop, 206, ModeControlHeight);
    private static readonly Rectangle WristEditLayout = new(54, 523, 260, ModeControlHeight);
    // Wrist menu layout editor: Columns and Rows steppers on top, a to-scale picture of the menu grid on the left (as big as the area
    // allows, so it grows with the columns and shrinks with them) and the items that are not on the menu on the right, as two columns
    // of cards that look like the wrist buttons (dragged onto the grid, and back).
    private static readonly Rectangle WristColumnsMinus = new(160, 296, 48, ModeControlHeight), WristColumnsPlus = new(312, 296, 48, ModeControlHeight);
    private static readonly Rectangle WristRowsMinus = new(466, 296, 48, ModeControlHeight), WristRowsPlus = new(618, 296, 48, ModeControlHeight);
    /// <summary>The picture of the grid is drawn at the biggest scale that fits this area (never bigger than the real texture).</summary>
    private static readonly Rectangle WristPictureArea = new(54, 350, 626, 262);
    /// <summary>Where the "cells used" note sits at the latest (it follows the picture when that is shorter).</summary>
    private const int WristNoteTop = 626;
    /// <summary>Smallest text in the editor's cards in pixels; longer names are cut off with an ellipsis instead.</summary>
    private const float WristCardMinTextPixels = 9;
    private const int WristCardWidth = 128, WristCardHeight = 75, WristCardGap = 8;
    /// <summary>The scrolling list of items that are not on the menu (two columns of cards); cards are clipped to it (it ends just above the panel bottom).</summary>
    private static readonly Rectangle WristListArea = new(698, 350, 2 * WristCardWidth + WristCardGap, 328);
    /// <summary>Vertical scrollbar right of the list.</summary>
    public static readonly Rectangle WristScrollTrack = new(968, 350, 14, 328);
    /// <summary>Most list cards the editor can address (list index fits the action range).</summary>
    public const int WristMaxItems = 100;
    /// <summary>Card of a list item (index counts across, then down) when the list is scrolled by <paramref name="scroll"/> pixels.</summary>
    internal static Rectangle WristCard(int index, int scroll) => new(WristListArea.X + index % 2 * (WristCardWidth + WristCardGap),
        WristListArea.Y + index / 2 * (WristCardHeight + WristCardGap) - scroll, WristCardWidth, WristCardHeight);
    internal static int WristContentHeight(int items) => items == 0 ? 0 : (items + 1) / 2 * (WristCardHeight + WristCardGap) - WristCardGap;
    /// <summary>Largest scroll offset in pixels (0 when every row fits).</summary>
    internal static int WristScrollMax(int items) => Math.Max(0, WristContentHeight(items) - WristListArea.Height);
    internal static int WristScrollFor(PanelState state, int items) => Math.Clamp(state.WristScroll, 0, WristScrollMax(items));
    /// <summary>Number of rows in the editor's list for this state: every item that is not on the menu.</summary>
    internal static int WristItemCount(PanelState state) => WristPalette(state).Count;
    /// <summary>Scroll thumb inside <see cref="WristScrollTrack"/>: proportional to the visible share of the list.</summary>
    public static Rectangle WristScrollThumb(int scroll, int items)
    {
        var track = WristScrollTrack;
        int max = WristScrollMax(items);
        int height = Math.Clamp(track.Height * WristListArea.Height / Math.Max(1, WristContentHeight(items)), 30, track.Height);
        int offset = max == 0 ? 0 : (int)Math.Round(scroll * (track.Height - height) / (double)max);
        return new(track.X + 2, track.Y + offset, track.Width - 4, height);
    }
    public static Rectangle WristListBounds => WristListArea;
    internal static int WristColumnsOf(PanelState state) => Math.Clamp(state.WristColumns, WristLayout.MinColumns, WristLayout.MaxColumns);
    internal static int WristRowsOf(PanelState state) => Math.Clamp(state.WristRows, WristLayout.MinRows, WristLayout.MaxRows);
    /// <summary>The grid cells of this state (columns x rows keys, null = empty); without saved slots, the default menu.</summary>
    internal static string?[] WristSlots(PanelState state)
    {
        int columns = WristColumnsOf(state), rows = WristRowsOf(state);
        return WristLayout.Normalize(state.WristSlots ?? WristLayout.Resize(WristLayout.DefaultSlots(), WristLayout.DefaultColumns, WristLayout.DefaultRows, columns, rows),
            columns, rows, state.WristPatterns, state.AustralianInWrist);
    }
    internal static List<WristEntry> WristPalette(PanelState state) => WristLayout.Palette(WristSlots(state), state.WristPatterns, state.AustralianInWrist);
    /// <summary>The picture is never drawn bigger than this (the default 4 x 2 grid just fills its area), so a few columns do not blow it up.</summary>
    private const float WristPictureMaxScale = .65f;
    /// <summary>
    /// Picture pixels per texture pixel: as big as fits the area in both directions, keeping the cell shape. So the picture gets wider
    /// with every column until it fills the area, and narrower again when columns go.
    /// </summary>
    internal static float WristPictureScale(int columns, int rows) => Math.Min(WristPictureMaxScale, Math.Min(
        WristPictureArea.Width / (float)WristLayout.TextureWidthFor(columns), WristPictureArea.Height / (float)WristLayout.TextureHeightFor(rows)));
    /// <summary>The picture of the whole menu grid, to scale (every button keeps its size, so it grows with the grid).</summary>
    internal static Rectangle WristPicture(int columns, int rows)
    {
        float scale = WristPictureScale(columns, rows);
        return new(WristPictureArea.X, WristPictureArea.Y, (int)(WristLayout.TextureWidthFor(columns) * scale), (int)(WristLayout.TextureHeightFor(rows) * scale));
    }
    /// <summary>One grid cell in the picture (<paramref name="span"/> 2: that cell and the one to its right, as a wide button).</summary>
    internal static Rectangle WristPictureCell(int cell, int columns, int rows, int span = 1)
    {
        float scale = WristPictureScale(columns, rows);
        var b = WristLayout.CellBounds(cell, columns, span);
        return Rectangle.FromLTRB(WristPictureArea.X + (int)MathF.Round(b.Left * scale), WristPictureArea.Y + (int)MathF.Round(b.Top * scale),
            WristPictureArea.X + (int)MathF.Round(b.Right * scale), WristPictureArea.Y + (int)MathF.Round(b.Bottom * scale));
    }
    /// <summary>1, or 2 for the left cell of a wide button (the cell to its right holds the span marker).</summary>
    internal static int WristSpanAt(string?[] slots, int cell, int columns) =>
        slots[cell] is { } key && !WristLayout.IsSpanMarker(key) && cell + 1 < slots.Length && (cell + 1) % columns != 0 && WristLayout.IsSpanMarker(slots[cell + 1]) ? 2 : 1;
    /// <summary>
    /// Where a point of the panel lands on the grid: on the line between two cells of a row (within a fifth of a cell either side of it)
    /// it is the left one of the two with Wide set; otherwise the cell under it (a little forgiving across the gaps); -1 for anywhere
    /// else (the list, the rest of the page).
    /// </summary>
    internal static WristDropTarget WristDropAt(PointF point, PanelState state)
    {
        int columns = WristColumnsOf(state), rows = WristRowsOf(state);
        for (int cell = 0; cell < columns * rows; cell++)
        {
            if (cell % columns == columns - 1) continue;
            var left = WristPictureCell(cell, columns, rows);
            float edge = (left.Right + WristPictureCell(cell + 1, columns, rows).Left) / 2f;
            if (Math.Abs(point.X - edge) <= left.Width * .2f && point.Y >= left.Top - 2 && point.Y <= left.Bottom + 2) return new(cell, true);
        }
        var at = Point.Truncate(point);
        for (int cell = 0; cell < columns * rows; cell++)
            if (Rectangle.Inflate(WristPictureCell(cell, columns, rows), 2, 2).Contains(at)) return new(cell, false);
        return new(-1, false);
    }
    /// <summary>The grid cell under a point of the panel, or -1.</summary>
    internal static int WristDropCell(PointF point, PanelState state) => WristDropAt(point, state).Cell;
    /// <summary>Set while rendering Settings: DriverRemove currently means "Uninstall", so its hover is drawn red.</summary>
    private static bool uninstallShown;
    /// <summary>Buttons whose hover is red; their label is redrawn in white on top of the red.</summary>
    private static readonly HashSet<Rectangle> destructiveTargets = [];
    // What a destructive button shows (icon and label); redrawn on top of the red hover fill.
    private static readonly Dictionary<Rectangle, Action<Graphics>> destructiveContent = [];
    private static readonly Rectangle Coordinates = SettingsControl(1, 0);
    private static readonly Rectangle FlightLineStepper = SettingsControl(1, 1, 200);
    private static readonly Rectangle FlightLineMinus = new(FlightLineStepper.X, FlightLineStepper.Y, 48, FlightLineStepper.Height);
    private static readonly Rectangle FlightLinePlus = new(FlightLineStepper.Right - 48, FlightLineStepper.Y, 48, FlightLineStepper.Height);
    private static readonly Rectangle PlaySpaceCenter = SettingsControl(1, 2);
    private static readonly Rectangle PickCenterColor = SettingsControl(1, 3, 140);
    private static readonly Rectangle RotationPivot = SettingsControl(1, 4, 180);
    private static Rectangle SettingsSection(int column)
    {
        var first = SettingsRow(column, 0);
        return new(first.X, 244, first.Width, 38);
    }
    // Draws a row label from the column's left edge up to its control, vertically centred on the row.
    private static void SettingsLabel(Graphics g, string label, int column, Rectangle control)
    {
        int left = SettingsRow(column, 0).X;
        Text(g, label, new(left, control.Y + 10, control.X - left - 12, 30), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
    }
    private static readonly Rectangle ScaleCenterWithDistance = new(744, 540, 156, 48);
    private static readonly Rectangle CloseColorPicker = new(744, 612, 156, 48);
    private static readonly Rectangle CancelColorPicker = new(576, 612, 156, 48);
    // Color sliders on top; transparency and size sit lower, below the note that they only affect the center marker / flight line.
    private static Rectangle ColorChannel(int channel) => new(475, 200 + channel * 56 + (channel >= TransparencyChannel ? 60 : 0), 375, 34);
    public const int TransparencyChannel = 3;
    public const int SizeChannel = 4;
    public const int ColorChannelCount = 5;
    public const int MinCenterSize = 25, MaxCenterSize = 200;
    public const int ColorChannelValues = 256;
    internal static DashboardAction CenterChannelAction(int channel, float x)
    {
        var bounds = ColorChannel(channel);
        int max = channel switch
        {
            TransparencyChannel => 100,
            SizeChannel => MaxCenterSize - MinCenterSize,
            _ => 255
        };
        int value = Math.Clamp((int)MathF.Round((x - bounds.Left) * max / (bounds.Width - 1)), 0, max);
        return DashboardAction.CenterColorChannel + channel * ColorChannelValues + value;
    }

    private const int ModeControlHeight = 48;
    /// <summary>One size for all button text, stepper values and control labels; never shrunk to fit.</summary>
    private const int ControlTextSize = 20;
    /// <summary>One size for all grey helper and hint lines.</summary>
    private const int HintTextSize = 17;
    /// <summary>The custom-pattern point table is a dense data grid: headers, cells and row numbers share this size.</summary>
    private const int TableTextSize = 17;
    private const string MinusGlyph = "−";
    private static readonly Rectangle KeepDrag = new(504, 153, 221, ModeControlHeight);
    private static readonly Rectangle Toggle = new(754, 153, 206, ModeControlHeight);
    private static readonly Rectangle Reset = new(754, 205, 206, ModeControlHeight);
    private static readonly Rectangle Order = new(286, 530, 206, ModeControlHeight);
    private static readonly Rectangle TransitionTimeMinus = Minus(520) with { Y = 530 };
    private static readonly Rectangle TransitionTimePlus = Plus(520) with { Y = 530 };
    private static readonly Rectangle Transition = new(754, 530, 206, ModeControlHeight);
    private static readonly Rectangle SweepDirection = new(520, 530, 206, ModeControlHeight);
    private static readonly Rectangle TurnMinus = new(286, 330, 48, ModeControlHeight);
    private static readonly Rectangle TurnPlus = new(444, 330, 48, ModeControlHeight);
    private static readonly Rectangle TurnToggle = new(520, 330, 206, ModeControlHeight);
    private static readonly (string Label, TeleportMode Mode, DashboardAction Action)[] Modes =
    [
        ("Space Drag", TeleportMode.SpaceDrag, DashboardAction.SpaceDrag),
        ("3D Space Drag", TeleportMode.ControllerTurn, DashboardAction.ControllerTurn),
        ("Flight Mode", TeleportMode.Fly, DashboardAction.Fly),
        ("Teleport", TeleportMode.Normal, DashboardAction.Normal)
    ];
    private static readonly (string Label, TeleportMode Mode, DashboardAction Action)[] TeleportModes =
    [
        ("Single Teleport", TeleportMode.Normal, DashboardAction.Normal),
        ("Circle Teleport", TeleportMode.Circle, DashboardAction.Circle),
        ("Sweep Teleport", TeleportMode.Sweep, DashboardAction.Sweep),
        ("Custom Patterns", TeleportMode.Custom, DashboardAction.Custom)
    ];
    internal static bool IsTeleportCategory(TeleportMode mode) =>
        mode is TeleportMode.Normal or TeleportMode.Circle or TeleportMode.Sweep or TeleportMode.Custom;
    public const int PatternsPerPage = 3;
    private static readonly Rectangle DeletePattern = new(754, 270, 206, ModeControlHeight);
    private static readonly Rectangle ConfirmDelete = new(286, 395, 206, ModeControlHeight);
    // Save and Cancel sit side by side at the bottom of the panel (about 27 px of padding under them); Add point sits beside the heading.
    private static readonly Rectangle PointAdd = new(810, 146, 150, ModeControlHeight), PointDone = new(810, 614, 150, ModeControlHeight), PointCancel = new(646, 614, 150, ModeControlHeight);
    private static readonly Rectangle PointHint = new(286, 614, 350, ModeControlHeight);

    private static IEnumerable<(Rectangle Bounds, string Label, DashboardAction Action, bool Selected)> CustomControls(CustomEditorState editor, bool discardPrompt = false)
    {
        if (editor.EditScroll >= 0 && editor.Pattern is { } pattern)
        {
            if (discardPrompt) yield return (PointCancel, "Discard", DashboardAction.DiscardChanges, false);
            yield return discardPrompt ? (PointDone, "Keep editing", DashboardAction.KeepEditing, false) : (PointDone, "Save", DashboardAction.DonePoints, false);
            if (!discardPrompt) yield return (PointCancel, "Cancel", DashboardAction.CancelPointEdit, false);
            if (pattern.Points.Length < MaxPoints && !discardPrompt)
                yield return (PointAdd, "Add point", DashboardAction.AddPoint, false);
            int scroll = Math.Clamp(editor.EditScroll, 0, PointScrollMax(pattern.Points.Length));
            for (int index = 0; index < pattern.Points.Length; index++)
            {
                // Only rows that show inside the table; the rest are neither drawn nor clickable.
                var row = PointCellBounds(index, 0, scroll);
                if (row.Bottom <= PointListArea.Top) continue;
                if (row.Top >= PointListArea.Bottom) break;
                for (int field = 0; field < PointColumns; field++)
                    yield return (PointCellBounds(index, field, scroll), pattern.CellText(index, field),
                        DashboardAction.PointCell + index * PointColumns + field, false);
            }
            yield break;
        }
        if (editor.Selected < 0)
            yield return (new(440, 295, 520, ModeControlHeight), string.IsNullOrEmpty(editor.Name) ? (editor.Naming ? "Type a name" : "Enter name (optional)") : editor.Name,
                DashboardAction.EditName, editor.Naming);
        if (editor.Selected >= 0)
        {
            if (editor.ConfirmDelete)
            {
                yield return (ConfirmDelete, "Delete", DashboardAction.ConfirmDelete, true);
                yield return (new(520, 395, 206, ModeControlHeight), "Cancel", DashboardAction.CancelCustom, false);
            }
            else if (editor.Naming)
            {
                yield return (new(286, 270, 674, ModeControlHeight), string.IsNullOrEmpty(editor.Name) ? "Type a name" : editor.Name,
                    DashboardAction.EditName, true);
                yield return (new(286, 395, 206, ModeControlHeight), "Save", DashboardAction.FinishName, false);
                yield return (new(520, 395, 206, ModeControlHeight), "Cancel", DashboardAction.CancelCustom, false);
            }
            else
            {
                yield return (new(754, 213, 206, ModeControlHeight), "Edit points", DashboardAction.EditPoints, false);
                yield return (new(520, 458, 206, ModeControlHeight), editor.Pattern?.SmoothTransition == true ? "Smooth Transition" : "Teleport",
                    DashboardAction.CustomSmooth, editor.Pattern?.SmoothTransition == true);
                yield return (new(520, 270, 206, ModeControlHeight), "Rename", DashboardAction.EditName, false);
                yield return (DeletePattern, "Delete", DashboardAction.DeletePattern, false);
                yield return (new(520, 395, 206, ModeControlHeight), "Repeat", DashboardAction.CustomRepeat, editor.Repeat);
                yield return (new(754, 395, 206, ModeControlHeight), editor.RandomOrder ? "Random" : "Sequential", DashboardAction.CustomOrder, false);
                yield return (Minus(286), MinusGlyph, DashboardAction.CustomIntervalDown, false);
                yield return (Plus(286), "+", DashboardAction.CustomIntervalUp, false);
            }
            yield break;
        }

        yield return (new(286, 450, 206, ModeControlHeight), "Save rotation", DashboardAction.SaveRotation, editor.SaveRotation);
        yield return (new(520, 450, 206, ModeControlHeight), "Save height", DashboardAction.SaveHeight, editor.SaveHeight);
        if (editor.PointCount > 0)
            yield return (new(754, 450, 206, ModeControlHeight), "Undo last point", DashboardAction.UndoPoint, false);
        yield return (new(286, 365, 206, ModeControlHeight), editor.Recording ? "Finish recording" : "Record", DashboardAction.CustomRecord, editor.Recording);
        yield return (new(520, 365, 206, ModeControlHeight), editor.Drag ? (editor.Drag3D ? "3D Space Drag" : "Space Drag") : "No drag", DashboardAction.CustomDrag, editor.Drag);
        yield return (new(754, 365, 206, ModeControlHeight), "Lock drag height", DashboardAction.LockHeight, editor.LockHeight);
    }

    private static IEnumerable<(Rectangle Bounds, string Label, DashboardAction Action, bool Selected)> SavedControls(CustomEditorState editor)
    {
        if (editor.Selected >= 0)
            yield return (new(43, 625, 165, 42), "New pattern", DashboardAction.Custom, false);
        if (editor.Names is not { Length: > 0 } names) yield break;
        for (int row = 0; row < PatternsPerPage; row++)
        {
            int index = editor.Page * PatternsPerPage + row;
            if (index >= names.Length) break;
            yield return (new(43, 438 + row * 46, 165, 41), names[index],
                DashboardAction.PatternRow + row, editor.Selected == index);
        }
        if (editor.Page > 0) yield return (new(43, 582, 77, 28), "‹", DashboardAction.PageDown, false);
        if ((editor.Page + 1) * PatternsPerPage < names.Length)
            yield return (new(131, 582, 77, 28), "›", DashboardAction.PageUp, false);
    }

    private static readonly (int X, string Label, DashboardAction Down, DashboardAction Up)[] Steppers =
    [
        (286, "Radius (m)", DashboardAction.RadiusDown, DashboardAction.RadiusUp),
        (520, "Points", DashboardAction.PointsDown, DashboardAction.PointsUp),
        (754, "Interval (ms)", DashboardAction.IntervalDown, DashboardAction.IntervalUp)
    ];

    private static readonly (int X, string Label, DashboardAction Down, DashboardAction Up)[] SweepSteppers =
    [
        (286, "Width (m)", DashboardAction.RadiusDown, DashboardAction.RadiusUp),
        (520, "Rows", DashboardAction.PointsDown, DashboardAction.PointsUp),
        (754, "Points per row", DashboardAction.SweepPointsDown, DashboardAction.SweepPointsUp),
        (286, "Row gap (m)", DashboardAction.RowDistanceDown, DashboardAction.RowDistanceUp),
        (520, "Interval (ms)", DashboardAction.IntervalDown, DashboardAction.IntervalUp)
    ];

    private static Rectangle PatternMinus(int x, int index) => Minus(x) with { Y = index >= 3 ? 423 : 330 };
    private static Rectangle PatternPlus(int x, int index) => Plus(x) with { Y = index >= 3 ? 423 : 330 };

    private static Rectangle Mode(int index) => new(32 + index * 241, 88, 237, 53);
    private static Rectangle TeleportTab(int index) => new(43, 153 + index * 58, 165, 50);
    private static Rectangle Minus(int x) => new(x, 395, 48, ModeControlHeight);
    private static Rectangle Plus(int x) => new(x + 158, 395, 48, ModeControlHeight);
    private readonly Bitmap logo = new(InterfaceStyle.LogoPath);
    private readonly Bitmap vrFrame = new(Width, Height, PixelFormat.Format32bppArgb);
    private readonly byte[] pixels = new byte[Width * Height * 4];
    public Bitmap Frame { get; } = new(Width, Height, PixelFormat.Format32bppArgb);

    public static DashboardAction HitTest(PointF point, PanelState state) => HitTarget(point, state).Action;

    public static (DashboardAction Action, Rectangle Bounds) HitTarget(PointF point, PanelState state)
    {
        var p = Point.Truncate(point);
        // Empty bounds: the icon never lights up under the pointer.
        if (Logo.Contains(p)) return (DashboardAction.Experimental, Rectangle.Empty);
        for (int i = 0; i < Modes.Length; i++)
            if (Mode(i).Contains(p)) return (i == 3 && !state.SettingsOpen && IsTeleportCategory(state.Mode) ? DashboardAction.None : Modes[i].Action, Mode(i));
        if (Preferences.Contains(p)) return (DashboardAction.Settings, Preferences);
        if (Bindings.Contains(p) && state.Connected) return (DashboardAction.Bindings, Bindings);
        if (state.SettingsOpen || !IsTeleportCategory(state.Mode)) return HitContent(p, state);
        for (int i = 0; i < TeleportModes.Length; i++)
            if (TeleportTab(i).Contains(p)) return (TeleportModes[i].Action, TeleportTab(i));
        return HitContent(p, state);
    }

    private static (DashboardAction Action, Rectangle Bounds) HitContent(Point p, PanelState state)
    {
        if (!state.SettingsOpen && IsTeleportCategory(state.Mode))
            foreach (var (bounds, _, action, _) in SavedControls(state.Custom))
                if (bounds.Contains(p)) return (action, bounds);
        if (state.SettingsOpen)
        {
            if (state.ExperimentalOpen)
            {
                if (AustralianToggle.Contains(p)) return (DashboardAction.AustralianMode, AustralianToggle);
                if (AustralianMinus.Contains(p)) return (DashboardAction.AustralianCeilingDown, AustralianMinus);
                if (AustralianPlus.Contains(p)) return (DashboardAction.AustralianCeilingUp, AustralianPlus);
                if (AustralianGravityMinus.Contains(p)) return (DashboardAction.AustralianGravityDown, AustralianGravityMinus);
                if (AustralianGravityPlus.Contains(p)) return (DashboardAction.AustralianGravityUp, AustralianGravityPlus);
                if (AustralianFlipMinus.Contains(p)) return (DashboardAction.AustralianFlipDown, AustralianFlipMinus);
                if (AustralianFlipPlus.Contains(p)) return (DashboardAction.AustralianFlipUp, AustralianFlipPlus);
                if (AustralianDelayMinus.Contains(p)) return (DashboardAction.AustralianDelayDown, AustralianDelayMinus);
                if (AustralianDelayPlus.Contains(p)) return (DashboardAction.AustralianDelayUp, AustralianDelayPlus);
                if (AustralianWristToggle.Contains(p)) return (DashboardAction.AustralianInWrist, AustralianWristToggle);
                if (AustralianInvertToggle.Contains(p)) return (DashboardAction.AustralianInvertLeftRight, AustralianInvertToggle);
                return default;
            }
            if (state.CenterColorPickerOpen)
            {
                // While "Discard changes?" is asked, only its two buttons answer.
                if (state.DiscardPrompt)
                {
                    if (CancelColorPicker.Contains(p)) return (DashboardAction.DiscardChanges, CancelColorPicker);
                    if (CloseColorPicker.Contains(p)) return (DashboardAction.KeepEditing, CloseColorPicker);
                    return default;
                }
                if (ScaleCenterWithDistance.Contains(p)) return (DashboardAction.ScaleCenterWithDistance, ScaleCenterWithDistance);
                if (CloseColorPicker.Contains(p)) return (DashboardAction.PickCenterColor, CloseColorPicker);
                if (CancelColorPicker.Contains(p)) return (DashboardAction.CancelColorPicker, CancelColorPicker);
                for (int channel = 0; channel < ColorChannelCount; channel++)
                {
                    var bounds = ColorChannel(channel);
                    if (!bounds.Contains(p)) continue;
                    return (CenterChannelAction(channel, p.X), bounds);
                }
                return default;
            }
            if (state.DebugPageOpen)
            {
                if (DebugDone.Contains(p)) return (DashboardAction.DebugPage, DebugDone);
                if (DebugToggle.Contains(p)) return (DashboardAction.DebugLogging, DebugToggle);
                if (!state.DebugExporting && DebugExport.Contains(p)) return (DashboardAction.DebugExport, DebugExport);
                return default;
            }
            if (state.WristSettingsOpen && state.WristLayoutOpen)
            {
                if (WristLayoutSave.Contains(p)) return (DashboardAction.WristLayoutEdit, WristLayoutSave);
                if (WristLayoutCancel.Contains(p)) return (DashboardAction.WristLayoutCancel, WristLayoutCancel);
                int columns = WristColumnsOf(state), rows = WristRowsOf(state);
                if (columns > WristLayout.MinColumns && WristColumnsMinus.Contains(p)) return (DashboardAction.WristColumnsDown, WristColumnsMinus);
                if (columns < WristLayout.MaxColumns && WristColumnsPlus.Contains(p)) return (DashboardAction.WristColumnsUp, WristColumnsPlus);
                if (rows > WristLayout.MinRows && WristRowsMinus.Contains(p)) return (DashboardAction.WristRowsDown, WristRowsMinus);
                if (rows < WristLayout.MaxRows && WristRowsPlus.Contains(p)) return (DashboardAction.WristRowsUp, WristRowsPlus);
                var slots = WristSlots(state);
                int total = Math.Min(WristLayout.Palette(slots, state.WristPatterns, state.AustralianInWrist).Count, WristMaxItems), scroll = WristScrollFor(state, total);
                if (WristScrollMax(total) > 0 && WristScrollTrack.Contains(p)) return (DashboardAction.WristScroll, WristScrollTrack);
                // Only the part of a row inside the list can be hit; its bounds are clipped the same way.
                if (WristListArea.Contains(p))
                    for (int at = 0; at < total; at++)
                    {
                        var card = WristCard(at, scroll);
                        if (card.Bottom < WristListArea.Top) continue;
                        if (card.Top > WristListArea.Bottom) break;
                        if (card.Contains(p)) return (DashboardAction.WristPaletteItem + at, Rectangle.Intersect(card, WristListArea));
                    }
                for (int cell = 0; cell < slots.Length; cell++)
                {
                    if (slots[cell] is not { } key || WristLayout.IsSpanMarker(key)) continue;
                    var button = WristPictureCell(cell, columns, rows, WristSpanAt(slots, cell, columns));
                    if (button.Contains(p)) return (DashboardAction.WristGridCell + cell, button);
                }
                return default;
            }
            if (state.WristSettingsOpen)
            {
                // While the reset is confirmed, only Confirm reset and Cancel answer.
                if (state.WristResetConfirm)
                {
                    if (WristReset.Contains(p)) return (DashboardAction.WristResetConfirm, WristReset);
                    if (WristDone.Contains(p)) return (DashboardAction.WristResetCancel, WristDone);
                    return default;
                }
                if (WristDone.Contains(p)) return (DashboardAction.WristSettings, WristDone);
                if (WristEditLayout.Contains(p)) return (DashboardAction.WristLayoutEdit, WristEditLayout);
                if (WristMenuToggle.Contains(p)) return (DashboardAction.WristMenu, WristMenuToggle);
                if (state.WristMenu != WristMenuHand.Off && WristSizeMinus.Contains(p)) return (DashboardAction.WristSizeDown, WristSizeMinus);
                if (state.WristMenu != WristMenuHand.Off && WristSizePlus.Contains(p)) return (DashboardAction.WristSizeUp, WristSizePlus);
                if (WristReset.Contains(p)) return (DashboardAction.WristResetSettings, WristReset);
                if (state.WristMenu != WristMenuHand.Off)
                {
                    if (WristStepperMinus(WristTransparencyX).Contains(p)) return (DashboardAction.WristTransparencyDown, WristStepperMinus(WristTransparencyX));
                    if (WristStepperPlus(WristTransparencyX).Contains(p)) return (DashboardAction.WristTransparencyUp, WristStepperPlus(WristTransparencyX));
                    if (WristStepperMinus(WristHideAngleX).Contains(p)) return (DashboardAction.WristHideAngleDown, WristStepperMinus(WristHideAngleX));
                    if (WristStepperPlus(WristHideAngleX).Contains(p)) return (DashboardAction.WristHideAngleUp, WristStepperPlus(WristHideAngleX));
                    if (WristStepperMinus(WristPointedX, WristSecondRowTop).Contains(p)) return (DashboardAction.WristPointedDown, WristStepperMinus(WristPointedX, WristSecondRowTop));
                    if (WristStepperPlus(WristPointedX, WristSecondRowTop).Contains(p)) return (DashboardAction.WristPointedUp, WristStepperPlus(WristPointedX, WristSecondRowTop));
                    if (WristOutlineToggle.Contains(p)) return (DashboardAction.WristOutlineAlways, WristOutlineToggle);
                    if (WristBackgroundToggle.Contains(p)) return (DashboardAction.WristBackground, WristBackgroundToggle);
                }
                return default;
            }
            if (DebugOpen.Contains(p)) return (DashboardAction.DebugPage, DebugOpen);
            if (!state.DriverBusy && DriverInstall.Contains(p)) return (DashboardAction.DriverInstall, DriverInstall);
            // Unregistered (e.g. after the one-time first-launch setup): this slot installs instead of uninstalling.
            if (!state.DriverBusy && DriverRemove.Contains(p))
                return (state.DriverRegistered ? DashboardAction.DriverRemove : DashboardAction.DriverInstall, DriverRemove);
            if (WristCustomize.Contains(p)) return (DashboardAction.WristSettings, WristCustomize);
            foreach (var (_, action, bounds) in StartupSettings)
                if (bounds.Contains(p) && (action != DashboardAction.SteamStartup || state.Connected))
                    return (action, bounds);
            if (RotationPivot.Contains(p)) return (DashboardAction.RotationPivot, RotationPivot);
            if (PickCenterColor.Contains(p)) return (DashboardAction.PickCenterColor, PickCenterColor);
            if (PlaySpaceCenter.Contains(p)) return (DashboardAction.PlaySpaceCenter, PlaySpaceCenter);
            if (FlightLineMinus.Contains(p)) return (DashboardAction.FlightLineDown, FlightLineMinus);
            if (FlightLinePlus.Contains(p)) return (DashboardAction.FlightLineUp, FlightLinePlus);
            if (Coordinates.Contains(p)) return (DashboardAction.Coordinates, Coordinates);
            return default;
        }
        var toggle = Toggle;
        if (state.Mode != TeleportMode.Custom && toggle.Contains(p)) return (DashboardAction.Toggle, toggle);
        if (state.Mode != TeleportMode.Custom && state.Connected && Reset.Contains(p)) return (DashboardAction.Reset, Reset);
        if (state.Mode == TeleportMode.Custom)
        {
            if (!state.DiscardPrompt && state.Custom is { EditScroll: >= 0, Pattern: { } scrolledPattern } && PointScrollMax(scrolledPattern.Points.Length) > 0 && PointScrollTrack.Contains(p))
                return (DashboardAction.PointScroll, PointScrollTrack);
            foreach (var (bounds, _, action, _) in CustomControls(state.Custom, state.DiscardPrompt))
            {
                if (!bounds.Contains(p)) continue;
                // The point table is inactive while "Discard changes?" is asked.
                if (state.DiscardPrompt && action >= DashboardAction.PointCell) continue;
                // Table cells only answer inside the table; a cell cut off at its edge answers on its visible part.
                if (action < DashboardAction.PointCell) return (action, bounds);
                if (PointListArea.Contains(p)) return (action, Rectangle.Intersect(bounds, PointListArea));
            }
            return default;
        }
        if (state.Mode == TeleportMode.Normal)
        {
            if (Transition.Contains(p)) return (DashboardAction.PatternTransition, Transition);
            if (state.Turn.SmoothTransition)
            {
                if (TransitionTimeMinus.Contains(p)) return (DashboardAction.IntervalDown, TransitionTimeMinus);
                if (TransitionTimePlus.Contains(p)) return (DashboardAction.IntervalUp, TransitionTimePlus);
            }
            if (TurnToggle.Contains(p)) return (DashboardAction.ToggleTurn, TurnToggle);
            if (!state.Turn.Enabled) return default;
            if (TurnMinus.Contains(p)) return (DashboardAction.TurnDown, TurnMinus);
            if (TurnPlus.Contains(p)) return (DashboardAction.TurnUp, TurnPlus);
            return default;
        }
        if (state.Mode is TeleportMode.SpaceDrag or TeleportMode.ControllerTurn or TeleportMode.Fly)
        {
            if (state.Mode == TeleportMode.SpaceDrag && KeepDrag.Contains(p))
                return (DashboardAction.KeepDragActive, KeepDrag);
            foreach (var control in SpaceDragControls(state))
                if (control.Action != DashboardAction.None && control.Enabled && control.Bounds.Contains(p))
                    return (control.Action, control.Bounds);
            return default;
        }
        if (state.Mode is not (TeleportMode.Circle or TeleportMode.Sweep)) return default;
        bool sweep = state.Mode == TeleportMode.Sweep;
        if (Transition.Contains(p)) return (DashboardAction.PatternTransition, Transition);
        var order = Order;
        if (order.Contains(p)) return (DashboardAction.Order, order);
        if (sweep && SweepDirection.Contains(p)) return (DashboardAction.SweepDirection, SweepDirection);
        var steppers = sweep ? SweepSteppers : Steppers;
        for (int i = 0; i < steppers.Length; i++)
        {
            var (x, _, down, up) = steppers[i];
            var minus = PatternMinus(x, i);
            var plus = PatternPlus(x, i);
            if (minus.Contains(p)) return (down, minus);
            if (plus.Contains(p)) return (up, plus);
        }
        return default;
    }

    public void Render(PanelState state)
    {
        InterfaceStyle.SetAccent(state.PlaySpaceCenterColor);
        uninstallShown = false;
        destructiveContent.Clear();
        destructiveTargets.Clear();
        destructiveTargets.Add(DeletePattern);
        destructiveTargets.Add(ConfirmDelete);
        // Hover turns red on the buttons that throw something away: Reset settings (and its confirmation) and Discard.
        if (state.SettingsOpen && state.WristSettingsOpen && !state.WristLayoutOpen && !state.CenterColorPickerOpen && !state.DebugPageOpen) destructiveTargets.Add(WristReset);
        if (state.DiscardPrompt) { destructiveTargets.Add(CancelColorPicker); destructiveTargets.Add(PointCancel); }
        using var g = Graphics.FromImage(Frame);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(InterfaceStyle.Background);
        g.DrawImage(logo, 34, 19, 66, 66);
        Text(g, "OVR Space Control", new(117, 15, 365, 54), 39, InterfaceStyle.Text, bold: true);
        if (state.AustralianMode) Text(g, "Australian mode active", new(119, 64, 345, 22), 17, InterfaceStyle.Text, minSize: 17);
        // Coordinates sit beside the title, vertically centred on it; bindings take the right edge.
        string offset = state.HeadRotation.HasValue
            ? $"X {state.Offset.X:0.00}  Y {state.Offset.Y:0.00}  Z {state.Offset.Z:0.00} m"
            : "X —  Y —  Z —";
        if (state.ShowCoordinates)
        {
            Text(g, offset, new(HeaderCoordinatesLeft, state.HeadRotation.HasValue ? 21 : 32, HeaderCoordinatesWidth, 22), 18, InterfaceStyle.Muted);
            if (state.HeadRotation is Vector3 angles)
                Text(g, $"Yaw {angles.Y:0.0}°  Pitch {angles.X:0.0}°  Roll {angles.Z:0.0}°",
                    new(HeaderCoordinatesLeft, 44, HeaderCoordinatesWidth, 21), 17, InterfaceStyle.Muted);
        }
        DrawBindingLabels(g, state);
        Button(g, Bindings, "Controller bindings", available: state.Connected);
        // Connection line plus up to two wrapped lines of status, all at the standard control size so they stay
        // readable in VR (the status used to be one squeezed 15 px line).
        string? detail = state.DesktopBindingsNotice ? "Controller bindings open on the desktop."
            : !state.Connected ? state.ConnectionStatus
            : string.IsNullOrWhiteSpace(state.Status) ? null : state.Status;
        int statusLeft = Bindings.Right + 12, statusWidth = Preferences.Left - Bindings.Right - 24;
        Text(g, state.Connected ? "SteamVR connected" : "SteamVR offline",
            detail is null ? Bindings with { X = statusLeft, Width = statusWidth } : new(statusLeft, 690, statusWidth, 30),
            ControlTextSize, state.Connected ? Color.FromArgb(0x4D, 0xFF, 0x4D) : InterfaceStyle.Text, minSize: ControlTextSize);
        if (detail is not null)
            Text(g, detail, new(statusLeft, 720, statusWidth, 57), ControlTextSize,
                state.DesktopBindingsNotice ? Color.Gold : InterfaceStyle.Text, minSize: ControlTextSize, wrap: true);
        Button(g, Preferences, "Settings", state.SettingsOpen && !state.ExperimentalOpen);
        bool teleportCategory = !state.SettingsOpen && IsTeleportCategory(state.Mode);
        var panelBounds = new Rectangle(32, 140, 960, Height - 231);
        // Australian mode replaces the selected mode with Space Drag: its settings show, but no tab is lit.
        int activeIndex = state.SettingsOpen || state.AustralianMode ? -1 : Array.FindIndex(Modes,
            item => item.Mode == (teleportCategory ? TeleportMode.Normal : state.Mode));
        for (int i = 0; i < Modes.Length; i++)
            if (i != activeIndex) ModeTab(g, Mode(i), Modes[i].Label, false);
        if (activeIndex >= 0)
        {
            var active = Mode(activeIndex);
            DrawActivePanel(g, panelBounds, active);
            ModeTab(g, active, Modes[activeIndex].Label, true);
        }
        else
        {
            InterfaceStyle.FillRounded(g, panelBounds, 14, InterfaceStyle.Card);
            using var surface = new SolidBrush(InterfaceStyle.Card);
            g.FillRectangle(surface, panelBounds.X, panelBounds.Y, panelBounds.Width, 15);
        }
        if (teleportCategory)
        {
            for (int i = 0; i < TeleportModes.Length; i++)
                NavigationItem(g, TeleportTab(i), TeleportModes[i].Label, TeleportModes[i].Mode == state.Mode);
            using var rail = new Pen(InterfaceStyle.Button);
            g.DrawLine(rail, 215, 152, 215, panelBounds.Bottom - 12);
        }
        if (!state.SettingsOpen && IsTeleportCategory(state.Mode))
        {
            Text(g, "Saved patterns", new(43, 394, 165, 36), 22, InterfaceStyle.Text, bold: true);
            if (state.Custom.Names is not { Length: > 0 })
                Text(g, "Your recordings appear here.", new(43, 438, 165, 76), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize, wrap: true);
            foreach (var (bounds, label, _, selected) in SavedControls(state.Custom))
                NavigationItem(g, bounds, label, selected);
        }
        if (state.SettingsOpen)
        {
            if (state.ExperimentalOpen)
            {
                DrawExperimentalPage(g, state);
                return;
            }
            if (state.CenterColorPickerOpen)
            {
                DrawCenterColorPicker(g, state.PlaySpaceCenterColor, state.PlaySpaceCenterTransparency, state.PlaySpaceCenterSize, state.ScalePlaySpaceCenterWithDistance, state.DiscardPrompt);
                return;
            }
            if (state.DebugPageOpen)
            {
                DrawDebugPage(g, state);
                return;
            }
            if (state.WristSettingsOpen)
            {
                if (state.WristLayoutOpen) DrawWristLayoutEditor(g, state);
                else DrawWristSettings(g, state);
                return;
            }
            Button(g, DebugOpen, "Debug");
            Button(g, DriverInstall, "Repair driver", available: !state.DriverBusy);
            uninstallShown = state.DriverRegistered;
            if (uninstallShown) destructiveTargets.Add(DriverRemove);
            Button(g, DriverRemove, state.DriverRegistered ? "Uninstall driver" : "Install driver", available: !state.DriverBusy);
            Text(g, state.DriverMessage ?? (state.DriverReady ? "3D rotation driver connected" : state.DriverRegistered ? "Driver registered. Restart SteamVR to load it." : "Optional driver adds pitch and roll to 3D Space Drag."), new(54, 205, 906, 24), HintTextSize, InterfaceStyle.Text);
            Text(g, "Settings", new(54, 141, 200, 48), 32, InterfaceStyle.Text, bold: true);
            using (var settingsDivider = new Pen(InterfaceStyle.Button, 2))
                g.DrawLine(settingsDivider, 54, 236, 960, 236);
            Text(g, "Startup and window", SettingsSection(0), 24, InterfaceStyle.Text, bold: true);
            Text(g, "VR display and controls", SettingsSection(1), 24, InterfaceStyle.Text, bold: true);

            foreach (var (label, action, bounds) in StartupSettings)
            {
                bool enabled = action switch
                {
                    DashboardAction.SteamStartup => state.AutoLaunch,
                    DashboardAction.CloseToTray => state.CloseToTray,
                    DashboardAction.StartMinimized => state.StartMinimized,
                    _ => state.MinimizeToTray
                };
                bool available = action != DashboardAction.SteamStartup || state.Connected;
                SettingsLabel(g, label, 0, bounds);
                Button(g, bounds, available ? (enabled ? "On" : "Off") : "Offline", enabled && available, available);
            }

            SettingsLabel(g, "Wrist menu settings", 0, WristCustomize);
            Button(g, WristCustomize, "Customize");

            SettingsLabel(g, "Show offset coordinates", 1, Coordinates);
            Button(g, Coordinates, state.ShowCoordinates ? "On" : "Off", state.ShowCoordinates);
            SettingsLabel(g, "Flight direction line", 1, FlightLineStepper);
            Button(g, FlightLineMinus, MinusGlyph);
            Button(g, FlightLinePlus, "+");
            Text(g, state.FlightDirectionLineCm > 0 ? $"{state.FlightDirectionLineCm} cm" : "Off", Rectangle.FromLTRB(FlightLineMinus.Right, FlightLineMinus.Top, FlightLinePlus.Left, FlightLinePlus.Bottom),
                ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
            SettingsLabel(g, "Show play space center", 1, PlaySpaceCenter);
            Button(g, PlaySpaceCenter, state.ShowPlaySpaceCenter ? "On" : "Off", state.ShowPlaySpaceCenter);
            SettingsLabel(g, "Accent color", 1, new(PickCenterColor.X - 40, PickCenterColor.Y, 40, PickCenterColor.Height));
            InterfaceStyle.FillRounded(g, new Rectangle(PickCenterColor.X - 36, PickCenterColor.Y + 12, 24, 24), 6, OpaqueRgb(state.PlaySpaceCenterColor));
            Button(g, PickCenterColor, "Choose color");
            SettingsLabel(g, "Space Drag rotation pivot", 1, RotationPivot);
            Button(g, RotationPivot, state.RotationPivot switch
            {
                DragPivot.LeftController => "Left controller",
                DragPivot.Headset => "Headset",
                DragPivot.RightController => "Right controller",
                _ => $"Tracker {(int)state.RotationPivot - (int)DragPivot.FirstTracker + 1}"
            });
            Text(g, PivotHint(state), new(SettingsRow(1, 0).X, RotationPivot.Bottom + 8, SettingsColumnWidth, 46), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize, wrap: true);
            return;
        }
        if (state.Mode == TeleportMode.Custom)
        {
            DrawCustomEditor(g, state);
            return;
        }
        var (heading, instructions) = state.Mode switch
        {
            TeleportMode.Circle => ("Circle Teleport", "Hold Action and aim at the center.\nRelease to start. Press Action to stop."),
            TeleportMode.Sweep => ("Sweep Teleport", "Hold Action and aim at the center.\nRelease to start. Press Action to stop."),
            TeleportMode.ControllerTurn => ("3D Space Drag", "Hold Action to move and turn your play space.\nRelease Action to let go."),
            TeleportMode.Fly => ("Flight Mode", state.Flight3D ? (state.DirectFlight ? "Rotate the Action controller to turn in 3D." : "Tilt the Action controller to keep turning.\nReturn it to its starting angle to fly straight.") : state.DirectFlight ? "Hold Action to fly where you point.\nRelease to let go." : "Hold Action. Tilt left or right to keep turning; return to the\nstarting angle to fly straight. Aim up or down to climb or dive."),
            TeleportMode.SpaceDrag => ("Space Drag", "Hold Action and pull with your controller.\nRelease to let go."),
            _ => ("Teleport", "Hold Action and aim at the floor.\nRelease when the ring lights up.")
        };
        Text(g, heading, new(teleportCategory ? 286 : 54, 141, 430, 44), 32, InterfaceStyle.Text, bold: true);
        Text(g, instructions, new(teleportCategory ? 286 : 54, 191, teleportCategory ? 450 : 674, 62), 21, InterfaceStyle.Text);
        if (state.Mode == TeleportMode.SpaceDrag)
            Button(g, KeepDrag, "Keep active", state.KeepDragActive);
        Button(g, Toggle, heading + (state.Enabled ? " on" : " off"), state.Enabled);
        Button(g, Reset, "Reset play space", available: state.Connected);
        using var divider = new Pen(InterfaceStyle.Button, 2);
        g.DrawLine(divider, teleportCategory ? 286 : 54, 282, 960, 282);
        if (state.Mode is TeleportMode.Circle or TeleportMode.Sweep) DrawPatternSettings(g, state);
        if (state.Mode == TeleportMode.Normal) DrawTurnSettings(g, state.Turn);
        if (state.Mode is TeleportMode.SpaceDrag or TeleportMode.ControllerTurn or TeleportMode.Fly)
        {
            if (state.Mode == TeleportMode.ControllerTurn)
                DrawMotionWarning(g, "Warning: 3D Space Drag can cause motion sickness.");
            else if (state.Mode == TeleportMode.Fly)
                DrawMotionWarning(g, "Warning: Flight Mode can cause motion sickness.");
            else if (state.KeepDragActive)
                Text(g, "In teleport modes, hold Action away from the floor to drag.", new(54, 253, 674, 24), HintTextSize, InterfaceStyle.Text);
            foreach (var control in SpaceDragControls(state))
            {
                if (control.Action == DashboardAction.None)
                    Text(g, control.Label, control.Bounds, ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
                else if (control.Action == DashboardAction.ResistanceLock)
                {
                    Button(g, control.Bounds, "", control.Selected && control.Enabled, available: control.Enabled);
                    using var pen = new Pen(control.Enabled ? InterfaceStyle.Text : InterfaceStyle.Muted, 2.4f);
                    int x = control.Bounds.X + 12, y = control.Bounds.Y + 10;
                    g.DrawArc(pen, x + (control.Selected ? 3 : 10), y, 13, 15, 180, 180);
                    g.DrawLine(pen, x + 3 + (control.Selected ? 0 : 7), y + 7, x + 3 + (control.Selected ? 0 : 7), y + 12);
                    if (control.Selected) g.DrawLine(pen, x + 16, y + 7, x + 16, y + 12);
                    g.DrawRectangle(pen, x, y + 12, 19, 13);
                }
                else Button(g, control.Bounds, control.Label, control.Selected && control.Enabled, available: control.Enabled);
            }
        }
    }

    /// <summary>Line under the rotation pivot row: what the chosen tracker is, or that it is missing and the headset is used.</summary>
    internal static string PivotHint(PanelState state)
    {
        int count = state.TrackerNames?.Length ?? 0;
        if (state.RotationPivot < DragPivot.FirstTracker)
            return count == 0 ? "No SteamVR trackers connected." : $"{count} SteamVR tracker{(count == 1 ? "" : "s")} connected. Click to cycle.";
        int ordinal = state.RotationPivot - DragPivot.FirstTracker;
        return ordinal < count ? $"Tracker {ordinal + 1}: {state.TrackerNames![ordinal]}"
            : $"Tracker {ordinal + 1} is not connected. Using the headset instead.";
    }

    private static void DrawMotionWarning(Graphics g, string message)
    {
        var box = new Rectangle(54, 250, 916, 30); // centered on the panel (x 512)
        Text(g, message, Rectangle.Inflate(box, -8, 4), 21, Color.Gold, centered: true, bold: true, minSize: 21);
    }

    private static string GridButtonText(PanelState state) => state.ShowDragGrids ? "Hide boundaries" : "Show boundaries";

    private static string WallButtonText(PanelState state) => WallButtonText(state.PlacingWalls, state.WallCount);

    /// <summary>Label of the Place walls button, also used by the wrist menu's walls item.</summary>
    internal static string WallButtonText(bool placing, int wallCount) => placing ? "Cancel" : wallCount == 4 ? "Remove walls" : "Place walls";

    private static IEnumerable<(Rectangle Bounds, string Label, DashboardAction Action, bool Enabled, bool Selected)> SpaceDragControls(PanelState state)
    {
        bool is3D = state.Mode == TeleportMode.ControllerTurn;
        bool fly = state.Mode == TeleportMode.Fly;
        var settings = new List<(int X, int Y, string Label, string Value, DashboardAction Down, DashboardAction Up, bool Enabled)>
        {
            (54, 298, fly ? "Speed (m/s)" : "Drag multiplier", fly ? $"{state.FlySpeed:0.##}" : $"{(is3D ? state.TurnDragSteps * .25m : state.Drag.Multiplier):0.##}x",
                fly ? DashboardAction.FlySpeedDown : is3D ? DashboardAction.TurnDragDown : DashboardAction.MultiplierDown,
                fly ? DashboardAction.FlySpeedUp : is3D ? DashboardAction.TurnDragUp : DashboardAction.MultiplierUp, true),
            (286, 298, fly ? "Added accel. (m/s²)" : "Acceleration strength", fly ? $"{state.FlyAcceleration:0.##}" : $"{(is3D ? state.TurnStrength : state.Drag.AccelerationStrength):0.##}x",
                fly ? DashboardAction.FlyAccelerationDown : is3D ? DashboardAction.TurnStrengthDown : DashboardAction.StrengthDown,
                fly ? DashboardAction.FlyAccelerationUp : is3D ? DashboardAction.TurnStrengthUp : DashboardAction.StrengthUp, true),
            (fly ? 754 : 54, fly ? 298 : 390, "Gravity", $"{state.Gravity}%", DashboardAction.GravityDown, DashboardAction.GravityUp, true),
            (520, 298, "Movement resistance", $"{state.Resistance}%", DashboardAction.ResistanceDown, DashboardAction.ResistanceUp, true)
        };
        if (fly)
        {
            settings.Add((54, 390, "Top speed (m/s)", state.FlyTopSpeed > 0 ? $"{state.FlyTopSpeed:0.##}" : "Off", DashboardAction.FlyTopSpeedDown, DashboardAction.FlyTopSpeedUp, true));
            bool controllerSteering = state.FlyDirection != DragPivot.Headset;
            settings.Add((286, 482, "Controller pitch offset", controllerSteering ? $"{state.FlyPitchOffset:+0;-0;0}°" : "—", DashboardAction.FlyPitchDown, DashboardAction.FlyPitchUp, controllerSteering));
            settings.Add((520, 482, "Controller yaw offset", controllerSteering ? $"{state.FlyYawOffset:+0;-0;0}°" : "—", DashboardAction.FlyYawDown, DashboardAction.FlyYawUp, controllerSteering));
            settings.Add((754, 482, "Bobbing intensity", $"{state.HoverBobbingIntensity} cm", DashboardAction.HoverIntensityDown, DashboardAction.HoverIntensityUp, state.IdleHoverBobbing));
            settings.Add((286, 390, "Rotation smoothing", $"{state.FlyRotationSmoothing}%", DashboardAction.FlySmoothingDown, DashboardAction.FlySmoothingUp, true));
            settings.Add((286, 574, "Boost speed (m/s)", state.BoostSpeed > 0 ? $"{state.BoostSpeed:0.##}" : "Off", DashboardAction.BoostSpeedDown, DashboardAction.BoostSpeedUp, true));
        }
        else
        {
            settings.Add((520, 574, "Bobbing intensity", $"{state.HoverBobbingIntensity} cm", DashboardAction.HoverIntensityDown, DashboardAction.HoverIntensityUp, state.IdleHoverBobbing));
            settings.Add((520, 390, "Floor offset (cm)", $"{state.FloorOffsetCm}", DashboardAction.FloorOffsetDown, DashboardAction.FloorOffsetUp, true));
            settings.Add((520, 482, "Ceiling height (cm)", state.CeilingCm < 100_000_000 ? $"{state.CeilingCm}" : $"{state.CeilingCm / 100000}km", DashboardAction.CeilingDown, DashboardAction.CeilingUp, true));
        }
        if (!fly)
            settings.Add((54, 482, "Air brake strength", $"{state.BrakeStrength}%", DashboardAction.BrakeStrengthDown, DashboardAction.BrakeStrengthUp, true));
        if (is3D)
            settings.Add((754, 298, "Rotation resistance", $"{state.SpinResistance}%", DashboardAction.SpinDown, DashboardAction.SpinUp, true));

        foreach (var (x, y, label, value, down, up, enabled) in settings)
        {
            yield return (new(x, y - 3, 206, 30), label, DashboardAction.None, false, false);
            int minusX = down == DashboardAction.SpinDown ? x + 9 : x;
            int plusX = is3D && up == DashboardAction.ResistanceUp ? x + 150 : x + 158;
            yield return (new(minusX, y + 31, 48, ModeControlHeight), MinusGlyph, down, enabled, false);
            yield return (new(minusX + 48, y + 31, plusX - minusX - 48, ModeControlHeight), value, DashboardAction.None, false, false);
            yield return (new(plusX, y + 31, 48, ModeControlHeight), "+", up, enabled, false);
        }

        if (is3D)
            yield return (new(718, 329, 45, ModeControlHeight), "", DashboardAction.ResistanceLock, true, state.ResistanceLocked);
        else if (!fly)
        {
            yield return (new(54, 605, 206, ModeControlHeight), state.HeightLocked ? "Height locked" : "Lock height", DashboardAction.DragHeightLock, true, state.HeightLocked);
            yield return (new(754, 329, 206, ModeControlHeight), "Use rotation", DashboardAction.DragRotate, true, state.DragRotate);
        }
        if (fly)
        {
            yield return (new(54, 605, 206, ModeControlHeight), "3D Flight",
                DashboardAction.Flight3D, true, state.Flight3D);
            yield return (new(520, 421, 206, ModeControlHeight), "Direct flight",
                DashboardAction.DirectFlight, true, state.DirectFlight);
            yield return (new(754, 421, 206, ModeControlHeight), "Idle hover bobbing",
                DashboardAction.IdleHoverBobbing, true, state.IdleHoverBobbing);
            yield return (new(54, 479, 206, 30), "Fly direction", DashboardAction.None, false, false);
            yield return (new(54, 513, 206, ModeControlHeight), state.FlyDirection switch
            {
                DragPivot.LeftController => "Left controller",
                DragPivot.RightController => "Right controller",
                _ => "Headset"
            }, DashboardAction.FlyDirection, true, false);
        }
        if (fly) yield break;
        yield return (new(286, 605, 206, ModeControlHeight), "Idle hover bobbing", DashboardAction.IdleHoverBobbing, true, state.IdleHoverBobbing);
        yield return (new(754, 421, 206, ModeControlHeight), GridButtonText(state), DashboardAction.ShowDragGrids, true, state.ShowDragGrids);
        yield return (new(754, 513, 206, ModeControlHeight), WallButtonText(state), DashboardAction.DragWalls, true, state.PlacingWalls);
        yield return (new(286, 513, 206, ModeControlHeight), "Ceiling bounce", DashboardAction.CeilingToggle, true, state.Ceiling);
        yield return (new(286, 421, 206, ModeControlHeight), "Floor bounce", DashboardAction.Bounce, true, state.Bounce);
    }
    public const int PointColumns = 7, MaxPoints = 256;
    private const int PointRowStep = 44, PointRowHeight = 38;
    /// <summary>The scrolling point table (cells are clipped to it); it ends above the Add point / Done row.</summary>
    private static readonly Rectangle PointListArea = new(286, 287, 656, 313);
    public static Rectangle PointListBounds => PointListArea;

    /// <summary>Cell of a point (list index) and field, at a pixel scroll offset.</summary>
    public static Rectangle PointCellBounds(int index, int field, int scroll) => new(335 + field * 87, PointListArea.Y + index * PointRowStep - scroll, 84, PointRowHeight);

    public static readonly Rectangle PointScrollTrack = new(948, 287, 14, 313);
    internal static int PointScrollMax(int count) => Math.Max(0, Math.Max(0, count * PointRowStep - 6) - PointListArea.Height);

    /// <summary>The scroll offset that brings a point's row fully into view (unchanged when it already is).</summary>
    internal static int PointScrollToShow(int index, int scroll, int count)
    {
        int top = index * PointRowStep, bottom = top + PointRowHeight;
        if (top < scroll) scroll = top;
        else if (bottom > scroll + PointListArea.Height) scroll = bottom - PointListArea.Height;
        return Math.Clamp(scroll, 0, PointScrollMax(count));
    }

    public static Rectangle PointScrollThumb(int scroll, int count)
    {
        var track = PointScrollTrack;
        int max = PointScrollMax(count);
        int height = Math.Clamp(track.Height * PointListArea.Height / Math.Max(1, count * PointRowStep - 6), 30, track.Height);
        int offset = max == 0 ? 0 : (int)Math.Round(scroll * (track.Height - height) / (double)max);
        return new(track.X + 2, track.Y + offset, track.Width - 4, height);
    }

    private static void DrawCustomEditor(Graphics g, PanelState state)
    {
        fixedPurple = true;
        try { DrawCustomEditorCore(g, state); }
        finally { fixedPurple = false; }
    }

    private static void DrawCustomEditorCore(Graphics g, PanelState state)
    {
        var editor = state.Custom;
        string heading = editor.Selected < 0 ? "Custom pattern" : editor.Naming ? "Rename pattern" : editor.Name ?? "";
        string instructions =
            editor.EditScroll >= 0 ? "X moves left/right, Y sets height, Z moves forward/back.\nYaw looks left/right, Pitch looks up/down, Roll tilts your head sideways." :
            editor.ConfirmDelete ? "Delete this pattern permanently?" :
            editor.Selected >= 0 && editor.Naming ? "Enter the new name, then choose Done or Save." :
            editor.Selected >= 0 ? "Hold Action to aim. Release to start at the pointer.\nPress Action to stop. Use Reset to restore your play space." :
            "Center your play space before recording.\nHold Action to drag with Space Drag on. Press Reset to record a point.";
        Text(g, heading, new(286, 144, editor.EditScroll >= 0 ? 514 : 614, 41), 32, InterfaceStyle.Text, bold: true);
        Text(g, instructions, new(286, 186, editor.Selected >= 0 && editor.EditScroll < 0 ? 463 : 674, 62),
            editor.EditScroll >= 0 ? 19 : editor.Selected < 0 ? 18 : 22, InterfaceStyle.Text);
        if (editor.Selected < 0)
            Text(g, editor.HeadsetPose ?? "Headset tracking unavailable", new(286, 248, 674, 46), HintTextSize, InterfaceStyle.Text);
        if (editor.Selected < 0) Text(g, "Pattern name", new(286, 295, 152, 48), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        if (editor.EditScroll >= 0 && editor.Pattern is { } rows)
        {
            if (PointScrollMax(rows.Points.Length) > 0)
            {
                InterfaceStyle.FillRounded(g, PointScrollTrack, 6, Color.FromArgb(42, 42, 42));
                InterfaceStyle.FillRounded(g, PointScrollThumb(Math.Clamp(editor.EditScroll, 0, PointScrollMax(rows.Points.Length)), rows.Points.Length), 5, Color.FromArgb(110, 110, 110));
            }
        }
        foreach (var (bounds, label, action, selected) in CustomControls(editor, state.DiscardPrompt))
        {
            if (action != DashboardAction.DeletePattern)
            {
                bool tableCell = action >= DashboardAction.PointCell && action < DashboardAction.PointCell + MaxPoints * PointColumns;
                var outerClip = g.Clip;
                if (tableCell) g.SetClip(PointListArea);
                Button(g, bounds, label, selected, textSize: tableCell ? TableTextSize : ControlTextSize);
                if (tableCell) g.Clip = outerClip;
                continue;
            }
            Button(g, bounds, "");
            void DrawDelete(Graphics target)
            {
                using var pen = new Pen(InterfaceStyle.Text, 2);
                int x = bounds.Left + 15, y = bounds.Top + 15;
                target.DrawRectangle(pen, x + 2, y + 3, 13, 15);
                target.DrawLine(pen, x, y + 2, x + 17, y + 2);
                target.DrawLine(pen, x + 6, y - 1, x + 11, y - 1);
                Text(target, label, new(bounds.Left + 34, bounds.Top, bounds.Width - 40, bounds.Height), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
            }
            DrawDelete(g);
            if (destructiveTargets.Contains(bounds)) destructiveContent[bounds] = DrawDelete;
        }
        if (editor.EditScroll >= 0 && editor.Pattern is { } pattern)
        {
            string[] labels = ["X (m)", "Y (m)", "Z (m)", "Yaw (°)", "Pitch (°)", "Roll (°)", "Time (ms)"];
            if (state.DiscardPrompt) Text(g, "Discard your changes?", PointHint, ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
            else Text(g, "Select a cell to edit. A dash skips its value.\nTime is the travel duration in Smooth Transition.",
                PointHint, HintTextSize, InterfaceStyle.Text);
            for (int field = 0; field < labels.Length; field++)
            {
                var cell = PointCellBounds(0, field, 0);
                Text(g, labels[field], new(cell.Left, 252, cell.Width, 31), TableTextSize, InterfaceStyle.Text, centered: true, minSize: TableTextSize);
            }
            int scroll = Math.Clamp(editor.EditScroll, 0, PointScrollMax(pattern.Points.Length));
            var tableClip = g.Clip;
            g.SetClip(PointListArea);
            for (int index = 0; index < pattern.Points.Length; index++)
            {
                var cell = PointCellBounds(index, 0, scroll);
                if (cell.Bottom <= PointListArea.Top) continue;
                if (cell.Top >= PointListArea.Bottom) break;
                Text(g, $"{index + 1}", new(286, cell.Top, 43, cell.Height), TableTextSize, InterfaceStyle.Muted, centered: true, minSize: TableTextSize);
            }
            g.Clip = tableClip;
        }
        else if (editor.Selected >= 0 && !editor.ConfirmDelete && !editor.Naming)
        {
            Text(g, editor.PointCount == 1 ? "1 saved point" : $"{editor.PointCount} saved points", new(286, 281, 340, 32), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
            Text(g, "Repeat pattern", new(520, 362, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
            Text(g, "Point order", new(754, 362, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
            Text(g, "Interval (ms)", new(286, 362, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
            Text(g, $"{editor.IntervalMs}", new(334, 395, 110, ModeControlHeight), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        }
        else if (editor.Selected < 0)
            Text(g, editor.PointCount == 1 ? "1 point recorded" : $"{editor.PointCount} points recorded", new(286, 535, 368, 33), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
    }

    private static void DrawTurnSettings(Graphics g, TurnControls settings)
    {
        Text(g, "Turn multiplier", new(286, 295, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Button(g, TurnMinus, MinusGlyph, available: settings.Enabled);
        Button(g, TurnPlus, "+", available: settings.Enabled);
        Text(g, $"{settings.Multiplier:0.##}×", new(334, 330, 110, ModeControlHeight), ControlTextSize,
            settings.Enabled ? InterfaceStyle.Text : InterfaceStyle.Muted, centered: true, minSize: ControlTextSize);
        Text(g, "Movement", new(754, 497, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Button(g, Transition, settings.SmoothTransition ? "Smooth Transition" : "Teleport", settings.SmoothTransition);
        if (settings.SmoothTransition)
        {
            Text(g, "Travel time (ms)", new(520, 497, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
            Button(g, TransitionTimeMinus, MinusGlyph);
            Button(g, TransitionTimePlus, "+");
            Text(g, $"{settings.TransitionMs}", new(TransitionTimeMinus.Right, TransitionTimeMinus.Top,
                TransitionTimePlus.Left - TransitionTimeMinus.Right, ModeControlHeight),
                ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        }
        Button(g, TurnToggle, "Space Turn", settings.Enabled);
        Text(g, "After a teleport, use the turn control to rotate in place.\nUse Action to teleport again or Reset to return control to the game.",
            new(286, 387, 674, 59), HintTextSize, InterfaceStyle.Text);
    }

    private static void DrawBindingLabels(Graphics g, PanelState state)
    {
        var labels = state.BindingLabels;
        const string unavailable = "Binding unavailable";
        var lines = new List<string> { $"Action: {labels.Action ?? unavailable}", $"Reset: {labels.Reset ?? unavailable}" };
        if (!state.SettingsOpen && state.Mode == TeleportMode.Fly) lines.Add($"Boost: {labels.Boost ?? unavailable}");
        // Right-aligned against the panel edge, above the mode tabs (which start at y 89).
        bool compact = lines.Count > 2;
        int top = compact ? 6 : 21, step = compact ? 21 : 23, size = compact ? 16 : 18;
        for (int i = 0; i < lines.Count; i++)
            Text(g, lines[i], new(HeaderBindingsLeft, top + i * step, HeaderRight - HeaderBindingsLeft, step), size,
                InterfaceStyle.Text, minSize: 13, right: true);
    }

    private static void DrawPatternSettings(Graphics g, PanelState state)
    {
        bool sweep = state.Mode == TeleportMode.Sweep;
        var settings = state.Settings;
        string[] values = sweep
            ? [$"{state.Sweep.Width:0.##}", $"{state.Sweep.Rows}", $"{state.Sweep.PointsPerRow}", $"{state.Sweep.EffectiveRowDistance:0.##}", $"{state.Sweep.IntervalMs}"]
            : [$"{settings.Radius:0.##}", $"{settings.Points}", $"{settings.IntervalMs}"];
        var steppers = sweep ? SweepSteppers : Steppers;
        for (int i = 0; i < steppers.Length; i++)
        {
            var (x, label, _, _) = steppers[i];
            var minus = PatternMinus(x, i);
            var plus = PatternPlus(x, i);
            Text(g, label, new(x, minus.Top - 32, 206, 32), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
            Button(g, minus, MinusGlyph);
            Button(g, plus, "+");
            Text(g, values[i], new(minus.Right, minus.Top, plus.Left - minus.Right, minus.Height), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        }
        bool smooth = sweep ? state.Sweep.SmoothTransition : settings.SmoothTransition;
        Text(g, "Movement", new(754, 497, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Button(g, Transition, smooth ? "Smooth Transition" : "Teleport", smooth);
        Text(g, "Point order", new(286, 497, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Button(g, Order, (sweep ? state.Sweep.Random : settings.Random) ? "Random" : "Sequential");
        if (sweep)
        {
            Text(g, "Row direction", new(520, 497, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
            Button(g, SweepDirection, state.Sweep.Stacked ? "Vertical + Horizontal" : state.Sweep.Vertical ? "Vertical" : "Horizontal");
        }
    }

    public byte[] CopyBgra(DashboardPointerFrame pointer)
    {
        if (pointer.Position is not Point position)
        {
            CopyBgra(Frame, pixels);
            return pixels;
        }

        using (var g = Graphics.FromImage(vrFrame))
        {
            g.DrawImageUnscaled(Frame, 0, 0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DrawHover(g, pointer.HoverBounds, pointer.HoverOpacity);
            using var halo = new Pen(Color.FromArgb(185, InterfaceStyle.Background), 3);
            using var ring = new Pen(InterfaceStyle.PointerAccent, 2);
            var cursor = new Rectangle(position.X - 7, position.Y - 7, 14, 14);
            g.DrawEllipse(halo, cursor);
            g.DrawEllipse(ring, cursor);
            g.FillEllipse(Brushes.White, position.X - 2, position.Y - 2, 4, 4);
        }
        CopyBgra(vrFrame, pixels);
        return pixels;
    }

    internal static void DrawHover(Graphics g, Rectangle target, byte opacity)
    {
        if (target.IsEmpty || opacity == 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = Rectangle.Inflate(target, -1, -1);
        bool isTab = target == Mode(0) || target == Mode(1) || target == Mode(2) || target == Mode(3);
        using var outline = isTab ? TabOutline(target) : InterfaceStyle.Rounded(bounds, 10);
        bool destructive = destructiveTargets.Contains(target);
        Color color = destructive ? Color.FromArgb(210, 36, 48) : Color.White;
        using var fill = new SolidBrush(Color.FromArgb(opacity * (destructive ? 210 : 24) / 220, color));
        if (!isTab) g.FillPath(fill, outline);
        using var highlight = new Pen(Color.FromArgb(opacity * (destructive ? 220 : 85) / 220, color), 1);
        g.DrawPath(highlight, outline);
        // The red fill covers the content; redraw the icon and label on top so only the button background turns red.
        if (destructive && destructiveContent.TryGetValue(target, out var redraw)) redraw(g);
    }

    public static void CopyRgba(Bitmap bitmap, byte[] pixels)
    {
        CopyBgra(bitmap, pixels);
        SwapRedBlue(pixels);
    }

    private static void CopyBgra(Bitmap bitmap, byte[] pixels)
    {
        var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try { Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); }
        finally { bitmap.UnlockBits(data); }
    }

    internal static void SwapRedBlue(byte[] pixels)
    {
        for (int i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
    }

    private static void NavigationItem(Graphics g, Rectangle bounds, string label, bool selected)
    {
        DrawButtonFace(g, bounds, Color.FromArgb(38, 38, 38), selected);
        Text(g, label, Rectangle.Inflate(bounds, -3, 0), ControlTextSize,
            InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
    }


    private static GraphicsPath TabOutline(Rectangle bounds)
    {
        var face = Rectangle.Inflate(bounds, -1, -1);
        const int corner = 16;
        var tab = new GraphicsPath();
        tab.AddLine(face.Left, face.Bottom, face.Left, face.Top + corner / 2);
        tab.AddArc(face.Left, face.Top, corner, corner, 180, 90);
        tab.AddArc(face.Right - corner, face.Top, corner, corner, 270, 90);
        tab.AddLine(face.Right, face.Top + corner / 2, face.Right, face.Bottom);
        return tab;
    }

    private static void DrawActivePanel(Graphics g, Rectangle panel, Rectangle activeTab)
    {
        var edge = Rectangle.Inflate(panel, -1, -1);
        var tab = Rectangle.Inflate(activeTab, -1, -1);
        const int corner = 26;
        using var path = TabOutline(activeTab);
        path.AddLine(tab.Right, tab.Bottom, edge.Right, tab.Bottom);
        path.AddArc(edge.Right - corner, edge.Bottom - corner, corner, corner, 0, 90);
        path.AddArc(edge.Left, edge.Bottom - corner, corner, corner, 90, 90);
        path.AddLine(edge.Left, edge.Bottom - corner / 2, edge.Left, tab.Bottom);
        path.AddLine(edge.Left, tab.Bottom, tab.Left, tab.Bottom);
        path.CloseFigure();
        using var surface = new SolidBrush(InterfaceStyle.Card);
        g.FillPath(surface, path);
        using var pen = new Pen(InterfaceStyle.Accent, 2) { LineJoin = LineJoin.Round };
        g.DrawPath(pen, path);
    }

    private static void ModeTab(Graphics g, Rectangle bounds, string label, bool selected)
    {
        if (!selected)
        {
            using var tab = TabOutline(bounds);
            using var border = new Pen(InterfaceStyle.Button);
            g.DrawPath(border, tab);
        }
        Text(g, label, Rectangle.Inflate(bounds, -9, 0), ControlTextSize,
            selected ? InterfaceStyle.Text : InterfaceStyle.Muted, centered: true, bold: selected, minSize: ControlTextSize);
    }

    private static Color OpaqueRgb(int rgb) => Color.FromArgb(unchecked((int)0xff000000) | rgb);

    /// <summary>Wrist menu settings page. New wrist options go into the next free slot of the 4-column grid.</summary>
    private static void DrawWristSettings(Graphics g, PanelState state)
    {
        Text(g, "Wrist menu settings", new(54, 141, 440, 48), 32, InterfaceStyle.Text, bold: true);
        if (state.WristResetConfirm)
        {
            // Same confirmation as deleting a pattern: the page is replaced by the question and its two buttons.
            Button(g, WristReset, "Confirm reset");
            Button(g, WristDone, "Cancel");
            Text(g, "Reset all wrist menu settings to their defaults?\nWhich controller wears the menu stays as chosen.",
                new(54, 205, 674, 74), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize);
            using var confirmDivider = new Pen(InterfaceStyle.Button, 2);
            g.DrawLine(confirmDivider, 54, 282, 960, 282);
            return;
        }
        Button(g, WristDone, "Done");
        Button(g, WristReset, "Reset settings");
        Text(g, "Point at the wrist menu with your other hand and pull the trigger to switch modes.\nTo move it, open the SteamVR dashboard, point the laser at it and hold the trigger.\nTo resize it there, point at it and push the joystick right (bigger) or left (smaller).",
            new(54, 205, 674, 74), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize);
        using (var divider = new Pen(InterfaceStyle.Button, 2))
            g.DrawLine(divider, 54, 282, 960, 282);

        bool on = state.WristMenu != WristMenuHand.Off;
        Text(g, "Wrist menu", WristMenuToggle with { Y = WristSizeLabel.Y, Height = WristSizeLabel.Height }, ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Button(g, WristMenuToggle, state.WristMenu switch
        {
            WristMenuHand.Left => "Left controller",
            WristMenuHand.Right => "Right controller",
            _ => "Off"
        }, on);
        // Same stepper as the mode tabs: label above, "-" value "+".
        Text(g, "Size", WristSizeLabel, ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Button(g, WristSizeMinus, MinusGlyph, available: on);
        Button(g, WristSizePlus, "+", available: on);
        Text(g, $"{state.WristMenuSizePercent}%", Rectangle.FromLTRB(WristSizeMinus.Right, WristSizeMinus.Top, WristSizePlus.Left, WristSizePlus.Bottom),
            ControlTextSize, on ? InterfaceStyle.Text : InterfaceStyle.Muted, centered: true, minSize: ControlTextSize);
        WristStepper(g, WristTransparencyX, "Transparency", $"{state.WristMenuTransparency}%", on);
        WristStepper(g, WristHideAngleX, "Hide at angle", state.WristMenuHideAngle > 0 ? $"{state.WristMenuHideAngle}°" : "Off", on);

        // Second row: a stepper and a toggle; their labels are left-aligned over the control (the first is too long to centre over 206 px).
        WristStepper(g, WristPointedX, "Visibility when pointed at", state.WristMenuPointedVisibility > 0 ? $"{state.WristMenuPointedVisibility}%" : "Off", on, WristSecondRowTop, centered: false);
        Text(g, "Outline always visible", new(WristOutlineToggle.X, 387, 440, 30), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        Button(g, WristOutlineToggle, state.WristMenuOutlineAlways ? "On" : "Off", state.WristMenuOutlineAlways && on, on);
        Text(g, "Button background", new(WristBackgroundToggle.X, 387, 206, 30), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        Button(g, WristBackgroundToggle, state.WristMenuBackground ? "On" : "Off", state.WristMenuBackground && on, on);

        Text(g, "Items on the wrist menu", new(54, 489, 674, 30), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        Button(g, WristEditLayout, "Edit layout");
        Text(g, $"{WristSlots(state).Count(key => key is not null)} items on a {WristColumnsOf(state)} x {WristRowsOf(state)} grid", new(WristEditLayout.Right + 20, WristEditLayout.Y, 400, WristEditLayout.Height),
            ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
    }

    /// <summary>The hidden Experimental page: Australian mode (a toggle, outlined while on), the ceiling it stands you on, its gravity, flip time and gravity delay.</summary>
    private static void DrawExperimentalPage(Graphics g, PanelState state)
    {
        Text(g, "Experimental", new(54, 141, 440, 48), 32, InterfaceStyle.Text, bold: true);
        using (var divider = new Pen(InterfaceStyle.Button, 2))
        {
            g.DrawLine(divider, 54, 210, 960, 210);
            g.DrawLine(divider, 54, 358, 960, 358);
            g.DrawLine(divider, 54, 580, 960, 580);
        }
        Button(g, AustralianToggle, "Australian mode", state.AustralianMode);
        Text(g, "Flips you upside down around your headset. After the gravity delay, gravity pulls you up to the ceiling. While it's on, it replaces the selected mode with Space Drag.",
            new(AustralianToggle.Right + 24, AustralianToggle.Y - 4, 960 - AustralianToggle.Right - 24, 80), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize, wrap: true);
        AustralianStepper(g, AustralianStepperX, AustralianStepperY, "Ceiling height (cm)", AustralianMinus, AustralianPlus,
            state.AustralianCeilingCm < 100_000_000 ? $"{state.AustralianCeilingCm}" : $"{state.AustralianCeilingCm / 100000}km",
            "The surface you stand on. A grid shows it briefly.");
        AustralianStepper(g, AustralianStepperX2, AustralianStepperY, "Gravity", AustralianGravityMinus, AustralianGravityPlus,
            state.AustralianGravity == 0 ? "Off" : $"{state.AustralianGravity}%", "How hard it pulls you to the ceiling. Replaces Space Drag's gravity.");
        AustralianStepper(g, AustralianStepperX, AustralianStepperY2, "Flip time (ms)", AustralianFlipMinus, AustralianFlipPlus,
            state.AustralianFlipMs == 0 ? "Instant" : $"{state.AustralianFlipMs}", "How long the roll takes, on and off. Your head stays in place.");
        AustralianStepper(g, AustralianStepperX2, AustralianStepperY2, "Gravity delay (ms)", AustralianDelayMinus, AustralianDelayPlus,
            $"{state.AustralianGravityDelayMs}", "Wait after the press before gravity acts. Not before the flip ends.");
        Button(g, AustralianWristToggle, "Show in wrist menu editor", state.AustralianInWrist);
        Text(g, "Adds an Australian item to the wrist menu editor, so you can place it on the wrist menu. Turning this off takes it off the wrist menu again.",
            new(AustralianWristToggle.Right + 24, AustralianWristToggle.Y - 4, 960 - AustralianWristToggle.Right - 24, 58), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize, wrap: true);
        Button(g, AustralianInvertToggle, "Invert left/right", state.AustralianInvertLeftRight);
        // One line of hint, then the driver's stick-axes status under it (kept clear of the divider below): shown whenever the toggle is on, with or without Australian mode.
        Text(g, "Swaps left and right on the thumbsticks (moving and turning) in Australian mode.",
            new(AustralianInvertToggle.Right + 24, AustralianInvertToggle.Y - 4, 960 - AustralianInvertToggle.Right - 24, 28), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize);
        if (state.AustralianInvertLeftRight)
            Text(g, state.StickAxes > 0 ? $"Stick axes found by the driver: {state.StickAxes}" : "No thumbsticks found by the driver yet.",
                new(AustralianInvertToggle.Right + 24, AustralianInvertToggle.Y + 28, 960 - AustralianInvertToggle.Right - 24, 22), HintTextSize, InterfaceStyle.Muted, minSize: HintTextSize);
    }

    private static void AustralianStepper(Graphics g, int x, int y, string label, Rectangle minus, Rectangle plus, string value, string hint)
    {
        Text(g, label, new(x, y - 3, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Button(g, minus, MinusGlyph);
        Button(g, plus, "+");
        Text(g, value, Rectangle.FromLTRB(minus.Right, minus.Top, plus.Left, plus.Bottom), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Text(g, hint, new(plus.Right + 18, minus.Y - 4, 206, 68), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize, wrap: true);
    }

    /// <summary>Debug page: logging on/off, log export, and what to do with the zip.</summary>
    private static void DrawDebugPage(Graphics g, PanelState state)
    {
        Text(g, "Debug", new(54, 141, 440, 48), 32, InterfaceStyle.Text, bold: true);
        Button(g, DebugDone, "Done");
        using (var divider = new Pen(InterfaceStyle.Button, 2))
        {
            g.DrawLine(divider, 54, 236, 960, 236);
            g.DrawLine(divider, 54, 392, 960, 392);
        }
        Text(g, "Debug logging", new(DebugToggle.X, 250, 440, 30), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        Button(g, DebugToggle, state.DebugLogging ? "On" : "Off", state.DebugLogging);
        Button(g, DebugExport, state.DebugExporting ? "Exporting..." : "Export logs", available: !state.DebugExporting);
        if (!string.IsNullOrEmpty(state.DebugStatus))
            Text(g, state.DebugStatus, new(54, 346, 906, 30), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize);
        Text(g, "Having problems? Turn on debug logging, then do the thing that causes the problem again. After that, click Export logs and send the zip file from your Desktop to the developer.\n\nThe zip includes this app's logs, settings, connected device names and SteamVR's logs. Personal info like your Windows user name, PC name, Steam account and IP addresses is removed.",
            new(54, 410, 906, 240), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize, wrap: true);
    }

    /// <summary>
    /// Wrist menu layout page: Columns and Rows steppers, a to-scale picture of the menu grid (empty cells dashed) and the items that
    /// are not on the menu as cards. Items are dragged between the two; the item being dragged follows the pointer. Dropping on the line
    /// between two cells makes a wide button.
    /// </summary>
    private static void DrawWristLayoutEditor(Graphics g, PanelState state)
    {
        Text(g, "Wrist menu layout", new(54, 141, 440, 48), 32, InterfaceStyle.Text, bold: true);
        Button(g, WristLayoutCancel, "Cancel");
        Button(g, WristLayoutSave, "Save");
        Text(g, "Drag items from the list onto the grid. Drag a button to move it (or swap it with another one),\nor drag it back to the list to take it off the menu. Tap a listed item to put it in the first free cell.\nDrop on the line between two cells to make a wide button.",
            new(54, 205, 906, 74), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize);
        using (var divider = new Pen(InterfaceStyle.Button, 2))
            g.DrawLine(divider, 54, 282, 960, 282);

        int columns = WristColumnsOf(state), rows = WristRowsOf(state);
        var slots = WristSlots(state);
        var palette = WristLayout.Palette(slots, state.WristPatterns, state.AustralianInWrist);
        var labels = WristLayout.Catalog(state.WristPatterns, state.AustralianInWrist).ToDictionary(entry => entry.Key, entry => entry.Label, StringComparer.OrdinalIgnoreCase);
        WristDragState? drag = state.WristDrag is { Active: true } ? state.WristDrag : null;

        Text(g, "Columns", new(54, 306, 100, 30), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        WristGridStepper(g, WristColumnsMinus, WristColumnsPlus, columns, WristLayout.MinColumns, WristLayout.MaxColumns);
        Text(g, "Rows", new(392, 306, 70, 30), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        WristGridStepper(g, WristRowsMinus, WristRowsPlus, rows, WristLayout.MinRows, WristLayout.MaxRows);

        // The menu as it will look: every cell of the grid, empty ones dashed. The cell (or two cells) under a dragged item is outlined.
        float scale = WristPictureScale(columns, rows);
        int buttonRadius = Math.Max(3, (int)(Math.Min(18, WristLayout.CellHeight / 3) * scale));
        var picture = WristPicture(columns, rows);
        // Same panel and button look as the wrist menu itself, scaled.
        int panelRadius = Math.Max(4, (int)(26 * scale));
        InterfaceStyle.FillRounded(g, picture, panelRadius, InterfaceStyle.Background);
        using (var frame = InterfaceStyle.Rounded(Rectangle.Inflate(picture, -1, -1), panelRadius))
        using (var frameOutline = new Pen(InterfaceStyle.Button, Math.Max(1.5f, 3 * scale)))
            g.DrawPath(frameOutline, frame);
        var target = drag is { } dragged ? WristDropAt(dragged.Pointer, state) : new WristDropTarget(-1, false);
        using var labelBrush = new SolidBrush(InterfaceStyle.Text);
        using var dashed = new Pen(InterfaceStyle.Muted, 1.5f) { DashStyle = DashStyle.Dash };
        for (int cell = 0; cell < slots.Length; cell++)
        {
            if (WristLayout.IsSpanMarker(slots[cell])) continue; // drawn with the wide button to its left
            int span = WristSpanAt(slots, cell, columns);
            var bounds = WristPictureCell(cell, columns, rows, span);
            bool lifted = drag is { } source && source.From == cell;
            if (slots[cell] is { } key && !lifted)
            {
                InterfaceStyle.FillRounded(g, bounds, buttonRadius, InterfaceStyle.Button);
                WristMenu.DrawLabel(g, labels.GetValueOrDefault(key, key), bounds, labelBrush, scale, WristCardMinTextPixels);
                continue;
            }
            for (int part = 0; part < span; part++)
            {
                using var slot = InterfaceStyle.Rounded(Rectangle.Inflate(WristPictureCell(cell + part, columns, rows), -1, -1), buttonRadius);
                g.DrawPath(dashed, slot);
            }
        }
        if (target.Cell >= 0)
        {
            using var drop = InterfaceStyle.Rounded(Rectangle.Inflate(WristPictureCell(target.Cell, columns, rows, target.Wide ? 2 : 1), -1, -1), buttonRadius);
            if (target.Wide)
            {
                using var dropFill = new SolidBrush(Color.FromArgb(70, InterfaceStyle.Accent));
                g.FillPath(dropFill, drop);
            }
            using var dropOutline = new Pen(InterfaceStyle.Accent, 3);
            g.DrawPath(dropOutline, drop);
        }
        int used = slots.Count(key => key is not null && !WristLayout.IsSpanMarker(key));
        Text(g, used == 0 ? "The menu is empty, so the wrist menu stays hidden."
                : $"{used} of {slots.Length} cells used. Buttons keep their size: more columns or rows make the menu bigger.",
            new(54, Math.Min(picture.Bottom + 12, WristNoteTop), 626, 52), HintTextSize, used == 0 ? Color.Gold : InterfaceStyle.Text, minSize: HintTextSize, wrap: true);

        // Everything that is not on the menu yet, scrolling when it is long (many saved patterns).
        Text(g, "Not on the menu", new(WristListArea.X, 306, WristListArea.Width, 30), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        int count = Math.Min(palette.Count, WristMaxItems), scroll = WristScrollFor(state, count);
        var savedClip = g.Clip;
        g.SetClip(WristListArea);
        float cardScale = WristCardWidth / (float)WristLayout.CellWidth;
        using var mutedBrush = new SolidBrush(InterfaceStyle.Muted);
        for (int at = 0; at < count; at++)
        {
            var card = WristCard(at, scroll);
            if (card.Bottom < WristListArea.Top || card.Top > WristListArea.Bottom) continue;
            bool lifted = drag is { } source && source.From < 0 && string.Equals(source.Key, palette[at].Key, StringComparison.OrdinalIgnoreCase);
            // Like a button on the wrist menu; pattern names are user text, so they shrink to fit (down to a readable size, then are cut off).
            InterfaceStyle.FillRounded(g, card, Math.Max(3, (int)(18 * cardScale)), lifted ? InterfaceStyle.Card : InterfaceStyle.Button);
            WristMenu.DrawLabel(g, palette[at].Label, card, lifted ? mutedBrush : labelBrush, cardScale, WristCardMinTextPixels);
        }
        g.Clip = savedClip;
        if (count == 0)
            Text(g, "Every item is on the menu.", new(WristListArea.X + 4, WristListArea.Y + 8, WristListArea.Width - 8, 26), HintTextSize, InterfaceStyle.Muted, minSize: HintTextSize);
        if (WristScrollMax(count) > 0)
        {
            InterfaceStyle.FillRounded(g, WristScrollTrack, 7, Color.FromArgb(42, 42, 42));
            InterfaceStyle.FillRounded(g, WristScrollThumb(scroll, count), 5, Color.FromArgb(110, 110, 110));
        }

        // The dragged item, following the pointer.
        if (drag is { } carried)
        {
            var ghost = new Rectangle(carried.Pointer.X - 48, carried.Pointer.Y - 28, 96, 56);
            InterfaceStyle.FillRounded(g, ghost, 8, Color.FromArgb(215, InterfaceStyle.Button));
            using var ghostPath = InterfaceStyle.Rounded(Rectangle.Inflate(ghost, -1, -1), 8);
            using var ghostOutline = new Pen(InterfaceStyle.Accent, 2.5f);
            g.DrawPath(ghostOutline, ghostPath);
            Text(g, labels.GetValueOrDefault(carried.Key, carried.Key), Rectangle.Inflate(ghost, -4, 0), 15, InterfaceStyle.Text, centered: true, bold: true, minSize: 8);
        }
    }

    private static void WristGridStepper(Graphics g, Rectangle minus, Rectangle plus, int value, int min, int max)
    {
        Button(g, minus, MinusGlyph, available: value > min);
        Button(g, plus, "+", available: value < max);
        Text(g, $"{value}", Rectangle.FromLTRB(minus.Right, minus.Top, plus.Left, plus.Bottom), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
    }

    /// <summary>Standard stepper on the wrist page: label above, "−" value "+".</summary>
    private static void WristStepper(Graphics g, int x, string label, string value, bool enabled, int top = WristFirstRowTop, bool centered = true)
    {
        Text(g, label, centered ? WristStepperLabel(x, top) : new(x, top - 34, 440, 30), ControlTextSize, InterfaceStyle.Text, centered: centered, minSize: ControlTextSize);
        var minus = WristStepperMinus(x, top);
        var plus = WristStepperPlus(x, top);
        Button(g, minus, MinusGlyph, available: enabled);
        Button(g, plus, "+", available: enabled);
        Text(g, value, Rectangle.FromLTRB(minus.Right, minus.Top, plus.Left, plus.Bottom),
            ControlTextSize, enabled ? InterfaceStyle.Text : InterfaceStyle.Muted, centered: true, minSize: ControlTextSize);
    }

    private static void DrawCenterColorPicker(Graphics g, int rgb, int transparency, int size, bool scaleWithDistance, bool discardPrompt)
    {
        Text(g, "Accent color", new(286, 141, 500, 44), 32, InterfaceStyle.Text, bold: true);
        string[] labels = ["Red", "Green", "Blue"];
        for (int channel = 0; channel < labels.Length; channel++)
        {
            var bounds = ColorChannel(channel);
            int shift = (2 - channel) * 8;
            int mask = 255 << shift;
            int value = (rgb & mask) >> shift;
            int baseRgb = rgb & ~mask;
            Text(g, labels[channel], new(286, bounds.Y, 100, bounds.Height), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
            Text(g, value.ToString(), new(863, bounds.Y, 70, bounds.Height), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
            using var gradient = new LinearGradientBrush(bounds, OpaqueRgb(baseRgb), OpaqueRgb(baseRgb | mask), 0f);
            using var shape = InterfaceStyle.Rounded(bounds, 7);
            g.FillPath(gradient, shape);
            DrawColorSliderThumb(g, bounds, value / 255f);
        }
        var alphaBounds = ColorChannel(TransparencyChannel);
        Text(g, "Transparency applies to the center marker and flight line.\nSize applies only to the center marker.", new(286, alphaBounds.Y - 62, 674, 54), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize);
        Text(g, "Transparency", new(286, alphaBounds.Y, 178, alphaBounds.Height), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        Text(g, $"{transparency}%", new(863, alphaBounds.Y, 70, alphaBounds.Height), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        using var checker = new HatchBrush(HatchStyle.LargeCheckerBoard, Color.FromArgb(115, 115, 115), Color.FromArgb(65, 65, 65));
        using var track = InterfaceStyle.Rounded(alphaBounds, 7);
        g.FillPath(checker, track);
        using var alphaGradient = new LinearGradientBrush(alphaBounds, OpaqueRgb(rgb), Color.FromArgb(0, OpaqueRgb(rgb)), 0f);
        g.FillPath(alphaGradient, track);
        DrawColorSliderThumb(g, alphaBounds, transparency / 100f);
        var sizeBounds = ColorChannel(SizeChannel);
        Text(g, "Size", new(286, sizeBounds.Y, 178, sizeBounds.Height), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        Text(g, $"{size}%", new(863, sizeBounds.Y, 85, sizeBounds.Height), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        InterfaceStyle.FillRounded(g, sizeBounds, 7, InterfaceStyle.Button);
        DrawColorSliderThumb(g, sizeBounds, (size - MinCenterSize) / (float)(MaxCenterSize - MinCenterSize));

        using var preview = InterfaceStyle.Rounded(new Rectangle(286, 540, 70, 48), 8);
        g.FillPath(checker, preview);
        using var previewColor = new SolidBrush(Color.FromArgb((100 - transparency) * 255 / 100, OpaqueRgb(rgb)));
        g.FillPath(previewColor, preview);
        Text(g, $"#{rgb:X6}", new(374, 540, 180, 48), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        Text(g, "Scale with distance", new(502, 540, 232, 48), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        Button(g, ScaleCenterWithDistance, scaleWithDistance ? "On" : "Off", scaleWithDistance);
        if (discardPrompt)
        {
            Text(g, "Discard changes?", new(286, 612, 280, 48), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
            Button(g, CancelColorPicker, "Discard");
            Button(g, CloseColorPicker, "Keep editing");
            return;
        }
        Button(g, CancelColorPicker, "Cancel");
        Button(g, CloseColorPicker, "Save");
    }

    private static void DrawColorSliderThumb(Graphics g, Rectangle bounds, float fraction)
    {
        float x = bounds.Left + fraction * (bounds.Width - 1);
        using var edge = new Pen(Color.Black, 5);
        using var highlight = new Pen(Color.White, 2);
        g.DrawLine(edge, x, bounds.Top - 2, x, bounds.Bottom + 2);
        g.DrawLine(highlight, x, bounds.Top - 2, x, bounds.Bottom + 2);
    }

    private static void Button(Graphics g, Rectangle bounds, string label, bool selected = false, bool available = true, int textSize = ControlTextSize)
    {
        DrawButtonFace(g, bounds, available ? InterfaceStyle.Button : InterfaceStyle.Card, selected);
        void DrawLabel(Graphics target)
        {
            if (label is "+" or MinusGlyph)
            {
                // Stepper symbols: bigger and bold (muted when the button is unavailable).
                int symbolSize = Math.Min(34, bounds.Height - 8);
                Text(target, label, Rectangle.Inflate(bounds, -2, -2), symbolSize, available ? InterfaceStyle.Text : InterfaceStyle.Muted, centered: true, bold: true, minSize: ControlTextSize);
            }
            else
                Text(target, label, Rectangle.Inflate(bounds, -4, -2), textSize, available ? InterfaceStyle.Text : InterfaceStyle.Muted, centered: true, minSize: textSize);
        }
        DrawLabel(g);
        if (destructiveTargets.Contains(bounds) && label.Length > 0) destructiveContent[bounds] = DrawLabel;
    }

    private static void DrawButtonFace(Graphics g, Rectangle bounds, Color face, bool selected)
    {
        InterfaceStyle.FillRounded(g, bounds, 9, face);
        if (!selected) return;
        Rectangle outline = Rectangle.Inflate(bounds, -1, -1);
        using var path = InterfaceStyle.Rounded(outline, 8);
        using var pen = new Pen(fixedPurple ? InterfaceStyle.Purple : InterfaceStyle.Accent, 2);
        g.DrawPath(pen, path);
    }
    /// <summary>Set while the custom pattern editor draws: it keeps the original purple instead of the accent colour.</summary>
    private static bool fixedPurple;
    private const int HeaderCoordinatesLeft = 468, HeaderCoordinatesWidth = 262, HeaderBindingsLeft = 738, HeaderRight = 990;

    /// <summary>Fixed-size text that did not fit its box (cut off with an ellipsis). Checked by the self-test.</summary>
    internal static readonly List<string> TextOverflows = [];

    private static void Text(Graphics g, string value, Rectangle bounds, int size, Color color,
        bool centered = false, bool bold = false, int minSize = 12, bool right = false, bool wrap = false)
    {
        var style = bold ? FontStyle.Bold : FontStyle.Regular;
        using var brush = new SolidBrush(color);
        using var format = new StringFormat
        {
            Alignment = centered ? StringAlignment.Center : right ? StringAlignment.Far : StringAlignment.Near,
            LineAlignment = centered ? StringAlignment.Center : StringAlignment.Near,
            Trimming = StringTrimming.EllipsisCharacter
        };
        if (!wrap && !value.Contains('\n')) format.FormatFlags |= StringFormatFlags.NoWrap;
        for (int fontSize = size; ; fontSize--)
        {
            using var font = new Font("Segoe UI", fontSize, style, GraphicsUnit.Pixel);
            SizeF measured = g.MeasureString(value, font, new SizeF(bounds.Width, 10000), format,
                out int fitted, out _);
            bool fits = fitted == value.Length && measured.Width <= bounds.Width && measured.Height <= bounds.Height;
            if (fontSize <= Math.Min(size, minSize) || fits)
            {
                // Fixed-size text (minSize >= size) never shrinks; record anything that gets cut off so the self-test catches it.
                if (!fits && minSize >= size) TextOverflows.Add($"\"{value}\" at {size}px in {bounds.Width}x{bounds.Height}");
                g.DrawString(value, font, brush, bounds, format);
                return;
            }
        }
    }

    public void SavePreview(string path) => Frame.Save(path, ImageFormat.Png);

    public void Dispose()
    {
        vrFrame.Dispose();
        Frame.Dispose();
        logo.Dispose();
    }
}

/// <summary>
/// Pixel scrolling for a list, shared by the wrist item list and the point table: eased glides (cubic ease-out), a draggable
/// scrollbar thumb, dragging the list itself (past a few pixels the press stops being a click) and the mouse wheel.
/// Pointer input comes from the desktop mouse or the VR pointer; each press remembers which, so the other cannot end it.
/// </summary>
internal sealed class SmoothScroll
{
    public const int GlideMs = 150;
    public const float DragThreshold = 6, WheelPixels = 81;
    private float from, target, thumbOffset;
    private long start;
    private bool animating, thumbDrag, thumbInVr;
    private (bool InVr, float StartY, float StartOffset, bool Dragging)? press;

    public float Offset { get; private set; }
    public int Pixels => (int)MathF.Round(Offset);
    /// <summary>Where the list is heading (the offset itself when idle).</summary>
    public float Target => animating ? target : Offset;

    /// <summary>Scrolls to an offset (clamped to 0..max), directly or with the ease-out glide.</summary>
    public void To(float value, float max, bool animate = true)
    {
        target = Math.Clamp(value, 0, Math.Max(0, max));
        from = Offset;
        start = Environment.TickCount64;
        animating = animate && target != Offset;
        if (!animating) Offset = target;
    }

    /// <summary>Per-frame step; also pulls the offset back in when the list got shorter.</summary>
    public void Advance(float max)
    {
        if (animating)
        {
            float u = Math.Clamp((Environment.TickCount64 - start) / (float)GlideMs, 0, 1);
            Offset = from + (target - from) * (1 - MathF.Pow(1 - u, 3));
            if (u >= 1)
            {
                Offset = target;
                animating = false;
            }
        }
        if (Offset > Math.Max(0, max)) To(max, max, false);
    }

    public void Wheel(int delta, float max) => To(Target - Math.Sign(delta) * WheelPixels, max);

    /// <summary>Press on the scrollbar: on the thumb it starts a drag, on the track the thumb glides there, centred on the pointer.</summary>
    public void PressThumb(bool inVr, float y, Rectangle thumb, Rectangle track, float max)
    {
        if (y >= thumb.Top && y < thumb.Bottom)
        {
            thumbOffset = y - thumb.Top;
            thumbDrag = true;
            thumbInVr = inVr;
            To(Offset, max, false);
        }
        else To(Math.Clamp((y - track.Top - thumb.Height / 2f) / Math.Max(1, track.Height - thumb.Height), 0, 1) * max, max);
    }

    /// <summary>Press inside the list: a later move of more than <see cref="DragThreshold"/> pixels drags the list.</summary>
    public void PressList(bool inVr, float y) => press = (inVr, y, Offset, false);

    /// <summary>Pointer moved: follows a thumb drag or a list drag started by the same kind of pointer.</summary>
    public void Move(bool inVr, float y, Rectangle track, int thumbHeight, float max)
    {
        if (thumbDrag && thumbInVr == inVr && max > 0)
            To(Math.Clamp((y - track.Top - thumbOffset) / Math.Max(1, track.Height - thumbHeight), 0, 1) * max, max, false);
        if (press is { } p && p.InVr == inVr)
        {
            if (!p.Dragging && MathF.Abs(y - p.StartY) > DragThreshold) press = p = p with { Dragging = true };
            if (p.Dragging) To(p.StartOffset - (y - p.StartY), max, false);
        }
    }

    /// <summary>Pointer released. True when that release ended a drag and must not count as a click.</summary>
    public bool Release(bool inVr)
    {
        bool swallow = false;
        if (thumbDrag && thumbInVr == inVr) { thumbDrag = false; swallow = true; }
        if (press is { } p && p.InVr == inVr) { press = null; swallow |= p.Dragging; }
        return swallow;
    }

    /// <summary>Drops any press of one pointer kind (mouse capture lost, VR dashboard closed).</summary>
    public void Cancel(bool inVr) => Release(inVr);
}
