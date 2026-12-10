// Dashboard panel Wrist menu layout editor (soft glass page around the wrist menu's own look): geometry (picture scale, cells, list, scroll), row list and drawing.
using System.Drawing.Drawing2D;

internal sealed partial class DashboardPanel
{
    // Page: Cancel and Save top right, the three help lines, Columns and Rows in one slim line, then the "Menu" card (the picture) and the "Not on the menu" card (the list).
    private static readonly Rectangle WristSaveTile = new(ContentRight - 140, 126, 140, 46), WristCancelTile = new(WristSaveTile.X - ButtonGap - 140, 126, 140, 46);
    private const string WristEditorHelp = "Drag items from the list onto the grid. Drag a button to move it (or swap it with another one),\nor drag it back to the list to take it off the menu. Tap a listed item to put it in the first free cell.\nDrop on the line between two cells to make a wide button.";
    private static readonly Rectangle WristColumnsTile = new(ContentLeft, 252, WideCardWidth, 58), WristRowsTile = new(RightCardLeft, 252, WideCardWidth, 58);
    private static readonly Rectangle WristListCard = new(ContentRight - 316, 320, 316, 384), WristPictureCard = new(ContentLeft, 320, WristListCard.X - CardGap - ContentLeft, 384);
    /// <summary>The picture of the grid is drawn at the biggest scale that fits this area (never bigger than the real texture); the note under it takes the rest of the card.</summary>
    internal static readonly Rectangle WristPictureArea = new(WristPictureCard.X + 14, 402, WristPictureCard.Width - 28, 230);
    /// <summary>Where the "cells used" note sits at the latest (it follows the picture when that is shorter).</summary>
    private const int WristNoteTop = 646;
    /// <summary>Smallest text in the editor's cards in pixels; longer names are cut off with an ellipsis instead.</summary>
    private const float WristCardMinTextPixels = 9;
    private const int WristCardWidth = 128, WristCardHeight = 75, WristCardGap = 8;
    /// <summary>The scrolling list of items that are not on the menu (two columns of cards); cards are clipped to it.</summary>
    private static readonly Rectangle WristListArea = new(WristListCard.X + 14, 402, 2 * WristCardWidth + WristCardGap, 282);
    /// <summary>Vertical scrollbar right of the list, inside its card.</summary>
    public static readonly Rectangle WristScrollTrack = new(WristListCard.Right - 28, 402, 14, 282);
    /// <summary>Most list cards the editor can address (list index fits the action range).</summary>
    public const int WristMaxItems = 100;
    /// <summary>Card of a list item (index counts across, then down) when the list is scrolled by <paramref name="scroll"/> pixels.</summary>
    internal static Rectangle WristCard(int index, int scroll) => new(WristListArea.X + index % 2 * (WristCardWidth + WristCardGap),
        WristListArea.Y + index / 2 * (WristCardHeight + WristCardGap) - scroll, WristCardWidth, WristCardHeight);
    internal static int WristContentHeight(int items) => items == 0 ? 0 : (items + 1) / 2 * (WristCardHeight + WristCardGap) - WristCardGap;
    /// <summary>Largest scroll offset in pixels (0 when every row fits).</summary>
    internal static int WristScrollMax(int items) => Math.Max(0, WristContentHeight(items) - WristListArea.Height);
    internal static int WristScrollFor(PanelState state, int items) => Math.Clamp(state.WristScroll, 0, WristScrollMax(items));
    /// <summary>Number of rows in the editor's list for this state: every item that is not on the menu.</summary>
    internal static int WristItemCount(PanelState state) => WristPalette(state).Count;
    /// <summary>Scroll thumb inside <see cref="WristScrollTrack"/>: proportional to the visible share of the list.</summary>
    public static Rectangle WristScrollThumb(int scroll, int items)
    {
        var track = WristScrollTrack;
        int max = WristScrollMax(items);
        int height = Math.Clamp(track.Height * WristListArea.Height / Math.Max(1, WristContentHeight(items)), 30, track.Height);
        int offset = max == 0 ? 0 : (int)Math.Round(scroll * (track.Height - height) / (double)max);
        return new(track.X, track.Y + offset, track.Width, height);
    }
    public static Rectangle WristListBounds => WristListArea;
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
    /// <summary>The picture is never drawn bigger than this (the default 4 x 2 grid just fills its area), so a few columns do not blow it up.</summary>
    private const float WristPictureMaxScale = .65f;
    /// <summary>
    /// Picture pixels per texture pixel: as big as fits the area in both directions, keeping the cell shape. So the picture gets wider
    /// with every column until it fills the area, and narrower again when columns go.
    /// </summary>
    internal static float WristPictureScale(int columns, int rows) => Math.Min(WristPictureMaxScale, Math.Min(
        WristPictureArea.Width / (float)WristLayout.TextureWidthFor(columns), WristPictureArea.Height / (float)WristLayout.TextureHeightFor(rows)));
    /// <summary>The picture of the whole menu grid, to scale (every button keeps its size, so it grows with the grid).</summary>
    internal static Rectangle WristPicture(int columns, int rows)
    {
        float scale = WristPictureScale(columns, rows);
        int width = (int)(WristLayout.TextureWidthFor(columns) * scale), height = (int)(WristLayout.TextureHeightFor(rows) * scale);
        // Centred in its area, so a small grid does not sit lopsided in the corner.
        return new(WristPictureArea.X + (WristPictureArea.Width - width) / 2, WristPictureArea.Y + (WristPictureArea.Height - height) / 2, width, height);
    }
    /// <summary>One grid cell in the picture (<paramref name="span"/> 2: that cell and the one to its right, as a wide button).</summary>
    internal static Rectangle WristPictureCell(int cell, int columns, int rows, int span = 1)
    {
        float scale = WristPictureScale(columns, rows);
        var b = WristLayout.CellBounds(cell, columns, span);
        var origin = WristPicture(columns, rows).Location;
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

    /// <summary>
    /// Wrist menu layout page: Columns and Rows steppers, a to-scale picture of the menu grid (empty cells dashed) and the items that
    /// are not on the menu as cards. Items are dragged between the two; the item being dragged follows the pointer. Dropping on the line
    /// between two cells makes a wide button.
    /// </summary>
    private static void DrawWristLayoutEditor(Graphics g, PanelState state)
    {
        DrawTopBlock(g, "Wrist menu layout", ContentLeft, 424, FullTopWidth, TopBlockKind.UnderButtons, SecondaryLines(WristEditorHelp.Split('\n')));
        foreach (var row in WristEditorRows(state)) DrawRow(g, row);
        GlassCard(g, WristPictureCard, "Menu", GlassIcon.Grid);
        GlassCard(g, WristListCard, "Not on the menu", GlassIcon.List);

        int columns = WristColumnsOf(state), rows = WristRowsOf(state);
        var slots = WristSlots(state);
        var palette = WristLayout.Palette(slots, state.WristPatterns);
        var catalog = WristLayout.Catalog(state.WristPatterns);
        var labels = catalog.ToDictionary(entry => entry.Key, entry => entry.Label, StringComparer.OrdinalIgnoreCase);
        WristDragState? drag = state.WristDrag is { Active: true } ? state.WristDrag : null;

        // The menu as it will look: every cell of the grid, empty ones dashed. The cell (or two cells) under a dragged item is outlined.
        float scale = WristPictureScale(columns, rows);
        var picture = WristPicture(columns, rows);
        // Same panel and button look as the wrist menu itself, scaled.
        WristMenu.DrawMiniPanel(g, picture, columns, rows);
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
        int used = slots.Count(key => key is not null && !WristLayout.IsSpanMarker(key));
        Text(g, used == 0 ? "The menu is empty, so the wrist menu stays hidden."
                : $"{used} of {slots.Length} cells used. Buttons keep their size: more columns or rows make the menu bigger.",
            new(WristPictureArea.X, Math.Min(picture.Bottom + 14, WristNoteTop), WristPictureArea.Width, 52), 18, used == 0 ? InterfaceStyle.Warning : InterfaceStyle.Muted, minSize: 18, wrap: true, centered: true);

        // Everything that is not on the menu yet, scrolling when it is long (many saved patterns).
        int count = Math.Min(palette.Count, WristMaxItems), scroll = WristScrollFor(state, count);
        using var savedClip = g.Clip;
        g.SetClip(WristListArea);
        float cardScale = WristCardWidth / (float)WristLayout.CellWidth;
        for (int at = 0; at < count; at++)
        {
            var card = WristCard(at, scroll);
            if (card.Bottom < WristListArea.Top || card.Top > WristListArea.Bottom) continue;
            bool lifted = drag is { } source && source.From < 0 && string.Equals(source.Key, palette[at].Key, StringComparison.OrdinalIgnoreCase);
            // Like a button on the wrist menu; pattern names are user text, so they shrink to fit (down to a readable size, then are cut off).
            WristMenu.DrawMiniButton(g, card, 1, palette[at].Label, lifted, cardScale, WristCardMinTextPixels);
        }
        g.Clip = savedClip;
        if (count == 0)
            Text(g, "Every item is on the menu.", new(WristListArea.X + 4, WristListArea.Y + 4, WristListArea.Width - 8, 28), 18, InterfaceStyle.Muted, minSize: 18);
        if (WristScrollMax(count) > 0)
        {
            InterfaceStyle.FillRounded(g, WristScrollTrack, WristScrollTrack.Width / 2f, InterfaceStyle.Background);
            var thumb = WristScrollThumb(scroll, count);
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
