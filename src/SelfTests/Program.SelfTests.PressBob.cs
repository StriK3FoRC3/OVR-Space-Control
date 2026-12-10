// Program: self-test checks for the dashboard press bob: spring, DashboardPressBob, the scale law, drawing (regions, gap fill, hover, nothing outside the area), the press rule, DrawnTargetAt and the upload rule. The live path is in Program.SelfTests.PressBobLive.cs.

internal static partial class Program
{
    private static void TestPressBob(SelfTestContext ctx)
    {
        TestPressBobPure();
        TestPressBobDrawing(ctx);
        TestPressBobPixels(ctx);
        TestPressBobRules(ctx);
        TestPressBobLive(ctx);
    }

    private static void TestPressBobPure()
    {
        // The spring.
        var spring = new PressSpring();
        Check(!spring.Active && spring.Position == 0 && spring.Velocity == 0, "A press spring at rest is not active");
        spring.Press();
        float max = 0, min = 0, maxAt = 0, restAt = -1;
        for (int i = 1; i <= 1500; i++)
        {
            spring.Step(.001f);
            if (spring.Position > max) (max, maxAt) = (spring.Position, i);
            min = Math.Min(min, spring.Position);
            if (restAt < 0 && !spring.Active) restAt = i;
        }
        string numbers = $"max {max:F3} at {maxAt} ms, min {min:F3}, rest at {restAt} ms";
        Check(max is > .97f and < 1.03f && maxAt is >= 20 and <= 80, "A press spring peaks at about 1 between 20 and 80 ms (" + numbers + ")");
        Check(min is < -.15f and > -.45f, "A press spring pops forward by more than 0.15 and less than 0.45 (" + numbers + ")");
        Check(restAt > 0 && restAt < 1000 && spring.Position == 0 && spring.Velocity == 0 && !spring.Active, "A press spring comes to rest before one second and then is exactly 0 (" + numbers + ")");
        var odd = new PressSpring();
        odd.Press();
        odd.Step(.02f);
        var (position, velocity) = (odd.Position, odd.Velocity);
        odd.Step(0); odd.Step(-1); odd.Step(float.NaN);
        Check(odd.Position == position && odd.Velocity == velocity, "Zero, negative and NaN steps do not change a press spring");

        // The dashboard bob.
        var bob = new DashboardPressBob();
        var first = new Rectangle(100, 200, 300, 58);
        var second = new Rectangle(500, 300, 50, 50);
        Check(!bob.Active && bob.Now == PanelBob.None && !PanelBob.None.Moves, "A dashboard press bob at rest shows no move");
        bob.Press(Rectangle.Empty, new PointF(5, 5));
        Check(!bob.Active && bob.Now == PanelBob.None, "A press on an empty rectangle is ignored");
        bob.Press(first, new PointF(150, 220));
        for (int i = 0; i < 3; i++) bob.Step(.011f);
        Check(bob.Active && bob.Now.Target == first && bob.Now.Position > 0 && bob.Point == new PointF(150, 220) && bob.Now.Moves, "After a press and some steps the bob moves the pressed rectangle");
        bob.Press(second, new PointF(520, 320));
        Check(bob.Target == second && bob.Position == 0 && bob.Active, "A press on another rectangle starts clean (Position 0 right after it)");
        bob.Step(.03f);
        float kept = bob.Position;
        bob.Press(second, new PointF(520, 320));
        Check(bob.Target == second && bob.Position == kept && kept > 0, "A second press on the same rectangle keeps the position");
        for (int i = 0; i < 1500; i++) bob.Step(.001f);
        Check(!bob.Active && bob.Target.IsEmpty && bob.Now == PanelBob.None, "At rest the dashboard bob has no target");
        bob.Press(first, new PointF(150, 220));
        bob.Step(.02f);
        bob.Reset();
        Check(!bob.Active && bob.Target.IsEmpty && bob.Position == 0 && bob.Now == PanelBob.None, "Reset puts a moving dashboard bob back to rest");

        // The scale law: small controls squeeze like the wrist, big ones keep their far edges within 6 px.
        bool lawHolds = true;
        for (int side = 1; side <= DashboardPanel.Width; side++)
            foreach (var shape in new[] { new Size(side, 1), new Size(1, side), new Size(side, side) })
            {
                float squeeze = DashboardPressBob.SqueezeFor(shape);
                lawHolds &= squeeze > 0 && squeeze <= DashboardPressBob.MaxSqueeze + 1e-6f && side * squeeze / 2 <= DashboardPressBob.MaxTravel + 1e-4f;
            }
        Check(lawHolds, "Every control squeezes at most 10 % and no edge moves further than 6 px at full press");
        Check(MathF.Abs(DashboardPressBob.SqueezeFor(new Size(44, 44)) - .10f) < 1e-6f && MathF.Abs(DashboardPressBob.SqueezeFor(new Size(120, 40)) - .10f) < 1e-6f
            && MathF.Abs(DashboardPressBob.SqueezeFor(new Size(544, 66)) - 12f / 544f) < 1e-6f, "A 44 px and a 120 px control squeeze 10 % and a 544 px one 12 / 544");
    }

    /// <summary>The pictures of a panel with the bob: bytes of CopyBgra (BGRA, width times 4 per row), a copy of the shared buffer.</summary>
    private static byte[] PressBobPixels(DashboardPanel panel, DashboardPointerFrame frame) => (byte[])panel.CopyBgra(frame).Clone();

    /// <summary>How many pixels differ between two panel pictures, inside and outside <paramref name="area"/>.</summary>
    private static (int Inside, int Outside) PressBobDiff(byte[] a, byte[] b, Rectangle area)
    {
        int inside = 0, outside = 0;
        for (int y = 0; y < DashboardPanel.Height; y++)
            for (int x = 0; x < DashboardPanel.Width; x++)
            {
                int at = (y * DashboardPanel.Width + x) * 4;
                if (a[at] == b[at] && a[at + 1] == b[at + 1] && a[at + 2] == b[at + 2] && a[at + 3] == b[at + 3]) continue;
                if (area.Contains(x, y)) inside++; else outside++;
            }
        return (inside, outside);
    }

    private static (byte, byte, byte, byte) PressBobPixelAt(byte[] pixels, int x, int y)
    {
        int at = (y * DashboardPanel.Width + x) * 4;
        return (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]);
    }

    /// <summary>The rectangle (whole pixels, 2 px more on each side) a RectangleF of the picture covers.</summary>
    private static Rectangle PressBobOuter(RectangleF r, int pad) =>
        Rectangle.FromLTRB((int)MathF.Floor(r.Left) - pad, (int)MathF.Floor(r.Top) - pad, (int)MathF.Ceiling(r.Right) + pad, (int)MathF.Ceiling(r.Bottom) + pad);

    private static Rectangle PressBobSegmentHit(PanelRow row, int chip)
    {
        var c = row.Chip(chip);
        return new Rectangle(c.X, row.Tile.Y, c.Width, row.Tile.Height);
    }


    private static void TestPressBobDrawing(SelfTestContext ctx)
    {
        using var panel = new DashboardPanel();
        var area = new Rectangle(0, 0, DashboardPanel.Width, DashboardPanel.Height);
        var drag = ctx.Panel with { Mode = TeleportMode.SpaceDrag };
        panel.Render(drag);
        var dragRows = DashboardPanel.SpaceDragRows(drag);
        var wide = dragRows.First(r => r.Action == DashboardAction.Bounce).Tile;
        var far = new Point(20, 400);
        var noPointer = new DashboardPointerFrame(null, Rectangle.Empty, 0);
        var plain = PressBobPixels(panel, noPointer);
        var frameBefore = FrameBytes(panel.Frame);
        Check(plain.AsSpan().SequenceEqual(frameBefore), "Without a pointer and a bob the copy is the Frame bytes");

        // D1: a bob that is None or at Position 0 changes nothing, with and without a pointer; the hover is what it always was.
        var withHover = new DashboardPointerFrame(far, wide, 200);
        var hovered = PressBobPixels(panel, withHover);
        Check(hovered.AsSpan().SequenceEqual(PressBobPixels(panel, withHover with { Bob = PanelBob.None })) && hovered.AsSpan().SequenceEqual(PressBobPixels(panel, withHover with { Bob = new PanelBob(wide, 0) })),
            "A bob with Position 0 gives the bytes of a copy with a pointer and hover and no bob");
        Check(plain.AsSpan().SequenceEqual(PressBobPixels(panel, noPointer with { Bob = new PanelBob(wide, 0) })) && plain.AsSpan().SequenceEqual(PressBobPixels(panel, noPointer with { Bob = PanelBob.None })),
            "A bob with Position 0 gives the bytes of a copy without a pointer");
        using (var reference = panel.Frame.Clone(area, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(reference))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                DashboardPanel.DrawHover(g, wide, 200);
            }
            var (_, outsideDot) = PressBobDiff(FrameBytes(reference), hovered, new Rectangle(far.X - 20, far.Y - 20, 40, 40));
            Check(outsideDot == 0, $"The hover with no bob is drawn as before (pixels off by hand-drawn hover: {outsideDot})");
        }

        // D2: a wide switch row at full press changes only pixels inside PressBobArea; Frame itself is untouched.
        var wideArea = DashboardPanel.PressBobArea(wide);
        var pressedAt = new DashboardPointerFrame(far, Rectangle.Empty, 0);
        var farPlain = PressBobPixels(panel, pressedAt);
        var pressed = PressBobPixels(panel, pressedAt with { Bob = new PanelBob(wide, 1f) });
        var (inside, outside) = PressBobDiff(farPlain, pressed, wideArea);
        Check(inside > 100 && outside == 0, $"A wide switch row at full press changes pixels only inside its press area (inside {inside}, outside {outside})");
        Check(frameBefore.AsSpan().SequenceEqual(FrameBytes(panel.Frame)), "Drawing a bob never changes the Frame bitmap");

        // D3: the gap fill: every pixel the scaled button does not cover at all shows the plain pixel just outside the skin outline (the surroundings close in along the normal).
        var pressedPlain = PressBobPixels(panel, noPointer with { Bob = new PanelBob(wide, 1f) });
        var wideShape = DashboardPanel.PressShapeOf(wide);
        var skin = DashboardPanel.PressRegion(wide);
        Check(skin == Rectangle.Inflate(wideShape, DashboardPressBob.Halo, DashboardPressBob.Halo) && DashboardPressBob.Halo == 1, "The skin of a row tile is its shape plus a 1 px halo");
        int midX = wideShape.X + wideShape.Width / 2, midY = wideShape.Y + wideShape.Height / 2;
        var dest = DashboardPanel.PressedRegion(wide, 1f);
        var plainOutside = (Left: PressBobPixelAt(plain, wideShape.Left - 2, midY), Right: PressBobPixelAt(plain, wideShape.Right + 1, midY),
            Top: PressBobPixelAt(plain, midX, wideShape.Top - 2), Bottom: PressBobPixelAt(plain, midX, wideShape.Bottom + 1));
        int leftChecked = 0, rightChecked = 0, topChecked = 0, bottomChecked = 0;
        bool gapFilled = true;
        for (int x = skin.Left; x + 1 <= dest.Left - .01f; x++, leftChecked++) gapFilled &= PressBobPixelAt(pressedPlain, x, midY) == plainOutside.Left;
        for (int x = skin.Right - 1; x >= dest.Right + .01f; x--, rightChecked++) gapFilled &= PressBobPixelAt(pressedPlain, x, midY) == plainOutside.Right;
        for (int y = skin.Top; y + 1 <= dest.Top - .01f; y++, topChecked++) gapFilled &= PressBobPixelAt(pressedPlain, midX, y) == plainOutside.Top;
        for (int y = skin.Bottom - 1; y >= dest.Bottom + .01f; y--, bottomChecked++) gapFilled &= PressBobPixelAt(pressedPlain, midX, y) == plainOutside.Bottom;
        Check(gapFilled && leftChecked > 4 && rightChecked > 4, $"The whole gap beside, above and below a fully pressed row shows the plain pixel just outside the skin (left {leftChecked}, right {rightChecked}, top {topChecked}, bottom {bottomChecked} pixels)");
        Check(PressBobPixelAt(pressedPlain, wideShape.Left - 2, midY) == plainOutside.Left && PressBobPixelAt(pressedPlain, wideShape.Right + 1, midY) == plainOutside.Right,
            "The pixels just outside the skin outline are not moved");

        // D8: no pointer position, the moving bob is still drawn, inside the area only.
        var (insideNoPointer, outsideNoPointer) = PressBobDiff(plain, pressedPlain, wideArea);
        Check(insideNoPointer > 100 && outsideNoPointer == 0, $"With no pointer a moving bob is still drawn, inside its area only (inside {insideNoPointer}, outside {outsideNoPointer})");

        // D7: with the hover on the bobbing control the highlight scales with it: it differs from the bob alone only inside the scaled region plus 2 px.
        var hoverBob = PressBobPixels(panel, new DashboardPointerFrame(far, wide, 200, new PanelBob(wide, 1f)));
        var scaled = PressBobOuter(DashboardPanel.PressedRegion(wide, 1f), 2);
        var (insideHover, outsideHover) = PressBobDiff(pressed, hoverBob, scaled);
        Check(insideHover > 100 && outsideHover == 0, $"The hover on a bobbing control scales with it (differs from the bob alone inside {insideHover}, outside {outsideHover} px)");

        // One target of every kind: the regions and the pop stay in their limits, and nothing outside the area changes at full press or at the largest pop.
        var accent = ctx.Panel with { SettingsOpen = true, CenterColorPickerOpen = true };
        var turn3D = ctx.Panel with { Mode = TeleportMode.ControllerTurn };
        var kinds = new List<(string Name, PanelState State, Func<Rectangle> Target)>
        {
            ("row tile", drag, () => dragRows.First(r => r.Action == DashboardAction.Bounce).Tile),
            ("round stepper plus", drag, () => dragRows.First(r => r.Kind == RowKind.Stepper && r.Action == DashboardAction.MultiplierDown).Plus),
            ("main card", drag, () => dragRows[0].Tile),
            ("segment chip", accent, () => PressBobSegmentHit(DashboardPanel.ColorPickerRows(accent).First(r => r.Kind == RowKind.Segment), 1)),
            ("round icon button", turn3D, () => DashboardPanel.ModeRows(turn3D).First(r => r.Kind == RowKind.IconButton).Tile),
            ("mode tab", drag, () => DashboardPanel.HitTarget(new PointF(16 + 222 + 100, 90), drag).Bounds),
            ("sidebar item", ctx.Panel, () => TargetOf(ctx.Panel, DashboardAction.Sweep)),
            ("logo", drag, () => DashboardPanel.HitTarget(new PointF(30, 30), drag).Bounds),
            ("settings button", drag, () => DashboardPanel.HitTarget(new PointF(DashboardPanel.Width - 70, 740), drag).Bounds)
        };
        var problems = new List<string>();
        var strays = new List<string>();
        int shapeKinds = 0;
        foreach (var (name, state, targetOf) in kinds)
        {
            panel.Render(state); // the shapes of the controls are registered by Render
            var target = targetOf();
            if (target.IsEmpty) { problems.Add($"{name}: no target"); continue; }
            var shape = DashboardPanel.PressShapeOf(target);
            var kindRegion = DashboardPanel.PressRegion(target);
            var kindArea = DashboardPanel.PressBobArea(target);
            bool geometry = area.Contains(kindRegion) && kindRegion.Contains(shape) && kindArea.Contains(kindRegion)
                && RectangleF.Inflate(kindRegion, .001f, .001f).Contains(DashboardPanel.PressedRegion(target, 1f))
                && RectangleF.Inflate(kindArea, .001f, .001f).Contains(DashboardPanel.PressedRegion(target, -.45f));
            if (!geometry) problems.Add($"{name}: region {kindRegion} area {kindArea} pressed {DashboardPanel.PressedRegion(target, 1f)} popped {DashboardPanel.PressedRegion(target, -.45f)}");
            var still = PressBobPixels(panel, noPointer);
            foreach (float position in new[] { 1f, -.45f })
            {
                var moved = PressBobPixels(panel, noPointer with { Bob = new PanelBob(target, position) });
                var (kindInside, kindOutside) = PressBobDiff(still, moved, kindArea);
                if (kindOutside != 0 || kindInside == 0) problems.Add($"{name} at {position}: {kindInside} changed inside, {kindOutside} outside");
                if (name is "row tile" or "round stepper plus" or "segment chip" or "mode tab")
                {
                    shapeKinds++;
                    int stray = PressBobStrays(still, moved, kindArea, shape, DashboardPanel.PressRadiusOf(target), DashboardPanel.PressScale(target, position));
                    if (stray != 0) strays.Add($"{name} at {position}: {stray}");
                }
            }
        }
        Check(problems.Count == 0, "For a row tile, round stepper, main card, segment chip, icon button, tab, sidebar item, logo and settings button the regions nest, the bob changes pixels and none outside its area: " + string.Join("; ", problems.Take(6)));
        Check(shapeKinds == 8 && strays.Count == 0, $"Only the shape moves: for a round stepper button, a segment chip, a mode tab and a row tile at 1 and -0.45 every changed pixel lies within 1 px of the skin outline or of the scaled one ({shapeKinds} cases; strays: {string.Join("; ", strays)})");

        // D6: shapes. A segment chip's visible shape is the chip, not its tile-high hit rectangle (both chips); a round stepper button is its hit rectangle inset by 3.
        panel.Render(accent);
        var segment = DashboardPanel.ColorPickerRows(accent).First(r => r.Kind == RowKind.Segment);
        Check(DashboardPanel.PressShapeOf(PressBobSegmentHit(segment, 0)) == segment.Chip(0) && DashboardPanel.PressShapeOf(PressBobSegmentHit(segment, 1)) == segment.Chip(1)
            && segment.Chip(0).Height < segment.Tile.Height, "A segment chip's press shape is the chip itself, for the picked chip too");
        panel.Render(drag);
        var stepper = dragRows.First(r => r.Kind == RowKind.Stepper && r.Action == DashboardAction.MultiplierDown);
        Check(DashboardPanel.PressShapeOf(stepper.Plus) == Rectangle.Inflate(stepper.Plus, -3, -3) && DashboardPanel.PressShapeOf(stepper.Minus) == Rectangle.Inflate(stepper.Minus, -3, -3),
            "A round stepper button's press shape is its hit rectangle inset by 3");
        panel.Render(accent);
        Check(DashboardPanel.PressRadiusOf(PressBobSegmentHit(segment, 1)) == 25 && DashboardPanel.PressRadiusOf(PressBobSegmentHit(segment, 0)) == 25, "A segment chip's press radius is its own 25, for the picked chip too");
        // The hover ring of a segment chip follows the chip (the pill), not its tile-high hit rectangle.
        {
            var hoverHit = PressBobSegmentHit(segment, 0);
            using var hoverPicture = panel.Frame.Clone(area, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(hoverPicture)) DashboardPanel.DrawHover(g, hoverHit, 200);
            var (hoverInside, hoverOutside) = PressBobDiff(FrameBytes(panel.Frame), FrameBytes(hoverPicture), Rectangle.Inflate(segment.Chip(0), 1, 1));
            Check(hoverInside > 100 && hoverOutside == 0, $"The hover on a segment chip is drawn on the chip's own shape (changed pixels on the chip {hoverInside}, outside it {hoverOutside})");
        }
        panel.Render(drag);
        var plus = DashboardPanel.PressShapeOf(stepper.Plus);
        Check(DashboardPanel.PressRadiusOf(stepper.Plus) == 22 && plus.Width == 44 && plus.Height == 44, "A round stepper button is a 44 px circle (radius 22)");
        var plusCentre = DashboardPanel.PressCentre(stepper.Plus);
        Check(plusCentre == new PointF(plus.X + 22, plus.Y + 22), "A control scales about the centre of its shape");

        // D9: the neighbours stay. Round stepper button at full press: the pill around the corners of the button's bounding square does not change.
        var plusStill = PressBobPixels(panel, noPointer);
        var plusPressed = PressBobPixels(panel, noPointer with { Bob = new PanelBob(stepper.Plus, 1f) });
        int cornerPixels = 0;
        bool cornersStay = true;
        for (int y = plus.Top; y < plus.Bottom; y++)
            for (int x = plus.Left; x < plus.Right; x++)
            {
                if (MathF.Sqrt(MathF.Pow(x + .5f - plusCentre.X, 2) + MathF.Pow(y + .5f - plusCentre.Y, 2)) < 22 + 2) continue;
                cornerPixels++;
                cornersStay &= PressBobPixelAt(plusStill, x, y) == PressBobPixelAt(plusPressed, x, y);
            }
        Check(cornersStay && cornerPixels > 100, $"At full press the stepper pill's pixels in the four corners of the round button's bounding square stay ({cornerPixels} pixels)");
        // Segment chip at full press: the row tile's edge pixels above, below and beside the chip do not change.
        panel.Render(accent);
        var chipHit = PressBobSegmentHit(segment, 1);
        var chipShape = segment.Chip(1);
        var chipStill = PressBobPixels(panel, noPointer);
        var chipPressed = PressBobPixels(panel, noPointer with { Bob = new PanelBob(chipHit, 1f) });
        var tile = segment.Tile;
        int edgePixels = 0;
        bool edgesStay = true;
        void EdgePixel(int x, int y)
        {
            edgePixels++;
            edgesStay &= PressBobPixelAt(chipStill, x, y) == PressBobPixelAt(chipPressed, x, y);
        }
        for (int x = chipShape.Left - 3; x < chipShape.Right + 3; x++)
            foreach (int y in new[] { tile.Top - 1, tile.Top, tile.Top + 1, tile.Bottom - 2, tile.Bottom - 1, tile.Bottom })
                if (y < chipShape.Top - 2 || y >= chipShape.Bottom + 2) EdgePixel(x, y);
        for (int y = tile.Top - 1; y <= tile.Bottom; y++)
            for (int x = chipShape.Right + 3; x < tile.Right + 2; x++) EdgePixel(x, y);
        Check(edgesStay && edgePixels > 200 && chipShape.Top - tile.Top >= 3, $"At full press the row tile's edge pixels above, below and beside the pressed chip stay ({edgePixels} pixels)");

        // D10: scaled desktop path: the same bob into a bitmap 1.25 times the panel size changes pixels only near the scaled area.
        panel.Render(drag);
        const float factor = 1.25f;
        int scaledWidth = (int)(DashboardPanel.Width * factor), scaledHeight = (int)(DashboardPanel.Height * factor);
        byte[] DesktopPicture(bool withBob)
        {
            using var picture = new Bitmap(scaledWidth, scaledHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(picture);
            g.ScaleTransform(factor, factor);
            g.DrawImage(panel.Frame, new Rectangle(0, 0, DashboardPanel.Width, DashboardPanel.Height));
            if (withBob) DashboardPanel.DrawPressBob(g, panel.Frame, new PanelBob(wide, 1f));
            return FrameBytes(picture);
        }
        var desktopPlain = DesktopPicture(false);
        var desktopBob = DesktopPicture(true);
        var scaledArea = DashboardPanel.PressBobArea(wide);
        var scaledNear = Rectangle.FromLTRB((int)MathF.Floor(scaledArea.Left * factor) - 3, (int)MathF.Floor(scaledArea.Top * factor) - 3, (int)MathF.Ceiling(scaledArea.Right * factor) + 3, (int)MathF.Ceiling(scaledArea.Bottom * factor) + 3);
        int desktopInside = 0, desktopOutside = 0;
        for (int y = 0; y < scaledHeight; y++)
            for (int x = 0; x < scaledWidth; x++)
            {
                int at = (y * scaledWidth + x) * 4;
                if (desktopPlain.AsSpan(at, 4).SequenceEqual(desktopBob.AsSpan(at, 4))) continue;
                if (scaledNear.Contains(x, y)) desktopInside++; else desktopOutside++;
            }
        Check(desktopInside > 100 && desktopOutside == 0, $"With the 1.25 times scaled desktop transform the bob changes pixels, none farther than 3 px outside the scaled area (inside {desktopInside}, outside {desktopOutside})");
    }

    /// <summary>
    /// How many pixels differ between two panel pictures although they lie 1 px or more outside the skin outline (the shape plus the halo, corner radius plus the halo)
    /// and outside the same outline scaled about the shape's centre, looked for inside <paramref name="within"/> (the area check shows nothing changes outside it). Its own distance function: a rounded rectangle, inside negative.
    /// </summary>
    private static int PressBobStrays(byte[] a, byte[] b, Rectangle within, Rectangle shape, int radius, float scale)
    {
        float Distance(float px, float py, float cx, float cy, float halfWidth, float halfHeight, float corner)
        {
            float ax = MathF.Abs(px - cx), ay = MathF.Abs(py - cy);
            float outX = ax - (halfWidth - corner), outY = ay - (halfHeight - corner);
            if (outX <= 0 && outY <= 0) return MathF.Max(outX, outY) - corner;
            if (outX <= 0) return outY - corner;
            if (outY <= 0) return outX - corner;
            return MathF.Sqrt(outX * outX + outY * outY) - corner;
        }
        float centreX = shape.X + shape.Width / 2f, centreY = shape.Y + shape.Height / 2f;
        float halfWidth = shape.Width / 2f + 1, halfHeight = shape.Height / 2f + 1, corner = radius + 1;
        int strays = 0;
        for (int y = within.Top; y < within.Bottom; y++)
            for (int x = within.Left; x < within.Right; x++)
            {
                int at = (y * DashboardPanel.Width + x) * 4;
                if (a[at] == b[at] && a[at + 1] == b[at + 1] && a[at + 2] == b[at + 2] && a[at + 3] == b[at + 3]) continue;
                float px = x + .5f, py = y + .5f;
                if (Distance(px, py, centreX, centreY, halfWidth, halfHeight, corner) < 1) continue;
                if (Distance(px, py, centreX, centreY, halfWidth * scale, halfHeight * scale, corner * scale) < 1) continue;
                strays++;
            }
        return strays;
    }

    private static void TestPressBobRules(SelfTestContext ctx)
    {
        // R1: the press rule over every target of every page.
        Check(!MainWindow.PressBobs(DashboardAction.None), "No action gives no bob");
        Check(MainWindow.PressBobs(DashboardAction.SpaceDrag) && MainWindow.PressBobs(DashboardAction.Bounce) && MainWindow.PressBobs(DashboardAction.GravityUp) && MainWindow.PressBobs(DashboardAction.AccentColorPick) && MainWindow.PressBobs(DashboardAction.Sweep) && MainWindow.PressBobs(DashboardAction.Settings),
            "A tab, a row tile, a stepper end, a chip, a sidebar item and the settings button bob");
        bool Expected(DashboardAction a)
        {
            int v = (int)a;
            bool dragged = a is DashboardAction.WristScroll or DashboardAction.PointScroll or DashboardAction.InfoScroll
                || v >= (int)DashboardAction.CenterColorChannel && v < (int)DashboardAction.CenterColorChannel + 5 * 256
                || v >= (int)DashboardAction.WristPaletteItem && v < (int)DashboardAction.WristPaletteItem + 100
                || v >= (int)DashboardAction.WristGridCell && v < (int)DashboardAction.WristGridCell + WristLayout.MaxItems
                || v >= (int)DashboardAction.PointCell && v < (int)DashboardAction.PointCell + 256 * 7;
            return a != DashboardAction.None && !dragged;
        }
        var wrong = new List<string>();
        var seenSilent = new HashSet<string>();
        int targets = 0;
        foreach (var state in AllPanelStates(ctx.Panel))
            foreach (var (action, _) in PanelTargets(state))
            {
                targets++;
                if (MainWindow.PressBobs(action) != Expected(action)) wrong.Add(action.ToString());
                if (!Expected(action))
                    seenSilent.Add(action is DashboardAction.WristScroll or DashboardAction.PointScroll or DashboardAction.InfoScroll ? "scroll"
                        : action >= DashboardAction.PointCell ? "cell" : action >= DashboardAction.WristGridCell ? "grid" : action >= DashboardAction.WristPaletteItem ? "palette" : "colour");
            }
        Check(wrong.Count == 0 && targets > 500, $"Over every page, buttons bob and sliders, scroll bars, wrist editor cards, placed buttons and table cells do not ({targets} targets; wrong: {string.Join(", ", wrong.Distinct().Take(8))})");
        Check(seenSilent.Count == 5, "The pages have targets of all five silent kinds, so the rule was tried on each (" + string.Join(", ", seenSilent) + ")");

        // R2: DrawnTargetAt equals the hit rectangle everywhere a control answers.
        var differs = new List<string>();
        foreach (var state in AllPanelStates(ctx.Panel))
            foreach (var (action, bounds) in PanelTargets(state))
            {
                var centre = Centre(bounds);
                if (DashboardPanel.DrawnTargetAt(centre, state) != DashboardPanel.HitTarget(centre, state).Bounds) differs.Add(action.ToString());
            }
        Check(differs.Count == 0, "DrawnTargetAt gives the hit rectangle at the centre of every target of every page: " + string.Join(", ", differs.Distinct().Take(8)));

        // ...and also where nothing answers: a stepper end at its limit, a disabled row, the picked chip, the open tab. Normal hit testing stays as it was.
        var editor = ctx.Panel with { SettingsOpen = true, WristSettingsOpen = true, WristLayoutOpen = true, WristColumns = WristLayout.MaxColumns };
        var columns = DashboardPanel.WristEditorRows(editor).First(r => r.Kind == RowKind.Stepper && r.Action == DashboardAction.WristColumnsDown);
        Check(columns.AtMax && DashboardPanel.HitTarget(Centre(columns.Plus), editor).Bounds.IsEmpty && DashboardPanel.DrawnTargetAt(Centre(columns.Plus), editor) == columns.Plus
            && DashboardPanel.HitTarget(Centre(columns.Minus), editor).Bounds == columns.Minus, "A stepper end at its limit has a drawn target but does not answer, the other end does");
        var offline = ctx.Panel with { Mode = TeleportMode.SpaceDrag, Connected = false };
        var reset = DashboardPanel.SpaceDragRows(offline).First(r => r.Action == DashboardAction.Reset);
        Check(!reset.Enabled && DashboardPanel.HitTarget(Centre(reset.Tile), offline).Bounds.IsEmpty && DashboardPanel.DrawnTargetAt(Centre(reset.Tile), offline) == reset.Tile, "A disabled row has a drawn target but does not answer");
        var accent = ctx.Panel with { SettingsOpen = true, CenterColorPickerOpen = true, AccentColorPick2 = false };
        var chips = DashboardPanel.ColorPickerRows(accent).First(r => r.Kind == RowKind.Segment);
        var (pickedHit, otherHit) = (PressBobSegmentHit(chips, 0), PressBobSegmentHit(chips, 1));
        Check(DashboardPanel.HitTarget(Centre(pickedHit), accent).Bounds.IsEmpty && DashboardPanel.DrawnTargetAt(Centre(pickedHit), accent) == pickedHit
            && DashboardPanel.HitTarget(Centre(otherHit), accent).Bounds == otherHit && DashboardPanel.DrawnTargetAt(Centre(otherHit), accent) == otherHit,
            "The picked chip has a drawn target (as high as its tile) but does not answer, the other chip does");
        Check(DashboardPanel.HitTarget(Centre(columns.Plus), editor).Bounds.IsEmpty && DashboardPanel.HitTarget(Centre(reset.Tile), offline).Bounds.IsEmpty && DashboardPanel.HitTarget(Centre(pickedHit), accent).Bounds.IsEmpty,
            "After DrawnTargetAt, hit testing still skips the limit end, the disabled row and the picked chip");
        var openTab = Enumerable.Range(0, DashboardPanel.Width / 4).Select(i => new PointF(i * 4, 90)).Select(p => (Point: p, Hit: DashboardPanel.HitTarget(p, ctx.Panel)))
            .FirstOrDefault(t => t.Hit.Action == DashboardAction.None && !t.Hit.Bounds.IsEmpty);
        Check(!openTab.Hit.Bounds.IsEmpty && DashboardPanel.DrawnTargetAt(openTab.Point, ctx.Panel) == openTab.Hit.Bounds, "The open tab has a drawn target");

        // R3: when the VR picture goes up.
        var rest = new DashboardPointerFrame(null, Rectangle.Empty, 0);
        var movingBob = new PanelBob(new Rectangle(10, 10, 100, 50), .5f);
        var moving = rest with { Bob = movingBob };
        var pointerMoved = new DashboardPointerFrame(new Point(5, 5), Rectangle.Empty, 0);
        Check(!MainWindow.PanelUploadDue(false, rest, rest, 5000), "Nothing changed: no upload");
        Check(MainWindow.PanelUploadDue(true, rest, rest, 0), "The picture changed: upload");
        Check(!MainWindow.PanelUploadDue(false, pointerMoved, rest, 10) && MainWindow.PanelUploadDue(false, pointerMoved, rest, 33), "Only the pointer moved: upload at most every 33 ms");
        Check(MainWindow.PanelUploadDue(false, moving, rest, 1) && MainWindow.PanelUploadDue(false, rest with { Bob = movingBob with { Position = .6f } }, moving, 1), "A bob that starts or changes is uploaded at once");
        Check(MainWindow.PanelUploadDue(false, rest, moving, 1), "A bob that ended (None after a moving one) is uploaded at once");
    }
}
