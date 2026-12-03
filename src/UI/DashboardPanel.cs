// Dashboard panel core: layout rectangles and constants, button lists, bitmap fields.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed partial class DashboardPanel : IDisposable
{
    public const int Width = 1024, Height = 780;
    /// <summary>The app logo is a button: it opens and closes the Info page. The picture is drawn exactly in this rectangle.</summary>
    // Vertically centred on the title's drawn glyphs (measured: y 27 to 63 in the 39 px bold title, centre 45), not on the title and subtitle together.
    private static readonly Rectangle Logo = new(34, 12, 66, 66);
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
    // The Gimmicks tab (the fifth top tab) is a view, not a mode: a list of gimmicks on the left (same places and rail as the Teleport tab's list) and the
    // picked one's page to its right on the teleport pages' column grid (x 286 / 520 / 754). The page is settings only: no button turns a gimmick on or off (only the wrist menu does).
    // Add a gimmick: an entry in Gimmicks.All (name, hint, hit test, drawing); the list, the heading and the wrist hint here read it. Idle Bobbing sits after them (Gimmicks.Pages).
    // Australian Mode (the first): four steppers (label above, "-" value "+", a hint under) and the invert toggle.
    public const int MaxGimmicks = 8;
    private const int GimmickColumn0 = 286, GimmickColumn1 = 520, GimmickColumn2 = 754, GimmickRow0 = 330, GimmickRow1 = 498;
    // Spiderman's page has three rows, so its second and third sit closer than the other pages' rows.
    private const int SpidermanRow1 = 470, SpidermanRow2 = 612;
    private static readonly Rectangle AustralianInvertToggle = new(GimmickColumn1, GimmickRow1, 206, ModeControlHeight);
    private static readonly (int X, int Y, string Label, string Hint, DashboardAction Down, DashboardAction Up)[] AustralianSteppers =
    [
        (GimmickColumn0, GimmickRow0, "Ceiling height (cm)", "The surface you stand on (shared). A grid shows it briefly.", DashboardAction.AustralianCeilingDown, DashboardAction.AustralianCeilingUp),
        (GimmickColumn1, GimmickRow0, "Gravity", "How hard it pulls you to the ceiling. Replaces Space Drag's gravity.", DashboardAction.AustralianGravityDown, DashboardAction.AustralianGravityUp),
        (GimmickColumn2, GimmickRow0, "Flip time (ms)", "How long the roll takes, on and off. Your head stays in place.", DashboardAction.AustralianFlipDown, DashboardAction.AustralianFlipUp),
        (GimmickColumn0, GimmickRow1, "Gravity delay (ms)", "Wait after the press before gravity acts. Not before the flip ends.", DashboardAction.AustralianDelayDown, DashboardAction.AustralianDelayUp)
    ];
    // Spiderman Mode (the second): the Place walls button with its placed count, the flip time and gravity delay steppers, and a second row with the wall walk toggle,
    // the lock sticks toggle and the walk speed stepper (each with a hint under it), then a line about switching walls.
    private static readonly Rectangle SpidermanWallsButton = new(GimmickColumn0, GimmickRow0, 206, ModeControlHeight);
    private static readonly Rectangle SpidermanWalkToggle = new(GimmickColumn0, SpidermanRow1, 206, ModeControlHeight);
    private static readonly Rectangle SpidermanLockToggle = new(GimmickColumn1, SpidermanRow1, 206, ModeControlHeight);
    private static readonly Rectangle SpidermanSwitchLine = new(GimmickColumn1, SpidermanRow2, 440, 72);
    private static readonly (int X, int Y, string Label, string Hint, DashboardAction Down, DashboardAction Up)[] SpidermanSteppers =
    [
        (GimmickColumn1, GimmickRow0, "Flip time (ms)", "How long each turn takes.", DashboardAction.SpidermanFlipDown, DashboardAction.SpidermanFlipUp),
        (GimmickColumn2, GimmickRow0, "Gravity delay (ms)", "Wait after the press before gravity acts.", DashboardAction.SpidermanDelayDown, DashboardAction.SpidermanDelayUp),
        (GimmickColumn2, SpidermanRow1, "Walk speed (m/s)", "How fast the left stick walks you.", DashboardAction.SpidermanWalkSpeedDown, DashboardAction.SpidermanWalkSpeedUp),
        (GimmickColumn0, SpidermanRow2, "Ceiling height (cm)", "Shared. Below 100 = off.", DashboardAction.SpidermanCeilingDown, DashboardAction.SpidermanCeilingUp)
    ];
    // Direct Walk (the third gimmick): the walk speed and turn speed steppers on the first row and the lock sticks toggle under them.
    private static readonly Rectangle DirectWalkLockToggle = new(GimmickColumn0, GimmickRow1, 206, ModeControlHeight);
    private static readonly (int X, int Y, string Label, string Hint, DashboardAction Down, DashboardAction Up)[] DirectWalkSteppers =
    [
        (GimmickColumn0, GimmickRow0, "Walk speed (m/s)", "How fast the left stick walks you.", DashboardAction.DirectWalkSpeedDown, DashboardAction.DirectWalkSpeedUp),
        (GimmickColumn1, GimmickRow0, "Turn speed", "How fast the right stick turns you.", DashboardAction.DirectWalkTurnDown, DashboardAction.DirectWalkTurnUp)
    ];
    // Idle Bobbing (the fourth page, not a gimmick: see Gimmicks.Pages): its on/off button and the intensity and time steppers in one row.
    private static readonly Rectangle BobbingToggle = new(GimmickColumn0, GimmickRow0, 206, ModeControlHeight);
    private static readonly (int X, int Y, string Label, string Hint, DashboardAction Down, DashboardAction Up)[] BobbingSteppers =
    [
        (GimmickColumn1, GimmickRow0, "Bobbing intensity", "How far you rise and fall, in cm.", DashboardAction.HoverIntensityDown, DashboardAction.HoverIntensityUp),
        (GimmickColumn2, GimmickRow0, "Bobbing time", "Seconds for one up and down.", DashboardAction.BobbingTimeDown, DashboardAction.BobbingTimeUp)
    ];
    private static Rectangle GimmickMinus(int x, int y) => new(x, y, 48, ModeControlHeight);
    private static Rectangle GimmickPlus(int x, int y) => new(x + 158, y, 48, ModeControlHeight);
    // The Info page (opened by the logo, a view like Settings): a list of topics on the left (same rail as the Gimmicks list, a little tighter so
    // twelve fit) and the picked topic's text on the right. A topic longer than the page scrolls.
    public const int MaxInfoTopics = 12;
    private const int InfoBodyTop = 204, InfoBodyBottom = 680, InfoParagraphGap = 10;
    internal static readonly Rectangle InfoHeading = new(286, 141, 674, 44), InfoBody = new(286, InfoBodyTop, 674, InfoBodyBottom - InfoBodyTop);
    internal static Rectangle InfoTab(int index) => new(43, 153 + index * 44, 165, 40);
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
            columns, rows, state.WristPatterns);
    }
    internal static List<WristEntry> WristPalette(PanelState state) => WristLayout.Palette(WristSlots(state), state.WristPatterns);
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
    internal const int ControlTextSize = 20;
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
    // The top tabs; Gimmicks (last) has no mode: it is a view like Settings.
    private static readonly (string Label, TeleportMode? Mode, DashboardAction Action)[] Modes =
    [
        ("Space Drag", TeleportMode.SpaceDrag, DashboardAction.SpaceDrag),
        ("3D Space Drag", TeleportMode.ControllerTurn, DashboardAction.ControllerTurn),
        ("Flight Mode", TeleportMode.Fly, DashboardAction.Fly),
        ("Teleport", TeleportMode.Normal, DashboardAction.Normal),
        ("Gimmicks", null, DashboardAction.Gimmicks)
    ];
    private const int TeleportTabIndex = 3, GimmicksTabIndex = 4;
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

    /// <summary>The five top tabs share the 960 px row (x 32 to 992) evenly, 4 px apart.</summary>
    private static Rectangle Mode(int index)
    {
        const double gap = 4, width = (960 - 4 * gap) / 5;
        return Rectangle.FromLTRB(32 + (int)Math.Round(index * (width + gap)), 88, 32 + (int)Math.Round(index * (width + gap) + width), 141);
    }
    /// <summary>True while the Gimmicks page is shown (Settings, being the other view, wins if both were somehow set).</summary>
    private static bool GimmicksShown(PanelState state) => state.GimmicksOpen && !state.SettingsOpen && !state.InfoOpen;
    private static Rectangle TeleportTab(int index) => new(43, 153 + index * 58, 165, 50);
    private static Rectangle Minus(int x) => new(x, 395, 48, ModeControlHeight);
    private static Rectangle Plus(int x) => new(x + 158, 395, 48, ModeControlHeight);
    private readonly Bitmap logo = new(InterfaceStyle.LogoPath);
    private readonly Bitmap vrFrame = new(Width, Height, PixelFormat.Format32bppArgb);
    private readonly byte[] pixels = new byte[Width * Height * 4];
    public Bitmap Frame { get; } = new(Width, Height, PixelFormat.Format32bppArgb);

}
