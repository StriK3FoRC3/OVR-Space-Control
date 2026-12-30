// Dashboard panel Wrist menu layout editor (soft glass page around the wrist menu's own look): geometry (picture scale, cells, list, scroll), row list and drawing.
using System.Drawing.Drawing2D;

internal sealed partial class DashboardPanel
{
    // Page: Cancel and Save top right, the three help lines, Columns and Rows in one slim line, then the "Menu" card (the picture) and the "Not on the menu" card (the list).
    private static readonly Rectangle WristSaveTile = new(ContentRight - 140, 126, 140, 46), WristCancelTile = new(WristSaveTile.X - ButtonGap - 140, 126, 140, 46);
    private const string WristEditorHelp = "Drag items from the list onto the grid. Drag a button to move it (or swap it with another one),\nor drag it back to the list to take it off the menu. Tap a listed item to put it in the first free cell.\nDrop on the line between two cells to make a wide button. Buttons keep their size: more columns or rows make the menu bigger.";
    private static readonly Rectangle WristColumnsTile = new(ContentLeft, 252, WideCardWidth, 58), WristRowsTile = new(RightCardLeft, 252, WideCardWidth, 58);
    /// <summary>Smallest text in the editor's cards in pixels; longer names are cut off with an ellipsis instead.</summary>
    private const float WristCardMinTextPixels = 9;
    private const int WristCardWidth = 128, WristCardHeight = 75, WristCardGap = 8;
    /// <summary>The two cards: the "Menu" card (the picture) on the left, the "Not on the menu" card (the scrolling list) on the right.</summary>
    private const int WristCardsTop = 320, WristCardsHeight = 384, WristCardAreaTop = 402, WristListHeight = 282;
    /// <summary>Top of the picture's full-width area, just under the Menu card's title and its icon.</summary>
    internal const int WristPictureTop = 380;
    /// <summary>Where the Menu card's title "Menu" ends (it starts 58 px into the card, see <see cref="GlassCard"/>); a taller picture stays 20 px right of it.</summary>
    internal const int WristMenuTitleRight = ContentLeft + 58 + 70;
    /// <summary>Left end of the picture's full-height area right of the title.</summary>
    internal const int WristPictureBesideLeft = WristMenuTitleRight + 20;
    /// <summary>The picture is never drawn bigger than this, so a few cells do not blow it up.</summary>
    private const float WristPictureMaxScale = .8f;
    /// <summary>Most list cards the editor can address (list index fits the action range).</summary>
    public const int WristMaxItems = 100;
    /// <summary>The list has two columns; its card is 14 px padding, the columns, 10 px, the 14 px scroll track and 14 px padding.</summary>
    private const int WristListColumns = 2, WristListCardWidth = WristListColumns * (WristCardWidth + WristCardGap) + 44;

    /// <summary>
    /// Where the editor's two cards and everything in them sit for one grid size (see <see cref="WristEditorGeometryFor(int, int)"/>).
    /// </summary>
    internal readonly record struct WristEditorGeometry(float Scale, int ListColumns, Rectangle MenuCard, Rectangle ListCard,
        Rectangle PictureArea, Rectangle Picture, Rectangle ListArea, Rectangle ScrollTrack)
    {
        /// <summary>Card of a list item (index counts across, then down) when the list is scrolled by <paramref name="scroll"/> pixels.</summary>
        public Rectangle Card(int index, int scroll) => new(ListArea.X + index % ListColumns * (WristCardWidth + WristCardGap),
            ListArea.Y + index / ListColumns * (WristCardHeight + WristCardGap) - scroll, WristCardWidth, WristCardHeight);
        public int ContentHeight(int items) => items == 0 ? 0 : (items + ListColumns - 1) / ListColumns * (WristCardHeight + WristCardGap) - WristCardGap;
        /// <summary>Largest scroll offset in pixels (0 when every row fits).</summary>
        public int ScrollMax(int items) => Math.Max(0, ContentHeight(items) - ListArea.Height);
        public int ScrollFor(PanelState state, int items) => Math.Clamp(state.WristScroll, 0, ScrollMax(items));
        /// <summary>Scroll thumb inside <see cref="ScrollTrack"/>: proportional to the visible share of the list.</summary>
        public Rectangle ScrollThumb(int scroll, int items)
        {
            var track = ScrollTrack;
            int max = ScrollMax(items);
            int height = Math.Clamp(track.Height * ListArea.Height / Math.Max(1, ContentHeight(items)), 30, track.Height);
            int offset = max == 0 ? 0 : (int)Math.Round(scroll * (track.Height - height) / (double)max);
            return new(track.X, track.Y + offset, track.Width, height);
        }
    }

    /// <summary>
    /// The picture keeps the cell shape and takes the bigger of two places in the Menu card: the whole width under the title, or the
    /// whole height right of the title. It sits on the card's middle line, pushed right only as far as the title needs.
    /// Only the grid size counts, so nothing moves while an item is dragged.
    /// </summary>
    internal static WristEditorGeometry WristEditorGeometryFor(int columns, int rows)
    {
        int textureWidth = WristLayout.TextureWidthFor(columns), textureHeight = WristLayout.TextureHeightFor(rows);
        var listCard = new Rectangle(ContentRight - WristListCardWidth, WristCardsTop, WristListCardWidth, WristCardsHeight);
        var menuCard = new Rectangle(ContentLeft, WristCardsTop, listCard.X - CardGap - ContentLeft, WristCardsHeight);
        var under = Rectangle.FromLTRB(menuCard.X + 14, WristPictureTop, menuCard.Right - 14, menuCard.Bottom - 14);
        var beside = Rectangle.FromLTRB(WristPictureBesideLeft, menuCard.Y + 14, under.Right, under.Bottom);
        float Fit(Rectangle r) => Math.Min(WristPictureMaxScale, Math.Min(r.Width / (float)textureWidth, r.Height / (float)textureHeight));
        var area = Fit(beside) > Fit(under) ? beside : under;
        float scale = Fit(area);
        int width = (int)(textureWidth * scale), height = (int)(textureHeight * scale);
        // Centred on the card, so a small grid does not sit lopsided in the corner; never left of its area.
        var picture = new Rectangle(Math.Max(area.X, menuCard.X + (menuCard.Width - width) / 2), area.Y + (area.Height - height) / 2, width, height);
        // Cards are clipped to the list area; the scrollbar is right of it, inside its card.
        var listArea = new Rectangle(listCard.X + 14, WristCardAreaTop, WristListColumns * (WristCardWidth + WristCardGap) - WristCardGap, WristListHeight);
        return new(scale, WristListColumns, menuCard, listCard, area, picture, listArea, new(listCard.Right - 28, WristCardAreaTop, 14, WristListHeight));
    }
    internal static WristEditorGeometry WristEditorGeometryFor(PanelState state) => WristEditorGeometryFor(WristColumnsOf(state), WristRowsOf(state));
    /// <summary>Number of rows in the editor's list for this state: every item that is not on the menu.</summary>
    internal static int WristItemCount(PanelState state) => WristPalette(state).Count;
    internal static int WristColumnsOf(PanelState state) => Math.Clamp(state.WristColumns, WristLayout.MinColumns, WristLayout.MaxColumns);
    internal static int WristRowsOf(PanelState state) => Math.Clamp(state.WristRows, WristLayout.MinRows, WristLayout.MaxRows);
    /// <summary>The grid cells of this state (columns x rows keys, null = empty); without saved slots, the default menu.</summary>
    internal static string?[] WristSlots(PanelState state)
    {
        int columns = WristColumnsOf(state), rows = WristRowsOf(state);
        return WristLayout.Normalize(state.WristSlots ?? WristLayout.Resize(WristLayout.DefaultSlots(), WristLayout.DefaultColumns, WristLayout.DefaultRows, columns, rows),
            columns, rows, state.WristPatterns);
    }
    internal static List<WristEntry> WristPalette(PanelState state) => WristLayout.Palette(WristSlots(state), state.WristPatterns);
    /// <summary>Picture pixels per texture pixel.</summary>
    internal static float WristPictureScale(int columns, int rows) => WristEditorGeometryFor(columns, rows).Scale;
    /// <summary>The picture of the whole menu grid, to scale (every button keeps its size, so it grows with the grid).</summary>
    internal static Rectangle WristPicture(int columns, int rows) => WristEditorGeometryFor(columns, rows).Picture;
    /// <summary>One grid cell in the picture (<paramref name="span"/> 2: that cell and the one to its right, as a wide button).</summary>
    internal static Rectangle WristPictureCell(int cell, int columns, int rows, int span = 1)
    {
        var places = WristEditorGeometryFor(columns, rows);
        float scale = places.Scale;
        var b = WristLayout.CellBounds(cell, columns, span);
        var origin = places.Picture.Location;
        return Rectangle.FromLTRB(origin.X + (int)MathF.Round(b.Left * scale), origin.Y + (int)MathF.Round(b.Top * scale),
            origin.X + (int)MathF.Round(b.Right * scale), origin.Y + (int)MathF.Round(b.Bottom * scale));
    }
    /// <summary>1, or 2 for the left cell of a wide button (the cell to its right holds the span marker).</summary>
    internal static int WristSpanAt(string?[] slots, int cell, int columns) =>
        slots[cell] is { } key && !WristLayout.IsSpanMarker(key) && cell + 1 < slots.Length && (cell + 1) % columns != 0 && WristLayout.IsSpanMarker(slots[cell + 1]) ? 2 : 1;
    /// <summary>
    /// Where a point of the panel lands on the grid: on the line between two cells of a row (within a fifth of a cell either side of it)
    /// it is the left one of the two with Wide set; otherwise the cell under it (a little forgiving across the gaps); -1 for anywhere
    /// else (the list, the rest of the page).
    /// </summary>
    internal static WristDropTarget WristDropAt(PointF point, PanelState state)
    {
        int columns = WristColumnsOf(state), rows = WristRowsOf(state);
        for (int cell = 0; cell < columns * rows; cell++)
        {
            if (cell % columns == columns - 1) continue;
            var left = WristPictureCell(cell, columns, rows);
            float edge = (left.Right + WristPictureCell(cell + 1, columns, rows).Left) / 2f;
            if (Math.Abs(point.X - edge) <= left.Width * .2f && point.Y >= left.Top - 2 && point.Y <= left.Bottom + 2) return new(cell, true);
        }
        var at = Point.Truncate(point);
        for (int cell = 0; cell < columns * rows; cell++)
            if (Rectangle.Inflate(WristPictureCell(cell, columns, rows), 2, 2).Contains(at)) return new(cell, false);
        return new(-1, false);
    }
    /// <summary>The grid cell under a point of the panel, or -1.</summary>
    internal static int WristDropCell(PointF point, PanelState state) => WristDropAt(point, state).Cell;

    /// <summary>The editor's controls: Cancel, Save, and the Columns and Rows steppers (a stepper at its limit has that button dimmed and silent).</summary>
    internal static List<PanelRow> WristEditorRows(PanelState state)
    {
        int columns = WristColumnsOf(state), rows = WristRowsOf(state);
        return
        [
            new(RowKind.Button, WristCancelTile, "Cancel", "", DashboardAction.WristLayoutCancel),
            new(RowKind.Button, WristSaveTile, "Save", "", DashboardAction.WristLayoutEdit),
            new(RowKind.Stepper, WristColumnsTile, "Columns", $"{columns}", DashboardAction.WristColumnsDown, DashboardAction.WristColumnsUp, AtMin: columns <= WristLayout.MinColumns, AtMax: columns >= WristLayout.MaxColumns),
            new(RowKind.Stepper, WristRowsTile, "Rows", $"{rows}", DashboardAction.WristRowsDown, DashboardAction.WristRowsUp, AtMin: rows <= WristLayout.MinRows, AtMax: rows >= WristLayout.MaxRows)
        ];
    }

    /// <summary>The "cells used" note in the page's top row.</summary>
    internal static string WristNoteText(int used, int total) => used == 0 ? "Empty menu stays hidden" : $"{used} of {total} cells used";
    /// <summary>The room for that note: on the line of Cancel and Save, from 16 px right of the page title's box to 16 px left of Cancel.</summary>
    internal static Rectangle WristNoteBounds => Rectangle.FromLTRB(TopTitleRect(ContentLeft, 424).Right + 16, WristCancelTile.Y, WristCancelTile.X - 16, WristCancelTile.Bottom);

    /// <summary>
    /// Wrist menu layout page: Columns and Rows steppers, a to-scale picture of the menu grid (empty cells dashed) and the items that
    /// are not on the menu as cards. Items are dragged between the two; the item being dragged follows the pointer. Dropping on the line
    /// between two cells makes a wide button.
    /// </summary>
    private static void DrawWristLayoutEditor(Graphics g, PanelState state)
    {
        DrawTopBlock(g, "Wrist menu layout", ContentLeft, 424, FullTopWidth, TopBlockKind.UnderButtons, SecondaryLines(WristEditorHelp.Split('\n')));
        foreach (var row in WristEditorRows(state)) DrawRow(g, row);
        int columns = WristColumnsOf(state), rows = WristRowsOf(state);
        var places = WristEditorGeometryFor(columns, rows);
        GlassCard(g, places.MenuCard, "Menu", GlassIcon.Grid);
        GlassCard(g, places.ListCard, "Not on the menu", GlassIcon.List);

        var slots = WristSlots(state);
        var palette = WristLayout.Palette(slots, state.WristPatterns);
        var catalog = WristLayout.Catalog(state.WristPatterns);
        var labels = catalog.ToDictionary(entry => entry.Key, entry => entry.Label, StringComparer.OrdinalIgnoreCase);
        WristDragState? drag = state.WristDrag is { Active: true } ? state.WristDrag : null;

        // The menu as it will look: every cell of the grid, empty ones dashed. The cell (or two cells) under a dragged item is outlined.
        float scale = places.Scale;
        // Same panel and button look as the wrist menu itself, scaled.
        // While the picture glides, all of it is drawn as at rest and mapped from the resting rectangle onto the shown one.
        var atRest = g.Save();
        if (state.WristPictureShown is { } shown)
        {
            g.TranslateTransform(shown.X, shown.Y);
            g.ScaleTransform(shown.Width / places.Picture.Width, shown.Height / places.Picture.Height);
            g.TranslateTransform(-places.Picture.X, -places.Picture.Y);
        }
        WristMenu.DrawMiniPanel(g, places.Picture, columns, rows);
        var target = drag is { } dragged ? WristDropAt(dragged.Pointer, state) : new WristDropTarget(-1, false);
        using var dashed = new Pen(InterfaceStyle.Muted, 1.5f) { DashStyle = DashStyle.Dash };
        for (int cell = 0; cell < slots.Length; cell++)
        {
            if (WristLayout.IsSpanMarker(slots[cell])) continue; // drawn with the wide button to its left
            int span = WristSpanAt(slots, cell, columns);
            var bounds = WristPictureCell(cell, columns, rows, span);
            bool lifted = drag is { } source && source.From == cell;
            if (slots[cell] is { } key && !lifted)
            {
                WristMenu.DrawMiniButton(g, bounds, span, labels.GetValueOrDefault(key, key), false, scale, WristCardMinTextPixels);
                continue;
            }
            for (int part = 0; part < span; part++)
            {
                using var slot = WristMenu.MiniFacePath(WristPictureCell(cell + part, columns, rows), scale);
                g.DrawPath(dashed, slot);
            }
        }
        if (target.Cell >= 0)
            WristMenu.DrawMiniFrame(g, WristPictureCell(target.Cell, columns, rows, target.Wide ? 2 : 1), target.Wide ? 2 : 1, fill: target.Wide);
        g.Restore(atRest);
        int used = slots.Count(key => key is not null && !WristLayout.IsSpanMarker(key));
        string note = WristNoteText(used, slots.Length);
        var noteBounds = WristNoteBounds;
        var noteColor = used == 0 ? InterfaceStyle.Warning : InterfaceStyle.Muted;
        // The size is found first, so a note that does not even fit at 14 px is recorded as an overflow.
        int noteSize = Text(g, note, noteBounds, 18, noteColor, minSize: 14, right: true, middle: true, measureOnly: true);
        Text(g, note, noteBounds, noteSize, noteColor, right: true, middle: true, minSize: noteSize);

        // Everything that is not on the menu yet, scrolling when it is long (many saved patterns).
        int count = Math.Min(palette.Count, WristMaxItems), scroll = places.ScrollFor(state, count);
        var list = places.ListArea;
        using var savedClip = g.Clip;
        g.SetClip(list);
        float cardScale = WristCardWidth / (float)WristLayout.CellWidth;
        for (int at = 0; at < count; at++)
        {
            var card = places.Card(at, scroll);
            if (card.Bottom < list.Top || card.Top > list.Bottom) continue;
            bool lifted = drag is { } source && source.From < 0 && string.Equals(source.Key, palette[at].Key, StringComparison.OrdinalIgnoreCase);
            // Like a button on the wrist menu; pattern names are user text, so they shrink to fit (down to a readable size, then are cut off).
            WristMenu.DrawMiniButton(g, card, 1, palette[at].Label, lifted, cardScale, WristCardMinTextPixels);
        }
        g.Clip = savedClip;
        if (count == 0)
            Text(g, "Every item is on the menu.", new(list.X + 4, list.Y + 4, list.Width - 8, 28), 18, InterfaceStyle.Muted, minSize: 18);
        if (places.ScrollMax(count) > 0)
        {
            InterfaceStyle.FillRounded(g, places.ScrollTrack, places.ScrollTrack.Width / 2f, InterfaceStyle.Background);
            var thumb = places.ScrollThumb(scroll, count);
            InterfaceStyle.FillRounded(g, thumb, thumb.Width / 2f, InterfaceStyle.Knob);
        }

        // The dragged item, following the pointer.
        if (drag is { } carried)
        {
            var ghost = new Rectangle(carried.Pointer.X - 48, carried.Pointer.Y - 28, 96, 56);
            WristMenu.DrawMiniButton(g, ghost, 1, labels.GetValueOrDefault(carried.Key, carried.Key), false, ghost.Width / (float)WristLayout.CellWidth, 8);
            WristMenu.DrawMiniFrame(g, ghost, 1, false);
        }
    }
}
