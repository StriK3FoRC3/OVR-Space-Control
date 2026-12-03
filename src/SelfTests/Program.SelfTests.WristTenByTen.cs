// Program: self-test checks for the biggest wrist menu grid (10 x 10): limits, upload size, hits, layout editor picture, overlay index ranges.
using System.Numerics;
internal static partial class Program
{
    private static void CheckTenByTen(SelfTestContext ctx)
    {
        const int columns = WristLayout.MaxColumns, rows = WristLayout.MaxRows;
        var patterns = Enumerable.Range(0, 100).Select(i => ($"p{i}.json", $"Pattern {i}")).ToArray();
        string?[] keys = [.. patterns.Select(item => WristEntry.PatternKey(item.Item1))];
        var full = WristLayout.Create(keys, columns, rows, patterns);
        var texture = new Rectangle(Point.Empty, full.TextureSize);
        Vector2 CenterUv(Rectangle r) => new((r.X + r.Width / 2f) / full.TextureWidth, (r.Y + r.Height / 2f) / full.TextureHeight);
        bool allHit = full.Items.All(slot => full.HitTest(CenterUv(full.Bounds(slot))) == slot && full.CellOfSlot(slot) == slot);
        Check(WristLayout.MaxColumns == 10 && WristLayout.MaxRows == 10 && WristLayout.MaxItems == 100 && WristLayout.Create(["Fly"], 99, 99) is { Columns: 10, Rows: 10 } &&
            full.TextureSize == new Size(2368, 1428) && full.Entries.Count == 100 && full.Items.Count == 100 &&
            full.Items.All(slot => texture.Contains(full.Bounds(slot))) && allHit &&
            full.HitTest(CenterUv(full.Bounds(0))) == 0 && full.HitTest(CenterUv(full.Bounds(99))) == 99,
            "A full 10 x 10 wrist menu has 100 buttons, every one inside the texture, and the first and last are hit at their centers");

        // The uploaded image is at most 2048 pixels on a side; the layout math stays in texture pixels.
        var upload = full.UploadSize;
        bool smallGridsUnscaled = Enumerable.Range(1, 8).All(c => Enumerable.Range(1, rows).All(r =>
            WristLayout.Create(["Fly"], c, r) is var grid && grid.UploadSize == grid.TextureSize && grid.UploadScale == 1f));
        var nine = WristLayout.Create(["Fly"], 9, 1);
        var wideSpan = WristLayout.Create(["Fly", WristLayout.SpanMarker], columns, rows);
        Check(upload.Width <= WristLayout.MaxUploadSide && upload.Height <= WristLayout.MaxUploadSide && upload.Width == WristLayout.MaxUploadSide &&
            Math.Abs(upload.Width / (double)upload.Height - full.TextureWidth / (double)full.TextureHeight) < .01 &&
            smallGridsUnscaled && nine.UploadSize.Width == WristLayout.MaxUploadSide && nine.UploadSize.Width < nine.TextureWidth &&
            WristMenu.Render(TeleportMode.Fly, full).Length == upload.Width * upload.Height * 4 &&
            WristMenu.Render(TeleportMode.Fly, wideSpan).Any(value => value != 0) &&
            Math.Abs(WristMenu.WidthFor(100, full) - .16f * 2368 / 723) < 1e-5f && Math.Abs(WristMenu.HeightFor(WristMenu.WidthFor(100, full), full) / WristMenu.WidthFor(100, full) - 1428f / 2368) < 1e-5f,
            "The wrist panel image is at most 2048 pixels on a side (unscaled up to 8 columns) while the overlay still grows with the grid");

        // Action ranges and overlay indexes.
        int lastRowWide = OpenVr.WristHighlightIndex(rows - 1, 2);
        Check(DashboardAction.WristGridCell + WristLayout.MaxItems - 1 < DashboardAction.WristColumnsDown &&
            DashboardAction.WristPaletteItem + DashboardPanel.WristMaxItems - 1 < DashboardAction.WristGridCell &&
            lastRowWide == OpenVr.WristHighlightRows - 1 && OpenVr.WristHighlightIndex(0, 1) == 0 && OpenVr.WristHighlightIndex(rows - 1, 1) < lastRowWide &&
            Enumerable.Range(0, rows).SelectMany(row => new[] { 1, 2 }.Select(span => OpenVr.WristHighlightIndex(row, span))).Distinct().Count() == OpenVr.WristHighlightRows,
            "The wrist action numbers and the hover overlay rows have room for 10 x 10 cells");

        // The layout editor at 10 x 10: picture inside its area, cells that do not collapse or overlap, every cell and every line between two cells found.
        var editor = ctx.WristPage with { WristLayoutOpen = true, WristColumns = columns, WristRows = rows, WristSlots = keys, WristPatterns = patterns };
        var picture = DashboardPanel.WristPicture(columns, rows);
        var cells = Enumerable.Range(0, columns * rows).Select(cell => DashboardPanel.WristPictureCell(cell, columns, rows)).ToArray();
        static Point Middle(Rectangle r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);
        bool cellsOk = true, hitsOk = true, dropOk = true, linesOk = true;
        for (int cell = 0; cell < cells.Length; cell++)
        {
            cellsOk &= cells[cell].Width > 8 && cells[cell].Height > 8 && picture.Contains(cells[cell]);
            if (cell % columns < columns - 1) cellsOk &= cells[cell].Right <= cells[cell + 1].Left;
            if (cell + columns < cells.Length) cellsOk &= cells[cell].Bottom <= cells[cell + columns].Top;
            hitsOk &= DashboardPanel.HitTest(Middle(cells[cell]), editor) == DashboardAction.WristGridCell + cell;
            dropOk &= DashboardPanel.WristDropAt(Middle(cells[cell]), editor) == new WristDropTarget(cell, false);
            if (cell % columns < columns - 1)
                linesOk &= DashboardPanel.WristDropAt(new PointF((cells[cell].Right + cells[cell + 1].Left) / 2f, cells[cell].Y + cells[cell].Height / 2f), editor) == new WristDropTarget(cell, true);
        }
        var area = new Rectangle(54, 350, 626, 262);
        Check(area.Contains(picture) && cellsOk && hitsOk && dropOk && linesOk &&
            DashboardPanel.HitTest(new Point(184, 320), editor) == DashboardAction.WristColumnsDown && DashboardPanel.HitTest(new Point(336, 320), editor) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(490, 320), editor) == DashboardAction.WristRowsDown && DashboardPanel.HitTest(new Point(642, 320), editor) == DashboardAction.None,
            "The layout editor at 10 x 10 keeps its picture inside the area, every cell has a size and is hit and dropped on where it is drawn, and so is every line between two cells");

        // Migrating an old settings file still uses the old 6 x 4 limits.
        var many = WristLayout.Migrate(null, null, Enumerable.Range(0, 60).Select(i => $"p{i}.json"));
        Check(WristLayout.GridFor(17) == (5, 4) && WristLayout.GridFor(99) == (6, 4) && many is { Columns: 6, Rows: 4 } && many.Slots.Length == 24 && many.Slots.All(key => key is not null),
            "Old settings files migrate into at most a 6 x 4 grid, as before");
    }
}
