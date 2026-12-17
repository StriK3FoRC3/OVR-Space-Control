// Program: self-test floor grid: shows whenever Show boundaries is on (every mode, tab and with a gimmick on); the flat grids (floor, ceiling, gimmick surface) and the wall grids follow the head in whole cells.
using System.Numerics;

internal static partial class Program
{
    private static void TestFloorGrid()
    {
        // Visibility: only the Show boundaries toggle decides.
        using var window = new MainWindow(connectOnShow: false);
        window.AssumeDriverReady(true);
        TeleportMode[] modes = [TeleportMode.Teleport, TeleportMode.Circle, TeleportMode.Sweep, TeleportMode.Custom, TeleportMode.SpaceDrag, TeleportMode.SpaceDrag3D, TeleportMode.Flight];
        bool Shows(bool want)
        {
            // Every mode, the Gimmicks tab and each of its pages, Settings and Info.
            foreach (var mode in modes)
            {
                window.SelectMode(mode);
                if (window.ShowFloorGridNow != want) return false;
            }
            window.SelectMode(TeleportMode.Teleport);
            window.Act(DashboardAction.Gimmicks);
            for (int page = 0; page < Gimmicks.Pages.Length; page++)
            {
                window.Act(DashboardAction.GimmickItem + page);
                if (window.ShowFloorGridNow != want) return false;
            }
            window.Act(DashboardAction.Settings);
            bool settings = window.ShowFloorGridNow == want;
            window.Act(DashboardAction.Settings);
            window.Act(DashboardAction.Info);
            bool info = window.ShowFloorGridNow == want;
            window.Act(DashboardAction.Info);
            window.SelectMode(TeleportMode.Teleport);
            return settings && info;
        }
        window.SelectMode(TeleportMode.Teleport);
        bool startsOff = !window.PanelStateNow.ShowDragGrids;
        if (startsOff) window.Act(DashboardAction.ShowDragGrids);
        bool allOn = Shows(true);
        window.Act(DashboardAction.GimmickToggle);
        bool gimmickOn = window.IsGimmickOn && window.ShowFloorGridNow && !window.ShowDragGridsNow;
        window.Act(DashboardAction.GimmickToggle);
        window.Act(DashboardAction.ShowDragGrids);
        bool allOff = !window.PanelStateNow.ShowDragGrids && Shows(false);
        window.Act(DashboardAction.ShowDragGrids);
        Check(startsOff && allOn && gimmickOn && allOff && window.ShowFloorGridNow && window.ShowDragGridsNow == !window.IsGimmickOn,
            "The floor grid shows with Show boundaries on in every mode, on every Gimmicks page, with Settings or Info open and with a gimmick on (Space Drag's own boundaries still hide then), and in none of them with it off");

        // Centre: a whole number of cells, sticky within one cell, nearest cell beyond.
        const float cell = OpenVr.FlatGridCell;
        Check(cell == .5f, $"One floor grid cell is half a meter (is {cell})");
        bool WholeCells(Vector2 c) => c.X / cell == MathF.Round(c.X / cell) && c.Y / cell == MathF.Round(c.Y / cell);
        var first = OpenVr.FlatGridCenterFor(null, new Vector3(1.3f, 1.7f, -2.2f));
        Check(first == new Vector2(1.5f, -2f), $"The first centre is the cell nearest the head (got {first})");
        var near = OpenVr.FlatGridCenterFor(first, new Vector3(1.5f + cell, 1.7f, -2f - cell));
        var nearOther = OpenVr.FlatGridCenterFor(first, new Vector3(1.5f - .4f, 0, -2f + .49f));
        Check(near == first && nearOther == first, "The centre stays while the head is within one cell of it on both axes");
        var past = OpenVr.FlatGridCenterFor(first, new Vector3(1.5f + cell + .05f, 1.7f, -2f));
        var pastZ = OpenVr.FlatGridCenterFor(first, new Vector3(1.5f, 1.7f, -2f - cell - .05f));
        Check(past == new Vector2(2f, -2f) && pastZ == new Vector2(1.5f, -2.5f), $"A move past one cell re-centres on the cell nearest the head (got {past} and {pastZ})");
        var walkedAway = OpenVr.FlatGridCenterFor(first, new Vector3(101.2f, 1.7f, -97.8f));
        Check(WholeCells(walkedAway) && Math.Abs(walkedAway.X - 101.2f) <= cell / 2 + 1e-4f && Math.Abs(walkedAway.Y + 97.8f) <= cell / 2 + 1e-4f,
            $"After a far jump the centre is within half a cell of the head (got {walkedAway})");
        var negative = OpenVr.FlatGridCenterFor(null, new Vector3(-3.3f, 1f, -0.3f));
        Check(negative == new Vector2(-3.5f, -.5f), $"Negative coordinates snap to the nearest cell (got {negative})");
        var kept = OpenVr.FlatGridCenterFor(first, null);
        var keptFirst = OpenVr.FlatGridCenterFor(null, null);
        Check(kept == first && keptFirst == Vector2.Zero, "An untracked head keeps the current centre (the origin the first time)");
        bool whole = true, heightFree = true, followed = true;
        Vector2? centre = null;
        for (int i = 0; i < 400; i++)
        {
            var head = new Vector3(-6 + i * .037f, 0.3f + i % 7, 5 - i * .029f);
            centre = OpenVr.FlatGridCenterFor(centre, head);
            whole &= WholeCells(centre.Value);
            heightFree &= OpenVr.FlatGridCenterFor(centre, head with { Y = -50 }) == OpenVr.FlatGridCenterFor(centre, head with { Y = 90 });
            followed &= Math.Abs(centre.Value.X - head.X) <= cell + 1e-4f && Math.Abs(centre.Value.Y - head.Z) <= cell + 1e-4f;
        }
        Check(whole && heightFree && followed, "Walking on, every centre is a whole number of cells on X and Z, the head's height does not matter and the grid stays within one cell of the head");

        // The rule every flat grid (floor, ceiling, gimmick surface) uses each tick: sticky only while it is showing; shown again, it starts at the cell nearest the head.
        var shown = new Vector2(1.5f, -2f);
        var nearHead = new Vector3(1.9f, 1.7f, -2.1f); // within one cell of the centre, but nearest to another cell
        bool sticky = OpenVr.FlatGridCenterNow(shown, posed: true, visible: true, nearHead) == shown;
        bool freshAfterHide = OpenVr.FlatGridCenterNow(shown, posed: true, visible: false, nearHead) == new Vector2(2f, -2f);
        bool firstTime = OpenVr.FlatGridCenterNow(shown, posed: false, visible: false, nearHead) == new Vector2(2f, -2f) &&
            OpenVr.FlatGridCenterNow(shown, posed: false, visible: true, nearHead) == new Vector2(2f, -2f);
        bool untrackedKeeps = OpenVr.FlatGridCenterNow(shown, posed: true, visible: false, null) == shown && OpenVr.FlatGridCenterNow(shown, posed: true, visible: true, null) == shown;
        bool untrackedFirst = OpenVr.FlatGridCenterNow(shown, posed: false, visible: false, null) == Vector2.Zero;
        bool followsFar = OpenVr.FlatGridCenterNow(shown, posed: true, visible: true, new Vector3(40.2f, 2f, 7.7f)) == new Vector2(40f, 7.5f);
        Check(sticky && freshAfterHide && firstTime && untrackedKeeps && untrackedFirst && followsFar,
            "A flat grid (floor, ceiling, gimmick surface) keeps its centre only while it shows and the head is within one cell; shown again or never posed it starts at the cell nearest the head; an untracked head keeps a posed centre; far away it follows");
    }

    private static void TestWallGrid()
    {
        // The wall grids follow the head along the wall in whole cells (and up it above 8 m); pure rule, no OpenVR.
        const float cell = OpenVr.FlatGridCell;
        DragWall wall = new(new(0, 4, -3), new(0, 0, 1)); // right axis = +X
        var start = OpenVr.WallGridCenterFor(null, wall, new Vector3(0.1f, 1.7f, 0));
        var along = OpenVr.WallGridCenterFor(null, wall, new Vector3(10.2f, 1.7f, 0));
        var other = OpenVr.WallGridCenterFor(null, wall, new Vector3(-7.3f, 1.7f, 0));
        bool alongOk = start == new Vector2(0, 8) && along == new Vector2(10, 8) && other == new Vector2(-7.5f, 8);
        bool whole = true;
        for (int step = -40; step <= 40; step++)
        {
            var c = OpenVr.WallGridCenterFor(null, wall, new Vector3(step * .37f + .11f, 1.7f + step * .6f, step * 1.3f));
            whole &= c.X / cell == MathF.Round(c.X / cell) && c.Y / cell == MathF.Round(c.Y / cell) && c.Y >= 8;
        }
        var held = OpenVr.WallGridCenterFor(along, wall, new Vector3(10.4f, 1.7f, 0));
        var heldEdge = OpenVr.WallGridCenterFor(along, wall, new Vector3(10 + cell, 1.7f, 0));
        var moved = OpenVr.WallGridCenterFor(along, wall, new Vector3(10 + cell + .05f, 1.7f, 0));
        var movedBack = OpenVr.WallGridCenterFor(along, wall, new Vector3(-30.2f, 1.7f, 0));
        bool sticky = held == along && heldEdge == along && moved == new Vector2(10.5f, 8) && movedBack == new Vector2(-30, 8);
        var low = OpenVr.WallGridCenterFor(null, wall, new Vector3(0, 3, 0));
        var below = OpenVr.WallGridCenterFor(null, wall, new Vector3(0, -5, 0));
        var nearBase = OpenVr.WallGridCenterFor(null, wall, new Vector3(0, 8.2f, 0));
        var high = OpenVr.WallGridCenterFor(null, wall, new Vector3(0, 20.3f, 0));
        var highSticky = OpenVr.WallGridCenterFor(high, wall, new Vector3(0, 20.7f, 0));
        var highDown = OpenVr.WallGridCenterFor(high, wall, new Vector3(0, 3, 0));
        bool heightOk = low == new Vector2(0, 8) && below == new Vector2(0, 8) && nearBase == new Vector2(0, 8) && high == new Vector2(0, 20.5f) && highSticky == high && highDown == new Vector2(0, 8);
        bool planeFree = OpenVr.WallGridCenterFor(null, wall, new Vector3(4.3f, 1.7f, -3)) == OpenVr.WallGridCenterFor(null, wall, new Vector3(4.3f, 1.7f, 40)) &&
            OpenVr.WallGridCenterFor(along, wall, new Vector3(10.1f, 1.7f, 0)) == OpenVr.WallGridCenterFor(along, wall, new Vector3(10.1f, 1.7f, -250));
        bool untracked = OpenVr.WallGridCenterFor(null, wall, null) == new Vector2(0, 8) && OpenVr.WallGridCenterFor(new Vector2(3, 12), wall, null) == new Vector2(3, 12);
        var n = Vector3.Normalize(new Vector3(1, 0, 1));
        DragWall slanted = new(new(0, 4, 0), n);
        Vector3 right = Vector3.Cross(Vector3.UnitY, n);
        var onSlant = OpenVr.WallGridCenterFor(null, slanted, new Vector3(0, 1.7f, 0) + right * 6.2f + n * 5);
        var point = OpenVr.WallGridPoint(slanted, new Vector2(6, 12.5f));
        bool slantOk = onSlant == new Vector2(6, 8) && MathF.Abs(slanted.Distance(point)) < 1e-4f && point.Y == 12.5f && MathF.Abs(Vector3.Dot(point - slanted.Center, right) - 6) < 1e-4f;
        Check(alongOk && whole && sticky && heightOk && planeFree && untracked && slantOk,
            "Wall grid centre: head along the wall gives the nearest whole cell (negative on the other side), sticky within one cell, height 8 m up to the head's 8 m and then the nearest cell above, never lower, the distance from the wall does not matter, an untracked head keeps the place, a slanted wall uses its own right axis and the drawn centre lies on its plane");

        // Edit walls points at the grid as it is drawn now.
        Vector3 downWall = new(0, 0, -1);
        Vector3 nearHead = new(20, 1.7f, 0);
        Vector3 nearHand = new(20, 1.2f, 0), centreHand = new(0, 1.2f, 0), highHand = new(0, 30, 0);
        bool follows = MainWindow.PointedWall([wall], nearHand, downWall, nearHead) == 0 && MainWindow.PointedWall([wall], nearHand, downWall) == -1;
        bool placedCentre = MainWindow.PointedWall([wall], centreHand, downWall, nearHead) == -1 && MainWindow.PointedWall([wall], centreHand, downWall) == 0 &&
            MainWindow.PointedWall([wall], centreHand, downWall, new Vector3(0, 1.7f, 0)) == 0;
        Vector3 highHead = new(0, 30, 0);
        bool upHigh = MainWindow.PointedWall([wall], highHand, downWall, highHead) == 0 && MainWindow.PointedWall([wall], highHand, downWall) == -1 &&
            MainWindow.PointedWall([wall], nearHand with { X = 0 }, downWall, highHead) == -1;
        Check(follows && placedCentre && upHigh,
            "PointedWall with a head: a hit 20 m along the wall counts when the head is there (and misses without it), the placed centre misses when the head is 20 m along, a hit at 30 m height counts for a head at 30 m and not without it");
    }
}
