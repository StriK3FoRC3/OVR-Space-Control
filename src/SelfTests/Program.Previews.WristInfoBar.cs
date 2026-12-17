// Program: --preview-ui pictures of the wrist menu info bar drawn above the wrist panel (time only, coordinates only, both, both on 1, 2 and 6 column grids, coordinates only on 6 columns; the bar is centred and narrower for the clock alone) and the wrist settings page with its two new switches.
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

internal static partial class Program
{
    private static Bitmap RgbaBitmap(byte[] rgba, Size size)
    {
        var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
        var bgra = (byte[])rgba.Clone();
        DashboardPanel.SwapRedBlue(bgra);
        var data = bitmap.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.WriteOnly, bitmap.PixelFormat);
        try { Marshal.Copy(bgra, 0, data.Scan0, bgra.Length); }
        finally { bitmap.UnlockBits(data); }
        return bitmap;
    }

    private static void PreviewWristInfoBar(DashboardPanel panel, PanelState pickerBase, string folder)
    {
        panel.Render(pickerBase with { WristSettingsOpen = true, WristMenu = WristMenuHand.Right, WristMenuShowTime = true, WristMenuShowCoordinates = true });
        panel.SavePreview(Path.Combine(folder, "wrist-settings-info-bar.png"));
        panel.Render(pickerBase with { WristSettingsOpen = true, WristMenu = WristMenuHand.Off, WristMenuShowTime = true });
        panel.SavePreview(Path.Combine(folder, "wrist-settings-info-bar-menu-off.png"));

        var offset = new Vector3(1.25f, 0f, -3.4f);
        Vector3? rotation = new Vector3(-12.3f, 123.4f, 4.5f);
        var now = new DateTime(2026, 12, 7, 14, 35, 0);
        var oneColumn = WristLayout.Create(["SpaceDrag", "Flight", "Teleport"], 1, 3, null);
        void Save(string file, WristLayout grid, bool time, bool coordinates)
        {
            var texts = WristInfoBar.Texts(time, coordinates, now, offset, rotation);
            var layout = WristInfoBar.Layout(texts, grid.TextureWidth);
            var upload = WristInfoBar.UploadSizeFor(layout, grid);
            using var bar = RgbaBitmap(WristInfoBar.Render(layout, upload), upload);
            using var wrist = RgbaBitmap(WristMenu.Render(TeleportMode.SpaceDrag, grid), grid.UploadSize);
            const int pad = 16, gap = WristInfoBar.Gap + 6;
            using var picture = new Bitmap(grid.UploadSize.Width + 2 * pad, upload.Height + gap + grid.UploadSize.Height + 2 * pad, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(picture))
            {
                g.Clear(Color.FromArgb(0x30, 0x34, 0x44));
                g.DrawImage(bar, pad + (grid.UploadSize.Width - upload.Width) / 2, pad);
                g.DrawImage(wrist, pad, pad + upload.Height + gap);
            }
            picture.Save(Path.Combine(folder, file));
        }
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        Save("wrist-info-bar-time.png", WristLayout.All, true, false);
        Save("wrist-info-bar-coordinates.png", WristLayout.All, false, true);
        Save("wrist-info-bar-both.png", WristLayout.All, true, true);
        Save("wrist-info-bar-both-1-column.png", oneColumn, true, true);
        Save("wrist-info-bar-both-2-columns.png", WristLayout.Create(["SpaceDrag", "Flight", "Teleport", "Circle"], 2, 2, null), true, true);
        var sixColumns = WristLayout.Create(["SpaceDrag", "Flight", "Teleport", "Circle", "Sweep", "toggle:Walls"], 6, 1, null);
        Save("wrist-info-bar-both-6-columns.png", sixColumns, true, true);
        Save("wrist-info-bar-coordinates-6-columns.png", sixColumns, false, true);
        var fourColumns = WristLayout.Create(["SpaceDrag", "Flight", "Teleport", "Circle", "Sweep", "toggle:Walls", null, null, null, null, null, null], 4, 3, null);
        Save("wrist-info-bar-coordinates-4-columns.png", fourColumns, false, true);
        Save("wrist-info-bar-both-4-columns.png", fourColumns, true, true);
    }
}
