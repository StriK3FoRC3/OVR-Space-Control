// Program: self-test checks for the dashboard press bob's pixel law: a slow reference of the composition (own distance, normal and sampling) compared with DrawPressBob for four kinds, the round gap fill in closed form, and the scaled desktop path at 0.75, 1.25 and a non-uniform pair.
using System.Drawing.Imaging;

internal static partial class Program
{
    /// <summary>The skin outline of a control for the reference: its shape grown by the halo, a rounded rectangle (centre, half sizes, corner radius).</summary>
    private readonly record struct BobRefSkin(double Cx, double Cy, double HalfW, double HalfH, double Corner)
    {
        public static BobRefSkin Of(Rectangle target)
        {
            var shape = DashboardPanel.PressShapeOf(target);
            return new(shape.X + shape.Width / 2.0, shape.Y + shape.Height / 2.0, shape.Width / 2.0 + DashboardPressBob.Halo, shape.Height / 2.0 + DashboardPressBob.Halo, DashboardPanel.PressRadiusOf(target) + DashboardPressBob.Halo);
        }

        /// <summary>Signed distance to the outline, negative inside, by the plain case split.</summary>
        public double Sdf(double x, double y)
        {
            double outX = Math.Abs(x - Cx) - (HalfW - Corner), outY = Math.Abs(y - Cy) - (HalfH - Corner);
            if (outX <= 0 && outY <= 0) return Math.Max(outX, outY) - Corner;
            if (outX <= 0) return outY - Corner;
            if (outY <= 0) return outX - Corner;
            return Math.Sqrt(outX * outX + outY * outY) - Corner;
        }

        /// <summary>The outward unit normal: in a corner zone away from that corner's circle centre, else along the nearer side (a tie goes to the horizontal sides).</summary>
        public (double X, double Y) Normal(double x, double y)
        {
            double dx = x - Cx, dy = y - Cy, sx = dx < 0 ? -1 : 1, sy = dy < 0 ? -1 : 1;
            double outX = Math.Abs(dx) - (HalfW - Corner), outY = Math.Abs(dy) - (HalfH - Corner);
            if (outX > 0 && outY > 0)
            {
                double vx = x - (Cx + sx * (HalfW - Corner)), vy = y - (Cy + sy * (HalfH - Corner));
                double length = Math.Sqrt(vx * vx + vy * vy);
                return (vx / length, vy / length);
            }
            return HalfW - Math.Abs(dx) < HalfH - Math.Abs(dy) ? (sx, 0) : (0, sy);
        }
    }

    /// <summary>The picture (BGRA, width times 4 per row) sampled bilinear at a point, pixel centres at .5, clamped to the panel.</summary>
    private static double[] PressBobSample(byte[] frame, double x, double y)
    {
        int width = DashboardPanel.Width, height = DashboardPanel.Height;
        double u = Math.Clamp(x - .5, 0, width - 1), v = Math.Clamp(y - .5, 0, height - 1);
        int x0 = (int)Math.Floor(u), y0 = (int)Math.Floor(v), x1 = Math.Min(x0 + 1, width - 1), y1 = Math.Min(y0 + 1, height - 1);
        double fx = u - x0, fy = v - y0;
        var result = new double[4];
        for (int c = 0; c < 4; c++)
        {
            double top = frame[(y0 * width + x0) * 4 + c] * (1 - fx) + frame[(y0 * width + x1) * 4 + c] * fx;
            double bottom = frame[(y1 * width + x0) * 4 + c] * (1 - fx) + frame[(y1 * width + x1) * 4 + c] * fx;
            result[c] = top * (1 - fy) + bottom * fy;
        }
        return result;
    }

    /// <summary>The law, written out slowly for every pixel of the area: I = the picture at the point scaled about the centre by 1/scale, E = the picture just outside the outline along the normal (0.5 px beyond it), cover and back as the soft edges of the scaled and the plain outline; result = mix(mix(P, E, back), I, cover).</summary>
    private static byte[] PressBobReference(byte[] frame, Rectangle target, float position)
    {
        var skin = BobRefSkin.Of(target);
        var area = DashboardPanel.PressBobArea(target);
        double scale = DashboardPanel.PressScale(target, position);
        var result = (byte[])frame.Clone();
        for (int y = area.Top; y < area.Bottom; y++)
            for (int x = area.Left; x < area.Right; x++)
            {
                double px = x + .5, py = y + .5;
                double sx = skin.Cx + (px - skin.Cx) / scale, sy = skin.Cy + (py - skin.Cy) / scale;
                double cover = Math.Clamp(.5 - skin.Sdf(sx, sy) * scale, 0, 1);
                double distance = skin.Sdf(px, py);
                double back = Math.Clamp(.5 - distance, 0, 1);
                if (cover == 0 && back == 0) continue;
                var mixed = new double[4];
                for (int c = 0; c < 4; c++) mixed[c] = frame[(y * DashboardPanel.Width + x) * 4 + c];
                if (back > 0)
                {
                    var (nx, ny) = skin.Normal(px, py);
                    var outside = PressBobSample(frame, px + nx * (.5 - distance), py + ny * (.5 - distance));
                    for (int c = 0; c < 4; c++) mixed[c] += (outside[c] - mixed[c]) * back;
                }
                if (cover > 0)
                {
                    var inner = PressBobSample(frame, sx, sy);
                    for (int c = 0; c < 4; c++) mixed[c] += (inner[c] - mixed[c]) * cover;
                }
                for (int c = 0; c < 4; c++) result[(y * DashboardPanel.Width + x) * 4 + c] = (byte)Math.Clamp(Math.Floor(mixed[c] + .5), 0, 255);
            }
        return result;
    }

    private static void TestPressBobPixels(SelfTestContext ctx)
    {
        using var panel = new DashboardPanel();
        var noPointer = new DashboardPointerFrame(null, Rectangle.Empty, 0);
        var drag = ctx.Panel with { Mode = TeleportMode.SpaceDrag };
        var accent = ctx.Panel with { SettingsOpen = true, CenterColorPickerOpen = true };
        var turn3D = ctx.Panel with { Mode = TeleportMode.ControllerTurn };
        var kinds = new List<(string Name, PanelState State, Func<Rectangle> Target)>
        {
            ("row tile", drag, () => DashboardPanel.SpaceDragRows(drag).First(r => r.Action == DashboardAction.Bounce).Tile),
            ("round stepper plus", drag, () => DashboardPanel.SpaceDragRows(drag).First(r => r.Kind == RowKind.Stepper && r.Action == DashboardAction.MultiplierDown).Plus),
            ("segment chip", accent, () => PressBobSegmentHit(DashboardPanel.ColorPickerRows(accent).First(r => r.Kind == RowKind.Segment), 1)),
            ("round icon button", turn3D, () => DashboardPanel.ModeRows(turn3D).First(r => r.Kind == RowKind.IconButton).Tile)
        };

        // P1: the whole law against a slow reference, for the four kinds at full press, a half press and the pop: at most 1 level of difference, and the bob really changes pixels.
        var problems = new List<string>();
        foreach (var (name, state, targetOf) in kinds)
        {
            panel.Render(state);
            var target = targetOf();
            var frame = FrameBytes(panel.Frame);
            foreach (float position in new[] { 1f, .3f, -.28f })
            {
                var actual = PressBobPixels(panel, noPointer with { Bob = new PanelBob(target, position) });
                var expected = PressBobReference(frame, target, position);
                int off = 0, changed = 0, worst = 0;
                for (int i = 0; i < expected.Length; i++)
                {
                    int difference = Math.Abs(actual[i] - expected[i]);
                    if (difference > 1) off++;
                    worst = Math.Max(worst, difference);
                    if (i % 4 == 0 && (expected[i] != frame[i] || expected[i + 1] != frame[i + 1] || expected[i + 2] != frame[i + 2])) changed++;
                }
                if (off != 0 || changed < 40) problems.Add($"{name} at {position}: {off} values off by more than 1 (worst {worst}), {changed} pixels changed");
            }
        }
        Check(problems.Count == 0, "DrawPressBob equals a slow reference of the law (own distance, normal and sampling) within 1 level for a row tile, a round stepper, a chip and a round icon button at 1, 0.3 and -0.28: " + string.Join("; ", problems.Take(6)));

        // P2: the gap round a round button, in closed form: between the scaled and the plain circle every pixel shows the picture 0.5 px outside the circle along the line from the centre.
        panel.Render(drag);
        var plus = DashboardPanel.SpaceDragRows(drag).First(r => r.Kind == RowKind.Stepper && r.Action == DashboardAction.MultiplierDown).Plus;
        var plusShape = DashboardPanel.PressShapeOf(plus);
        double centreX = plusShape.X + plusShape.Width / 2.0, centreY = plusShape.Y + plusShape.Height / 2.0, radius = plusShape.Width / 2.0 + DashboardPressBob.Halo;
        double scale = DashboardPanel.PressScale(plus, 1f);
        var plain = FrameBytes(panel.Frame);
        var pressed = PressBobPixels(panel, noPointer with { Bob = new PanelBob(plus, 1f) });
        int gapPixels = 0, gapWrong = 0;
        for (int y = plusShape.Top - 3; y < plusShape.Bottom + 3; y++)
            for (int x = plusShape.Left - 3; x < plusShape.Right + 3; x++)
            {
                double dx = x + .5 - centreX, dy = y + .5 - centreY, distance = Math.Sqrt(dx * dx + dy * dy);
                if (distance < radius * scale + .55 || distance > radius - .55) continue;
                gapPixels++;
                var outside = PressBobSample(plain, centreX + dx / distance * (radius + .5), centreY + dy / distance * (radius + .5));
                for (int c = 0; c < 4; c++)
                    if (Math.Abs(pressed[(y * DashboardPanel.Width + x) * 4 + c] - outside[c]) > 1) { gapWrong++; break; }
            }
        Check(gapPixels > 100 && gapWrong == 0, $"The gap round a fully pressed round stepper button shows the picture 0.5 px outside the circle along the radius, also in the corner zone ({gapPixels} pixels, {gapWrong} wrong)");

        // P3: the scaled desktop path, built as the window builds it (the picture stretched to the control with no transform, then the panel-to-control scale, then the bob): far from the shape the pictures with and without the bob agree.
        panel.Render(drag);
        var wide = DashboardPanel.SpaceDragRows(drag).First(r => r.Action == DashboardAction.Bounce).Tile;
        var wideSkin = BobRefSkin.Of(wide);
        var wideArea = DashboardPanel.PressBobArea(wide);
        var scaleProblems = new List<string>();
        foreach (var (width, height) in new[] { (849, 585), (1415, 975), (1415, 585), (700, 975) })
        {
            using var picture = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(picture);
            g.DrawImage(panel.Frame, 0, 0, width, height);
            var before = FrameBytes(picture);
            g.ScaleTransform(width / (float)DashboardPanel.Width, height / (float)DashboardPanel.Height);
            DashboardPanel.DrawPressBob(g, panel.Frame, new PanelBob(wide, 1f));
            var after = FrameBytes(picture);
            int bobbed = 0, checkedFar = 0, farOff = 0, outsideChanged = 0;
            int worstFar = 0;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    double px = (x + .5) * DashboardPanel.Width / width, py = (y + .5) * DashboardPanel.Height / height;
                    int at = (y * width + x) * 4;
                    int difference = 0;
                    for (int c = 0; c < 4; c++) difference = Math.Max(difference, Math.Abs(before[at + c] - after[at + c]));
                    bool inArea = px >= wideArea.Left - 2 && px < wideArea.Right + 2 && py >= wideArea.Top - 2 && py < wideArea.Bottom + 2;
                    if (!inArea) { if (difference != 0) outsideChanged++; continue; }
                    if (wideSkin.Sdf(px, py) < 2.5)
                    {
                        if (difference > 8) bobbed++;
                        continue;
                    }
                    checkedFar++;
                    worstFar = Math.Max(worstFar, difference);
                    if (difference > 1) farOff++;
                }
            if (bobbed < 100 || outsideChanged != 0 || farOff != 0) scaleProblems.Add($"{width}x{height}: {bobbed} bobbed, {outsideChanged} changed outside, {farOff} of {checkedFar} far pixels differ by more than 1 (worst {worstFar})");
        }
        Check(scaleProblems.Count == 0, "On a desktop control of 0.75, 1.25 and two unequal scales the bob changes pixels at the shape only: none outside its area, and the area's pixels away from the shape equal the picture within 1 level: " + string.Join("; ", scaleProblems));
    }
}
