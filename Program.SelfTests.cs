// Program: --self-test entry (Test), the Check helper and the targeting, boundary, shared-controls and Space Drag checks.
using System.Numerics;
using System.Runtime.InteropServices;

internal static partial class Program
{
    private static void Check(bool condition, string test)
    {
        if (!condition) throw new InvalidOperationException(test);
    }

    private static string Test()
    {
        var head = new Matrix34(1, 0, 0, 1, 0, 1, 0, 1.7f, 0, 0, 1, 0);
        var controller = new Matrix34(1, 0, 0, 1, 0, 0, 1, 1, 0, -1, 1, 0);
        var aim = PlaySpace.Aim(head, controller);
        var target = aim?.FloorPoint;
        Check(target == new Vector3(1, 0, -1), "Floor ray intersection");
        Check(aim?.CanTeleport == true && aim.Value.Laser(head.Position) is { Length: > 1 },
            "A valid floor hit draws a laser to the target");
        var horizontal = PlaySpace.Aim(head, head);
        Check(horizontal is { CanTeleport: false, FloorPoint: null } && horizontal.Value.Laser(head.Position) is not null,
            "Horizontal aim still draws an invalid laser");
        var shallow = PlaySpace.Aim(head, controller with { YZ = .001f });
        Check(shallow is { CanTeleport: true, FloorPoint.Z: < -900 } &&
            shallow.Value.Laser(head.Position) is { Length: <= 30f }, "Teleport distance is independent of laser display length");
        var close = PlaySpace.Aim(head, controller with { ZZ = 0 });
        Check(close is { CanTeleport: false, FloorPoint: not null }, "Too-close targets retain a red marker");
        Check(PlaySpace.Movement(head, target!.Value) == new Vector3(0, 0, -1), "Head-relative movement");
        Check(PlaySpace.ReleaseMovement(head, target.Value) == new Vector3(0, 0, -1),
            "Release uses the displayed destination without a new controller pose");
        Check(PlaySpace.ReleaseMovement(head, new Vector3(1, 0, -5000)) == new Vector3(0, 0, -5000),
            "Release has no distance cap");

        var snapshot = new CalibrationSnapshot(
            new Matrix34(0, 0, 1, 4, 0, 1, 0, 0, -1, 0, 0, 2),
            [new Vector3(1, 0, -1)]);
        var shifted = snapshot.Shift(new Vector3(3, 0, -2));
        Vector3 oldCorner = snapshot.Origin.Position + snapshot.Origin.Rotate(snapshot.Corners[0]);
        Vector3 newCorner = shifted.Origin.Position + shifted.Origin.Rotate(shifted.Corners[0]);
        Check(oldCorner == newCorner, "Physical boundary placement after rotated-room shift");
        Check(shifted.Shift(new Vector3(-3, 0, 2)).Matches(snapshot), "Reversible translation");
        Check(snapshot.Shift(new Vector3(3, 50, -2)).Matches(shifted), "Ignore any jump height");
        var json = new System.Text.Json.JsonSerializerOptions { IncludeFields = true, IgnoreReadOnlyProperties = true };
        string serialized = System.Text.Json.JsonSerializer.Serialize(shifted, json);
        var recovered = System.Text.Json.JsonSerializer.Deserialize<CalibrationSnapshot>(serialized, json);
        Check(recovered is not null && recovered.Matches(shifted), "Recovery data round trip");

        var gesture = new AimGesture();
        var press = new DigitalAction { Active = 1, Pressed = 1, Origin = 5 };
        Check(press.Held && !press.JustPressed && (press with { Changed = 1 }).JustPressed,
            "Reset fires once per click");
        var release = new DigitalAction { Active = 1 };
        Check(gesture.Update(press).Origin == 0, "Ignore a button already held at startup");
        gesture.Update(release);
        Check(gesture.Update(press) == (5UL, false), "Start aiming on press");
        Check(gesture.Update(release) == (5UL, true), "Teleport once on release");
        Check(gesture.Update(release).Origin == 0, "No repeated teleport");
        gesture.Update(press);
        gesture.Update(default);
        Check(gesture.Update(release).Origin == 0, "Cancel on lost input");
        gesture.Update(press);
        Check(gesture.InProgress, "A held Action gesture can be cancelled");
        gesture.Cancel();
        Check(gesture.Update(press).Origin == 0 && gesture.Update(release).Origin == 0 &&
            gesture.Update(press).Origin == 5, "A cancelled Action hold stays cancelled until released");
        Check(Marshal.SizeOf<Matrix34>() == 48 && Marshal.SizeOf<TrackedPose>() == 80,
            "Native OpenVR pose layout");
        var panel = new PanelState(true, TeleportMode.Circle, CircleControls.Default, "", true);
        Check(DashboardPanel.HitTest(new PointF(760, 160), panel) == DashboardAction.Toggle &&
            DashboardPanel.HitTest(new PointF(950, 160), panel) == DashboardAction.Toggle &&
            DashboardPanel.HitTest(new PointF(700, 160), panel with { Mode = TeleportMode.Normal }) == DashboardAction.None &&
            DashboardPanel.HitTest(new PointF(760, 222), panel) == DashboardAction.Reset &&
            DashboardPanel.HitTest(new PointF(305, 350), panel) == DashboardAction.RadiusDown &&
            DashboardPanel.HitTest(new PointF(700, 350), panel) == DashboardAction.PointsUp &&
            DashboardPanel.HitTest(new PointF(930, 350), panel) == DashboardAction.IntervalUp &&
            DashboardPanel.HitTest(new PointF(350, 550), panel) == DashboardAction.Order &&
            DashboardPanel.HitTest(new PointF(90, 110), panel) == DashboardAction.SpaceDrag &&
            DashboardPanel.HitTest(new PointF(320, 110), panel) == DashboardAction.ControllerTurn &&
            DashboardPanel.HitTest(new PointF(550, 110), panel) == DashboardAction.Fly &&
            DashboardPanel.HitTest(new PointF(120, 236), panel) == DashboardAction.Circle &&
            DashboardPanel.HitTest(new PointF(120, 294), panel) == DashboardAction.Sweep &&
            DashboardPanel.HitTest(new PointF(305, 350), panel with { Mode = TeleportMode.Normal }) == DashboardAction.None,
            "Shared controls map to the displayed hit areas");
        var flyPanel = panel with { Mode = TeleportMode.Fly, FlyDirection = DragPivot.Headset };
        Check(DashboardPanel.HitTest(new Point(75, 350), flyPanel) == DashboardAction.FlySpeedDown &&
            DashboardPanel.HitTest(new Point(150, 535), flyPanel) == DashboardAction.FlyDirection &&
            DashboardPanel.HitTest(new Point(775, 350), flyPanel) == DashboardAction.GravityDown &&
            DashboardPanel.HitTest(new Point(75, 440), flyPanel) == DashboardAction.FlyTopSpeedDown &&
            DashboardPanel.HitTest(new Point(850, 350), flyPanel) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(75, 440), flyPanel with { FlyTopSpeed = 0 }) == DashboardAction.FlyTopSpeedDown &&
            DashboardPanel.HitTest(new Point(305, 350), flyPanel) == DashboardAction.FlyAccelerationDown &&
            DashboardPanel.HitTest(new Point(470, 350), flyPanel) == DashboardAction.FlyAccelerationUp &&
            DashboardPanel.HitTest(new Point(600, 440), flyPanel) == DashboardAction.DirectFlight &&
            DashboardPanel.HitTest(new Point(305, 535), flyPanel) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(305, 535), flyPanel with { FlyDirection = DragPivot.RightController }) == DashboardAction.FlyPitchDown &&
            DashboardPanel.HitTest(new Point(540, 535), flyPanel with { FlyDirection = DragPivot.LeftController }) == DashboardAction.FlyYawDown &&
            DashboardPanel.HitTest(new Point(305, 440), flyPanel) == DashboardAction.FlySmoothingDown &&
            DashboardPanel.HitTest(new Point(820, 440), flyPanel) == DashboardAction.IdleHoverBobbing &&
            DashboardPanel.HitTest(new Point(775, 535), flyPanel) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(775, 535), flyPanel with { IdleHoverBobbing = true }) == DashboardAction.HoverIntensityDown &&
            DashboardPanel.HitTest(new Point(305, 630), flyPanel) == DashboardAction.BoostSpeedDown &&
            DashboardPanel.HitTest(new Point(470, 630), flyPanel) == DashboardAction.BoostSpeedUp &&
            DashboardPanel.HitTest(new Point(540, 630), flyPanel) == DashboardAction.None,
            "Fly controls match their displayed positions");
        // Wrist menu geometry: pointing, buttons, default placement and grab maths (no headset needed).
        {
            var panelPose = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new Vector3(0, 1, -.5f));
            float width = .16f, height = WristMenu.HeightFor(width, WristLayout.All);
            var center = WristMenu.Intersect(panelPose, width, height, new Vector3(0, 1, 0), -Vector3.UnitZ);
            var topLeft = WristMenu.Intersect(panelPose, width, height, new Vector3(-width / 2 + .0005f, 1 + height / 2 - .0005f, 0), -Vector3.UnitZ);
            Check(center is { } c && Vector2.Distance(c.Uv, new Vector2(.5f, .5f)) < .001f && MathF.Abs(c.Distance - .5f) < .001f &&
                topLeft is { } t && t.Uv.X < .02f && t.Uv.Y < .02f &&
                WristMenu.Intersect(panelPose, width, height, new Vector3(.2f, 1, 0), -Vector3.UnitZ) is null &&
                WristMenu.Intersect(panelPose, width, height, new Vector3(0, 1, 0), Vector3.UnitZ) is null &&
                WristMenu.Intersect(panelPose, width, height, new Vector3(0, 1, 3), -Vector3.UnitZ) is null,
                "Wrist menu pointing hits the panel centre, maps its top-left corner, and ignores misses, backward and out-of-reach rays");
            bool buttonsMatch = true;
            for (int i = 0; i < WristMenu.Count; i++)
            {
                var b = WristLayout.All.Bounds(i);
                var uv = new Vector2((b.X + b.Width / 2f) / WristLayout.All.TextureWidth, (b.Y + b.Height / 2f) / WristLayout.All.TextureHeight);
                buttonsMatch &= WristLayout.All.HitTest(uv) == i;
            }
            Check(buttonsMatch && WristLayout.All.HitTest(new Vector2(.001f, .001f)) == -1 && WristMenu.ActionAt(0) == DashboardAction.SpaceDrag &&
                WristMenu.ActionAt(WristMenu.Count - 1) == DashboardAction.Sweep, "Wrist menu buttons hit where they are drawn");
            bool facesUp = true;
            foreach (var hand in new[] { WristMenuHand.Left, WristMenuHand.Right })
            {
                var pose = WristMenu.DefaultPose(hand);
                facesUp &= Vector3.Dot(pose.Rotate(Vector3.UnitZ), Vector3.UnitY) > .98f &&
                    Vector3.Distance(Vector3.Cross(pose.Rotate(Vector3.UnitX), pose.Rotate(Vector3.UnitY)), pose.Rotate(Vector3.UnitZ)) < .001f;
            }
            var wristPose = Matrix34.FromBasis(new Vector3(0, 0, -1), Vector3.UnitY, Vector3.UnitX, new Vector3(.3f, 1.1f, -.2f));
            var grabHand = Matrix34.FromBasis(Vector3.UnitX, new Vector3(0, 0, 1), new Vector3(0, -1, 0), new Vector3(-.1f, 1.2f, -.4f));
            var world = WristMenu.Multiply(wristPose, WristMenu.DefaultPose(WristMenuHand.Left));
            var offset = WristMenu.Multiply(WristMenu.Inverse(grabHand), world);
            var regrabbed = WristMenu.Multiply(WristMenu.Inverse(wristPose), WristMenu.Multiply(grabHand, offset));
            Check(facesUp && regrabbed.Matches(WristMenu.DefaultPose(WristMenuHand.Left)) &&
                WristMenu.Multiply(wristPose, WristMenu.Inverse(wristPose)).Matches(Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Zero)),
                "Wrist menu defaults face up with a right-handed frame, and grabbing without moving keeps its position");
            // The pointer dot (its own overlay) sits exactly where the ray hits, just in front of the panel.
            var wristRel = WristMenu.DefaultPose(WristMenuHand.Left);
            var panelWorld = WristMenu.Multiply(wristPose, wristRel);
            var ray = panelWorld.Position + panelWorld.Rotate(new Vector3(.03f, -.01f, .2f));
            float panelHeight = WristMenu.HeightFor(.16f, WristLayout.All);
            var cursorHit = WristMenu.Intersect(panelWorld, .16f, panelHeight, ray, -panelWorld.Rotate(Vector3.UnitZ));
            var cursorWorld = cursorHit is { } ch ? WristMenu.Multiply(wristPose, WristMenu.CursorPose(wristRel, .16f, panelHeight, ch.Uv)) : default;
            Check(cursorHit is not null && Vector3.Distance(cursorWorld.Position,
                    panelWorld.Position + panelWorld.Rotate(new Vector3(.03f, -.01f, .003f))) < .0005f,
                "The wrist menu pointer is placed exactly at the hit point, just in front of the panel");
            bool highlightsMatch = true;
            for (int i = 0; i < WristMenu.Count; i++)
            {
                var hl = WristMenu.Multiply(wristPose, WristMenu.HighlightPose(wristRel, .16f, i, WristLayout.All));
                var back = WristMenu.Intersect(panelWorld, .16f, panelHeight, hl.Position + panelWorld.Rotate(Vector3.UnitZ) * .1f, -panelWorld.Rotate(Vector3.UnitZ));
                highlightsMatch &= back is { } b && WristLayout.All.HitTest(b.Uv) == i &&
                    Math.Abs(WristMenu.HighlightWidth(.16f, i, WristLayout.All) - .16f * WristLayout.All.Bounds(i).Width / WristLayout.All.TextureWidth) < 1e-6f;
            }
            Check(highlightsMatch, "Each wrist menu hover highlight sits over its own button at that button's width");
            var facingPanel = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Zero);
            float viewStraight = WristMenu.ViewAngle(facingPanel, new Vector3(0, 0, .4f));
            float viewTilted = WristMenu.ViewAngle(facingPanel, new Vector3(.4f, 0, .4f));
            float viewBehind = WristMenu.ViewAngle(facingPanel, new Vector3(0, 0, -.4f));
            Check(viewStraight < .01f && MathF.Abs(viewTilted - 45) < .01f && MathF.Abs(viewBehind - 180) < .01f &&
                WristMenu.AngleFade(0, 170) == 1 && WristMenu.AngleFade(45, 30) == 1 && WristMenu.AngleFade(45, 60) == 0 &&
                MathF.Abs(WristMenu.AngleFade(45, 45) - .5f) < .001f && WristMenu.AngleFade(45, 40) > WristMenu.AngleFade(45, 50) &&
                MathF.Abs(WristMenu.StepFade(1, 0, .1f) - .5f) < .001f && WristMenu.StepFade(.9f, 1, 1) == 1 && WristMenu.StepFade(.5f, .5f, 1) == .5f &&
                WristMenu.StepHideAngle(0, true) == 10 && WristMenu.StepHideAngle(10, false) == 0 &&
                WristMenu.StepHideAngle(90, true) == 90 && WristMenu.StepHideAngle(45, true) == 50,
                "Hide at angle measures how far the menu is turned away, fades smoothly across 20 degrees, and steps Off/10..90");
            // Mode selection: any subset of the modes in the default grid lays out without overlaps and hit-tests to itself.
            bool layoutsOk = true;
            for (int mask = 0; mask < 1 << WristMenu.Count; mask++)
            {
                var slots = new string?[WristLayout.DefaultColumns * WristLayout.DefaultRows];
                for (int i = 0; i < WristMenu.Count; i++)
                    if ((mask & 1 << i) != 0) slots[i] = WristMenu.Items[i].Mode.ToString();
                var layout = WristLayout.Create(slots, WristLayout.DefaultColumns, WristLayout.DefaultRows);
                layoutsOk &= layout.Items.Count == System.Numerics.BitOperations.PopCount((uint)mask);
                foreach (int item in layout.Items)
                {
                    var r = layout.Bounds(item);
                    layoutsOk &= r.Width > 0 && r.Right <= layout.TextureWidth && r.Bottom <= layout.TextureHeight &&
                        layout.HitTest(new Vector2((r.X + r.Width / 2f) / layout.TextureWidth, (r.Y + r.Height / 2f) / layout.TextureHeight)) == item;
                    foreach (int other in layout.Items)
                        if (other != item) layoutsOk &= !r.IntersectsWith(layout.Bounds(other));
                }
            }
            var twoModes = WristLayout.Create(["SpaceDrag", "Fly"], 2, 1);
            Check(layoutsOk && twoModes.Items.Count == 2 && twoModes.Bounds(0).Y == twoModes.Bounds(1).Y && twoModes.Bounds(0).X < twoModes.Bounds(1).X &&
                WristLayout.All.Bounds(0) == new Rectangle(14, 14, 225, 131) && WristLayout.All.Bounds(4).Y > WristLayout.All.Bounds(0).Y &&
                WristLayout.All.RowOfSlot(2) == 0 && WristLayout.All.RowOfSlot(3) == 1 && WristLayout.All.Entries.Count == WristMenu.Count,
                "Every choice of wrist menu modes lays out without overlaps, and all modes keep the three on the top row and three below");
        }
        var wristSettings = panel with { SettingsOpen = true };
        var wristPage = wristSettings with { WristSettingsOpen = true };
        Check(DashboardPanel.HitTest(new Point(440, 590), wristSettings) == DashboardAction.WristSettings &&
            DashboardPanel.HitTest(new Point(330, 655), wristSettings) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(850, 177), wristPage) == DashboardAction.WristSettings &&
            DashboardPanel.HitTest(new Point(150, 350), wristPage) == DashboardAction.WristMenu &&
            DashboardPanel.HitTest(new Point(305, 350), wristPage) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(305, 350), wristPage with { WristMenu = WristMenuHand.Left }) == DashboardAction.WristSizeDown &&
            DashboardPanel.HitTest(new Point(470, 350), wristPage with { WristMenu = WristMenuHand.Left }) == DashboardAction.WristSizeUp &&
            DashboardPanel.HitTest(new Point(600, 177), wristPage with { WristMenu = WristMenuHand.Right }) == DashboardAction.WristResetSettings &&
            DashboardPanel.HitTest(new Point(540, 350), wristPage) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(540, 350), wristPage with { WristMenu = WristMenuHand.Right }) == DashboardAction.WristTransparencyDown &&
            DashboardPanel.HitTest(new Point(700, 350), wristPage with { WristMenu = WristMenuHand.Right }) == DashboardAction.WristTransparencyUp &&
            DashboardPanel.HitTest(new Point(775, 350), wristPage with { WristMenu = WristMenuHand.Right }) == DashboardAction.WristHideAngleDown &&
            DashboardPanel.HitTest(new Point(935, 350), wristPage with { WristMenu = WristMenuHand.Right }) == DashboardAction.WristHideAngleUp &&
            DashboardPanel.HitTest(new Point(70, 440), wristPage with { WristMenu = WristMenuHand.Right }) == DashboardAction.WristPointedDown &&
            DashboardPanel.HitTest(new Point(236, 440), wristPage with { WristMenu = WristMenuHand.Right }) == DashboardAction.WristPointedUp &&
            DashboardPanel.HitTest(new Point(150, 440), wristPage with { WristMenu = WristMenuHand.Right }) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(70, 440), wristPage) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(620, 440), wristPage with { WristMenu = WristMenuHand.Right }) == DashboardAction.WristOutlineAlways &&
            DashboardPanel.HitTest(new Point(620, 440), wristPage) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(150, 545), wristPage with { WristMenu = WristMenuHand.Right }) == DashboardAction.WristLayoutEdit &&
            DashboardPanel.HitTest(new Point(850, 600), wristPage with { WristMenu = WristMenuHand.Right }) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(150, 545), wristPage) == DashboardAction.WristLayoutEdit &&
            Math.Abs(WristMenu.WidthFor(100) - .16f) < .0001f,
            "Wrist menu settings open from Customize, close with Done, size is locked while the menu is off, and 100% is 16 cm");
        {
            // Wrist menu layout editor: Columns and Rows steppers, a to-scale picture of the grid and the list of items that are not on the menu.
            var layoutPage = wristPage with { WristLayoutOpen = true, WristColumns = 4, WristRows = 2,
                WristSlots = [.. WristMenu.Items.Select(item => item.Mode.ToString()), null, null] };
            static Point Middle(Rectangle r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);
            static Point ListCard(int index, int scroll = 0) => Middle(DashboardPanel.WristCard(index, scroll));
            Check(DashboardPanel.HitTest(new Point(850, 177), layoutPage) == DashboardAction.WristLayoutEdit && DashboardPanel.HitTest(new Point(600, 177), layoutPage) == DashboardAction.WristLayoutCancel &&
                DashboardPanel.HitTest(new Point(184, 320), layoutPage) == DashboardAction.WristColumnsDown &&
                DashboardPanel.HitTest(new Point(336, 320), layoutPage) == DashboardAction.WristColumnsUp &&
                DashboardPanel.HitTest(new Point(490, 320), layoutPage) == DashboardAction.WristRowsDown &&
                DashboardPanel.HitTest(new Point(642, 320), layoutPage) == DashboardAction.WristRowsUp &&
                DashboardPanel.HitTest(new Point(184, 320), layoutPage with { WristColumns = 1 }) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(336, 320), layoutPage with { WristColumns = 6 }) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(490, 320), layoutPage with { WristRows = 1 }) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(642, 320), layoutPage with { WristRows = 4 }) == DashboardAction.None,
                "The wrist layout editor's Cancel and Save buttons and Columns and Rows steppers hit where they are drawn, and stop at their limits");
            // The grid picture is to scale (cell sizes keep their ratio at every grid size), fits beside the list, and only placed buttons answer.
            var biggestPicture = DashboardPanel.WristPicture(WristLayout.MaxColumns, WristLayout.MaxRows);
            var cellHits = Enumerable.Range(0, 8).Select(cell => DashboardPanel.HitTest(Middle(DashboardPanel.WristPictureCell(cell, 4, 2)), layoutPage)).ToArray();
            var modeKeys = WristMenu.Items.Select(item => item.Mode.ToString()).ToArray();
            var wideEditor = layoutPage with { WristColumns = 6, WristRows = 3,
                WristSlots = [modeKeys[0], modeKeys[1], modeKeys[2], modeKeys[3], null, null, modeKeys[4], modeKeys[5], .. new string?[10]] };
            Check(Enumerable.Range(0, 6).All(cell => cellHits[cell] == DashboardAction.WristGridCell + cell) && cellHits[6] == DashboardAction.None && cellHits[7] == DashboardAction.None &&
                DashboardPanel.HitTest(Middle(DashboardPanel.WristPictureCell(7, 6, 3)), wideEditor) == DashboardAction.WristGridCell + 7 &&
                DashboardPanel.HitTest(Middle(DashboardPanel.WristPictureCell(5, 6, 3)), wideEditor) == DashboardAction.None &&
                biggestPicture.Right < DashboardPanel.WristListBounds.Left && biggestPicture.Bottom + 70 < 689 &&
                Math.Abs(DashboardPanel.WristPictureCell(0, 4, 2).Width / (double)DashboardPanel.WristPicture(4, 2).Width - 225 / 958.0) < .01 &&
                Math.Abs(DashboardPanel.WristPictureCell(0, 6, 2).Width / (double)DashboardPanel.WristPicture(6, 2).Width - 225 / 1428.0) < .01 &&
                DashboardPanel.WristDropCell(Middle(DashboardPanel.WristPictureCell(7, 4, 2)), layoutPage) == 7 &&
                DashboardPanel.WristDropCell(Middle(DashboardPanel.WristPictureCell(17, 6, 3)), wideEditor) == 17 &&
                DashboardPanel.WristDropCell(new PointF(820, 500), layoutPage) == -1 && DashboardPanel.WristDropCell(new PointF(300, 660), layoutPage) == -1,
                "The wrist layout editor draws the grid to scale: placed buttons and drop cells are hit where they are drawn");
            // The grid picture grows with the columns and shrinks again, keeping the cell shape and staying inside its area; the cards of the list are as tall as a cell.
            var picture2x1 = DashboardPanel.WristPicture(2, 1);
            var picture4x2 = DashboardPanel.WristPicture(4, 2);
            var picture6x4 = DashboardPanel.WristPicture(6, 4);
            var picture3x2 = DashboardPanel.WristPicture(3, 2);
            var picture5x2 = DashboardPanel.WristPicture(5, 2);
            Check(picture4x2.Width > 600 && picture5x2.Width >= picture4x2.Width && picture3x2.Width < picture4x2.Width && picture2x1.Width < picture3x2.Width &&
                DashboardPanel.WristPictureCell(0, 5, 2).Width < DashboardPanel.WristPictureCell(0, 4, 2).Width &&
                DashboardPanel.WristPictureCell(0, 3, 2).Width == DashboardPanel.WristPictureCell(0, 4, 2).Width && DashboardPanel.WristPictureCell(0, 4, 2).Width >= 140 &&
                picture6x4.Right <= 680 && picture6x4.Bottom <= 350 + 262 && picture2x1.Right <= 680 &&
                Math.Abs(DashboardPanel.WristPictureCell(0, 6, 4).Width / (double)DashboardPanel.WristPictureCell(0, 6, 4).Height - 225.0 / 131) < .05 &&
                Math.Abs(DashboardPanel.WristPictureCell(0, 2, 1).Width / (double)DashboardPanel.WristPictureCell(0, 2, 1).Height - 225.0 / 131) < .05,
                "The grid picture gets wider with more columns and narrower with fewer, keeps the cell shape and stays inside its area");
            // The list shows what is not on the menu; with many saved patterns it scrolls, cards hit at their scrolled position and clipped to the list.
            var morePatterns = Enumerable.Range(0, 10).Select(i => ($"p{i}.json", $"Pattern {i}")).ToArray();
            var withPatterns = layoutPage with { WristPatterns = morePatterns };
            var scrolled = withPatterns with { WristScroll = 100 };
            var withoutFly = layoutPage with { WristSlots = ["SpaceDrag", "ControllerTurn", null, "Normal", "Circle", "Sweep", null, null] };
            var thumbTop = DashboardPanel.WristScrollThumb(0, 15);
            var thumbEnd = DashboardPanel.WristScrollThumb(DashboardPanel.WristScrollMax(15), 15);
            Check(DashboardPanel.WristItemCount(layoutPage) == 5 && DashboardPanel.WristItemCount(withPatterns) == 15 && DashboardPanel.WristItemCount(withoutFly) == 6 &&
                DashboardPanel.WristPalette(withoutFly)[0].Mode == TeleportMode.Fly && DashboardPanel.WristPalette(layoutPage)[0].Toggle == WristToggle.IdleBobbing &&
                DashboardPanel.WristScrollMax(7) == 0 && DashboardPanel.WristScrollMax(15) == 328 &&
                DashboardPanel.HitTest(ListCard(0), layoutPage) == DashboardAction.WristPaletteItem &&
                DashboardPanel.HitTest(ListCard(1), layoutPage) == DashboardAction.WristPaletteItem + 1 &&
                DashboardPanel.HitTest(ListCard(4), layoutPage) == DashboardAction.WristPaletteItem + 4 &&
                DashboardPanel.HitTest(ListCard(5), layoutPage) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(975, 500), layoutPage) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(975, 500), withPatterns) == DashboardAction.WristScroll &&
                DashboardPanel.HitTest(new Point(975, 500), scrolled) == DashboardAction.WristScroll &&
                DashboardPanel.HitTest(new Point(900, 670), withPatterns) == DashboardAction.WristPaletteItem + 7 &&
                DashboardPanel.HitTest(new Point(900, 679), withPatterns) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(900, 677), scrolled) == DashboardAction.WristPaletteItem + 11 &&
                DashboardPanel.HitTest(new Point(900, 679), scrolled) == DashboardAction.None &&
                DashboardPanel.HitTarget(new PointF(900, 677), scrolled).Bounds.Bottom == DashboardPanel.WristListBounds.Bottom &&
                DashboardPanel.HitTest(new Point(900, 351), scrolled) == DashboardAction.WristPaletteItem + 3 &&
                DashboardPanel.HitTest(new Point(900, 349), scrolled) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(760, 650), withPatterns with { WristScroll = 5000 }) == DashboardAction.WristPaletteItem + 14,
                "The wrist item list holds what is not on the menu in two columns, scrolls by pixels, hits cards at their scrolled position and clips them at the list edges");
            Check(thumbTop.Top == DashboardPanel.WristScrollTrack.Top && thumbEnd.Bottom == DashboardPanel.WristScrollTrack.Bottom &&
                thumbTop.Height < DashboardPanel.WristScrollTrack.Height && thumbTop.Height > 30 &&
                DashboardPanel.WristScrollThumb(0, 40).Height < thumbTop.Height,
                "The scroll thumb is proportional to the visible share of the list");

            // The grid: every button keeps its size, so the texture and the overlay grow with the columns and rows (default 3 x 2 = 723 x 300).
            var library = new[] { ("a.json", "Pattern 1"), ("b.json", "Pattern 2"), ("c.json", "Corkscrew dive") };
            var smallest = WristLayout.Create(["Fly"], 1, 1);
            var biggest = WristLayout.Create(["Fly"], 6, 4);
            var clamped = WristLayout.Create(["Fly"], 99, 0);
            float growWidth = WristMenu.WidthFor(100, biggest), growHeight = WristMenu.HeightFor(growWidth, biggest);
            Check(WristLayout.All.TextureSize == new Size(723, 300) && smallest.TextureSize == new Size(253, 159) && biggest.TextureSize == new Size(1428, 582) &&
                biggest.TextureWidth <= 2048 && clamped.Columns == 6 && clamped.Rows == 1 &&
                WristLayout.TextureWidthFor(5) > WristLayout.TextureWidthFor(4) && WristLayout.TextureHeightFor(3) > WristLayout.TextureHeightFor(2) &&
                Math.Abs(WristMenu.WidthFor(100, WristLayout.All) - .16f) < 1e-6f && Math.Abs(growWidth - .16f * 1428 / 723) < 1e-5f &&
                Math.Abs(growHeight / growWidth - 582f / 1428) < 1e-5f && Math.Abs(WristMenu.WidthFor(50, biggest) - growWidth / 2) < 1e-6f &&
                WristMenu.Render(TeleportMode.Fly, biggest).Length == 1428 * 582 * 4 && WristMenu.Render(TeleportMode.Fly, smallest).Length == 253 * 159 * 4 &&
                WristMenu.RenderGrabOutline(biggest.TextureSize).Length == 1428 * 582 * 4 &&
                WristLayout.All.Bounds(0).Width == biggest.Bounds(0).Width && WristLayout.All.Bounds(0).Height == biggest.Bounds(0).Height,
                "The wrist menu texture and overlay grow with the columns and rows while every button keeps its size, and stay under 2048 pixels");
            // Hit-testing in a grid that is not the default: buttons, empty cells, gaps, and the overlay maths for its different aspect ratio.
            string?[] wideSlots = ["Fly", "toggle:Walls", null, "pattern:b.json", "Sweep", null, "toggle:IdleBobbing", "ghost", "SpaceDrag", null, "pattern:gone.json", "Fly", "Normal", null, "Circle"];
            var wide = WristLayout.Create(wideSlots, 5, 3, library);
            int[] wideCells = [0, 1, 3, 4, 6, 8, 12, 14];
            bool wideHits = wide.Items.All(i => wide.CellOfSlot(i) == wideCells[i] && wide.Bounds(i) == WristLayout.CellBounds(wideCells[i], 5) &&
                wide.HitTest(new Vector2((wide.Bounds(i).X + wide.Bounds(i).Width / 2f) / wide.TextureWidth, (wide.Bounds(i).Y + wide.Bounds(i).Height / 2f) / wide.TextureHeight)) == i);
            Vector2 UvOf(Rectangle r) => new((r.X + r.Width / 2f) / wide.TextureWidth, (r.Y + r.Height / 2f) / wide.TextureHeight);
            float wideWidth = WristMenu.WidthFor(130, wide), wideHeight = WristMenu.HeightFor(wideWidth, wide);
            var widePanel = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new Vector3(0, 1, -.5f));
            bool wideOverlays = wide.Items.All(i =>
            {
                var at = WristMenu.Multiply(widePanel, WristMenu.HighlightPose(Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Zero), wideWidth, i, wide));
                var back = WristMenu.Intersect(widePanel, wideWidth, wideHeight, at.Position + Vector3.UnitZ * .1f, -Vector3.UnitZ);
                return back is { } b && wide.HitTest(b.Uv) == i &&
                    Math.Abs(WristMenu.HighlightWidth(wideWidth, i, wide) - wideWidth * WristLayout.CellWidth / wide.TextureWidth) < 1e-6f;
            });
            Check(wide.Entries.Count == 8 && wide.Columns == 5 && wide.Rows == 3 && wide.TextureSize == new Size(1193, 441) && wideHits && wideOverlays &&
                wide.HitTest(UvOf(WristLayout.CellBounds(2, 5))) == -1 && wide.HitTest(UvOf(WristLayout.CellBounds(13, 5))) == -1 &&
                wide.HitTest(new Vector2((wide.Bounds(0).Right + 5f) / wide.TextureWidth, .1f)) == -1 && wide.HitTest(new Vector2(.001f, .001f)) == -1 &&
                wide.RowOfSlot(0) == 0 && wide.RowOfSlot(5) == 1 && wide.RowOfSlot(7) == 2 && wide.HasToggles && !WristLayout.All.HasToggles &&
                wide.Entries.Count(e => e.IsToggle) == 2 && wide.Entries[2].Pattern == "b.json" && wide.Entries.Select(e => e.Key).Distinct().Count() == 8,
                "In a non-default grid every placed button hits where it is drawn, empty cells and gaps hit nothing, unknown and repeated items are left out, and overlays sit on their buttons");
            // Resizing keeps every item in its row and column; items in cells that are gone are back in the list.
            string?[] grid42 = ["SpaceDrag", "ControllerTurn", "Fly", "Normal", "Circle", "Sweep", "Custom", null];
            var narrower = WristLayout.Resize(grid42, 4, 2, 3, 2);
            var shorter = WristLayout.Resize(grid42, 4, 2, 4, 1);
            var bigger = WristLayout.Resize(grid42, 4, 2, 5, 3);
            Check(narrower.SequenceEqual(["SpaceDrag", "ControllerTurn", "Fly", "Circle", "Sweep", "Custom"]) && shorter.SequenceEqual(["SpaceDrag", "ControllerTurn", "Fly", "Normal"]) &&
                bigger.Length == 15 && bigger[0] == "SpaceDrag" && bigger[3] == "Normal" && bigger[4] == null && bigger[5] == "Circle" && bigger[7] == "Custom" && bigger.Skip(10).All(key => key is null) &&
                WristLayout.Palette(narrower, library).Any(e => e.Mode == TeleportMode.Normal && !e.IsPattern) && WristLayout.Palette(narrower, library).Count == 9 &&
                WristLayout.Resize(null, 4, 2, 2, 2).Length == 4 && WristLayout.Resize(grid42, 4, 2, 4, 2).SequenceEqual(grid42),
                "Resizing the grid keeps each item in its row and column and drops the ones in removed cells (they return to the list)");
            // Dragging: from the list onto an empty or occupied cell, between cells (swap or move) and back to the list or off the grid.
            string?[] strip = ["Fly", "Normal", null, null];
            Check(WristLayout.Drop(strip, "Circle", -1, 2).SequenceEqual(["Fly", "Normal", "Circle", null]) &&
                WristLayout.Drop(strip, "Circle", -1, 1).SequenceEqual(["Fly", "Circle", null, null]) &&
                WristLayout.Drop(strip, "Normal", 1, 0).SequenceEqual(["Normal", "Fly", null, null]) &&
                WristLayout.Drop(strip, "Normal", 1, 3).SequenceEqual(["Fly", null, null, "Normal"]) &&
                WristLayout.Drop(strip, "Normal", 1, -1).SequenceEqual(["Fly", null, null, null]) &&
                WristLayout.Drop(strip, "Fly", 0, 0).SequenceEqual(strip) && WristLayout.Drop(strip, "Fly", 0, 9).SequenceEqual([null, "Normal", null, null]) &&
                WristLayout.Drop(strip, "Circle", -1, -1).SequenceEqual(strip) && WristLayout.Drop(strip, "Fly", -1, 3).Count(key => key == "Fly") == 1 &&
                WristLayout.FirstEmptyCell(strip) == 2 && WristLayout.FirstEmptyCell(["a", "b"]) == -1 && strip[2] is null,
                "Dropping an item places it, swaps or replaces on an occupied cell, moves it to an empty one, removes it off the grid, and never repeats it");
            // Wide buttons: the key sits in the left cell and the span marker in the right one; they cover two cells of a row.
            string? wm = WristLayout.SpanMarker;
            string?[] baseRow = ["Fly", "Normal", null, null, "Circle", null, null, null];
            string?[] wideCard = ["Sweep", wm, null, null, "Circle", null, null, null];
            string?[] twoWide = ["Fly", wm, "Normal", wm, null, null, null, null];
            Check(WristLayout.Drop(baseRow, 4, "Sweep", -1, 2, true).SequenceEqual(["Fly", "Normal", "Sweep", wm, "Circle", null, null, null]) &&
                WristLayout.Drop(baseRow, 4, "Sweep", -1, 0, true).SequenceEqual(wideCard) &&
                WristLayout.Drop(baseRow, 4, "Circle", 4, 0, true).SequenceEqual(["Circle", wm, null, null, "Fly", null, null, null]) &&
                WristLayout.Drop(baseRow, 4, "Sweep", -1, 3, true).SequenceEqual(["Fly", "Normal", null, "Sweep", "Circle", null, null, null]) &&
                WristLayout.Drop(baseRow, 4, "Sweep", -1, 7, true).SequenceEqual(["Fly", "Normal", null, null, "Circle", null, null, "Sweep"]) &&
                WristLayout.Drop(wideCard, 4, "Sweep", 0, 1, true).SequenceEqual([null, "Sweep", wm, null, "Circle", null, null, null]) &&
                WristLayout.Drop(wideCard, 4, "Sweep", 0, 0, true).SequenceEqual(wideCard),
                "Dropping on the line between two cells makes a wide button; the buttons under it are swapped into the cells it left or go back to the list; it never spills over a row end");
            Check(WristLayout.Drop(wideCard, 4, "Sweep", 0, 2, false).SequenceEqual([null, null, "Sweep", null, "Circle", null, null, null]) &&
                WristLayout.Drop(wideCard, 4, "Sweep", 0, 0, false).SequenceEqual(["Sweep", null, null, null, "Circle", null, null, null]) &&
                WristLayout.Drop(wideCard, 4, "Sweep", 0, 4, false).SequenceEqual(["Circle", null, null, null, "Sweep", null, null, null]) &&
                WristLayout.Drop(wideCard, 4, "Circle", 4, 1, false).SequenceEqual([null, "Circle", null, null, "Sweep", null, null, null]) &&
                WristLayout.Drop(wideCard, 4, "Normal", -1, 1, false).SequenceEqual([null, "Normal", null, null, "Circle", null, null, null]) &&
                WristLayout.Drop(wideCard, 4, "Sweep", 0, -1, false).SequenceEqual([null, null, null, null, "Circle", null, null, null]) &&
                WristLayout.Drop(twoWide, 4, "Fly", 0, 2, true).SequenceEqual(["Normal", wm, "Fly", wm, null, null, null, null]),
                "A wide button dropped on the middle of one cell is a single one again; a button dropped on a wide one replaces or swaps the whole wide button");
            var wideLayout = WristLayout.Create(wideCard, 4, 2);
            var wideRight = WristLayout.Create(["Fly", "Normal", wm, "Sweep", null, null, null, wm], 4, 2);
            var wideSlot = WristLayout.Create(["Fly", wm, "Normal", null, "Circle", null, null, null], 4, 2);
            var wideCell = WristLayout.CellBounds(0, 4);
            var widePanelRel = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Zero);
            var widePanelPose = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new Vector3(0, 1, -.5f));
            float wideSlotWidth = WristMenu.WidthFor(100, wideSlot), wideSlotHeight = WristMenu.HeightFor(wideSlotWidth, wideSlot);
            var wideHighlight = WristMenu.Multiply(widePanelPose, WristMenu.HighlightPose(widePanelRel, wideSlotWidth, 0, wideSlot));
            float highlightWidth = WristMenu.HighlightWidth(wideSlotWidth, 0, wideSlot);
            int RayHit(float shift)
            {
                var ray = WristMenu.Intersect(widePanelPose, wideSlotWidth, wideSlotHeight, wideHighlight.Position + new Vector3(shift, 0, .1f), -Vector3.UnitZ);
                return ray is { } hit ? wideSlot.HitTest(hit.Uv) : -2;
            }
            Vector2 WideUv(float x, float y) => new(x / wideSlot.TextureWidth, y / wideSlot.TextureHeight);
            Check(wideCell == new Rectangle(14, 14, 225, 131) && wideLayout.SpanOfSlot(0) == 2 && wideLayout.SpanOfSlot(1) == 1 && wideLayout.Entries.Count == 2 &&
                wideLayout.Bounds(0) == new Rectangle(14, 14, 460, 131) && wideLayout.Bounds(1) == WristLayout.CellBounds(4, 4) && wideLayout.CellOfSlot(1) == 4 &&
                wideLayout.Key != WristLayout.Create(["Sweep", null, null, null, "Circle", null, null, null], 4, 2).Key &&
                wideSlot.HitTest(WideUv(14 + 100, 80)) == 0 && wideSlot.HitTest(WideUv(14 + 230, 80)) == 0 && wideSlot.HitTest(WideUv(14 + 235 + 100, 80)) == 0 &&
                wideSlot.HitTest(WideUv(14 + 2 * 235 + 100, 80)) == 1 && wideSlot.HitTest(WideUv(14 + 2 * 235 + 100, 80 + 141)) == -1 &&
                RayHit(0) == 0 && RayHit(highlightWidth * .4f) == 0 && RayHit(-highlightWidth * .4f) == 0 && RayHit(highlightWidth * .7f) == 1 &&
                Math.Abs(highlightWidth - wideSlotWidth * 460 / wideSlot.TextureWidth) < 1e-6f &&
                Math.Abs(WristMenu.SelectedOutlineWidth(wideSlotWidth, 0, wideSlot) - wideSlotWidth * (460 + 2 * WristMenu.OutlinePad) / wideSlot.TextureWidth) < 1e-6f &&
                Math.Abs(wideHighlight.Position.X - (wideSlotWidth * ((14 + 230f) / wideSlot.TextureWidth - .5f))) < 1e-5f &&
                WristMenu.RenderSelectedOutline(wideSlot.Bounds(0).Size).Length == (460 + 2 * WristMenu.OutlinePad) * (131 + 2 * WristMenu.OutlinePad) * 4 &&
                WristMenu.Render(TeleportMode.Fly, wideSlot).Length == wideSlot.TextureWidth * wideSlot.TextureHeight * 4 &&
                !WristMenu.Render(TeleportMode.Fly, wideSlot).SequenceEqual(WristMenu.Render(TeleportMode.Fly, WristLayout.Create(["Fly", null, "Normal", null, "Circle", null, null, null], 4, 2))) &&
                WristMenu.SelectedSlot(TeleportMode.Fly, wideSlot) == 0 && wideRight.Entries.Count == 3 && wideRight.SpanOfSlot(2) == 1,
                "A wide button on the wrist covers two cells (and the gap): it hits on both halves, its highlight and selected outline are two cells wide, and a marker with no button before it is ignored");
            string?[] fromFile = WristLayout.Normalize([wm, "Fly", wm, wm, "Normal", wm], 2, 3, null);
            Check(fromFile.SequenceEqual([null, "Fly", null, null, "Normal", wm]) &&
                WristLayout.Normalize(["Fly", wm, wm, "Normal"], 4, 1, null).SequenceEqual(["Fly", wm, null, "Normal"]) &&
                WristLayout.Normalize(["Fly", "Normal", null, wm], 4, 1, null).SequenceEqual(["Fly", "Normal", null, null]) &&
                WristLayout.Palette(["Fly", wm, "Normal"], null).Count == WristMenu.Count + 5 - 2 && WristLayout.FirstEmptyCell(["Fly", wm, null]) == 2,
                "A wide button's marker is kept only right of a button in the same row; the list and the first free cell ignore it");
            string?[] cutWide = ["Fly", "Normal", "Circle", wm, "Sweep", wm, null, null];
            var cutColumns = WristLayout.Resize(cutWide, 4, 2, 3, 2);
            var cutRows = WristLayout.Resize(cutWide, 4, 2, 4, 1);
            var cutBoth = WristLayout.Resize(cutWide, 4, 2, 2, 2);
            var cutAtEdge = WristLayout.Resize(["Fly", wm, null, null], 4, 1, 1, 1);
            var cutLayout = WristLayout.Create(cutColumns, 3, 2);
            Check(cutColumns.SequenceEqual(["Fly", "Normal", "Circle", "Sweep", wm, null]) && cutLayout.SpanOfSlot(2) == 1 && cutLayout.Entries.Count == 4 && cutLayout.SpanOfSlot(3) == 2 &&
                cutRows.SequenceEqual(["Fly", "Normal", "Circle", wm]) && cutBoth.SequenceEqual(["Fly", "Normal", "Sweep", wm]) && cutAtEdge.SequenceEqual(["Fly"]) &&
                WristLayout.Create(cutAtEdge, 1, 1).SpanOfSlot(0) == 1 && WristLayout.Create(["Fly", wm], 1, 2).Entries.Count == 1 && WristLayout.Create(["Fly", wm], 1, 2).SpanOfSlot(0) == 1,
                "Shrinking the columns so they cut a wide button leaves a normal one in its first cell");
            // The items that are not on the menu: modes, the five toggles and the saved patterns, each exactly once, in that order.
            var notPlaced = WristLayout.Palette(WristLayout.DefaultSlots(), library).Select(e => e.Key).ToArray();
            var afterDelete = WristLayout.Create(["pattern:b.json", "Sweep", "pattern:c.json"], 4, 2, library.Where(item => item.Item1 != "b.json"));
            var renamed = WristLayout.Create(["pattern:b.json", "Sweep"], 4, 2, [("a.json", "Pattern 1"), ("b.json", "Renamed")]);
            var shownPatterns = WristLayout.Create(["pattern:b.json", "Sweep", "pattern:c.json", "toggle:Walls", "SpaceDrag"], 3, 2, library);
            Check(notPlaced.SequenceEqual(["toggle:IdleBobbing", "toggle:FloorBounce", "toggle:CeilingBounce", "toggle:Walls", "toggle:Boundaries", "pattern:a.json", "pattern:b.json", "pattern:c.json"]) &&
                WristLayout.Catalog(library).Count == WristMenu.Count + 5 + 3 && WristLayout.Palette(null, null).Count == WristMenu.Count + 5 &&
                afterDelete.Entries.Count == 2 && afterDelete.Entries[0].Mode == TeleportMode.Sweep && afterDelete.Entries[1].Pattern == "c.json" &&
                renamed.Entries[0].Pattern == "b.json" && renamed.Entries[0].Label == "Renamed" && renamed.Key != WristLayout.Create(["pattern:b.json", "Sweep"], 4, 2, library).Key &&
                shownPatterns.Entries.Count == 5 && shownPatterns.Entries[0].Pattern == "b.json" && shownPatterns.Entries[2].Pattern == "c.json" && shownPatterns.Entries[3].Toggle == WristToggle.Walls &&
                shownPatterns.Entries.Any(e => e.Label == "Corkscrew dive") && shownPatterns.Rows == 2 && shownPatterns.RowOfSlot(3) == 1 &&
                WristLayout.Normalize(["Fly", "fly", "pattern:zzz.json", "toggle:Nope"], 2, 2, library).SequenceEqual(["Fly", null, null, null]),
                "Saved patterns and toggles are wrist menu items: matched by file name or key, dropped when deleted, renamed in place, never repeated");

            // Settings from before the grid become its first cells; new settings round-trip with their empty cells.
            var migrated = WristLayout.Migrate(["Custom", "pattern:b.json", "Sweep", "nonsense"], [TeleportMode.Fly], ["b.json", "ghost.json"]);
            var migratedDefault = WristLayout.Migrate(null, null, null);
            var migratedFew = WristLayout.Migrate(null, [TeleportMode.Circle, TeleportMode.Sweep, TeleportMode.Custom, TeleportMode.Fly], null);
            var migratedAllHidden = WristLayout.Migrate(null, WristMenu.Items.Select(item => item.Mode), null);
            var migratedMany = WristLayout.Migrate(null, null, Enumerable.Range(0, 20).Select(i => $"p{i}.json"));
            var restoredNew = WristLayout.Restore(9, 0, ["Fly", " ", "toggle:Walls"], null, null, null);
            Check(migrated.Columns == 4 && migrated.Rows == 2 &&
                migrated.Slots.SequenceEqual(["pattern:b.json", "Sweep", "SpaceDrag", "ControllerTurn", "Normal", "Circle", "pattern:ghost.json", null]) &&
                migratedDefault.Columns == 4 && migratedDefault.Rows == 2 && migratedDefault.Slots.SequenceEqual(WristMenu.Items.Select(item => item.Mode.ToString()).Append(null).Append(null)) &&
                WristLayout.Restore(0, 0, null, null, null, null) is { Columns: 3, Rows: 2 } fresh && fresh.Slots.SequenceEqual(WristLayout.DefaultSlots()) &&
                WristLayout.Create(fresh.Slots, 3, 2).Key == WristLayout.All.Key &&
                migratedFew is { Columns: 3, Rows: 1 } && migratedFew.Slots.SequenceEqual(["SpaceDrag", "ControllerTurn", "Normal"]) &&
                migratedAllHidden.Slots.Count(key => key is not null) == WristMenu.Count &&
                migratedMany is { Columns: 6, Rows: 4 } && migratedMany.Slots.Length == 24 && migratedMany.Slots.All(key => key is not null) && migratedMany.Slots[6] == "pattern:p0.json" &&
                restoredNew is { Columns: 6, Rows: 1 } && restoredNew.Slots.SequenceEqual(["Fly", null, "toggle:Walls", null, null, null]) &&
                WristLayout.Restore(3, 2, WristLayout.DefaultSlots(), ["Fly"], [TeleportMode.Circle], null).Slots.SequenceEqual(WristLayout.DefaultSlots()) &&
                WristLayout.GridFor(0) == (1, 1) && WristLayout.GridFor(5) == (4, 2) && WristLayout.GridFor(17) == (5, 4) && WristLayout.GridFor(99) == (6, 4),
                "Settings from before the grid migrate in order (hidden modes left out, ticked patterns kept) into the smallest standard grid; slots from the grid are kept as saved");

            // "Outline always visible": the panel is drawn without the outline and each outline is its own, same-sized texture.
            var layoutForOutline = WristLayout.Create(["pattern:c.json", "Sweep", "SpaceDrag", "toggle:Walls", "toggle:IdleBobbing", null], 3, 2, library);
            int outlineSlot = WristMenu.SelectedSlot(TeleportMode.Custom, layoutForOutline, "c.json");
            var outlineButton = layoutForOutline.Bounds(outlineSlot);
            var outlineTexture = WristMenu.RenderSelectedOutline(outlineButton.Size);
            var wallsOn = new WristToggleState(WristToggleState.Bit(WristToggle.Walls), "Cancel");
            var bothOn = new WristToggleState(WristToggleState.Bit(WristToggle.Walls) | WristToggleState.Bit(WristToggle.IdleBobbing), "Remove walls");
            var outlined = new int[WristLayout.MaxOutlines];
            int outlinedCount = WristMenu.SelectedSlots(outlined, TeleportMode.Custom, layoutForOutline, "c.json", bothOn);
            Check(outlineSlot == 0 && WristMenu.SelectedSlot(TeleportMode.Custom, layoutForOutline, "ghost.json") == -1 &&
                WristMenu.SelectedSlot(TeleportMode.SpaceDrag, layoutForOutline) == 2 && WristMenu.SelectedSlot(TeleportMode.Normal, layoutForOutline) == -1 &&
                outlinedCount == 3 && outlined[0] == 0 && outlined[1] == 3 && outlined[2] == 4 &&
                WristMenu.SelectedSlots(outlined, TeleportMode.Normal, layoutForOutline, null, default) == 0 &&
                !WristMenu.Render(TeleportMode.Custom, layoutForOutline, "c.json").SequenceEqual(WristMenu.Render(TeleportMode.Custom, layoutForOutline, "c.json", drawOutline: false)) &&
                !WristMenu.Render(TeleportMode.Fly, layoutForOutline, null, true, wallsOn).SequenceEqual(WristMenu.Render(TeleportMode.Fly, layoutForOutline)) &&
                WristMenu.Render(TeleportMode.Fly, layoutForOutline, null, false, wallsOn).SequenceEqual(WristMenu.Render(TeleportMode.Fly, layoutForOutline, null, false, new WristToggleState(0, "Cancel"))) &&
                !WristMenu.Render(TeleportMode.Fly, layoutForOutline, null, false, wallsOn).SequenceEqual(WristMenu.Render(TeleportMode.Fly, layoutForOutline, null, false, new WristToggleState(0, "Remove walls"))) &&
                WristMenu.Render(TeleportMode.SpaceDrag, layoutForOutline, null, drawOutline: false).Length == layoutForOutline.TextureWidth * layoutForOutline.TextureHeight * 4 &&
                outlineTexture.Length == (outlineButton.Width + 2 * WristMenu.OutlinePad) * (outlineButton.Height + 2 * WristMenu.OutlinePad) * 4 &&
                outlineTexture.Where((value, i) => i % 4 == 3 && value > 0).Any() &&
                Math.Abs(WristMenu.SelectedOutlineWidth(.16f, outlineSlot, layoutForOutline) - .16f * (outlineButton.Width + 2 * WristMenu.OutlinePad) / layoutForOutline.TextureWidth) < 1e-6f,
                "The selected outlines can be drawn as their own overlays: the active mode or pattern and every toggle that is on pick their slots, the walls label follows the app, and each is sized to its button");
            byte[] ActiveMenu(string? activePattern) => WristMenu.Render(TeleportMode.Custom, shownPatterns, activePattern);
            Check(!ActiveMenu("b.json").SequenceEqual(ActiveMenu("c.json")) && !ActiveMenu("b.json").SequenceEqual(ActiveMenu(null)) &&
                ActiveMenu("ghost.json").SequenceEqual(ActiveMenu(null)),
                "The wrist menu highlights the active pattern's own button, and nothing when that pattern is not shown");
            byte[] AccentMenu(int accent)
            {
                InterfaceStyle.SetAccent(accent);
                return WristMenu.Render(TeleportMode.SpaceDrag, WristLayout.All);
            }
            int versionBefore = InterfaceStyle.AccentVersion;
            var purpleMenu = AccentMenu(InterfaceStyle.DefaultAccentRgb);
            var greenMenu = AccentMenu(0x00C000);
            bool menuChanged = !purpleMenu.SequenceEqual(greenMenu);
            var greenCursor = WristMenu.RenderCursor();
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
            bool cursorChanged = !greenCursor.SequenceEqual(WristMenu.RenderCursor());
            int versionNow = InterfaceStyle.AccentVersion;
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
            Check(menuChanged && cursorChanged && InterfaceStyle.AccentVersion == versionNow && versionNow > versionBefore,
                "The wrist menu panel and pointer follow the accent color, and the accent version only moves when it changes");
            InterfaceStyle.SetAccent(0xFFFF00);
            var yellowText = InterfaceStyle.AccentText;
            InterfaceStyle.SetAccent(0x000000);
            var blackLifted = InterfaceStyle.Accent;
            var blackText = InterfaceStyle.AccentText;
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
            Check(yellowText == Color.Black && blackText == Color.White && InterfaceStyle.Luminance(blackLifted) >= .16f &&
                InterfaceStyle.AccentText == Color.White && InterfaceStyle.Accent.ToArgb() == (unchecked((int)0xff000000) | InterfaceStyle.DefaultAccentRgb),
                "Text on the accent is black on light accents and white on dark ones, and a black accent stays visible");
            {
                // The accent colors the interface; the custom pattern editor keeps its own purple; transparency never affects the accent.
                static Color Sample(PanelState state, Point at)
                {
                    using var shot = new DashboardPanel();
                    shot.Render(state);
                    return shot.Frame.GetPixel(at.X, at.Y);
                }
                var green = panel with { PlaySpaceCenterColor = 0x00C000, PlaySpaceCenterTransparency = 80 };
                var dragPixel = Sample(green with { Mode = TeleportMode.SpaceDrag, KeepDragActive = true }, new Point(505, 177));
                var editorPixel = Sample(green with { Mode = TeleportMode.Custom, Custom = new CustomEditorState(true, true, false, 0, 1000, Selected: -1) }, new Point(287, 389));
                InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
                Check(dragPixel.G > 120 && dragPixel.R < 60 && editorPixel.R > 80 && editorPixel.B > 150 && editorPixel.G < 60,
                    $"Selected buttons use the accent color (got {dragPixel}), but the custom pattern editor stays purple (got {editorPixel})");
            }
            Check(DashboardPanel.PivotHint(panel with { RotationPivot = DragPivot.Headset }) == "No SteamVR trackers connected." &&
                DashboardPanel.PivotHint(panel with { RotationPivot = DragPivot.FirstTracker + 1, TrackerNames = ["Tracker A (1)", "Tracker B (2)"] }) == "Tracker 2: Tracker B (2)" &&
                DashboardPanel.PivotHint(panel with { RotationPivot = DragPivot.FirstTracker + 2, TrackerNames = ["Tracker A (1)"] }).Contains("not connected") &&
                DashboardPanel.PivotHint(panel with { TrackerNames = ["a", "b", "c"] }).StartsWith("3 SteamVR trackers"),
                "The rotation pivot hint names the chosen tracker, or says it is missing and the headset is used");
        }
        {
            static (int R, int G) HoverColor(PanelState state)
            {
                using var settingsPanel = new DashboardPanel();
                settingsPanel.Render(state);
                var target = DashboardPanel.HitTarget(new PointF(600, 177), state).Bounds;
                byte[] pixels = settingsPanel.CopyBgra(new DashboardPointerFrame(new Point(600, 177), target, 220));
                int i = 4 * (target.Y + 6) * DashboardPanel.Width + 4 * (target.X + 20);
                return (pixels[i + 2], pixels[i + 1]);
            }
            var uninstall = HoverColor(panel with { SettingsOpen = true, DriverRegistered = true });
            var install = HoverColor(panel with { SettingsOpen = true, DriverRegistered = false });
            Check(uninstall.R > uninstall.G + 60 && Math.Abs(install.R - install.G) < 20,
                $"Hovering Uninstall driver is red; hovering Install driver is not (uninstall {uninstall}, install {install})");
        }
        {
            // Every page and the longest label variants: fixed-size text must never be cut off.
            // Widest realistic cells: three-decimal negatives and a yaw of almost -180°.
            var pattern = new SavedPattern([new Vector3(-12.345f, -1.234f, -12.345f), new Vector3(-1, 0, 3)], 99999, "Test pattern", [-3.14157f, 3.14157f]);
            var custom = new CustomEditorState(false, true, false, 0, 1000, Names: ["Test pattern", "Second pattern"], Selected: -1);
            var states = new List<PanelState>();
            foreach (var m in Enum.GetValues<TeleportMode>())
                foreach (bool on in new[] { false, true })
                    states.Add(panel with
                    {
                        Mode = m, Enabled = on, Custom = custom,
                        Settings = CircleControls.Default with { Random = on, SmoothTransition = on },
                        Sweep = SweepControls.Default with { Stacked = on, Vertical = !on, Random = on, SmoothTransition = on },
                        Turn = new TurnControls(on, 1.25m, on, 750), KeepDragActive = on, Bounce = on, Ceiling = on,
                        HeightLocked = on, DragRotate = on, DirectFlight = on, IdleHoverBobbing = on, ShowDragGrids = on,
                        CeilingCm = on ? int.MaxValue : 300, BoostSpeed = on ? 100m : 0m, HoverBobbingIntensity = on ? 20 : 4,
                        PlacingWalls = on, FlyDirection = on ? DragPivot.RightController : DragPivot.LeftController
                    });
            states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Recording = true, PointCount = 12, Drag3D = true } });
            states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Selected = 0, Pattern = pattern, PointCount = 2 } });
            states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Selected = 0, Pattern = pattern, Naming = true } });
            states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Selected = 0, Pattern = pattern, ConfirmDelete = true } });
            states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Selected = 0, Pattern = pattern, EditScroll = 0 } });
            var bigTable = new SavedPattern(Enumerable.Range(0, 30).Select(i => new Vector3(-12.345f - i, -1.234f, -12.345f)).ToArray(), 99999, "Test pattern", Enumerable.Repeat(-3.14157f, 30).ToArray());
            foreach (int tableScroll in new[] { 0, 301, 99999 })
                states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Selected = 0, Pattern = bigTable, EditScroll = tableScroll } });
            foreach (var pivot in new[] { DragPivot.LeftController, DragPivot.RightController, DragPivot.FirstTracker + 3 })
                foreach (bool registered in new[] { false, true })
                    states.Add(panel with { SettingsOpen = true, RotationPivot = pivot, DriverRegistered = registered, AutoLaunch = registered, CloseToTray = registered });
            foreach (var hand in Enum.GetValues<WristMenuHand>())
                states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristMenu = hand, WristMenuSizePercent = WristMenu.MaxSizePercent,
                    WristMenuTransparency = WristMenu.MaxTransparency, WristMenuHideAngle = WristMenu.MaxHideAngle, WristSlots = ["Fly", null, "toggle:Walls", null, null, null, null, null] });
            states.Add(panel with { SettingsOpen = true, CenterColorPickerOpen = true, PlaySpaceCenterTransparency = 100, PlaySpaceCenterSize = DashboardPanel.MaxCenterSize });
            states.Add(panel with { SettingsOpen = true, RotationPivot = DragPivot.FirstTracker + 1, TrackerNames = ["Vive Tracker 3.0 (LHR-ABCDEF12)", "Vive Tracker Pro MV (LHR-12345678)"] });
            states.Add(panel with { SettingsOpen = true, RotationPivot = DragPivot.FirstTracker + 7, TrackerNames = ["Vive Tracker 3.0 (LHR-ABCDEF12)"] });
            states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristSlots = ["Fly", null, null, null, null, null, null, null] });
            states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristLayoutOpen = true });
            var longPatterns = Enumerable.Range(0, 9).Select(i => ($"p{i}.json", i == 0 ? "A very long recorded pattern name 32ch" : $"Pattern {i}")).ToArray();
            string?[] editorFull = Enumerable.Range(0, 24).Select(i => i % 3 == 2 ? null : i % 3 == 1 ? "toggle:Walls" : "pattern:p0.json").ToArray();
            foreach (int editorScroll in new[] { 0, 37, 5000 })
                states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristLayoutOpen = true, WristScroll = editorScroll, WristPatterns = longPatterns,
                    WristColumns = 6, WristRows = 4, WristSlots = editorFull,
                    WristDrag = new WristDragState("pattern:p0.json", -1, new Point(700, 420), true) });
            states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristLayoutOpen = true, WristColumns = 1, WristRows = 1, WristSlots = [null] });
            states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristLayoutOpen = true, WristColumns = 6, WristRows = 4, WristPatterns = longPatterns,
                WristSlots = ["pattern:p0.json", WristLayout.SpanMarker, "toggle:Walls", null, "Fly", "Normal", null, null, null, null, "Circle", WristLayout.SpanMarker, null, null, null, null, null, null, null, null, null, null, null, null],
                WristDrag = new WristDragState("toggle:Boundaries", -1, new Point(DashboardPanel.WristPictureCell(2, 6, 4).Right + 4, DashboardPanel.WristPictureCell(2, 6, 4).Top + 20), true) });
            foreach (int pointed in new[] { 0, 5, 100 })
                states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristMenu = WristMenuHand.Right, WristMenuPointedVisibility = pointed });
            states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristPatterns = longPatterns });
            states.Add(panel with { Connected = false });
            states.Add(panel with { SettingsOpen = true, DebugPageOpen = true });
            states.Add(panel with { SettingsOpen = true, DebugPageOpen = true, DebugLogging = true, DebugExporting = true,
                DebugStatus = "Logs saved to Desktop: OVR Space Control logs 2026-11-28 235959.zip" });
            states.Add(panel with { SettingsOpen = true, DebugPageOpen = true, DebugStatus = "Could not export logs. " + new string('x', 73) });
            // Status line: the longest real messages must fit in two lines at the shared size.
            foreach (string message in new[]
            {
                "Turn control active. Action aims again. Reset restores your play space.",
                "Space Drag stopped. The movement exceeded tracking coordinate precision.",
                "SteamVR calibration changed elsewhere. The old offset was discarded.",
                "Fly controller tip pose unavailable. Check tracking and the Aim binding."
            })
                states.Add(panel with { Status = message });
            states.Add(panel with { Connected = false, ConnectionStatus = "SteamVR is taking longer than expected to respond." });
            states.Add(panel with { DesktopBindingsNotice = true });
            DashboardPanel.TextOverflows.Clear();
            using (var layoutPanel = new DashboardPanel())
                foreach (var state in states) layoutPanel.Render(state);
            Check(DashboardPanel.TextOverflows.Count == 0,
                "Buttons, values and labels all fit at the shared text size: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(8)));
        }
        var spaceDragLayout = panel with { Mode = TeleportMode.SpaceDrag };
        Check(DashboardPanel.HitTest(new Point(75, 440), spaceDragLayout) == DashboardAction.GravityDown &&
            DashboardPanel.HitTest(new Point(850, 350), spaceDragLayout) == DashboardAction.DragRotate &&
            DashboardPanel.HitTest(new Point(75, 440), panel with { Mode = TeleportMode.ControllerTurn }) == DashboardAction.GravityDown &&
            DashboardPanel.HitTest(new Point(380, 630), spaceDragLayout) == DashboardAction.IdleHoverBobbing &&
            DashboardPanel.HitTest(new Point(380, 630), panel with { Mode = TeleportMode.ControllerTurn }) == DashboardAction.IdleHoverBobbing &&
            DashboardPanel.HitTest(new Point(540, 630), spaceDragLayout) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(540, 630), spaceDragLayout with { IdleHoverBobbing = true }) == DashboardAction.HoverIntensityDown &&
            DashboardPanel.HitTest(new Point(700, 630), panel with { Mode = TeleportMode.ControllerTurn, IdleHoverBobbing = true }) == DashboardAction.HoverIntensityUp,
            "Space Drag gravity and rotation controls match their displayed positions");
        Check(MainWindow.PercentStep(0, true, 10, 0, 100) == 1 && MainWindow.PercentStep(9, true, 10, 0, 100) == 10 && MainWindow.PercentStep(10, true, 5, 0, 100) == 15 &&
            MainWindow.PercentStep(15, false, 5, 0, 100) == 10 && MainWindow.PercentStep(10, false, 10, 0, 100) == 9 && MainWindow.PercentStep(12, false, 5, 0, 100) == 10 &&
            MainWindow.PercentStep(-10, false, 5, -100, 100) == -15 && MainWindow.PercentStep(-15, true, 5, -100, 100) == -10 && MainWindow.PercentStep(-10, true, 10, -100, 100) == -9 && MainWindow.PercentStep(0, false, 5, 0, 100) == 0,
            "Percentage steppers use 1% steps within the first 10%");
        Check(FlightSteering.HoverOffset(0, 4) == 0 && Math.Abs(FlightSteering.HoverOffset(2, 4) - .04f) < .0001f &&
            Math.Abs(FlightSteering.HoverOffset(2, 12) - .12f) < .0001f && Math.Abs(FlightSteering.HoverOffset(4, 12)) < .0001f, "Hover bobbing returns to its starting altitude without drift");
        var forward = -Vector3.UnitZ;
        Check(Vector3.Distance(FlightSteering.ControllerDirection(Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, default), 90, 45), Vector3.UnitY) < .001f &&
            Vector3.Distance(FlightSteering.ControllerDirection(Matrix34.FromBasis(Vector3.UnitZ, Vector3.UnitY, -Vector3.UnitX, default), 0, -90), -Vector3.UnitZ) < .001f,
            "Flight offsets use controller-local pitch and yaw axes");
        Check(FlightSteering.AdjustTopSpeed(2, 2, false) == 0 && FlightSteering.AdjustTopSpeed(0, 2, true) == 2,
            "Top speed can be disabled and enabled with the same control");
        // 2D flight turns like 3D Flight: the controller's yaw from its starting orientation sets a turn rate.
        static Matrix34 Tilted(Quaternion q) => Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, q),
            Vector3.Transform(Vector3.UnitY, q), Vector3.Transform(Vector3.UnitZ, q), default);
        static float TurnFor(Quaternion start, Quaternion now) =>
            FlightSteering.TurnRate(FlightSteering.Orientation(Tilted(start)), FlightSteering.Orientation(Tilted(now)));
        var level = Quaternion.Identity;
        float fullTilt = MathF.PI / 4 + .045f;
        float leftRate = TurnFor(level, Quaternion.CreateFromAxisAngle(Vector3.UnitY, fullTilt));
        float rightRate = TurnFor(level, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -fullTilt));
        var tiltedStart = Quaternion.CreateFromYawPitchRoll(.7f, .3f, -.2f);
        Check(FlightSteering.TiltRate(0) == 0 && FlightSteering.TiltRate(.045f) == 0 && Math.Abs(FlightSteering.TiltRate(.545f) - 1) < .0001f &&
            FlightSteering.TiltRate(3) == 2.4f && Math.Abs(leftRate - MathF.PI / 2) < .001f && rightRate == -leftRate &&
            TurnFor(level, Quaternion.CreateFromAxisAngle(Vector3.UnitX, .5f)) == 0 && TurnFor(level, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .8f)) == 0 &&
            TurnFor(level, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .04f)) == 0 && TurnFor(tiltedStart, tiltedStart) == 0,
            "Turn rate follows the 3D Flight curve: dead zone, yaw turns left and right, pitch, roll and the starting angle do nothing");
        var flightOrigin = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, default);
        var plane = new CalibrationSnapshot(flightOrigin, []);
        Vector3 firstLeg = plane.Origin.Unrotate(forward);
        for (int tick = 0; tick < 50; tick++)
            plane = plane.TurnAroundHead(Vector3.Zero, leftRate * .02f);
        Check(leftRate > 0 && Vector3.Distance(firstLeg, forward) < .001f &&
            Vector3.Distance(plane.Origin.Unrotate(forward), -Vector3.UnitX) < .001f,
            "Holding a left tilt continues to turn the flight path");
        Check(FlightSteering.AdjustBoostSpeed(10, true) == 11 && FlightSteering.AdjustBoostSpeed(9.5m, true) == 10 &&
            FlightSteering.AdjustBoostSpeed(11, false) == 10 && FlightSteering.AdjustBoostSpeed(5, false) == 4.5m &&
            FlightSteering.AdjustBoostSpeed(.5m, false) == 0 && FlightSteering.AdjustBoostSpeed(0, false) == 0 &&
            FlightSteering.AdjustBoostSpeed(0, true) == .5m && FlightSteering.AdjustBoostSpeed(100, true) == 100,
            "Boost speed steps are reversible, stay within 0 to 100 and 0 means off");
        var halfwayUp = FlightSteering.SmoothDirection(forward, Vector3.UnitY, .5f);
        var halfwayDown = FlightSteering.SmoothDirection(forward, -Vector3.UnitY, .5f);
        var reversed = FlightSteering.SmoothDirection(forward, -forward, .5f);
        float halfStep = FlightSteering.Blend(35, .01f);
        float fullStep = FlightSteering.Blend(35, .02f);
        var firstStep = FlightSteering.SmoothDirection(forward, Vector3.UnitY, halfStep);
        Check(Vector3.Distance(halfwayUp, Vector3.Normalize(forward + Vector3.UnitY)) < .001f &&
            Vector3.Distance(halfwayDown, Vector3.Normalize(forward - Vector3.UnitY)) < .001f &&
            Math.Abs(reversed.Length() - 1) < .001f && Math.Abs(Vector3.Dot(reversed, forward)) < .001f &&
            Vector3.Distance(FlightSteering.SmoothDirection(firstStep, Vector3.UnitY, halfStep),
                FlightSteering.SmoothDirection(forward, Vector3.UnitY, fullStep)) < .001f &&
            FlightSteering.SmoothDirection(forward, Vector3.UnitY, FlightSteering.Blend(0, 0)) == Vector3.UnitY,
            "Flight smoothing handles pitch, reversal, frame timing and zero smoothing");
        var customPanel = panel with
        {
            Mode = TeleportMode.Custom,
            Custom = new CustomEditorState(false, false, false, 0, 1000, Names: ["Test pattern"], Selected: -1)
        };
        Check(DashboardPanel.HitTest(new PointF(120, 352), panel) == DashboardAction.Custom &&
            DashboardPanel.HitTest(new PointF(120, 352), customPanel) == DashboardAction.Custom &&
            DashboardPanel.HitTest(new PointF(105, 455), customPanel) == DashboardAction.PatternRow &&
            DashboardPanel.HitTest(new PointF(105, 455), customPanel with {Mode = TeleportMode.Circle}) == DashboardAction.PatternRow &&
            DashboardPanel.HitTest(new PointF(810, 160), customPanel) == DashboardAction.None,
            "Custom navigation and saved pattern buttons match their displayed positions");
        Check(DashboardPanel.HitTest(new Point(600, 315), customPanel) == DashboardAction.EditName &&
            DashboardPanel.HitTest(new Point(370, 380), customPanel with { Custom = customPanel.Custom with { Naming = true } }) == DashboardAction.CustomRecord,
            "The recording page supports naming before capture and recording while the name field is focused");
        var preferencesPanel = panel with { SettingsOpen = true };
        Check(DashboardPanel.HitTest(new Point(900, DashboardPanel.Height - 48), panel) == DashboardAction.Settings &&
            DashboardPanel.HitTest(new Point(910, 320), preferencesPanel) == DashboardAction.Coordinates &&
            DashboardPanel.HitTest(new Point(780, 388), preferencesPanel) == DashboardAction.FlightLineDown &&
            DashboardPanel.HitTest(new Point(940, 388), preferencesPanel) == DashboardAction.FlightLineUp &&
            DashboardPanel.HitTest(new Point(590, 600), preferencesPanel) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(435, 420), preferencesPanel) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(830, 160), preferencesPanel) == DashboardAction.DriverInstall &&
            DashboardPanel.HitTest(new Point(600, 160), preferencesPanel with { DriverRegistered = false }) == DashboardAction.DriverInstall &&
            DashboardPanel.HitTest(new Point(600, 160), preferencesPanel with { DriverRegistered = true }) == DashboardAction.DriverRemove &&
            DashboardPanel.HitTest(new Point(440, 520), preferencesPanel) == DashboardAction.StartMinimized &&
            DashboardPanel.HitTest(new Point(860, 590), preferencesPanel) == DashboardAction.RotationPivot &&
            DashboardPanel.HitTest(new Point(760, 470), customPanel with
                { Custom = customPanel.Custom with { Recording = true, PointCount = 1 } }) == DashboardAction.UndoPoint,
            "Settings and recording controls share the same visible hit targets");
        // The Debug header button sits next to the driver buttons; its page has Done, a logging toggle and an export button.
        var debugPage = preferencesPanel with { DebugPageOpen = true };
        using (var debugPreview = new DashboardPanel())
        {
            debugPreview.Render(debugPage);
            Check(DashboardPanel.HitTest(new Point(380, 177), preferencesPanel) == DashboardAction.DebugPage &&
                DashboardPanel.HitTest(new Point(600, 177), preferencesPanel with { DriverRegistered = true }) == DashboardAction.DriverRemove &&
                DashboardPanel.HitTest(new Point(500, 177), preferencesPanel) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(380, 177), preferencesPanel with { DriverBusy = true }) == DashboardAction.DebugPage &&
                DashboardPanel.HitTest(new Point(380, 177), debugPage) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(850, 177), debugPage) == DashboardAction.DebugPage &&
                DashboardPanel.HitTest(new Point(150, 308), debugPage) == DashboardAction.DebugLogging &&
                DashboardPanel.HitTest(new Point(390, 308), debugPage) == DashboardAction.DebugExport &&
                DashboardPanel.HitTest(new Point(390, 308), debugPage with { DebugExporting = true }) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(700, 308), debugPage) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(600, 500), debugPage) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(380, 177), panel) == DashboardAction.None,
                "The Debug button and page controls hit where they are drawn");
        }
        foreach (var dragMode in new[] { TeleportMode.SpaceDrag, TeleportMode.ControllerTurn })
            Check(DashboardPanel.HitTest(new Point(230, 535), panel with { Mode = dragMode }) == DashboardAction.BrakeStrengthUp,
                "Each Space Drag mode exposes the air brake control");
        Check(DashboardPanel.HitTest(new Point(230, 625), panel with { Mode = TeleportMode.Fly }) == DashboardAction.Flight3D,
            "Flight Mode displays 3D Flight in the bottom-left slot");
        using (var preview = new DashboardPanel())
        {
            preview.Render(panel);
            var cursor = new Point(462, 350);
            var hit = DashboardPanel.HitTarget(cursor, panel);
            Check(hit.Action == DashboardAction.RadiusUp && hit.Bounds.Contains(cursor),
                "VR hover uses the same button bounds as click hit testing");
            var baseline = preview.CopyBgra(default).ToArray();
            byte[] hovered = preview.CopyBgra(new DashboardPointerFrame(cursor, hit.Bounds, 220));
            int pixel = (cursor.Y * DashboardPanel.Width + cursor.X) * 4;
            Check(hovered[pixel] == 255 && hovered[pixel + 1] == 255 &&
                !hovered.AsSpan().SequenceEqual(baseline) && preview.CopyBgra(default).AsSpan().SequenceEqual(baseline),
                "VR hover changes only the dashboard upload and clears without modifying the desktop image");
        }
        Check((shifted with { SeatedOrigin = snapshot.Origin }).Shift(new Vector3(3, 0, -2)).SeatedOrigin == shifted.Origin,
            "Seated and standing receive the same raw translation");
        var start = snapshot with { SeatedOrigin = head };
        var submitted = new List<CalibrationSnapshot>();
        int reads = 0, hides = 0;
        var playSpace = new PlaySpace(() => { reads++; return start; }, submitted.Add, () => hides++,
            _ => throw new InvalidOperationException("A preview reset must leave saved calibration intact."));
        playSpace.Jump(new Vector3(3, 0, -2));
        playSpace.Jump(new Vector3(-1, 0, 5));
        playSpace.Jump(new Vector3(2, 0, 1));
        Check(submitted[^1].Matches(start.Shift(new Vector3(4, 0, 4))), "Multiple jumps accumulate from one starting origin");
        playSpace.Reset();
        Check(ReferenceEquals(submitted[^1], start) && hides == 0, "Reset reapplies the exact standing, seated and boundary snapshot");
        playSpace.Jump(new Vector3(0, 0, -2));
        Check(reads == 1 && submitted[^1].Matches(start.Shift(new Vector3(0, 0, -2))), "Jump after reset starts with zero accumulated offset");
        playSpace.EndPreview();
        Check(hides == 1, "Closing releases the temporary preview");
        var circle = new FloorPattern(start, Vector3.Zero, Vector3.UnitX,
            new CircleSettings(5, 4, false, TimeSpan.FromSeconds(1)));
        Vector3 first = circle.TakePoint(1000);
        Check(first == new Vector3(5, 0, 0) && !circle.Due(1999) && circle.Due(2000), "Radius and jump interval");
        Check(Vector3.Distance(circle.TakePoint(2000), new Vector3(0, 0, 5)) < .001f, "Sequential circle points");
        var randomCircle = new FloorPattern(start, Vector3.Zero, Vector3.UnitX, circle.Settings with { RandomOrder = true });
        var lap = Enumerable.Range(0, 4).Select(i => randomCircle.TakePoint(i * 1000)).ToArray();
        Check(lap.Distinct().Count() == 4 && lap[^1] != randomCircle.TakePoint(4000), "Random order has no consecutive repeats");
        Vector3 rawHead = start.Origin.Position + start.Origin.Rotate(head.Position);
        Vector3 rawForward = start.Origin.Rotate(head.Forward);
        Matrix34 rawPose = Matrix34.FromBasis(start.Origin.Rotate(Vector3.UnitX), start.Origin.Rotate(Vector3.UnitY),
            start.Origin.Rotate(Vector3.UnitZ), rawHead);
        var turned = start.MoveHead(rawPose, first, Vector3.Zero);
        Check(Vector3.Distance(turned.Origin.Unrotate(rawHead - turned.Origin.Position), first with { Y = head.TY }) < .001f,
            "Circle jump preserves height and reaches its point");
        Check(Vector3.Distance(turned.Origin.Unrotate(rawForward), -Vector3.UnitX) < .001f,
            "Circle jump faces the center");
        Check(Vector3.Distance(turned.Origin.Position + turned.Origin.Rotate(turned.Corners[0]), oldCorner) < .001f,
            "Turning keeps the physical boundaries fixed");
        playSpace.JumpInPattern(start, rawPose, first, Vector3.Zero);
        playSpace.Reset();
        Check(ReferenceEquals(submitted[^1], start), "Reset removes circle translation and rotation");
        playSpace.Drag(start, -Vector3.UnitY);
        Check(submitted[^1].Origin.Position == start.Origin.Position + Vector3.UnitY,
            "Space Drag moves opposite the physical pull, including vertically");
        Check(submitted[^1].Origin.Position + submitted[^1].Origin.Rotate(submitted[^1].Corners[0]) == oldCorner,
            "Space Drag keeps the physical boundary fixed");
        Check(playSpace.Offset == -Vector3.UnitY, "Live coordinates reflect the applied play-space offset");
        var accelerated = new DragControls(2) { AccelerationStrength = 1m };
        Check(accelerated.Scale(Vector3.UnitX, .5f).Length() > accelerated.Scale(Vector3.UnitX, 1f).Length() &&
            new DragControls(2).Scale(Vector3.UnitX, .5f) == 2 * Vector3.UnitX,
            "Drag multiplier and speed acceleration");
        Check(accelerated.Scale(Vector3.UnitX, .5f) == 5 * Vector3.UnitX &&
            (accelerated with { AccelerationStrength = 2 }).Scale(Vector3.UnitX, .5f) == 8 * Vector3.UnitX &&
            (accelerated with { AccelerationStrength = 0 }).Scale(Vector3.UnitX, .5f) == 2 * Vector3.UnitX,
            "Strength scales only the acceleration boost and 1x retains the original movement");
        var dragPanel = panel with { Mode = TeleportMode.SpaceDrag, Drag = accelerated };
        Check(DashboardPanel.HitTest(new PointF(305, 350), dragPanel) == DashboardAction.StrengthDown &&
            DashboardPanel.HitTest(new PointF(470, 350), dragPanel) == DashboardAction.StrengthUp &&
            DashboardPanel.HitTest(new PointF(470, 350), dragPanel with { Drag = DragControls.Default }) == DashboardAction.StrengthUp,
            "Acceleration strength is adjustable from 0x");
        var turnInPlace = start.TurnAroundHead(rawHead, -MathF.PI / 2);
        Check(Vector3.Distance(turnInPlace.Origin.Unrotate(rawHead - turnInPlace.Origin.Position), head.Position) < .001f &&
            Vector3.Distance(turnInPlace.Origin.Unrotate(rawForward), Vector3.UnitX) < .001f,
            "Right Space Turn pivots about the headset without shifting it");
        var turnOptions = TurnControls.Default;
        Check(Math.Abs(turnOptions.Angle(1, 1) + MathF.PI) < .0001f, "1× turn matches the former 2× speed");
        Check(Math.Abs((turnOptions with { Multiplier = 2 }).Angle(1, .05f) - turnOptions.Angle(1, .05f) * 2) < .0001f &&
            (turnOptions with { Enabled = false }).Angle(1, .05f) == 0 && turnOptions.Angle(.1f, .05f) == 0,
            "Space Turn toggle, speed multiplier and dead zone");
        var transitionPanel = panel with { Mode = TeleportMode.Normal, Turn = turnOptions };
        Check(DashboardPanel.HitTest(new PointF(600, 350), transitionPanel) == DashboardAction.ToggleTurn &&
            DashboardPanel.HitTest(new PointF(460, 350), transitionPanel) == DashboardAction.TurnUp &&
            DashboardPanel.HitTest(new PointF(460, 350), transitionPanel with { Turn = turnOptions with { Enabled = false } }) == DashboardAction.None,
            "Normal mode exposes Space Turn controls");
        var fast = new FloorPattern(start, Vector3.Zero, Vector3.UnitX,
            circle.Settings with { Interval = TimeSpan.FromMilliseconds(10) });
        fast.TakePoint(0);
        Check(!fast.Due(9) && fast.Due(10), "10 ms minimum interval");
        fast.TakePoint(13);
        Check(!fast.Due(19) && fast.Due(20), "Late timer ticks do not accumulate delay");
        var guidePose = CircleGuide.Pose(Vector3.Zero, FloorPattern.StartAngle(Vector3.Zero, Vector3.UnitX));
        Check(Vector3.Distance(guidePose.Rotate(Vector3.UnitX) * 5, first) < .001f, "Circle guide aligns with first landing point");
        Check(SweepControls.Default.EffectiveRowDistance == 1.5m &&
            SweepControls.SnapRowDistance(1.67m) == 1.75m && SweepControls.SnapRowDistance(.05m) == .25m,
            "Sweep row gap defaults to 1.5 m and snaps older gaps to quarter-meter steps");
        var sweepFixture = new SweepControls(10, 3, 500, PointsPerRow: 8);
        var sweepRun = new FloorPattern(start, Vector3.Zero, Vector3.UnitZ, sweepFixture);
        var sweepPoints = Enumerable.Range(0, 24).Select(i => sweepRun.TakePoint(i * 500)).ToArray();
        Check(sweepPoints[0].X < sweepPoints[7].X && sweepPoints[7].X == sweepPoints[8].X &&
            sweepPoints[8].Z < sweepPoints[7].Z && sweepPoints[8].X > sweepPoints[15].X &&
            sweepPoints[15].X == sweepPoints[16].X && sweepRun.TakePoint(12000) == sweepPoints[0],
            "Sweep alternates rows, crosses at the ends and repeats");
        var smoothSweep = new FloorPattern(start, Vector3.Zero, Vector3.UnitZ,
            sweepFixture with { SmoothTransition = true });
        Check(smoothSweep.SampleTransition(0, rawPose) == sweepPoints[0] &&
            Vector3.Distance(smoothSweep.SampleTransition(250, rawPose),
                Vector3.Lerp(sweepPoints[0], sweepPoints[1], .5f)) < .001f &&
            smoothSweep.SampleTransition(500, rawPose) == sweepPoints[1], "Smooth sweep follows the interval");
        var smoothCircle = new FloorPattern(start, Vector3.Zero, Vector3.UnitX,
            circle.Settings with { SmoothTransition = true });
        smoothCircle.SampleTransition(0, rawPose);
        Check(Vector3.Distance(smoothCircle.SampleTransition(500, rawPose),
            new Vector3(5 / MathF.Sqrt(2), 0, 5 / MathF.Sqrt(2))) < .001f,
            "Smooth circle follows the circumference");
        Check(DashboardPanel.HitTest(new Point(850, 550), panel with { Mode = TeleportMode.Circle }) ==
            DashboardAction.PatternTransition &&
            DashboardPanel.HitTest(new Point(850, 550), panel with { Mode = TeleportMode.Sweep }) ==
            DashboardAction.PatternTransition &&
            DashboardPanel.HitTest(new Point(850, 550), panel with { Mode = TeleportMode.Normal }) ==
            DashboardAction.PatternTransition, "All teleport modes expose the movement toggle");
        var travelTimePanel = panel with { Mode = TeleportMode.Normal, Turn = TurnControls.Default };
        Check(DashboardPanel.HitTest(new Point(540, 550), travelTimePanel) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(540, 550), travelTimePanel with
                { Turn = travelTimePanel.Turn with { SmoothTransition = true } }) == DashboardAction.IntervalDown &&
            DashboardPanel.HitTest(new Point(700, 550), travelTimePanel with
                { Turn = travelTimePanel.Turn with { SmoothTransition = true } }) == DashboardAction.IntervalUp,
            "Teleport travel time controls appear only in smooth mode");
        var verticalSweep = new FloorPattern(start, Vector3.Zero, Vector3.UnitZ, sweepFixture with { Vertical = true, RowDistance = 2.5m });
        var verticalPoints = Enumerable.Range(0, 9).Select(i => verticalSweep.TakePoint(i * 500)).ToArray();
        Check(MathF.Abs(verticalPoints[0].Y) < .001f && verticalPoints[0].Y == verticalPoints[7].Y &&
            MathF.Abs(verticalPoints[8].Y - verticalPoints[7].Y - 2.5f) < .001f && verticalPoints[7].X == verticalPoints[8].X &&
            MathF.Abs(verticalPoints[0].Z - verticalPoints[8].Z) < .001f &&
            DashboardPanel.HitTest(new Point(600, 550), panel with { Mode = TeleportMode.Sweep }) == DashboardAction.SweepDirection,
            "Vertical sweep starts at floor level and changes height between rows");
        playSpace.JumpInPattern(start, rawPose, verticalPoints[8], null, verticalSweep.MovesVertically);
        var elevated = submitted[^1].Origin.Unrotate(rawHead - submitted[^1].Origin.Position);
        Check(MathF.Abs(elevated.Y - head.TY - verticalPoints[8].Y) < .001f,
            "Vertical sweep adds the row height to the user's tracked height");
        var combinedSweep = new FloorPattern(start, Vector3.Zero, Vector3.UnitZ,
            SweepControls.Default with { Rows = 2, PointsPerRow = 2, Stacked = true, RowDistance = 2m });
        var stacked = Enumerable.Range(0, 8).Select(i => combinedSweep.TakePoint(i * 500)).ToArray();
        Check(stacked.Take(4).Select(p => p.Z).Distinct().Count() == 2 &&
            Vector3.Distance(stacked[4] - stacked[3], Vector3.UnitY * 2) < .001f &&
            Vector3.Distance(stacked[7] - stacked[0], Vector3.UnitY * 2) < .001f,
            "Stacked sweep covers two floor rows per height and climbs at the end of each layer");
        var oneRow = new FloorPattern(start, Vector3.Zero, Vector3.UnitZ,
            SweepControls.Default with { Rows = 1, PointsPerRow = 2, Stacked = true });
        var firstInRow = oneRow.TakePoint(0);
        Check(oneRow.TakePoint(500) != firstInRow && oneRow.TakePoint(1000) == firstInRow,
            "One-row stacked sweep plays and repeats a single row");
        var randomSweep = new FloorPattern(start, Vector3.Zero, Vector3.UnitZ,
            sweepFixture with { Rows = 2, PointsPerRow = 3, Random = true });
        var shuffled = Enumerable.Range(0, 6).Select(i => randomSweep.TakePoint(i * 500)).ToArray();
        Check(shuffled.Distinct().Count() == 6 && !randomSweep.Due(2999) && randomSweep.Due(3000) &&
            shuffled[^1] != randomSweep.TakePoint(3000), "Sweep random order visits each point per pass at 500 ms");
        Vector3 placed = new(6, 0, -4);
        playSpace.Drag(start, new Vector3(3, -1, 2));
        playSpace.JumpToRecordedPoint(placed, rawHead);
        var destination = submitted[^1].Origin.Unrotate(rawHead - submitted[^1].Origin.Position);
        Check(Vector3.Distance(destination, placed with { Y = head.TY - 1 }) < .001f,
            "A custom jump reaches the recorded point and preserves height");
        var firstVisit = submitted[^1];
        playSpace.JumpToRecordedPoint(placed + Vector3.UnitX, rawHead);
        playSpace.JumpToRecordedPoint(placed, rawHead);
        Check(submitted[^1].Matches(firstVisit), "Looping through custom points does not accumulate an offset");
        var recordedPosition = new Vector3(4, 2.25f, -3);
        playSpace.JumpToRecordedPose(recordedPosition, MathF.PI / 2, rawPose);
        var recordedOrigin = submitted[^1].Origin;
        Check(Vector3.Distance(recordedOrigin.Unrotate(rawHead - recordedOrigin.Position), recordedPosition) < .001f &&
            Vector3.Distance(recordedOrigin.Unrotate(rawPose.Forward), -Vector3.UnitX) < .001f,
            "Named custom patterns restore recorded height and facing");
        playSpace.JumpToRecordedPoint(placed, rawHead, allowHeight: true);
        var positionOnly = submitted[^1].Origin;
        Check(Vector3.Distance(positionOnly.Unrotate(rawHead - positionOnly.Position), placed) < .001f &&
            Vector3.Distance(positionOnly.Forward, recordedOrigin.Forward) < .001f,
            "Rotation off restores recorded height and preserves facing");
        playSpace.JumpToRecordedPose(recordedPosition, MathF.PI / 2, rawPose, allowHeight: false);
        var flatOrigin = submitted[^1].Origin;
        Check(Vector3.Distance(flatOrigin.Unrotate(rawHead - flatOrigin.Position), recordedPosition with { Y = placed.Y }) < .001f &&
            Vector3.Distance(flatOrigin.Unrotate(rawPose.Forward), -Vector3.UnitX) < .001f,
            "Height off preserves headset height and restores recorded facing");
        var draft = new SavedPattern([placed, placed + Vector3.UnitX], 70);
        var aimedStart = new Vector3(12, 0, -7);
        var aimedPlayback = new CustomPlayback(draft with { RandomOrder = true }, aimedStart);
        var (firstAimedPoint, firstAimedIndex) = aimedPlayback.TakePoint(0);
        Check(firstAimedPoint == new Vector3(aimedStart.X, draft.Points[0].Y, aimedStart.Z) && firstAimedIndex == 1,
            "Custom playback starts at the pointer and preserves the recorded height");
        var playback = new CustomPlayback(draft);
        Check(playback.TakePoint(0).Point == placed && !playback.Due(69) && playback.Due(70) &&
            playback.TakePoint(70).Index == 2 && playback.TakePoint(140).Index == 1,
            "Custom playback follows the recorded order and loops at the saved interval");
        string savedPath = Path.Combine(Path.GetTempPath(), $"space-teleporter-test-{Guid.NewGuid():N}.json");
        SettingsChecks(savedPath, panel, draft, placed, recordedPosition);
        UiChecks(savedPath);
        return "All targeting, boundary, recovery, shared controls, Space Drag, Space Turn, custom pattern and settings checks passed.";
    }
}
