// Dashboard panel lit tile animation: Render records every lit tile (bounds, the picture under it, how to draw it) and every switch row with its pattern key (UnlitSwitchKeys); AnimateLit redraws only those tiles into the panel bitmap.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal sealed partial class DashboardPanel
{
    // Purple: recorded while the custom pattern editor draws in its fixed purple (AnimateLit draws it in purple again).
    private sealed record LitDraw(Rectangle Bounds, Bitmap Under, Action<Graphics> Draw, bool Purple);

    // One list for the last Render (like hoverShapes). The panel that rendered last owns it: another panel's AnimateLit does nothing.
    private static readonly List<LitDraw> litDraws = [];
    // Every switch / main row of the last Render (action, pattern key, drawn lit): HandleAction asks which ones were off (UnlitSwitchKeys).
    private static readonly List<(DashboardAction Action, string Key, bool Lit)> litSwitches = [];
    private static Bitmap? litCanvas;
    private static DashboardPanel? litOwner;

    private void BeginLitRecord()
    {
        foreach (var item in litDraws) item.Under.Dispose();
        litDraws.Clear();
        litSwitches.Clear();
        (litCanvas, litOwner) = (Frame, this);
    }

    /// <summary>
    /// Draws a lit tile with <paramref name="draw"/> (the whole tile: lit fill, texts, switch) and remembers it, with the picture that was under it, so <see cref="AnimateLit"/> can draw it again.
    /// The picture under it keeps the rounded corners clean: the tile is drawn over the same pixels every time, never over its own last picture.
    /// </summary>
    private static void LitLayer(Graphics g, Rectangle bounds, Action<Graphics> draw)
    {
        if (litCanvas is { } canvas && new Rectangle(0, 0, canvas.Width, canvas.Height).Contains(bounds))
            litDraws.Add(new LitDraw(bounds, canvas.Clone(bounds, PixelFormat.Format32bppArgb), draw, fixedPurple));
        draw(g);
    }

    private unsafe void RestoreUnder(LitDraw item)
    {
        var bounds = item.Bounds;
        var source = item.Under.LockBits(new Rectangle(Point.Empty, bounds.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var target = Frame.LockBits(bounds, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            int bytes = bounds.Width * 4;
            for (int y = 0; y < bounds.Height; y++)
                new ReadOnlySpan<byte>((byte*)source.Scan0 + (long)y * source.Stride, bytes).CopyTo(new Span<byte>((byte*)target.Scan0 + (long)y * target.Stride, bytes));
        }
        finally
        {
            Frame.UnlockBits(target);
            item.Under.UnlockBits(source);
        }
    }

    /// <summary>The pattern keys of the switch and main rows of this panel's last Render that have <paramref name="action"/> and were not lit (empty for another panel). Pressing such a row turns it on: its activation, so it gets a new pattern.</summary>
    internal IEnumerable<string> UnlitSwitchKeys(DashboardAction action)
    {
        if (litOwner != this) return [];
        action = LitRowAction(action);
        List<string>? keys = null;
        foreach (var row in litSwitches)
            if (row.Action == action && !row.Lit) (keys ??= []).Add(row.Key);
        return keys ?? [];
    }

    /// <summary>
    /// The action a switch row is recorded and looked up under. The wrist buttons (Idle Bobbing, Floor bounce, Ceiling bounce) press their own actions and the Spiderman page's walls row its own,
    /// but each turns on the same switch as the dashboard row with <see cref="DashboardAction.IdleHoverBobbing"/>, <see cref="DashboardAction.Bounce"/>, <see cref="DashboardAction.CeilingToggle"/> or <see cref="DashboardAction.DragWalls"/>.
    /// </summary>
    internal static DashboardAction LitRowAction(DashboardAction action) => action switch
    {
        DashboardAction.WristBobbingAll => DashboardAction.IdleHoverBobbing,
        DashboardAction.WristFloorBounceAll => DashboardAction.Bounce,
        DashboardAction.WristCeilingBounceAll => DashboardAction.CeilingToggle,
        DashboardAction.SpidermanWalls => DashboardAction.DragWalls,
        _ => action
    };

    /// <summary>The <see cref="LitPattern.Time"/> the lit tiles were last drawn with (set by <see cref="Render"/> and every <see cref="AnimateLit"/> call, also one with nothing to draw).</summary>
    internal long LitDrawnTime { get; private set; }

    /// <summary>True when the last <see cref="Render"/> of this panel drew at least one lit tile (there is something to animate).</summary>
    internal bool HasLitTiles => litOwner == this && litDraws.Count > 0;

    /// <summary>Fills <paramref name="into"/> (cleared first) with the rectangles <see cref="AnimateLit"/> draws, in panel pixels.</summary>
    internal void CopyLitBounds(List<Rectangle> into)
    {
        into.Clear();
        if (litOwner != this) return;
        foreach (var item in litDraws) into.Add(item.Bounds);
    }

    /// <summary>How many lit tiles <see cref="AnimateLit"/> would draw.</summary>
    internal int LitTileCount => litOwner == this ? litDraws.Count : 0;

    /// <summary>
    /// Draws every lit tile of the last Render again at the current <see cref="LitPattern.Time"/>, into <see cref="Frame"/>, clipped to the tile. Nothing else is drawn.
    /// False when there is nothing to draw.
    /// </summary>
    internal bool AnimateLit()
    {
        LitDrawnTime = LitPattern.Time;
        if (!HasLitTiles) return false;
        // The pictures under the tiles go back byte for byte (DrawImage would blend the edge rows), then the tiles are drawn over them.
        foreach (var item in litDraws) RestoreUnder(item);
        using var g = Graphics.FromImage(Frame);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        foreach (var item in litDraws)
        {
            g.SetClip(item.Bounds);
            if (!item.Purple)
            {
                item.Draw(g);
                continue;
            }
            // The custom pattern editor's tiles: purple again, then the user's colours back (Render does the same in DrawCustomEditor).
            int accent = InterfaceStyle.Accent.ToArgb() & 0xffffff;
            int? accent2 = InterfaceStyle.Accent2IsAuto ? null : InterfaceStyle.Accent2.ToArgb() & 0xffffff;
            fixedPurple = true;
            InterfaceStyle.ApplyAccentQuietly(InterfaceStyle.Purple.ToArgb() & 0xffffff);
            try { item.Draw(g); }
            finally
            {
                fixedPurple = false;
                InterfaceStyle.ApplyAccentQuietly(accent, accent2);
            }
        }
        return true;
    }
}
