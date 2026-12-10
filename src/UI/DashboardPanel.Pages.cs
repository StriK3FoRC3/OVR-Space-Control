// Dashboard panel pixel copy (CopyBgra, CopyRgba, SwapRedBlue, RgbaToBgra) and the VR hover and pointer drawing.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

internal sealed partial class DashboardPanel
{
    public byte[] CopyBgra(DashboardPointerFrame pointer)
    {
        if (pointer.Position is null && !pointer.Bob.Moves)
        {
            CopyBgra(Frame, pixels);
            return pixels;
        }

        using (var g = Graphics.FromImage(vrFrame))
        {
            g.DrawImageUnscaled(Frame, 0, 0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DrawPressBob(g, Frame, pointer.Bob);
            if (pointer.Position is Point position)
            {
                DrawHover(g, pointer.HoverBounds, pointer.HoverOpacity, pointer.Bob);
                DrawPointer(g, position);
            }
        }
        CopyBgra(vrFrame, pixels);
        return pixels;
    }

    /// <summary>The VR pointer: a white dot (12 px) in a bright accent ring with a small glow, about 19 px across.</summary>
    private static void DrawPointer(Graphics g, Point position)
    {
        void Disc(float diameter, Color color)
        {
            using var brush = new SolidBrush(color);
            g.FillEllipse(brush, position.X - diameter / 2f, position.Y - diameter / 2f, diameter, diameter);
        }
        var bright = InterfaceStyle.AccentBright;
        Disc(29, Color.FromArgb(26, bright));
        Disc(24, Color.FromArgb(46, bright));
        Disc(19, bright);
        Disc(12, Color.White);
    }

    /// <summary>Hover: a lighter fill and a 2 px bright accent ring in the shape the control registered (circle, pill, rounded tile); red for the buttons that throw something away.</summary>
    internal static void DrawHover(Graphics g, Rectangle target, byte opacity, PanelBob bob = default)
    {
        if (target.IsEmpty || opacity == 0) return;
        if (!bob.Moves || bob.Target != target)
        {
            DrawHoverShape(g, target, opacity);
            return;
        }
        // The pressed control: the whole highlight scales about the centre of the shape that scales, so the ring stays on the button's edge.
        var centre = PressCentre(target);
        float scale = PressScale(target, bob.Position);
        var saved = g.Save();
        try
        {
            g.TranslateTransform(centre.X, centre.Y);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-centre.X, -centre.Y);
            DrawHoverShape(g, target, opacity);
        }
        finally { g.Restore(saved); }
    }

    private static void DrawHoverShape(Graphics g, Rectangle target, byte opacity)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; // same hint as Render, so the redrawn label matches the one it covers
        // A control whose hit rectangle is bigger than what is drawn (the segment chips) has its own shape: the ring follows it, like the press bob.
        Rectangle bounds;
        int radius;
        if (pressShapes.TryGetValue(target, out var press)) (bounds, radius) = (press.Shape, press.Radius);
        else
        {
            var (hoverRadius, inset) = hoverShapes.TryGetValue(target, out var shape) ? shape : (DefaultHoverRadius, 0);
            (bounds, radius) = (Rectangle.Inflate(target, -inset, -inset), hoverRadius);
        }
        radius = Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2);
        bool destructive = destructiveTargets.Contains(target);
        float scale = Math.Min(1f, opacity / 220f);
        using var outline = InterfaceStyle.Rounded(bounds, radius);
        using var fill = new SolidBrush(destructive ? Color.FromArgb((int)(210 * scale), 210, 36, 48) : Color.FromArgb((int)(23 * scale), Color.White));
        g.FillPath(fill, outline);
        if (destructive)
        {
            using var edge = new Pen(Color.FromArgb((int)(220 * scale), 210, 36, 48), 1);
            g.DrawPath(edge, outline);
        }
        else RingRounded(g, bounds, radius, Color.FromArgb((int)(255 * scale), InterfaceStyle.AccentBright));
        // The red fill covers the content; redraw the icon and label on top so only the button background turns red.
        if (destructive && destructiveContent.TryGetValue(target, out var redraw)) redraw(g);
    }

    /// <summary>The bitmap's pixels as RGBA, in one pass (the stride of a 32 bit bitmap is its width times 4).</summary>
    public static unsafe void CopyRgba(Bitmap bitmap, byte[] pixels)
    {
        var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try { RgbaToBgra(new ReadOnlySpan<byte>((void*)data.Scan0, pixels.Length), pixels); }
        finally { bitmap.UnlockBits(data); }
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


    /// <summary>
    /// RGBA to BGRA (red and blue swapped) in one pass from <paramref name="source"/> into <paramref name="target"/> (at least as long; only the source length is written).
    /// Vectorised (AVX2 or 128-bit shuffle), scalar for the rest and where no vector support exists.
    /// </summary>
    internal static void RgbaToBgra(ReadOnlySpan<byte> source, Span<byte> target)
    {
        if (target.Length < source.Length) throw new ArgumentException("Target is too short.", nameof(target));
        int i = 0;
        if (System.Runtime.Intrinsics.X86.Avx2.IsSupported)
        {
            var mask = Vector256.Create(
                (byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15,
                2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15);
            for (; i <= source.Length - 32; i += 32)
                System.Runtime.Intrinsics.X86.Avx2.Shuffle(Vector256.Create<byte>(source.Slice(i, 32)), mask).CopyTo(target.Slice(i, 32));
        }
        if (Vector128.IsHardwareAccelerated)
        {
            var mask = Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15);
            for (; i <= source.Length - 16; i += 16)
                Vector128.Shuffle(Vector128.Create<byte>(source.Slice(i, 16)), mask).CopyTo(target.Slice(i, 16));
        }
        for (; i + 3 < source.Length; i += 4)
        {
            byte red = source[i], blue = source[i + 2];
            target[i] = blue;
            target[i + 1] = source[i + 1];
            target[i + 2] = red;
            target[i + 3] = source[i + 3];
        }
        for (; i < source.Length; i++) target[i] = source[i]; // a tail under one pixel: copied (the old swap loop would not have been valid there)
    }

    private static Color OpaqueRgb(int rgb) => Color.FromArgb(unchecked((int)0xff000000) | rgb);

}
