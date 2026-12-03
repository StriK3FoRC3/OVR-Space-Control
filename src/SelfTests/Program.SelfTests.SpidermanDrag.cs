// Program: self-test checks for round 2 of Spiderman mode: optional walls and the placing controls, Space Drag settings on the gimmick pages and while a gimmick is on,
// turning about the wall's normal, Show boundaries, wall walk.
using System.Numerics;

internal static partial class Program
{
    private static void SpidermanRound2Checks(string savedPath)
    {
        static bool Near(Vector3 a, Vector3 b, float tolerance = .001f) => Vector3.Distance(a, b) < tolerance;
        // Stick block re-apply schedule: every 150 ms for 3 s after the dashboard closed (the first one at once), then no more until the next close or focus event.
        {
            bool early = StickLock.ReassertDue(1000, 1000, 0) && !StickLock.ReassertDue(1000, 1149, 1);
            bool dense = StickLock.ReassertDue(1000, 1150, 1) && StickLock.ReassertDue(1000, 1300, 2) && StickLock.ReassertDue(1000, 4000, 20);
            bool count = StickLock.ReassertCount == 21 && !StickLock.ReassertDue(1000, 99999, 21) && !StickLock.ReassertDue(1000, 99999, -1);
            bool newClose = !StickLock.ReassertDue(5000, 5100, 1) && StickLock.ReassertDue(5000, 5150, 1);
            Check(early && dense && count && newClose, "The stick block is re-applied every 150 ms for 3 s after the dashboard closes, the first one at once");
        }
        StickLockChecks();
        DragWall[] room =
        [
            new(new(0, 4, -2), new(0, 0, 1)), new(new(2, 4, 0), new(-1, 0, 0)), new(new(0, 4, 2), new(0, 0, -1)), new(new(-2, 4, 0), new(1, 0, 0))
        ];

        // Any number of walls from 1 to 4 is valid: Space Drag's walls block with one, two or three; Spiderman starts with one.
        using var few = new MainWindow(connectOnShow: false);
        few.AssumeDriverReady(true);
        bool blocks = !few.WallsBlock;
        foreach (int count in new[] { 1, 2, 3, 4 })
        {
            few.SetWalls(room[..count]);
            blocks &= few.WallsBlock && few.PanelStateNow.WallCount == count;
        }
        few.SetSpidermanWalls(room[..1]);
        bool oneIsEnough = few.SpidermanCannotStart is null;
        few.SetSpidermanWalls([]);
        Check(blocks && oneIsEnough && few.SpidermanCannotStart is not null,
            "Space Drag's walls block with any count from 1 to 4, and Spiderman mode starts with just one wall");

        // Reset while placing ends it: the walls placed so far stay, with the status.
        few.SetWalls(room[..2]);
        few.FinishPlacingForTests(false);
        bool twoStay = few.PanelStateNow is { PlacingWalls: false, WallCount: 2 } && few.PanelStateNow.Status == "2 walls placed.";
        few.SetWalls(room[..1]);
        few.FinishPlacingForTests(false);
        bool oneStays = few.PanelStateNow is { WallCount: 1 } && few.PanelStateNow.Status == "1 wall placed.";
        few.SetWalls([]);
        few.FinishPlacingForTests(false);
        bool none = few.PanelStateNow.Status == "Wall placing cancelled.";
        few.Act(DashboardAction.SpidermanWalls);
        few.SetSpidermanWalls(room[..3]);
        few.FinishPlacingForTests(true);
        bool spidermanStays = few.PanelStateNow is { PlacingSpidermanWalls: false, SpidermanWallCount: 3 } && few.PanelStateNow.Status == "3 walls placed.";
        Check(twoStay && oneStays && none && spidermanStays,
            "Reset while placing walls finishes placing and keeps the walls placed so far ('N walls placed.', or 'Wall placing cancelled.' with none), for both lists");

        // Action while placing: a press with the laser on the floor places; a press away from the floor is a Space Drag, decided at the press and kept until the release.
        bool placesOnFloor = !MainWindow.NextPlacingDrag(false, true, true, true, false);
        bool dragsAway = MainWindow.NextPlacingDrag(false, true, false, true, false);
        bool keepsDragging = MainWindow.NextPlacingDrag(true, false, true, true, false) && MainWindow.NextPlacingDrag(true, false, false, true, false);
        bool endsOnRelease = !MainWindow.NextPlacingDrag(true, false, true, true, true) && !MainWindow.NextPlacingDrag(true, false, false, false, false);
        bool needsPress = !MainWindow.NextPlacingDrag(false, false, false, true, false) && !MainWindow.NextPlacingDrag(false, true, false, false, false);
        Check(placesOnFloor && dragsAway && keepsDragging && endsOnRelease && needsPress,
            "Action while placing: aimed at the floor it places a wall; aimed away it drags (decided at the press), the drag lasts until release even if the laser then meets the floor");

        // Which drag placing uses: the 3D tab's own walls run the 3D tab's step (the driver's real 3D drag), everything else drags as the Space Drag tab.
        bool own3D = MainWindow.PlacingUses3DDrag(false, TeleportMode.ControllerTurn);
        bool ownSpaceDrag = !MainWindow.PlacingUses3DDrag(false, TeleportMode.SpaceDrag);
        bool spidermanIn3D = !MainWindow.PlacingUses3DDrag(true, TeleportMode.ControllerTurn);
        bool spidermanElsewhere = !MainWindow.PlacingUses3DDrag(true, TeleportMode.SpaceDrag) && !MainWindow.PlacingUses3DDrag(true, TeleportMode.Normal);
        Check(own3D && ownSpaceDrag && spidermanIn3D && spidermanElsewhere,
            "Placing drag kind: Space Drag's own walls in the 3D tab use the 3D drag, the Space Drag tab uses Space Drag, Spiderman's placing uses Space Drag in every mode");

        // Keep Space Drag active on a gimmick's page: input works like the Space Drag tab in any mode; off the page or with Keep active off nothing changes; the saved mode stays.
        using var page = new MainWindow(connectOnShow: false);
        page.AssumeDriverReady(true);
        page.SelectMode(TeleportMode.Fly);
        page.Act(DashboardAction.Gimmicks);
        bool offByDefault = !page.PageDragNow;
        page.Act(DashboardAction.KeepDragActive);
        bool onPage = page.PageDragNow && page.PanelStateNow.Mode == TeleportMode.Fly;
        bool everyMode = true;
        foreach (var mode in new[] { TeleportMode.Normal, TeleportMode.Circle, TeleportMode.Sweep, TeleportMode.ControllerTurn, TeleportMode.Fly, TeleportMode.Custom })
        {
            page.SelectMode(mode);
            page.Act(DashboardAction.Gimmicks);
            everyMode &= page.PageDragNow && page.SettingsNow.Mode == mode;
        }
        page.Act(DashboardAction.GimmickItem + 1);
        bool secondPage = page.PageDragNow;
        page.Act(DashboardAction.Settings);
        bool leaves = !page.PageDragNow;
        page.Act(DashboardAction.Settings);
        page.Act(DashboardAction.Gimmicks);
        page.Act(DashboardAction.KeepDragActive);
        bool keepOff = !page.PageDragNow;
        page.Act(DashboardAction.KeepDragActive);
        page.SelectMode(TeleportMode.Normal);
        Check(offByDefault && onPage && everyMode && secondPage && leaves && keepOff && !page.PageDragNow && page.SettingsNow.KeepSpaceDragActive,
            "On a gimmick's page with Keep Space Drag active on, input is Space Drag's in every mode (the saved mode never changes); leaving the page or Keep active off changes nothing");

        // The wrist menu outlines what works: Space Drag while a gimmick's page stands in for it, the selected mode everywhere else. Its bounce toggles follow.
        page.SelectMode(TeleportMode.SpaceDrag);
        bool floor3D = page.SettingsNow.FloorBounce;
        if (page.WristToggleOn(WristToggle.FloorBounce) == floor3D) page.Act(DashboardAction.Bounce); // Space Drag's floor bounce differs from 3D Space Drag's
        page.SelectMode(TeleportMode.ControllerTurn);
        bool wristOwnTab = page.WristShownMode == TeleportMode.ControllerTurn && page.WristToggleOn(WristToggle.FloorBounce) == floor3D;
        page.Act(DashboardAction.Gimmicks);
        bool wristStandIn = page.PageDragNow && page.WristShownMode == TeleportMode.SpaceDrag && page.WristToggleOn(WristToggle.FloorBounce) != floor3D &&
            page.SettingsNow.Mode == TeleportMode.ControllerTurn;
        page.Act(DashboardAction.GimmickItem + Gimmicks.DirectWalkPage);
        bool wristOtherPage = !page.PageDragNow && page.WristShownMode == TeleportMode.ControllerTurn; // Direct Walk's page: the selected mode keeps working
        page.Act(DashboardAction.GimmickItem + Gimmicks.SpidermanPage);
        page.Act(DashboardAction.KeepDragActive);
        bool wristKeepOff = page.WristShownMode == TeleportMode.ControllerTurn;
        page.Act(DashboardAction.KeepDragActive);
        bool wristBack = page.WristShownMode == TeleportMode.SpaceDrag;
        page.Act(DashboardAction.Settings);
        bool wristLeaves = page.WristShownMode == TeleportMode.ControllerTurn && page.WristToggleOn(WristToggle.FloorBounce) == floor3D;
        page.SelectMode(TeleportMode.Normal);
        Check(wristOwnTab && wristStandIn && wristOtherPage && wristKeepOff && wristBack && wristLeaves,
            "The wrist menu outlines Space Drag (and shows its bounce toggles) while a gimmick's page stands in for it with Keep Space Drag active on; the selected mode again off that page");

        // A gimmick on: the user's Space Drag settings with Keep active on (floor bounce, height lock, rotate, feel), plain defaults with it off; the ceiling and Space Drag's walls stay off.
        using var tab = new MainWindow(connectOnShow: false);
        tab.AssumeDriverReady(true);
        tab.SetSpidermanWalls(room);
        tab.SelectMode(TeleportMode.SpaceDrag);
        foreach (var action in new[] { DashboardAction.Bounce, DashboardAction.CeilingToggle, DashboardAction.IdleHoverBobbing, DashboardAction.DragRotate, DashboardAction.DragHeightLock,
            DashboardAction.MultiplierUp, DashboardAction.StrengthUp, DashboardAction.ResistanceDown })
            tab.Act(action);
        tab.SetWalls(room[..2]);
        var tabSettings = tab.SettingsNow;
        tab.Act(DashboardAction.GimmickToggle + 1);
        bool plainWithoutKeep = tab.IsGimmickOn && tab.DragNow == DragControls.Default && tab.BobbingNow && !tab.SpaceDragLockHeightNow && !tab.SpaceDragRotateNow && !tab.SpaceDragFloorBounceNow && !tab.GimmickUsesDragTab;
        tab.Act(DashboardAction.GimmickToggle + 1);
        tab.Act(DashboardAction.KeepDragActive);
        tab.Act(DashboardAction.GimmickToggle + 1);
        bool tabSettingsUsed = tab.IsGimmickOn && tab.GimmickUsesDragTab && tab.DragNow == tab.SettingsNow.Drag && tab.DragNow != DragControls.Default && tab.BobbingNow && tab.SpaceDragLockHeightNow &&
            tab.SpaceDragRotateNow && tab.SpaceDragFloorBounceNow && tab.SpaceDragResistanceNow == tab.SettingsNow.SpaceDragResistance && tab.SpaceDragResistanceNow < 100 &&
            !tab.SpaceDragCeilingBounceNow && !tab.WallsBlock && !tab.ShowDragGridsNow && !tab.PlacingWallsNow;
        tab.Act(DashboardAction.GimmickToggle + 1);
        bool backToSettings = !tab.IsGimmickOn && tab.SpaceDragCeilingBounceNow && tab.WallsBlock && !tab.GimmickUsesDragTab && tab.SettingsNow == tabSettings with { KeepSpaceDragActive = true };
        tab.Act(DashboardAction.GimmickToggle);
        bool australianToo = tab.IsGimmickOn && tab.GimmickUsesDragTab && tab.BobbingNow && tab.SpaceDragFloorBounceNow && !tab.SpaceDragCeilingBounceNow && !tab.WallsBlock;
        Check(plainWithoutKeep && tabSettingsUsed && backToSettings && australianToo,
            "While Australian or Spiderman mode is on, Keep Space Drag active on gives the Space Drag tab's feel, floor bounce, height lock and rotate (ceiling bounce and Space Drag's walls stay off); off, plain defaults (idle bobbing stays on either way)");

        // Turning on a wall (on, then Next wall) is about the wall's normal through the pivot: the user's up, the pivot and the standing height stay; a switch and turning off stay right after it.
        var origin = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f)), Vector3.UnitY,
            Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f)), new Vector3(.3f, 0, -.2f));
        Vector3 Standing(Vector3 raw) => origin.Unrotate(raw - origin.Position);
        Vector3 StandingDirection(SpaceFlip flip, Vector3 direction) => origin.Unrotate(flip.Rotate(origin.Rotate(direction)));
        Vector3 head = new(.4f, 1.7f, -.5f);
        Vector3 seenHead = origin.Transform(head);
        SpidermanView ViewAt() => new(origin, head, new Vector3(0, 0, -1), seenHead, .3f, Vector3.UnitY);
        var wall = new SpidermanFlipper();
        wall.Step(true, true, room, 0, 1000, () => ViewAt(), 0, 0, out _); // on: upright on the floor
        wall.NextWall(4);
        wall.Step(true, true, room, 0, 1000, () => ViewAt(), 0, 0, out var onWall); // Next wall: onto the wall the user faces
        Vector3 normal = room[wall.Wall].Normal;
        bool frame = Near(Vector3.Transform(normal, SpidermanFlipper.UserFrame(normal)), Vector3.UnitY) && Near(Vector3.Transform(Vector3.UnitY, SpidermanFlipper.UserFrame(Vector3.UnitY)), Vector3.UnitY);
        Vector3 pivot = origin.Transform(head + new Vector3(.35f, -.2f, .1f)); // a controller off to the side
        Vector3 axis = Vector3.Normalize(origin.Rotate(normal));
        var turnedFlip = wall.Compose(Quaternion.CreateFromAxisAngle(axis, .6f), pivot);
        Vector3 realPivot = Vector3.Transform(pivot - onWall!.Value.Translation, Quaternion.Conjugate(onWall.Value.Rotation));
        Vector3 realHead = Vector3.Transform(seenHead - onWall.Value.Translation, Quaternion.Conjugate(onWall.Value.Rotation));
        bool aboutNormal = turnedFlip is { } turned && Near(StandingDirection(turned, Vector3.UnitY), normal) && Near(Standing(turned.Apply(realPivot)), Standing(pivot)) &&
            MathF.Abs(room[wall.Wall].Distance(Standing(turned.Apply(realHead))) - room[wall.Wall].Distance(head)) < .001f &&
            MathF.Abs(SpidermanFlipper.AxisAngle(Quaternion.Normalize(turned.Rotation * Quaternion.Conjugate(onWall.Value.Rotation))).Angle - .6f) < .001f;
        // The same turn as the play space's own about the vertical (Space Drag's grab turn): with the axis = Y both put a point where the other puts it.
        var upright = new CalibrationSnapshot(origin, [new Vector3(1, 0, -1), new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1)]);
        var turnedSpace = upright.TurnAroundHead(pivot, .6f).Origin;
        var asFlip = SpaceFlip.None.Turned(pivot, Quaternion.CreateFromAxisAngle(Vector3.Normalize(origin.Rotate(Vector3.UnitY)), .6f));
        Vector3 somePoint = origin.Transform(new Vector3(-.7f, .5f, 1.1f));
        bool sameSense = Near(turnedSpace.Unrotate(somePoint - turnedSpace.Position), Standing(asFlip.Apply(somePoint)));
        wall.NextWall(4);
        wall.Step(true, true, room, 0, 1100, () => ViewAt(), 0, 0, out var switched);
        bool stillSwitches = wall.Wall == 1 && switched is { } afterSwitch && Near(StandingDirection(afterSwitch, Vector3.UnitY), room[1].Normal) && MathF.Abs(wall.RestDistance - 1.4f) < .001f;
        wall.Step(false, true, room, 0, 1200, () => ViewAt(), 0, 0, out var back);
        bool offStillWorks = back is null && wall.EndedFlip is { } ended && MathF.Abs(MathF.Abs(ended.Rotation.W) - 1) < .0001f && !wall.Active;
        bool dropped = new SpidermanFlipper().Compose(Quaternion.Identity, pivot) is null;
        var busy = new SpidermanFlipper();
        busy.Step(true, true, room, 0, 2000, () => ViewAt(), 1000, 0, out _);
        busy.NextWall(4);
        busy.Step(true, true, room, 0, 2000, () => ViewAt(), 1000, 0, out _);
        bool whileTurning = busy.Compose(Quaternion.CreateFromAxisAngle(Vector3.UnitY, .5f), pivot) is null;
        Check(frame && aboutNormal && sameSense && stillSwitches && offStillWorks && dropped && whileTurning,
            "Turning on a wall spins about the wall's normal through the pivot (into the flip): up, the pivot and the head's height above the wall stay, it matches the normal turn about Y, a switch and turning off still work");

        // Moving: a hand movement moves the user opposite the hand in their own (real) frame, upright and on a wall.
        Vector3 handBefore = new(.2f, 1.1f, -.3f), handAfter = new(.35f, 1.0f, -.45f);
        bool moves = true;
        foreach (var flip in new[] { SpaceFlip.None, onWall.Value, turnedFlip!.Value })
        {
            Vector3 movement = MainWindow.DragMovement(origin, flip.Apply(handBefore), flip.Apply(handAfter));
            Vector3 realMovement = Vector3.Transform(origin.Rotate(movement), Quaternion.Conjugate(flip.Rotation));
            moves &= Near(realMovement, handBefore - handAfter);
        }
        Check(moves, "Space Drag moves the user opposite the hand in their own view, upright and on a wall (the poses are already turned by the flip)");

        // Show boundaries: usable while a gimmick is on; shows the gimmick's surface (Australian's ceiling plane, Spiderman's walls) and Space Drag's boundaries only off the Gimmicks page with no gimmick on.
        using var grids = new MainWindow(connectOnShow: false);
        grids.AssumeDriverReady(true);
        grids.SetSpidermanWalls(room);
        grids.SelectMode(TeleportMode.Normal);
        grids.Act(DashboardAction.ShowDragGrids);
        bool noPage = grids.ShowDragGridsNow && !grids.ShowAustralianSurfaceNow && !grids.ShowSpidermanWallsNow;
        grids.Act(DashboardAction.Gimmicks);
        bool australianPage = !grids.ShowDragGridsNow && grids.ShowAustralianSurfaceNow && !grids.ShowSpidermanWallsNow;
        grids.Act(DashboardAction.KeepDragActive);
        bool australianPageKeep = !grids.ShowDragGridsNow && grids.ShowAustralianSurfaceNow && !grids.ShowSpidermanWallsNow;
        grids.Act(DashboardAction.GimmickItem + 1);
        bool spidermanPageKeep = !grids.ShowDragGridsNow && !grids.ShowAustralianSurfaceNow && grids.ShowSpidermanWallsNow;
        grids.Act(DashboardAction.KeepDragActive);
        bool spidermanPage = !grids.ShowDragGridsNow && grids.ShowSpidermanWallsNow;
        grids.Act(DashboardAction.KeepDragActive);
        grids.Act(DashboardAction.GimmickToggle + 1);
        bool spidermanOn = grids.IsGimmickOn && !grids.ShowDragGridsNow && grids.ShowSpidermanWallsNow && !grids.ShowAustralianSurfaceNow;
        grids.Act(DashboardAction.GimmickToggle);
        bool australianOn = grids.IsGimmickOn && !grids.ShowDragGridsNow && grids.ShowAustralianSurfaceNow && !grids.ShowSpidermanWallsNow;
        grids.Act(DashboardAction.ShowDragGrids);
        bool toggledOff = !grids.ShowAustralianSurfaceNow && !grids.ShowSpidermanWallsNow && !grids.ShowDragGridsNow;
        grids.Act(DashboardAction.ShowDragGrids);
        bool usable = Gimmicks.IsUsable(WristToggle.Boundaries, true, true) && Gimmicks.IsUsable(WristToggle.Boundaries, true, false) && grids.PanelStateNow.ShowDragGrids;
        Check(noPage && australianPage && australianPageKeep && spidermanPageKeep && spidermanPage && spidermanOn && australianOn && toggledOff && usable,
            "Show boundaries works while a gimmick is on and shows Australian's ceiling plane or Spiderman's walls (page open or on); Space Drag's boundaries never show on a gimmick page (also with Keep Space Drag active) or while a gimmick is on");

        // Wall walk: the left stick walks on the wall plane (forward = where the head looks projected on it), the right stick turns about the normal; off by default, saved, a page toggle.
        Vector3 n = new(0, 0, 1);
        Vector3 forwardProjected = Vector3.Normalize(new Vector3(.3f, 1f, 0));
        Vector3 ahead = SpidermanFlipper.Walk(new Vector2(0, 1), new Vector3(.3f, 1f, -.6f), Vector3.UnitX, n, 1f);
        Vector3 sideways = SpidermanFlipper.Walk(new Vector2(1, 0), new Vector3(.3f, 1f, -.6f), Vector3.UnitX, n, 1f);
        Vector3 backwards = SpidermanFlipper.Walk(new Vector2(0, -1), new Vector3(.3f, 1f, -.6f), Vector3.UnitX, n, 1f);
        Vector3 atWall = SpidermanFlipper.Walk(new Vector2(0, 1), -n, new Vector3(0, 1, .2f), n, 1f); // looking straight at the wall: the top of the head points ahead
        bool walks = Near(ahead, forwardProjected * 1.5f) && MathF.Abs(Vector3.Dot(ahead, n)) < 1e-5f && Near(backwards, -ahead) && MathF.Abs(sideways.Length() - 1.5f) < 1e-4f &&
            MathF.Abs(Vector3.Dot(sideways, ahead)) < 1e-5f && MathF.Abs(Vector3.Dot(sideways, n)) < 1e-5f && Near(Vector3.Cross(forwardProjected, n), sideways / 1.5f) &&
            Near(atWall, Vector3.UnitY * 1.5f) && Near(SpidermanFlipper.Walk(new Vector2(.1f, .1f), new Vector3(0, 1, 0), Vector3.UnitX, n, 1f), Vector3.Zero) &&
            MathF.Abs(SpidermanFlipper.Walk(new Vector2(0, .6f), new Vector3(0, 1, 0), Vector3.UnitX, n, 1f).Length() - .75f) < 1e-4f &&
            MathF.Abs(SpidermanFlipper.Walk(new Vector2(0, 1), new Vector3(0, 1, 0), Vector3.UnitX, n, .1f).Length() - .15f) < 1e-4f;
        // The right stick turns like Space Turn (same rate and sense, multiplier 1), about the wall's normal (see the turn check above).
        float rate = TurnControls.Default.Angle(1f, 1f);
        bool turns = MathF.Abs(MathF.Abs(rate) - MathF.PI) < 1e-4f && TurnControls.Default.Angle(.1f, 1f) == 0 && rate < 0;
        using var walk = new MainWindow(connectOnShow: false);
        walk.AssumeDriverReady(true);
        walk.SetSpidermanWalls(room);
        walk.Act(DashboardAction.Gimmicks);
        walk.Act(DashboardAction.GimmickItem + 1);
        bool off = !walk.PanelStateNow.SpidermanWallWalk && !walk.SettingsNow.SpidermanWallWalk && !AppSettings.FreshDefaults.SpidermanWallWalk;
        bool toggleHit = DashboardPanel.HitTest(new PointF(390, 506), walk.PanelStateNow) == DashboardAction.SpidermanWallWalk &&
            DashboardPanel.HitTest(new PointF(390, 506), walk.PanelStateNow with { Gimmick = 0 }) != DashboardAction.SpidermanWallWalk;
        walk.Act(DashboardAction.SpidermanWallWalk);
        bool on = walk.PanelStateNow.SpidermanWallWalk && walk.SettingsNow.SpidermanWallWalk;
        var walkFile = new SettingsFile(savedPath + ".walk.json");
        walkFile.Save(new AppSettings { SpidermanWallWalk = true });
        bool saved = walkFile.Load().SpidermanWallWalk;
        File.Delete(savedPath + ".walk.json");
        DashboardPanel.TextOverflows.Clear();
        using (var bitmap = new Bitmap(DashboardPanel.Width, 780))
        using (var graphics = Graphics.FromImage(bitmap))
            foreach (var shown in new[] { walk.PanelStateNow, walk.PanelStateNow with { SpidermanWallWalk = false, SpidermanWallCount = 4 } })
                DashboardPanel.DrawSpidermanPage(graphics, shown);
        Check(walks && turns && off && toggleHit && on && saved && DashboardPanel.TextOverflows.Count == 0,
            "Wall walk: the left stick walks along the wall plane (forward = the head's forward projected onto it, 1.5 m/s after the 0.2 dead zone), the right stick turns like Space Turn; the page toggle is off by default, saved, and its texts fit");

        // The new stick action is in the manifest and bound (left stick position) next to the turn stick, so the turn set captures both.
        string steamVr = Path.Combine(AppContext.BaseDirectory, "SteamVR");
        bool manifest = true, bound = true;
        if (Directory.Exists(steamVr))
        {
            using var actions = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(steamVr, "actions.json")));
            manifest = actions.RootElement.GetProperty("actions").EnumerateArray().Any(entry => entry.GetProperty("name").GetString() == "/actions/turn/in/walk" && entry.GetProperty("type").GetString() == "vector2");
            foreach (var (file, path) in new[] { ("touch.json", "/user/hand/left/input/joystick"), ("knuckles.json", "/user/hand/left/input/thumbstick") })
            {
                using var binding = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(steamVr, file)));
                bound &= binding.RootElement.GetProperty("bindings").GetProperty("/actions/turn").GetProperty("sources").EnumerateArray()
                    .Any(source => source.GetProperty("path").GetString() == path && source.GetProperty("inputs").GetProperty("position").GetProperty("output").GetString() == "/actions/turn/in/walk");
            }
        }
        Check(manifest && bound, "The manifest has the vector2 action /actions/turn/in/walk, bound to the left stick position in the Touch and Knuckles default bindings");
    }
}
