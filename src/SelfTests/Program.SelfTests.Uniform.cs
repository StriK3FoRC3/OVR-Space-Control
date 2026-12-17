// Program: self-test "uniform sizes" (spec section 15): stepper width and buttons, row tile heights and steps, Gimmicks spacing, sidebar band, top-right buttons, card text inset, the one control text size.
internal static partial class Program
{
    /// <summary>The page has a sidebar on its left (x 16..222): the Teleport pages and the Gimmicks tab. Info has one too, but its topic list keeps 40 / 46 px items (12 topics must fit) and is not measured.</summary>
    private static bool UniformSidebarPage(PanelState state) => !state.InfoOpen && (state.GimmicksOpen || !state.SettingsOpen && DashboardPanel.IsTeleportCategory(state.Mode));

    /// <summary>The actions of sidebar items (mode items, saved pattern rows, pager, New pattern, gimmick items).</summary>
    private static bool UniformSidebarAction(DashboardAction action) =>
        action is DashboardAction.Normal or DashboardAction.Circle or DashboardAction.Sweep or DashboardAction.Custom or DashboardAction.PageUp or DashboardAction.PageDown
        || action >= DashboardAction.PatternRow && action < DashboardAction.PatternRow + DashboardPanel.PatternsPerPage
        || action >= DashboardAction.GimmickItem && action < DashboardAction.GimmickItem + DashboardPanel.MaxGimmicks;

    /// <summary>
    /// Targets that are not row tiles and keep their own size, each bound to the page that has them (spec section 15): the point table (cells, scroll bar, the buttons under it),
    /// the wrist editor's scroll bar, list cards and grid cells, the colour sliders' tracks, the picker's two hex input chips and the round lock button of the 3D page.
    /// Not exempt on any page: sidebar items (own size rule below), Info (not measured at all), top-row slots and buttons (own rule below).
    /// </summary>
    private static bool UniformExempt(PanelState state, DashboardAction action)
    {
        bool plain = !state.SettingsOpen && !state.GimmicksOpen && !state.InfoOpen;
        bool table = plain && state.Mode == TeleportMode.Custom && state.Custom.EditScroll >= 0;
        bool editor = state.SettingsOpen && state.WristSettingsOpen && state.WristLayoutOpen;
        bool picker = state.SettingsOpen && state.CenterColorPickerOpen;
        if (action >= DashboardAction.PointCell || action is DashboardAction.PointScroll or DashboardAction.DonePoints or DashboardAction.CancelPointEdit) return table;
        if (action == DashboardAction.WristScroll || action >= DashboardAction.WristPaletteItem && action < DashboardAction.WristColumnsDown) return editor;
        if (action >= DashboardAction.CenterColorChannel && action < DashboardAction.WristPaletteItem) return picker;
        if (action is DashboardAction.HexField1 or DashboardAction.HexField2) return picker; // input chips: InputChipHeight high, measured by the hex input topic
        if (action == DashboardAction.ResetOffsetAdvanced) return state.GimmicksOpen; // the Advanced button in the card's header line: 46 high, centred on the title (checked by TestResetOffsetAdvanced)
        if (action == DashboardAction.ResistanceLock) return plain && state.Mode == TeleportMode.SpaceDrag3D;
        return false;
    }

    /// <summary>The row list the page of <paramref name="state"/> draws and hit-tests (null for Info and the point table, which have none).</summary>
    private static List<PanelRow>? UniformRowsOf(PanelState state)
    {
        if (state.InfoOpen) return null;
        if (state.GimmicksOpen) return DashboardPanel.GimmickRows(state);
        if (state.SettingsOpen)
        {
            if (state.CenterColorPickerOpen) return DashboardPanel.ColorPickerRows(state);
            if (state.DebugPageOpen) return DashboardPanel.DebugRows(state);
            if (state.WristSettingsOpen) return state.WristLayoutOpen ? DashboardPanel.WristEditorRows(state) : DashboardPanel.WristSettingsRows(state);
            return DashboardPanel.SettingsRows(state);
        }
        if (state.Mode != TeleportMode.Custom) return DashboardPanel.ModeRows(state);
        return state.Custom.EditScroll >= 0 ? null : DashboardPanel.CustomRows(state.Custom);
    }

    /// <summary>Row-list part: every tile in the card area is RowHeight high, every enabled stepper answers with two 50 x 50 buttons ControlWidth apart (measured where the panel hits, not from ChipOf), a choice / link chip fits its tile.</summary>
    private static void TestUniformRows(SelfTestContext ctx, List<string> problems)
    {
        int index = -1, steppersMeasured = 0;
        foreach (var state in AllPanelStates(ctx.Panel))
        {
            index++;
            if (UniformRowsOf(state) is not { } rows) continue;
            foreach (var row in rows)
            {
                if (row.Kind is RowKind.Main or RowKind.IconButton or RowKind.Badge || row.Tile.Y < DashboardPanel.CardTop) continue; // the top block's slots and buttons: see TestUniformTopRow
                if (row.Tile.Height != DashboardPanel.RowHeight) problems.Add($"state {index}: row '{row.Label}' ({row.Kind}) tile is {row.Tile.Height} high, not {DashboardPanel.RowHeight}");
                if (row.Kind is RowKind.Choice or RowKind.Link && !row.Tile.Contains(PanelRow.ChipOf(row.Tile)))
                    problems.Add($"state {index}: row '{row.Label}' chip does not fit its {row.Tile} tile");
                if (row.Kind != RowKind.Stepper || !row.Enabled) continue;
                var minus = row.AtMin ? default : DashboardPanel.HitTarget(Centre(row.Minus), state);
                var plus = row.AtMax ? default : DashboardPanel.HitTarget(Centre(row.Plus), state);
                if (!row.AtMin && minus.Action != row.Action) problems.Add($"state {index}: the '-' of '{row.Label}' does not answer at {row.Minus}");
                if (!row.AtMax && plus.Action != row.Up) problems.Add($"state {index}: the '+' of '{row.Label}' does not answer at {row.Plus}");
                if (!row.AtMin && !row.AtMax && minus.Action == row.Action && plus.Action == row.Up)
                {
                    steppersMeasured++;
                    if (plus.Bounds.Right - minus.Bounds.X != DashboardPanel.ControlWidth) problems.Add($"state {index}: '{row.Label}' spans {plus.Bounds.Right - minus.Bounds.X}, not {DashboardPanel.ControlWidth}");
                }
            }
        }
        if (steppersMeasured < 20) problems.Add($"only {steppersMeasured} steppers were measured in the row lists");
    }

    /// <summary>Gimmicks pages: tiles stand 58 + 3 + a whole number of 21 px lines + 6 apart, a hint starts 3 px under its tile with a 21 px step, and its text starts at the card text inset.</summary>
    private static void TestUniformGimmicks(SelfTestContext ctx, List<string> problems)
    {
        int index = -1, hintsMeasured = 0;
        foreach (var state in AllPanelStates(ctx.Panel))
        {
            index++;
            if (!state.GimmicksOpen) continue;
            var tiles = DashboardPanel.GimmickRows(state).Where(r => r.Kind != RowKind.Main && r.Kind != RowKind.Badge).Select(r => r.Tile).ToList();
            var tops = tiles.Select(t => t.Y).Distinct().OrderBy(y => y).ToList();
            for (int i = 1; i < tops.Count; i++)
            {
                int extra = tops[i] - tops[i - 1] - DashboardPanel.RowHeight - 3 - 6;
                if (extra < 0 || extra % 21 != 0) problems.Add($"state {index}: grid rows at y {tops[i - 1]} and {tops[i]} are not 58 + 3 + n x 21 + 6 apart");
            }
            var hints = DashboardPanel.GimmickHintLines(state);
            foreach (var hint in hints)
            {
                hintsMeasured++;
                if (!tiles.Any(t => t.X + DashboardPanel.CardTextInset == hint.Bounds.X)) problems.Add($"state {index}: hint '{hint.Text}' at x {hint.Bounds.X} is not at the card text inset of a tile column");
            }
            foreach (var tile in tiles)
            {
                int bandEnd = tops.FirstOrDefault(y => y > tile.Y, int.MaxValue);
                var ys = hints.Where(h => h.Bounds.X == tile.X + DashboardPanel.CardTextInset && h.Bounds.Y >= tile.Bottom && h.Bounds.Y < bandEnd).Select(h => h.Bounds.Y).OrderBy(y => y).ToList();
                if (ys.Count == 0) continue;
                if (ys[0] != tile.Bottom + 3) problems.Add($"state {index}: the hint under the tile at {tile} starts at y {ys[0]}, not {tile.Bottom + 3}");
                for (int i = 1; i < ys.Count; i++)
                    if (ys[i] - ys[i - 1] != 21) problems.Add($"state {index}: hint lines under the tile at {tile} are {ys[i] - ys[i - 1]} apart, not 21");
            }
        }
        if (hintsMeasured < 20) problems.Add($"only {hintsMeasured} hint lines were measured on the Gimmicks pages");
    }

    /// <summary>Top row (y 126..226): slots and buttons are 46 high; slots are TopButtonWidth wide, page buttons 140 or 190; the rightmost button ends at x Width - 16 and neighbours are 8 apart.</summary>
    private static void TestUniformTopRow(SelfTestContext ctx, List<string> problems)
    {
        int index = -1, buttonsMeasured = 0;
        foreach (var state in AllPanelStates(ctx.Panel))
        {
            index++;
            if (state.InfoOpen) continue;
            var mains = (UniformRowsOf(state) ?? []).Where(r => r.Kind == RowKind.Main).Select(r => r.Tile).ToList();
            var top = PanelTargets(state).Where(t => t.Bounds.Y >= 126 && t.Bounds.Bottom <= 226 && !mains.Contains(t.Bounds) && !(UniformSidebarPage(state) && t.Bounds.Right <= 234)).ToList();
            foreach (var t in top)
            {
                buttonsMeasured++;
                if (t.Bounds.Height != 46) problems.Add($"state {index}: {t.Action} {t.Bounds} in the top row is {t.Bounds.Height} high, not 46");
                if (t.Bounds.Width is not (140 or 190 or DashboardPanel.TopButtonWidth)) problems.Add($"state {index}: {t.Action} {t.Bounds} in the top row is {t.Bounds.Width} wide (140, 190 or the top button width only)");
            }
            foreach (var y in top.Select(t => t.Bounds.Y).Distinct())
            {
                var line = top.Where(t => t.Bounds.Y == y && t.Bounds.Width != DashboardPanel.TopButtonWidth).OrderBy(t => t.Bounds.X).Select(t => t.Bounds).ToList();
                if (line.Count == 0) continue;
                if (line[^1].Right != DashboardPanel.Width - 16) problems.Add($"state {index}: the last top-row button at y {y} ends at x {line[^1].Right}, not {DashboardPanel.Width - 16}");
                for (int i = 1; i < line.Count; i++)
                    if (line[i].X - line[i - 1].Right != 8) problems.Add($"state {index}: top-row buttons {line[i - 1]} and {line[i]} are not 8 apart");
            }
        }
        if (buttonsMeasured < 20) problems.Add($"only {buttonsMeasured} top-row targets were measured");
    }

    /// <summary>Text in a card outside tiles (Space Turn help, Debug help) starts at the row labels' x: the card's left edge + 14 + CardTextInset.</summary>
    private static void TestUniformCardText(List<string> problems)
    {
        var help = DashboardPanel.TurnHelpFirstBox();
        var debug = DashboardPanel.DebugHelpBox;
        // Card left edges: the Space Turn card at x 234 (the tile column of Teleport), the Debug Help card at x 572 (RightModeCard.X).
        if (help.X != 234 + 14 + DashboardPanel.CardTextInset) problems.Add($"Space Turn help starts at x {help.X}");
        if (debug.X != DashboardPanel.RightModeCard.X + 14 + DashboardPanel.CardTextInset) problems.Add($"Debug help starts at x {debug.X}");
    }

    /// <summary>One control text size: 20 px for button text, row labels and the On / Off words of switch rows.</summary>
    private static void TestUniformTextSize(SelfTestContext ctx, List<string> problems)
    {
        int controlTextSize = DashboardPanel.ControlTextSize;
        if (controlTextSize != 20) problems.Add($"ControlTextSize is {controlTextSize}, not 20");
        // Switch tiles (label and On / Off word) and, on a rendered panel, a button text. The panel's own main switch cards draw their word bigger (ControlTextSize + 2) and are not pinned here.
        var tiles = new List<(string Value, int Size)>();
        var buttons = new List<(string Value, int Size)>();
        try
        {
            DashboardPanel.TextLog = tiles;
            using var bitmap = new Bitmap(540, 96);
            using (var g = Graphics.FromImage(bitmap))
            {
                var tile = new Rectangle(20, 20, 480, 58);
                DashboardPanel.SwitchTile(g, tile, "Lock height", false);
                DashboardPanel.SwitchTile(g, tile, "Floor bounce", true);
            }
            DashboardPanel.TextLog = buttons;
            using var panel = new DashboardPanel();
            panel.Render(ctx.Panel);
        }
        finally { DashboardPanel.TextLog = null; }
        void Pin(List<(string Value, int Size)> log, params string[] texts)
        {
            foreach (var text in texts)
            {
                var drawn = log.Where(entry => entry.Value == text).ToList();
                if (drawn.Count == 0) problems.Add($"\"{text}\" was not drawn");
                else if (drawn.Any(entry => entry.Size != DashboardPanel.ControlTextSize)) problems.Add($"\"{text}\" drawn at {string.Join("/", drawn.Select(entry => entry.Size).Distinct())} px, not {DashboardPanel.ControlTextSize}");
            }
        }
        Pin(tiles, "Lock height", "Off", "Floor bounce", "On");
        Pin(buttons, "Reset play space");
    }

    /// <summary>All text on buttons and rows is semibold in every state: no control text is drawn in the regular weight (switch tile on / off / unavailable, stepper, choice, tab, button, segment).</summary>
    private static void TestUniformSemibold(SelfTestContext ctx, List<string> problems)
    {
        var regular = new List<string>();
        try
        {
            DashboardPanel.RegularTextLog = regular;
            using (var bitmap = new Bitmap(540, 96))
            using (var g = Graphics.FromImage(bitmap))
            {
                var tile = new Rectangle(20, 20, 480, 58);
                DashboardPanel.SwitchTile(g, tile, "Lock height", false);
                DashboardPanel.SwitchTile(g, tile, "Floor bounce", true);
                DashboardPanel.SwitchTile(g, tile, "Walls", false, false, unavailableWord: "Offline");
            }
            using var panel = new DashboardPanel();
            panel.Render(ctx.Panel);
            panel.Render(ctx.Panel with { SettingsOpen = true });
            panel.Render(ctx.Panel with { SettingsOpen = true, CenterColorPickerOpen = true });
        }
        finally { DashboardPanel.RegularTextLog = null; }
        foreach (var text in new[] { "Lock height", "Off", "Floor bounce", "On", "Walls", "Offline", "Reset play space", "Space Drag", "3D Space Drag", "Settings", "Color 1", "Color 2", "Red", "Cancel", "Save" })
            if (regular.Contains(text)) problems.Add($"\"{text}\" is drawn in the regular weight");
    }

    /// <summary>Every stepper spans the standard control width with 50 x 50 buttons, every row tile is 58 high, row tiles stand a whole number of 66 px steps apart (not the Gimmicks pages, which have their own spacing set), and the top row, sidebars and card text follow the standard.</summary>
    private static void TestUniformSizes(SelfTestContext ctx)
    {
        var problems = new List<string>();
        int index = -1, pairs = 0;
        foreach (var state in AllPanelStates(ctx.Panel))
        {
            index++;
            if (state.InfoOpen) continue; // the Info page keeps its own sizes (spec section 15)
            var targets = PanelTargets(state);
            var tops = new List<int>();
            var stepperButtons = new HashSet<(DashboardAction Action, Rectangle Bounds)>();
            // A "...Down" / "...Up" pair of targets is a stepper; a button silent at its limit has no target, its partner alone is still a stepper button.
            foreach (var t in targets)
            {
                string name = t.Action.ToString();
                bool down = name.EndsWith("Down"), up = name.EndsWith("Up");
                if (UniformExempt(state, t.Action) || !(down && Enum.TryParse<DashboardAction>(name[..^4] + "Up", out _) || up && Enum.TryParse<DashboardAction>(name[..^2] + "Down", out _))) continue;
                stepperButtons.Add(t);
                if (t.Bounds.Size != new Size(50, 50)) problems.Add($"state {index}: {t.Action} button is not 50 x 50");
                if (!down) continue;
                var partner = targets.Where(p => p.Action.ToString() == name[..^4] + "Up" && p.Bounds.Y == t.Bounds.Y && p.Bounds.X > t.Bounds.X).OrderBy(p => p.Bounds.X).Select(p => (Rectangle?)p.Bounds).FirstOrDefault();
                if (partner is Rectangle other)
                {
                    pairs++;
                    if (other.Right - t.Bounds.X != DashboardPanel.ControlWidth) problems.Add($"state {index}: {t.Action} is {other.Right - t.Bounds.X} wide, not {DashboardPanel.ControlWidth}");
                }
            }
            // Every enabled stepper with both buttons live must have shown up as a measured pair (a skipped pair would hide a wrong width).
            int expected = (UniformRowsOf(state) ?? []).Count(r => r.Kind == RowKind.Stepper && r.Enabled && !r.AtMin && !r.AtMax && r.Tile.Y >= DashboardPanel.CardTop);
            int measured = targets.Count(t => t.Action.ToString().EndsWith("Down") && targets.Any(p => p.Action.ToString() == t.Action.ToString()[..^4] + "Up" && p.Bounds.Y == t.Bounds.Y && p.Bounds.X > t.Bounds.X));
            if (measured < expected) problems.Add($"state {index}: {expected} steppers have both buttons live, only {measured} were measured as a pair");
            tops.AddRange(stepperButtons.Select(t => t.Bounds.Y - (DashboardPanel.RowHeight - 50) / 2));
            bool sidebar = UniformSidebarPage(state);
            foreach (var t in targets)
            {
                if (stepperButtons.Contains(t) || t.Bounds.Y < DashboardPanel.CardTop || t.Bounds.Y >= 714) continue; // above: top row (own check); below: the footer
                if (sidebar && t.Bounds.Right <= 234)
                {
                    if (!UniformSidebarAction(t.Action)) problems.Add($"state {index}: {t.Action} {t.Bounds} sits in the sidebar band but is not a sidebar item");
                    else if (t.Action is DashboardAction.Normal or DashboardAction.Circle or DashboardAction.Sweep && t.Bounds.Y < 362 || t.Action >= DashboardAction.GimmickItem)
                        if (t.Bounds.Size != new Size(182, 48)) problems.Add($"state {index}: sidebar item {t.Action} is {t.Bounds.Size}, not 182 x 48");
                    continue;
                }
                if (UniformExempt(state, t.Action)) continue;
                if (t.Bounds.Bottom > 704) { problems.Add($"state {index}: {t.Action} {t.Bounds} passes y 704"); continue; }
                if (t.Bounds.Height != DashboardPanel.RowHeight) problems.Add($"state {index}: {t.Action} {t.Bounds} is {t.Bounds.Height} high, not {DashboardPanel.RowHeight}");
                else tops.Add(t.Bounds.Y);
            }
            if (!state.GimmicksOpen && tops.Count > 0)
            {
                int first = tops.Min();
                foreach (int top in tops.Distinct())
                    if ((top - first) % DashboardPanel.RowStep != 0) problems.Add($"state {index}: a row tile at y {top} is not a whole number of {DashboardPanel.RowStep} px steps from y {first}");
            }
        }
        if (pairs < 20) problems.Add($"only {pairs} stepper pairs were measured");
        TestUniformRows(ctx, problems);
        TestUniformGimmicks(ctx, problems);
        TestUniformTopRow(ctx, problems);
        TestUniformCardText(problems);
        TestUniformTextSize(ctx, problems);
        TestUniformSemibold(ctx, problems);
        Check(problems.Count == 0, "Uniform sizes: every stepper is " + DashboardPanel.ControlWidth + " wide with 50 x 50 buttons (measured where the panel hits), every row tile is " + DashboardPanel.RowHeight + " high, row tops are whole " + DashboardPanel.RowStep + " px steps apart, Gimmicks tiles and hints follow their spacing set, sidebar items are 182 x 48, top-row buttons are 46 high with 140 / 190 / " + DashboardPanel.TopButtonWidth + " widths ending at x Width - 16, card text starts at the label inset (exempt per page: point table, wrist editor grid, slider tracks, lock button, Info): " + string.Join("; ", problems.Distinct().Take(12)));
    }
}
