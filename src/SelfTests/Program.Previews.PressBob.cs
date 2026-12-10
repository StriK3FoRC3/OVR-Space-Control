// Program: --preview-ui strip of the dashboard press bob (press-bob-strip.png): a wide switch row, a round stepper button, a segment chip, a mode tab and a lit (on) switch row at bob positions 0, 0.5, 1 and -0.28, each cropped to its press area and enlarged 3x.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal static partial class Program
{
    private static void PreviewPressBob(string folder)
    {
        float[] positions = [0, .5f, 1, -.28f];
        const int pad = 14, scale = 3, gap = 12, labelHeight = 26;
        using var panel = new DashboardPanel();
        var drag = new PanelState(true, TeleportMode.SpaceDrag, CircleControls.Default, "", true);
        var accent = drag with { SettingsOpen = true, CenterColorPickerOpen = true };
        var lit = drag with { Bounce = true };
        var targets = new (string Name, PanelState State, Func<Rectangle> Target)[]
        {
            ("switch row", drag, () => DashboardPanel.SpaceDragRows(drag).First(r => r.Action == DashboardAction.Bounce).Tile),
            ("stepper plus", drag, () => DashboardPanel.SpaceDragRows(drag).First(r => r.Kind == RowKind.Stepper && r.Action == DashboardAction.MultiplierDown).Plus),
            ("segment chip", accent, () => PressBobSegmentHit(DashboardPanel.ColorPickerRows(accent).First(r => r.Kind == RowKind.Segment), 1)),
            ("mode tab", drag, () => DashboardPanel.HitTarget(new PointF(16 + 222 + 100, 90), drag).Bounds),
            ("lit switch row", lit, () => DashboardPanel.SpaceDragRows(lit).First(r => r.Action == DashboardAction.Bounce).Tile)
        };
        var panelRect = new Rectangle(0, 0, DashboardPanel.Width, DashboardPanel.Height);
        using var picture = new Bitmap(DashboardPanel.Width, DashboardPanel.Height, PixelFormat.Format32bppArgb);
        var cells = new List<(Rectangle Crop, Bitmap[] Pictures)>();
        try
        {
            foreach (var (_, state, targetOf) in targets)
            {
                panel.Render(state);
                var target = targetOf();
                var crop = Rectangle.Intersect(Rectangle.Inflate(DashboardPanel.PressBobArea(target), pad, pad), panelRect);
                var pictures = new Bitmap[positions.Length];
                for (int i = 0; i < positions.Length; i++)
                {
                    var bytes = panel.CopyBgra(new DashboardPointerFrame(null, Rectangle.Empty, 0, new PanelBob(target, positions[i])));
                    var data = picture.LockBits(panelRect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                    try { Marshal.Copy(bytes, 0, data.Scan0, bytes.Length); }
                    finally { picture.UnlockBits(data); }
                    pictures[i] = picture.Clone(crop, PixelFormat.Format32bppArgb);
                }
                cells.Add((crop, pictures));
            }
            int columnWidth = cells.Max(c => c.Crop.Width) * scale;
            int height = labelHeight + cells.Sum(c => c.Crop.Height * scale + gap) + gap;
            using var strip = new Bitmap(gap + positions.Length * (columnWidth + gap), height, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(strip);
            g.Clear(Color.FromArgb(0x10, 0x11, 0x16));
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using var labelFont = new Font("Segoe UI", 12, FontStyle.Bold);
            int y = labelHeight;
            foreach (var (crop, pictures) in cells)
            {
                for (int i = 0; i < positions.Length; i++)
                {
                    int x = gap + i * (columnWidth + gap);
                    if (y == labelHeight) g.DrawString($"position {positions[i]:0.##}", labelFont, Brushes.White, x, 3);
                    g.DrawImage(pictures[i], new Rectangle(x, y, crop.Width * scale, crop.Height * scale), new Rectangle(0, 0, crop.Width, crop.Height), GraphicsUnit.Pixel);
                }
                y += crop.Height * scale + gap;
            }
            strip.Save(Path.Combine(folder, "press-bob-strip.png"));
        }
        finally { foreach (var (_, pictures) in cells) foreach (var cell in pictures) cell.Dispose(); }
    }
}
