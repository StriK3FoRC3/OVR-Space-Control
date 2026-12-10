// Program: self-test checks for placing walls while Spiderman mode is on: the buttons, the refusals, the math under the flip, paused touches and Next, re-arming, the pending wall switch (Cancel, orange track, centred knob) on the three pages.
using System.Numerics;

internal static partial class Program
{
    /// <summary>While walls are placed the switch is pending: "Cancel" instead of "On", a plain orange track, the knob in the middle; after placing the normal On look.</summary>
    private static void PendingWallSwitchChecks()
    {
        var basePanel = new PanelState(true, TeleportMode.SpaceDrag, CircleControls.Default, "", true);
        static Color Sample(Bitmap bitmap, int x, int y) => bitmap.GetPixel(x, y);
        static bool NearOrange(Color c) => Math.Abs(c.R - InterfaceStyle.Pending.R) <= 12 && Math.Abs(c.G - InterfaceStyle.Pending.G) <= 12 && Math.Abs(c.B - InterfaceStyle.Pending.B) <= 12;
        var drag = basePanel with { Mode = TeleportMode.SpaceDrag, Gimmick = 0 };
        var spider = drag with { GimmicksOpen = true, Gimmick = 1 };
        var cases = new (string Name, Func<PanelState, PanelRow> Row, PanelState Idle, PanelState Placing, PanelState Placed)[]
        {
            ("Space Drag", state => DashboardPanel.SpaceDragRows(state).First(row => row.Action == DashboardAction.DragWalls), drag, drag with { PlacingWalls = true }, drag with { WallCount = 2 }),
            ("3D Space Drag", state => DashboardPanel.ModeRows(state).First(row => row.Action == DashboardAction.DragWalls), drag with { Mode = TeleportMode.ControllerTurn }, drag with { Mode = TeleportMode.ControllerTurn, PlacingWalls = true }, drag with { Mode = TeleportMode.ControllerTurn, WallCount = 2 }),
            ("Spiderman", state => DashboardPanel.GimmickRows(state).First(row => row.Action == DashboardAction.SpidermanWalls), spider, spider with { PlacingSpidermanWalls = true }, spider with { SpidermanWallCount = 2 })
        };
        foreach (var (name, rowOf, idle, placing, placed) in cases)
        {
            var row = rowOf(placing);
            Check(row.Kind == RowKind.Switch && row.On && row.Pending && row.Label == "Placing walls" && !rowOf(idle).Pending && !rowOf(placed).Pending && rowOf(placed).On && !rowOf(idle).On,
                $"{name}: the wall switch is pending only while placing (label Placing walls), normal On when walls are placed, Off when none");
            foreach (var (shown, pending) in new[] { (row, true), (rowOf(placed), false) })
            {
                var log = new List<(string Value, int Size)>();
                using var bitmap = new Bitmap(shown.Tile.Right + 20, shown.Tile.Bottom + 20);
                try
                {
                    DashboardPanel.TextLog = log;
                    using var g = Graphics.FromImage(bitmap);
                    g.Clear(Color.Black);
                    DashboardPanel.SwitchTile(g, shown.Tile, shown.Label, shown.On, shown.Enabled, DashboardPanel.ControlTextSize, shown.Value, shown.Pending);
                }
                finally { DashboardPanel.TextLog = null; }
                var track = new Rectangle(shown.Tile.Right - 12 - 48, shown.Tile.Y + (shown.Tile.Height - 28) / 2, 48, 28);
                int midY = track.Y + track.Height / 2;
                bool leftOrange = NearOrange(Sample(bitmap, track.X + 8, midY)) && NearOrange(Sample(bitmap, track.X + 8, midY - 6)), rightOrange = NearOrange(Sample(bitmap, track.Right - 9, midY)) && NearOrange(Sample(bitmap, track.Right - 9, midY + 6));
                var knob = Sample(bitmap, track.X + track.Width / 2, midY);
                var knobRight = Sample(bitmap, track.Right - 3 - 11, midY);
                if (pending)
                    Check(log.Any(t => t.Value == "Cancel") && !log.Any(t => t.Value == "On") && leftOrange && rightOrange && knob.R > 235 && knob.G > 235 && knob.B > 235,
                        $"{name}: while placing the word is Cancel (no On), the track is plain orange left and right of the centred white knob");
                else
                    Check(log.Any(t => t.Value == "On") && !log.Any(t => t.Value == "Cancel") && !NearOrange(Sample(bitmap, track.X + 8, midY)) && knobRight.R > 235 && knobRight.G > 235 && knobRight.B > 235,
                        $"{name}: with walls placed the switch is the normal On look (word On, knob right, no orange)");
            }
        }
    }

    private static void SpidermanPlacingChecks()
    {
        PendingWallSwitchChecks();
        static bool Near(Vector3 a, Vector3 b, float tolerance = .002f) => Vector3.Distance(a, b) < tolerance;
        DragWall[] room =
        [
            new(new(0, 4, -2), new(0, 0, 1)), new(new(2, 4, 0), new(-1, 0, 0)), new(new(0, 4, 2), new(0, 0, -1)), new(new(-2, 4, 0), new(1, 0, 0))
        ];
        DragWall[] none = [];
        const float ceilingH = 2.5f;
        long at = 5_000_000;
        var turnedOrigin = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f)), Vector3.UnitY,
            Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f)), new Vector3(.3f, 0, -.2f));
        SpidermanView ViewAt(float x, float y, float z) => new(turnedOrigin, new(x, y, z), new(0, 0, -1), turnedOrigin.Transform(new(x, y, z)), .3f);

        MainWindow Started(out WristEntry spidermanEntry, out WristEntry wallsEntry)
        {
            var window = new MainWindow(connectOnShow: false);
            window.AssumeDriverReady(true);
            window.SetWristGrid(4, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:Spiderman", "toggle:Walls"]);
            window.SetWalls(room);
            spidermanEntry = window.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Spiderman);
            wallsEntry = window.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Walls);
            window.ActivateWrist(spidermanEntry);
            window.SpidermanForTest.Step(true, true, room, ceilingH, at, () => ViewAt(0, 1.0f, -.6f), 0, 1000, out _);
            window.SetWalls(none);
            return window;
        }

        // On and started: Place walls works from the Spiderman page, the Space Drag page and the wrist toggle (usable at 0 walls); each starts and cancels with the usual texts.
        using var w = Started(out var spidermanEntry, out var wallsEntry);
        bool started = w.SpidermanSwitchedOn && w.SpidermanForTest.Active && w.SpidermanPlacingOk;
        w.Act(DashboardAction.SpidermanWalls);
        bool fromSpiderman = w.PanelStateNow is { PlacingSpidermanWalls: true, PlacingWalls: false } && w.PlacingSpidermanWallsNow && w.PanelStateNow.Status == "Aim the laser at the floor and press Action to place a wall.";
        w.Act(DashboardAction.SpidermanWalls);
        fromSpiderman &= w.PanelStateNow is { PlacingSpidermanWalls: false } && !w.PlacingSpidermanWallsNow && w.PanelStateNow.Status == "Walls cleared.";
        w.Act(DashboardAction.DragWalls);
        bool fromDrag = w.PanelStateNow is { PlacingWalls: true, PlacingSpidermanWalls: false } && w.PlacingWallsNow && w.PanelStateNow.Status == "Aim the laser at the floor and press Action to place a wall.";
        w.Act(DashboardAction.DragWalls);
        fromDrag &= w.PanelStateNow is { PlacingWalls: false } && !w.PlacingWallsNow && w.PanelStateNow.Status == "Walls cleared.";
        bool usableAtZero = !w.WristToggles().IsUnavailable(WristToggle.Walls);
        w.ActivateWrist(wallsEntry);
        bool fromWrist = usableAtZero && w.PanelStateNow.PlacingWalls && w.PlacingWallsNow && w.WristToggleOn(WristToggle.Walls);
        w.ActivateWrist(wallsEntry);
        fromWrist &= !w.PanelStateNow.PlacingWalls && !w.WristToggleOn(WristToggle.Walls);
        Check(started && fromSpiderman && fromDrag && fromWrist, "Placing walls works while Spiderman mode is on and started: from its page, the Space Drag page and the wrist toggle (usable with no walls)");

        // Refused: not started yet, Australian on, rolling back after the gimmick went off. The old messages stay.
        using var n = new MainWindow(connectOnShow: false);
        n.AssumeDriverReady(true);
        n.SetWristGrid(4, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:Spiderman", "toggle:Australian"]);
        n.SetWalls(room);
        n.ActivateWrist(n.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Spiderman));
        n.SetWalls(none);
        n.Act(DashboardAction.SpidermanWalls);
        bool notStarted = !n.SpidermanPlacingOk && n.PanelStateNow is { PlacingSpidermanWalls: false } && n.PanelStateNow.Status == "Spiderman mode is still starting.";
        n.Act(DashboardAction.DragWalls);
        notStarted &= n.PanelStateNow is { PlacingWalls: false } && n.PanelStateNow.Status == "Spiderman mode is still starting.";
        n.ActivateWrist(n.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Australian));
        n.Act(DashboardAction.SpidermanWalls);
        bool australian = n.AustralianSwitchedOn && !n.SpidermanSwitchedOn && n.PanelStateNow is { PlacingSpidermanWalls: false } && n.PanelStateNow.Status == "Turn the gimmick off to place walls.";
        n.Act(DashboardAction.DragWalls);
        australian &= n.PanelStateNow is { PlacingWalls: false } && !n.PlacingWallsNow;

        using var back = Started(out var backEntry, out _);
        back.ActivateWrist(backEntry); // off: the flipper still owns the flip until it is upright
        back.Act(DashboardAction.DragWalls);
        bool rollingBack = back.SpidermanForTest.Active && !back.SpidermanSwitchedOn && !back.SpidermanPlacingOk && back.PanelStateNow is { PlacingWalls: false } && back.PanelStateNow.Status == "Wait until the space is turned back to place walls.";
        back.Act(DashboardAction.SpidermanWalls);
        rollingBack &= back.PanelStateNow is { PlacingSpidermanWalls: false } && back.PanelStateNow.Status == "Turn the gimmick off to place walls.";
        Check(notStarted && australian && rollingBack, "Placing is refused while Spiderman has not started ('still starting'), with Australian mode on and while the space turns back, with the old messages");

        // The wall under the flip: the poses are standing ones (turned by the flip, then the calibration), the wall lands where the ray meets Y = 0.
        static Matrix34 Pose(Vector3 position, Vector3 forward, Vector3 up)
        {
            Vector3 z = -Vector3.Normalize(forward), x = Vector3.Normalize(Vector3.Cross(up, z));
            return Matrix34.FromBasis(x, Vector3.Cross(z, x), z, position);
        }
        // The tracked (raw) pose of the user whose standing pose is `standing` once the driver's flip has turned it.
        Matrix34 RawFor(Matrix34 standing, SpaceFlip flip)
        {
            var inverse = Quaternion.Conjugate(flip.Rotation);
            Vector3 Axis(Vector3 axis) => Vector3.Transform(turnedOrigin.Rotate(standing.Rotate(axis)), inverse);
            return Matrix34.FromBasis(Axis(Vector3.UnitX), Axis(Vector3.UnitY), Axis(Vector3.UnitZ), Vector3.Transform(turnedOrigin.Transform(standing.Position) - flip.Translation, inverse));
        }
        Matrix34 StandingFrom(Matrix34 raw, SpaceFlip flip)
        {
            Vector3 Axis(Vector3 axis) => turnedOrigin.Unrotate(flip.Rotate(raw.Rotate(axis)));
            return Matrix34.FromBasis(Axis(Vector3.UnitX), Axis(Vector3.UnitY), Axis(Vector3.UnitZ), turnedOrigin.Unrotate(flip.Apply(raw.Position) - turnedOrigin.Position));
        }
        bool LandsOnTheFloorRay(Matrix34 head, Matrix34 controller, SpaceFlip flip)
        {
            var rawHead = RawFor(head, flip);
            var rawController = RawFor(controller, flip);
            var (_, valid, wall) = MainWindow.WallFromAim(StandingFrom(rawHead, flip), StandingFrom(rawController, flip), true);
            Vector3 from = controller.Position, direction = Vector3.Normalize(controller.Forward);
            Vector3 hit = from + direction * (-from.Y / direction.Y);
            Vector3 center = new(hit.X, 4, hit.Z);
            Vector3 normal = Vector3.Normalize(new Vector3(direction.X, 0, direction.Z));
            if (Vector3.Dot(head.Position - center, normal) < 0) normal = -normal;
            bool right = valid && wall is { } placed && Near(placed.Center, center) && Near(placed.Normal, normal) && MathF.Abs(placed.Distance(hit)) < .002f && placed.Normal.Y == 0;
            // Read in the raw tracking space (no flip taken into account) the same poses would put it somewhere else: the flip matters.
            var (_, _, naive) = MainWindow.WallFromAim(rawHead, rawController, true);
            return right && (naive is null || Vector3.Distance(naive.Value.Center, center) > .1f);
        }
        var headOnFloor = Pose(new(.1f, 1.6f, .2f), new(0, 0, -1), Vector3.UnitY);
        var handOnFloor = Pose(new(.3f, 1.2f, -.1f), new(.3f, -.5f, -.8f), Vector3.UnitY);
        var yaw = SpaceFlip.None.Turned(turnedOrigin.Transform(headOnFloor.Position), Quaternion.CreateFromAxisAngle(Vector3.UnitY, .7f));
        yaw = yaw with { Translation = yaw.Translation + new Vector3(.2f, 0, -.1f) };
        bool onFloorYawed = LandsOnTheFloorRay(headOnFloor, handOnFloor, yaw);
        // On the ceiling (the world rolled 180 degrees about the head): the head hangs below the ceiling plane, upside down, the hand reaches "up" at the floor.
        var headOnCeiling = Pose(new(-.2f, ceilingH - 1.6f, .3f), new(0, 0, -1), -Vector3.UnitY);
        var handOnCeiling = Pose(new(.1f, ceilingH - 1.9f, .1f), new(-.4f, -.5f, -.6f), -Vector3.UnitY);
        var roll = SpaceFlip.Australian(turnedOrigin, headOnCeiling.Position, 0);
        bool onCeilingRolled = LandsOnTheFloorRay(headOnCeiling, handOnCeiling, roll);
        var (_, validFlat, flat) = MainWindow.WallFromAim(headOnFloor, Pose(new(.3f, 1.2f, -.1f), new(.3f, .5f, -.8f), Vector3.UnitY), true); // aimed up: no floor point, not valid
        Check(onFloorYawed && onCeilingRolled && !validFlat && flat is not null,
            "Under Spiderman's flip (a held yaw with a shift on the floor, the 180 degree roll on the ceiling) a placed wall lands where the standing-coordinate ray meets Y = 0, facing the head, upright");

        // Touching a wall and Next are paused while placing; floor and ceiling touches still work; after finishing the walls are armed from the head again.
        var wallNear = new DragWall(new(0, 4, -.9f), new(0, 0, 1)); // 0.3 m from a head at z = -0.6
        var pausedFlip = new SpidermanFlipper();
        pausedFlip.Step(true, true, room, ceilingH, at, () => ViewAt(0, 1.0f, -.6f), 0, 1000, out _);
        pausedFlip.WallsPaused = true;
        bool noGrab = !pausedFlip.Step(true, true, room, ceilingH, at + 1500, () => ViewAt(0, 1.0f, -1.8f), 0, 1000, out _) && !pausedFlip.Turning && pausedFlip.OnFloor;
        bool ceilingWorks = pausedFlip.Step(true, true, room, ceilingH, at + 1600, () => ViewAt(0, 2.2f, -.6f), 0, 1000, out _) && pausedFlip.Event == "ceiling" && pausedFlip.OnCeiling;
        var grows = new SpidermanFlipper();
        DragWall[] farWall = [new(new(0, 4, -3), new(0, 0, 1))]; // far from the head: armed
        DragWall[] placed = [wallNear]; // same length, now 0.3 m from the head
        grows.Step(true, true, farWall, ceilingH, at, () => ViewAt(0, 1.0f, -.6f), 0, 1000, out _);
        grows.WallsPaused = true;
        bool pausedGrowing = !grows.Step(true, true, placed, ceilingH, at + 1500, () => ViewAt(0, 1.0f, -.6f), 0, 1000, out _) && !grows.Turning;
        grows.WallsPaused = false;
        // Without the re-arm on resuming, the old "armed" flag of the far wall would let the near wall grab the user here.
        bool rearmed = !grows.Step(true, true, placed, ceilingH, at + 1600, () => ViewAt(0, 1.0f, -.6f), 0, 1000, out _) && !grows.Turning && grows.OnFloor && grows.Event is null;
        grows.Step(true, true, placed, ceilingH, at + 1700, () => ViewAt(0, 1.0f, 1.0f), 0, 1000, out _); // far enough to be armed
        bool touchesAfter = grows.Step(true, true, placed, ceilingH, at + 1800, () => ViewAt(0, 1.0f, -.6f), 0, 1000, out _) && grows.Event == "touch" && grows.Turning == false && !grows.OnFloor;
        Check(noGrab && ceilingWorks && pausedGrowing && rearmed && touchesAfter,
            "While placing, touching a wall is paused (the list may grow) but the ceiling still works; after placing the walls are armed from the head, so a wall 0.3 m away does not grab, and a later touch does");

        // The window: Next waits ("Finish placing walls first."), the flipper's pause follows the placing flags, Reset (finish) lets Next work again.
        using var p = Started(out _, out _);
        p.SetWalls(room[..1]);
        p.SetWalls(none);
        p.Act(DashboardAction.SpidermanWalls);
        p.UpdateSpidermanForTest();
        bool pausedNow = p.SpidermanForTest.WallsPaused;
        p.Act(DashboardAction.SpidermanNextWall);
        bool nextWaits = p.PanelStateNow.Status == "Finish placing walls first.";
        p.FinishPlacingForTests(true);
        p.UpdateSpidermanForTest();
        bool finished = !p.PlacingSpidermanWallsNow && !p.SpidermanForTest.WallsPaused && p.PanelStateNow.Status == "Wall placing cancelled.";
        p.Act(DashboardAction.SpidermanNextWall);
        bool nextWorks = p.PanelStateNow.Status == "No walls placed.";
        p.SetWalls(room[..2]);
        p.Act(DashboardAction.SpidermanNextWall);
        nextWorks &= p.SpidermanForTest.OnFloor && p.PanelStateNow.Status != "Finish placing walls first."; // accepted: the next tick turns
        Check(pausedNow && nextWaits && finished && nextWorks, "While placing walls Next wall waits ('Finish placing walls first.') and touches pause; after Reset they work again");

        // Spiderman off while placing cancels placing, the walls placed so far stay and placing does not come back after the roll-back; on while placing keeps the old rule.
        using var off = Started(out var offEntry, out var offWalls);
        off.ActivateWrist(offWalls);
        off.SetWalls(room[..2]); // two walls placed so far
        bool placingNow = off.PanelStateNow.PlacingWalls && off.PlacingWallsNow;
        off.ActivateWrist(offEntry);
        off.SpidermanForTest.Stop(); // the roll-back is over
        bool cancelled = placingNow && off.PanelStateNow is { PlacingWalls: false, PlacingSpidermanWalls: false, WallCount: 2 } && !off.PlacingWallsNow && !off.PlacingSpidermanWallsNow;
        using var on = new MainWindow(connectOnShow: false);
        on.AssumeDriverReady(true);
        on.SetWristGrid(4, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:Spiderman", "toggle:Walls"]);
        on.SetWalls(none);
        on.Act(DashboardAction.SpidermanWalls);
        on.SetWalls(room[..2]);
        on.ActivateWrist(on.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Spiderman));
        bool clearedOnStart = on.SpidermanSwitchedOn && on.PanelStateNow is { PlacingSpidermanWalls: false, PlacingWalls: false, SpidermanWallCount: 2 };
        Check(cancelled && clearedOnStart, "Turning Spiderman off while placing cancels it (the walls stay, it never resumes); turning it on while placing clears the placing and keeps the walls");

        // The wrist toggle follows placing started from the Spiderman page: it shows "Cancel" and on, and a press cancels like the page button (it does not switch to the other list).
        using var cross = Started(out _, out var crossWalls);
        cross.Act(DashboardAction.SpidermanWalls);
        cross.SetWalls(room[..2]); // two walls placed so far
        bool wristShows = cross.WristToggleOn(WristToggle.Walls) && cross.WristToggles().WallsLabel == DashboardPanel.WallButtonText(true, 2);
        cross.ActivateWrist(crossWalls);
        bool wristCancels = wristShows && !cross.PanelStateNow.PlacingWalls && !cross.PanelStateNow.PlacingSpidermanWalls && cross.PanelStateNow.Status == "Walls cleared." && cross.PanelStateNow.SpidermanWallCount == 0;
        Check(wristCancels, "The wrist Walls toggle shows and cancels placing that was started from Spiderman's page");

        // Cancel still works while placing is stalled (the driver dropped and Spiderman rolls back).
        using var stall = Started(out _, out _);
        stall.Act(DashboardAction.DragWalls);
        stall.SetWalls(room[..2]);
        stall.SetSpidermanReturningForTest(true);
        stall.Act(DashboardAction.DragWalls);
        bool stalledCancel = !stall.PanelStateNow.PlacingWalls && !stall.PanelStateNow.PlacingSpidermanWalls && stall.PanelStateNow.WallCount == 0;
        Check(stalledCancel, "Cancel works while placing is stalled by a roll-back");

        // Spiderman mode without any wall: the wrist button turns it on (not shown unavailable), the walls button waits only until the start has settled, then places two walls, and a touch / Next turns onto them.
        string[] bareSlots = [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:Spiderman", "toggle:Walls", "toggle:NextWall"];
        MainWindow Bare(out WristEntry spiderEntry, out WristEntry wallsButton)
        {
            var window = new MainWindow(connectOnShow: false);
            window.AssumeDriverReady(true);
            window.SetWristGrid(4, 2, bareSlots);
            spiderEntry = window.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Spiderman);
            wallsButton = window.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Walls);
            return window;
        }
        using var bare = Bare(out var bareSpider, out var bareWalls);
        bool shownUsable = bare.SpidermanCannotStart is null && !bare.WristToggles().IsUnavailable(WristToggle.Spiderman) && bare.PanelStateNow.WallCount == 0;
        bare.ActivateWrist(bareSpider);
        bool onNoWalls = bare.SpidermanSwitchedOn && bare.PanelStateNow.Status == "Spiderman mode on. Place walls, then walk to one or press Next wall." && !bare.WristToggles().IsUnavailable(WristToggle.Walls) && bare.WristToggles().WallsLabel == "Place walls";
        bare.ActivateWrist(bareWalls); // the start has not run yet: it waits and says why
        bool waitsFirst = !bare.PlacingWallsNow && bare.PanelStateNow is { PlacingWalls: false } && bare.PanelStateNow.Status == "Spiderman mode is still starting.";
        bare.SpidermanForTest.Step(true, true, none, ceilingH, at, () => ViewAt(0, 1.0f, -.6f), 0, 1000, out _); // the start (a tick)
        bool startedBare = bare.SpidermanForTest.Active && bare.SpidermanForTest.OnFloor && bare.SpidermanPlacingOk;
        bare.ActivateWrist(bareWalls);
        bool placingBare = bare.PlacingWallsNow && bare.PanelStateNow.PlacingWalls && bare.WristToggles().WallsLabel == "Cancel" && bare.WristToggleOn(WristToggle.Walls);
        bare.UpdateSpidermanForTest();
        bare.WallPlaceForTest(room[0]);
        bare.WallPlaceForTest(room[1]);
        bare.FinishPlacingForTests(false);
        bare.UpdateSpidermanForTest();
        bool twoPlaced = bare.PanelStateNow is { WallCount: 2, PlacingWalls: false } && !bare.PlacingWallsNow && bare.WristToggles().WallsLabel == "Edit walls";
        // A touch: the walls are armed from the head again, then the head reaches wall 0 (z = -2).
        var touchFlipper = bare.SpidermanForTest;
        bool armedFirst = !touchFlipper.Step(true, true, room[..2], ceilingH, at + 3000, () => ViewAt(0, 1.0f, -.6f), 0, 1000, out _) && touchFlipper.OnFloor;
        bool touched = touchFlipper.Step(true, true, room[..2], ceilingH, at + 3100, () => ViewAt(0, 1.0f, -1.8f), 0, 1000, out _) && touchFlipper.Event == "touch" && !touchFlipper.OnFloor && touchFlipper.Wall == 0;
        Check(shownUsable && onNoWalls && waitsFirst && startedBare && placingBare && twoPlaced && armedFirst && touched,
            "Spiderman mode with no walls: the wrist button turns it on, the walls button says 'still starting' until the start has run, then places two walls, and touching one turns onto it");

        // Next wall after placing: from the floor it turns to the wall the user faces; with no walls it still says 'No walls placed.'.
        using var nextBare = Bare(out var nextSpider, out var nextWalls);
        nextBare.ActivateWrist(nextSpider);
        nextBare.SpidermanForTest.Step(true, true, none, ceilingH, at, () => ViewAt(0, 1.0f, -.6f), 0, 1000, out _);
        nextBare.Act(DashboardAction.SpidermanNextWall);
        bool noWallsNext = nextBare.PanelStateNow.Status == "No walls placed." && !nextBare.SpidermanForTest.Turning;
        nextBare.ActivateWrist(nextWalls);
        nextBare.UpdateSpidermanForTest();
        nextBare.WallPlaceForTest(room[0]);
        nextBare.WallPlaceForTest(room[1]);
        nextBare.FinishPlacingForTests(false);
        nextBare.UpdateSpidermanForTest();
        nextBare.Act(DashboardAction.SpidermanNextWall);
        bool nextTurns = nextBare.PanelStateNow.Status != "No walls placed." && nextBare.SpidermanForTest.Step(true, true, room[..2], ceilingH, at + 3000, () => ViewAt(0, 1.0f, -.6f), 0, 1000, out _) &&
            nextBare.SpidermanForTest.Event == "next" && !nextBare.SpidermanForTest.OnFloor;
        Check(noWallsNext && nextTurns, "With no walls Next wall says 'No walls placed.'; after placing two walls Next wall turns onto one, as if they had been there from the start");

        // Turning it off from the 0-wall state (also in the middle of placing) leaves nothing stuck.
        using var offBare = Bare(out var zeroSpider, out var zeroWalls);
        offBare.ActivateWrist(zeroSpider);
        offBare.SpidermanForTest.Step(true, true, none, ceilingH, at, () => ViewAt(0, 1.0f, -.6f), 0, 1000, out _);
        offBare.ActivateWrist(zeroWalls);
        bool placingThenOff = offBare.PlacingWallsNow;
        offBare.ActivateWrist(zeroSpider);
        offBare.UpdateSpidermanForTest();
        offBare.SpidermanForTest.Step(false, true, none, ceilingH, at + 500, () => ViewAt(0, 1.0f, -.6f), 0, 1000, out _);
        bool cleanOff = placingThenOff && !offBare.SpidermanSwitchedOn && !offBare.IsGimmickOn && !offBare.SpidermanForTest.Active && !offBare.SpidermanForTest.WallsPaused && !offBare.PlacingWallsNow && !offBare.PlacingSpidermanWallsNow &&
            offBare.PanelStateNow is { PlacingWalls: false, PlacingSpidermanWalls: false, WallCount: 0 } && !offBare.WristToggleOn(WristToggle.Walls);
        using var noDriver = new MainWindow(connectOnShow: false);
        noDriver.Act(DashboardAction.GimmickToggle + Gimmicks.SpidermanPage);
        bool stillNeedsDriver = !noDriver.SpidermanSwitchedOn && noDriver.SpidermanCannotStart is { } why && why.Contains("SteamVR driver") && noDriver.PanelStateNow.Status == why;
        Check(cleanOff && stillNeedsDriver, "Turning Spiderman mode off from the 0-wall state (also while placing) leaves no stuck state; without the driver it is still refused");
    }
}
