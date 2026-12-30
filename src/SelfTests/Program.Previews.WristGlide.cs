// Program: --preview-ui film strips of the wrist layout editor picture's glide: the Menu card at 0 to 300 ms in a 3 x 2 grid.
using System.Drawing.Imaging;

internal static partial class Program
{
    private static void PreviewWristGlide(string folder)
    {
        const int gap = 12, labelHeight = 26;
        using var panel = new DashboardPanel();
        var page = new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true, SettingsOpen: true, WristSettingsOpen: true, WristLayoutOpen: true);
        foreach (var (from, to) in new[] { ((Columns: 4, Rows: 4), (Columns: 5, Rows: 4)), ((Columns: 4, Rows: 6), (Columns: 4, Rows: 3)) })
        {
            var card = DashboardPanel.WristEditorGeometryFor(to.Columns, to.Rows).MenuCard;
            using var strip = new Bitmap(gap + 3 * (card.Width + gap), gap + 2 * (labelHeight + card.Height + gap), PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(strip);
            g.Clear(Color.FromArgb(0x10, 0x11, 0x16));
            using var labelFont = new Font("Segoe UI", 12, FontStyle.Bold);
            for (int i = 0; i < 6; i++)
            {
                int ms = i * 60;
                RectangleF? shown = ms < WristPictureGlide.GlideMs
                    ? WristPictureGlide.At(DashboardPanel.WristPicture(from.Columns, from.Rows), DashboardPanel.WristPicture(to.Columns, to.Rows), ms) : null;
                panel.Render(page with { WristColumns = to.Columns, WristRows = to.Rows, WristPictureShown = shown });
                int x = gap + i % 3 * (card.Width + gap), y = gap + i / 3 * (labelHeight + card.Height + gap);
                g.DrawString($"{ms} ms", labelFont, Brushes.White, x, y);
                g.DrawImage(panel.Frame, new Rectangle(x, y + labelHeight, card.Width, card.Height), card, GraphicsUnit.Pixel);
            }
            strip.Save(Path.Combine(folder, $"wrist-layout-glide-{from.Columns}x{from.Rows}-{to.Columns}x{to.Rows}.png"));
        }
    }
}
