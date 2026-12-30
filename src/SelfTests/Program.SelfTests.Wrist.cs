// Program: self-test checks for the wrist menu editor, layout, wide buttons and toggles.
using System.Numerics;

internal static partial class Program
{
    /// <summary>Transparency when pointed at: limit by Transparency, stepper, reset paths, row text, blend and opacity.</summary>
    private static void PointedTransparencyChecks(MainWindow ui)
    {
        int Pointed() => ui.PanelStateNow.WristMenuPointedTransparency;
        int Normal() => ui.PanelStateNow.WristMenuTransparency;
        ui.Act(DashboardAction.WristResetSettings);
        ui.Act(DashboardAction.WristResetConfirm);
        for (int i = 0; i < 40; i++) ui.Act(DashboardAction.WristPointedUp);
        Check(Normal() == 50 && Pointed() == 50, "The transparency when pointed at stops at the Transparency value");
        ui.Act(DashboardAction.WristTransparencyDown);
        Check(Normal() == 45 && Pointed() == 45, "Stepping Transparency down pushes the pointed value down with it");
        ui.Act(DashboardAction.WristTransparencyUp);
        ui.Act(DashboardAction.WristTransparencyUp);
        Check(Normal() == 55 && Pointed() == 45, "Stepping Transparency up leaves the pointed value");
        ui.ResetStepper(DashboardAction.WristTransparencyDown);
        Check(Normal() == 50 && Pointed() == 45, "Triple-press reset of Transparency keeps the rule (pointed 45 <= 50)");
        for (int i = 0; i < 30; i++) ui.Act(DashboardAction.WristTransparencyDown);
        Check(Normal() == 0 && Pointed() == 0, "Transparency 0 leaves only 0 as the pointed value");
        ui.Act(DashboardAction.WristPointedUp);
        Check(Pointed() == 0, "The pointed stepper cannot go above Transparency 0");
        for (int i = 0; i < 30; i++) ui.Act(DashboardAction.WristTransparencyUp);
        for (int i = 0; i < 30; i++) ui.Act(DashboardAction.WristPointedUp);
        ui.HoldStepper(DashboardAction.WristPointedDown);
        ui.ReleaseStepper();
        int heldOnce = Pointed();
        ui.ResetStepper(DashboardAction.WristPointedDown);
        Check(Normal() == WristMenu.MaxTransparency && heldOnce == WristMenu.MaxTransparency - 5 && Pointed() == WristMenu.DefaultPointedTransparency, "Hold step and triple-press reset of the pointed stepper work inside the limit");
        ui.Act(DashboardAction.WristPointedUp);
        ui.Act(DashboardAction.WristResetSettings);
        ui.Act(DashboardAction.WristResetConfirm);
        Check(Normal() == 50 && Pointed() == 10, "Reset settings gives Transparency 50 and pointed 10");

        // Row text: the long label, always a percent, never "Off".
        var state = ui.PanelStateNow with { SettingsOpen = true, WristSettingsOpen = true, WristMenu = WristMenuHand.Left, WristMenuTransparency = 40 };
        foreach (int value in new[] { 0, 20, 40 })
        {
            var row = DashboardPanel.WristSettingsRows(state with { WristMenuPointedTransparency = value }).Single(r => r.Action == DashboardAction.WristPointedDown);
            Check(row.Label == "Transparency when pointed at" && row.Value == $"{value}%" && row.AtMin == (value == 0) && row.AtMax == (value == 40),
                $"Pointed row shows \"{value}%\" with the right at-min / at-max state");
        }

        // Blend: 250 ms, steady, exact ends, both directions.
        const float frame = .011f;
        foreach (bool up in new[] { true, false })
        {
            float blend = up ? 0 : 1, previous = blend, elapsed = 0;
            bool steady = true;
            while (elapsed < WristMenu.PointedFadeMs / 1000f - 1e-4f)
            {
                blend = WristMenu.StepPointedBlend(blend, up, frame);
                elapsed += frame;
                steady &= up ? blend > previous : blend < previous;
                previous = blend;
            }
            blend = WristMenu.StepPointedBlend(blend, up, frame);
            Check(steady && blend == (up ? 1f : 0f) && WristMenu.StepPointedBlend(blend, up, frame) == blend,
                $"The pointed blend {(up ? "rises" : "falls")} steadily and lands exactly on {(up ? 1 : 0)} after 250 ms");
        }
        Check(WristMenu.PointedFadeMs == 250 && Math.Abs(WristMenu.StepPointedBlend(0, true, .125f) - .5f) < 1e-6f && WristMenu.StepPointedBlend(.3f, true, 5) == 1f && WristMenu.StepPointedBlend(.3f, false, 5) == 0f,
            "The pointed blend moves 1 per 0.25 s and never overshoots");
        Check(Math.Abs(WristMenu.BaseOpacity(40, 10, 0) - .6f) < 1e-6f && Math.Abs(WristMenu.BaseOpacity(40, 10, .5f) - .75f) < 1e-6f &&
            Math.Abs(WristMenu.BaseOpacity(40, 10, 1) - .9f) < 1e-6f && Math.Abs(WristMenu.BaseOpacity(40, 0, 1) - 1) < 1e-6f,
            "Menu opacity is the mix of the normal and the pointed-at opacity by the blend");
    }

    private static void WristEditorChecks(MainWindow ui)
    {
        // Wrist menu editor, driven like the VR laser: press, move, release (the desktop mouse takes the same path).
        // The editor checks below were written for the 4 x 2 grid with the modes in item order; the built-in default is 3 x 3 now.
        string?[] fourByTwo = [.. WristMenu.Items.Select(item => item.Mode.ToString()), null, null];
        ui.SetWristGrid(4, 2, fourByTwo.ToArray());
        ui.SelectMode(TeleportMode.Teleport);
        ui.Act(DashboardAction.Settings);
        ui.Act(DashboardAction.WristSettings);
        ui.Act(DashboardAction.WristLayoutEdit);
        static Point Middle(Rectangle r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);
        Point CellMiddle(int cell) => Middle(DashboardPanel.WristPictureCell(cell, ui.PanelStateNow.WristColumns, ui.PanelStateNow.WristRows));
        // The line between a cell and the one to its right.
        Point EdgeAfter(int cell)
        {
            var a = DashboardPanel.WristPictureCell(cell, ui.PanelStateNow.WristColumns, ui.PanelStateNow.WristRows);
            var b = DashboardPanel.WristPictureCell(cell + 1, ui.PanelStateNow.WristColumns, ui.PanelStateNow.WristRows);
            return new((a.Right + b.Left) / 2, a.Y + a.Height / 2);
        }
        Point ListRow(int index)
        {
            var places = DashboardPanel.WristEditorGeometryFor(ui.PanelStateNow);
            return Middle(Rectangle.Intersect(places.Card(index, 0), places.ListArea)); // the visible part of the card
        }
        // A point of the Menu card under the picture: on the page, but off the grid.
        Point OffGrid() => new(300, DashboardPanel.WristPicture(ui.PanelStateNow.WristColumns, ui.PanelStateNow.WristRows).Bottom + 10);
        void Drag(Point from, Point to)
        {
            ui.PointerAt(from, true);
            ui.PointerAt(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2), null);
            ui.PointerAt(to, null);
            ui.PointerAt(to, false);
        }
        string?[] Slots() => ui.WristSlotsNow;
        var editor0 = ui.PanelStateNow;
        int extra = editor0.WristPatterns!.Length; // the saved test pattern is in the list too
        Check(editor0 is { WristSettingsOpen: true, WristLayoutOpen: true, WristColumns: 4, WristRows: 2, WristDrag: null } && Slots().Length == 8 && Slots()[0] == "SpaceDrag" && Slots()[7] is null &&
            DashboardPanel.WristItemCount(editor0) == 19 + extra && extra == 1 && ui.WristLayoutNow.Entries.Count == 6,
            "The wrist menu editor opens on the default 4 x 2 grid with the six modes placed and the nineteen toggles in the list");
        ui.PointerAt(ListRow(0), true);
        var pressedItem = ui.PanelStateNow.WristDrag;
        ui.PointerAt(ListRow(0) + new Size(2, 3), null);
        var tinyMove = ui.PanelStateNow.WristDrag;
        ui.PointerAt(CellMiddle(7), null);
        var dragging = ui.PanelStateNow.WristDrag;
        ui.PointerAt(CellMiddle(7), false);
        Check(pressedItem is { Key: "toggle:IdleBobbing", From: -1, Active: false } && tinyMove is { Active: false } && dragging is { Active: true, Key: "toggle:IdleBobbing" } &&
            ui.PanelStateNow.WristDrag is null && Slots()[7] == "toggle:IdleBobbing" && ui.WristLayoutNow.Entries.Count == 7 && DashboardPanel.WristItemCount(ui.PanelStateNow) == 18 + extra,
            "Dragging a listed item onto an empty cell places it there; a few pixels of movement is still a tap, and the drag shows while it moves");
        Drag(CellMiddle(0), CellMiddle(1));
        Check(Slots()[0] == "SpaceDrag3D" && Slots()[1] == "SpaceDrag" && ui.WristLayoutNow.Entries[0].Mode == TeleportMode.SpaceDrag3D,
            "Dragging a placed button onto another one swaps them");
        Drag(CellMiddle(7), ListRow(1));
        Check(Slots()[7] is null && ui.WristLayoutNow.Entries.Count == 6 && DashboardPanel.WristItemCount(ui.PanelStateNow) == 19 + extra,
            "Dragging a placed button back to the list takes it off the menu");
        Drag(CellMiddle(2), CellMiddle(7));
        Check(Slots()[2] is null && Slots()[7] == "Flight",
            "Dragging a placed button onto an empty cell moves it");
        Drag(CellMiddle(3), OffGrid());
        Check(Slots()[3] is null && ui.WristLayoutNow.Entries.Count == 5,
            "Dropping a placed button anywhere off the grid takes it off the menu");
        Drag(ListRow(4), CellMiddle(4)); // the list now starts with the mode taken off the menu, so Place walls is the fifth row
        Check(Slots()[4] == "toggle:Walls" && DashboardPanel.WristItemCount(ui.PanelStateNow) == 20 + extra && ui.PanelStateNow.WristDrag is null &&
            DashboardPanel.WristPalette(ui.PanelStateNow).Any(e => e.Mode == TeleportMode.Circle && !e.IsToggle),
            "Dropping a listed item onto an occupied cell replaces it, and the replaced item goes back to the list");
        ui.PointerAt(ListRow(0), true);
        ui.PointerAt(ListRow(0), false);
        Check(Slots()[2] == "Teleport" && Slots()[3] is null,
            "Tapping a listed item puts it in the first free cell");
        var before = Slots().ToArray();
        ui.PointerAt(CellMiddle(1), true);
        ui.PointerAt(CellMiddle(1), false);
        Check(Slots().SequenceEqual(before), "Tapping a placed button leaves the menu as it is");
        ui.PointerAt(CellMiddle(1), true);
        var offGrid = OffGrid();
        ui.PointerAt(offGrid, null);
        Check(ui.PanelStateNow.WristDrag is { Active: true, From: 1 } && DashboardPanel.WristDropCell(offGrid, ui.PanelStateNow) == -1, "A picked-up button follows the pointer");
        ui.Act(DashboardAction.WristLayoutEdit);
        Check(ui.PanelStateNow.WristDrag is null && Slots().SequenceEqual(before), "Closing the editor drops a drag without changing the menu");
        ui.Act(DashboardAction.WristLayoutEdit);
        // Grid size: more columns or rows grow the texture (the overlay grows with it); smaller ones send the items in removed cells back to the list.
        var size4x2 = ui.WristLayoutNow.TextureSize;
        ui.Act(DashboardAction.WristColumnsUp);
        ui.Act(DashboardAction.WristRowsUp);
        var grown = ui.PanelStateNow;
        var size5x3 = ui.WristLayoutNow.TextureSize;
        Check(grown is { WristColumns: 5, WristRows: 3 } && Slots().Length == 15 && size5x3.Width > size4x2.Width && size5x3.Height > size4x2.Height &&
            ui.WristLayoutNow.Entries.Count == before.Count(key => key is not null),
            "More columns and rows make the wrist menu texture bigger and keep every item in its cell");
        int shownBefore = ui.WristLayoutNow.Entries.Count;
        for (int i = 0; i < 8; i++) ui.Act(DashboardAction.WristColumnsDown);
        for (int i = 0; i < 8; i++) ui.Act(DashboardAction.WristRowsDown);
        Check(ui.PanelStateNow is { WristColumns: 1, WristRows: 1 } && Slots().Length == 1 && ui.WristLayoutNow.TextureSize == new Size(253, 159) &&
            ui.WristLayoutNow.Entries.Count <= 1 && DashboardPanel.WristItemCount(ui.PanelStateNow) >= 15 + extra && shownBefore > 1,
            "Shrinking the grid to 1 x 1 keeps only the first cell and puts the other items back in the list");
        for (int i = 0; i < 12; i++) { ui.Act(DashboardAction.WristColumnsUp); ui.Act(DashboardAction.WristRowsUp); }
        Check(ui.PanelStateNow is { WristColumns: 10, WristRows: 10 } && Slots().Length == 100 && ui.WristLayoutNow.TextureSize == new Size(2368, 1428),
            "The grid stops at 10 columns and 10 rows");
        // An empty menu is allowed: nothing is placed, the wrist overlay stays hidden.
        for (int cell = 0; cell < 100; cell++)
            if (ui.WristSlotsNow[cell] is not null) Drag(CellMiddle(cell), ListRow(0));
        Check(ui.WristLayoutNow.Entries.Count == 0 && ui.WristLayoutNow.Items.Count == 0 && ui.WristLayoutNow.HitTest(new Vector2(.5f, .5f)) == -1 &&
            WristMenu.Render(TeleportMode.Teleport, ui.WristLayoutNow).Length == ui.WristLayoutNow.UploadSize.Width * ui.WristLayoutNow.UploadSize.Height * 4,
            "A menu with every cell empty has no buttons and renders without error (the overlay is hidden then)");
        ui.Act(DashboardAction.WristLayoutEdit);
        for (int i = 0; i < 12; i++) ui.Act(DashboardAction.WristPointedDown); // start from 0 (the default is 10)
        ui.Act(DashboardAction.WristPointedUp);
        ui.Act(DashboardAction.WristPointedUp);
        var pointedStepped = ui.PanelStateNow.WristMenuPointedTransparency;
        ui.Act(DashboardAction.WristResetSettings);
        ui.Act(DashboardAction.WristResetConfirm);
        Check(ui.PanelStateNow is { WristColumns: 3, WristRows: 3, WristMenuPointedTransparency: 10 } && pointedStepped == 2 && ui.WristSlotsNow.SequenceEqual(WristLayout.DefaultSlots()) && ui.WristLayoutNow.Key == WristLayout.Default.Key,
            "Reset settings puts the grid size, the items and the transparency when pointed at back to the default menu");
        ui.SetWristGrid(4, 2, fourByTwo.ToArray());
        PointedTransparencyChecks(ui);
        ui.SetWristGrid(4, 2, fourByTwo.ToArray());

        // Wide buttons, driven with the pointer: dropping on the line between two cells of a row spans both.
        ui.Act(DashboardAction.WristLayoutEdit);
        int dragged = Array.IndexOf(DashboardPanel.WristPalette(ui.PanelStateNow).Select(e => e.Key).ToArray(), "toggle:IdleBobbing");
        Drag(ListRow(dragged), EdgeAfter(6));
        var spanned = ui.WristLayoutNow;
        Check(Slots()[6] == "toggle:IdleBobbing" && Slots()[7] == WristLayout.SpanMarker && spanned.SpanOfSlot(spanned.Entries.Count - 1) == 2 &&
            spanned.Bounds(spanned.Entries.Count - 1).Width == 460,
            "Dragging a listed item onto the line between two cells makes a wide button there");
        var itemTexts = new List<(string Value, int Size)>();
        DashboardPanel.TextLog = itemTexts;
        try { using var settingsPanel = new DashboardPanel(); settingsPanel.Render(ui.PanelStateNow with { WristLayoutOpen = false }); }
        finally { DashboardPanel.TextLog = null; }
        Check(itemTexts.Any(t => t.Value == $"{spanned.Entries.Count} items on a 4 x 2 grid"),
            $"The wrist settings page counts a wide button once ({spanned.Entries.Count} items): " + string.Join("; ", itemTexts.Where(t => t.Value.Contains("items on")).Select(t => t.Value)));
        ui.PointerAt(ListRow(0), true);
        ui.PointerAt(ListRow(0) + new Size(40, 40), null);
        var hoverEdge = EdgeAfter(4);
        ui.PointerAt(hoverEdge, null);
        var wideTarget = DashboardPanel.WristDropAt(hoverEdge, ui.PanelStateNow);
        var nearEdge = DashboardPanel.WristDropAt(new PointF(hoverEdge.X + DashboardPanel.WristPictureCell(4, 4, 2).Width * .18f, hoverEdge.Y), ui.PanelStateNow);
        var farFromEdge = DashboardPanel.WristDropAt(new PointF(hoverEdge.X + DashboardPanel.WristPictureCell(4, 4, 2).Width * .3f, hoverEdge.Y), ui.PanelStateNow);
        var lastCell = DashboardPanel.WristPictureCell(7, 4, 2);
        var lastColumnEdge = DashboardPanel.WristDropAt(new PointF(lastCell.Right + 1, lastCell.Y + lastCell.Height / 2), ui.PanelStateNow);
        ui.PointerAt(new Point(300, 660), null);
        ui.PointerAt(new Point(300, 660), false);
        Check(wideTarget == new WristDropTarget(4, true) && nearEdge == new WristDropTarget(4, true) && farFromEdge == new WristDropTarget(5, false) && lastColumnEdge == new WristDropTarget(7, false) &&
            Slots()[4] == "Circle" && Slots()[5] == "Sweep" && ui.PanelStateNow.WristDrag is null,
            "A drag over the line between two cells (within a fifth of a cell either side) targets both; elsewhere in a cell it targets that cell, and nothing spans past the row end");
        Drag(CellMiddle(6), CellMiddle(1));
        Check(Slots()[1] == "toggle:IdleBobbing" && Slots()[0] == "SpaceDrag" && Slots()[6] == "SpaceDrag3D" && Slots()[7] is null && !Slots().Contains(WristLayout.SpanMarker),
            "Dragging a wide button onto the middle of one cell makes it a single cell again and swaps what was there into the cell it left");
        string?[] wideBefore = Slots().ToArray();
        Drag(CellMiddle(0), EdgeAfter(2));
        Check(Slots()[2] == "SpaceDrag" && Slots()[3] == WristLayout.SpanMarker && Slots()[0] is not null && ui.WristLayoutNow.Entries.Count(e => e.Key == "SpaceDrag") == 1,
            "Dragging a placed button onto the line between two cells makes it wide and swaps the displaced one into the cell it left");
        ui.Act(DashboardAction.WristColumnsDown);
        Check(ui.PanelStateNow.WristColumns == 3 && Slots().Length == 6 && !Slots().Contains(WristLayout.SpanMarker) && Slots()[2] == "SpaceDrag" && Enumerable.Range(0, ui.WristLayoutNow.Entries.Count).All(i => ui.WristLayoutNow.SpanOfSlot(i) == 1),
            "Taking a column away that cuts a wide button leaves a normal button");
        ui.Act(DashboardAction.WristColumnsUp);
        Drag(CellMiddle(2), EdgeAfter(2));
        Check(Slots()[2] == "SpaceDrag" && Slots()[3] == WristLayout.SpanMarker && ui.WristLayoutNow.Bounds(ui.WristLayoutNow.Entries.ToList().FindIndex(e => e.Key == "SpaceDrag")).Width == 460,
            "A wide button can be dragged onto its own line to stay wide");
        ui.Act(DashboardAction.WristLayoutEdit);
        ui.Act(DashboardAction.WristResetSettings);
        ui.Act(DashboardAction.WristResetConfirm);
        Check(ui.WristSlotsNow.SequenceEqual(WristLayout.DefaultSlots()), "Reset settings takes the wide buttons off the menu again");
        ui.SetWristGrid(4, 2, fourByTwo.ToArray());

        // Cancel in the editor brings back the layout from when it opened, and a saved "Custom" item (removed from the catalog) loads as an empty cell.
        ui.Act(DashboardAction.WristLayoutEdit);
        var snapshotSlots = Slots().ToArray();
        ui.Act(DashboardAction.WristColumnsUp);
        Drag(CellMiddle(0), ListRow(0));
        bool changedInEditor = !Slots().SequenceEqual(snapshotSlots) && ui.PanelStateNow.WristColumns == 5;
        ui.Act(DashboardAction.WristLayoutCancel);
        Check(changedInEditor && !ui.PanelStateNow.WristLayoutOpen && ui.PanelStateNow is { WristColumns: 4, WristRows: 2 } && Slots().SequenceEqual(snapshotSlots) && ui.WristLayoutNow.Entries.Count == 6,
            "Cancel in the wrist layout editor restores the grid size and items from when it opened and closes it");
        ui.Act(DashboardAction.WristLayoutEdit);
        ui.Act(DashboardAction.WristColumnsUp);
        ui.Act(DashboardAction.WristLayoutEdit);
        Check(!ui.PanelStateNow.WristLayoutOpen && ui.PanelStateNow.WristColumns == 5, "Save in the wrist layout editor keeps the changes");
        ui.Act(DashboardAction.WristLayoutEdit);
        ui.Act(DashboardAction.WristColumnsDown);
        ui.Act(DashboardAction.WristLayoutEdit);
        Check(WristLayout.Create(["Custom", "Flight"], 4, 2).Entries.Count == 1 && !WristLayout.Catalog(null).Any(e => e.Key == "Custom"),
            "The removed Custom wrist item is dropped from a saved layout");
        ui.Act(DashboardAction.WristResetSettings);
        ui.Act(DashboardAction.WristResetConfirm);

        // The window scrolls by the grid's own list: its thumb stops at the end of the two-column list on a 3 x 3 grid too.
        ui.SetWristGrid(3, 3, new string?[9]);
        ui.Act(DashboardAction.WristLayoutEdit);
        var scrollPlaces = DashboardPanel.WristEditorGeometryFor(ui.PanelStateNow);
        int listed = DashboardPanel.WristItemCount(ui.PanelStateNow), scrollMax = scrollPlaces.ScrollMax(listed);
        var thumb = Middle(scrollPlaces.ScrollThumb(0, listed));
        Drag(thumb, new Point(thumb.X, scrollPlaces.ScrollTrack.Bottom + 50));
        Check(scrollPlaces.ListColumns == 2 && scrollMax > 0 && ui.PanelStateNow.WristScroll == scrollMax,
            $"Dragging the list's scroll thumb to the bottom on a 3 x 3 grid stops at the end of its two-column list ({ui.PanelStateNow.WristScroll} of {scrollMax} px)");
        ui.Act(DashboardAction.WristLayoutEdit);
        ui.SetWristGrid(4, 2, fourByTwo.ToArray());

        // A saved pattern placed on the wrist menu drops out of it when the pattern is deleted.
        ui.SetWristGrid(10, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:IdleBobbing", "toggle:FloorBounce", "toggle:CeilingBounce", "toggle:SmoothReset", "toggle:Walls", "toggle:Boundaries", "toggle:Australian", "toggle:Spiderman", "toggle:DirectWalk", "toggle:RubberBand", "toggle:Freeze", "toggle:Swing", null, null]); // twelve toggles on the menu, so the pattern card is within the visible part of the list
        ui.Act(DashboardAction.WristLayoutEdit);
        string patternKey = ui.PanelStateNow.WristPatterns![0].Key;
        Drag(ListRow(DashboardPanel.WristPalette(ui.PanelStateNow).ToList().FindIndex(e => e.Pattern == patternKey)), CellMiddle(18)); // the pattern card comes after the toggles
        Check(Slots()[18] == WristEntry.PatternKey(patternKey) && ui.WristLayoutNow.Entries[^1].Pattern == patternKey,
            "A saved pattern can be dragged from the list onto the wrist menu");
        ui.Act(DashboardAction.Custom);
        ui.Act(DashboardAction.PatternRow);
        ui.Act(DashboardAction.DeletePattern);
        ui.Act(DashboardAction.ConfirmDelete);
        Check(Slots()[18] is null && ui.WristLayoutNow.Entries.All(entry => !entry.IsPattern),
            "Deleting a saved pattern takes its button off the wrist menu");
        ui.SetWristGrid(4, 2, fourByTwo.ToArray());

        // Global wrist toggles: each shows the current mode's value and sets every mode that has the option.
        {
        using var toggles = new MainWindow(connectOnShow: false);
        bool startsOff = !toggles.WristToggleOn(WristToggle.IdleBobbing);
        toggles.Act(DashboardAction.IdleHoverBobbing); // global: on in every mode
        bool allOn = true;
        foreach (var m in new[] { TeleportMode.SpaceDrag, TeleportMode.SpaceDrag3D, TeleportMode.Flight, TeleportMode.Circle })
        {
            toggles.SelectMode(m);
            allOn &= toggles.WristToggleOn(WristToggle.IdleBobbing);
        }
        toggles.Act(DashboardAction.WristBobbingAll);
        bool allOff = true;
        foreach (var m in new[] { TeleportMode.SpaceDrag, TeleportMode.SpaceDrag3D, TeleportMode.Flight, TeleportMode.Teleport })
        {
            toggles.SelectMode(m);
            allOff &= !toggles.WristToggleOn(WristToggle.IdleBobbing);
        }
        toggles.Act(DashboardAction.WristBobbingAll);
        Check(startsOff && allOn && allOff && toggles.WristToggleOn(WristToggle.IdleBobbing),
            "Idle bobbing is one global switch: every mode shows the same value and a press flips it for all");

        toggles.SelectMode(TeleportMode.SpaceDrag3D);
        toggles.Act(DashboardAction.Bounce);
        toggles.Act(DashboardAction.CeilingToggle); // 3D Space Drag only
        toggles.SelectMode(TeleportMode.SpaceDrag);
        bool dragShowsOff = !toggles.WristToggleOn(WristToggle.FloorBounce) && !toggles.WristToggleOn(WristToggle.CeilingBounce);
        toggles.SelectMode(TeleportMode.Flight);
        bool flyShowsAny = toggles.WristToggleOn(WristToggle.FloorBounce) && toggles.WristToggleOn(WristToggle.CeilingBounce);
        toggles.Act(DashboardAction.WristFloorBounceAll);
        toggles.Act(DashboardAction.WristCeilingBounceAll);
        toggles.SelectMode(TeleportMode.SpaceDrag);
        bool spaceDragOff = !toggles.WristToggleOn(WristToggle.FloorBounce) && !toggles.WristToggleOn(WristToggle.CeilingBounce);
        toggles.SelectMode(TeleportMode.SpaceDrag3D);
        bool turnOff = !toggles.WristToggleOn(WristToggle.FloorBounce) && !toggles.WristToggleOn(WristToggle.CeilingBounce);
        toggles.Act(DashboardAction.WristFloorBounceAll);
        toggles.Act(DashboardAction.WristCeilingBounceAll);
        toggles.SelectMode(TeleportMode.SpaceDrag);
        bool bothOn = toggles.WristToggleOn(WristToggle.FloorBounce) && toggles.WristToggleOn(WristToggle.CeilingBounce) &&
            toggles.PanelStateNow.Bounce && toggles.PanelStateNow.Ceiling;
        Check(dragShowsOff && flyShowsAny && spaceDragOff && turnOff && bothOn,
            "Floor and ceiling bounce are global: the shown state is the current mode's, a press sets the Space Drag and 3D Space Drag values together");

        // Place walls and boundaries do what the app's buttons do; the panel image only changes when a toggle's state does.
        toggles.SelectMode(TeleportMode.SpaceDrag);
        var walls = WristEntry.ForToggle(3);
        var boundaries = WristEntry.ForToggle(4);
        toggles.ActivateWrist(walls);
        bool placing = toggles.PanelStateNow.PlacingWalls && toggles.WristToggleOn(WristToggle.Walls);
        string placingLabel = DashboardPanel.WallButtonText(toggles.PanelStateNow.PlacingWalls, toggles.PanelStateNow.WallCount);
        toggles.ActivateWrist(walls);
        bool stopped = !toggles.PanelStateNow.PlacingWalls && !toggles.WristToggleOn(WristToggle.Walls);
        toggles.ActivateWrist(boundaries);
        bool gridsOn = toggles.PanelStateNow.ShowDragGrids && toggles.WristToggleOn(WristToggle.Boundaries);
        toggles.ActivateWrist(boundaries);
        bool gridsOff = !toggles.PanelStateNow.ShowDragGrids && !toggles.WristToggleOn(WristToggle.Boundaries);
        Check(placing && stopped && gridsOn && gridsOff && placingLabel == "Cancel" && DashboardPanel.WallButtonText(false, 4) == "Edit walls" && DashboardPanel.WallButtonText(false, 4, editBlocked: true) == "Remove walls" && DashboardPanel.WallButtonText(false, 0) == "Place walls",
            "Place walls and Show boundaries act like their buttons in the app; the walls item reads Place walls, Cancel while placing and Edit walls with four walls");
        var offState = new WristToggleState(0, "Place walls");
        bool defaultHasToggles = toggles.WristToggles() != default;
        toggles.SetWristGrid(3, 2, ["SpaceDrag", "SpaceDrag3D", "Flight", "Circle", "Sweep", "Teleport"]);
        Check(defaultHasToggles && toggles.WristToggles() == default && offState != new WristToggleState(WristToggleState.Bit(WristToggle.IdleBobbing), "Place walls") &&
            offState != new WristToggleState(0, "Remove walls") && new WristToggleState(5, "Place walls") == new WristToggleState(5, "Place walls"),
            "The wrist panel's toggle state is a value that only differs when a toggle or the walls label does, and is empty while no toggle is on the menu");

        // A saved pattern chosen on the wrist (not through HandleAction) changes the mode: a settings save is scheduled, as for the dashboard sidebar.
        string patternPath = Path.Combine(Path.GetTempPath(), $"ovr-wrist-save-{Guid.NewGuid():N}.json");
        try
        {
            var library = new PatternLibrary(patternPath);
            library.Save(1, new SavedPattern([new Vector3(1, 0, 2), new Vector3(3, 0, 4)], 100, "Pattern A"));
            library.Read();
            using var saving = new MainWindow(connectOnShow: false);
            saving.UsePatternLibrary(library);
            saving.UseSettingsFileForTest(new SettingsFile(patternPath + ".settings"));
            saving.SelectMode(TeleportMode.Flight);
            saving.ClearSaveScheduleForTest();
            saving.ActivateWrist(WristEntry.ForPattern(library.KeyOf(1)!, "Pattern A"));
            bool opened = saving.PanelStateNow.Mode == TeleportMode.Custom && saving.SaveScheduledNow;
            saving.ClearSaveScheduleForTest();
            saving.ActivateWrist(WristEntry.ForPattern(library.KeyOf(1)!, "Pattern A"));
            Check(opened && !saving.SaveScheduledNow, "Opening a saved pattern from the wrist menu schedules a settings save when the mode changed, and none when nothing changed");
        }
        finally
        {
            File.Delete(patternPath);
            string patternFolder = Path.ChangeExtension(patternPath, null);
            if (Directory.Exists(patternFolder)) Directory.Delete(patternFolder, true);
        }
        }

    }
}
