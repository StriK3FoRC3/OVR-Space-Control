// Program: self-test checks for the shared top block (page title and description lines) of every page, the cards under a tall block, and the Spiderman note gap.
internal static partial class Program
{
    /// <summary>The title box has the same y and height on every page; the first description line has the same place on every page of its kind (read from the helper the drawing uses).</summary>
    private static void TestTopBlock(SelfTestContext ctx)
    {
        var problems = new List<string>();
        // Rendered one state at a time (the record list is deduplicated and capped), so every state must leave its own record.
        // Only Info has no top block.
        var blocks = new List<DashboardPanel.TopBlockRecord>();
        int stateIndex = 0;
        using (var panel = new DashboardPanel())
            foreach (var state in AllPanelStates(ctx.Panel))
            {
                lock (DashboardPanel.TopBlocks) DashboardPanel.TopBlocks.Clear();
                panel.Render(state);
                List<DashboardPanel.TopBlockRecord> own;
                lock (DashboardPanel.TopBlocks) own = [.. DashboardPanel.TopBlocks];
                if (own.Count == 0 && !state.InfoOpen) problems.Add($"state {stateIndex} drew no top block through the shared helper");
                if (own.Count > 1) problems.Add($"state {stateIndex} drew {own.Count} top blocks");
                blocks.AddRange(own);
                stateIndex++;
            }

        var expectedTitle = DashboardPanel.TopTitleRect(0, 0);
        foreach (var block in blocks)
        {
            if (block.Title.Y != expectedTitle.Y || block.Title.Height != expectedTitle.Height || block.Title.Y + block.Title.Height / 2 != DashboardPanel.TitleCenterY)
                problems.Add($"title {block.Title} is not at centre y {DashboardPanel.TitleCenterY}");
            if (block.Title.X != 16 && block.Title.X != 234) problems.Add($"title {block.Title} does not start at the page's left edge (16, or 234 beside the sidebar)");
            if (block.FirstLine == Rectangle.Empty) continue;
            var expected = DashboardPanel.TopLineRect(block.Kind, block.FirstLine.X, block.FirstLine.Width, 0);
            if (block.FirstLine != expected) problems.Add($"{block.Kind} first line {block.FirstLine} is not {expected}");
        }
        foreach (var kind in Enum.GetValues<DashboardPanel.TopBlockKind>())
        {
            var firstYs = blocks.Where(b => b.Kind == kind && b.FirstLine != Rectangle.Empty).Select(b => b.FirstLine.Y).Distinct().ToList();
            if (firstYs.Count != 1) problems.Add($"{kind} pages have {firstYs.Count} different first-line places ({string.Join(", ", firstYs)}), not one");
        }
        // Both widths of the left edge and both kinds were drawn, so the rules above did look at the pages they are about.
        if (!blocks.Any(b => b.Title.X == 16) || !blocks.Any(b => b.Title.X == 234) || !blocks.Any(b => b.Kind == DashboardPanel.TopBlockKind.UnderButtons && b.FirstLine != Rectangle.Empty))
            problems.Add("no top block drawn for a page without / with a sidebar or under the buttons");
        Check(problems.Count == 0, "Top block: the title is at centre y 144 on every page and the first description line is the same on every page of its kind: " + string.Join("; ", problems.Distinct().Take(8)));

        // No description line (text band: centre y +/- 11) and no title box lies under a target of the top block area (y 126..226), on any page.
        // Sidebar items (x under 234 on a page with a sidebar) are not part of the top block.
        var covered = new List<string>();
        int overlapIndex = 0;
        using (var panel = new DashboardPanel())
            foreach (var state in AllPanelStates(ctx.Panel))
            {
                lock (DashboardPanel.TopBlocks) DashboardPanel.TopBlocks.Clear();
                panel.Render(state);
                List<DashboardPanel.TopBlockRecord> own;
                lock (DashboardPanel.TopBlocks) own = [.. DashboardPanel.TopBlocks];
                bool sidebar = UniformSidebarPage(state);
                var topTargets = PanelTargets(state).Where(t => t.Bounds.Y < 226 && t.Bounds.Bottom > 126 && !(sidebar && t.Bounds.Right <= 234)).ToList();
                foreach (var block in own)
                {
                    var boxes = new List<(string What, Rectangle Box)> { ("title", block.Title) };
                    for (int i = 0; i < block.LineCount; i++)
                    {
                        var line = DashboardPanel.TopLineRect(block.Kind, block.FirstLine.X, block.FirstLine.Width, i);
                        boxes.Add(($"line {i + 1}", new Rectangle(line.X, line.Y + line.Height / 2 - 11, line.Width, 22)));
                    }
                    foreach (var (what, box) in boxes)
                        foreach (var t in topTargets.Where(t => t.Bounds.IntersectsWith(box)))
                            covered.Add($"state {overlapIndex} ({what} {box} under {t.Action} {t.Bounds})");
                }
                overlapIndex++;
            }
        Check(covered.Count == 0, "Top block: no description line or title sits under a button of the top row: " + string.Join("; ", covered.Distinct().Take(8)));

        // A block taller than y 226 pushes the cards 8 px under it (Wrist menu settings: three lines under the button row); a block that fits keeps y 236.
        var wrist = DashboardPanel.WristSettingsRows(ctx.Panel with { SettingsOpen = true, WristSettingsOpen = true });
        int cardTop = DashboardPanel.TopBlockEnd(DashboardPanel.TopBlockKind.UnderButtons, 3) + 8;
        Check(DashboardPanel.TopBlockEnd(DashboardPanel.TopBlockKind.UnderButtons, 3) > DashboardPanel.TopBlockLimit
            && DashboardPanel.CardTopAfterBlock(DashboardPanel.TopBlockKind.UnderButtons, 3) == cardTop
            && DashboardPanel.CardTopAfterBlock(DashboardPanel.TopBlockKind.Beside, 3) == DashboardPanel.CardTop
            && wrist.First(r => r.Kind == RowKind.Choice).Tile.Y == DashboardPanel.RowTop(cardTop, 0),
            "A top block taller than y 226 starts the cards 8 px under it (Wrist menu settings), one that fits keeps the cards at y 236");

        // The motion badge sits beside the title on one line; slot B (Keep active tile) stays empty on the 3D Space Drag and Flight pages.
        var badgeProblems = new List<string>();
        var badgeTiles = new List<Rectangle>();
        using (var bitmap = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(bitmap))
            foreach (var (mode, title) in new[] { (TeleportMode.SpaceDrag3D, "3D Space Drag"), (TeleportMode.Flight, "Flight Mode") })
            {
                var rows = DashboardPanel.ModeRows(ctx.Panel with { Mode = mode, SettingsOpen = false, GimmicksOpen = false, InfoOpen = false });
                var badges = rows.Where(r => r.Kind == RowKind.Badge).ToList();
                if (badges.Count != 1) { badgeProblems.Add($"{title}: {badges.Count} badge rows"); continue; }
                var tile = badges[0].Tile;
                badgeTiles.Add(tile);
                if (tile.Y + tile.Height / 2 != DashboardPanel.TitleCenterY) badgeProblems.Add($"{title}: badge {tile} is not centred on y {DashboardPanel.TitleCenterY}");
                var resetRow = rows.FirstOrDefault(r => r.Label == "Reset play space").Tile;
                if (tile.IntersectsWith(resetRow) || tile.IntersectsWith(DashboardPanel.MainTile) || tile.IntersectsWith(DashboardPanel.LeftModeCard) || tile.IntersectsWith(DashboardPanel.RightModeCard))
                    badgeProblems.Add($"{title}: badge {tile} touches the Reset tile, the main tile or a card");
                // The longest title ("3D Space Drag") sets the rule for both pages, which share the one rectangle.
                float titleEnd = 16 + DashboardPanel.TextWidth(g, "3D Space Drag", 30, true);
                if (tile.X < titleEnd + 10) badgeProblems.Add($"{title}: badge starts at x {tile.X}, only {tile.X - titleEnd:0.#} px right of the title end {titleEnd:0.#}");
                float textWidth = DashboardPanel.TextWidth(g, badges[0].Label, DashboardPanel.MotionBadgeTextSize, true);
                if (textWidth > tile.Width - 52) badgeProblems.Add($"{title}: badge text is {textWidth:0.#} px wide, more than {tile.Width - 52}");
                if (rows.Any(r => r.Tile == DashboardPanel.KeepTile)) badgeProblems.Add($"{title}: a row sits in slot B (KeepTile)");
            }
        if (badgeTiles.Count == 2 && badgeTiles[0] != badgeTiles[1]) badgeProblems.Add($"the badge is at {badgeTiles[0]} on 3D Space Drag but {badgeTiles[1]} on Flight Mode");
        Check(badgeProblems.Count == 0 && badgeTiles.Count == 2, "Motion badge: one line beside the title, same tile on both pages, slot B empty: " + string.Join("; ", badgeProblems));

        // Reset play space: centred on the main card on 3D Space Drag, Flight and the three Teleport pages (lines and badge stay clear of it); Space Drag keeps it on top with Keep active under it.
        var resetProblems = new List<string>();
        using (var panel = new DashboardPanel())
        {
            foreach (var mode in new[] { TeleportMode.SpaceDrag3D, TeleportMode.Flight, TeleportMode.Teleport, TeleportMode.Circle, TeleportMode.Sweep, TeleportMode.SpaceDrag })
            {
                var state = ctx.Panel with { Mode = mode, SettingsOpen = false, GimmicksOpen = false, InfoOpen = false };
                var rows = DashboardPanel.ModeRows(state);
                var reset = rows.Where(r => r.Label == "Reset play space").ToList();
                var main = rows.First(r => r.Kind == RowKind.Main).Tile;
                if (reset.Count != 1) { resetProblems.Add($"{mode}: {reset.Count} Reset rows"); continue; }
                var tile = reset[0].Tile;
                if (mode == TeleportMode.SpaceDrag)
                {
                    if (tile != DashboardPanel.ResetTile || tile.Y != 126 || !rows.Any(r => r.Tile == DashboardPanel.KeepTile)) resetProblems.Add($"Space Drag: Reset is {tile}, not ResetTile at y 126 with a Keep active row");
                    continue;
                }
                if (tile != DashboardPanel.ResetCenteredTile) resetProblems.Add($"{mode}: Reset is {tile}, not ResetCenteredTile");
                if (tile.Y + tile.Height / 2 != main.Y + main.Height / 2) resetProblems.Add($"{mode}: Reset centre y {tile.Y + tile.Height / 2} is not the main card's {main.Y + main.Height / 2}");
                if (tile.IntersectsWith(main)) resetProblems.Add($"{mode}: Reset touches the main card");
                if (rows.Any(r => r.Kind == RowKind.Badge && r.Tile.IntersectsWith(tile))) resetProblems.Add($"{mode}: the badge touches Reset");
                if (mode is TeleportMode.Teleport or TeleportMode.Circle or TeleportMode.Sweep)
                {
                    var texts = new List<(string Value, int Size)>();
                    lock (DashboardPanel.TopBlocks) DashboardPanel.TopBlocks.Clear();
                    try { DashboardPanel.TextLog = texts; panel.Render(state); }
                    finally { DashboardPanel.TextLog = null; }
                    List<DashboardPanel.TopBlockRecord> own;
                    lock (DashboardPanel.TopBlocks) own = [.. DashboardPanel.TopBlocks];
                    if (own.Count != 1 || own[0].Kind != DashboardPanel.TopBlockKind.Beside || own[0].LineCount is < 1 or > 3) { resetProblems.Add($"{mode}: top block is not 1..3 Beside lines"); continue; }
                    for (int i = 0; i < own[0].LineCount; i++)
                    {
                        var line = DashboardPanel.TopLineRect(own[0].Kind, own[0].FirstLine.X, own[0].FirstLine.Width, i);
                        if (new Rectangle(line.X, line.Y + line.Height / 2 - 11, line.Width, 22).IntersectsWith(tile)) resetProblems.Add($"{mode}: description line {i + 1} overlaps Reset");
                    }
                    if (own[0].Title.IntersectsWith(tile)) resetProblems.Add($"{mode}: the title box overlaps Reset");
                    // Every drawn description line (18 px, Secondary) is measured: it ends left of the Reset tile.
                    using var bitmap = new Bitmap(1, 1);
                    using var g = Graphics.FromImage(bitmap);
                    foreach (var (value, size) in texts.Where(t => t.Size == 18 && (t.Value.StartsWith("Hold Action") || t.Value.StartsWith("Release") || t.Value.StartsWith("Press"))))
                        if (own[0].FirstLine.X + DashboardPanel.TextWidth(g, value, 18, false) > tile.X) resetProblems.Add($"{mode}: line text '{value}' runs under Reset");
                }
            }
        }
        Check(resetProblems.Count == 0, "Reset play space: centred on the main card on 3D Space Drag, Flight and the Teleport pages with nothing under it; Space Drag unchanged: " + string.Join("; ", resetProblems));

        // The headset pose of the Custom record page is ONE line (a line box holds one text line) and the worst case fits the card width.
        var worstPose = DashboardPanel.HeadsetPoseLine(new System.Numerics.Vector3(-99.999f), new System.Numerics.Vector3(-89.999f, -179.999f, -179.999f));
        var poseTexts = new List<(string Value, int Size)>();
        using (var panel = new DashboardPanel())
        using (var bitmap = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(bitmap))
        {
            try { DashboardPanel.TextLog = poseTexts; panel.Render(ctx.Panel with { Mode = TeleportMode.Custom, SettingsOpen = false, GimmicksOpen = false, InfoOpen = false, Custom = new CustomEditorState(true, true, false, 3, 1000, HeadsetPose: worstPose, Selected: -1) }); }
            finally { DashboardPanel.TextLog = null; }
            float poseWidth = DashboardPanel.TextWidth(g, worstPose, 18, false);
            Check(!worstPose.Contains('\n') && poseWidth <= DashboardPanel.ContentCardWidth && poseTexts.Any(t => t.Value == worstPose) && !poseTexts.Any(t => t.Value.Contains('\n')),
                $"Custom record page: the headset pose is one line, drawn without a line break, {poseWidth:0.#} px wide (limit {DashboardPanel.ContentCardWidth})");
        }

        // Spiderman's note "Switch walls with ..." stands at least a line step + 10 px under the last line of the hint above it, in every state.
        int spider = Array.FindIndex(Gimmicks.Pages, g => g.Name.Contains("Spider", StringComparison.OrdinalIgnoreCase));
        var gaps = new List<string>();
        for (int walls = 0; walls <= 4; walls++)
            foreach (bool placing in new[] { false, true })
            {
                var lines = DashboardPanel.GimmickHintLines(ctx.Panel with { GimmicksOpen = true, Gimmick = spider, SpidermanWallCount = walls, PlacingSpidermanWalls = placing });
                var note = lines.First(l => l.Text.StartsWith("Switch walls"));
                int above = lines.Where(l => l.Bounds.X == note.Bounds.X && l.Bounds.Y < note.Bounds.Y).Max(l => l.Bounds.Y);
                if (note.Bounds.Y - above < 21 + 10) gaps.Add($"walls {walls}, placing {placing}: gap {note.Bounds.Y - above}");
            }
        Check(gaps.Count == 0, "Spiderman: the note under the Lock sticks hint is at least a line step + 10 px away from it: " + string.Join("; ", gaps));
    }
}
