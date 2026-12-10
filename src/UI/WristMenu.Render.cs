// WristMenu drawing: the Soft glass style block (all look numbers), panel, buttons, the one selected (lit) look, labels, hover highlight, grab outline and pointer dot.
using System.Drawing.Drawing2D;

internal static partial class WristMenu
{
    // ---- Style block: every number of the Soft glass look lives here, so the look is tuned in one place. Sizes are wrist texture pixels. ----

    /// <summary>The visible face of a button is its hit area minus this on every side (room for the glow, bigger gaps).</summary>
    internal const int FaceInset = 5;
    private const float FaceRadius = 16;

    /// <summary>The panel shape sits this far inside the texture; its edge stays within <see cref="PanelPaintZone"/> pixels of the texture edge.</summary>
    private const int PanelInset = 3;
    internal const int PanelPaintZone = 9;
    private const float PanelRadius = 26, PanelEdgeWidth = 2;
    private const int PanelAlpha = 235, PanelLightAlpha = 16;

    private const float FaceEdgeWidth = 1.5f;
    private const int FaceEdgeAlpha = 200, FaceLightAlpha = 20;
    private const float UnavailableDash = 6, UnavailableGap = 5;

    /// <summary>The frame of the selected look: a ring on the face edge and a soft glow outside it (inside the outline pad, two pads fit in the gap). The editor's drop frame adds a pale accent tint.</summary>
    private const float SelectedTintPale = .65f;
    private const float SelectedRingWidth = 3, SelectedRingWhite = .35f;
    private const float GlowReach = 8, GlowPeak = .38f;
    private const int GlowSteps = 6;

    /// <summary>The lowest alpha one glow stroke gets, so the outermost ring of the glow is never rounded away.</summary>
    private const int GlowMinAlpha = 2;
    /// <summary>How fast every glow fades with distance (1 = linear, 2 = squared: tight).</summary>
    private const float GlowFalloff = 1.7f;

    /// <summary>The WCAG contrast the wrist labels must reach on every face they sit on.</summary>
    internal const double LabelContrastMin = InterfaceStyle.LabelContrastMin;

    private const int LabelInset = 12, LabelMaxPixels = 34, LabelMinPixels = 12;
    private const int LabelShadowAlpha = 110;

    /// <summary>Hover is deliberately plain next to the selected look: a thin ring and a white fill, no glow.</summary>
    private const float HoverRingWidth = 2.5f, HoverFaceInset = 1, HoverRingWhite = .45f;
    private const int HoverFillAlpha = 30, HoverRingAlpha = 235;
    /// <summary>Accents with less saturation than this (white, grey) are pulled toward a cool grey-blue so edges, glow and tints do not turn plain grey.</summary>
    private const float TameBelowSaturation = .2f, TameAmount = .5f;

    private const float GrabWidth = 4, GrabWhite = .35f, GrabGlowReach = 9, GrabGlowPeak = .45f;
    private const int GrabGlowSteps = 8;

    private const float CursorGlowRadius = 14.5f;
    private const int CursorRingInset = 4, CursorDotInset = 9;

    private static Color Accent => Tame(InterfaceStyle.Accent);
    private static Color Tame(Color color)
    {
        float saturation = color.GetSaturation();
        return saturation >= TameBelowSaturation ? color : Mix(color, Rgb(0x8A8FB0), TameAmount * (1 - saturation / TameBelowSaturation));
    }
    private static Color Mix(Color a, Color b, float amount) => InterfaceStyle.Blend(a, b, amount);
    private static Color Rgb(int rgb) => Color.FromArgb(0xff, (rgb >> 16) & 0xff, (rgb >> 8) & 0xff, rgb & 0xff);

    internal static Color PanelTop => Mix(Rgb(0x1C1E27), Accent, .05f);
    internal static Color PanelBottom => Mix(Rgb(0x17191F), Accent, .03f);
    private static Color PanelEdge => Mix(Rgb(0x3A3E50), Accent, .22f);
    internal static Color FaceTop => Mix(Rgb(0x2A2D3A), Accent, FaceTopAccent);
    internal static Color FaceBottom => Mix(Rgb(0x23262F), Accent, FaceBottomAccent);
    private static Color FaceEdge => Mix(Rgb(0x3D4154), Accent, FaceEdgeAccent);
    /// <summary>How much accent an idle face carries (top, bottom, edge).</summary>
    internal const float FaceTopAccent = .14f, FaceBottomAccent = .10f, FaceEdgeAccent = .30f;
    internal static readonly Color UnavailableFace = Rgb(0x14151B), UnavailableEdge = Rgb(0x3A3E50), UnavailableLabel = Rgb(0x7D8296);
    internal static readonly Color LabelColor = InterfaceStyle.LabelLight;
    private static readonly Color DarkLabel = InterfaceStyle.LabelDark;

    /// <summary>
    /// The lit look of every selected button (the active mode or pattern, a toggle that is on): the whole face is filled with a soft blurry cloud pattern (<see cref="LitPattern"/>, its own pattern per option, seeded by the entry key) between Color 1 and Color 2
    /// (auto Color 2: Color 1 with its hue turned 20 degrees, purple goes toward pink). The calculation is shared with the dashboard (<see cref="InterfaceStyle.LitColors"/>); the wrist uses the tamed colours.
    /// </summary>
    private static (Color Start, Color End, Color Label) Lit() => InterfaceStyle.LitColors(Accent, Tame(InterfaceStyle.Accent2), InterfaceStyle.Accent2IsAuto);
    internal static Color LitStart => Lit().Start;
    internal static Color LitEnd => Lit().End;
    /// <summary>The lit face colour <paramref name="t"/> of the way from <see cref="LitStart"/> (0) to <see cref="LitEnd"/> (1).</summary>
    internal static Color LitAt(float t) { var (start, end, _) = Lit(); return Mix(start, end, t); }
    internal static Color LitLabel => Lit().Label;

    /// <summary>The semibold family the dashboard resolved (Segoe UI Variable Text Semibold, else Segoe UI Semibold, else Segoe UI bold).</summary>
    internal static string LabelFontFamily => InterfaceStyle.SemiboldFamily;

    // ---- Shapes ----

    /// <summary>A rounded rectangle; the radius never gets bigger than half its short side.</summary>
    internal static GraphicsPath RoundedShape(RectangleF r, float radius) =>
        InterfaceStyle.Rounded(r, Math.Max(.5f, Math.Min(radius, Math.Min(r.Width, r.Height) / 2)));

    /// <summary>The face shape, optionally shrunk by <paramref name="inset"/> on every side.</summary>
    private static GraphicsPath FacePath(Rectangle face, float inset = 0) =>
        RoundedShape(RectangleF.Inflate(face, -inset, -inset), FaceRadius - inset);

    private static Rectangle FaceOf(Rectangle bounds) => Rectangle.Inflate(bounds, -FaceInset, -FaceInset);

    private static Rectangle PanelRect(int width, int height) => new(PanelInset, PanelInset, width - 2 * PanelInset, height - 2 * PanelInset);

    /// <summary>
    /// The slots whose selected frame (ring and glow) is carried by an overlay (<see cref="RenderSelectedOutline"/>) instead of the panel or sprite: none when the outline is drawn into the panel,
    /// else the slots <see cref="SelectedSlots"/> gives for a buffer <see cref="WristLayout.MaxOutlines"/> long (the same call the main window makes).
    /// The panel and the sprite paint such a button lit (face, top light, label) but without the frame, so only the frame stays visible when the panel is transparent.
    /// </summary>
    private static int[] CoveredSlots(TeleportMode? active, WristLayout layout, string? activePattern, WristToggleState toggles, bool drawOutline)
    {
        if (drawOutline) return [];
        var slots = new int[WristLayout.MaxOutlines];
        return slots[..SelectedSlots(slots, active, layout, activePattern, toggles)];
    }

    // ---- Brushes and glow ----

    /// <summary>A vertical gradient over <paramref name="area"/>. The brush rectangle is one pixel bigger on every side: GDI+ otherwise paints a wrong-coloured first and last row.</summary>
    private static LinearGradientBrush VerticalBrush(Rectangle area, Color top, Color bottom) =>
        new(new Rectangle(area.X - 1, area.Y - 1, area.Width + 2, area.Height + 2), top, bottom, LinearGradientMode.Vertical) { WrapMode = WrapMode.TileFlipXY };

    /// <summary>
    /// A soft glow around a path: <paramref name="steps"/> strokes with round joins, centred on the path, the widest <c>2 * reach</c> across.
    /// The alphas are chosen so the stacked result falls off smoothly (power <see cref="GlowFalloff"/>) from <paramref name="peak"/> next to the line to nothing at the reach.
    /// </summary>
    private static void DrawGlow(Graphics g, GraphicsPath path, Color color, float reach, int steps, float peak)
    {
        float Total(int band) => band >= steps ? 0 : peak * MathF.Pow(1 - (band + .5f) / steps, GlowFalloff) / MathF.Pow(1 - .5f / steps, GlowFalloff);
        for (int band = steps - 1; band >= 0; band--)
        {
            float alpha = 1 - (1 - Total(band)) / (1 - Total(band + 1));
            using var pen = new Pen(Color.FromArgb(Math.Clamp((int)MathF.Round(alpha * 255), GlowMinAlpha, 255), color), 2 * reach * (band + 1) / steps) { LineJoin = LineJoin.Round };
            g.DrawPath(pen, path);
        }
    }

    /// <summary>A 1 px lighter line just inside the top edge of a rounded shape; it follows the corners and fades out down the sides.</summary>
    private static void DrawTopLight(Graphics g, RectangleF shape, float radius, float inset, int alpha)
    {
        var area = Rectangle.Round(shape);
        using var line = RoundedShape(RectangleF.Inflate(shape, -inset, -inset), radius - inset);
        using var brush = VerticalBrush(area, Color.White, Color.White);
        brush.InterpolationColors = new ColorBlend(3)
        {
            Colors = [Color.FromArgb(alpha, Color.White), Color.FromArgb(0, Color.White), Color.FromArgb(0, Color.White)],
            Positions = [0, Math.Min(.9f, radius / Math.Max(1, area.Height)), 1]
        };
        using var pen = new Pen(brush, 1) { LineJoin = LineJoin.Round };
        g.DrawPath(pen, line);
    }

    private static byte[] Pixels(Bitmap bitmap)
    {
        var pixels = new byte[bitmap.Width * bitmap.Height * 4];
        DashboardPanel.CopyRgba(bitmap, pixels);
        return pixels;
    }

    private static Bitmap NewBitmap(int width, int height) => new(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);

    // ---- Panel ----

    private static void DrawPanelBackground(Graphics g, int width, int height) => DrawPanelSurface(g, PanelRect(width, height), PanelRadius);

    /// <summary>The panel's soft glass (gradient fill, edge line, top light) on any rounded rectangle; the wrist info bar uses it too.</summary>
    internal static void DrawPanelSurface(Graphics g, Rectangle rect, float radius)
    {
        using var shape = RoundedShape(rect, radius);
        using (var fill = VerticalBrush(rect, Color.FromArgb(PanelAlpha, PanelTop), Color.FromArgb(PanelAlpha, PanelBottom)))
            g.FillPath(fill, shape);
        using (var edgeShape = RoundedShape(RectangleF.Inflate(rect, -PanelEdgeWidth / 2, -PanelEdgeWidth / 2), radius - PanelEdgeWidth / 2))
        using (var edge = new Pen(PanelEdge, PanelEdgeWidth) { LineJoin = LineJoin.Round })
            g.DrawPath(edge, edgeShape);
        DrawTopLight(g, rect, radius, PanelEdgeWidth + .5f, PanelLightAlpha);
    }

    /// <summary>Hover highlight for a button, drawn as its own overlay so hovering never re-uploads the panel. <paramref name="size"/> is the button's hit area.</summary>
    public static byte[] RenderHighlight(Size size)
    {
        using var bitmap = NewBitmap(size.Width, size.Height);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            var face = FaceOf(new Rectangle(Point.Empty, size));
            using var shape = FacePath(face, HoverFaceInset);
            using var line = FacePath(face, HoverFaceInset + HoverRingWidth / 2);
            using var fill = new SolidBrush(Color.FromArgb(HoverFillAlpha, Color.White));
            using var ring = new Pen(Color.FromArgb(HoverRingAlpha, Mix(Accent, Color.White, HoverRingWhite)), HoverRingWidth) { LineJoin = LineJoin.Round };
            g.FillPath(fill, shape);
            g.DrawPath(ring, line);
        }
        return Pixels(bitmap);
    }

    /// <summary>Accent-colored outline shown while the menu is grabbed; its own overlay so grabbing never swaps the panel image.</summary>
    public static byte[] RenderGrabOutline(Size texture)
    {
        using var bitmap = NewBitmap(texture.Width, texture.Height);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var shape = RoundedShape(PanelRect(texture.Width, texture.Height), PanelRadius);
            var state = g.Save();
            g.SetClip(shape, CombineMode.Replace);
            DrawGlow(g, shape, Accent, GrabGlowReach, GrabGlowSteps, GrabGlowPeak);
            g.Restore(state);
            using var line = new Pen(Mix(Accent, Color.White, GrabWhite), GrabWidth) { LineJoin = LineJoin.Round };
            g.DrawPath(line, shape);
        }
        return Pixels(bitmap);
    }

    /// <summary>
    /// The selected frame of one button as its own texture (button size plus <see cref="OutlinePad"/> on every side): only the ring on the face edge and the glow outside it.
    /// Inside the ring it is fully transparent; the lit face and the label are in the panel (and the sprite), so they fade with the menu's transparency and the frame does not.
    /// </summary>
    public static byte[] RenderSelectedOutline(Size button)
    {
        int width = button.Width + 2 * OutlinePad, height = button.Height + 2 * OutlinePad;
        using var bitmap = NewBitmap(width, height);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            DrawSelectedFrame(g, FaceOf(new Rectangle(OutlinePad, OutlinePad, button.Width, button.Height)), 0);
        }
        return Pixels(bitmap);
    }

    /// <param name="drawOutline">False when the selected frame is its own overlay (so it ignores the menu's transparency): the selected buttons the overlays cover
    /// (see <see cref="CoveredSlots"/>) get the lit face and label but no frame here, so the caller must show those overlays with the same mode, pattern and toggles.</param>
    /// <param name="omitSlot">A button that is not painted (it is shown as its own sprite while it bobs), or -1.</param>
    /// <param name="cache">When given, the picture and what is under each lit button stay in it, so <see cref="RenderLitStep"/> can move the lit patterns without a full render.</param>
    public static byte[] Render(TeleportMode? active, WristLayout layout, string? activePattern = null, bool drawOutline = true, WristToggleState toggles = default, bool drawBackground = true, int omitSlot = -1, WristPanelCache? cache = null)
    {
        // Drawn in texture pixels; a grid longer than WristLayout.MaxUploadSide is scaled down into the smaller uploaded image.
        int textureWidth = layout.TextureWidth, textureHeight = layout.TextureHeight;
        var upload = layout.UploadSize;
        var bitmap = NewBitmap(upload.Width, upload.Height);
        try
        {
            cache?.Begin(bitmap, upload.Width / (float)textureWidth, upload.Height / (float)textureHeight);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                if (upload != layout.TextureSize) g.ScaleTransform(upload.Width / (float)textureWidth, upload.Height / (float)textureHeight);
                if (drawBackground) DrawPanelBackground(g, textureWidth, textureHeight);
                int selectedSlot = SelectedSlot(active, layout, activePattern);
                var covered = CoveredSlots(active, layout, activePattern, toggles, drawOutline);
                foreach (int i in layout.Items)
                    if (i != omitSlot) DrawButton(g, layout, i, layout.Bounds(i), i == selectedSlot, covered.Contains(i), toggles, cache);
            }
            var pixels = Pixels(bitmap);
            if (cache is null) return pixels;
            cache.End(pixels);
            bitmap = null; // the cache owns the picture now
            return pixels;
        }
        finally
        {
            if (bitmap is not null)
            {
                cache?.Clear();
                bitmap.Dispose();
            }
        }
    }

    // ---- Buttons ----

    /// <summary>
    /// One button as the menu paints it: idle look and label; a selected (available) button is drawn lit instead, with its label on the lit face.
    /// A <paramref name="covered"/> selected button is lit without the frame (ring and glow): its overlay carries the frame.
    /// <paramref name="bounds"/> is where it goes on <paramref name="g"/>. An idle or covered button paints only inside its bounds, a lit one with its frame inside the bounds plus <see cref="OutlinePad"/>.
    /// </summary>
    private static void DrawButton(Graphics g, WristLayout layout, int slot, Rectangle bounds, bool modeSelected, bool covered, WristToggleState toggles, WristPanelCache? cache = null)
    {
        var entry = layout.Entries[slot];
        bool unavailable = entry.Toggle is WristToggle unavailableToggle && toggles.IsUnavailable(unavailableToggle);
        bool selected = IsLit(entry, modeSelected, toggles);
        string label = toggles.LabelFor(entry);
        var face = FaceOf(bounds);
        var state = g.Save();
        g.SetClip(bounds);
        DrawIdleLook(g, face, unavailable);
        g.Restore(state);
        if (selected)
        {
            cache?.Record(bounds, label, entry.Key, frame: !covered);
            DrawLitButton(g, bounds, label, entry.Key, frame: !covered);
            return;
        }
        state = g.Save();
        g.SetClip(bounds);
        using var text = new SolidBrush(unavailable ? UnavailableLabel : LabelColor);
        DrawLabel(g, label, face, text);
        g.Restore(state);
    }

    private static void DrawIdleLook(Graphics g, Rectangle face, bool unavailable)
    {
        using var shape = FacePath(face);
        using var edgeShape = FacePath(face, FaceEdgeWidth / 2);
        if (unavailable)
        {
            using var flat = new SolidBrush(UnavailableFace);
            using var dashed = new Pen(UnavailableEdge, FaceEdgeWidth) { LineJoin = LineJoin.Round, DashPattern = [UnavailableDash / FaceEdgeWidth, UnavailableGap / FaceEdgeWidth] };
            g.FillPath(flat, shape);
            g.DrawPath(dashed, edgeShape);
            return;
        }
        using (var fill = VerticalBrush(face, FaceTop, FaceBottom))
            g.FillPath(fill, shape);
        DrawTopLight(g, face, FaceRadius, FaceEdgeWidth + .5f, FaceLightAlpha);
        using (var edge = new Pen(Color.FromArgb(FaceEdgeAlpha, FaceEdge), FaceEdgeWidth) { LineJoin = LineJoin.Round })
            g.DrawPath(edge, edgeShape);
    }

    /// <summary>The frame of the selected look on a face: soft glow outside the ring, ring on the face edge, and an optional accent tint (tint alpha 0 = none). Also the layout editor's drop and drag frame.</summary>
    private static void DrawSelectedFrame(Graphics g, Rectangle face, int tintAlpha)
    {
        using var shape = FacePath(face);
        if (tintAlpha > 0)
        {
            // Paler than the accent so the tint, which lies over the label in the editor, hardly shifts the label colour.
            using var tint = new SolidBrush(Color.FromArgb(tintAlpha, Mix(Accent, LabelColor, SelectedTintPale)));
            g.FillPath(tint, shape);
        }
        var state = g.Save();
        g.SetClip(shape, CombineMode.Exclude);
        DrawGlow(g, shape, Accent, GlowReach, GlowSteps, GlowPeak);
        g.Restore(state);
        using var ringShape = FacePath(face, SelectedRingWidth / 2);
        using var ring = new Pen(Mix(Accent, Color.White, SelectedRingWhite), SelectedRingWidth) { LineJoin = LineJoin.Round };
        g.DrawPath(ring, ringShape);
    }

    /// <summary>
    /// The one selected look (active mode or pattern, toggle that is on), painted over the idle button: an opaque face with the cloud pattern of the option and the top light,
    /// the selected ring and glow (<see cref="DrawSelectedFrame"/>, left out when <paramref name="frame"/> is false because an overlay carries it), and the label on top.
    /// One routine for the panel and the sprite; it only paints inside <paramref name="bounds"/> plus <see cref="OutlinePad"/>.
    /// </summary>
    private static void DrawLitButton(Graphics g, Rectangle bounds, string label, string patternKey, bool frame)
    {
        var face = FaceOf(bounds);
        var (start, end, labelColor) = Lit();
        var state = g.Save();
        g.SetClip(Rectangle.Inflate(bounds, OutlinePad, OutlinePad));
        using (var shape = FacePath(face))
            LitPattern.Fill(g, shape, face, LitPattern.Seed(LitPattern.WristScope, patternKey), start, end);
        DrawTopLight(g, face, FaceRadius, FaceEdgeWidth + .5f, FaceLightAlpha);
        if (frame) DrawSelectedFrame(g, face, 0);
        g.SetClip(bounds);
        using var text = new SolidBrush(labelColor);
        DrawLabel(g, label, face, text);
        g.Restore(state);
    }

    /// <summary>The lit face (pattern of <paramref name="patternKey"/>, top light) on any rounded rectangle, without ring or glow; the wrist info bar uses it. Text on it uses <see cref="LitLabel"/>.</summary>
    internal static void DrawLitSurface(Graphics g, Rectangle rect, float radius, string patternKey)
    {
        var (start, end, _) = Lit();
        using (var shape = RoundedShape(rect, radius))
            LitPattern.Fill(g, shape, rect, LitPattern.Seed(patternKey), start, end);
        DrawTopLight(g, rect, radius, FaceEdgeWidth + .5f, FaceLightAlpha);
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
        using var bitmap = NewBitmap(texture.Width, texture.Height);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);
            DrawButton(g, layout, slot, new Rectangle(OutlinePad, OutlinePad, texture.Width - 2 * OutlinePad, texture.Height - 2 * OutlinePad),
                slot == SelectedSlot(active, layout, activePattern), CoveredSlots(active, layout, activePattern, toggles, drawOutline).Contains(slot), toggles);
        }
        return Pixels(bitmap);
    }

    /// <summary>
    /// A button label in the dashboard's semibold font: the biggest size up to <see cref="LabelMaxPixels"/> texture pixels that fits <paramref name="bounds"/>
    /// (big buttons use the large label; small rows and long pattern names shrink until the name fits), with a soft shadow because the panel is see-through in VR.
    /// <paramref name="scale"/> draws a scaled copy for the layout editor; <paramref name="minPixels"/> stops it shrinking below readable size (the name is cut off instead).
    /// </summary>
    internal static void DrawLabel(Graphics g, string label, Rectangle bounds, Brush brush, float scale = 1, float minPixels = 0)
    {
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
        var textBounds = Rectangle.Inflate(bounds, -(int)MathF.Round(LabelInset * scale), 0);
        for (int size = Math.Min(LabelMaxPixels, (int)(bounds.Height / scale) * 5 / 10); ; size--)
        {
            float pixels = size * scale;
            using var font = InterfaceStyle.CreateFont(pixels, semibold: true);
            if (size > LabelMinPixels && pixels > minPixels && g.MeasureString(label, font, 10000, format).Width > textBounds.Width) continue;
            if (brush is not SolidBrush { Color: var ink } || ink != DarkLabel) // the shadow would only smear a dark label
            {
                using var shadow = new SolidBrush(Color.FromArgb(LabelShadowAlpha, Rgb(0x07080D)));
                var shadowBounds = textBounds;
                shadowBounds.Y += Math.Max(1, (int)MathF.Round(scale));
                g.DrawString(label, font, shadow, shadowBounds, format);
            }
            g.DrawString(label, font, brush, textBounds, format);
            break;
        }
    }

    public const int CursorTextureSize = 32;
    /// <summary>Pointer dot (white with an accent-colored ring and a soft accent glow that fades out before the texture edge) as RGBA, uploaded once.</summary>
    public static byte[] RenderCursor()
    {
        using var bitmap = NewBitmap(CursorTextureSize, CursorTextureSize);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            float centre = CursorTextureSize / 2f, ringRadius = centre - CursorRingInset;
            for (float radius = CursorGlowRadius; radius > ringRadius; radius -= 1)
            {
                float t = (CursorGlowRadius - radius) / (CursorGlowRadius - ringRadius);
                using var halo = new SolidBrush(Color.FromArgb((int)(10 + 34 * t * t), Accent));
                g.FillEllipse(halo, centre - radius, centre - radius, 2 * radius, 2 * radius);
            }
            using var ring = new SolidBrush(Accent);
            using var dot = new SolidBrush(Color.White);
            g.FillEllipse(ring, CursorRingInset, CursorRingInset, CursorTextureSize - 2 * CursorRingInset, CursorTextureSize - 2 * CursorRingInset);
            g.FillEllipse(dot, CursorDotInset, CursorDotInset, CursorTextureSize - 2 * CursorDotInset, CursorTextureSize - 2 * CursorDotInset);
        }
        return Pixels(bitmap);
    }
}
