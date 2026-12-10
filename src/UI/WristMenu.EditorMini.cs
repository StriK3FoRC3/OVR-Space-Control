// WristMenu editor miniatures: the wrist layout editor paints the menu's own Soft glass look scaled down (panel, button, drop/drag frame, empty-cell shape).
using System.Drawing.Drawing2D;

internal static partial class WristMenu
{
    // All look numbers come from the style block in WristMenu.Render.cs.

    /// <summary>Runs <paramref name="draw"/> in texture pixels, mapped so that (0, 0, width, height) lands on <paramref name="target"/>.</summary>
    private static void InTextureSpace(Graphics g, Rectangle target, int width, int height, Action draw)
    {
        var state = g.Save();
        g.TranslateTransform(target.X, target.Y);
        g.ScaleTransform(target.Width / (float)width, target.Height / (float)height);
        draw();
        g.Restore(state);
    }

    /// <summary>The panel background of a <paramref name="columns"/> x <paramref name="rows"/> menu, scaled into <paramref name="picture"/>.</summary>
    internal static void DrawMiniPanel(Graphics g, Rectangle picture, int columns, int rows)
    {
        int width = WristLayout.TextureWidthFor(columns), height = WristLayout.TextureHeightFor(rows);
        InTextureSpace(g, picture, width, height, () => DrawPanelBackground(g, width, height));
    }

    private static Rectangle ButtonTexture(int span) => new(0, 0, span * WristLayout.CellWidth + (span - 1) * Gap, WristLayout.CellHeight);

    /// <summary>
    /// One idle button (<paramref name="span"/> 1 or 2 cells) scaled into <paramref name="target"/>. <paramref name="dimmed"/> is an item that is dragged away:
    /// flat dull face, dull text. The label is drawn outside the transform so the font is sized for its real pixels.
    /// </summary>
    internal static void DrawMiniButton(Graphics g, Rectangle target, int span, string label, bool dimmed, float scale, float minTextPixels)
    {
        var texture = ButtonTexture(span);
        InTextureSpace(g, target, texture.Width, texture.Height, () => DrawIdleLook(g, FaceOf(texture), dimmed));
        float sx = target.Width / (float)texture.Width, sy = target.Height / (float)texture.Height;
        var area = FaceOf(texture);
        var labelArea = Rectangle.Round(new RectangleF(target.X + area.X * sx, target.Y + area.Y * sy, area.Width * sx, area.Height * sy));
        using var brush = new SolidBrush(dimmed ? UnavailableLabel : LabelColor);
        DrawLabel(g, label, labelArea, brush, scale, minTextPixels);
    }

    /// <summary>The selected frame on the face shape (drop target, dragged item): optional accent tint, soft glow outside and the ring, as in the selected look.</summary>
    internal static void DrawMiniFrame(Graphics g, Rectangle target, int span, bool fill)
    {
        var texture = ButtonTexture(span);
        InTextureSpace(g, target, texture.Width, texture.Height, () => DrawSelectedFrame(g, FaceOf(texture), fill ? 70 : 0));
    }

    /// <summary>The rounded face shape of a cell scaled by <paramref name="scale"/> (for the dashed outline of an empty cell).</summary>
    internal static GraphicsPath MiniFacePath(Rectangle target, float scale) =>
        RoundedShape(RectangleF.Inflate(target, -FaceInset * scale, -FaceInset * scale), FaceRadius * scale);
}
