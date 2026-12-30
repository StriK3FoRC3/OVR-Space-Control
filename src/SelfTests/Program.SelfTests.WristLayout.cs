// Program: self-test wrist menu geometry, wrist settings page and the wrist menu layout editor checks.
using System.Numerics;
using System.Runtime.InteropServices;

internal static partial class Program
{
    private static void TestWristGeometry(SelfTestContext ctx)
    {
        var panel = ctx.Panel;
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
            Check(WristMenu.Intersect(panelPose, width, height, new Vector3(0, 1, -1), Vector3.UnitZ) is null &&
                WristMenu.Intersect(panelPose, width, height, new Vector3(0, 1, -1), new Vector3(0, .05f, 1)) is null &&
                WristMenu.Intersect(panelPose, width, height, new Vector3(0, 1, 0), -Vector3.UnitZ) is not null,
                "A pointer ray from behind the wrist panel is rejected (no mirrored hit); from the front it still hits");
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
                // The owner's default placement is tilted toward the eyes (about 26 / 31 degrees from straight up): pin the measured values.
                float expectedUp = hand == WristMenuHand.Left ? 0.8994623f : 0.85900116f;
                facesUp &= Math.Abs(Vector3.Dot(pose.Rotate(Vector3.UnitZ), Vector3.UnitY) - expectedUp) < .001f &&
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
            var twoModes = WristLayout.Create(["SpaceDrag", "Flight"], 2, 1);
            Check(layoutsOk && twoModes.Items.Count == 2 && twoModes.Bounds(0).Y == twoModes.Bounds(1).Y && twoModes.Bounds(0).X < twoModes.Bounds(1).X &&
                WristLayout.All.Bounds(0) == new Rectangle(14, 14, 225, 131) && WristLayout.All.Bounds(4).Y > WristLayout.All.Bounds(0).Y &&
                WristLayout.All.RowOfSlot(2) == 0 && WristLayout.All.RowOfSlot(3) == 1 && WristLayout.All.Entries.Count == WristMenu.Count + 3 && WristLayout.All.RowOfSlot(8) == 2,
                "Every choice of wrist menu modes lays out without overlaps, and all modes keep the three on the top row and three below, then three toggles");
        }
        var wristSettings = panel with { SettingsOpen = true };
        var wristPage = wristSettings with { WristSettingsOpen = true };
        var wristLeft = wristPage with { WristMenu = WristMenuHand.Left };
        var wristRight = wristPage with { WristMenu = WristMenuHand.Right, WristMenuPointedTransparency = 20 }; // mid-range, so both pointed buttons answer
        var wristRows = DashboardPanel.WristSettingsRows(wristRight);
        Rectangle PillOf(DashboardAction down) => wristRows.First(row => row.Kind == RowKind.Stepper && row.Action == down).Pill;
        Check(ClickCentreGives(wristSettings, DashboardAction.WristSettings) &&
            DashboardPanel.HitTest(new Point(566, 655), wristSettings) == DashboardAction.None && // the gap between the two Settings cards
            ClickCentreGives(wristPage, DashboardAction.WristSettings) && ClickCentreGives(wristPage, DashboardAction.WristMenu) &&
            !HasTarget(wristPage, DashboardAction.WristSizeDown) && !HasTarget(wristPage, DashboardAction.WristSizeUp) &&
            ClickCentreGives(wristLeft, DashboardAction.WristSizeDown) && ClickCentreGives(wristLeft, DashboardAction.WristSizeUp) &&
            DashboardPanel.HitTest(Centre(wristRows.First(row => row.Action == DashboardAction.WristSizeDown).ValueBox), wristLeft) == DashboardAction.None &&
            // The value areas between each stepper's "-" and "+" answer nothing.
            new[] { DashboardAction.WristTransparencyDown, DashboardAction.WristHideAngleDown, DashboardAction.WristPointedDown }.All(down =>
                DashboardPanel.HitTest(Centre(wristRows.First(row => row.Kind == RowKind.Stepper && row.Action == down).ValueBox), wristRight) == DashboardAction.None) &&
            ClickCentreGives(wristRight, DashboardAction.WristResetSettings) &&
            new[] { DashboardAction.WristTransparencyDown, DashboardAction.WristTransparencyUp, DashboardAction.WristHideAngleDown, DashboardAction.WristHideAngleUp,
                DashboardAction.WristPointedDown, DashboardAction.WristPointedUp, DashboardAction.WristOutlineAlways, DashboardAction.WristBackground }.All(action =>
                    ClickCentreGives(wristRight, action) && !HasTarget(wristPage, action)) &&
            ClickCentreGives(wristRight, DashboardAction.WristLayoutEdit) && ClickCentreGives(wristPage, DashboardAction.WristLayoutEdit) &&
            DashboardPanel.HitTest(new Point(566, 455), wristRight) == DashboardAction.None && // the gap between the two cards
            Math.Abs(WristMenu.WidthFor(100) - .16f) < .0001f,
            "Wrist menu settings open from Customize, close with Done, size is locked while the menu is off, and 100% is 16 cm");
        // Geometry (looked-up rectangles): Reset settings sits left of Done on one line above the cards, and the steppers of a card line up in one column.
        var resetTarget = TargetOf(wristRight, DashboardAction.WristResetSettings);
        var doneTarget = TargetOf(wristRight, DashboardAction.WristSettings);
        var sizePill = PillOf(DashboardAction.WristSizeDown);
        var hideAnglePill = PillOf(DashboardAction.WristHideAngleDown);
        Check(resetTarget.Y == doneTarget.Y && resetTarget.Right < doneTarget.Left && doneTarget.Right > DashboardPanel.Width - 24 &&
            sizePill.X == PillOf(DashboardAction.WristTransparencyDown).X && sizePill.Width == PillOf(DashboardAction.WristTransparencyDown).Width &&
            hideAnglePill.X == PillOf(DashboardAction.WristPointedDown).X && hideAnglePill.X > sizePill.Right &&
            TargetOf(wristRight, DashboardAction.WristLayoutEdit).Y > TargetOf(wristRight, DashboardAction.WristTransparencyDown).Y &&
            TargetOf(wristRight, DashboardAction.WristBackground).Y > TargetOf(wristRight, DashboardAction.WristOutlineAlways).Y,
            "On the wrist menu settings page Reset settings sits left of Done on one line, and the steppers of each card line up in one column");
    }

    private static void TestWristLayoutEditor(SelfTestContext ctx)
    {
        var panel = ctx.Panel;
        var wristPage = ctx.WristPage;
        {
            // Wrist menu layout editor: Columns and Rows steppers, a to-scale picture of the grid and the list of items that are not on the menu.
            var layoutPage = wristPage with { WristLayoutOpen = true, WristColumns = 4, WristRows = 2,
                WristSlots = [.. WristMenu.Items.Select(item => item.Mode.ToString()), null, null] };
            static Point Middle(Rectangle r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);
            var places = DashboardPanel.WristEditorGeometryFor(4, 2); // the grid of layoutPage and the pages made from it
            Point ListCard(int index, int scroll = 0) => Middle(places.Card(index, scroll));
            var columnsRows = new[] { DashboardAction.WristColumnsDown, DashboardAction.WristColumnsUp, DashboardAction.WristRowsDown, DashboardAction.WristRowsUp };
            Check(ClickCentreGives(layoutPage, DashboardAction.WristLayoutEdit) && ClickCentreGives(layoutPage, DashboardAction.WristLayoutCancel) &&
                columnsRows.All(action => ClickCentreGives(layoutPage, action)) &&
                !HasTarget(layoutPage with { WristColumns = 1 }, DashboardAction.WristColumnsDown) && HasTarget(layoutPage with { WristColumns = 1 }, DashboardAction.WristColumnsUp) &&
                !HasTarget(layoutPage with { WristColumns = WristLayout.MaxColumns }, DashboardAction.WristColumnsUp) && HasTarget(layoutPage with { WristColumns = WristLayout.MaxColumns }, DashboardAction.WristColumnsDown) &&
                !HasTarget(layoutPage with { WristRows = 1 }, DashboardAction.WristRowsDown) && HasTarget(layoutPage with { WristRows = 1 }, DashboardAction.WristRowsUp) &&
                !HasTarget(layoutPage with { WristRows = WristLayout.MaxRows }, DashboardAction.WristRowsUp) && HasTarget(layoutPage with { WristRows = WristLayout.MaxRows }, DashboardAction.WristRowsDown),
                "The wrist layout editor's Cancel and Save buttons and Columns and Rows steppers hit where they are drawn, and stop at their limits");
            // Geometry: Cancel left of Save on one line, Columns left of Rows on one line, both above the picture and the list.
            var cancelTile = TargetOf(layoutPage, DashboardAction.WristLayoutCancel);
            var saveTile = TargetOf(layoutPage, DashboardAction.WristLayoutEdit);
            var columnsMinus = TargetOf(layoutPage, DashboardAction.WristColumnsDown);
            var rowsMinus = TargetOf(layoutPage, DashboardAction.WristRowsDown);
            Check(cancelTile.Y == saveTile.Y && cancelTile.Right < saveTile.Left && saveTile.Right > DashboardPanel.Width - 24 &&
                columnsMinus.Y == rowsMinus.Y && columnsMinus.X < rowsMinus.X && Math.Max(columnsMinus.Bottom, rowsMinus.Bottom) < places.PictureArea.Top &&
                Math.Max(columnsMinus.Bottom, rowsMinus.Bottom) < places.ListArea.Top && saveTile.Bottom < columnsMinus.Top,
                "On the wrist layout editor Cancel sits left of Save, Columns left of Rows, and both lines lie above the picture and the list");
            // The grid picture is to scale (cell sizes keep their ratio at every grid size), fits beside the list, and only placed buttons answer.
            var biggestPlaces = DashboardPanel.WristEditorGeometryFor(WristLayout.MaxColumns, WristLayout.MaxRows);
            var biggestPicture = biggestPlaces.Picture;
            var cellHits = Enumerable.Range(0, 8).Select(cell => DashboardPanel.HitTest(Middle(DashboardPanel.WristPictureCell(cell, 4, 2)), layoutPage)).ToArray();
            var modeKeys = WristMenu.Items.Select(item => item.Mode.ToString()).ToArray();
            var wideEditor = layoutPage with { WristColumns = 6, WristRows = 3,
                WristSlots = [modeKeys[0], modeKeys[1], modeKeys[2], modeKeys[3], null, null, modeKeys[4], modeKeys[5], .. new string?[10]] };
            Check(Enumerable.Range(0, 6).All(cell => cellHits[cell] == DashboardAction.WristGridCell + cell) && cellHits[6] == DashboardAction.None && cellHits[7] == DashboardAction.None &&
                DashboardPanel.HitTest(Middle(DashboardPanel.WristPictureCell(7, 6, 3)), wideEditor) == DashboardAction.WristGridCell + 7 &&
                DashboardPanel.HitTest(Middle(DashboardPanel.WristPictureCell(5, 6, 3)), wideEditor) == DashboardAction.None &&
                biggestPicture.Right < biggestPlaces.ListArea.Left && biggestPicture.Bottom <= biggestPlaces.MenuCard.Bottom - 14 && // it stays inside the card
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
                // Grids at the scale cap draw their buttons at one size, never smaller than a width-limited grid's.
                DashboardPanel.WristPictureCell(0, 3, 2).Width == DashboardPanel.WristPictureCell(0, 2, 2).Width && DashboardPanel.WristPictureCell(0, 3, 2).Width >= DashboardPanel.WristPictureCell(0, 4, 2).Width &&
                DashboardPanel.WristPictureCell(0, 4, 2).Width >= 140 &&
                DashboardPanel.WristEditorGeometryFor(6, 4).PictureArea.Contains(picture6x4) && picture2x1.Right <= DashboardPanel.WristEditorGeometryFor(2, 1).PictureArea.Right &&
                Math.Abs(DashboardPanel.WristPictureCell(0, 6, 4).Width / (double)DashboardPanel.WristPictureCell(0, 6, 4).Height - 225.0 / 131) < .05 &&
                Math.Abs(DashboardPanel.WristPictureCell(0, 2, 1).Width / (double)DashboardPanel.WristPictureCell(0, 2, 1).Height - 225.0 / 131) < .05,
                "The grid picture gets wider with more columns and narrower with fewer, keeps the cell shape and stays inside its area");
            // The list shows what is not on the menu; with many saved patterns it scrolls, cards hit at their scrolled position and clipped to the list.
            var morePatterns = Enumerable.Range(0, 10).Select(i => ($"p{i}.json", $"Pattern {i}")).ToArray();
            var withPatterns = layoutPage with { WristPatterns = morePatterns };
            var scrolled = withPatterns with { WristScroll = 100 };
            var withoutFly = layoutPage with { WristSlots = ["SpaceDrag", "SpaceDrag3D", null, "Teleport", "Circle", "Sweep", null, null] };
            int listTop = places.ListArea.Top, listBottom = places.ListArea.Bottom;
            var thumbTop = places.ScrollThumb(0, 15);
            var thumbEnd = places.ScrollThumb(places.ScrollMax(15), 15);
            Check(DashboardPanel.WristItemCount(layoutPage) == 19 && DashboardPanel.WristItemCount(withPatterns) == 29 && DashboardPanel.WristItemCount(withoutFly) == 20 &&
                DashboardPanel.WristPalette(withoutFly)[0].Mode == TeleportMode.Flight && DashboardPanel.WristPalette(layoutPage)[0].Toggle == WristToggle.IdleBobbing &&
                places.ScrollMax(6) == 0 && places.ScrollMax(7) > 0 && places.ScrollMax(15) == 656 - places.ListArea.Height &&
                DashboardPanel.HitTest(ListCard(0), layoutPage) == DashboardAction.WristPaletteItem &&
                DashboardPanel.HitTest(ListCard(1), layoutPage) == DashboardAction.WristPaletteItem + 1 &&
                DashboardPanel.HitTest(ListCard(4), layoutPage) == DashboardAction.WristPaletteItem + 4 &&
                DashboardPanel.HitTest(ListCard(8), layoutPage) == DashboardAction.None &&
                DashboardPanel.HitTest(Middle(places.ScrollTrack), layoutPage) == DashboardAction.WristScroll &&
                DashboardPanel.HitTest(Middle(places.ScrollTrack), withPatterns) == DashboardAction.WristScroll &&
                DashboardPanel.HitTest(Middle(places.ScrollTrack), scrolled) == DashboardAction.WristScroll &&
                DashboardPanel.HitTest(new Point(1008, listBottom - 8), withPatterns) == DashboardAction.WristPaletteItem + 7 &&
                DashboardPanel.HitTest(new Point(1008, listBottom + 1), withPatterns) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(1008, listBottom - 1), scrolled) == DashboardAction.WristPaletteItem + 9 &&
                DashboardPanel.HitTest(new Point(1008, listBottom + 1), scrolled) == DashboardAction.None &&
                DashboardPanel.HitTarget(new PointF(1008, listBottom - 1), scrolled).Bounds.Bottom == listBottom &&
                DashboardPanel.HitTest(new Point(1008, listTop + 1), scrolled) == DashboardAction.WristPaletteItem + 3 &&
                DashboardPanel.HitTest(new Point(1008, listTop - 1), scrolled) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(868, listBottom - 34), withPatterns with { WristScroll = 5000 }) == DashboardAction.WristPaletteItem + 28,
                "The wrist item list holds what is not on the menu in two columns, scrolls by pixels, hits cards at their scrolled position and clips them at the list edges");
            // Expected indices computed from the card geometry (not literals): the card under a point of the scrolled list, clipped to the list.
            DashboardAction CardAt(PanelState state, Point p) => Enumerable.Range(0, DashboardPanel.WristItemCount(state))
                .Where(i => places.Card(i, state.WristScroll).Contains(p)).Select(i => DashboardAction.WristPaletteItem + i).DefaultIfEmpty(DashboardAction.None).First();
            Check(new[] { listBottom - 1, listTop + 1, listBottom - 34 }.All(y => new[] { 1008, 868 }.All(x =>
                    DashboardPanel.HitTest(new Point(x, y), scrolled) == CardAt(scrolled, new Point(x, y)))),
                "The scrolled wrist item list answers with the card its geometry puts under each point");
            Check(thumbTop.Top == places.ScrollTrack.Top &&thumbEnd.Bottom == places.ScrollTrack.Bottom &&
                thumbTop.Height < places.ScrollTrack.Height && thumbTop.Height > 30 &&
                places.ScrollThumb(0, 40).Height < thumbTop.Height,
                "The scroll thumb is proportional to the visible share of the list");

            // The grid: every button keeps its size, so the texture and the overlay grow with the columns and rows (default 3 x 3 = 723 x 441).
            var library = new[] { ("a.json", "Pattern 1"), ("b.json", "Pattern 2"), ("c.json", "Corkscrew dive") };
            var smallest = WristLayout.Create(["Flight"], 1, 1);
            var biggest = WristLayout.Create(["Flight"], 6, 4);
            var clamped = WristLayout.Create(["Flight"], 99, 0);
            float growWidth = WristMenu.WidthFor(100, biggest), growHeight = WristMenu.HeightFor(growWidth, biggest);
            Check(WristLayout.All.TextureSize == new Size(723, 441) && smallest.TextureSize == new Size(253, 159) && biggest.TextureSize == new Size(1428, 582) &&
                biggest.TextureWidth <= 2048 && clamped.Columns == 10 && clamped.Rows == 1 &&
                WristLayout.TextureWidthFor(5) > WristLayout.TextureWidthFor(4) && WristLayout.TextureHeightFor(3) > WristLayout.TextureHeightFor(2) &&
                Math.Abs(WristMenu.WidthFor(100, WristLayout.All) - .16f) < 1e-6f && Math.Abs(growWidth - .16f * 1428 / 723) < 1e-5f &&
                Math.Abs(growHeight / growWidth - 582f / 1428) < 1e-5f && Math.Abs(WristMenu.WidthFor(50, biggest) - growWidth / 2) < 1e-6f &&
                WristMenu.Render(TeleportMode.Flight, biggest).Length == 1428 * 582 * 4 && WristMenu.Render(TeleportMode.Flight, smallest).Length == 253 * 159 * 4 &&
                WristMenu.RenderGrabOutline(biggest.TextureSize).Length == 1428 * 582 * 4 &&
                WristLayout.All.Bounds(0).Width == biggest.Bounds(0).Width && WristLayout.All.Bounds(0).Height == biggest.Bounds(0).Height,
                "The wrist menu texture and overlay grow with the columns and rows while every button keeps its size, and stay unscaled up to 6 x 4 (the 2048 pixel upload cap only applies to wider grids, see the 10 x 10 checks)");
            CheckTenByTen(ctx);
            // Hit-testing in a grid that is not the default: buttons, empty cells, gaps, and the overlay maths for its different aspect ratio.
            string?[] wideSlots = ["Flight", "toggle:Walls", null, "pattern:b.json", "Sweep", null, "toggle:IdleBobbing", "ghost", "SpaceDrag", null, "pattern:gone.json", "Flight", "Teleport", null, "Circle"];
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
                wide.RowOfSlot(0) == 0 && wide.RowOfSlot(5) == 1 && wide.RowOfSlot(7) == 2 && wide.HasToggles && WristLayout.All.HasToggles &&
                wide.Entries.Count(e => e.IsToggle) == 2 && wide.Entries[2].Pattern == "b.json" && wide.Entries.Select(e => e.Key).Distinct().Count() == 8,
                "In a non-default grid every placed button hits where it is drawn, empty cells and gaps hit nothing, unknown and repeated items are left out, and overlays sit on their buttons");
            // Resizing keeps every item in its row and column; items in cells that are gone are back in the list.
            string?[] grid42 = ["SpaceDrag", "SpaceDrag3D", "Flight", "Teleport", "Circle", "Sweep", "Custom", null];
            var narrower = WristLayout.Resize(grid42, 4, 2, 3, 2);
            var shorter = WristLayout.Resize(grid42, 4, 2, 4, 1);
            var bigger = WristLayout.Resize(grid42, 4, 2, 5, 3);
            Check(narrower.SequenceEqual(["SpaceDrag", "SpaceDrag3D", "Flight", "Circle", "Sweep", "Custom"]) && shorter.SequenceEqual(["SpaceDrag", "SpaceDrag3D", "Flight", "Teleport"]) &&
                bigger.Length == 15 && bigger[0] == "SpaceDrag" && bigger[3] == "Teleport" && bigger[4] == null && bigger[5] == "Circle" && bigger[7] == "Custom" && bigger.Skip(10).All(key => key is null) &&
                WristLayout.Palette(narrower, library).Any(e => e.Mode == TeleportMode.Teleport && !e.IsPattern) && WristLayout.Palette(narrower, library).Count == 23 &&
                WristLayout.Resize(null, 4, 2, 2, 2).Length == 4 && WristLayout.Resize(grid42, 4, 2, 4, 2).SequenceEqual(grid42),
                "Resizing the grid keeps each item in its row and column and drops the ones in removed cells (they return to the list)");
            // Dragging: from the list onto an empty or occupied cell, between cells (swap or move) and back to the list or off the grid.
            string?[] strip = ["Flight", "Teleport", null, null];
            Check(WristLayout.Drop(strip, "Circle", -1, 2).SequenceEqual(["Flight", "Teleport", "Circle", null]) &&
                WristLayout.Drop(strip, "Circle", -1, 1).SequenceEqual(["Flight", "Circle", null, null]) &&
                WristLayout.Drop(strip, "Teleport", 1, 0).SequenceEqual(["Teleport", "Flight", null, null]) &&
                WristLayout.Drop(strip, "Teleport", 1, 3).SequenceEqual(["Flight", null, null, "Teleport"]) &&
                WristLayout.Drop(strip, "Teleport", 1, -1).SequenceEqual(["Flight", null, null, null]) &&
                WristLayout.Drop(strip, "Flight", 0, 0).SequenceEqual(strip) && WristLayout.Drop(strip, "Flight", 0, 9).SequenceEqual([null, "Teleport", null, null]) &&
                WristLayout.Drop(strip, "Circle", -1, -1).SequenceEqual(strip) && WristLayout.Drop(strip, "Flight", -1, 3).Count(key => key == "Flight") == 1 &&
                WristLayout.FirstEmptyCell(strip) == 2 && WristLayout.FirstEmptyCell(["a", "b"]) == -1 && strip[2] is null,
                "Dropping an item places it, swaps or replaces on an occupied cell, moves it to an empty one, removes it off the grid, and never repeats it");
            // Wide buttons: the key sits in the left cell and the span marker in the right one; they cover two cells of a row.
            string? wm = WristLayout.SpanMarker;
            string?[] baseRow = ["Flight", "Teleport", null, null, "Circle", null, null, null];
            string?[] wideCard = ["Sweep", wm, null, null, "Circle", null, null, null];
            string?[] twoWide = ["Flight", wm, "Teleport", wm, null, null, null, null];
            Check(WristLayout.Drop(baseRow, 4, "Sweep", -1, 2, true).SequenceEqual(["Flight", "Teleport", "Sweep", wm, "Circle", null, null, null]) &&
                WristLayout.Drop(baseRow, 4, "Sweep", -1, 0, true).SequenceEqual(wideCard) &&
                WristLayout.Drop(baseRow, 4, "Circle", 4, 0, true).SequenceEqual(["Circle", wm, null, null, "Flight", null, null, null]) &&
                WristLayout.Drop(baseRow, 4, "Sweep", -1, 3, true).SequenceEqual(["Flight", "Teleport", null, "Sweep", "Circle", null, null, null]) &&
                WristLayout.Drop(baseRow, 4, "Sweep", -1, 7, true).SequenceEqual(["Flight", "Teleport", null, null, "Circle", null, null, "Sweep"]) &&
                WristLayout.Drop(wideCard, 4, "Sweep", 0, 1, true).SequenceEqual([null, "Sweep", wm, null, "Circle", null, null, null]) &&
                WristLayout.Drop(wideCard, 4, "Sweep", 0, 0, true).SequenceEqual(wideCard),
                "Dropping on the line between two cells makes a wide button; the buttons under it are swapped into the cells it left or go back to the list; it never spills over a row end");
            Check(WristLayout.Drop(wideCard, 4, "Sweep", 0, 2, false).SequenceEqual([null, null, "Sweep", null, "Circle", null, null, null]) &&
                WristLayout.Drop(wideCard, 4, "Sweep", 0, 0, false).SequenceEqual(["Sweep", null, null, null, "Circle", null, null, null]) &&
                WristLayout.Drop(wideCard, 4, "Sweep", 0, 4, false).SequenceEqual(["Circle", null, null, null, "Sweep", null, null, null]) &&
                WristLayout.Drop(wideCard, 4, "Circle", 4, 1, false).SequenceEqual([null, "Circle", null, null, "Sweep", null, null, null]) &&
                WristLayout.Drop(wideCard, 4, "Teleport", -1, 1, false).SequenceEqual([null, "Teleport", null, null, "Circle", null, null, null]) &&
                WristLayout.Drop(wideCard, 4, "Sweep", 0, -1, false).SequenceEqual([null, null, null, null, "Circle", null, null, null]) &&
                WristLayout.Drop(twoWide, 4, "Flight", 0, 2, true).SequenceEqual(["Teleport", wm, "Flight", wm, null, null, null, null]),
                "A wide button dropped on the middle of one cell is a single one again; a button dropped on a wide one replaces or swaps the whole wide button");
            var wideLayout = WristLayout.Create(wideCard, 4, 2);
            var wideRight = WristLayout.Create(["Flight", "Teleport", wm, "Sweep", null, null, null, wm], 4, 2);
            var wideSlot = WristLayout.Create(["Flight", wm, "Teleport", null, "Circle", null, null, null], 4, 2);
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
                WristMenu.Render(TeleportMode.Flight, wideSlot).Length == wideSlot.TextureWidth * wideSlot.TextureHeight * 4 &&
                !WristMenu.Render(TeleportMode.Flight, wideSlot).SequenceEqual(WristMenu.Render(TeleportMode.Flight, WristLayout.Create(["Flight", null, "Teleport", null, "Circle", null, null, null], 4, 2))) &&
                WristMenu.SelectedSlot(TeleportMode.Flight, wideSlot) == 0 && wideRight.Entries.Count == 3 && wideRight.SpanOfSlot(2) == 1,
                "A wide button on the wrist covers two cells (and the gap): it hits on both halves, its highlight and selected outline are two cells wide, and a marker with no button before it is ignored");
            string?[] fromFile = WristLayout.Normalize([wm, "Flight", wm, wm, "Teleport", wm], 2, 3, null);
            Check(fromFile.SequenceEqual([null, "Flight", null, null, "Teleport", wm]) &&
                WristLayout.Normalize(["Flight", wm, wm, "Teleport"], 4, 1, null).SequenceEqual(["Flight", wm, null, "Teleport"]) &&
                WristLayout.Normalize(["Flight", "Teleport", null, wm], 4, 1, null).SequenceEqual(["Flight", "Teleport", null, null]) &&
                WristLayout.Palette(["Flight", wm, "Teleport"], null).Count == WristMenu.Count + WristMenu.Toggles.Length - 2 && WristLayout.FirstEmptyCell(["Flight", wm, null]) == 2,
                "A wide button's marker is kept only right of a button in the same row; the list and the first free cell ignore it");
            string?[] cutWide = ["Flight", "Teleport", "Circle", wm, "Sweep", wm, null, null];
            var cutColumns = WristLayout.Resize(cutWide, 4, 2, 3, 2);
            var cutRows = WristLayout.Resize(cutWide, 4, 2, 4, 1);
            var cutBoth = WristLayout.Resize(cutWide, 4, 2, 2, 2);
            var cutAtEdge = WristLayout.Resize(["Flight", wm, null, null], 4, 1, 1, 1);
            var cutLayout = WristLayout.Create(cutColumns, 3, 2);
            Check(cutColumns.SequenceEqual(["Flight", "Teleport", "Circle", "Sweep", wm, null]) && cutLayout.SpanOfSlot(2) == 1 && cutLayout.Entries.Count == 4 && cutLayout.SpanOfSlot(3) == 2 &&
                cutRows.SequenceEqual(["Flight", "Teleport", "Circle", wm]) && cutBoth.SequenceEqual(["Flight", "Teleport", "Sweep", wm]) && cutAtEdge.SequenceEqual(["Flight"]) &&
                WristLayout.Create(cutAtEdge, 1, 1).SpanOfSlot(0) == 1 && WristLayout.Create(["Flight", wm], 1, 2).Entries.Count == 1 && WristLayout.Create(["Flight", wm], 1, 2).SpanOfSlot(0) == 1,
                "Shrinking the columns so they cut a wide button leaves a normal one in its first cell");
            // The items that are not on the menu: modes, the toggles that are not placed and the saved patterns, each exactly once, in that order.
            var notPlaced = WristLayout.Palette(WristLayout.DefaultSlots(), library).Select(e => e.Key).ToArray();
            var afterDelete = WristLayout.Create(["pattern:b.json", "Sweep", "pattern:c.json"], 4, 2, library.Where(item => item.Item1 != "b.json"));
            var renamed = WristLayout.Create(["pattern:b.json", "Sweep"], 4, 2, [("a.json", "Pattern 1"), ("b.json", "Renamed")]);
            var shownPatterns = WristLayout.Create(["pattern:b.json", "Sweep", "pattern:c.json", "toggle:Walls", "SpaceDrag"], 3, 2, library);
            Check(notPlaced.SequenceEqual(["Circle", "Sweep", "toggle:FloorBounce", "toggle:CeilingBounce", "toggle:Boundaries", "toggle:RubberBand", "toggle:Freeze", "toggle:Swing", "toggle:NextWall", "toggle:Upright", "toggle:SmoothReset", "toggle:ResetOffset", "toggle:RollForward45", "toggle:RollBack45", "toggle:RollForward90", "toggle:RollBack90", "pattern:a.json", "pattern:b.json", "pattern:c.json"]) &&
                WristLayout.Catalog(library).Count == WristMenu.Count + WristMenu.Toggles.Length + 3 && WristLayout.Palette(null, null).Count == WristMenu.Count + WristMenu.Toggles.Length &&
                afterDelete.Entries.Count == 2 && afterDelete.Entries[0].Mode == TeleportMode.Sweep && afterDelete.Entries[1].Pattern == "c.json" &&
                renamed.Entries[0].Pattern == "b.json" && renamed.Entries[0].Label == "Renamed" && renamed.Key != WristLayout.Create(["pattern:b.json", "Sweep"], 4, 2, library).Key &&
                shownPatterns.Entries.Count == 5 && shownPatterns.Entries[0].Pattern == "b.json" && shownPatterns.Entries[2].Pattern == "c.json" && shownPatterns.Entries[3].Toggle == WristToggle.Walls &&
                shownPatterns.Entries.Any(e => e.Label == "Corkscrew dive") && shownPatterns.Rows == 2 && shownPatterns.RowOfSlot(3) == 1 &&
                WristLayout.Normalize(["Flight", "flight", "pattern:zzz.json", "toggle:Nope"], 2, 2, library).SequenceEqual(["Flight", null, null, null]),
                "Saved patterns and toggles are wrist menu items: matched by file name or key, dropped when deleted, renamed in place, never repeated");

            // Settings from before the grid become its first cells; new settings round-trip with their empty cells.
            var migrated = WristLayout.Migrate(["Custom", "pattern:b.json", "Sweep", "nonsense"], [TeleportMode.Flight], ["b.json", "ghost.json"]);
            var migratedDefault = WristLayout.Migrate(null, null, null);
            var migratedFew = WristLayout.Migrate(null, [TeleportMode.Circle, TeleportMode.Sweep, TeleportMode.Custom, TeleportMode.Flight], null);
            var migratedAllHidden = WristLayout.Migrate(null, WristMenu.Items.Select(item => item.Mode), null);
            var migratedMany = WristLayout.Migrate(null, null, Enumerable.Range(0, 20).Select(i => $"p{i}.json"));
            var restoredNew = WristLayout.Restore(99, 0, ["Flight", " ", "toggle:Walls"], null, null, null);
            Check(migrated.Columns == 4 && migrated.Rows == 2 &&
                migrated.Slots.SequenceEqual(["pattern:b.json", "Sweep", "SpaceDrag", "SpaceDrag3D", "Teleport", "Circle", "pattern:ghost.json", null]) &&
                migratedDefault.Columns == 4 && migratedDefault.Rows == 2 && migratedDefault.Slots.SequenceEqual(WristMenu.Items.Select(item => item.Mode.ToString()).Append(null).Append(null)) &&
                WristLayout.Restore(0, 0, null, null, null, null) is { Columns: 3, Rows: 3 } fresh && fresh.Slots.SequenceEqual(WristLayout.DefaultSlots()) &&
                WristLayout.Create(fresh.Slots, 3, 3).Key == WristLayout.Default.Key && WristLayout.All.Entries.Count == WristMenu.Count + 3 &&
                migratedFew is { Columns: 3, Rows: 1 } && migratedFew.Slots.SequenceEqual(["SpaceDrag", "SpaceDrag3D", "Teleport"]) &&
                migratedAllHidden.Slots.Count(key => key is not null) == WristMenu.Count &&
                migratedMany is { Columns: 6, Rows: 4 } && migratedMany.Slots.Length == 24 && migratedMany.Slots.All(key => key is not null) && migratedMany.Slots[6] == "pattern:p0.json" &&
                restoredNew is { Columns: 10, Rows: 1 } && restoredNew.Slots.SequenceEqual(["Flight", null, "toggle:Walls", null, null, null, null, null, null, null]) &&
                WristLayout.Restore(3, 3, WristLayout.DefaultSlots(), ["Flight"], [TeleportMode.Circle], null).Slots.SequenceEqual(WristLayout.DefaultSlots()) &&
                WristLayout.GridFor(0) == (1, 1) && WristLayout.GridFor(5) == (4, 2) && WristLayout.GridFor(17) == (5, 4) && WristLayout.GridFor(99) == (6, 4),
                "Settings from before the grid migrate in order (hidden modes left out, ticked patterns kept) into the smallest standard grid; slots from the grid are kept as saved");

            // "Outline always visible": the panel is drawn without the frames (lit face and label stay) and each frame is its own, same-sized texture.
            var layoutForOutline = WristLayout.Create(["pattern:c.json", "Sweep", "SpaceDrag", "toggle:Walls", "toggle:IdleBobbing", null], 3, 2, library);
            int outlineSlot = WristMenu.SelectedSlot(TeleportMode.Custom, layoutForOutline, "c.json");
            var outlineButton = layoutForOutline.Bounds(outlineSlot);
            var outlineTexture = WristMenu.RenderSelectedOutline(outlineButton.Size);
            var wallsOn = new WristToggleState(WristToggleState.Bit(WristToggle.Walls), "Cancel");
            var bothOn = new WristToggleState(WristToggleState.Bit(WristToggle.Walls) | WristToggleState.Bit(WristToggle.IdleBobbing), "Remove walls");
            var outlined = new int[WristLayout.MaxOutlines];
            int outlinedCount = WristMenu.SelectedSlots(outlined, TeleportMode.Custom, layoutForOutline, "c.json", bothOn);
            Check(outlineSlot == 0 && WristMenu.SelectedSlot(TeleportMode.Custom, layoutForOutline, "ghost.json") == -1 &&
                WristMenu.SelectedSlot(TeleportMode.SpaceDrag, layoutForOutline) == 2 && WristMenu.SelectedSlot(TeleportMode.Teleport, layoutForOutline) == -1 &&
                outlinedCount == 3 && outlined[0] == 0 && outlined[1] == 3 && outlined[2] == 4 &&
                WristMenu.SelectedSlots(outlined, TeleportMode.Teleport, layoutForOutline, null, default) == 0 &&
                !WristMenu.Render(TeleportMode.Custom, layoutForOutline, "c.json").SequenceEqual(WristMenu.Render(TeleportMode.Custom, layoutForOutline, "c.json", drawOutline: false)) &&
                !WristMenu.Render(TeleportMode.Flight, layoutForOutline, null, true, wallsOn).SequenceEqual(WristMenu.Render(TeleportMode.Flight, layoutForOutline)) &&
                !WristMenu.Render(TeleportMode.Flight, layoutForOutline, null, false, wallsOn).SequenceEqual(WristMenu.Render(TeleportMode.Flight, layoutForOutline, null, false, new WristToggleState(WristToggleState.Bit(WristToggle.Walls), "Remove walls"))) &&
                !WristMenu.Render(TeleportMode.Flight, layoutForOutline, null, true, wallsOn).SequenceEqual(WristMenu.Render(TeleportMode.Flight, layoutForOutline, null, true, new WristToggleState(WristToggleState.Bit(WristToggle.Walls), "Remove walls"))) &&
                !WristMenu.Render(TeleportMode.Flight, layoutForOutline, null, false, new WristToggleState(0, "Cancel")).SequenceEqual(WristMenu.Render(TeleportMode.Flight, layoutForOutline, null, false, new WristToggleState(0, "Remove walls"))) &&
                WristMenu.Render(TeleportMode.SpaceDrag, layoutForOutline, null, drawOutline: false).Length == layoutForOutline.TextureWidth * layoutForOutline.TextureHeight * 4 &&
                outlineTexture.Length == (outlineButton.Width + 2 * WristMenu.OutlinePad) * (outlineButton.Height + 2 * WristMenu.OutlinePad) * 4 &&
                outlineTexture.Where((value, i) => i % 4 == 3 && value > 0).Any() &&
                Math.Abs(WristMenu.SelectedOutlineWidth(.16f, outlineSlot, layoutForOutline) - .16f * (outlineButton.Width + 2 * WristMenu.OutlinePad) / layoutForOutline.TextureWidth) < 1e-6f,
                "The selected outlines can be drawn as their own overlays: the active mode or pattern and every toggle that is on pick their slots, the panel then keeps their label (it changes with the label) and leaves only the frame to the overlay, and each is sized to its button");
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
            InterfaceStyle.SetAccent(0x000000);
            var blackLifted = InterfaceStyle.Accent;
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
            Check(InterfaceStyle.Luminance(blackLifted) >= .16f &&
                InterfaceStyle.Accent.ToArgb() == (unchecked((int)0xff000000) | InterfaceStyle.DefaultAccentRgb),
                "A black accent stays visible, and the default accent comes back");
            {
                // The accent colors the interface; the custom pattern editor keeps its own purple; transparency never affects the accent.
                static Color Sample(PanelState state, Point at)
                {
                    using var shot = new DashboardPanel();
                    shot.Render(state);
                    return shot.Frame.GetPixel(at.X, at.Y);
                }
                var green = panel with { PlaySpaceCenterColor = 0x00C000, AccentColor2 = null, PlaySpaceCenterTransparency = 80 }; // Color 2 auto: the green accent's own gradient
                // The lower left part of the Keep active switch track (on), below its check mark: the plain dark track of the lit tile (a dark version of the accent).
                var keepOn = green with { Mode = TeleportMode.SpaceDrag, KeepDragActive = true };
                var keepTile = TargetOf(keepOn, DashboardAction.KeepDragActive);
                var dragPixel = Sample(keepOn, new Point(keepTile.Right - 12 - 48 + 12, keepTile.Y + keepTile.Height / 2 + 10));
                // The left edge of the selected Record button (its ring).
                var recording = green with { Mode = TeleportMode.Custom, Custom = new CustomEditorState(true, true, false, 0, 1000, Selected: -1) };
                var recordTile = TargetOf(recording, DashboardAction.CustomRecord);
                var editorPixel = Sample(recording, new Point(recordTile.X + 1, recordTile.Y + recordTile.Height / 2));
                InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
                Check(dragPixel.G > 60 && dragPixel.G > dragPixel.R + 40 && dragPixel.G > dragPixel.B + 40 && editorPixel.R > 80 && editorPixel.B > 150 && editorPixel.G < 60,
                    $"Selected buttons use the accent color (got {dragPixel}), but the custom pattern editor stays purple (got {editorPixel})");
            }
            Check(DashboardPanel.PivotHint(panel with { RotationPivot = DragPivot.Headset }) == "No SteamVR trackers connected." &&
                DashboardPanel.PivotHint(panel with { RotationPivot = DragPivot.FirstTracker + 1, TrackerNames = ["Tracker A (1)", "Tracker B (2)"] }) == "Tracker 2: Tracker B (2)" &&
                DashboardPanel.PivotHint(panel with { RotationPivot = DragPivot.FirstTracker + 2, TrackerNames = ["Tracker A (1)"] }).Contains("not connected") &&
                DashboardPanel.PivotHint(panel with { TrackerNames = ["a", "b", "c"] }).StartsWith("3 SteamVR trackers"),
                "The rotation pivot hint names the chosen tracker, or says it is missing and the headset is used");
        }
    }
}
