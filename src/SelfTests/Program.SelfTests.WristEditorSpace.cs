// Program: self-test of where the wrist layout editor puts its grid picture, list and note, for all 100 grid sizes.
internal static partial class Program
{
    private static void TestWristEditorSpace(SelfTestContext ctx)
    {
        const int left = 16, right = left + DashboardPanel.FullTopWidth; // the content area of the page
        const int clearOfTitle = DashboardPanel.WristMenuTitleRight + 20;
        var page = ctx.WristPage with { WristLayoutOpen = true };
        Rectangle menuCard = new(left, 320, 772, 384), listCard = new(right - 316, 320, 316, 384);
        var inner = Rectangle.FromLTRB(menuCard.X + 14, 334, menuCard.Right - 14, 690);
        static Point Middle(Rectangle r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);
        var sizes = Enumerable.Range(1, WristLayout.MaxColumns).SelectMany(columns => Enumerable.Range(1, WristLayout.MaxRows).Select(rows => (Columns: columns, Rows: rows))).ToArray();
        // The scale in the area under the title, and the scale of the very first editor.
        static float UnderTitle(int columns, int rows) => Math.Min(.8f, Math.Min(744f / WristLayout.TextureWidthFor(columns), 310f / WristLayout.TextureHeightFor(rows)));
        static float Original(int columns, int rows) => Math.Min(.65f, Math.Min(744f / WristLayout.TextureWidthFor(columns), 230f / WristLayout.TextureHeightFor(rows)));

        // Every grid size: the two cards, the picture and the list stay where they belong.
        var misplaced = new List<string>();
        var smaller = new List<string>();
        foreach (var (columns, rows) in sizes)
        {
            var places = DashboardPanel.WristEditorGeometryFor(columns, rows);
            bool ok = places.MenuCard == menuCard && places.ListCard == listCard && places.ListColumns == 2 &&
                inner.Contains(places.PictureArea) && places.PictureArea.Contains(places.Picture) && inner.Contains(places.Picture) &&
                (places.Picture.Left >= clearOfTitle || places.Picture.Top >= 380) &&
                places.ListCard.Contains(places.ListArea) && places.ListCard.Contains(places.ScrollTrack) && places.ListArea.Right < places.ScrollTrack.Left;
            foreach (int scroll in new[] { 0, places.ScrollMax(DashboardPanel.WristMaxItems) })
                for (int at = 0; at < DashboardPanel.WristMaxItems; at++)
                {
                    var card = places.Card(at, scroll);
                    var shown = Rectangle.Intersect(card, places.ListArea);
                    ok &= card.Left >= places.ListArea.Left && card.Right <= places.ListArea.Right && (shown.IsEmpty || places.ListCard.Contains(shown));
                }
            if (!ok) misplaced.Add($"{columns}x{rows}");

            if (places.Scale < UnderTitle(columns, rows) || places.Scale < Original(columns, rows)) smaller.Add($"{columns}x{rows}");
        }
        Check(misplaced.Count == 0, "At every grid size the wrist editor's cards stay in their places, the picture lies inside the Menu card clear of its title and every list card and the scroll bar in the list card: " + string.Join(", ", misplaced));
        var tall = DashboardPanel.WristEditorGeometryFor(4, 6);
        Check(smaller.Count == 0 && Math.Abs(tall.Scale - 356f / 864) < 1e-6f && tall.Scale >= 1.5f * Original(4, 6),
            "The grid picture is at no size smaller than under the title or in the first editor, and half as big again at 4 x 6: " + string.Join(", ", smaller));

        // A tall grid goes up beside the title, a wide one stays under it at full width, a tie stays under it.
        var flat = DashboardPanel.WristEditorGeometryFor(4, 2);
        var wide = DashboardPanel.WristEditorGeometryFor(6, 4);
        var one = DashboardPanel.WristEditorGeometryFor(1, 1);
        var square = DashboardPanel.WristEditorGeometryFor(3, 3);
        var biggest = DashboardPanel.WristEditorGeometryFor(10, 10);
        var beside = Rectangle.FromLTRB(clearOfTitle, 334, menuCard.Right - 14, 690);
        var under = new Rectangle(menuCard.X + 14, 380, 744, 310);
        // On the card's middle line where that clears the title (4 x 6), pushed right where it does not (3 x 3, 10 x 10).
        int middle = menuCard.X + menuCard.Width / 2;
        Check(tall.PictureArea == beside && tall.Picture.Size == new Size(394, 356) && tall.Picture.Top == 334 && Middle(tall.Picture).X == middle &&
            flat.PictureArea == under && Math.Abs(flat.Scale - 744f / 958) < 1e-6f && flat.Picture.Width >= 743 &&
            wide.PictureArea == under && wide.Picture.Width >= 743 &&
            one.PictureArea == under && one.Scale == .8f && Middle(one.Picture).X == middle &&
            square.PictureArea == beside && square.Scale == .8f && square.Picture.Left == clearOfTitle &&
            biggest.PictureArea == beside && Math.Abs(biggest.Scale - 356f / 1428) < 1e-6f && biggest.Picture.Left == clearOfTitle,
            $"The wrist editor puts 4 x 6, 3 x 3 and 10 x 10 beside the title and 4 x 2, 6 x 4 and 1 x 1 under it (4 x 6 {tall.Picture}, 4 x 2 {flat.Picture}, 6 x 4 {wide.Picture}, 3 x 3 {square.Picture}, 10 x 10 {biggest.Picture})");

        // Round trips on grids of both places: cells and list cards are found where they are drawn.
        var patterns = Enumerable.Range(0, 30).Select(i => ($"p{i}.json", $"Pattern {i}")).ToArray();
        foreach (var (columns, rows) in new[] { (4, 6), (4, 2), (3, 3), (10, 10), (1, 1), (10, 1), (1, 10) })
        {
            var places = DashboardPanel.WristEditorGeometryFor(columns, rows);
            var state = page with { WristColumns = columns, WristRows = rows, WristSlots = new string?[columns * rows], WristPatterns = patterns };
            bool cells = Enumerable.Range(0, columns * rows).All(cell => DashboardPanel.WristDropCell(Middle(DashboardPanel.WristPictureCell(cell, columns, rows)), state) == cell);
            // With a button in every cell, a click on each finds it.
            var filled = state with { WristSlots = [.. Enumerable.Range(0, columns * rows).Select(i => WristEntry.PatternKey($"f{i}.json"))],
                WristPatterns = [.. Enumerable.Range(0, columns * rows).Select(i => ($"f{i}.json", $"Full {i}"))] };
            cells &= Enumerable.Range(0, columns * rows).All(cell => DashboardPanel.HitTest(Middle(DashboardPanel.WristPictureCell(cell, columns, rows)), filled) == DashboardAction.WristGridCell + cell);
            int items = DashboardPanel.WristItemCount(state), max = places.ScrollMax(items);
            int height = (items + 1) / 2 * 83 - 8;
            var found = new HashSet<int>();
            bool cards = true;
            // Steps of less than the list's height, so every card is visible at one of them.
            for (int scroll = 0; ; scroll = Math.Min(scroll + 166, max))
            {
                for (int at = 0; at < items; at++)
                {
                    var shown = Rectangle.Intersect(places.Card(at, scroll), places.ListArea);
                    if (shown.Width <= 0 || shown.Height <= 0) continue;
                    found.Add(at);
                    cards &= DashboardPanel.HitTest(Middle(shown), state with { WristScroll = scroll }) == DashboardAction.WristPaletteItem + at;
                }
                if (scroll >= max) break;
            }
            var track = places.ScrollTrack;
            bool scrollBar = places.ContentHeight(items) == height && max == height - places.ListArea.Height && max > 0 &&
                places.ScrollThumb(0, items).Top == track.Top && places.ScrollThumb(max, items).Bottom == track.Bottom &&
                places.ScrollThumb(0, items).Height == Math.Clamp(track.Height * places.ListArea.Height / height, 30, track.Height) &&
                DashboardPanel.HitTest(Middle(track), state) == DashboardAction.WristScroll &&
                places.Card(items - 1, max).Bottom == places.ListArea.Bottom;
            Check(cells && cards && found.Count == items && scrollBar,
                $"On the {columns} x {rows} grid every picture cell and every list card is found where it is drawn, and the scroll bar matches the list's height (cells {cells}, cards {cards} {found.Count} of {items}, bar {scrollBar})");
        }

        // The "cells used" note in the page's top row, at every size with an empty, a barely used and a full menu.
        var all = Enumerable.Range(0, WristLayout.MaxItems).Select(i => ($"f{i}.json", $"Full {i}")).ToArray();
        using var panel = new DashboardPanel();
        using var measure = new Bitmap(1, 1);
        using var g = Graphics.FromImage(measure);
        var cancel = TargetOf(page, DashboardAction.WristLayoutCancel);
        var title = DashboardPanel.TopTitleRect(left, 424);
        var noteBounds = DashboardPanel.WristNoteBounds;
        var bad = new List<string>();
        lock (DashboardPanel.TextOverflows) DashboardPanel.TextOverflows.Clear();
        foreach (var (columns, rows) in sizes)
            foreach (int used in new[] { 0, 1, columns * rows }.Distinct())
            {
                string?[] slots = [.. all.Take(used).Select(item => WristEntry.PatternKey(item.Item1)), .. new string?[columns * rows - used]];
                var log = new List<(string Value, int Size)>();
                var placed = new List<(string Value, Rectangle Bounds, SizeF Measured)>();
                try { DashboardPanel.TextLog = log; DashboardPanel.TextPlaceLog = placed; panel.Render(page with { WristColumns = columns, WristRows = rows, WristSlots = slots, WristPatterns = all }); }
                finally { DashboardPanel.TextLog = null; DashboardPanel.TextPlaceLog = null; }
                string note = used == 0 ? "Empty menu stays hidden" : $"{used} of {columns * rows} cells used";
                var drawn = log.Where(t => t.Value == note).ToArray();
                if (drawn.Length != 1 || drawn[0].Size is < 14 or > 18 || placed.Single(t => t.Value == note).Bounds != noteBounds) bad.Add($"{columns}x{rows}/{used}");
            }
        Check(bad.Count == 0 && DashboardPanel.TextOverflows.Count == 0 && !noteBounds.IntersectsWith(title) && !noteBounds.IntersectsWith(cancel) &&
            noteBounds.Right == cancel.Left - 16 && noteBounds.Top == cancel.Top && noteBounds.Height == cancel.Height && noteBounds.Bottom < menuCard.Top,
            "At every grid size the note sits left of Cancel in the top row, clear of the page title and not cut off: " + string.Join(", ", bad.Take(8)) + " " + string.Join("; ", DashboardPanel.TextOverflows.Take(4)));

        // The help text is three lines that fit the page.
        var help = new List<(string Value, int Size)>();
        var places5 = new List<(string Value, Rectangle Bounds, SizeF Measured)>();
        lock (DashboardPanel.TextOverflows) DashboardPanel.TextOverflows.Clear();
        try { DashboardPanel.TextLog = help; DashboardPanel.TextPlaceLog = places5; panel.Render(page with { WristColumns = 5, WristRows = 5 }); }
        finally { DashboardPanel.TextLog = null; DashboardPanel.TextPlaceLog = null; }

        // The picture's two places rely on where the drawn title "Menu" ends, to the right and below (left-aligned, middle of its box).
        var menuTitle = places5.Single(t => t.Value == "Menu");
        float titleRight = menuTitle.Bounds.X + menuTitle.Measured.Width, titleBottom = menuTitle.Bounds.Y + (menuTitle.Bounds.Height + menuTitle.Measured.Height) / 2;
        Check(titleRight <= DashboardPanel.WristMenuTitleRight && titleBottom <= under.Top,
            $"The drawn title of the Menu card ends at or left of, and above, where the picture's geometry takes it to end ({titleRight:0.##} of {DashboardPanel.WristMenuTitleRight}, {titleBottom:0.##} of {under.Top})");
        string[] starts = ["Drag items from the list", "or drag it back", "Drop on the line"];
        var lines = starts.Select(start => help.FirstOrDefault(t => t.Value.StartsWith(start)).Value).ToArray();
        Check(lines.All(line => line is not null && DashboardPanel.TextWidth(g, line, 18) <= DashboardPanel.FullTopWidth) &&
            lines[2]!.EndsWith("Buttons keep their size: more columns or rows make the menu bigger.") && DashboardPanel.TextOverflows.Count == 0,
            "The three help lines of the wrist layout editor fit the page, and the last one says that buttons keep their size: " + string.Join("; ", DashboardPanel.TextOverflows.Take(4)));
    }
}
