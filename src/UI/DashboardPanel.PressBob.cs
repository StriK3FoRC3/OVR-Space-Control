// Dashboard panel press bob drawing: the shape registry of pressable controls, the regions that scale, DrawPressBob (moves the control's shape, pixel by pixel) and DrawnTargetAt.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;

internal sealed partial class DashboardPanel
{
    // Press shapes: hit rectangle -> the rectangle of the visible shape and its corner radius, for the controls whose hit rectangle is bigger than what is drawn (the segment chips). Cleared on every Render, like hoverShapes.
    private static readonly Dictionary<Rectangle, (Rectangle Shape, int Radius)> pressShapes = [];
    private static void PressShape(Rectangle hit, Rectangle shape, int radius) => pressShapes[hit] = (shape, radius);

    /// <summary>True only inside <see cref="DrawnTargetAt"/>: the hit tests then also answer on controls that are drawn but do not answer now (disabled, at a limit, picked, no action).</summary>
    [ThreadStatic] private static bool hitDrawn;

    /// <summary>The rectangle of the visible shape of the control with this hit rectangle.</summary>
    internal static Rectangle PressShapeOf(Rectangle target)
    {
        if (pressShapes.TryGetValue(target, out var press)) return press.Shape;
        return hoverShapes.TryGetValue(target, out var hover) ? Rectangle.Inflate(target, -hover.Inset, -hover.Inset) : target;
    }

    /// <summary>The corner radius of the visible shape: its own, else the hover radius, else the default one; at most half the short side (as DrawHover clamps it).</summary>
    internal static int PressRadiusOf(Rectangle target)
    {
        var shape = PressShapeOf(target);
        int radius = pressShapes.TryGetValue(target, out var press) ? press.Radius
            : hoverShapes.TryGetValue(target, out var hover) ? hover.Radius : DefaultHoverRadius;
        return Math.Max(0, Math.Min(radius, Math.Min(shape.Width, shape.Height) / 2));
    }

    /// <summary>The centre the control scales about (of its shape, also when the panel edge cuts the shape). The hover highlight scales about the same point.</summary>
    internal static PointF PressCentre(Rectangle target)
    {
        var shape = PressShapeOf(target);
        return new PointF(shape.X + shape.Width / 2f, shape.Y + shape.Height / 2f);
    }

    /// <summary>The skin outline's bounding rectangle: the shape plus the halo, inside the panel.</summary>
    internal static Rectangle PressRegion(Rectangle target) =>
        Rectangle.Intersect(Rectangle.Inflate(PressShapeOf(target), DashboardPressBob.Halo, DashboardPressBob.Halo), new Rectangle(0, 0, Width, Height));

    /// <summary>Everything the bob can ever change: the region plus the reach of the pop, inside the panel.</summary>
    internal static Rectangle PressBobArea(Rectangle target)
    {
        var region = PressRegion(target);
        return region.Width <= 0 || region.Height <= 0 ? Rectangle.Empty
            : Rectangle.Intersect(Rectangle.Inflate(region, DashboardPressBob.Reach, DashboardPressBob.Reach), new Rectangle(0, 0, Width, Height));
    }

    /// <summary>The scale of the pressed control (1 at rest, below 1 pressed in, above 1 the pop).</summary>
    internal static float PressScale(Rectangle target, float position) => 1 - DashboardPressBob.SqueezeFor(PressShapeOf(target).Size) * position;

    /// <summary>The region scaled about the control's centre.</summary>
    internal static RectangleF PressedRegion(Rectangle target, float position)
    {
        var region = PressRegion(target);
        var centre = PressCentre(target);
        float scale = PressScale(target, position);
        return new RectangleF(centre.X + (region.X - centre.X) * scale, centre.Y + (region.Y - centre.Y) * scale, region.Width * scale, region.Height * scale);
    }

    /// <summary>The skin outline of a control: its shape grown by the halo, a rounded rectangle, with its signed distance and normal.</summary>
    private readonly struct PressSkin(Rectangle shape, int cornerRadius)
    {
        private readonly float cx = shape.X + shape.Width / 2f, cy = shape.Y + shape.Height / 2f;
        private readonly float radius = cornerRadius + DashboardPressBob.Halo;
        private readonly float bx = shape.Width / 2f - cornerRadius, by = shape.Height / 2f - cornerRadius;

        public float CentreX => cx;
        public float CentreY => cy;
        /// <summary>Half the width and half the height of the skin.</summary>
        public float HalfWidth => bx + radius;
        public float HalfHeight => by + radius;

        /// <summary>Signed distance from a point to the outline, negative inside.</summary>
        public float Distance(float x, float y)
        {
            float qx = MathF.Abs(x - cx) - bx, qy = MathF.Abs(y - cy) - by;
            float ox = MathF.Max(qx, 0), oy = MathF.Max(qy, 0);
            return MathF.Sqrt(ox * ox + oy * oy) + MathF.Min(MathF.Max(qx, qy), 0) - radius;
        }

        /// <summary>The outward unit normal at a point: round in a corner zone, else along the axis that is further out.</summary>
        public Vector2 Normal(float x, float y)
        {
            float dx = x - cx, dy = y - cy;
            float qx = MathF.Abs(dx) - bx, qy = MathF.Abs(dy) - by;
            float sx = dx < 0 ? -1 : 1, sy = dy < 0 ? -1 : 1;
            if (qx > 0 && qy > 0)
            {
                float length = MathF.Sqrt(qx * qx + qy * qy);
                return new Vector2(sx * qx / length, sy * qy / length);
            }
            return qx > qy ? new Vector2(sx, 0) : new Vector2(0, sy);
        }
    }

    // The patch the bob is drawn into: one reusable bitmap of the area's size (UI thread only).
    private static Bitmap? bobPatch;
    private static ImageAttributes? bobEdgeAttributes;

    /// <summary>
    /// Draws the bob in panel coordinates (the caller's transform maps panel pixels to device pixels): the control's shape, scaled about its centre,
    /// with what lies just outside the shape closing in behind it when pressed. Only the shape moves; the corners of its bounding rectangle never do.
    /// <paramref name="frame"/> is only read.
    /// </summary>
    internal static unsafe void DrawPressBob(Graphics g, Bitmap frame, PanelBob bob)
    {
        if (!bob.Moves) return;
        var shape = PressShapeOf(bob.Target);
        var area = PressBobArea(bob.Target);
        float scale = PressScale(bob.Target, bob.Position);
        if (shape.Width <= 0 || shape.Height <= 0 || area.Width <= 0 || area.Height <= 0 || scale == 1f || !float.IsFinite(scale) || scale <= 0) return;
        var skin = new PressSkin(shape, PressRadiusOf(bob.Target));
        if (bobPatch is null || bobPatch.Width != area.Width || bobPatch.Height != area.Height)
        {
            bobPatch?.Dispose();
            bobPatch = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
        }
        var source = frame.LockBits(new Rectangle(Point.Empty, frame.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var target = bobPatch.LockBits(new Rectangle(Point.Empty, bobPatch.Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try { ComposeBob((byte*)source.Scan0, source.Stride, frame.Width, frame.Height, (byte*)target.Scan0, target.Stride, area, skin, scale); }
            finally { bobPatch.UnlockBits(target); }
        }
        finally { frame.UnlockBits(source); }

        var (compositing, interpolation, pixelOffset, smoothing) = (g.CompositingMode, g.InterpolationMode, g.PixelOffsetMode, g.SmoothingMode);
        try
        {
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            if (g.TransformElements.IsIdentity)
            {
                // The VR path: the bytes go in exactly.
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.DrawImage(bobPatch, area, 0, 0, area.Width, area.Height, GraphicsUnit.Pixel);
            }
            else
            {
                // The desktop control is scaled: the patch's border pixels equal the picture, so they must not fade towards the outside.
                if (bobEdgeAttributes is null)
                {
                    bobEdgeAttributes = new ImageAttributes();
                    bobEdgeAttributes.SetWrapMode(WrapMode.TileFlipXY);
                }
                g.CompositingMode = CompositingMode.SourceOver;
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.DrawImage(bobPatch, area, 0, 0, area.Width, area.Height, GraphicsUnit.Pixel, bobEdgeAttributes);
            }
        }
        finally
        {
            (g.CompositingMode, g.InterpolationMode, g.PixelOffsetMode, g.SmoothingMode) = (compositing, interpolation, pixelOffset, smoothing);
        }
    }

    /// <summary>
    /// The patch of <paramref name="area"/>: the picture, and where the skin outline or the scaled one reaches a pixel, the mix of
    /// the scaled button (cover), the surroundings that close in along the outline's normal (back) and the picture.
    /// </summary>
    private static unsafe void ComposeBob(byte* frame, int frameStride, int frameWidth, int frameHeight, byte* patch, int patchStride, Rectangle area, in PressSkin skin, float scale)
    {
        for (int row = 0; row < area.Height; row++)
            Buffer.MemoryCopy(frame + (long)(area.Y + row) * frameStride + area.X * 4L, patch + (long)row * patchStride, area.Width * 4L, area.Width * 4L);

        float centreX = skin.CentreX, centreY = skin.CentreY, inverse = 1f / scale;
        float reachX = skin.HalfWidth * MathF.Max(1f, scale) + 1f, reachY = skin.HalfHeight * MathF.Max(1f, scale) + 1f;
        int left = Math.Max(area.Left, (int)MathF.Floor(centreX - reachX)), right = Math.Min(area.Right, (int)MathF.Ceiling(centreX + reachX));
        int top = Math.Max(area.Top, (int)MathF.Floor(centreY - reachY)), bottom = Math.Min(area.Bottom, (int)MathF.Ceiling(centreY + reachY));
        for (int y = top; y < bottom; y++)
        {
            float py = y + .5f;
            byte* line = patch + (long)(y - area.Y) * patchStride;
            for (int x = left; x < right; x++)
            {
                float px = x + .5f;
                float scaledX = centreX + (px - centreX) * inverse, scaledY = centreY + (py - centreY) * inverse;
                float cover = Math.Clamp(.5f - skin.Distance(scaledX, scaledY) * scale, 0f, 1f);
                float distance = skin.Distance(px, py);
                float back = Math.Clamp(.5f - distance, 0f, 1f);
                if (cover == 0f && back == 0f) continue; // keeps the picture's pixel
                Vector4 result;
                if (cover >= 1f) result = SampleBilinear(frame, frameStride, frameWidth, frameHeight, scaledX, scaledY);
                else
                {
                    Vector4 mixed = Load(frame + (long)y * frameStride + x * 4L);
                    if (back > 0f)
                    {
                        var normal = skin.Normal(px, py);
                        float outward = .5f - distance;
                        mixed = Vector4.Lerp(mixed, SampleBilinear(frame, frameStride, frameWidth, frameHeight, px + normal.X * outward, py + normal.Y * outward), back);
                    }
                    result = cover > 0f ? Vector4.Lerp(mixed, SampleBilinear(frame, frameStride, frameWidth, frameHeight, scaledX, scaledY), cover) : mixed;
                }
                byte* at = line + (x - area.X) * 4L;
                at[0] = (byte)Math.Clamp(result.X + .5f, 0f, 255f);
                at[1] = (byte)Math.Clamp(result.Y + .5f, 0f, 255f);
                at[2] = (byte)Math.Clamp(result.Z + .5f, 0f, 255f);
                at[3] = (byte)Math.Clamp(result.W + .5f, 0f, 255f);
            }
        }
    }

    private static unsafe Vector4 Load(byte* pixel) => new(pixel[0], pixel[1], pixel[2], pixel[3]);

    /// <summary>The picture sampled bilinear at a point (pixel centres at .5), every position clamped to the panel.</summary>
    private static unsafe Vector4 SampleBilinear(byte* frame, int stride, int width, int height, float x, float y)
    {
        float u = Math.Clamp(x - .5f, 0f, width - 1f), v = Math.Clamp(y - .5f, 0f, height - 1f);
        float floorU = MathF.Floor(u), floorV = MathF.Floor(v);
        int x0 = (int)floorU, y0 = (int)floorV, x1 = Math.Min(x0 + 1, width - 1), y1 = Math.Min(y0 + 1, height - 1);
        float fx = u - floorU, fy = v - floorV;
        byte* upper = frame + (long)y0 * stride, lower = frame + (long)y1 * stride;
        var topLine = Vector4.Lerp(Load(upper + x0 * 4L), Load(upper + x1 * 4L), fx);
        var bottomLine = Vector4.Lerp(Load(lower + x0 * 4L), Load(lower + x1 * 4L), fx);
        return Vector4.Lerp(topLine, bottomLine, fy);
    }

    /// <summary>
    /// The hit rectangle of the control drawn under the point, also when it does not answer right now (a disabled row, a stepper end at its limit,
    /// the picked chip of a two-chip row, a saved-list button with no action). Empty when no control is drawn there.
    /// </summary>
    internal static Rectangle DrawnTargetAt(PointF point, PanelState state)
    {
        hitDrawn = true;
        try { return HitTarget(point, state).Bounds; }
        finally { hitDrawn = false; }
    }
}
