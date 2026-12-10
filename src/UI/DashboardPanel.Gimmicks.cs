// Dashboard panel Gimmicks tab (soft glass): the sidebar of gimmick pages and each page as one layout (top block, "Settings" card, grid of row tiles with hints) that is both drawn and hit-tested.
using System.Globalization;

internal sealed partial class DashboardPanel
{
    // The gimmick pages are settings only: no control turns a gimmick on or off (only the wrist menu does), except Idle Bobbing's main switch.
    // Add a gimmick: an entry in Gimmicks.All (name, hint, hit test, drawing) and a cell list below; the sidebar and the top block read the registry.
    public const int MaxGimmicks = 8;
    private static Rectangle GimmickTab(int index) => new(SidebarItemX, 138 + index * 54, SidebarItemWidth, 48);

    // Hint and description lines step 21; two columns of 422 with a 10 px gap; the smaller card bottom pad is the first fallback of a full page.
    private const int GimmickLine = 21, GimmickColumnWidth = (ContentCardWidth - 28 - GimmickColumnGap) / 2, GimmickColumnGap = 10, GimmickBottom = 704, GimmickTightPad = 8, GimmickNoteGap = 10;
    /// <summary>The top block's text box beside Idle Bobbing's main switch card: it ends where the card starts (x 784); the text itself ends at least 10 px earlier. Wide enough for the description to take three lines, so the card starts at 236 like on the other gimmick pages.</summary>
    private const int GimmickNarrowWidth = ContentRight - MainTileWidth - ContentCardLeft;

    /// <summary>One cell of a page's grid: a row tile (or none for a text-only cell) with its hint under it and an optional note line under the hint.</summary>
    private readonly record struct GimmickCell(RowKind Kind, string Label, string Value, DashboardAction Action, DashboardAction Up = DashboardAction.None,
        bool On = false, bool Enabled = true, string Hint = "", string Note = "", bool TextOnly = false, bool Pending = false, string PendingWord = "Cancel", string? PatternKey = null);

    /// <summary>Where everything of one gimmick page lies: the title, the top block's lines, the card, the row tiles and the hint lines under them.</summary>
    private sealed class GimmickLayout
    {
        public Rectangle Title;
        /// <summary>The width the top block gives its lines: narrow when the lines all stand beside the main switch card.</summary>
        public int LineWidth = ContentCardWidth;
        public readonly List<TopLine> Lines = [];
        public Rectangle Card;
        /// <summary>The sidebar's "Wrist menu" heading and hint lines (empty when the hint stays in the top block).</summary>
        public Rectangle WristHeading;
        public readonly List<(string Text, Rectangle Bounds)> WristLines = [];
        public bool Header;
        public readonly List<PanelRow> Rows = [];
        public readonly List<(string Text, Rectangle Bounds, bool Plain)> Hints = [];
    }

    private static readonly object gimmickLock = new();
    private static Bitmap? gimmickMeasureBitmap;
    private static Graphics? gimmickMeasureGraphics;
    private static readonly Dictionary<(string Text, int Narrow, int NarrowLines, int Full), string[]> gimmickLines = [];

    /// <summary>The text broken into lines: the first <paramref name="narrowLines"/> lines at most <paramref name="narrow"/> px wide, the rest at most <paramref name="full"/> px (cached; hit testing asks every frame).</summary>
    private static string[] GimmickWrap(string text, int narrow, int narrowLines, int full)
    {
        if (text.Length == 0) return [];
        lock (gimmickLock)
        {
            var key = (text, narrow, narrowLines, full);
            if (gimmickLines.TryGetValue(key, out var cached)) return cached;
            gimmickMeasureBitmap ??= new Bitmap(1, 1);
            gimmickMeasureGraphics ??= Graphics.FromImage(gimmickMeasureBitmap);
            var lines = new List<string>();
            string line = "";
            foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string next = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && TextWidth(gimmickMeasureGraphics, next, 18) > (lines.Count < narrowLines ? narrow : full) - 24) { lines.Add(line); line = word; }
                else line = next;
            }
            if (line.Length > 0) lines.Add(line);
            return gimmickLines[key] = [.. lines];
        }
    }

    private static string StepperMs(int ms) => ms == 0 ? "Instant" : $"{ms}";

    /// <summary>The cells of the page of the gimmick at <paramref name="page"/> in Gimmicks.Pages (two per grid row, left then right).</summary>
    private static List<GimmickCell> GimmickCells(int page, PanelState state)
    {
        if (page == Gimmicks.AustralianPage)
            return
            [
                new(RowKind.Stepper, "Ceiling height (cm)", state.AustralianCeilingCm < 100_000_000 ? $"{state.AustralianCeilingCm}" : $"{state.AustralianCeilingCm / 100000}km",
                    DashboardAction.AustralianCeilingDown, DashboardAction.AustralianCeilingUp, Hint: "The surface you stand on (shared). A grid shows it briefly."),
                new(RowKind.Stepper, "Gravity", state.AustralianGravity == 0 ? "Off" : $"{state.AustralianGravity}%", DashboardAction.AustralianGravityDown, DashboardAction.AustralianGravityUp,
                    Hint: "How hard it pulls you to the ceiling. Replaces Space Drag's gravity."),
                new(RowKind.Stepper, "Flip time (ms)", StepperMs(state.AustralianFlipMs), DashboardAction.AustralianFlipDown, DashboardAction.AustralianFlipUp,
                    Hint: "How long the roll takes, on and off. Your head stays in place."),
                new(RowKind.Stepper, "Gravity delay (ms)", $"{state.AustralianGravityDelayMs}", DashboardAction.AustralianDelayDown, DashboardAction.AustralianDelayUp,
                    Hint: "Wait after the press before gravity acts. Not before the flip ends."),
                // The hint, then the driver's stick-axes status under it: shown whenever the switch is on, with or without Australian mode.
                new(RowKind.Switch, "Invert left/right", "", DashboardAction.AustralianInvertLeftRight, On: state.AustralianInvertLeftRight,
                    Hint: "Swaps left and right on the thumbsticks (moving and turning) in Australian mode.",
                    Note: !state.AustralianInvertLeftRight ? "" : state.StickAxes > 0 ? $"Stick axes found by the driver: {state.StickAxes}" : "No thumbsticks found by the driver yet.")
            ];
        if (page == Gimmicks.SpidermanPage)
            return
            [
                new(RowKind.Switch, WallRowText(state), "", DashboardAction.SpidermanWalls,
                    On: WallButtonActive(WallsPlacingShared(state), WallsCountShared(state)), Pending: WallsPlacingShared(state), PendingWord: WallRowPendingWord(state), PatternKey: WallsPatternKey,
                    Hint: "Aim at the floor, press Action. Up to 4 walls. " + (state.SpidermanWallCount == 0 ? "None placed yet." : $"{state.SpidermanWallCount} of 4 placed.")),
                new(RowKind.Stepper, "Ceiling height (cm)", state.SpidermanCeilingCm <= 0 ? "Off" : $"{state.SpidermanCeilingCm}", DashboardAction.SpidermanCeilingDown, DashboardAction.SpidermanCeilingUp,
                    Hint: "Shared. Below 100 = off."),
                new(RowKind.Stepper, "Flip time (ms)", StepperMs(state.SpidermanFlipMs), DashboardAction.SpidermanFlipDown, DashboardAction.SpidermanFlipUp, Hint: "How long each turn takes."),
                new(RowKind.Stepper, "Gravity delay (ms)", $"{state.SpidermanGravityDelayMs}", DashboardAction.SpidermanDelayDown, DashboardAction.SpidermanDelayUp,
                    Hint: "Wait after the press before gravity acts."),
                new(RowKind.Switch, "Wall walk", "", DashboardAction.SpidermanWallWalk, On: state.SpidermanWallWalk, Hint: "Left stick walks you, right stick turns you."),
                new(RowKind.Switch, "Lock sticks", "", DashboardAction.SpidermanLockSticks, On: state.SpidermanLockSticks, Hint: "The game doesn't get the sticks while the mode is on."),
                new(RowKind.Stepper, "Walk speed (m/s)", state.SpidermanWalkSpeed.ToString("0.0", CultureInfo.InvariantCulture), DashboardAction.SpidermanWalkSpeedDown, DashboardAction.SpidermanWalkSpeedUp,
                    Hint: "How fast the left stick walks you."),
                new(RowKind.Badge, "", "", DashboardAction.None, TextOnly: true,
                    Hint: "Switch walls with the wrist Next wall button, or by touching a wall. Touch the floor or ceiling to stand on it.")
            ];
        if (page == Gimmicks.DirectWalkPage)
            return
            [
                new(RowKind.Stepper, "Walk speed (m/s)", state.DirectWalkSpeed.ToString("0.0", CultureInfo.InvariantCulture), DashboardAction.DirectWalkSpeedDown, DashboardAction.DirectWalkSpeedUp,
                    Hint: "How fast the left stick walks you."),
                new(RowKind.Stepper, "Turn speed", $"{state.DirectWalkTurnMultiplier:0.##}x", DashboardAction.DirectWalkTurnDown, DashboardAction.DirectWalkTurnUp, Hint: "How fast the right stick turns you."),
                new(RowKind.Switch, "Lock sticks", "", DashboardAction.DirectWalkLockSticks, On: state.DirectWalkLockSticks, Hint: "The game doesn't get the sticks while Direct Walk is on.")
            ];
        // Idle Bobbing (not a gimmick: see Gimmicks.Pages): both steppers are unavailable while it is off.
        return
        [
            new(RowKind.Stepper, "Bobbing intensity", $"{state.HoverBobbingIntensity} cm", DashboardAction.HoverIntensityDown, DashboardAction.HoverIntensityUp, Enabled: state.IdleHoverBobbing,
                Hint: "How far you rise and fall, in cm."),
            new(RowKind.Stepper, "Bobbing time", $"{state.BobbingTimeTenths / 10}.{state.BobbingTimeTenths % 10} s", DashboardAction.BobbingTimeDown, DashboardAction.BobbingTimeUp, Enabled: state.IdleHoverBobbing,
                Hint: "Seconds for one up and down.")
        ];
    }

    /// <summary>Lays one gimmick page out: title and top block text, then the card with its grid (two cells per row, 10 apart) and a hint under each tile.</summary>
    private static GimmickLayout GimmickLayoutFor(int page, PanelState state)
    {
        // The card has its "Settings" header line; a page too tall for it first gets the smaller bottom pad, and only then loses the header. Tiles, controls and text never shrink.
        var full = GimmickLayoutFor(page, state, true, CardBottomPad);
        if (full.Card.Bottom <= GimmickBottom) return full;
        var tight = GimmickLayoutFor(page, state, true, GimmickTightPad);
        return tight.Card.Bottom <= GimmickBottom ? tight : GimmickLayoutFor(page, state, false, CardBottomPad);
    }

    private static GimmickLayout GimmickLayoutFor(int page, PanelState state, bool header, int bottomPad)
    {
        var layout = new GimmickLayout { Header = header };
        var gimmick = Gimmicks.Pages[page];
        bool main = page == Gimmicks.BobbingPage;
        int x = ContentCardLeft, narrowEnd = main ? MainTile.Bottom + 1 : 0; // only the lines beside the main switch are narrow
        layout.Title = TopTitleRect(x, main ? GimmickNarrowWidth : ContentCardWidth);

        // The wrist hint lives in the sidebar card under the items; it stays in the top block only when it would not fit there.
        int sideY = GimmickTab(Gimmicks.Pages.Length - 1).Bottom + 14;
        layout.WristHeading = new(SidebarItemX, sideY, SidebarItemWidth, 30);
        int hintY = sideY + 34;
        foreach (var line in GimmickWrap(gimmick.WristHint, SidebarItemWidth + 16, 0, SidebarItemWidth + 16))
        {
            layout.WristLines.Add((line, new(SidebarItemX, hintY, SidebarItemWidth, 28)));
            hintY += GimmickLine;
        }
        bool inTop = hintY > SidebarCard.Bottom - 12;
        if (inTop) { layout.WristLines.Clear(); layout.WristHeading = Rectangle.Empty; }

        // The lines start where the shared top block puts them (first centre y 176, step 21); beside Idle Bobbing's main switch they are narrow.
        foreach (var (text, muted) in inTop ? new[] { (gimmick.Description, false), (gimmick.WristHint, true) } : new[] { (gimmick.Description, false) })
        {
            int firstTop = TopLineRect(TopBlockKind.Beside, x, ContentCardWidth, layout.Lines.Count).Y;
            // GimmickWrap keeps a 24 px margin; + 4 keeps a narrow line 20 px short of the box end (GDI+ measures wider than the typographic width).
            foreach (var line in GimmickWrap(text, GimmickNarrowWidth + 4, Math.Max(0, (narrowEnd - firstTop + GimmickLine - 1) / GimmickLine), ContentCardWidth))
                layout.Lines.Add(new(line, muted ? InterfaceStyle.Muted : InterfaceStyle.Secondary));
        }
        if (main && TopLineRect(TopBlockKind.Beside, x, 0, layout.Lines.Count - 1).Y < narrowEnd) layout.LineWidth = GimmickNarrowWidth;
        int cardTop = CardTopAfterBlock(TopBlockKind.Beside, layout.Lines.Count);
        if (main) layout.Rows.Add(new(RowKind.Main, MainTile, gimmick.Name, "", DashboardAction.IdleHoverBobbing, On: state.IdleHoverBobbing));
        int rowTop = cardTop + (header ? CardHeader : 14);
        int tileHeight = RowHeight, hintGap = 3, rowGap = 6;
        var cells = GimmickCells(page, state);
        int top = rowTop;
        for (int i = 0; i < cells.Count; i += 2)
        {
            int height = 0;
            for (int j = i; j < Math.Min(i + 2, cells.Count); j++)
            {
                var cell = cells[j];
                // A text-only note starts 10 px lower, so it does not read as part of the hint above it (a gap of a line step + 10 px).
                int columnWidth = GimmickColumnWidth, left = x + 14 + (j - i) * (GimmickColumnWidth + GimmickColumnGap), at = cell.TextOnly ? top + GimmickNoteGap : top;
                if (!cell.TextOnly)
                {
                    var tile = new Rectangle(left, top, columnWidth, tileHeight);
                    layout.Rows.Add(new(cell.Kind, tile, cell.Label, cell.Value, cell.Action, cell.Up, cell.On, cell.Enabled, Pending: cell.Pending, PendingWord: cell.PendingWord, PatternKey: cell.PatternKey));
                    at = tile.Bottom + hintGap;
                }
                // A cell alone in its row has the whole card width for its texts.
                int hintWidth = i + 1 >= cells.Count && !cell.TextOnly ? ContentCardWidth - 28 - 16 : columnWidth - 16;
                foreach (var text in new[] { cell.Hint, cell.Note })
                    foreach (var line in GimmickWrap(text, hintWidth, 0, hintWidth))
                    {
                        layout.Hints.Add((line, new(left + CardTextInset, at, hintWidth, 28), cell.TextOnly));
                        at += GimmickLine;
                    }
                height = Math.Max(height, at - top);
            }
            top += height + rowGap;
        }
        layout.Card = new(x, cardTop, ContentCardWidth, top - rowGap + bottomPad - cardTop);
        return layout;
    }

    /// <summary>The page's controls (drawn and hit-tested alike): disabled rows do not answer.</summary>
    private static (DashboardAction Action, Rectangle Bounds) HitGimmickRows(int page, Point p, PanelState state) => HitRows(GimmickLayoutFor(page, state).Rows, p);

    /// <summary>The row list of the picked gimmick page (self-tests look controls up in it).</summary>
    /// <summary>All hint lines of the current Gimmicks page joined with spaces (for self-tests).</summary>
    internal static List<(string Text, Rectangle Bounds)> GimmickHintLines(PanelState state) => [.. GimmickLayoutFor(state.Gimmick, state).Hints.Select(h => (h.Text, h.Bounds))];
    internal static string GimmickHintText(PanelState state) => string.Join(" ", GimmickLayoutFor(state.Gimmick, state).Hints.Select(h => h.Text));
    internal static List<PanelRow> GimmickRows(PanelState state) => GimmickLayoutFor(state.Gimmick, state).Rows;

    internal static (DashboardAction Action, Rectangle Bounds) HitAustralianPage(Point p, PanelState state) => HitGimmickRows(Gimmicks.AustralianPage, p, state);
    internal static (DashboardAction Action, Rectangle Bounds) HitSpidermanPage(Point p, PanelState state) => HitGimmickRows(Gimmicks.SpidermanPage, p, state);
    internal static (DashboardAction Action, Rectangle Bounds) HitDirectWalkPage(Point p, PanelState state) => HitGimmickRows(Gimmicks.DirectWalkPage, p, state);
    internal static (DashboardAction Action, Rectangle Bounds) HitBobbingPage(Point p, PanelState state) => HitGimmickRows(Gimmicks.BobbingPage, p, state);

    /// <summary>The card of the page with its rows and hints (the main switch card of Idle Bobbing is drawn by <see cref="DrawGimmickPage"/>, under the text).</summary>
    private static void DrawGimmickBody(Graphics g, int page, PanelState state)
    {
        var layout = GimmickLayoutFor(page, state);
        if (layout.Card.Bottom > GimmickBottom) RecordOverflow($"Gimmick page {page} ends at y {layout.Card.Bottom}");
        if (layout.Header) GlassCard(g, layout.Card, "Settings", GlassIcon.Gear);
        else FillSurface(g, layout.Card, CardRadius, InterfaceStyle.Card, .08f);
        foreach (var row in layout.Rows)
            if (row.Kind != RowKind.Main) DrawRow(g, row);
        foreach (var (text, bounds, plain) in layout.Hints)
            Text(g, text, bounds, 18, plain ? InterfaceStyle.Secondary : InterfaceStyle.Muted, minSize: 18);
    }

    internal static void DrawAustralianPage(Graphics g, PanelState state) => DrawGimmickBody(g, Gimmicks.AustralianPage, state);
    internal static void DrawSpidermanPage(Graphics g, PanelState state) => DrawGimmickBody(g, Gimmicks.SpidermanPage, state);
    internal static void DrawDirectWalkPage(Graphics g, PanelState state) => DrawGimmickBody(g, Gimmicks.DirectWalkPage, state);
    internal static void DrawBobbingPage(Graphics g, PanelState state) => DrawGimmickBody(g, Gimmicks.BobbingPage, state);

    /// <summary>The Gimmicks page: the sidebar, then the picked gimmick's title, what it does, where to turn it on (the wrist menu) and its settings card.</summary>
    private static void DrawGimmickPage(Graphics g, PanelState state)
    {
        DrawSidebar(g, Gimmicks.Pages.Length, GimmickTab, i => Gimmicks.Pages[i].Name, state.Gimmick);
        if ((uint)state.Gimmick >= (uint)Gimmicks.Pages.Length) return;
        var layout = GimmickLayoutFor(state.Gimmick, state);
        if (layout.WristLines.Count > 0)
        {
            Text(g, "Wrist menu", layout.WristHeading, 20, InterfaceStyle.Heading, bold: true, minSize: 20);
            foreach (var (text, bounds) in layout.WristLines)
                Text(g, text, bounds, 18, InterfaceStyle.Muted, minSize: 18);
        }
        foreach (var row in layout.Rows)
            if (row.Kind == RowKind.Main) DrawRow(g, row);
        DrawTopBlock(g, Gimmicks.Pages[state.Gimmick].Name, layout.Title.X, layout.Title.Width, layout.LineWidth, TopBlockKind.Beside, layout.Lines);
        Gimmicks.Pages[state.Gimmick].Draw(g, state);
    }

    /// <summary>The sidebar card with one item per entry (the Gimmicks and Info pages): the picked one is selected.</summary>
    private static void DrawSidebar(Graphics g, int count, Func<int, Rectangle> item, Func<int, string> label, int selected)
    {
        FillSurface(g, SidebarCard, CardRadius, InterfaceStyle.Card, .08f);
        for (int i = 0; i < count; i++)
            SidebarItem(g, item(i), label(i), i == selected, minSize: ControlTextSize - 2);
    }
}
