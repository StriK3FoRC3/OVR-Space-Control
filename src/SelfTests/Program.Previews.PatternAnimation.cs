// Program: --preview-ui film strip of the moving lit pattern (pattern-animation-strip.png): a lit switch row, the big switch card and a lit wrist button at 0, 5, 10, 15 and 20 s.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal static partial class Program
{
    private static void PreviewPatternAnimation(string folder)
    {
        long[] seconds = [0, 5, 10, 15, 20];
        const int pad = 12, labelHeight = 26, rowTile = 58, card = 84;
        var wristGrid = WristLayout.Create(["SpaceDrag", "Flight", "Teleport", "Circle", "toggle:Walls", "toggle:Boundaries", null, null], 4, 2, null);
        int flySlot = 1;
        var button = Rectangle.Inflate(wristGrid.Bounds(flySlot), WristMenu.OutlinePad, WristMenu.OutlinePad);
        int columnWidth = 480 + pad, rowsHeight = labelHeight + rowTile + pad + card + pad + button.Height + pad;
        using var strip = new Bitmap(pad + seconds.Length * columnWidth, rowsHeight + pad, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(strip);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.FromArgb(0x20, 0x22, 0x2C));
        using var labelFont = new Font("Segoe UI", 12, FontStyle.Bold);
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        try
        {
            for (int i = 0; i < seconds.Length; i++)
            {
                LitPattern.Time = seconds[i] * 1000;
                int x = pad + i * columnWidth;
                g.DrawString($"{seconds[i]} s", labelFont, Brushes.White, x, 3);
                DashboardPanel.SwitchTile(g, new Rectangle(x, labelHeight, 480, rowTile), "Show boundaries", true);
                DashboardPanel.MainSwitchCard(g, new Rectangle(x, labelHeight + rowTile + pad, 480, card), "Space Drag", true);
                var wrist = WristMenu.Render(TeleportMode.Flight, wristGrid, null, true, default, drawBackground: false);
                using var wristPicture = new Bitmap(wristGrid.UploadSize.Width, wristGrid.UploadSize.Height, PixelFormat.Format32bppArgb);
                for (int p = 0; p < wrist.Length; p += 4) (wrist[p], wrist[p + 2]) = (wrist[p + 2], wrist[p]);
                var data = wristPicture.LockBits(new Rectangle(Point.Empty, wristPicture.Size), ImageLockMode.WriteOnly, wristPicture.PixelFormat);
                try { Marshal.Copy(wrist, 0, data.Scan0, wrist.Length); }
                finally { wristPicture.UnlockBits(data); }
                g.DrawImage(wristPicture, new Rectangle(x, labelHeight + rowTile + pad + card + pad, button.Width, button.Height), button, GraphicsUnit.Pixel);
            }
        }
        finally { LitPattern.Time = 0; }
        strip.Save(Path.Combine(folder, "pattern-animation-strip.png"));
    }
}
