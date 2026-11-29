// Program: self-test checks for the wrist menu editor, layout, wide buttons and toggles.
using System.Numerics;

internal static partial class Program
{
    private static void WristEditorChecks(MainWindow ui)
    {
        // Wrist menu editor, driven like the VR laser: press, move, release (the desktop mouse takes the same path).
        // The editor checks below were written for the 4 x 2 grid with the modes in item order; the built-in default is 3 x 2 now.
        string?[] fourByTwo = [.. WristMenu.Items.Select(item => item.Mode.ToString()), null, null];
        ui.SetWristGrid(4, 2, fourByTwo.ToArray());
        ui.SelectMode(TeleportMode.Normal);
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
        Point ListRow(int index) => Middle(DashboardPanel.WristCard(index, 0));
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
            DashboardPanel.WristItemCount(editor0) == 5 + extra && extra == 1 && ui.WristLayoutNow.Entries.Count == 6,
            "The wrist menu editor opens on the default 4 x 2 grid with the six modes placed and the five toggles in the list");
        ui.PointerAt(ListRow(0), true);
        var pressedItem = ui.PanelStateNow.WristDrag;
        ui.PointerAt(ListRow(0) + new Size(2, 3), null);
        var tinyMove = ui.PanelStateNow.WristDrag;
        ui.PointerAt(CellMiddle(7), null);
        var dragging = ui.PanelStateNow.WristDrag;
        ui.PointerAt(CellMiddle(7), false);
        Check(pressedItem is { Key: "toggle:IdleBobbing", From: -1, Active: false } && tinyMove is { Active: false } && dragging is { Active: true, Key: "toggle:IdleBobbing" } &&
            ui.PanelStateNow.WristDrag is null && Slots()[7] == "toggle:IdleBobbing" && ui.WristLayoutNow.Entries.Count == 7 && DashboardPanel.WristItemCount(ui.PanelStateNow) == 4 + extra,
            "Dragging a listed item onto an empty cell places it there; a few pixels of movement is still a tap, and the drag shows while it moves");
        Drag(CellMiddle(0), CellMiddle(1));
        Check(Slots()[0] == "ControllerTurn" && Slots()[1] == "SpaceDrag" && ui.WristLayoutNow.Entries[0].Mode == TeleportMode.ControllerTurn,
            "Dragging a placed button onto another one swaps them");
        Drag(CellMiddle(7), ListRow(1));
        Check(Slots()[7] is null && ui.WristLayoutNow.Entries.Count == 6 && DashboardPanel.WristItemCount(ui.PanelStateNow) == 5 + extra,
            "Dragging a placed button back to the list takes it off the menu");
        Drag(CellMiddle(2), CellMiddle(7));
        Check(Slots()[2] is null && Slots()[7] == "Fly",
            "Dragging a placed button onto an empty cell moves it");
        Drag(CellMiddle(3), new Point(300, 650));
        Check(Slots()[3] is null && ui.WristLayoutNow.Entries.Count == 5,
            "Dropping a placed button anywhere off the grid takes it off the menu");
        Drag(ListRow(4), CellMiddle(4)); // the list now starts with the mode taken off the menu, so Place walls is the fifth row
        Check(Slots()[4] == "toggle:Walls" && DashboardPanel.WristItemCount(ui.PanelStateNow) == 6 + extra && ui.PanelStateNow.WristDrag is null &&
            DashboardPanel.WristPalette(ui.PanelStateNow).Any(e => e.Mode == TeleportMode.Circle && !e.IsToggle),
            "Dropping a listed item onto an occupied cell replaces it, and the replaced item goes back to the list");
        ui.PointerAt(ListRow(0), true);
        ui.PointerAt(ListRow(0), false);
        Check(Slots()[2] == "Normal" && Slots()[3] is null,
            "Tapping a listed item puts it in the first free cell");
        var before = Slots().ToArray();
        ui.PointerAt(CellMiddle(1), true);
        ui.PointerAt(CellMiddle(1), false);
        Check(Slots().SequenceEqual(before), "Tapping a placed button leaves the menu as it is");
        ui.PointerAt(CellMiddle(1), true);
        ui.PointerAt(new Point(300, 640), null);
        Check(ui.PanelStateNow.WristDrag is { Active: true, From: 1 } && DashboardPanel.WristDropCell(new PointF(300, 640), ui.PanelStateNow) == -1, "A picked-up button follows the pointer");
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
            ui.WristLayoutNow.Entries.Count <= 1 && DashboardPanel.WristItemCount(ui.PanelStateNow) >= 10 + extra && shownBefore > 1,
            "Shrinking the grid to 1 x 1 keeps only the first cell and puts the other items back in the list");
        for (int i = 0; i < 9; i++) { ui.Act(DashboardAction.WristColumnsUp); ui.Act(DashboardAction.WristRowsUp); }
        Check(ui.PanelStateNow is { WristColumns: 6, WristRows: 4 } && Slots().Length == 24 && ui.WristLayoutNow.TextureSize == new Size(1428, 582),
            "The grid stops at 6 columns and 4 rows");
        // An empty menu is allowed: nothing is placed, the wrist overlay stays hidden.
        for (int cell = 0; cell < 24; cell++)
            if (ui.WristSlotsNow[cell] is not null) Drag(CellMiddle(cell), ListRow(0));
        Check(ui.WristLayoutNow.Entries.Count == 0 && ui.WristLayoutNow.Items.Count == 0 && ui.WristLayoutNow.HitTest(new Vector2(.5f, .5f)) == -1 &&
            WristMenu.Render(TeleportMode.Normal, ui.WristLayoutNow).Length == 1428 * 582 * 4,
            "A menu with every cell empty has no buttons and renders without error (the overlay is hidden then)");
        ui.Act(DashboardAction.WristLayoutEdit);
        ui.Act(DashboardAction.WristPointedDown);
        ui.Act(DashboardAction.WristPointedDown);
        var pointedStepped = ui.PanelStateNow.WristMenuPointedVisibility;
        ui.Act(DashboardAction.WristResetSettings);
        ui.Act(DashboardAction.WristResetConfirm);
        Check(ui.PanelStateNow is { WristColumns: 3, WristRows: 2, WristMenuPointedVisibility: 100 } && pointedStepped == 90 && ui.WristSlotsNow.SequenceEqual(WristLayout.DefaultSlots()) && ui.WristLayoutNow.Key == WristLayout.All.Key,
            "Reset settings puts the grid size, the items and the visibility when pointed at back to the default menu");
        ui.SetWristGrid(4, 2, fourByTwo.ToArray());

        // Wide buttons, driven with the pointer: dropping on the line between two cells of a row spans both.
        ui.Act(DashboardAction.WristLayoutEdit);
        int dragged = Array.IndexOf(DashboardPanel.WristPalette(ui.PanelStateNow).Select(e => e.Key).ToArray(), "toggle:IdleBobbing");
        Drag(ListRow(dragged), EdgeAfter(6));
        var spanned = ui.WristLayoutNow;
        Check(Slots()[6] == "toggle:IdleBobbing" && Slots()[7] == WristLayout.SpanMarker && spanned.SpanOfSlot(spanned.Entries.Count - 1) == 2 &&
            spanned.Bounds(spanned.Entries.Count - 1).Width == 460,
            "Dragging a listed item onto the line between two cells makes a wide button there");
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
        Check(Slots()[1] == "toggle:IdleBobbing" && Slots()[0] == "SpaceDrag" && Slots()[6] == "ControllerTurn" && Slots()[7] is null && !Slots().Contains(WristLayout.SpanMarker),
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
        Check(WristLayout.Create(["Custom", "Fly"], 4, 2).Entries.Count == 1 && !WristLayout.Catalog(null).Any(e => e.Key == "Custom"),
            "The removed Custom wrist item is dropped from a saved layout");
        ui.Act(DashboardAction.WristResetSettings);
        ui.Act(DashboardAction.WristResetConfirm);
        ui.SetWristGrid(4, 2, fourByTwo.ToArray());

        // A saved pattern placed on the wrist menu drops out of it when the pattern is deleted.
        ui.Act(DashboardAction.WristLayoutEdit);
        string patternKey = ui.PanelStateNow.WristPatterns![0].Key;
        Drag(ListRow(5), CellMiddle(7));
        Check(Slots()[7] == WristEntry.PatternKey(patternKey) && ui.WristLayoutNow.Entries[^1].Pattern == patternKey,
            "A saved pattern can be dragged from the list onto the wrist menu");
        ui.Act(DashboardAction.Custom);
        ui.Act(DashboardAction.PatternRow);
        ui.Act(DashboardAction.DeletePattern);
        ui.Act(DashboardAction.ConfirmDelete);
        Check(Slots()[7] is null && ui.WristLayoutNow.Entries.All(entry => !entry.IsPattern),
            "Deleting a saved pattern takes its button off the wrist menu");

        // Global wrist toggles: each shows the current mode's value and sets every mode that has the option.
        {
        using var toggles = new MainWindow(connectOnShow: false);
        toggles.SelectMode(TeleportMode.Fly);
        toggles.Act(DashboardAction.IdleHoverBobbing); // Flight Mode only
        toggles.SelectMode(TeleportMode.SpaceDrag);
        bool spaceDragShows = toggles.WristToggleOn(WristToggle.IdleBobbing);
        toggles.SelectMode(TeleportMode.Normal);
        bool teleportShowsAny = toggles.WristToggleOn(WristToggle.IdleBobbing);
        toggles.Act(DashboardAction.WristBobbingAll);
        bool allOff = true;
        foreach (var m in new[] { TeleportMode.SpaceDrag, TeleportMode.ControllerTurn, TeleportMode.Fly })
        {
            toggles.SelectMode(m);
            allOff &= !toggles.WristToggleOn(WristToggle.IdleBobbing);
        }
        toggles.SelectMode(TeleportMode.SpaceDrag);
        toggles.Act(DashboardAction.WristBobbingAll); // shows off here, so everything goes on
        bool allOn = true;
        foreach (var m in new[] { TeleportMode.SpaceDrag, TeleportMode.ControllerTurn, TeleportMode.Fly, TeleportMode.Circle })
        {
            toggles.SelectMode(m);
            allOn &= toggles.WristToggleOn(WristToggle.IdleBobbing);
        }
        Check(!spaceDragShows && teleportShowsAny && allOff && allOn,
            "Idle bobbing shows the current mode's value (or any mode's when the mode lacks it) and a press sets every mode to the opposite");

        toggles.SelectMode(TeleportMode.ControllerTurn);
        toggles.Act(DashboardAction.Bounce);
        toggles.Act(DashboardAction.CeilingToggle); // 3D Space Drag only
        toggles.SelectMode(TeleportMode.SpaceDrag);
        bool dragShowsOff = !toggles.WristToggleOn(WristToggle.FloorBounce) && !toggles.WristToggleOn(WristToggle.CeilingBounce);
        toggles.SelectMode(TeleportMode.Fly);
        bool flyShowsAny = toggles.WristToggleOn(WristToggle.FloorBounce) && toggles.WristToggleOn(WristToggle.CeilingBounce);
        toggles.Act(DashboardAction.WristFloorBounceAll);
        toggles.Act(DashboardAction.WristCeilingBounceAll);
        toggles.SelectMode(TeleportMode.SpaceDrag);
        bool spaceDragOff = !toggles.WristToggleOn(WristToggle.FloorBounce) && !toggles.WristToggleOn(WristToggle.CeilingBounce);
        toggles.SelectMode(TeleportMode.ControllerTurn);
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
        Check(placing && stopped && gridsOn && gridsOff && placingLabel == "Cancel" && DashboardPanel.WallButtonText(false, 4) == "Remove walls" && DashboardPanel.WallButtonText(false, 0) == "Place walls",
            "Place walls and Show boundaries act like their buttons in the app; the walls item reads Place walls, Cancel while placing and Remove walls with four walls");
        var offState = new WristToggleState(0, "Place walls");
        Check(toggles.WristToggles() == default && offState != new WristToggleState(WristToggleState.Bit(WristToggle.IdleBobbing), "Place walls") &&
            offState != new WristToggleState(0, "Remove walls") && new WristToggleState(5, "Place walls") == new WristToggleState(5, "Place walls"),
            "The wrist panel's toggle state is a value that only differs when a toggle or the walls label does, and is empty while no toggle is on the menu");
        }

    }
}
