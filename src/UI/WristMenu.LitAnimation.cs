// Wrist menu lit button animation: WristPanelCache keeps the last panel picture and what was under each lit button; RenderLitStep draws only the lit buttons again (the buttons never overlap, so this equals a full render).
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

/// <summary>The panel picture of the last full <see cref="WristMenu.Render"/> that was given this cache, with a copy of the pixels under every lit button.</summary>
internal sealed class WristPanelCache : IDisposable
{
    internal sealed record Lit(Rectangle Region, Bitmap Under, Rectangle Bounds, string Label, string Key, bool Frame);

    private Bitmap? bitmap;
    private byte[]? rgba;
    private float scaleX = 1, scaleY = 1;
    private readonly List<Lit> lits = [];

    /// <summary>True when a full render left a picture with at least one lit button to draw again.</summary>
    internal bool CanStep => bitmap is not null && rgba is not null && lits.Count > 0;
    internal int LitCount => lits.Count;
    internal IReadOnlyList<Lit> Items => lits;
    internal Bitmap? Picture => bitmap;
    internal byte[]? Pixels => rgba;
    internal float ScaleX => scaleX;
    internal float ScaleY => scaleY;

    /// <summary>A full render starts on <paramref name="target"/> (drawn with a scale of <paramref name="x"/> and <paramref name="y"/> from texture to picture pixels). The old picture goes.</summary>
    internal void Begin(Bitmap target, float x, float y)
    {
        Clear();
        (bitmap, scaleX, scaleY) = (target, x, y);
    }

    /// <summary>The full render is done: the pixels it returned stay as the picture the next steps patch.</summary>
    internal void End(byte[] pixels) => rgba = pixels;

    /// <summary>A lit button is about to be drawn on the picture: remember what is under it, and how to draw it.</summary>
    internal void Record(Rectangle bounds, string label, string key, bool frame)
    {
        if (bitmap is null) return;
        int pad = WristMenu.OutlinePad + 2;
        var inflated = Rectangle.Inflate(bounds, pad, pad);
        int left = (int)MathF.Floor(inflated.Left * scaleX), top = (int)MathF.Floor(inflated.Top * scaleY);
        int right = (int)MathF.Ceiling(inflated.Right * scaleX), bottom = (int)MathF.Ceiling(inflated.Bottom * scaleY);
        var region = Rectangle.Intersect(Rectangle.FromLTRB(left, top, right, bottom), new Rectangle(Point.Empty, bitmap.Size));
        if (region.IsEmpty) return;
        lits.Add(new Lit(region, bitmap.Clone(region, PixelFormat.Format32bppArgb), bounds, label, key, frame));
    }

    internal void Clear()
    {
        foreach (var item in lits) item.Under.Dispose();
        lits.Clear();
        bitmap?.Dispose();
        (bitmap, rgba) = (null, null);
    }

    public void Dispose() => Clear();

    /// <summary>Puts the pictures under the lit buttons back (byte for byte).</summary>
    internal unsafe void RestoreUnder()
    {
        foreach (var item in lits)
        {
            var source = item.Under.LockBits(new Rectangle(Point.Empty, item.Region.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var target = bitmap!.LockBits(item.Region, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int bytes = item.Region.Width * 4;
                for (int y = 0; y < item.Region.Height; y++)
                    new ReadOnlySpan<byte>((byte*)source.Scan0 + (long)y * source.Stride, bytes).CopyTo(new Span<byte>((byte*)target.Scan0 + (long)y * target.Stride, bytes));
            }
            finally
            {
                bitmap.UnlockBits(target);
                item.Under.UnlockBits(source);
            }
        }
    }

    /// <summary>Copies the lit buttons' regions of the picture into the RGBA pixels (red and blue swapped), straight from the picture into the pixel array.</summary>
    internal unsafe void CopyRegions()
    {
        var data = bitmap!.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int width = bitmap.Width;
            foreach (var item in lits)
            {
                var region = item.Region;
                int bytes = region.Width * 4;
                for (int y = region.Top; y < region.Bottom; y++)
                    DashboardPanel.RgbaToBgra(
                        new ReadOnlySpan<byte>((byte*)data.Scan0 + (long)y * data.Stride + region.Left * 4, bytes),
                        rgba!.AsSpan((y * width + region.Left) * 4, bytes));
            }
        }
        finally { bitmap.UnlockBits(data); }
    }
}

internal static partial class WristMenu
{
    /// <summary>
    /// The panel pixels again at the current <see cref="LitPattern.Time"/>, from a cache filled by <see cref="Render"/>: only the lit buttons are drawn (over what was under them) and
    /// only their regions are converted. Returns the cache's own pixel array (patched in place), or null when the cache has nothing lit to draw (do a full render then).
    /// </summary>
    public static byte[]? RenderLitStep(WristPanelCache cache)
    {
        if (!cache.CanStep) return null;
        cache.RestoreUnder();
        using (var g = Graphics.FromImage(cache.Picture!))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            if (cache.ScaleX != 1 || cache.ScaleY != 1) g.ScaleTransform(cache.ScaleX, cache.ScaleY);
            foreach (var item in cache.Items) DrawLitButton(g, item.Bounds, item.Label, item.Key, item.Frame);
        }
        cache.CopyRegions();
        return cache.Pixels;
    }
}
