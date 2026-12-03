using System.Drawing.Drawing2D;
using System.Numerics;

internal enum WristMenuHand { Off, Left, Right }

/// <summary>
/// Optional wrist menu items that switch one option on or off for every mode that has it. Saved layouts store the names: append new values at the end, never rename or reorder.
/// NextWall is a button, not a gimmick: it turns Spiderman mode to its next wall and is only available while that mode is on.
/// </summary>
internal enum WristToggle { IdleBobbing, FloorBounce, CeilingBounce, Walls, Boundaries, Australian, Spiderman, NextWall, DirectWalk }

/// <summary>What the toggle buttons show: one bit per <see cref="WristToggle"/> that is on, the label of the walls button, and one bit per toggle that is unavailable (greyed, never outlined) while a gimmick is on.</summary>
internal readonly record struct WristToggleState(int OnMask, string? WallsLabel, int UnavailableMask = 0)
{
    public static int Bit(WristToggle toggle) => 1 << (int)toggle;
    public bool IsOn(WristToggle toggle) => (OnMask & Bit(toggle)) != 0 && !IsUnavailable(toggle);
    public bool IsUnavailable(WristToggle toggle) => (UnavailableMask & Bit(toggle)) != 0;
    public string LabelFor(WristEntry entry) => entry.Toggle == WristToggle.Walls && WallsLabel is not null ? WallsLabel : entry.Label;
}

/// <summary>
/// The wrist overlay: a small panel of mode buttons attached to one controller.
/// Pure layout, rendering and geometry; OpenVr owns the overlay and Program owns the interaction state.
/// </summary>
internal static class WristMenu
{
    /// <summary>Size is a percentage of the 16 cm base width (the width of the default 4 x 2 grid).</summary>
    public const int MinSizePercent = 10, MaxSizePercent = 250, SizeStepPercent = 5;
    /// <summary>Transparency in percent (0 = solid); the panel never goes fully invisible.</summary>
    public const int MaxTransparency = 90;
    /// <summary>Hide-at-angle in degrees: 0 = off, otherwise MinHideAngle..MaxHideAngle.</summary>
    public const int MinHideAngle = 10, MaxHideAngle = 90, HideAngleStep = 5;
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

    /// <summary>Opacity in percent while the laser points at the menu: 100 = fully visible, 0 = Off (pointing changes nothing).</summary>
    public const int MaxPointedVisibility = 100;
    /// <summary>The saved setting: files from before it was a percentage only have the old on/off (on = 100, off = 0).</summary>
    public static int PointedVisibilityFor(int value, bool? legacySolid) =>
        legacySolid is bool solid ? (solid ? MaxPointedVisibility : 0) : Math.Clamp(value, 0, MaxPointedVisibility);
    /// <summary>Menu opacity before the hide-at-angle fade: the pointed-at visibility while pointed at (when set), otherwise the transparency setting.</summary>
    public static float BaseOpacity(int transparency, int pointedVisibility, bool pointed) =>
        pointed && pointedVisibility > 0 ? pointedVisibility / 100f : 1 - transparency / 100f;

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
        ("3D Space Drag", "3D Space Drag", TeleportMode.ControllerTurn, DashboardAction.ControllerTurn),
        ("Flight", "Flight Mode", TeleportMode.Fly, DashboardAction.Fly),
        ("Teleport", "Single Teleport", TeleportMode.Normal, DashboardAction.Normal),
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
        (WristToggle.NextWall, "Next wall", "Next wall")
    ];

    public static int Count => Items.Length;
    public static DashboardAction ActionAt(int index) => Items[index].Action;
    public static DashboardAction ActionFor(TeleportMode mode) => Items.FirstOrDefault(item => item.Mode == mode).Action;

    /// <summary>
    /// Renders the panel as RGBA pixels, <see cref="WristLayout.UploadSize"/> in size. The hover highlight, pointer dot and grab outline are separate overlays,
    /// so the panel only re-renders when the active mode, layout or accent color changes.
    /// </summary>
    /// <summary>Hover highlight for a button, drawn as its own overlay so hovering never re-uploads the panel.</summary>
    public static byte[] RenderHighlight(Size size)
    {
        using var bitmap = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var shape = InterfaceStyle.Rounded(new Rectangle(2, 2, size.Width - 5, size.Height - 5), 18);
            using var fill = new SolidBrush(Color.FromArgb(46, Color.White));
            using var border = new Pen(Color.FromArgb(150, Color.White), 4);
            g.FillPath(fill, shape);
            g.DrawPath(border, shape);
        }
        var pixels = new byte[size.Width * size.Height * 4];
        DashboardPanel.CopyRgba(bitmap, pixels);
        return pixels;
    }

    /// <summary>Accent-colored outline shown while the menu is grabbed; its own overlay so grabbing never swaps the panel image.</summary>
    public static byte[] RenderGrabOutline(Size texture)
    {
        using var bitmap = new Bitmap(texture.Width, texture.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var shape = InterfaceStyle.Rounded(new Rectangle(3, 3, texture.Width - 7, texture.Height - 7), 26);
            using var border = new Pen(InterfaceStyle.Accent, 7);
            g.DrawPath(border, shape);
        }
        var pixels = new byte[texture.Width * texture.Height * 4];
        DashboardPanel.CopyRgba(bitmap, pixels);
        return pixels;
    }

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

    /// <summary>Extra pixels around a button in the selected-outline texture, so the outline's outer half is not cut off.</summary>
    public const int OutlinePad = 4;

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
    public static int SelectedSlots(int[] slots, TeleportMode? active, WristLayout layout, string? activePattern, WristToggleState toggles)
    {
        int count = 0, selected = SelectedSlot(active, layout, activePattern);
        if (selected >= 0) slots[count++] = selected;
        foreach (int i in layout.Items)
            if (layout.Entries[i].Toggle is WristToggle toggle && toggles.IsOn(toggle) && count < slots.Length) slots[count++] = i;
        return count;
    }

    /// <summary>The accent outline of one button as its own texture (button size plus <see cref="OutlinePad"/> on every side).</summary>
    public static byte[] RenderSelectedOutline(Size button)
    {
        int width = button.Width + 2 * OutlinePad, height = button.Height + 2 * OutlinePad;
        using var bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var shape = InterfaceStyle.Rounded(new Rectangle(OutlinePad, OutlinePad, button.Width, button.Height), Math.Min(18, button.Height / 3));
            using var outline = new Pen(InterfaceStyle.Accent, 6);
            g.DrawPath(outline, shape);
        }
        var pixels = new byte[width * height * 4];
        DashboardPanel.CopyRgba(bitmap, pixels);
        return pixels;
    }

    public static float SelectedOutlineWidth(float panelWidth, int slot, WristLayout layout) =>
        panelWidth * (layout.Bounds(slot).Width + 2 * OutlinePad) / layout.TextureWidth;

    /// <param name="drawOutline">False when the selected outline is its own overlay (so it ignores the menu's transparency).</param>
    /// <param name="omitSlot">A button that is not painted (it is shown as its own sprite while it bobs), or -1.</param>
    public static byte[] Render(TeleportMode? active, WristLayout layout, string? activePattern = null, bool drawOutline = true, WristToggleState toggles = default, bool drawBackground = true, int omitSlot = -1)
    {
        // Drawn in texture pixels; a grid longer than WristLayout.MaxUploadSide is scaled down into the smaller uploaded image.
        int textureWidth = layout.TextureWidth, textureHeight = layout.TextureHeight;
        var upload = layout.UploadSize;
        using var bitmap = new Bitmap(upload.Width, upload.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);
            if (upload != layout.TextureSize) g.ScaleTransform(upload.Width / (float)textureWidth, upload.Height / (float)textureHeight);
            if (drawBackground)
            using (var panel = InterfaceStyle.Rounded(new Rectangle(0, 0, textureWidth - 1, textureHeight - 1), 26))
            {
                using var background = new SolidBrush(Color.FromArgb(235, InterfaceStyle.Background));
                g.FillPath(background, panel);
                using var border = new Pen(InterfaceStyle.Button, 3);
                g.DrawPath(border, panel);
            }
            int selectedSlot = SelectedSlot(active, layout, activePattern);
            foreach (int i in layout.Items)
                if (i != omitSlot) DrawButton(g, layout, i, layout.Bounds(i), i == selectedSlot, drawOutline, toggles);
        }
        var pixels = new byte[upload.Width * upload.Height * 4];
        DashboardPanel.CopyRgba(bitmap, pixels);
        return pixels;
    }

    /// <summary>One button as the menu paints it: fill, accent outline when selected, label. <paramref name="bounds"/> is where it goes on <paramref name="g"/>.</summary>
    private static void DrawButton(Graphics g, WristLayout layout, int slot, Rectangle bounds, bool modeSelected, bool drawOutline, WristToggleState toggles)
    {
        var entry = layout.Entries[slot];
        bool selected = modeSelected || entry.Toggle is WristToggle toggle && toggles.IsOn(toggle);
        bool unavailable = entry.Toggle is WristToggle unavailableToggle && toggles.IsUnavailable(unavailableToggle);
        string label = toggles.LabelFor(entry);
        using var shape = InterfaceStyle.Rounded(bounds, Math.Min(18, bounds.Height / 3));
        using var fill = new SolidBrush(unavailable ? InterfaceStyle.Card : InterfaceStyle.Button);
        g.FillPath(fill, shape);
        if (selected && drawOutline)
        {
            using var outline = new Pen(InterfaceStyle.Accent, 6);
            g.DrawPath(outline, shape);
        }
        using var text = new SolidBrush(unavailable ? InterfaceStyle.Muted : InterfaceStyle.Text);
        DrawLabel(g, label, bounds, text);
    }

    /// <summary>Size of the pressed-button sprite: the button plus <see cref="OutlinePad"/> on every side (same geometry as the selected outline).</summary>
    public static Size ButtonTextureSize(WristLayout layout, int slot)
    {
        var size = layout.Bounds(slot).Size;
        return new Size(size.Width + 2 * OutlinePad, size.Height + 2 * OutlinePad);
    }

    /// <summary>
    /// One button as its own transparent RGBA texture (<see cref="ButtonTextureSize"/>), painted exactly as <see cref="Render"/> paints it.
    /// Always in texture pixels, never scaled to the upload size.
    /// </summary>
    public static byte[] RenderButton(TeleportMode? active, WristLayout layout, int slot, string? activePattern, bool drawOutline, WristToggleState toggles)
    {
        var texture = ButtonTextureSize(layout, slot);
        using var bitmap = new Bitmap(texture.Width, texture.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);
            DrawButton(g, layout, slot, new Rectangle(OutlinePad, OutlinePad, texture.Width - 2 * OutlinePad, texture.Height - 2 * OutlinePad),
                slot == SelectedSlot(active, layout, activePattern), drawOutline, toggles);
        }
        var pixels = new byte[texture.Width * texture.Height * 4];
        DashboardPanel.CopyRgba(bitmap, pixels);
        return pixels;
    }

    /// <summary>
    /// A button label as the wrist menu draws it: bold Segoe UI, the biggest size up to 40 texture pixels that fits the button's width
    /// (big buttons use the large label; small rows and long pattern names shrink until the name fits). <paramref name="scale"/> draws
    /// a scaled copy for the layout editor; <paramref name="minPixels"/> stops it shrinking below readable size (the name is cut off instead).
    /// </summary>
    internal static void DrawLabel(Graphics g, string label, Rectangle bounds, Brush brush, float scale = 1, float minPixels = 0)
    {
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
        var textBounds = Rectangle.Inflate(bounds, -(int)MathF.Round(8 * scale), 0);
        for (int size = Math.Min(40, (int)(bounds.Height / scale) * 5 / 10); ; size--)
        {
            float pixels = size * scale;
            using var font = new Font("Segoe UI", pixels, FontStyle.Bold, GraphicsUnit.Pixel);
            if (size > 12 && pixels > minPixels && g.MeasureString(label, font, 10000, format).Width > textBounds.Width) continue;
            g.DrawString(label, font, brush, textBounds, format);
            break;
        }
    }

    public const int CursorTextureSize = 32;
    /// <summary>Pointer dot (white with an accent-colored ring) as RGBA, uploaded once.</summary>
    public static byte[] RenderCursor()
    {
        using var bitmap = new Bitmap(CursorTextureSize, CursorTextureSize, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var ring = new SolidBrush(InterfaceStyle.Accent);
            using var dot = new SolidBrush(Color.White);
            g.FillEllipse(ring, 1, 1, CursorTextureSize - 2, CursorTextureSize - 2);
            g.FillEllipse(dot, 7, 7, CursorTextureSize - 14, CursorTextureSize - 14);
        }
        var pixels = new byte[CursorTextureSize * CursorTextureSize * 4];
        DashboardPanel.CopyRgba(bitmap, pixels);
        return pixels;
    }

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
        0.99646646f, -0.074201874f, -0.03935337f, -0.0026465058f,
        0.03371953f, -0.075707085f, 0.99655986f, 0.046257675f,
        -0.07692593f, -0.99436545f, -0.07293752f, 0.0998306f
    ];

    public static readonly float[] DefaultRightPose =
    [
        0.99641025f, -0.06812289f, -0.05025855f, -0.0034561157f,
        0.04983729f, -0.007870307f, 0.9987264f, 0.031036913f,
        -0.06843167f, -0.99764603f, -0.004446995f, 0.10515612f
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
        return new(ToggleKeyPrefix + item.Toggle, item.Label, item.Name, TeleportMode.Normal, null, item.Toggle);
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
    public const int MinColumns = 1, MaxColumns = 10, MinRows = 1, MaxRows = 10, DefaultColumns = 3, DefaultRows = 2;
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

    public static readonly WristLayout All = Create(DefaultSlots(), DefaultColumns, DefaultRows);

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

    /// <summary>The default layout (3 x 2): Space Drag, 3D Space Drag, Flight on the top row, Circle, Sweep, Teleport below.</summary>
    public static string?[] DefaultSlots()
    {
        TeleportMode[] order = [TeleportMode.SpaceDrag, TeleportMode.ControllerTurn, TeleportMode.Fly, TeleportMode.Circle, TeleportMode.Sweep, TeleportMode.Normal];
        var slots = new string?[DefaultColumns * DefaultRows];
        for (int i = 0; i < order.Length && i < slots.Length; i++) slots[i] = order[i].ToString();
        return slots;
    }

    /// <summary>
    /// Everything that can be on the menu: the modes, the toggles (Australian included, but it is not placed by default), then the saved patterns (first one wins for a repeated key).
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

    public static WristEntry? EntryFor(string? key, IEnumerable<(string Key, string Name)>? patterns) =>
        key is not null && Known(patterns).TryGetValue(key, out var entry) ? entry : null;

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
