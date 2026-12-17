// Dashboard panel layout: page frame rectangles and the row model (one row list is both drawn and hit-tested; a Switch / Main row records its pattern key for UnlitSwitchKeys).
using System.Drawing.Drawing2D;

/// <summary>
/// What a row of a mode page is: a number stepper, an on/off switch tile, a tile that cycles its options (Choice), a tile that opens another page (Link: chip with the button text and a chevron), an action button tile, the page's main switch card,
/// a round icon button (the 3D page's lock; its Tile is the 50 x 50 hit area), a text field (label and an input chip; the whole tile is the target) or a badge (text only, never answers).
/// </summary>
internal enum RowKind { Stepper, Switch, Choice, Link, Button, Main, IconButton, Badge, Field, Segment }

/// <summary>
/// One control of a soft glass page. A stepper's <see cref="Action"/> is its "-" and <see cref="Up"/> its "+"; the other kinds use <see cref="Action"/> for the whole tile.
/// A disabled row is drawn dimmed and does not answer. A stepper <see cref="AtMin"/> / <see cref="AtMax"/> has only that one button dimmed and silent (the other still answers). A field shows its <see cref="Value"/> (or <see cref="Placeholder"/> when empty); <see cref="On"/> means it is being typed in. <see cref="LabelReserve"/> keeps that many px left of a stepper's pill free of its label (for an icon button). A Link may show a colour <see cref="Swatch"/> (RGB, -1 = none) left of its chip; an unavailable Switch shows its <see cref="Value"/> (e.g. "Offline") as the word. A <see cref="Pending"/> switch (wall placing) is drawn on with the knob in the middle of a plain orange track and its <see cref="PendingWord"/> ("Cancel"; "Editing" in Edit walls mode, where a press removes all walls). <see cref="PatternKey"/> is the stable key of a lit Switch / Main row's pattern (null = the label), so a row whose label changes with its state keeps one pattern. A Choice row's <see cref="FitWith"/> is the widest option it shares its chip text size with (see ControllerFit): the option is drawn on one line at the size where that one fits.
/// </summary>
internal readonly record struct PanelRow(RowKind Kind, Rectangle Tile, string Label, string Value, DashboardAction Action, DashboardAction Up = DashboardAction.None,
    bool On = false, bool Enabled = true, GlassIcon? Icon = null, int LabelReserve = 0, string Placeholder = "", int Swatch = -1, bool AtMin = false, bool AtMax = false, bool Pending = false, string PendingWord = "Cancel", string? PatternKey = null, string? FitWith = null, int Chips = 2, int Picked = -1)
{
    public const int PillHeight = 50, PillInset = 6, ButtonSize = 50;
    /// <summary>The stepper pill (and the choice / link chip): always <see cref="DashboardPanel.ControlWidth"/> wide.</summary>
    public Rectangle Pill => ChipOf(Tile);
    /// <summary>The pill / chip of a tile: right side, inset, vertically centred (drawn by steppers, choices and links alike).</summary>
    public static Rectangle ChipOf(Rectangle tile)
    {
        // A half tile is too narrow for the full chip and its label: the chip gives way, so the label keeps 110 px.
        int width = Math.Min(DashboardPanel.ControlWidth, tile.Width - PillInset - 110);
        return new(tile.Right - PillInset - width, tile.Y + (tile.Height - PillHeight) / 2, width, PillHeight);
    }
    public Rectangle Minus => new(Pill.X, Pill.Y, ButtonSize, PillHeight);
    public Rectangle Plus => new(Pill.Right - ButtonSize, Pill.Y, ButtonSize, PillHeight);
    /// <summary>One of the chips of a Segment row, side by side in the pill area, 4 px apart: with the usual two the left half (0) or the right half (1).</summary>
    public Rectangle Chip(int index)
    {
        int width = (Pill.Width - 4 * (Chips - 1)) / Chips;
        return new(Pill.X + index * (width + 4), Pill.Y, width, PillHeight);
    }
    /// <summary>The picked chip of a Segment row: <see cref="Picked"/>, or with the usual two chips the one <see cref="On"/> says.</summary>
    public int PickedChip => Picked >= 0 ? Picked : On ? 1 : 0;
    public Rectangle ValueBox => new(Pill.X + ButtonSize, Pill.Y, DashboardPanel.ControlWidth - 2 * ButtonSize, PillHeight);
}

internal sealed partial class DashboardPanel
{
    // One size standard (spec section 15): every page takes these, no page keeps its own numbers for them.
    /// <summary>A row label whose measured width plus this is wider than its box takes two lines (room for the padding GDI+ adds around drawn text).</summary>
    internal const int LabelWrapPad = 16;
    /// <summary>Height of every row tile.</summary>
    internal const int RowHeight = 58;
    /// <summary>Distance between the tops of consecutive rows in a card.</summary>
    internal const int RowStep = 66;
    /// <summary>Top of the cards on a page whose top block fits in y 126..226.</summary>
    internal const int CardTop = 236;
    /// <summary>First row top = card top + this (cards with a title).</summary>
    internal const int CardHeader = 64;
    /// <summary>Card bottom = last row (or the text under it) + this.</summary>
    internal const int CardBottomPad = 14;
    /// <summary>Width of the stepper pill and of the choice / link chip.</summary>
    internal const int ControlWidth = 184;
    /// <summary>Smallest chip text size the two controller options shrink to so "Right controller" fits on one line.</summary>
    internal const int ChipFitFloor = 15;
    /// <summary>A Choice row whose option is "Left controller" / "Right controller" sizes its chip text by ControllerFit; any other option keeps the normal rule.</summary>
    internal static PanelRow ControllerChoice(Rectangle tile, string label, string option, DashboardAction action) =>
        new(RowKind.Choice, tile, label, option, action, FitWith: ControllerFit(option));
    /// <summary>The option text the controller choosers size their chip text by: "Right controller" for "Left controller" and "Right controller", else null (the normal rule).</summary>
    internal static string? ControllerFit(string option) => option is "Left controller" or "Right controller" ? "Right controller" : null;
    /// <summary>Gap between the two half tiles of a row.</summary>
    internal const int HalfTileGap = 10;
    /// <summary>Text in a card that is not in a tile (hints, help) starts this far right of the row tiles' left edge, like the row labels.</summary>
    internal const int CardTextInset = 16;

    /// <summary>The box of one text line / block inside <paramref name="card"/> at <paramref name="top"/>: the left edge at the row labels' x, the same room on both sides.</summary>
    internal static Rectangle CardTextBox(Rectangle card, int top, int height) =>
        new(card.X + 14 + CardTextInset, top, card.Width - 2 * (14 + CardTextInset), height);

    /// <summary>Top of row <paramref name="row"/> (0 = first) in a card that starts at <paramref name="cardTop"/>.</summary>
    internal static int RowTop(int cardTop, int row) => cardTop + CardHeader + row * RowStep;

    /// <summary>A full-width row tile in a card.</summary>
    internal static Rectangle CardRow(Rectangle card, int row) => new(card.X + 14, RowTop(card.Y, row), card.Width - 28, RowHeight);

    /// <summary>The left or right half tile of a row in a card.</summary>
    internal static Rectangle CardHalf(Rectangle card, int row, bool right)
    {
        int half = (card.Width - 28 - HalfTileGap) / 2;
        return new(card.X + 14 + (right ? half + HalfTileGap : 0), RowTop(card.Y, row), half, RowHeight);
    }

    /// <summary>Height of a card with <paramref name="rows"/> rows.</summary>
    internal static int CardHeightFor(int rows) => CardHeader + (rows - 1) * RowStep + RowHeight + CardBottomPad;

    // Page frame (all pages): side padding 16; header y 4..64, tabs 68..116, content 126..704, footer 714..766.
    private static readonly Rectangle Logo = new(16, 10, 48, 48);
    /// <summary>Nominal place of the app version in the header (8 px right of the title); a version as long as "V10.10.10-dev V1000" fits.</summary>
    internal static readonly Rectangle HeaderVersion = new(316, 22, 190, 24);
    private static readonly Rectangle Bindings = new(16, 714, 232, 52);
    private static readonly Rectangle Preferences = new(ContentRight - 140, 714, 140, 52);
    private const int TabCount = 5, ContentLeft = 16, ContentRight = Width - 16, FooterTop = 714, FooterHeight = 52, CardRadius = 22;
    /// <summary>The two cards of a page without a sidebar share ContentLeft..ContentRight with a 12 px gap.</summary>
    internal const int CardGap = 12, WideCardWidth = (ContentRight - ContentLeft - CardGap) / 2, RightCardLeft = ContentLeft + WideCardWidth + CardGap;
    /// <summary>Width of the top block of a page without a sidebar (ContentLeft..ContentRight).</summary>
    internal const int FullTopWidth = ContentRight - ContentLeft;
    /// <summary>Gap between top-right page buttons.</summary>
    private const int ButtonGap = 8;
    /// <summary>The five top tabs fill ContentLeft..ContentRight: 212 wide, 10 apart (step 222).</summary>
    private const int TabGap = 10, TabWidth = (ContentRight - ContentLeft - (TabCount - 1) * TabGap) / TabCount;
    private static Rectangle Mode(int index) => new(ContentLeft + index * (TabWidth + TabGap), 68, TabWidth, 48);

    /// <summary>Draws one row and registers its hover shapes.</summary>
    private static void DrawRow(Graphics g, PanelRow row, int labelSize = ControlTextSize)
    {
        switch (row.Kind)
        {
            case RowKind.Stepper:
                RowTile(g, row.Tile);
                // A label too long for one line beside the pill takes two.
                var labelBox = new Rectangle(row.Tile.X + 16, row.Tile.Y, row.Pill.X - row.Tile.X - 16 - row.LabelReserve, row.Tile.Height);
                Text(g, row.Label, labelBox, labelSize, row.Enabled ? InterfaceStyle.Text : InterfaceStyle.Faint, bold: true, middle: true, wrap: TextWidth(g, row.Label, labelSize, true) + LabelWrapPad > labelBox.Width, minSize: labelSize);
                StepperPill(g, row.Pill, row.Value, row.Enabled, !row.AtMin, !row.AtMax);
                break;
            case RowKind.Switch:
                SwitchTile(g, row.Tile, row.Label, row.On, row.Enabled, labelSize, row.Value, row.Pending, row.PendingWord, row.PatternKey);
                litSwitches.Add((LitRowAction(row.Action), row.PatternKey ?? row.Label, row.On && row.Enabled));
                break;
            case RowKind.Choice:
                ChoiceTile(g, row.Tile, row.Label, row.Value, row.Enabled, labelSize, fitWith: row.FitWith);
                break;
            case RowKind.Link:
                ChoiceTile(g, row.Tile, row.Label, row.Value, row.Enabled, labelSize, link: true, swatch: row.Swatch);
                break;
            case RowKind.Button:
                if (IsDestructive(row.Action)) destructiveTargets.Add(row.Tile);
                ButtonTile(g, row.Tile, row.Label, row.Icon, row.On, row.Enabled, 14, labelSize);
                break;
            case RowKind.Main:
                MainSwitchCard(g, row.Tile, row.Label, row.On, row.PatternKey);
                litSwitches.Add((LitRowAction(row.Action), row.PatternKey ?? row.Label, row.On));
                break;
            case RowKind.IconButton:
                IconRoundButton(g, row.Tile, row.Icon ?? GlassIcon.Check, row.On, row.Enabled);
                break;
            case RowKind.Badge:
                WarningBadge(g, row.Tile, row.Label);
                break;
            case RowKind.Segment:
                SegmentTile(g, row.Tile, row.Label, row.Value, row.On, labelSize, row.Chips, row.Picked);
                break;
            case RowKind.Field:
                FieldTile(g, row.Tile, row.Label, row.Value, row.Placeholder, row.On, labelSize);
                break;
        }
    }

    /// <summary>What a point hits in a row list: a stepper's "-" or "+" button (the value between them hits nothing), or a whole tile. Disabled rows do not answer.</summary>
    private static (DashboardAction Action, Rectangle Bounds) HitRows(IEnumerable<PanelRow> rows, Point p)
    {
        foreach (var row in rows)
        {
            if (!row.Enabled && !hitDrawn || row.Kind == RowKind.Badge) continue;
            if (row.Kind == RowKind.Stepper)
            {
                if ((!row.AtMin || hitDrawn) && row.Minus.Contains(p)) return (row.Action, row.Minus);
                if ((!row.AtMax || hitDrawn) && row.Plus.Contains(p)) return (row.Up, row.Plus);
            }
            else if (row.Kind == RowKind.Segment)
            {
                for (int i = 0; i < row.Chips; i++)
                {
                    if (!hitDrawn && i == row.PickedChip) continue; // only a chip that is not picked answers (DrawnTargetAt: all); its target is as high as the tile
                    var chip = row.Chip(i);
                    var other = new Rectangle(chip.X, row.Tile.Y, chip.Width, row.Tile.Height);
                    if (other.Contains(p)) return (row.Chips > 2 ? row.Action + i : row.Action, other); // more than two chips: the action is the first one's plus the index
                }
            }
            else if (row.Tile.Contains(p)) return (row.Action, row.Tile);
        }
        return default;
    }

    /// <summary>True while a soft glass mode page (Space Drag, 3D Space Drag or Flight Mode) is shown: no Settings, Gimmicks or Info view covers it.</summary>
    private static bool ModePageShown(PanelState state) =>
        state.Mode is TeleportMode.SpaceDrag or TeleportMode.SpaceDrag3D or TeleportMode.Flight && !state.SettingsOpen && !GimmicksShown(state) && !state.InfoOpen;
}
