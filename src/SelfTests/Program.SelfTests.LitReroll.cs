// Program: self-test checks for the new lit pattern on every activation (LitPattern variants and Reroll, the cache stays small, dashboard switch rows and main card, the walls rows' one key, wrist tracker (also saved pattern and layout, the image key), the wrist's own actions on dashboard rows, sprite = panel after a reroll, LitKeys = what Render draws lit).
using System.Drawing.Drawing2D;
using System.Numerics;

internal static partial class Program
{
    private static void TestLitReroll()
    {
        try
        {
            LitRerollVariants();
            LitRerollCache();
            LitRerollDashboard();
            LitRerollWalls();
            LitRerollWrist();
            LitRerollWristTracker();
            LitRerollWristImages();
            LitRerollLitKeys();
        }
        finally
        {
            LitPattern.ResetVariants();
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        }
    }

    private static void LitRerollVariants()
    {
        LitPattern.ResetVariants();
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        const string key = "Show boundaries", other = "Floor bounce";
        string scope = LitPattern.DashboardScope, otherScope = LitPattern.WristScope;
        Check(LitPattern.Variant(scope, key) == 0 && LitPattern.Seed(scope, key) == LitPattern.Seed(key) && LitPattern.Seed(otherScope, key) == LitPattern.Seed(key),
            "A button never rerolled is at variant 0 and its seed is exactly the plain seed of its text (in both scopes)");
        int first = LitPattern.Seed(scope, key);
        using var before = LitPattern.Render(first, 140, 92, InterfaceStyle.LitStart, InterfaceStyle.LitEnd);
        var beforePixels = LitPixels(before);
        var seen = new List<int> { first };
        for (int i = 1; i <= 20; i++)
        {
            LitPattern.Reroll(scope, key);
            int seed = LitPattern.Seed(scope, key);
            Check(LitPattern.Variant(scope, key) == i, $"Reroll {i} raises the variant by exactly 1 ({LitPattern.Variant(scope, key)})");
            Check(!seen.Contains(seed), $"Reroll {i} gives a seed that differs from every earlier one");
            seen.Add(seed);
            if (i == 1)
            {
                using var after = LitPattern.Render(seed, 140, 92, InterfaceStyle.LitStart, InterfaceStyle.LitEnd);
                Check(LitDiffering(beforePixels, LitPixels(after)) > 140 * 92 / 8, "The pattern pixels clearly differ after a reroll");
            }
        }
        Check(LitPattern.Variant(scope, other) == 0 && LitPattern.Seed(scope, other) == LitPattern.Seed(other), "Another button is untouched by the rerolls");
        Check(LitPattern.Variant(otherScope, key) == 0 && LitPattern.Seed(otherScope, key) == LitPattern.Seed(key), "The same text in the other scope is untouched by the rerolls");
        LitPattern.ResetVariants();
        Check(LitPattern.Variant(scope, key) == 0 && LitPattern.Seed(scope, key) == first, "ResetVariants brings the first seed back");
        LitPattern.Reroll(scope, key);
        Check(LitPattern.Seed(scope, key) == seen[1], "The same number of rerolls gives the same seed again (salt 0)");
        LitPattern.ResetVariants();
    }

    private static void LitRerollCache()
    {
        LitPattern.ResetVariants();
        const string key = "Reroll cache probe";
        var bounds = new RectangleF(0, 0, 120, 50);
        using var bitmap = new Bitmap(130, 60);
        using var g = Graphics.FromImage(bitmap);
        using var shape = new GraphicsPath();
        shape.AddRectangle(bounds);
        int start = LitPattern.CachedTones, highest = 0;
        for (int i = 0; i < 400; i++)
        {
            LitPattern.Reroll(LitPattern.DashboardScope, key);
            LitPattern.Fill(g, shape, bounds, LitPattern.Seed(LitPattern.DashboardScope, key), InterfaceStyle.LitStart, InterfaceStyle.LitEnd);
            highest = Math.Max(highest, LitPattern.CachedTones);
        }
        Check(highest <= start + 1, $"A button rerolled and drawn 400 times keeps one cache entry (start {start}, highest {highest})");
        LitPattern.ResetVariants();
    }

    /// <summary>How many probe points inside <paramref name="tile"/> of the panel picture equal the pattern of <paramref name="seed"/> (rows clear of the label and the switch), and how many there are.</summary>
    private static (int Same, int Total) LitRerollProbes(Bitmap frame, Rectangle tile, int seed)
    {
        using var pattern = LitPattern.Render(seed, tile.Width, tile.Height, InterfaceStyle.LitStart, InterfaceStyle.LitEnd);
        int same = 0, total = 0;
        foreach (int dy in new[] { 10, tile.Height - 11 })
            for (int dx = 10; dx < tile.Width - 150; dx += 3)
            {
                var a = frame.GetPixel(tile.X + dx, tile.Y + dy);
                var b = pattern.GetPixel(dx, dy);
                total++;
                if (Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) <= 24) same++;
            }
        return (same, total);
    }

    private static void LitRerollDashboard()
    {
        LitPattern.ResetVariants();
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        string scope = LitPattern.DashboardScope;
        using var ui = new MainWindow(connectOnShow: false);
        ui.SelectMode(TeleportMode.SpaceDrag);
        var panel = ui.PanelForTest;
        void Draw() => panel.Render(ui.PanelStateNow);

        // One button: off -> on is +1 and the row is lit with a new pattern, on -> off changes nothing, off -> on is +1 again.
        void Activation(string name, DashboardAction action, string key, Func<bool> isOn)
        {
            Draw();
            if (isOn()) { ui.Act(action); Draw(); }
            int v0 = LitPattern.Variant(scope, key);
            ui.Act(action);
            Draw();
            Check(isOn() && LitPattern.Variant(scope, key) == v0 + 1, $"{name}: turning it on rerolls its pattern once ({LitPattern.Variant(scope, key) - v0})");
            int oldSeed = LitPattern.Seed(scope, key);
            ui.Act(action);
            Draw();
            Check(!isOn() && LitPattern.Variant(scope, key) == v0 + 1, $"{name}: turning it off does not reroll ({LitPattern.Variant(scope, key) - v0})");
            ui.Act(action);
            Draw();
            int newSeed = LitPattern.Seed(scope, key);
            Check(isOn() && LitPattern.Variant(scope, key) == v0 + 2 && newSeed != oldSeed, $"{name}: turning it on again rerolls again ({LitPattern.Variant(scope, key) - v0})");
            var tile = DashboardPanel.ModeRows(ui.PanelStateNow).First(row => row.Action == action).Tile;
            var (sameNew, total) = LitRerollProbes(panel.Frame, tile, newSeed);
            var (sameOld, _) = LitRerollProbes(panel.Frame, tile, oldSeed);
            Check(sameNew == total, $"{name}: the lit tile in the panel shows the new pattern ({sameNew} of {total} probes)");
            Check(sameOld < total * 7 / 8, $"{name}: the lit tile no longer shows the old pattern ({sameOld} of {total} probes still equal)");
        }
        Activation("Switch row (Show boundaries)", DashboardAction.ShowDragGrids, "Show boundaries", () => ui.PanelStateNow.ShowDragGrids);
        Activation("Main card (Space Drag)", DashboardAction.Toggle, "Space Drag", () => ui.PanelStateNow.Enabled);

        // The wrist's own actions turn on the same switches: the dashboard row shows a new pattern too (floor and ceiling bounce are on this page).
        foreach (var (name, action, key, isOn) in new (string, DashboardAction, string, Func<bool>)[]
        {
            ("Wrist Floor bounce", DashboardAction.WristFloorBounceAll, "Floor bounce", () => ui.PanelStateNow.Bounce),
            ("Wrist Ceiling bounce", DashboardAction.WristCeilingBounceAll, "Ceiling bounce", () => ui.PanelStateNow.Ceiling)
        })
        {
            Draw();
            if (isOn()) { ui.Act(action); Draw(); }
            int v0 = LitPattern.Variant(scope, key);
            ui.Act(action);
            Draw();
            Check(isOn() && LitPattern.Variant(scope, key) == v0 + 1, $"{name}: turning it on from the wrist rerolls the dashboard row's pattern once ({LitPattern.Variant(scope, key) - v0})");
            ui.Act(action);
            Draw();
            Check(!isOn() && LitPattern.Variant(scope, key) == v0 + 1, $"{name}: turning it off from the wrist does not reroll ({LitPattern.Variant(scope, key) - v0})");
        }
        // Idle Bobbing: its dashboard row is the main card of its Gimmicks page; the wrist button has its own action.
        using (var bobbing = new DashboardPanel())
        {
            string bobbingKey = Gimmicks.Pages[Gimmicks.BobbingPage].Name;
            bobbing.Render(ui.PanelStateNow with { GimmicksOpen = true, Gimmick = Gimmicks.BobbingPage, IdleHoverBobbing = false });
            Check(bobbing.UnlitSwitchKeys(DashboardAction.WristBobbingAll).Contains(bobbingKey) && bobbing.UnlitSwitchKeys(DashboardAction.IdleHoverBobbing).Contains(bobbingKey),
                "The wrist Idle Bobbing action finds the unlit Idle Bobbing main card");
            bobbing.Render(ui.PanelStateNow with { GimmicksOpen = true, Gimmick = Gimmicks.BobbingPage, IdleHoverBobbing = true });
            Check(!bobbing.UnlitSwitchKeys(DashboardAction.WristBobbingAll).Any(), "A lit Idle Bobbing card is not an unlit key");
        }
        Draw();

        // A row that stays lit (a stepper press, another action) and an action with no switch row reroll nothing.
        Draw();
        int shown = LitPattern.Variant(scope, "Show boundaries");
        ui.Act(DashboardAction.GravityUp);
        Draw();
        ui.Act(DashboardAction.Reset);
        Check(LitPattern.Variant(scope, "Show boundaries") == shown, "A stepper press and a button press reroll nothing");
        Check(!panel.UnlitSwitchKeys(DashboardAction.GravityUp).Any() && !panel.UnlitSwitchKeys(DashboardAction.None).Any(), "UnlitSwitchKeys is empty for an action without a switch row");

        // The keys belong to the panel that rendered last: another panel has none.
        using var other = new DashboardPanel();
        Check(!other.UnlitSwitchKeys(DashboardAction.ShowDragGrids).Any(), "Another panel has no switch keys of its own");
        LitPattern.ResetVariants();
    }

    private static void LitRerollWalls()
    {
        LitPattern.ResetVariants();
        string scope = LitPattern.DashboardScope, key = DashboardPanel.WallsPatternKey;
        var basePanel = new PanelState(true, TeleportMode.SpaceDrag, CircleControls.Default, "", true);
        var drag = basePanel with { Mode = TeleportMode.SpaceDrag, Gimmick = 0 };
        var spider = drag with { GimmicksOpen = true, Gimmick = 1 };
        var threeD = drag with { Mode = TeleportMode.SpaceDrag3D };
        var pages = new (string, PanelState, Func<PanelState, PanelRow>)[]
        {
            ("Space Drag", drag, s => DashboardPanel.SpaceDragRows(s).First(r => r.Action == DashboardAction.DragWalls)),
            ("3D Space Drag", threeD, s => DashboardPanel.ModeRows(s).First(r => r.Action == DashboardAction.DragWalls)),
            ("Spiderman", spider, s => DashboardPanel.GimmickRows(s).First(r => r.Action == DashboardAction.SpidermanWalls))
        };
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        using var shown = new DashboardPanel();
        foreach (var (name, state, rowOf) in pages)
        {
            var labels = new[] { state, state with { PlacingWalls = true, PlacingSpidermanWalls = true }, state with { WallCount = 2, SpidermanWallCount = 2 }, state with { WallCount = 2, SpidermanWallCount = 2, PlacingWalls = true, PlacingSpidermanWalls = true, EditingWalls = true } }
                .Select(s => rowOf(s)).ToList();
            Check(labels.Select(r => r.Label).Distinct().Count() >= 3 && labels.All(r => r.PatternKey == key), $"{name}: the walls row changes its label with the state but always has the one pattern key");

            // Off: pressing the walls button of any page (the wrist's Walls button runs DragWalls, the Spiderman row SpidermanWalls) is an activation of the one walls key.
            shown.Render(state);
            Check(shown.UnlitSwitchKeys(DashboardAction.DragWalls).Contains(key) && shown.UnlitSwitchKeys(DashboardAction.SpidermanWalls).Contains(key),
                $"{name}: both walls actions find the one unlit walls key");
            // Lit: the tile in the panel picture is drawn from the shared key (not from its own label), so a reroll shows in the picture.
            var litState = state with { WallCount = 2, SpidermanWallCount = 2 };
            LitPattern.ResetVariants();
            int oldSeed = LitPattern.Seed(scope, key);
            LitPattern.Reroll(scope, key);
            int newSeed = LitPattern.Seed(scope, key);
            shown.Render(litState);
            Check(!shown.UnlitSwitchKeys(DashboardAction.DragWalls).Any(), $"{name}: the lit walls row is not an unlit key");
            var tile = rowOf(litState).Tile;
            var (sameNew, total) = LitRerollProbes(shown.Frame, tile, newSeed);
            var (sameOld, _) = LitRerollProbes(shown.Frame, tile, oldSeed);
            Check(sameNew == total && sameOld < total * 7 / 8, $"{name}: the lit walls tile shows the rerolled pattern of the one key ({sameNew} of {total} probes new, {sameOld} still old)");
            LitPattern.ResetVariants();
        }

        using var ui = new MainWindow(connectOnShow: false);
        ui.SelectMode(TeleportMode.SpaceDrag);
        var panel = ui.PanelForTest;
        panel.Render(ui.PanelStateNow);
        int v0 = LitPattern.Variant(scope, key);
        ui.Act(DashboardAction.DragWalls);
        panel.Render(ui.PanelStateNow);
        Check(ui.PanelStateNow.PlacingWalls && LitPattern.Variant(scope, key) == v0 + 1 && LitPattern.Variant(scope, "Place walls") == 0 && LitPattern.Variant(scope, "Placing walls") == 0,
            $"One press on the walls row (Place walls to Placing walls) rerolls the walls pattern once, under the one key ({LitPattern.Variant(scope, key) - v0})");
        ui.Act(DashboardAction.DragWalls);
        panel.Render(ui.PanelStateNow);
        Check(!ui.PanelStateNow.PlacingWalls && LitPattern.Variant(scope, key) == v0 + 1, "Cancelling the placing does not reroll");
        ui.Act(DashboardAction.DragWalls);
        Check(LitPattern.Variant(scope, key) == v0 + 2, "Placing again rerolls again");
        LitPattern.ResetVariants();
    }

    private static void LitRerollWrist()
    {
        LitPattern.ResetVariants();
        string scope = LitPattern.WristScope;
        string[] keys = ["SpaceDrag", "Flight", "toggle:Walls", "toggle:Boundaries"];
        using var ui = new MainWindow(connectOnShow: false);
        ui.SetWristGrid(4, 1, keys);
        ui.SelectMode(TeleportMode.Flight);
        int[] Variants() => [.. keys.Select(k => LitPattern.Variant(scope, k))];
        string Changed(int[] was) => string.Join(",", keys.Where((k, i) => LitPattern.Variant(scope, k) != was[i]));

        var was = Variants();
        int version = ui.TrackWristLitForTest();
        Check(Changed(was) == "" && version == 0, "The first tracker call only remembers: nothing is rerolled");
        was = Variants();
        for (int i = 0; i < 50; i++) ui.TrackWristLitForTest();
        Check(Changed(was) == "" && ui.TrackWristLitForTest() == version, "The same state over many calls rerolls nothing");

        // Start from a known off state, then switch on.
        if (ui.PanelStateNow.ShowDragGrids) ui.Act(DashboardAction.ShowDragGrids);
        version = ui.TrackWristLitForTest();
        was = Variants();
        ui.Act(DashboardAction.ShowDragGrids);
        int next = ui.TrackWristLitForTest();
        Check(ui.PanelStateNow.ShowDragGrids && Changed(was) == "toggle:Boundaries" && LitPattern.Variant(scope, "toggle:Boundaries") == was[3] + 1 && next == version + 1,
            $"A toggle turned on rerolls only its own entry key (changed: {Changed(was)})");
        was = Variants();
        ui.Act(DashboardAction.ShowDragGrids);
        ui.TrackWristLitForTest();
        Check(Changed(was) == "", "A toggle turned off rerolls nothing");
        ui.Act(DashboardAction.ShowDragGrids);
        ui.TrackWristLitForTest();
        Check(Changed(was) == "toggle:Boundaries" && LitPattern.Variant(scope, "toggle:Boundaries") == was[3] + 1, "The toggle turned on again rerolls again");

        was = Variants();
        ui.SelectMode(TeleportMode.SpaceDrag);
        ui.TrackWristLitForTest();
        Check(Changed(was) == "SpaceDrag", $"Mode Fly to SpaceDrag rerolls only SpaceDrag (changed: {Changed(was)})");
        was = Variants();
        ui.SelectMode(TeleportMode.Flight);
        ui.TrackWristLitForTest();
        Check(Changed(was) == "Flight", $"Mode SpaceDrag back to Fly rerolls only Fly (changed: {Changed(was)})");
        Check(LitPattern.Variant(LitPattern.DashboardScope, "Flight") == 0 && LitPattern.Variant(LitPattern.DashboardScope, "toggle:Boundaries") == 0, "Wrist rerolls leave the dashboard scope alone");

        // The wrist image key changes with every reroll: the panel and the sprite are drawn again together, even if the button went off and on between two draws.
        if (!ui.PanelStateNow.ShowDragGrids) { ui.Act(DashboardAction.ShowDragGrids); ui.TrackWristLitForTest(); }
        var keyBefore = ui.WristImageKeyForTest();
        Check(ui.WristImageKeyForTest().Equals(keyBefore), "The wrist image key is the same while nothing changes");
        ui.Act(DashboardAction.ShowDragGrids);
        ui.TrackWristLitForTest();
        ui.Act(DashboardAction.ShowDragGrids);
        ui.TrackWristLitForTest();
        Check(ui.PanelStateNow.ShowDragGrids && !ui.WristImageKeyForTest().Equals(keyBefore), "A button turned off and on again (same state as before) still changes the wrist image key");
        LitPattern.ResetVariants();
    }

    /// <summary>The tracker follows the active saved pattern and the layout too: with the same mode and toggles, another active pattern or a layout that adds the lit button still rerolls it.</summary>
    private static void LitRerollWristTracker()
    {
        LitPattern.ResetVariants();
        string scope = LitPattern.WristScope;
        string uiLibraryPath = Path.Combine(Path.GetTempPath(), $"ovr-reroll-test-{Guid.NewGuid():N}.json");
        try
        {
            var library = new PatternLibrary(uiLibraryPath);
            library.Save(1, new SavedPattern([new Vector3(1, 0, 2), new Vector3(3, 0, 4)], 100, "Pattern A"));
            library.Save(2, new SavedPattern([new Vector3(2, 0, 1), new Vector3(4, 0, 3)], 100, "Pattern B"));
            library.Read();
            string keyA = WristEntry.PatternKey(library.KeyOf(1)!), keyB = WristEntry.PatternKey(library.KeyOf(2)!);
            using var ui = new MainWindow(connectOnShow: false);
            ui.UsePatternLibrary(library);
            ui.SetWristGrid(4, 1, ["SpaceDrag", keyA, keyB, "toggle:Walls"]);
            ui.Act(DashboardAction.Custom);
            ui.Act(DashboardAction.PatternRow);
            string[] keys = ["SpaceDrag", keyA, keyB, "toggle:Walls"];
            string Changed(int[] was) => string.Join(",", keys.Where((k, i) => LitPattern.Variant(scope, k) != was[i]));
            int[] Variants() => [.. keys.Select(k => LitPattern.Variant(scope, k))];

            ui.TrackWristLitForTest();
            var was = Variants();
            ui.Act(DashboardAction.PatternRow + 1);
            ui.TrackWristLitForTest();
            Check(Changed(was) == keyB, $"Another saved pattern becoming active (same mode, same toggles) rerolls only its own button (changed: {Changed(was)})");
            was = Variants();
            ui.Act(DashboardAction.PatternRow);
            ui.TrackWristLitForTest();
            Check(Changed(was) == keyA, $"Back to the first saved pattern rerolls only that button (changed: {Changed(was)})");

            // A layout change that makes the active pattern's button appear (mode and toggles the same) rerolls it.
            ui.SetWristGrid(4, 1, ["SpaceDrag", "Flight", keyB, "toggle:Walls"]);
            ui.TrackWristLitForTest();
            was = Variants();
            ui.SetWristGrid(4, 1, ["SpaceDrag", keyA, keyB, "toggle:Walls"]);
            ui.TrackWristLitForTest();
            Check(Changed(was) == keyA, $"A layout that adds the active pattern's button rerolls it (changed: {Changed(was)})");
        }
        finally
        {
            File.Delete(uiLibraryPath);
            string folder = Path.ChangeExtension(uiLibraryPath, null);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            LitPattern.ResetVariants();
        }
    }

    private static void LitRerollWristImages()
    {
        LitPattern.ResetVariants();
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        int pad = WristMenu.OutlinePad;
        var layout = WristLayout.Create(["SpaceDrag", "Flight", "toggle:Walls", "toggle:IdleBobbing"], 4, 1);
        var on = new WristToggleState(WristToggleState.Bit(WristToggle.IdleBobbing), null);
        var panelBefore = WristMenu.Render(TeleportMode.Flight, layout, null, true, on, drawBackground: false);
        foreach (string key in new[] { "Flight", "toggle:IdleBobbing" })
        {
            LitPattern.Reroll(LitPattern.WristScope, key);
            LitPattern.Reroll(LitPattern.WristScope, key);
        }
        var panel = WristMenu.Render(TeleportMode.Flight, layout, null, true, on, drawBackground: false);
        Check(!panel.AsSpan().SequenceEqual(panelBefore), "The wrist panel draws another pattern after a reroll");
        bool allEqual = true;
        foreach (int slot in new[] { 1, 3 })
        {
            var sprite = WristMenu.RenderButton(TeleportMode.Flight, layout, slot, null, true, on);
            var size = WristMenu.ButtonTextureSize(layout, slot);
            var b = layout.Bounds(slot);
            for (int y = pad + 6; y < size.Height - pad - 6 && allEqual; y++)
                for (int x = pad + 6; x < size.Width - pad - 6; x++)
                {
                    int s = (y * size.Width + x) * 4, p = ((b.Y - pad + y) * layout.TextureWidth + b.X - pad + x) * 4;
                    for (int c = 0; c < 4; c++) if (Math.Abs(sprite[s + c] - panel[p + c]) > 1) { allEqual = false; break; }
                }
        }
        Check(allEqual, "After a reroll the pressed-button sprite of a lit wrist button (mode and toggle) still equals the button in the panel");
        // The info bar is not a button: it keeps its one pattern.
        int plain = LitPattern.Seed("wrist info bar");
        LitPattern.Reroll(LitPattern.WristScope, "wrist info bar");
        Check(LitPattern.Seed("wrist info bar") == plain, "The plain seed (the info bar's pattern) does not change with a reroll");
        LitPattern.ResetVariants();
    }

    private static void LitRerollLitKeys()
    {
        LitPattern.ResetVariants();
        var patterns = new[] { ("a.json", "Alpha") };
        string?[] slots = ["SpaceDrag", "Flight", "Teleport", WristEntry.PatternKey("a.json"), "toggle:Walls", "toggle:Boundaries", "toggle:IdleBobbing", null];
        var layout = WristLayout.Create(slots, 4, 2, patterns);
        int Bit(WristToggle t) => WristToggleState.Bit(t);
        var states = new (string Name, TeleportMode? Active, string? Pattern, WristToggleState Toggles)[]
        {
            ("nothing", null, null, default),
            ("mode", TeleportMode.Flight, null, new(0, null)),
            ("mode and toggles", TeleportMode.SpaceDrag, null, new(Bit(WristToggle.Walls) | Bit(WristToggle.Boundaries), null)),
            ("pattern", TeleportMode.Custom, "a.json", new(Bit(WristToggle.IdleBobbing), null)),
            ("unavailable toggle that is on", TeleportMode.Teleport, null, new(Bit(WristToggle.Walls) | Bit(WristToggle.Boundaries), null, Bit(WristToggle.Walls))),
            ("unavailable toggle that is off", null, null, new(Bit(WristToggle.IdleBobbing), null, Bit(WristToggle.Boundaries))),
            ("all toggles on, one unavailable", TeleportMode.Circle, null, new(Bit(WristToggle.Walls) | Bit(WristToggle.Boundaries) | Bit(WristToggle.IdleBobbing), "Remove walls", Bit(WristToggle.IdleBobbing)))
        };
        foreach (var (name, active, pattern, toggles) in states)
        {
            var keys = WristMenu.LitKeys(active, layout, pattern, toggles);
            using var cache = new WristPanelCache();
            WristMenu.Render(active, layout, pattern, true, toggles, cache: cache);
            var drawn = cache.Items.Select(item => item.Key).Order().ToList();
            var buffer = new int[WristLayout.MaxOutlines];
            var outlined = buffer.Take(WristMenu.SelectedSlots(buffer, active, layout, pattern, toggles)).Select(slot => layout.Entries[slot].Key).Order().ToList();
            Check(keys.Order().SequenceEqual(drawn), $"LitKeys is what Render draws lit ({name}): [{string.Join(", ", keys)}] against [{string.Join(", ", drawn)}]");
            Check(keys.Order().SequenceEqual(outlined), $"LitKeys is the selected slots ({name}): [{string.Join(", ", keys)}] against [{string.Join(", ", outlined)}]");
            Check(keys.Count > 0 == WristMenu.AnyLit(active, layout, pattern, toggles), $"LitKeys is empty exactly when AnyLit is false ({name})");
        }
        Check(WristMenu.LitKeys(TeleportMode.Custom, layout, "a.json", default).Contains(WristEntry.PatternKey("a.json")), "The active saved pattern's own button is a lit key");
        LitPattern.ResetVariants();
    }
}
