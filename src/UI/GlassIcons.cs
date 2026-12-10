// Soft glass icons: stroked outline shapes in a 24-unit box, built as GraphicsPaths from path text.
using System.Drawing.Drawing2D;
using System.Globalization;

internal enum GlassIcon { Move, Cube, Plane, Target, Star, Reset, ArrowRight, Controller, Gear, Check, Warning, ChevronRight, Lock, LockOpen, Gauge, Compass, ChevronLeft, Plus, Rotate, Play, Grid, Wave, List, Pencil, Trash, Window, Headset, Bug, Info, Palette, Wrist }

internal static class GlassIcons
{
    /// <summary>Draws an icon into <paramref name="box"/> (scaled from the 24-unit design box), round caps and joins, no fill. <paramref name="stroke"/> is in design units.</summary>
    public static void Draw(Graphics g, GlassIcon icon, RectangleF box, Color color, float stroke = 2f)
    {
        var state = g.Save();
        try
        {
            float scale = box.Width / 24f;
            g.TranslateTransform(box.X, box.Y);
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            foreach (var path in Paths(icon))
            {
                using (path) g.DrawPath(pen, path);
            }
            if (icon == GlassIcon.Controller)
            {
                using var dot = new SolidBrush(color);
                g.FillEllipse(dot, 16 - 1.1f, 11.5f - 1.1f, 2.2f, 2.2f);
                g.FillEllipse(dot, 18 - 1.1f, 14 - 1.1f, 2.2f, 2.2f);
            }
        }
        finally { g.Restore(state); }
    }

    private static IEnumerable<GraphicsPath> Paths(GlassIcon icon)
    {
        switch (icon)
        {
            case GlassIcon.Move:
                yield return Parse("M12 3v18M3 12h18M12 3l-3 3M12 3l3 3M12 21l-3-3M12 21l3-3M3 12l3-3M3 12l3 3M21 12l-3-3M21 12l-3 3");
                break;
            case GlassIcon.Cube:
                yield return Parse("M12 2l9 5v10l-9 5-9-5V7z");
                yield return Parse("M12 12l9-5M12 12L3 7M12 12v10");
                break;
            case GlassIcon.Plane:
                yield return Parse("M3 12l18-8-6 18-3-8z");
                break;
            case GlassIcon.Target:
                yield return Circle(12, 12, 9);
                yield return Circle(12, 12, 4);
                break;
            case GlassIcon.Star:
                yield return Parse("M12 3l2.2 6.3L21 10l-5 4.2L17.6 21 12 17.4 6.4 21 8 14.2 3 10l6.8-.7z");
                break;
            case GlassIcon.Reset:
                var arc = new GraphicsPath();
                arc.AddArc(4, 4, 16, 16, 180, -309);
                yield return arc;
                yield return Parse("M4 4v5h5");
                break;
            case GlassIcon.ArrowRight:
                yield return Parse("M5 12h14M14 7l5 5-5 5");
                break;
            case GlassIcon.Controller:
                yield return InterfaceStyle.Rounded(new RectangleF(3, 7, 18, 11), 5);
                yield return Parse("M8 10v5M5.5 12.5h5");
                break;
            case GlassIcon.Gear:
                yield return Circle(12, 12, 3);
                yield return Parse("M12 2.5v3M12 18.5v3M2.5 12h3M18.5 12h3M5.3 5.3l2.1 2.1M16.6 16.6l2.1 2.1M5.3 18.7l2.1-2.1M16.6 7.4l2.1-2.1");
                break;
            case GlassIcon.Check:
                yield return Parse("M5 12.5l4.5 4.5L19 7.5");
                break;
            case GlassIcon.Warning:
                yield return Parse("M12 3L22 20H2z");
                yield return Parse("M12 9.5v5M12 17.5v.2");
                break;
            case GlassIcon.ChevronRight:
                yield return Parse("M9 5l7 7-7 7");
                break;
            case GlassIcon.Lock:
            case GlassIcon.LockOpen:
                yield return InterfaceStyle.Rounded(new RectangleF(5, 11, 14, 10), 2);
                var shackle = new GraphicsPath();
                shackle.AddLine(8, 11, 8, 7);
                shackle.AddArc(8, 3, 8, 8, 180, 180);
                if (icon == GlassIcon.Lock) shackle.AddLine(16, 7, 16, 11);
                yield return shackle;
                break;
            case GlassIcon.Gauge:
                var dial = new GraphicsPath();
                dial.AddArc(3, 7, 18, 18, 180, 180);
                dial.CloseFigure();
                yield return dial;
                yield return Parse("M12 16l4-5");
                break;
            case GlassIcon.Compass:
                yield return Circle(12, 12, 9);
                yield return Parse("M15.5 8.5l-2 5-5 2 2-5z");
                break;
            case GlassIcon.ChevronLeft:
                yield return Parse("M15 5l-7 7 7 7");
                break;
            case GlassIcon.Plus:
                yield return Parse("M12 5v14M5 12h14");
                break;
            case GlassIcon.Rotate:
                var turn = new GraphicsPath();
                turn.AddArc(4, 4, 16, 16, 0, 309);
                yield return turn;
                yield return Parse("M20 4v5h-5");
                break;
            case GlassIcon.Play:
                yield return Parse("M7 4l13 8-13 8z");
                break;
            case GlassIcon.Grid:
                yield return Parse("M3 3h18v18H3z");
                yield return Parse("M3 9h18M3 15h18M9 3v18M15 3v18");
                break;
            case GlassIcon.Wave:
                var wave = new GraphicsPath();
                wave.AddCurve([new PointF(2, 12), new PointF(5, 5), new PointF(8, 12), new PointF(11, 19), new PointF(14, 12), new PointF(17, 5), new PointF(20, 12), new PointF(22, 15)], .5f);
                yield return wave;
                break;
            case GlassIcon.List:
                yield return Parse("M9 6h12M9 12h12M9 18h12M3.5 6h1M3.5 12h1M3.5 18h1");
                break;
            case GlassIcon.Pencil:
                yield return Parse("M4 20l1-5L16 4l4 4L9 19z");
                yield return Parse("M14 6l4 4");
                break;
            case GlassIcon.Trash:
                yield return Parse("M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13M10 11v5M14 11v5");
                break;
            case GlassIcon.Window:
                yield return InterfaceStyle.Rounded(new RectangleF(3, 4, 18, 16), 3);
                yield return Parse("M3 9h18M6.5 6.5h.2");
                break;
            case GlassIcon.Headset:
                yield return InterfaceStyle.Rounded(new RectangleF(2, 7, 20, 10), 4);
                yield return Parse("M12 7v4M9 17l1.5-3h3l1.5 3");
                break;
            case GlassIcon.Bug:
                var body = new GraphicsPath();
                body.AddEllipse(8, 8, 8, 12);
                yield return body;
                yield return Circle(12, 5.5f, 2.2f);
                yield return Parse("M4 10l4 2M20 10l-4 2M4 18l4-2M20 18l-4-2M12 11v6");
                break;
            case GlassIcon.Info:
                yield return Circle(12, 12, 9);
                yield return Parse("M12 11v6M12 7.5v.2");
                break;
            case GlassIcon.Palette:
                yield return Circle(12, 12, 9);
                yield return Parse("M8 10v.2M12 7.5v.2M16 10v.2M8.5 15v.2");
                break;
            case GlassIcon.Wrist:
                yield return InterfaceStyle.Rounded(new RectangleF(6, 7, 12, 10), 3);
                yield return Parse("M9 7V3h6v4M9 17v4h6v-4M12 10v2.5l1.5 1");
                break;
        }
    }

    private static GraphicsPath Circle(float x, float y, float radius)
    {
        var path = new GraphicsPath();
        path.AddEllipse(x - radius, y - radius, radius * 2, radius * 2);
        return path;
    }

    /// <summary>Parses path text with M, L, H, V, Z in absolute (upper case) and relative (lower case) form into lines.</summary>
    internal static GraphicsPath Parse(string text)
    {
        var path = new GraphicsPath();
        PointF current = default, start = default;
        int i = 0;
        char command = 'M';
        bool moved = false;
        while (i < text.Length)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c) || c == ',') { i++; continue; }
            if (char.IsLetter(c))
            {
                command = c;
                i++;
                if (c is 'Z' or 'z') { path.CloseFigure(); current = start; }
                if (c is 'M' or 'm') moved = false;
                continue;
            }
            bool relative = char.IsLower(command);
            switch (char.ToUpperInvariant(command))
            {
                case 'M':
                case 'L':
                {
                    float x = Number(text, ref i), y = Number(text, ref i);
                    var next = relative ? new PointF(current.X + x, current.Y + y) : new PointF(x, y);
                    if (char.ToUpperInvariant(command) == 'M' && !moved) { path.StartFigure(); start = next; moved = true; command = relative ? 'l' : 'L'; }
                    else path.AddLine(current, next);
                    current = next;
                    break;
                }
                case 'H':
                {
                    float x = Number(text, ref i);
                    var next = new PointF(relative ? current.X + x : x, current.Y);
                    path.AddLine(current, next);
                    current = next;
                    break;
                }
                case 'V':
                {
                    float y = Number(text, ref i);
                    var next = new PointF(current.X, relative ? current.Y + y : y);
                    path.AddLine(current, next);
                    current = next;
                    break;
                }
                default:
                    throw new FormatException($"Unsupported path command '{command}'.");
            }
        }
        return path;
    }

    private static float Number(string text, ref int i)
    {
        while (i < text.Length && (char.IsWhiteSpace(text[i]) || text[i] == ',')) i++;
        int begin = i;
        if (i < text.Length && (text[i] == '-' || text[i] == '+')) i++;
        bool dot = false;
        while (i < text.Length && (char.IsDigit(text[i]) || (text[i] == '.' && !dot))) { dot |= text[i] == '.'; i++; }
        return float.Parse(text.AsSpan(begin, i - begin), NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
