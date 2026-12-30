// WristMenu, WristLayout, WristEntry, WristToggle.
using System.Drawing.Drawing2D;
using System.Numerics;

internal enum WristMenuHand { Off, Left, Right }

/// <summary>
/// Optional wrist menu items that switch one option on or off for every mode that has it. Saved layouts store the names: append new values at the end, never rename or reorder.
/// NextWall is a button, not a gimmick: it turns Spiderman mode to its next wall and is only available while that mode is on. The four Roll values are Snap Roll's buttons: they work in every mode with no gimmick on, and are never on.
/// RubberBand is the Rubber Band gimmick's button (a Gimmicks.All entry, in the catalog right after Spiderman, before Direct walk, not in the default menu); Freeze and Swing (Gimmicks.All too, after Direct walk) are optional as well. ResetOffset is the Offset button: it cycles the picked Reset Offset slot, is on while one is picked and is greyed with the flip gimmicks.
/// </summary>
internal enum WristToggle { IdleBobbing, FloorBounce, CeilingBounce, Walls, Boundaries, Australian, Spiderman, NextWall, DirectWalk, Upright, SmoothReset, RollForward45, RollBack45, RollForward90, RollBack90, RubberBand, ResetOffset, Freeze, Swing }

/// <summary>What the toggle buttons show: one bit per <see cref="WristToggle"/> that is on, the label of the walls button, one bit per toggle that is unavailable (greyed, never outlined) while a gimmick is on, the label of the Offset button ("Offset" or "Offset N"), and whether the mode buttons are unavailable too (Freeze).</summary>
internal readonly record struct WristToggleState(int OnMask, string? WallsLabel, int UnavailableMask = 0, string? OffsetLabel = null, bool ModesUnavailable = false)
{
    public static int Bit(WristToggle toggle) => 1 << (int)toggle;
    public bool IsOn(WristToggle toggle) => (OnMask & Bit(toggle)) != 0 && !IsUnavailable(toggle);
    public bool IsUnavailable(WristToggle toggle) => (UnavailableMask & Bit(toggle)) != 0;
    /// <summary>Whether a button is greyed out: a toggle by its bit, a mode or saved pattern by <see cref="ModesUnavailable"/>.</summary>
    public bool IsUnavailable(WristEntry entry) => entry.Toggle is WristToggle toggle ? IsUnavailable(toggle) : ModesUnavailable;
    public string LabelFor(WristEntry entry) => entry.Toggle == WristToggle.ResetOffset && OffsetLabel is not null ? OffsetLabel
        : entry.Toggle == WristToggle.Walls && WallsLabel is not null ? WallsLabel : entry.Label;
}

/// <summary>
/// The wrist overlay: a small panel of mode buttons attached to one controller.
/// Pure layout and geometry (the drawing is in WristMenu.Render.cs); OpenVr owns the overlay and Program owns the interaction state.
/// </summary>
internal static partial class WristMenu
{
    /// <summary>Size is a percentage of the 16 cm base width (the width of the default 4 x 2 grid).</summary>
    public const int MinSizePercent = 10, MaxSizePercent = 250, SizeStepPercent = 5;
    /// <summary>Transparency in percent (0 = solid); the panel never goes fully invisible.</summary>
    public const int MaxTransparency = 90;
    /// <summary>Hide-at-angle in degrees: 0 = off, otherwise MinHideAngle..MaxHideAngle.</summary>
    public const int MinHideAngle = 10, MaxHideAngle = 90, HideAngleStep = 5;
    /// <summary>The default hide angle and the default transparency while pointed at (the same values the settings, the fields and the panel state start with).</summary>
    public const int DefaultHideAngle = 60, DefaultPointedTransparency = 10;
    /// <summary>Hide-at-angle fades across this many degrees, centred on the chosen angle.</summary>
    public const float HideFadeRange = 20;
    /// <summary>How fast the angle fade follows (full fade per second), so tracking jitter can't make it shimmer.</summary>
    public const float FadePerSecond = 5;
    /// <summary>Below this fade the menu is too faint to click.</summary>
    public const float ClickableFade = .5f;

    /// <summary>Angle in degrees between the panel's front and the direction to the eyes (0 = facing them).</summary>
    public static float ViewAngle(Matrix34 panel, Vector3 eye)
    {
        var toEye = eye - panel.Position;
        if (toEye.LengthSquared() < 1e-8f) return 0;
        float cos = Vector3.Dot(Vector3.Normalize(toEye), panel.Rotate(Vector3.UnitZ));
        return MathF.Acos(Math.Clamp(cos, -1, 1)) * 180 / MathF.PI;
    }

    /// <summary>
    /// Target visibility for hide-at-angle: 1 when facing the eyes, fading linearly to 0 across
    /// <see cref="HideFadeRange"/> degrees centred on the angle. Always 1 when the option is off.
    /// </summary>
    public static float AngleFade(int hideAngle, float viewAngle) => hideAngle <= 0 ? 1
        : Math.Clamp((hideAngle + HideFadeRange / 2 - viewAngle) / HideFadeRange, 0, 1);

    /// <summary>Moves the current fade toward its target at <see cref="FadePerSecond"/>.</summary>
    public static float StepFade(float current, float target, float seconds)
    {
        float step = FadePerSecond * Math.Max(0, seconds);
        return current < target ? Math.Min(target, current + step) : Math.Max(target, current - step);
    }

    /// <summary>Time the opacity takes to change between the normal and the pointed-at value.</summary>
    public const int PointedFadeMs = 250;
    /// <summary>Transparency while pointed at, kept between 0 and the Transparency setting (never more transparent than normal).</summary>
    public static int LimitPointed(int pointedTransparency, int transparency) => Math.Clamp(pointedTransparency, 0, Math.Clamp(transparency, 0, MaxTransparency));
    /// <summary>
    /// The saved pointed-at transparency. A file that has it is only limited; older files are converted once:
    /// solid flag (true = 0, false = Transparency), visibility (0 = Off = Transparency, else 100 - visibility), none = <see cref="DefaultPointedTransparency"/> (limited to Transparency).
    /// </summary>
    public static int PointedTransparencyFor(int transparency, int? saved, int? legacyVisibility, bool? legacySolid)
    {
        int normal = Math.Clamp(transparency, 0, MaxTransparency);
        int value = saved ?? (legacySolid is bool solid ? (solid ? 0 : normal)
            : legacyVisibility is int visibility ? (visibility > 0 ? 100 - Math.Min(visibility, 100) : normal) : DefaultPointedTransparency);
        return LimitPointed(value, normal);
    }
    /// <summary>Moves the 0..1 pointed-at blend toward 1 (pointed) or 0 over <see cref="PointedFadeMs"/>, landing exactly on the end.</summary>
    public static float StepPointedBlend(float current, bool pointed, float seconds)
    {
        float step = Math.Max(0, seconds) * 1000f / PointedFadeMs;
        return pointed ? Math.Min(1f, current + step) : Math.Max(0f, current - step);
    }
    /// <summary>Menu opacity before the hide-at-angle fade: the normal opacity mixed with the pointed-at one by the blend (0..1).</summary>
    public static float BaseOpacity(int transparency, int pointedTransparency, float blend)
    {
        float normal = 1 - transparency / 100f, pointedValue = 1 - pointedTransparency / 100f;
        return normal + (pointedValue - normal) * Math.Clamp(blend, 0f, 1f);
    }

    public static int StepHideAngle(int angle, bool up) => up
        ? (angle <= 0 ? MinHideAngle : Math.Min(MaxHideAngle, angle + HideAngleStep))
        : (angle <= MinHideAngle ? 0 : angle - HideAngleStep);
    /// <summary>Width in metres of the default 4 x 2 grid; bigger grids grow from there (each button keeps its size).</summary>
    public static float WidthFor(int sizePercent) => .16f * sizePercent / 100f;
    public static float WidthFor(int sizePercent, WristLayout layout) => WidthFor(sizePercent) * layout.TextureWidth / WristLayout.DefaultTextureWidth;
    public static float HeightFor(float width, WristLayout layout) => width * layout.TextureHeight / layout.TextureWidth;

    internal const int Margin = 14, Gap = 10;
    /// <summary>Label on the wrist, full name in the app's settings, mode, and the action that selects it.</summary>
    internal static readonly (string Label, string Name, TeleportMode Mode, DashboardAction Action)[] Items =
    [
        ("Space Drag", "Space Drag", TeleportMode.SpaceDrag, DashboardAction.SpaceDrag),
        ("3D Space Drag", "3D Space Drag", TeleportMode.SpaceDrag3D, DashboardAction.ControllerTurn),
        ("Flight", "Flight Mode", TeleportMode.Flight, DashboardAction.Fly),
        ("Teleport", "Single Teleport", TeleportMode.Teleport, DashboardAction.Normal),
        ("Circle", "Circle Teleport", TeleportMode.Circle, DashboardAction.Circle),
        ("Sweep", "Sweep Teleport", TeleportMode.Sweep, DashboardAction.Sweep)
    ];

    /// <summary>Optional global toggles (hidden until the user adds them): label on the wrist and name in the editor.</summary>
    internal static readonly (WristToggle Toggle, string Label, string Name)[] Toggles =
    [
        (WristToggle.IdleBobbing, "Idle bobbing", "Idle bobbing"),
        (WristToggle.FloorBounce, "Floor bounce", "Floor bounce"),
        (WristToggle.CeilingBounce, "Ceiling bounce", "Ceiling bounce"),
        (WristToggle.Walls, "Place walls", "Place walls"),
        (WristToggle.Boundaries, "Show boundaries", "Show boundaries"),
        // Every gimmick of the registry (Australian's key is unchanged), so a new gimmick lands in the editor list by itself.
        .. Gimmicks.All.Select(gimmick => (gimmick.Toggle, gimmick.WristLabel, gimmick.WristLabel)),
        (WristToggle.NextWall, "Next wall", "Next wall"),
        (WristToggle.Upright, "Upright", "Upright"),
        (WristToggle.SmoothReset, "Smooth reset", "Smooth reset"),
        (WristToggle.ResetOffset, "Offset", "Reset offset"),
        (WristToggle.RollForward45, "+45°", "Roll +45°"),
        (WristToggle.RollBack45, "−45°", "Roll −45°"),
        (WristToggle.RollForward90, "+90°", "Roll +90°"),
        (WristToggle.RollBack90, "−90°", "Roll −90°")
    ];

    public static int Count => Items.Length;
    public static DashboardAction ActionAt(int index) => Items[index].Action;
    public static DashboardAction ActionFor(TeleportMode mode) => Items.FirstOrDefault(item => item.Mode == mode).Action;

    /// <summary>A pose just in front of the panel (same size and orientation).</summary>
    public static Matrix34 InFront(Matrix34 panelRelative, float distance) => Multiply(panelRelative,
        Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new Vector3(0, 0, distance)));

    /// <summary>Highlight placement relative to the wrist controller: over the button, just in front of the panel.</summary>
    public static Matrix34 HighlightPose(Matrix34 panelRelative, float width, int index, WristLayout layout) =>
        OverButton(panelRelative, width, index, layout, .0015f);

    /// <summary>
    /// Pressed-button sprite placement: over the button, .0002 in front of the panel (behind the highlight and outline).
    /// Its width in metres is <see cref="SelectedOutlineWidth"/> (same texture geometry).
    /// </summary>
    public static Matrix34 ButtonPose(Matrix34 panelRelative, float width, int index, WristLayout layout) =>
        OverButton(panelRelative, width, index, layout, .0002f);

    private static Matrix34 OverButton(Matrix34 panelRelative, float width, int index, WristLayout layout, float distance)
    {
        var b = layout.Bounds(index);
        var uv = new Vector2((b.X + b.Width / 2f) / layout.TextureWidth, (b.Y + b.Height / 2f) / layout.TextureHeight);
        return Multiply(panelRelative, Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ,
            new Vector3((uv.X - .5f) * width, (.5f - uv.Y) * HeightFor(width, layout), distance)));
    }

    public static float HighlightWidth(float panelWidth, int index, WristLayout layout) => panelWidth * layout.Bounds(index).Width / layout.TextureWidth;

    /// <summary>Extra pixels around a button in the selected-outline texture: room for the glow. Two pads always fit in the <see cref="Gap"/>, so neighbouring glows never overlap.</summary>
    public const int OutlinePad = 5;

    /// <summary>Slot of the button that shows the selected outline (the active mode, or the active pattern's own button), or -1.</summary>
    public static int SelectedSlot(TeleportMode? active, WristLayout layout, string? activePattern = null)
    {
        // The active pattern lights its own button (there is no generic Custom button any more).
        foreach (int i in layout.Items)
        {
            var entry = layout.Entries[i];
            if (entry.IsToggle) continue;
            bool selected = entry.IsPattern
                ? active == TeleportMode.Custom && string.Equals(entry.Pattern, activePattern, StringComparison.OrdinalIgnoreCase)
                : entry.Mode == active;
            if (selected) return i;
        }
        return -1;
    }

    /// <summary>Fills <paramref name="slots"/> with every outlined button (the selected mode or pattern, then each toggle that is on); returns how many.</summary>
    /// <summary>True when at least one button is drawn lit (the mode or pattern that is active, or a toggle that is on): only then the pattern clock has to run for the wrist menu.</summary>
    public static bool AnyLit(TeleportMode? active, WristLayout layout, string? activePattern, WristToggleState toggles)
    {
        if (!toggles.ModesUnavailable && SelectedSlot(active, layout, activePattern) >= 0) return true;
        foreach (int i in layout.Items)
            if (layout.Entries[i].Toggle is WristToggle toggle && toggles.IsOn(toggle)) return true;
        return false;
    }

    public static int SelectedSlots(int[] slots, TeleportMode? active, WristLayout layout, string? activePattern, WristToggleState toggles)
    {
        int count = 0, selected = SelectedSlot(active, layout, activePattern);
        if (selected >= 0 && !toggles.ModesUnavailable) slots[count++] = selected;
        foreach (int i in layout.Items)
            if (layout.Entries[i].Toggle is WristToggle toggle && toggles.IsOn(toggle) && count < slots.Length) slots[count++] = i;
        return count;
    }

    public static float SelectedOutlineWidth(float panelWidth, int slot, WristLayout layout) =>
        panelWidth * (layout.Bounds(slot).Width + 2 * OutlinePad) / layout.TextureWidth;

    /// <summary>Where the pointer dot sits relative to the wrist controller: on the panel at the hit point, slightly in front.</summary>
    public static Matrix34 CursorPose(Matrix34 panelRelative, float width, float height, Vector2 uv) => Multiply(panelRelative,
        Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ,
            new Vector3((uv.X - .5f) * width, (.5f - uv.Y) * height, .003f)));

    /// <summary>
    /// Default placement relative to the controller (OpenVR controller space: -Z forward, +Y up), as row-major 3x4 matrices.
    /// Shared arrays: the settings use them as their defaults.
    /// </summary>
    public static readonly float[] DefaultLeftPose =
    [
        0.88250923f, -0.29107943f, -0.36939162f, -0.035188854f,
        0.2608454f, -0.35060993f, 0.8994623f, 0.030813336f,
        -0.39132732f, -0.8901379f, -0.23348978f, 0.06905872f
    ];

    public static readonly float[] DefaultRightPose =
    [
        0.9058363f, -0.012356594f, 0.42344773f, 0.03610009f,
        -0.4058119f, -0.31214374f, 0.85900116f, 0.015479431f,
        0.121562235f, -0.94995457f, -0.28776556f, 0.06183994f
    ];

    public static Matrix34 DefaultPose(WristMenuHand hand)
    {
        float[] v = hand == WristMenuHand.Right ? DefaultRightPose : DefaultLeftPose;
        return new Matrix34(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9], v[10], v[11]);
    }

    public static Matrix34 Multiply(Matrix34 a, Matrix34 b) => Matrix34.FromBasis(
        a.Rotate(b.Rotate(Vector3.UnitX)), a.Rotate(b.Rotate(Vector3.UnitY)), a.Rotate(b.Rotate(Vector3.UnitZ)),
        a.Rotate(b.Position) + a.Position);

    /// <summary>Inverse of a rigid transform (rotation + translation).</summary>
    public static Matrix34 Inverse(Matrix34 m) => Matrix34.FromBasis(
        m.Unrotate(Vector3.UnitX), m.Unrotate(Vector3.UnitY), m.Unrotate(Vector3.UnitZ), -m.Unrotate(m.Position));

    /// <summary>Re-orthonormalises a pose read from settings so a hand-edited or drifted file can't skew the overlay.</summary>
    public static Matrix34? Sanitize(float[]? values)
    {
        if (values is not { Length: 12 } || values.Any(v => !float.IsFinite(v))) return null;
        var m = new Matrix34(values[0], values[1], values[2], values[3], values[4], values[5], values[6], values[7], values[8], values[9], values[10], values[11]);
        var z = m.Rotate(Vector3.UnitZ);
        var y = m.Rotate(Vector3.UnitY);
        if (z.LengthSquared() < 1e-6f || y.LengthSquared() < 1e-6f || m.Position.Length() > 1f) return null;
        z = Vector3.Normalize(z);
        var x = Vector3.Cross(y, z);
        if (x.LengthSquared() < 1e-6f) return null;
        x = Vector3.Normalize(x);
        return Matrix34.FromBasis(x, Vector3.Cross(z, x), z, m.Position);
    }

    public static float[] ToArray(Matrix34 m) => [m.XX, m.XY, m.XZ, m.TX, m.YX, m.YY, m.YZ, m.TY, m.ZX, m.ZY, m.ZZ, m.TZ];

    /// <summary>
    /// Intersects a pointer ray with the panel (overlay space: +X right, +Y up, facing +Z, centred on its origin).
    /// Returns texture UVs with (0,0) at the top-left, or null when the ray misses or is out of reach.
    /// </summary>
    public static (Vector2 Uv, float Distance)? Intersect(Matrix34 panel, float width, float height, Vector3 origin, Vector3 direction, float reach = 1.5f)
    {
        Vector3 normal = panel.Rotate(Vector3.UnitZ);
        float facing = Vector3.Dot(direction, normal);
        if (facing > -1e-4f) return null; // parallel, or from behind (the back shows a mirror image)
        float distance = Vector3.Dot(panel.Position - origin, normal) / facing;
        if (distance <= 0 || distance > reach) return null;
        Vector3 local = panel.Unrotate(origin + direction * distance - panel.Position);
        var uv = new Vector2(local.X / width + .5f, .5f - local.Y / height);
        return uv.X is >= 0 and <= 1 && uv.Y is >= 0 and <= 1 ? (uv, distance) : null;
    }
}

/// <summary>
/// One wrist menu item: a teleport mode, one saved custom pattern (identified by its file name, never by list position),
/// or a global toggle that switches one option for every mode that has it.
/// </summary>
internal sealed record WristEntry(string Key, string Label, string Name, TeleportMode Mode, string? Pattern = null, WristToggle? Toggle = null)
{
    public const string PatternPrefix = "pattern:", ToggleKeyPrefix = "toggle:";
    public bool IsPattern => Pattern is not null;
    public bool IsToggle => Toggle is not null;
    public static WristEntry ForMode(int index)
    {
        var item = WristMenu.Items[index];
        return new(item.Mode.ToString(), item.Label, item.Name, item.Mode);
    }
    public static WristEntry ForPattern(string file, string name) => new(PatternPrefix + file, name, name, TeleportMode.Custom, file);
    public static WristEntry ForToggle(int index)
    {
        var item = WristMenu.Toggles[index];
        return new(ToggleKeyPrefix + item.Toggle, item.Label, item.Name, TeleportMode.Teleport, null, item.Toggle);
    }
    public static string PatternKey(string file) => PatternPrefix + file;
}

/// <summary>
/// The wrist menu grid: <see cref="Columns"/> x <see cref="Rows"/> equal cells (empty cells allowed), each holding at most one item.
/// Every button keeps its size, so the texture and the overlay grow with the grid. The user's layout is a slot array
/// (row-major item keys, null = empty); slots (the numbers used by hit-testing and overlays) are indexes into <see cref="Entries"/>,
/// the placed items in cell order. An empty menu has no entries and the overlay stays hidden.
/// A wide button covers two cells of one row: its key sits in the left cell and <see cref="SpanMarker"/> in the right one
/// (files without wide buttons are unchanged).
/// </summary>
internal sealed class WristLayout
{
    public const int MinColumns = 1, MaxColumns = 10, MinRows = 1, MaxRows = 10, DefaultColumns = 3, DefaultRows = 3;
    /// <summary>Grid width that migrated old files start from (they had four columns).</summary>
    private const int MigratedColumns = 4;
    /// <summary>The biggest grid of older versions (6 x 4): the limits that migrating an old settings file still uses.</summary>
    private const int MigratedMaxColumns = 6, MigratedMaxRows = 4, MigratedMaxItems = MigratedMaxColumns * MigratedMaxRows;
    /// <summary>Most items the menu shows at once (every cell of the biggest grid).</summary>
    public const int MaxItems = MaxColumns * MaxRows;
    /// <summary>Longest side in pixels of the panel image that is uploaded; a bigger grid is drawn scaled down to fit (the layout math stays in texture pixels).</summary>
    public const int MaxUploadSide = 2048;
    /// <summary>Most buttons outlined at once: the selected mode or pattern plus every toggle.</summary>
    public const int MaxOutlines = 6;
    /// <summary>Button size in texture pixels; the default 4 x 2 grid is 958 x 300, like the old fixed menu.</summary>
    public const int CellWidth = 225, CellHeight = 131;
    public static int TextureWidthFor(int columns) => 2 * WristMenu.Margin + columns * CellWidth + (columns - 1) * WristMenu.Gap;
    public static int TextureHeightFor(int rows) => 2 * WristMenu.Margin + rows * CellHeight + (rows - 1) * WristMenu.Gap;
    public static int DefaultTextureWidth => TextureWidthFor(DefaultColumns);

    /// <summary>Button rectangle in texture pixels of a grid cell (row-major index).</summary>
    public static Rectangle CellBounds(int cell, int columns, int span = 1) => new(
        WristMenu.Margin + cell % columns * (CellWidth + WristMenu.Gap), WristMenu.Margin + cell / columns * (CellHeight + WristMenu.Gap),
        span * CellWidth + (span - 1) * WristMenu.Gap, CellHeight);

    /// <summary>Stored in the right cell of a wide (two-cell) button.</summary>
    public const string SpanMarker = "(span)";
    public static bool IsSpanMarker(string? key) => string.Equals(key, SpanMarker, StringComparison.OrdinalIgnoreCase);

    /// <summary>A layout with every mode on it (<see cref="EveryModeSlots"/>): what pictures and geometry checks use when they need all modes.</summary>
    public static readonly WristLayout All = Create(EveryModeSlots(), DefaultColumns, DefaultRows);
    /// <summary>The default layout (<see cref="DefaultSlots"/>).</summary>
    public static readonly WristLayout Default = Create(DefaultSlots(), DefaultColumns, DefaultRows);

    /// <summary>The placed items in cell order; a slot is an index into this list.</summary>
    public IReadOnlyList<WristEntry> Entries { get; }
    /// <summary>Slot numbers 0..Count-1.</summary>
    public IReadOnlyList<int> Items { get; }
    public string Key { get; }
    /// <summary>True when any placed item is a toggle (only then do toggle states matter for drawing).</summary>
    public bool HasToggles { get; }
    public int Columns { get; }
    public int Rows { get; }
    public int TextureWidth { get; }
    public int TextureHeight { get; }
    public Size TextureSize => new(TextureWidth, TextureHeight);
    /// <summary>Factor from texture pixels to uploaded pixels: 1 up to <see cref="MaxUploadSide"/>, otherwise the longer side is scaled to it.</summary>
    public float UploadScale => Math.Min(1f, MaxUploadSide / (float)Math.Max(TextureWidth, TextureHeight));
    /// <summary>Size of the uploaded panel image (the rendered pixels): the texture size, scaled down when it is longer than <see cref="MaxUploadSide"/>.</summary>
    public Size UploadSize => UploadScale >= 1f ? TextureSize
        : new(Math.Min(MaxUploadSide, (int)MathF.Round(TextureWidth * UploadScale)), Math.Min(MaxUploadSide, (int)MathF.Round(TextureHeight * UploadScale)));
    private readonly Rectangle[] bounds;
    private readonly int[] cellOf;
    private readonly int[] spanOf;

    private WristLayout(int columns, int rows, string?[] cells, Dictionary<string, WristEntry> known)
    {
        Columns = columns;
        Rows = rows;
        TextureWidth = TextureWidthFor(columns);
        TextureHeight = TextureHeightFor(rows);
        var entries = new List<WristEntry>();
        var placedCells = new List<int>();
        var spans = new List<int>();
        for (int cell = 0; cell < cells.Length; cell++)
            if (cells[cell] is { } key && known.TryGetValue(key, out var entry))
            {
                entries.Add(entry);
                placedCells.Add(cell);
                spans.Add(cell + 1 < cells.Length && (cell + 1) % columns != 0 && IsSpanMarker(cells[cell + 1]) ? 2 : 1);
            }
        Entries = entries;
        Items = [.. Enumerable.Range(0, entries.Count)];
        HasToggles = entries.Any(entry => entry.IsToggle);
        cellOf = [.. placedCells];
        spanOf = [.. spans];
        bounds = [.. placedCells.Select((cell, slot) => CellBounds(cell, columns, spanOf[slot]))];
        Key = $"{columns}x{rows}|" + string.Join("|", entries.Select((entry, slot) => $"{cellOf[slot]}{(spanOf[slot] == 2 ? "w" : "")}:{entry.Key}={entry.Label}"));
    }

    /// <summary>The default layout (3 x 3): Space Drag, 3D Space Drag, Flight on the top row, Teleport, Place walls, Idle bobbing below, then the Direct Walk, Australian and Spiderman toggles.</summary>
    public static string?[] DefaultSlots() => Fill([TeleportMode.SpaceDrag, TeleportMode.SpaceDrag3D, TeleportMode.Flight, TeleportMode.Teleport],
        [WristToggle.Walls, WristToggle.IdleBobbing, WristToggle.DirectWalk, WristToggle.Australian, WristToggle.Spiderman]);

    /// <summary>Every mode (Space Drag, 3D Space Drag, Flight, Circle, Sweep, Teleport) then the Direct Walk, Australian and Spiderman toggles (3 x 3); what <see cref="All"/> shows.</summary>
    public static string?[] EveryModeSlots() => Fill([TeleportMode.SpaceDrag, TeleportMode.SpaceDrag3D, TeleportMode.Flight, TeleportMode.Circle, TeleportMode.Sweep, TeleportMode.Teleport],
        [WristToggle.DirectWalk, WristToggle.Australian, WristToggle.Spiderman]);

    private static string?[] Fill(TeleportMode[] order, WristToggle[] toggles)
    {
        var slots = new string?[DefaultColumns * DefaultRows];
        for (int i = 0; i < order.Length && i < slots.Length; i++) slots[i] = order[i].ToString();
        for (int i = 0; i < toggles.Length && order.Length + i < slots.Length; i++) slots[order.Length + i] = WristEntry.ToggleKeyPrefix + toggles[i];
        return slots;
    }

    /// <summary>
    /// Everything that can be on the menu: the modes, the toggles (Place walls, Idle bobbing, Direct Walk, Australian and Spiderman are placed by default), then the saved patterns (first one wins for a repeated key).
    /// </summary>
    public static List<WristEntry> Catalog(IEnumerable<(string Key, string Name)>? patterns)
    {
        var all = new List<WristEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(WristEntry entry)
        {
            if (seen.Add(entry.Key)) all.Add(entry);
        }
        for (int i = 0; i < WristMenu.Count; i++) Add(WristEntry.ForMode(i));
        for (int i = 0; i < WristMenu.Toggles.Length; i++)
            Add(WristEntry.ForToggle(i));
        foreach (var (key, name) in patterns ?? []) Add(WristEntry.ForPattern(key, name));
        return all;
    }

    private static Dictionary<string, WristEntry> Known(IEnumerable<(string Key, string Name)>? patterns) =>
        Catalog(patterns).ToDictionary(entry => entry.Key, StringComparer.OrdinalIgnoreCase);

    /// <summary>The items not placed in any cell, in catalog order: what the editor lists to drag onto the grid.</summary>
    public static List<WristEntry> Palette(string?[]? slots, IEnumerable<(string Key, string Name)>? patterns)
    {
        var placed = new HashSet<string>((slots ?? []).OfType<string>(), StringComparer.OrdinalIgnoreCase);
        return [.. Catalog(patterns).Where(entry => !placed.Contains(entry.Key))];
    }

    /// <summary>
    /// A slot array of exactly columns x rows cells: unknown keys (a deleted pattern) and repeats become empty, keys get their canonical spelling.
    /// A span marker survives only right of an item in the same row.
    /// </summary>
    public static string?[] Normalize(string?[]? slots, int columns, int rows, IEnumerable<(string Key, string Name)>? patterns) =>
        Normalize(slots, columns, rows, Known(patterns));

    private static string?[] Normalize(string?[]? slots, int columns, int rows, Dictionary<string, WristEntry> known)
    {
        var cells = new string?[columns * rows];
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < Math.Min(slots?.Length ?? 0, cells.Length); i++)
        {
            if (slots![i] is not { } key) continue;
            if (known.TryGetValue(key, out var entry)) { if (seen.Add(entry.Key)) cells[i] = entry.Key; }
            else if (IsSpanMarker(key) && i % columns != 0 && cells[i - 1] is { } anchor && !IsSpanMarker(anchor)) cells[i] = SpanMarker;
        }
        return cells;
    }

    public static WristLayout Create(string?[]? slots, int columns, int rows, IEnumerable<(string Key, string Name)>? patterns = null)
    {
        columns = Math.Clamp(columns, MinColumns, MaxColumns);
        rows = Math.Clamp(rows, MinRows, MaxRows);
        var known = Known(patterns);
        return new WristLayout(columns, rows, Normalize(slots, columns, rows, known), known);
    }

    /// <summary>
    /// The same cells in a new grid size: every item keeps its row and column; items in cells that no longer exist are dropped
    /// (they are back in the palette). A wide button whose second cell no longer exists becomes a normal one.
    /// </summary>
    public static string?[] Resize(string?[]? slots, int oldColumns, int oldRows, int columns, int rows)
    {
        var result = new string?[columns * rows];
        for (int row = 0; row < Math.Min(oldRows, rows); row++)
            for (int column = 0; column < Math.Min(oldColumns, columns); column++)
            {
                int old = row * oldColumns + column;
                if (slots is not null && old < slots.Length) result[row * columns + column] = slots[old];
            }
        return result;
    }

    /// <summary>
    /// Drops an item: <paramref name="from"/> is the cell it was dragged from (-1 = from the palette), <paramref name="to"/> the cell it
    /// lands on (-1 = anywhere else, which takes it off the menu). A landing on an occupied cell swaps with the item that was dragged from
    /// a cell, or replaces the occupant (back to the palette) when the item came from the palette. Never leaves an item twice.
    /// </summary>
    public static string?[] Drop(string?[] slots, string key, int from, int to) => Drop(slots, Math.Max(1, slots.Length), key, from, to, false);

    /// <summary>One item of the grid: its key, first cell and width in cells (1 or 2).</summary>
    private readonly record struct Card(string Key, int Cell, int Span);

    private static List<Card> Decode(string?[] slots, int columns)
    {
        var cards = new List<Card>();
        for (int i = 0; i < slots.Length; i++)
            if (slots[i] is { } key && !IsSpanMarker(key))
                cards.Add(new(key, i, i + 1 < slots.Length && (i + 1) % columns != 0 && IsSpanMarker(slots[i + 1]) ? 2 : 1));
        return cards;
    }

    private static string?[] Encode(List<Card> cards, int length)
    {
        var slots = new string?[length];
        foreach (var card in cards)
        {
            slots[card.Cell] = card.Key;
            if (card.Span == 2) slots[card.Cell + 1] = SpanMarker;
        }
        return slots;
    }

    /// <summary>
    /// Drop with wide buttons. <paramref name="to"/> is the cell the item lands on; with <paramref name="wide"/> it is the left cell of two
    /// (the drop was on the line between two cells of one row) and the item spans both, otherwise it takes one cell (a wide item dragged
    /// from the grid is single again). Every item under the landing cells is displaced whole: it takes the cells the dragged item
    /// left (a wide one shrinks to one cell when only one is free), or goes back to the palette.
    /// </summary>
    public static string?[] Drop(string?[] slots, int columns, string key, int from, int to, bool wide)
    {
        columns = Math.Max(1, columns);
        var cards = Decode(slots, columns);
        int index = cards.FindIndex(card => string.Equals(card.Key, key, StringComparison.OrdinalIgnoreCase));
        Card? origin = index >= 0 && from >= cards[index].Cell && from < cards[index].Cell + cards[index].Span ? cards[index] : null;
        if (index >= 0) cards.RemoveAt(index);
        if (to < 0 || to >= slots.Length) return Encode(cards, slots.Length);
        int span = wide && to + 1 < slots.Length && (to + 1) % columns != 0 ? 2 : 1;
        var displaced = cards.Where(card => card.Cell < to + span && to < card.Cell + card.Span).OrderBy(card => card.Cell).ToList();
        cards.RemoveAll(displaced.Contains);
        cards.Add(new(key, to, span));
        if (origin is { } source)
        {
            var free = Enumerable.Range(source.Cell, source.Span).Where(cell => cell < to || cell >= to + span).ToList();
            foreach (var card in displaced)
            {
                if (free.Count == 0) break;
                int fit = card.Span == 2 && free.Count > 1 && free[1] == free[0] + 1 ? 2 : 1;
                cards.Add(card with { Cell = free[0], Span = fit });
                free.RemoveRange(0, fit);
            }
        }
        return Encode(cards, slots.Length);
    }

    /// <summary>First empty cell, or -1 when the grid is full.</summary>
    public static int FirstEmptyCell(string?[] slots) => Array.FindIndex(slots, key => key is null);

    /// <summary>
    /// The grid for the settings of older versions: every shown item in the old order (hidden modes dropped, patterns only when ticked),
    /// laid out row by row in the smallest standard grid that holds them (seven modes: 4 x 2, as before).
    /// </summary>
    public static (int Columns, int Rows, string?[] Slots) Migrate(IEnumerable<string>? order, IEnumerable<TeleportMode>? hiddenModes, IEnumerable<string>? shownPatterns)
    {
        var hidden = hiddenModes?.ToHashSet() ?? [];
        var shown = (shownPatterns ?? []).Where(file => !string.IsNullOrWhiteSpace(file)).ToList();
        var shownSet = new HashSet<string>(shown, StringComparer.OrdinalIgnoreCase);
        var keys = new List<string>();
        void Add(string key)
        {
            if (!keys.Contains(key, StringComparer.OrdinalIgnoreCase)) keys.Add(key);
        }
        var modeKeys = Enumerable.Range(0, WristMenu.Count).Select(WristEntry.ForMode).ToList();
        foreach (string key in order ?? [])
        {
            if (key.StartsWith(WristEntry.PatternPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string file = key[WristEntry.PatternPrefix.Length..];
                if (shownSet.Contains(file)) Add(WristEntry.PatternKey(file));
            }
            else if (modeKeys.FirstOrDefault(entry => string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)) is { } mode && !hidden.Contains(mode.Mode))
                Add(mode.Key);
        }
        foreach (var mode in modeKeys)
            if (!hidden.Contains(mode.Mode)) Add(mode.Key);
        foreach (string file in shown) Add(WristEntry.PatternKey(file));
        if (keys.Count == 0) keys = [.. modeKeys.Select(entry => entry.Key)]; // never an empty menu from old settings
        keys = [.. keys.Take(MigratedMaxItems)];
        var (columns, rows) = GridFor(keys.Count);
        var slots = new string?[columns * rows];
        for (int i = 0; i < keys.Count; i++) slots[i] = keys[i];
        return (columns, rows, slots);
    }

    /// <summary>Smallest standard grid for an item count: one row up to three items, otherwise four columns, widening only past 16 items.</summary>
    public static (int Columns, int Rows) GridFor(int count)
    {
        if (count <= 3) return (Math.Max(1, count), 1);
        for (int columns = MigratedColumns; columns <= MigratedMaxColumns; columns++)
            if ((count + columns - 1) / columns <= MigratedMaxRows) return (columns, (count + columns - 1) / columns);
        return (MigratedMaxColumns, MigratedMaxRows);
    }

    /// <summary>
    /// The saved grid, clamped; a file written before the grid existed is migrated from its order, hidden modes and shown patterns;
    /// without any of those, the default layout. Keys are not checked against the pattern library here (it is not loaded yet).
    /// </summary>
    public static (int Columns, int Rows, string?[] Slots) Restore(int columns, int rows, string?[]? slots,
        IEnumerable<string>? order, IEnumerable<TeleportMode>? hiddenModes, IEnumerable<string>? shownPatterns)
    {
        if (slots is not { Length: > 0 } && order is null && hiddenModes is null && shownPatterns is null) return (DefaultColumns, DefaultRows, DefaultSlots());
        if (slots is not { Length: > 0 }) return Migrate(order, hiddenModes?.Where(Enum.IsDefined), shownPatterns);
        columns = Math.Clamp(columns, MinColumns, MaxColumns);
        rows = Math.Clamp(rows, MinRows, MaxRows);
        var fitted = new string?[columns * rows];
        for (int i = 0; i < Math.Min(slots.Length, fitted.Length); i++)
            fitted[i] = string.IsNullOrWhiteSpace(slots[i]) ? null : slots[i];
        return (columns, rows, fitted);
    }

    /// <summary>Row (0 = top) of a slot, or -1.</summary>
    public int RowOfSlot(int slot) => slot >= 0 && slot < cellOf.Length ? cellOf[slot] / Columns : -1;

    /// <summary>Grid cell (row-major) of a slot, or -1; for a wide button its left cell.</summary>
    public int CellOfSlot(int slot) => slot >= 0 && slot < cellOf.Length ? cellOf[slot] : -1;

    /// <summary>Cells a slot covers: 2 for a wide button, otherwise 1 (0 when out of range).</summary>
    public int SpanOfSlot(int slot) => slot >= 0 && slot < spanOf.Length ? spanOf[slot] : 0;

    /// <summary>Button rectangle in texture pixels for a slot; empty when out of range.</summary>
    public Rectangle Bounds(int slot) => slot >= 0 && slot < bounds.Length ? bounds[slot] : Rectangle.Empty;

    /// <summary>Slot under a texture UV (top-left origin), or -1 (also over an empty cell or a gap).</summary>
    public int HitTest(Vector2 uv)
    {
        var point = new Point((int)(uv.X * TextureWidth), (int)(uv.Y * TextureHeight));
        for (int slot = 0; slot < bounds.Length; slot++)
            if (bounds[slot].Contains(point)) return slot;
        return -1;
    }
}
