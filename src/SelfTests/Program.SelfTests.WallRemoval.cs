// Program: self-test checks for removing the walls while a gimmick is on: Spiderman turns back onto the floor, floor/ceiling touches and Next with no walls, the wrist toggle and Australian.
using System.Numerics;

internal static partial class Program
{
    private static void WallRemovalChecks()
    {
        static bool Near(Vector3 a, Vector3 b, float tolerance = .001f) => Vector3.Distance(a, b) < tolerance;
        DragWall[] room =
        [
            new(new(0, 4, -2), new(0, 0, 1)), new(new(2, 4, 0), new(-1, 0, 0)), new(new(0, 4, 2), new(0, 0, -1)), new(new(-2, 4, 0), new(1, 0, 0))
        ];
        DragWall[] none = [];
        const float ceilingH = 2.5f;
        var turnedOrigin = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f)), Vector3.UnitY,
            Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f)), new Vector3(.3f, 0, -.2f));
            SpidermanView ViewAt(Vector3 standingHead, Vector3 forward, float offset = .3f) => new(turnedOrigin, standingHead, forward, turnedOrigin.Transform(standingHead), offset);
        var view = ViewAt(new(0, 1.0f, -.6f), new(0, 0, -1));
        long at = 5_000_000;

        // On a wall: the wall -> floor turn (-90 degrees about Y x its normal, no slide), the wall's normal ends up +Y, gravity delay counted, "floor" reported once, still on.
        var mode = new SpidermanFlipper();
        mode.Step(true, true, room, ceilingH, at, () => view, 400, 1000, out _);
        mode.NextWall(room.Length);
        mode.Step(true, true, room, ceilingH, at, () => view, 400, 1000, out _);
        mode.Step(true, true, room, ceilingH, at + 400, () => view, 400, 1000, out var wallFlip);
        bool onWall = mode.Active && !mode.Turning && !mode.OnFloor && mode.Wall == 0;
        bool began = mode.LeaveWalls(room, view, at + 2000, 400, 1000) && mode.OnFloor && mode.Turning && mode.Slide == Vector3.Zero && !mode.OnCeiling && !mode.LeaveWalls(room, view, at + 2000, 400, 1000);
        bool going = mode.Step(true, true, none, ceilingH, at + 2020, () => view, 400, 1000, out var midFlip) && mode.Event == "floor" && mode.Turning && mode.Slide == Vector3.Zero;
        mode.Step(true, true, none, ceilingH, at + 2400, () => view, 400, 1000, out var floorFlip);
        mode.Step(true, true, none, ceilingH, at + 2500, () => view, 400, 1000, out _);
        var turn = Quaternion.Normalize(floorFlip!.Value.Rotation * Quaternion.Conjugate(wallFlip!.Value.Rotation)); // the turn on top of the wall's flip
        Check(onWall && began && going && mode.Active && mode.OnFloor && !mode.Turning && floorFlip is not null && mode.Event is null && mode.Slide == Vector3.Zero &&
            Near(turnedOrigin.Unrotate(Vector3.Transform(turnedOrigin.Rotate(room[0].Normal), turn)), Vector3.UnitY, .002f) && SpidermanFlipper.AxisAngle(floorFlip.Value.Rotation).Angle < .001f &&
            MathF.Abs(SpidermanFlipper.AxisAngle(turn).Angle - MathF.PI / 2) < .001f &&
            midFlip is not null && mode.GravityDelayed(at + 2900) && !mode.GravityDelayed(at + 3100),
            "Leaving the walls while on one turns -90 degrees back onto the floor with no slide (the wall's normal ends up +Y), reports 'floor' once, counts the gravity delay and keeps the mode on");

        // On the floor or the ceiling nothing turns; while turning it is refused.
        var onFloor = new SpidermanFlipper();
        onFloor.Step(true, true, room, ceilingH, at, () => view, 400, 1000, out _);
        bool floorNoTurn = !onFloor.LeaveWalls(room, view, at + 100, 400, 1000) && !onFloor.Turning && onFloor.OnFloor;
        var roll = new SpidermanFlipper();
        var nearCeiling = ViewAt(new(0, 2.2f, -.6f), new(0, 0, -1));
        roll.Step(true, true, room, ceilingH, at, () => view, 0, 1000, out _);
        roll.Step(true, true, room, ceilingH, at + 1500, () => nearCeiling, 0, 1000, out _);
        bool ceilingNoTurn = roll.OnCeiling && !roll.LeaveWalls(room, nearCeiling, at + 1600, 400, 1000) && !roll.Turning && roll.OnCeiling;
        var turning = new SpidermanFlipper();
        turning.Step(true, true, room, ceilingH, at, () => view, 400, 1000, out _);
        turning.NextWall(room.Length);
        turning.Step(true, true, room, ceilingH, at, () => view, 400, 1000, out _);
        bool refusedTurning = turning.Turning && !turning.LeaveWalls(room, view, at + 100, 400, 1000) && !turning.OnFloor;
        Check(floorNoTurn && ceilingNoTurn && refusedTurning, "Leaving the walls does nothing on the floor or ceiling and is refused while a turn is running");

        // With no walls the floor and ceiling touches still work (floor -> ceiling -> floor) and Next has no wall to go to.
        // The user stays 1.4 m tall whatever the test turned the seen world by: the offset is set so the head's real height (the flip taken out) is that.
        Func<SpidermanView?> Tall(SpidermanFlipper mode, SpidermanView view) => () => view with { Offset = mode.RealHeadHeight(view with { Offset = 0 }) - 1.4f };
        var bare = new SpidermanFlipper();
        bare.Step(true, true, room, ceilingH, at, () => view, 0, 1000, out _);
        bare.Step(true, true, none, ceilingH, at + 1200, () => view, 0, 1000, out _); // the surfaces are armed again from where the head is
        bool up = bare.Step(true, true, none, ceilingH, at + 1500, Tall(bare, nearCeiling), 0, 1000, out _) && bare.Event == "ceiling" && bare.OnCeiling;
        bool down = bare.Step(true, true, none, ceilingH, at + 3000, Tall(bare, ViewAt(new(0, .3f, -.6f), new(0, 0, -1))), 0, 1000, out _) && bare.Event == "floor" && bare.OnFloor;
        bool noNext = bare.NextWall(0) == SpidermanNext.OneWall && !bare.Step(true, true, none, ceilingH, at + 4500, () => view, 0, 1000, out _) && bare.OnFloor && bare.Active;
        Check(up && down && noNext, "With no walls placed Spiderman still touches the ceiling and the floor, and Next wall does not turn");

        // The buttons: removal works while a gimmick is on (Australian here), placing keeps its guard, the wrist toggle follows the wall count.
        using var w = new MainWindow(connectOnShow: false);
        w.AssumeDriverReady(true);
        w.SelectMode(TeleportMode.SpaceDrag);
        w.SetWristGrid(4, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:Australian", "toggle:Walls"]);
        w.SetWalls(room[..2]);
        w.Act(DashboardAction.Gimmicks);
        w.Act(DashboardAction.GimmickItem);
        w.Act(DashboardAction.GimmickToggle);
        bool australianOn = w.IsGimmickOn && w.ActiveGimmick == Gimmicks.All[0];
        // Walls have no effect in Australian mode: the wrist button is greyed (label as in a mode without walls) and a press changes nothing; the dashboard rows still remove them.
        var greyedToggles = w.WristToggles();
        w.ActivateWrist(w.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Walls));
        bool usable = greyedToggles.IsUnavailable(WristToggle.Walls) && greyedToggles.WallsLabel == "Edit walls" && !Gimmicks.IsUsable(WristToggle.Walls, true, false)
            && w.PanelStateNow is { WallCount: 2, PlacingWalls: false };
        w.Act(DashboardAction.DragWalls);
        bool removed = w.PanelStateNow is { WallCount: 0, PlacingWalls: false } && w.PanelStateNow.Status == "Walls removed." && w.SettingsNow.Walls is { Length: 0 };
        bool greyed = w.WristToggles().IsUnavailable(WristToggle.Walls);
        w.Act(DashboardAction.DragWalls);
        w.Act(DashboardAction.SpidermanWalls);
        bool placingRefused = w.PanelStateNow is { WallCount: 0, PlacingWalls: false, PlacingSpidermanWalls: false } && w.PanelStateNow.Status == "Turn the gimmick off to place walls.";
        w.SetWalls(room);
        w.Act(DashboardAction.SpidermanWalls);
        bool removedFromSpiderman = w.PanelStateNow is { SpidermanWallCount: 0, PlacingSpidermanWalls: false } && w.PanelStateNow.Status == "Walls removed.";
        Check(australianOn && usable && removed && greyed && placingRefused && removedFromSpiderman,
            "While Australian mode is on 'Remove walls' works from both pages (the wrist button is greyed and does nothing), while placing walls is still refused");

        // Spiderman mode on but not started yet (before any tick): removal is refused, or the mode could never start without walls.
        using var s = new MainWindow(connectOnShow: false);
        s.AssumeDriverReady(true);
        s.SetWristGrid(4, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:Spiderman", "toggle:Walls"]);
        s.SetWalls(room);
        s.ActivateWrist(s.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Spiderman));
        bool spidermanOn = s.SpidermanSwitchedOn && !s.SpidermanForTest.Active;
        s.Act(DashboardAction.DragWalls);
        bool starting = s.PanelStateNow is { WallCount: 4 } && s.PanelStateNow.Status == "Spiderman mode is still starting.";
        Check(spidermanOn && starting, "Walls cannot be removed while Spiderman mode is on but has not started ('Spiderman mode is still starting.')");

        // Started: refused while a turn runs ("Wait for the turn to finish."), and with the head untracked on a wall ("Headset tracking is lost."); the walls stay either way.
        var flipper = s.SpidermanForTest;
        flipper.Step(true, true, room, ceilingH, at, () => view, 400, 1000, out _);
        flipper.NextWall(room.Length);
        flipper.Step(true, true, room, ceilingH, at, () => view, 400, 1000, out _);
        s.Act(DashboardAction.DragWalls);
        bool waits = flipper.Turning && s.PanelStateNow is { WallCount: 4 } && s.PanelStateNow.Status == "Wait for the turn to finish.";
        flipper.Step(true, true, room, ceilingH, at + 400, () => view, 400, 1000, out _);
        s.Act(DashboardAction.SpidermanWalls);
        bool untracked = flipper.Active && !flipper.Turning && !flipper.OnFloor && !flipper.OnCeiling && s.PanelStateNow is { WallCount: 4 } && s.PanelStateNow.Status == "Headset tracking is lost.";
        Check(waits && untracked, "Walls stay and a status says why while Spiderman is turning or on a wall with the head untracked");

        // On the floor with the mode on and started: the walls go, Spiderman stays on, and Next wall says there are none.
        using var f = new MainWindow(connectOnShow: false);
        f.AssumeDriverReady(true);
        f.SetWristGrid(4, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:Spiderman", "toggle:Walls"]);
        f.SetWalls(room);
        f.ActivateWrist(f.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Spiderman));
        f.SpidermanForTest.Step(true, true, room, ceilingH, at, () => view, 400, 1000, out _);
        f.Act(DashboardAction.DragWalls); // Spiderman is on and started, walls placed: this press starts Edit walls
        f.Act(DashboardAction.DragWalls); // Remove walls
        bool cleared = f.SpidermanForTest.OnFloor && f.PanelStateNow is { WallCount: 0 } && f.PanelStateNow.Status == "Walls removed." && f.SpidermanSwitchedOn;
        f.Act(DashboardAction.SpidermanNextWall);
        Check(cleared && f.PanelStateNow.Status == "No walls placed.", "Walls can be removed while Spiderman is on the floor (it stays on) and Next wall then says 'No walls placed.'");
    }
}
