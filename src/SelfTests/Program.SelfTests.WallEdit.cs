// Program: self-test checks for wall editing: Boost undo while placing, the five states of the walls button on every page and the wrist, Edit walls mode (pointing, removing, adding, Reset), the gimmick and Spiderman rules, the header's Boost line.
using System.Numerics;

internal static partial class Program
{
    private const string WallEditStatus = "Edit walls: Boost removes the wall you point at. Action on the floor adds one. Reset ends.";

    private static void TestWallEdit()
    {
        DragWall[] room =
        [
            new(new(0, 4, -2), new(0, 0, 1)), new(new(2, 4, 0), new(-1, 0, 0)), new(new(0, 4, 2), new(0, 0, -1)), new(new(-2, 4, 0), new(1, 0, 0))
        ];
        Vector3 hand = new(0, 1.2f, 0);
        Vector3 toWall0 = -Vector3.UnitZ, toWall1 = Vector3.UnitX, toWall3 = -Vector3.UnitX;
        string[] wristSlots = [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:Walls", "toggle:Spiderman"];
        MainWindow NewWindow(DragWall[]? walls = null)
        {
            var window = new MainWindow(connectOnShow: false);
            window.AssumeDriverReady(true);
            window.SelectMode(TeleportMode.SpaceDrag);
            window.SetWristGrid(4, 2, wristSlots);
            window.SetWalls(walls ?? []);
            return window;
        }
        bool SameWalls(MainWindow window, params DragWall[] expected)
        {
            var saved = SavedWall.ToWalls(window.SettingsNow.Walls);
            return saved.Count == expected.Length && saved.Zip(expected).All(pair => Vector3.Distance(pair.First.Center, pair.Second.Center) < 1e-4f && Vector3.Distance(pair.First.Normal, pair.Second.Normal) < 1e-4f);
        }
        // Boost press as the placing tick takes it: not held, then held.
        void Press(MainWindow window, Vector3? start, Vector3? direction)
        {
            window.WallBoostForTest(false, start, direction);
            window.WallBoostForTest(true, start, direction);
        }

        // (1) Undo while placing: Boost removes the wall placed last, placing goes on, the saved list follows; a Boost held from before placing is not a press.
        using var u = NewWindow();
        u.Act(DashboardAction.DragWalls);
        u.WallPlaceForTest(room[0]);
        u.WallPlaceForTest(room[1]);
        u.WallBoostIdleForTest();
        u.WallBoostForTest(true, null, null); // already held when placing started
        u.WallBoostForTest(true, null, null);
        bool heldBefore = u.PanelStateNow.WallCount == 2 && u.PanelStateNow.Status == "Wall 2 of 4 placed.";
        u.WallBoostForTest(false, null, null);
        u.WallBoostForTest(true, null, null);
        bool undone = u.PanelStateNow is { WallCount: 1, PlacingWalls: true, EditingWalls: false } && u.PanelStateNow.Status == "Wall 2 removed." && u.PlacingWallsNow && SameWalls(u, room[0]);
        u.WallBoostForTest(true, null, null); // still held: no second press
        bool edge = u.PanelStateNow.WallCount == 1;
        u.WallBoostForTest(false, null, null);
        u.WallBoostForTest(true, null, null, dragging: true); // a placing drag in progress: ignored
        bool dragIgnored = u.PanelStateNow.WallCount == 1;
        Press(u, null, null);
        bool lastGone = u.PanelStateNow is { WallCount: 0, PlacingWalls: true } && u.PanelStateNow.Status == "Wall 1 removed." && SameWalls(u);
        Press(u, null, null);
        bool noWall = u.PanelStateNow is { WallCount: 0, PlacingWalls: true } && u.PanelStateNow.Status == "No wall to remove." && u.PlacingWallsNow;
        Check(heldBefore && undone && edge && dragIgnored && lastGone && noWall,
            "While placing, Boost removes the last wall ('Wall N removed.', placing goes on, the saved list follows); with none it says 'No wall to remove.'; a Boost held before placing or during a drag is no press");

        // (2) The five states of the walls button read the same on the Space Drag row, the 3D Space Drag row, the Spiderman row and the wrist item.
        (string Label, bool On, bool Pending, string Word)[] Surfaces(MainWindow window)
        {
            var state = window.PanelStateNow;
            var drag = DashboardPanel.SpaceDragRows(state with { Mode = TeleportMode.SpaceDrag }).First(row => row.Action == DashboardAction.DragWalls);
            var turn = DashboardPanel.ModeRows(state with { Mode = TeleportMode.SpaceDrag3D }).First(row => row.Action == DashboardAction.DragWalls);
            var spider = DashboardPanel.GimmickRows(state with { GimmicksOpen = true, Gimmick = 1 }).First(row => row.Action == DashboardAction.SpidermanWalls);
            return [(drag.Label, drag.On, drag.Pending, drag.PendingWord), (turn.Label, turn.On, turn.Pending, turn.PendingWord), (spider.Label, spider.On, spider.Pending, spider.PendingWord), (window.WristToggles().WallsLabel ?? "", window.WristToggleOn(WristToggle.Walls), false, "")];
        }
        // word: what the orange (pending) switch says beside the label; only looked at while the row is pending.
        bool Reads(MainWindow window, string pages, string wrist, bool on, bool pending, string word = "Cancel")
        {
            var shown = Surfaces(window);
            return shown.Take(3).All(row => row.Label == pages && row.On == on && row.Pending == pending && (!pending || row.Word == word)) && shown[3].Label == wrist && shown[3].On == on;
        }
        foreach (var (starter, forSpiderman, name) in new[] { (DashboardAction.DragWalls, false, "started from the Space Drag button"), (DashboardAction.SpidermanWalls, true, "started from the Spiderman button") })
        {
            using var s = NewWindow();
            bool none = Reads(s, "Place walls", "Place walls", false, false);
            s.Act(starter);
            bool placing = Reads(s, "Placing walls", "Cancel", true, true) && !s.EditingWalls;
            s.SetWalls(room[..2]);
            s.FinishPlacingForTests(forSpiderman);
            bool placed = Reads(s, "Edit walls", "Edit walls", true, false) && !s.EditingWalls;
            s.Act(starter);
            bool editing = Reads(s, "Remove walls", "Remove walls", true, true, "Editing") && !Reads(s, "Remove walls", "Remove walls", true, true) && s.EditingWalls && s.PanelStateNow is { EditingWalls: true, WallCount: 2 };
            Check(none && placing && placed && editing, $"The walls button reads Place walls, Placing walls / Cancel, Edit walls and Remove walls (edit mode) on every page and the wrist ({name}); on from the second state, pending in the running ones, where the switch word is Cancel while placing and Editing in edit mode (a press there removes all, it does not cancel)");
        }
        using var blocked = NewWindow(room[..2]);
        blocked.Act(DashboardAction.Gimmicks);
        blocked.Act(DashboardAction.GimmickItem);
        blocked.Act(DashboardAction.GimmickToggle);
        // Australian mode: walls do nothing there, so the (greyed) wrist button reads as in a mode without walls (Edit walls); the dashboard rows still say Remove walls.
        bool australianReads = blocked.IsGimmickOn && blocked.PanelStateNow.WallEditBlocked && Reads(blocked, "Remove walls", "Edit walls", true, false) && blocked.WristToggles().IsUnavailable(WristToggle.Walls);
        // Spiderman mode (on, not started: editing not possible) keeps its usable button, which reads Remove walls.
        using var spiderBlocked = NewWindow(room[..2]);
        spiderBlocked.Act(DashboardAction.Gimmicks);
        spiderBlocked.Act(DashboardAction.GimmickItem + 1);
        spiderBlocked.Act(DashboardAction.GimmickToggle + 1);
        bool spiderReads = spiderBlocked.SpidermanSwitchedOn && spiderBlocked.PanelStateNow.WallEditBlocked && Reads(spiderBlocked, "Remove walls", "Remove walls", true, false) && !spiderBlocked.WristToggles().IsUnavailable(WristToggle.Walls);
        Check(australianReads && spiderReads,
            "With a gimmick on and walls placed (editing not possible) the dashboard walls rows read Remove walls; the wrist button too in Spiderman mode, but greyed in Australian mode, where it reads Edit walls");

        // (3) The edit flow: a press with walls starts editing and keeps them; a press on either button removes all through the same gate.
        using var f = NewWindow(room[..2]);
        f.Act(DashboardAction.DragWalls);
        bool started = f.EditingWalls && f.PanelStateNow is { PlacingWalls: true, PlacingSpidermanWalls: false, WallCount: 2, EditingWalls: true } && f.PanelStateNow.Status == WallEditStatus && SameWalls(f, room[0], room[1]) && f.PlacingWallsNow;
        f.Act(DashboardAction.SpidermanWalls); // the other button
        bool otherRemoves = !f.EditingWalls && f.PanelStateNow is { WallCount: 0, PlacingWalls: false, PlacingSpidermanWalls: false } && f.PanelStateNow.Status == "Walls removed." && SameWalls(f);
        f.SetWalls(room[..3]);
        f.Act(DashboardAction.SpidermanWalls);
        bool fromSpiderman = f.EditingWalls && f.PanelStateNow is { PlacingSpidermanWalls: true, PlacingWalls: false, WallCount: 3 } && f.PanelStateNow.Status == WallEditStatus;
        f.Act(DashboardAction.SpidermanWalls); // the same button
        bool sameRemoves = !f.EditingWalls && f.PanelStateNow is { WallCount: 0, PlacingSpidermanWalls: false } && f.PanelStateNow.Status == "Walls removed.";
        f.SetWalls(room[..2]);
        f.Act(DashboardAction.DragWalls);
        var wallsEntry = f.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Walls);
        f.ActivateWrist(wallsEntry); // the wrist item
        bool wristRemoves = !f.EditingWalls && f.PanelStateNow is { WallCount: 0, PlacingWalls: false } && f.PanelStateNow.Status == "Walls removed.";
        f.SetWalls(room[..2]);
        f.ActivateWrist(wallsEntry);
        bool wristStarts = f.EditingWalls && f.WristToggles().WallsLabel == "Remove walls";
        f.FinishPlacingForTests(false);
        Check(started && otherRemoves && fromSpiderman && sameRemoves && wristRemoves && wristStarts,
            "A walls button press with walls placed starts Edit walls (walls stay, status text); a press on the same, the other button or the wrist item then removes all ('Walls removed.') and ends editing");

        // (4) The pointing function.
        DragWall nearWall = new(new(0, 4, -2), new(0, 0, 1)), farWall = new(new(0, 4, -5), new(0, 0, 1));
        bool hitFront = MainWindow.PointedWall(room, hand, toWall0) == 0 && MainWindow.PointedWall(room, hand, toWall1) == 1 && MainWindow.PointedWall(room, hand, Vector3.UnitZ) == 2 && MainWindow.PointedWall(room, hand, toWall3) == 3;
        bool beside = MainWindow.PointedWall(room[..1], new(9, 1.2f, 0), toWall0) == -1 && MainWindow.PointedWall(room[..1], new(-8.5f, 1.2f, 0), toWall0) == -1 && MainWindow.PointedWall(room[..1], new(8, 1.2f, 0), toWall0) == 0;
        bool heights = MainWindow.PointedWall(room[..1], new(0, 17, 0), toWall0) == -1 && MainWindow.PointedWall(room[..1], new(0, -1, 0), toWall0) == -1 && MainWindow.PointedWall(room[..1], new(0, 15.5f, 0), toWall0) == 0;
        bool behind = MainWindow.PointedWall(room[..1], hand, Vector3.UnitZ) == -1 && MainWindow.PointedWall(room[..1], new(0, 1.2f, -3), toWall0) == -1;
        bool parallel = MainWindow.PointedWall(room[..1], hand, Vector3.UnitX) == -1 && MainWindow.PointedWall(room[..1], hand, Vector3.UnitY) == -1 && MainWindow.PointedWall(room, hand, new(float.NaN, 0, 0)) == -1 && MainWindow.PointedWall([], hand, toWall0) == -1;
        bool nearest = MainWindow.PointedWall([farWall, nearWall], hand, toWall0) == 1 && MainWindow.PointedWall([nearWall, farWall], hand, toWall0) == 0;
        bool slanted = MainWindow.PointedWall(room[..1], hand, Vector3.Normalize(new(.5f, .2f, -1))) == 0 && MainWindow.PointedWall(room[..1], hand, Vector3.Normalize(new(20, .2f, -1))) == -1; // not on the floor: any aim in front works
        Check(hitFront && beside && heights && behind && parallel && nearest && slanted,
            "PointedWall: hit in front, miss beside (more than 8 m), above 16 m or below the floor, behind the controller, parallel ray, the nearest of two wins, any aim direction works");

        // (5) Edit removal: the wall pointed at goes (the others keep their order), nothing pointed at changes nothing, the last one going gives plain placing; the highlight follows.
        using var e = NewWindow(room);
        e.Act(DashboardAction.DragWalls);
        int sends = e.WallHighlightSendsNow;
        e.WallBoostForTest(false, hand, toWall0);
        bool lit0 = e.WallHighlightNow == 0 && e.WallHighlightSendsNow == sends + 1;
        e.WallBoostForTest(false, hand, toWall0);
        bool quiet = e.WallHighlightSendsNow == sends + 1; // the same wall: no overlay call
        e.WallBoostForTest(false, hand, toWall1);
        bool lit1 = e.WallHighlightNow == 1 && e.WallHighlightSendsNow == sends + 2;
        Press(e, hand, toWall1);
        bool removedRight = e.EditingWalls && e.PanelStateNow is { WallCount: 3, PlacingWalls: true } && e.PanelStateNow.Status == "Wall removed. 3 of 4 placed." && SameWalls(e, room[0], room[2], room[3]) && e.WallHighlightNow == -1;
        Press(e, hand, Vector3.UnitY);
        bool nothing = e.PanelStateNow.WallCount == 3 && e.PanelStateNow.Status == "Point at a wall and press Boost to remove it." && SameWalls(e, room[0], room[2], room[3]);
        Press(e, null, null);
        nothing &= e.PanelStateNow.WallCount == 3 && e.PanelStateNow.Status == "Point at a wall and press Boost to remove it." && e.EditingWalls;
        Press(e, hand, toWall3);
        bool lastOfFirst = e.PanelStateNow.WallCount == 2 && SameWalls(e, room[0], room[2]);
        using var last = NewWindow(room[..1]);
        last.Act(DashboardAction.DragWalls);
        Press(last, hand, toWall0);
        bool plain = !last.EditingWalls && last.PanelStateNow is { WallCount: 0, PlacingWalls: true, EditingWalls: false } && last.PlacingWallsNow &&
            last.PanelStateNow.Status == "Last wall removed. Aim the laser at the floor and press Action to place a wall." && Reads(last, "Placing walls", "Cancel", true, true) && SameWalls(last);
        Check(lit0 && quiet && lit1 && removedRight && nothing && lastOfFirst && plain,
            "Edit walls: the wall pointed at is tinted once per change, Boost removes exactly that wall (the others keep their order, saved), nothing pointed at changes nothing, removing the last wall gives plain placing");

        // (6) Edit add: Action on the floor adds up to 4 and editing stays; a press at 4 refuses; fresh placing still ends at 4.
        using var a = NewWindow(room[..2]);
        a.Act(DashboardAction.DragWalls);
        a.WallPlaceForTest(room[2]);
        bool three = a.EditingWalls && a.PanelStateNow.WallCount == 3 && a.PanelStateNow.Status == "Wall 3 of 4 placed.";
        a.WallPlaceForTest(room[2]);
        bool duplicate = a.PanelStateNow.WallCount == 3 && a.PanelStateNow.Status == "That wall is already placed.";
        a.WallPlaceForTest(room[3]);
        bool four = a.EditingWalls && a.PlacingWallsNow && a.PanelStateNow is { WallCount: 4, PlacingWalls: true } && a.PanelStateNow.Status == "Four walls placed." && SameWalls(a, room);
        a.WallPlaceForTest(new DragWall(new(0, 4, -3), new(0, 0, 1)));
        bool refused = a.EditingWalls && a.PanelStateNow.WallCount == 4 && a.PanelStateNow.Status == "Four walls are placed. Remove one first.";
        Press(a, hand, toWall3);
        a.WallPlaceForTest(new DragWall(new(-3, 4, 0), new(1, 0, 0)));
        bool again = a.EditingWalls && a.PanelStateNow.WallCount == 4 && a.PanelStateNow.Status == "Four walls placed.";
        using var fresh = NewWindow();
        fresh.Act(DashboardAction.DragWalls);
        foreach (var wall in room) fresh.WallPlaceForTest(wall);
        bool freshEnds = !fresh.PanelStateNow.PlacingWalls && !fresh.EditingWalls && fresh.PanelStateNow.WallCount == 4 && fresh.PanelStateNow.Status == "Four walls placed.";
        Check(three && duplicate && four && refused && again && freshEnds,
            "Edit walls: Action on the floor adds walls up to 4 without ending editing, a press at 4 says 'Four walls are placed. Remove one first.'; fresh placing still ends at 4");

        // (7) Reset ends editing; the walls stay; the edit state never comes back by itself.
        using var r = NewWindow(room[..3]);
        r.Act(DashboardAction.SpidermanWalls);
        bool editingNow = r.EditingWalls;
        r.FinishPlacingForTests(true);
        bool ended = editingNow && !r.EditingWalls && r.PanelStateNow is { PlacingSpidermanWalls: false, PlacingWalls: false, WallCount: 3, EditingWalls: false } && r.PanelStateNow.Status == "3 walls placed." && Reads(r, "Edit walls", "Edit walls", true, false);
        r.ReleaseWallHighlightForTest();
        r.SetWalls([]);
        r.Act(DashboardAction.SpidermanWalls);
        bool freshAfter = r.PanelStateNow.PlacingSpidermanWalls && !r.EditingWalls && r.PanelStateNow.Status == "Aim the laser at the floor and press Action to place a wall.";
        e.ReleaseWallHighlightForTest();
        bool stillLit = e.WallHighlightNow == -1; // the aim at wall 3 found nothing left: already normal
        e.WallBoostForTest(false, hand, toWall0);
        bool litAgain = e.WallHighlightNow == 0;
        e.ReleaseWallHighlightForTest();
        bool keptWhileEditing = e.WallHighlightNow == 0; // editing goes on: the tint stays
        e.ReleaseWallHighlightForTest(dashboardVisible: true);
        bool dashboardClears = e.WallHighlightNow == -1;
        e.WallBoostForTest(false, hand, toWall0);
        e.FinishPlacingForTests(false);
        bool litAtEnd = e.WallHighlightNow == 0 && !e.EditingWalls;
        e.ReleaseWallHighlightForTest();
        Check(ended && freshAfter && stillLit && litAgain && keptWhileEditing && dashboardClears && litAtEnd && e.WallHighlightNow == -1 && e.PanelStateNow is { WallCount: 2, PlacingWalls: false },
            "Reset ends editing (walls stay, '3 walls placed.'), a fresh placing after it is not editing, and the red tint is gone as soon as edit mode is not running or the dashboard opens");

        // (8) With a gimmick on (editing not possible) the press removes all, as before; (10) a gimmick turned on while editing ends editing.
        using var g = NewWindow(room[..2]);
        g.Act(DashboardAction.Gimmicks);
        g.Act(DashboardAction.GimmickItem);
        g.Act(DashboardAction.GimmickToggle);
        g.Act(DashboardAction.DragWalls);
        bool removesAll = g.IsGimmickOn && !g.EditingWalls && g.PanelStateNow is { WallCount: 0, PlacingWalls: false } && g.PanelStateNow.Status == "Walls removed.";
        g.SetWalls(room[..2]);
        g.Act(DashboardAction.SpidermanWalls);
        removesAll &= !g.EditingWalls && g.PanelStateNow is { WallCount: 0, PlacingSpidermanWalls: false } && g.PanelStateNow.Status == "Walls removed.";
        Check(removesAll, "With a gimmick on and walls placed, a walls button press removes all walls and never starts editing");
        using var o = NewWindow(room[..2]);
        o.Act(DashboardAction.DragWalls);
        bool editingFirst = o.EditingWalls;
        o.Act(DashboardAction.Gimmicks);
        o.Act(DashboardAction.GimmickItem);
        o.Act(DashboardAction.GimmickToggle);
        bool endedByGimmick = editingFirst && o.IsGimmickOn && !o.EditingWalls && o.PanelStateNow is { EditingWalls: false, PlacingWalls: false, WallCount: 2 } && Reads(o, "Remove walls", "Edit walls", true, false);
        o.Act(DashboardAction.GimmickToggle);
        bool noResume = !o.IsGimmickOn && !o.EditingWalls && !o.PanelStateNow.PlacingWalls && Reads(o, "Edit walls", "Edit walls", true, false);
        Check(endedByGimmick && noResume, "A gimmick turned on while editing ends editing (walls stay, label Remove walls on the pages, Edit walls on the greyed wrist button); turning it off does not bring editing back");

        // (9) Spiderman: on a wall the edit start runs the removal gate; on the floor editing pauses touches and Next, removing any wall is safe, Boost waits for a turn, Next works after.
        const float ceilingH = 2.5f;
        long at = 5_000_000;
        var turnedOrigin = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f)), Vector3.UnitY,
            Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f)), new Vector3(.3f, 0, -.2f));
        SpidermanView View(Vector3 forward) => new(turnedOrigin, new(0, 1.0f, -.6f), forward, turnedOrigin.Transform(new(0, 1.0f, -.6f)), .3f);
        var look = View(toWall3);
        MainWindow Spider(out SpidermanFlipper flipper)
        {
            var window = NewWindow(room);
            window.ActivateWrist(window.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Spiderman));
            flipper = window.SpidermanForTest;
            flipper.Step(true, true, room, ceilingH, at, () => look, 400, 1000, out _); // starts on the floor
            return window;
        }
        void ToWall(SpidermanFlipper flipper)
        {
            flipper.NextWall(room.Length);
            flipper.Step(true, true, room, ceilingH, at, () => look, 400, 1000, out _);
            flipper.Step(true, true, room, ceilingH, at + 400, () => look, 400, 1000, out _);
        }
        using var onWall = Spider(out var wallFlipper);
        ToWall(wallFlipper);
        bool standing = wallFlipper.Active && !wallFlipper.OnFloor && !wallFlipper.OnCeiling && wallFlipper.Wall >= 1;
        onWall.Act(DashboardAction.DragWalls);
        bool gate = standing && !onWall.EditingWalls && onWall.PanelStateNow is { WallCount: 4, PlacingWalls: false } && onWall.PanelStateNow.Status == "Headset tracking is lost.";
        onWall.Act(DashboardAction.SpidermanWalls);
        gate &= !onWall.EditingWalls && onWall.PanelStateNow is { WallCount: 4, PlacingSpidermanWalls: false } && onWall.PanelStateNow.Status == "Headset tracking is lost.";

        using var floor = Spider(out var flipper);
        ToWall(flipper);
        flipper.LeaveWalls(room, look, at + 2000, 400, 1000);
        flipper.Step(true, true, room, ceilingH, at + 2020, () => look, 400, 1000, out _);
        flipper.Step(true, true, room, ceilingH, at + 2400, () => look, 400, 1000, out _);
        flipper.Step(true, true, room, ceilingH, at + 2500, () => look, 400, 1000, out _);
        int stale = flipper.Wall;
        bool backOnFloor = flipper.Active && flipper.OnFloor && !flipper.Turning && stale >= 1;
        floor.Act(DashboardAction.DragWalls);
        bool editFromFloor = backOnFloor && floor.EditingWalls && floor.PanelStateNow.Status == WallEditStatus && floor.PanelStateNow.WallCount == 4;
        floor.UpdateSpidermanForTest();
        floor.Act(DashboardAction.SpidermanNextWall);
        bool paused = flipper.WallsPaused && floor.PanelStateNow.Status == "Finish placing walls first." && !flipper.Turning;
        Press(floor, hand, toWall3); // the wall with the stale index (and a higher one than the others)
        Press(floor, hand, toWall0); // a lower index
        var remaining = SavedWall.ToWalls(floor.SettingsNow.Walls);
        bool removedSafe = floor.EditingWalls && remaining.Count == 2 && SameWalls(floor, room[1], room[2]) && flipper.OnFloor && stale >= remaining.Count &&
            flipper.SurfaceNormal(remaining) == Vector3.UnitY && flipper.SurfaceDistance(remaining, new(0, 1, 0)) == 1;
        floor.FinishPlacingForTests(false);
        floor.UpdateSpidermanForTest();
        floor.Act(DashboardAction.SpidermanNextWall);
        flipper.Step(true, true, remaining, ceilingH, at + 3000, () => look, 400, 1000, out _);
        bool nextAfter = !flipper.WallsPaused && floor.PanelStateNow.Status != "Finish placing walls first." && flipper.Turning && flipper.Wall >= 0 && flipper.Wall < remaining.Count && !flipper.OnFloor;

        using var turning = Spider(out var turnFlipper);
        turning.Act(DashboardAction.DragWalls);
        turnFlipper.NextWall(room.Length);
        turnFlipper.Step(true, true, room, ceilingH, at, () => look, 400, 1000, out _);
        Press(turning, hand, toWall0);
        bool boostWaits = turning.EditingWalls && turnFlipper.Turning && turning.PanelStateNow.WallCount == 4 && turning.PanelStateNow.Status == WallEditStatus;
        Check(gate && editFromFloor && paused && removedSafe && nextAfter && boostWaits,
            "Spiderman: Edit walls on a wall runs the removal gate ('Headset tracking is lost.' here); on the floor editing pauses touches and Next, removing any wall (also a lower one than the stale wall index) is safe, Boost waits while it turns, Next wall works after editing");

        // Leaving by Spiderman off, and every way out leaves no edit state.
        using var off = Spider(out _);
        off.Act(DashboardAction.DragWalls);
        bool offEditing = off.EditingWalls;
        off.ActivateWrist(off.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Spiderman));
        bool offEnds = offEditing && !off.SpidermanSwitchedOn && !off.EditingWalls && off.PanelStateNow is { EditingWalls: false, PlacingWalls: false, PlacingSpidermanWalls: false, WallCount: 4 };
        Check(offEnds && !f.EditingWalls && !r.EditingWalls && !g.EditingWalls && !o.EditingWalls && !fresh.EditingWalls && !onWall.EditingWalls,
            "Turning Spiderman off while editing ends editing (the walls stay); after every way out (Reset, remove all, a gimmick, Spiderman off) the edit state is false");

        // Removing all walls from the other button than the one that started the edit fades out both overlay sets (the edit's grids would hang in the room otherwise).
        using var fade = NewWindow(room[..2]);
        fade.Act(DashboardAction.DragWalls); // edit started from the Space Drag button (set 0 on screen)
        fade.ClearWallFadesForTest();
        fade.Act(DashboardAction.SpidermanWalls);
        bool fadeFromSpiderman = !fade.EditingWalls && fade.PanelStateNow.WallCount == 0 && fade.WallFadesNow is (true, true);
        fade.SetWalls(room[..2]);
        fade.Act(DashboardAction.SpidermanWalls); // edit started from the Spiderman button (set 1 on screen)
        fade.ClearWallFadesForTest();
        fade.Act(DashboardAction.DragWalls);
        bool fadeFromDrag = !fade.EditingWalls && fade.PanelStateNow.WallCount == 0 && fade.WallFadesNow is (true, true);
        Check(fadeFromSpiderman && fadeFromDrag, "Remove walls from the other button than the one that started Edit walls starts the fade of both wall overlay sets");

        // SteamVR going away while a wall is tinted: the tint is sent again on the next connection. The tint covers both overlay sets (a second set drawn on top).
        using var gone = NewWindow(room);
        gone.Act(DashboardAction.DragWalls);
        gone.WallBoostForTest(false, hand, toWall0);
        bool tinted = gone.EditingWalls && gone.WallHighlightNow == 0;
        gone.DisconnectForTest();
        bool forgotten = gone.WallHighlightNow == -1;
        int goneSends = gone.WallHighlightSendsNow;
        gone.WallBoostForTest(false, hand, toWall0);
        bool tintedAgain = gone.WallHighlightNow == 0 && gone.WallHighlightSendsNow == goneSends + 1;
        bool bothSets = OpenVr.WallGridSlots(2).SequenceEqual(new[] { 2, 7 }) && OpenVr.WallGridSlots(0).SequenceEqual(new[] { 0, 5 }) && OpenVr.WallGridSlots(-1).Length == 0;
        Check(tinted && forgotten && tintedAgain && bothSets, "A SteamVR disconnect while editing forgets the tinted wall (it is tinted again on the next connection); the tint covers the wall's grids in both overlay sets");

        // Modes where Space Drag's own placing laser never runs (Teleport, Flight): the Space Drag button and the wrist item edit as Spiderman's placing (its laser runs in any mode),
        // so the Edit walls status is never false; one more press removes all.
        foreach (var offMode in new[] { TeleportMode.Teleport, TeleportMode.Flight })
        {
            using var m = NewWindow(room[..2]);
            m.SelectMode(offMode);
            Check(m.WristToggles().IsUnavailable(WristToggle.Walls), "The wrist walls item is greyed in " + offMode);
            m.Act(DashboardAction.DragWalls); // the Space Drag button (the wrist item is greyed here)
            bool live = m.EditingWalls && m.PlacingSpidermanWallsNow && m.PanelStateNow.Status == WallEditStatus && Reads(m, "Remove walls", "Remove walls", true, true, "Editing");
            m.Act(DashboardAction.DragWalls);
            bool removed = !m.EditingWalls && m.PanelStateNow is { WallCount: 0, PlacingWalls: false, PlacingSpidermanWalls: false } && m.PanelStateNow.Status == "Walls removed.";
            Check(live && removed, $"With walls placed in the {offMode} mode (no Space Drag placing laser) Edit walls runs on Spiderman's laser, and a second press removes all");
        }

        // (11) The header shows the Boost line while walls are placed or edited (and in Flight mode), not otherwise.
        var labels = new ControllerBindingLabels("Trigger", "B", "A");
        var headerBase = new PanelState(true, TeleportMode.SpaceDrag, CircleControls.Default, "", true, BindingLabels: labels);
        bool idleHeader = DashboardPanel.BindingLines(headerBase).Count == 2 && DashboardPanel.BindingLines(headerBase with { WallCount = 2 }).Count == 2;
        bool placingHeader = DashboardPanel.BindingLines(headerBase with { PlacingWalls = true }) is [_, _, "Boost: A"] &&
            DashboardPanel.BindingLines(headerBase with { PlacingSpidermanWalls = true, GimmicksOpen = true, Gimmick = 1 }) is [_, _, "Boost: A"] &&
            DashboardPanel.BindingLines(headerBase with { PlacingWalls = true, EditingWalls = true, WallCount = 2 }).Count == 3 &&
            DashboardPanel.BindingLines(headerBase with { PlacingWalls = true, SettingsOpen = true }).Count == 2;
        bool flightHeader = DashboardPanel.BindingLines(headerBase with { Mode = TeleportMode.Flight }) is [_, _, "Boost: A"] && DashboardPanel.BindingLines(headerBase with { Mode = TeleportMode.Flight, GimmicksOpen = true }).Count == 2;
        bool windowHeader = DashboardPanel.BindingLines(f.PanelStateNow with { BindingLabels = labels }).Count == 2;
        f.SetWalls(room[..2]);
        f.Act(DashboardAction.DragWalls);
        windowHeader &= DashboardPanel.BindingLines(f.PanelStateNow with { BindingLabels = labels }) is [_, _, "Boost: A"];
        Check(idleHeader && placingHeader && flightHeader && windowHeader, "The header's Boost line shows while walls are placed or edited (also on the Spiderman page) and in Flight mode, and not otherwise");
        foreach (var shown in new[] { headerBase with { PlacingWalls = true }, headerBase with { PlacingWalls = true, EditingWalls = true, WallCount = 3 }, headerBase with { GimmicksOpen = true, Gimmick = 1, PlacingSpidermanWalls = true, EditingWalls = true, SpidermanWallCount = 3 } })
        {
            using var panel = new DashboardPanel();
            DashboardPanel.TextOverflows.Clear();
            panel.Render(shown);
            Check(DashboardPanel.TextOverflows.Count == 0, "Placing and edit states with the three header lines do not overflow their text boxes: " + string.Join("; ", DashboardPanel.TextOverflows));
        }

        // (12) While walls are placed, the tick draws them when the placing code does not: dashboard open, no drag mode, and Flight Mode (placing stays on there, nobody else draws or hides the walls).
        bool placedDrawn = MainWindow.TickDrawsPlacedWalls(false, true, TeleportMode.Flight) && MainWindow.TickDrawsPlacedWalls(true, true, TeleportMode.SpaceDrag) &&
            MainWindow.TickDrawsPlacedWalls(false, false, TeleportMode.Teleport);
        bool placingDrawsItself = !MainWindow.TickDrawsPlacedWalls(false, true, TeleportMode.SpaceDrag) && !MainWindow.TickDrawsPlacedWalls(false, true, TeleportMode.SpaceDrag3D);
        Check(placedDrawn && placingDrawsItself, "Placed walls: the tick draws them in Flight Mode, with the dashboard open and outside the drag modes, and leaves them to the placing code in Space Drag and Controller turn");
    }
}
