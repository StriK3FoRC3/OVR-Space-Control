// Program: self-test checks for the wrist's walls button greyed out in modes without walls, and the new wrist button Upright (catalog, layout, never on, greyed with a gimmick, the eased turn, refusals, no fold, no stuck state).
using System.Numerics;

internal static partial class Program
{
    private static void TestUpright()
    {
        static bool Near(Vector3 a, Vector3 b, float tolerance = 1e-4f) => Vector3.Distance(a, b) < tolerance;
        static bool Same(Quaternion a, Quaternion b) => MathF.Abs(Quaternion.Dot(a, b)) > .99999f;
        static float Rad(float degrees) => degrees * MathF.PI / 180f;

        // Change A: the pure rule.
        Check(!Gimmicks.IsUsable(WristToggle.Walls, false, false, wallsMode: false) &&
            Gimmicks.IsUsable(WristToggle.Walls, false, false, wallsMode: true) && Gimmicks.IsUsable(WristToggle.Walls, false, false, wallsMode: false, placing: true) &&
            Gimmicks.IsUsable(WristToggle.Walls, true, true, wallsMode: false) && !Gimmicks.IsUsable(WristToggle.Walls, true, false, wallsMode: false) &&
            !Gimmicks.IsUsable(WristToggle.Walls, true, false, wallsMode: true) && Gimmicks.IsUsable(WristToggle.Walls, true, false, wallsMode: false, placing: true) && Gimmicks.IsUsable(WristToggle.FloorBounce, false, false, wallsMode: false),
            "The walls button needs a wall mode with no gimmick on; with a gimmick on only Spiderman mode (walls do nothing in Australian mode and Direct Walk); placing keeps it usable; the other toggles are unchanged");

        string[] slots = [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:Walls", "toggle:Upright", "toggle:Spiderman"];
        using var window = new MainWindow(connectOnShow: false);
        window.AssumeDriverReady(true);
        window.SetWristGrid(5, 2, slots);
        int wallsSlot = Array.FindIndex(window.WristSlotsNow, key => key == "toggle:Walls");
        int uprightSlot = Array.FindIndex(window.WristSlotsNow, key => key == "toggle:Upright");
        DragWall[] room = [new(new(0, 4, -2), new(0, 0, 1)), new(new(2, 4, 0), new(-1, 0, 0))];
        window.SetWalls(room);
        foreach (var mode in new[] { TeleportMode.Teleport, TeleportMode.Circle, TeleportMode.Sweep, TeleportMode.Custom, TeleportMode.Flight, TeleportMode.SpaceDrag, TeleportMode.SpaceDrag3D })
        {
            window.SelectMode(mode);
            var toggles = window.WristToggles();
            bool wallMode = mode is TeleportMode.SpaceDrag or TeleportMode.SpaceDrag3D;
            Check(toggles.IsUnavailable(WristToggle.Walls) == !wallMode && toggles.IsOn(WristToggle.Walls) == wallMode && (window.WristHoverable(wallsSlot, toggles) == -1) == !wallMode,
                $"The walls button is {(wallMode ? "usable and lit" : "greyed, not lit and not hoverable")} in {mode} with walls placed");
        }
        window.SelectMode(TeleportMode.Flight);
        int wallCount = window.PanelStateNow.WallCount;
        string statusBefore = window.PanelStateNow.Status;
        window.ClickWristSlotForTest(wallsSlot);
        Check(window.PanelStateNow.WallCount == wallCount && window.PanelStateNow.Status == statusBefore && !window.PlacingWallsNow, "A click on the greyed walls button changes nothing");
        using var placing = new MainWindow(connectOnShow: false);
        placing.AssumeDriverReady(true);
        placing.SetWristGrid(5, 2, slots);
        placing.SelectMode(TeleportMode.SpaceDrag);
        placing.Act(DashboardAction.DragWalls); // no walls: start placing
        bool started = placing.PlacingWallsNow && !placing.WristToggles().IsUnavailable(WristToggle.Walls);
        placing.SelectMode(TeleportMode.Flight); // a placement can always be cancelled from the wrist, whatever the mode
        bool stillPlacing = placing.PlacingWallsNow, stillUsable = !placing.WristToggles().IsUnavailable(WristToggle.Walls);
        placing.ClickWristSlotForTest(Array.FindIndex(placing.WristSlotsNow, key => key == "toggle:Walls"));
        Check(started && stillPlacing && stillUsable && !placing.PlacingWallsNow, "While walls are being placed the walls button stays usable in any mode, and a click on it cancels the placement");
        WristWallsGimmickChecks(room);

        // Change B: catalog, layout, never on, greyed with a gimmick.
        Check(WristMenu.Toggles[^7].Toggle == WristToggle.Upright && Enum.GetValues<WristToggle>()[^10] == WristToggle.Upright && WristEntry.ForToggle(WristMenu.Toggles.Length - 7).Key == "toggle:Upright" &&
            !WristLayout.DefaultSlots().Contains("toggle:Upright") && WristLayout.Palette(WristLayout.DefaultSlots(), null).Any(entry => entry.Toggle == WristToggle.Upright),
            "Upright is the toggle before Smooth reset in the catalog (Smooth reset, Offset and the four Roll buttons follow), optional (not in the default layout) and in the editor list");
        var oldLayout = WristLayout.Create(["SpaceDrag", "Flight", "toggle:Walls", null], 2, 2);
        var newLayout = WristLayout.Create(["SpaceDrag", "toggle:Upright", null, null], 2, 2);
        Check(oldLayout.Entries.Count == 3 && newLayout.Entries.Count == 2 && newLayout.Entries[1].Toggle == WristToggle.Upright &&
            WristLayout.Normalize(["Flight", "toggle:Upright", null, null], 2, 2, null).SequenceEqual(["Flight", "toggle:Upright", null, null]),
            "An old layout without Upright loads and a layout with it keeps it");
        window.SelectMode(TeleportMode.Flight);
        var shown = window.WristToggles();
        Check(!window.WristToggleOn(WristToggle.Upright) && !shown.IsOn(WristToggle.Upright) && !shown.IsUnavailable(WristToggle.Upright) && window.WristHoverable(uprightSlot, shown) == uprightSlot,
            "Upright is a button: never on, usable in a mode with no gimmick");
        window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
        var greyed = window.WristToggles();
        Check(window.IsGimmickOn && greyed.IsUnavailable(WristToggle.Upright) && !greyed.IsOn(WristToggle.Upright) && window.WristHoverable(uprightSlot, greyed) == -1,
            "Upright is greyed while a gimmick is on");
        window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);

        // The eased turn.
        var up = Vector3.UnitY;
        var from = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(up, .8f) * Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(1, 0, .4f)), Rad(70)));
        var to = MainWindow.UprightPart(up, from);
        Check(Same(MainWindow.EasedTurn(from, to, 0, MainWindow.UprightTurnMs), from) && Same(MainWindow.EasedTurn(from, to, MainWindow.UprightTurnMs, MainWindow.UprightTurnMs), to) &&
            Same(MainWindow.EasedTurn(from, to, 5000, MainWindow.UprightTurnMs), to) && Same(MainWindow.EasedTurn(from, to, 10, 0), to) && MainWindow.TiltAngle(up, to) < 1e-3f &&
            Same(MainWindow.UprightPart(up, to), to),
            "The turn starts at the tilt, ends exactly on the upright part (tilt 0, yaw kept) at 300 ms and is done at once for no time");

        // An emulated run in the driver (its two formulas): the head stays, the tilt only goes down, nothing is folded or reset.
        static (Vector3 Translation, Quaternion Rotation) Driver(Vector3 translation, Quaternion rotation, Vector3 rawHead, Quaternion rawOrientation, Quaternion target)
        {
            var next = Quaternion.Normalize(target * Quaternion.Inverse(rawOrientation));
            return (translation + Vector3.Transform(rawHead, rotation) - Vector3.Transform(rawHead, next), next);
        }
        var raw = new Vector3(.1f, 1.7f, -.3f);
        var rawTurn = Quaternion.CreateFromYawPitchRoll(.3f, .1f, 0);
        var turn = from;
        var shift = raw + up * 1.2f - Vector3.Transform(raw, from);
        var seen = Vector3.Transform(raw, turn) + shift;
        float lastTilt = MainWindow.TiltAngle(up, turn);
        bool onlyDown = true, headStays = true;
        for (long ms = 0; ms <= MainWindow.UprightTurnMs + 20; ms += 10)
        {
            var wanted = MainWindow.EasedTurn(from, to, ms, MainWindow.UprightTurnMs);
            (shift, turn) = Driver(shift, turn, raw, rawTurn, MainWindow.LevelTarget(wanted, turn, Quaternion.Normalize(turn * rawTurn)));
            float tilt = MainWindow.TiltAngle(up, turn);
            onlyDown &= tilt <= lastTilt + 1e-3f;
            lastTilt = tilt;
            headStays &= Near(Vector3.Transform(raw, turn) + shift, seen, 1e-3f);
        }
        Check(onlyDown && headStays && Same(turn, to) && MainWindow.TiltAngle(up, turn) < 1e-3f,
            "Through an emulated run the tilt only goes down, the head the apps see stays in place and the driver ends on the upright part with the yaw kept");

        // Refusals.
        float tilted = Rad(30);
        Check(MainWindow.UprightRefusal(true, false, false, tilted) == "Release Action to turn upright." && MainWindow.UprightRefusal(true, true, true, 0) == "Release Action to turn upright." &&
            MainWindow.UprightRefusal(false, true, true, 0) == "Stop the pattern to turn upright." && MainWindow.UprightRefusal(false, true, false, tilted) == "Stop the pattern to turn upright." &&
            MainWindow.UprightRefusal(false, false, true, tilted) == "Wait until the space is turned back." && MainWindow.UprightRefusal(false, false, false, 0) == "Already upright." &&
            MainWindow.UprightRefusal(false, false, false, MainWindow.LevelTiltRad) == "Already upright." && MainWindow.UprightRefusal(false, false, false, tilted) is null,
            "Upright is refused while an action or a pattern runs, while a gimmick turns back and with no tilt (in that order); otherwise it may start");
        // The live path (driver stand-in, greyed click, refusals, drops, hover) is in Program.SelfTests.UprightLive.cs.
    }

    /// <summary>The wrist walls button with a gimmick on: greyed in Australian mode and Direct Walk (walls have no effect there), usable in Spiderman mode, unchanged in Flight mode.</summary>
    private static void WristWallsGimmickChecks(DragWall[] room)
    {
        string[] slots = [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:Walls", "toggle:Australian", "toggle:DirectWalk", "toggle:Spiderman"];
        foreach (var (name, page) in new[] { ("Australian mode", Gimmicks.AustralianPage), ("Direct Walk", Gimmicks.DirectWalkPage) })
        {
            using var w = new MainWindow(connectOnShow: false);
            w.AssumeDriverReady(true);
            w.SetWristGrid(5, 2, slots);
            w.SelectMode(TeleportMode.SpaceDrag);
            int wallsSlot = Array.FindIndex(w.WristSlotsNow, key => key == "toggle:Walls");
            w.SetWalls(room[..2]);
            w.Act(DashboardAction.GimmickToggle + page);
            var withWalls = w.WristToggles();
            bool greyedWith = w.IsGimmickOn && withWalls.IsUnavailable(WristToggle.Walls) && withWalls.WallsLabel == "Edit walls" && w.WristHoverable(wallsSlot, withWalls) == -1;
            w.ClickWristSlotForTest(wallsSlot);
            bool unchanged = w.PanelStateNow is { WallCount: 2, PlacingWalls: false, PlacingSpidermanWalls: false, EditingWalls: false } && !w.EditingWalls && !w.PlacingWallsNow;
            w.SetWalls([]);
            var none = w.WristToggles();
            bool greyedNone = none.IsUnavailable(WristToggle.Walls) && none.WallsLabel == "Place walls";
            w.ClickWristSlotForTest(wallsSlot);
            unchanged &= w.PanelStateNow is { WallCount: 0, PlacingWalls: false, PlacingSpidermanWalls: false } && !w.PlacingWallsNow;
            Check(greyedWith && unchanged && greyedNone,
                $"{name} on: the wrist walls button is greyed and not hoverable, reads Edit walls with 2 walls and Place walls with none (never Remove walls), and a press changes nothing");
        }

        using var spider = new MainWindow(connectOnShow: false);
        spider.AssumeDriverReady(true);
        spider.SetWristGrid(5, 2, slots);
        spider.SelectMode(TeleportMode.SpaceDrag);
        spider.SetWalls(room[..2]);
        spider.Act(DashboardAction.GimmickToggle + Gimmicks.SpidermanPage);
        var spiderToggles = spider.WristToggles();
        bool spiderUsable = spider.SpidermanSwitchedOn && !spiderToggles.IsUnavailable(WristToggle.Walls) && spiderToggles.WallsLabel == "Remove walls"; // on, not started: editing waits
        using var flight = new MainWindow(connectOnShow: false);
        flight.AssumeDriverReady(true);
        flight.SetWristGrid(5, 2, slots);
        flight.SelectMode(TeleportMode.Flight);
        flight.SetWalls(room[..2]);
        var flightToggles = flight.WristToggles();
        bool flightSame = !flight.IsGimmickOn && flightToggles.IsUnavailable(WristToggle.Walls) && flightToggles.WallsLabel == "Edit walls";
        Check(spiderUsable && flightSame && Gimmicks.IsUsable(WristToggle.Walls, true, true) && !Gimmicks.IsUsable(WristToggle.Walls, true, false) && Gimmicks.IsUsable(WristToggle.Walls, true, false, placing: true),
            "Spiderman mode on: the wrist walls button stays usable (Remove walls while editing waits); Flight Mode with no gimmick: greyed, Edit walls, as before");
    }
}
