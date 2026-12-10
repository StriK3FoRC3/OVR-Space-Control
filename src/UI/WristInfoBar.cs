// Wrist menu info bar (pure, no OpenVR): its texts (time with AM/PM, coordinates), layout and text fit (bar fitted to the content except time with one coordinate line, one coordinate line when it fits), the lit picture, the pose above the panel and the update gate.
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Numerics;

/// <summary>What the bar shows: a null part is not shown. The coordinates are the header pill's lines joined by a line break.</summary>
internal readonly record struct InfoBarTexts(string? Time, string? Coordinates)
{
    public bool Any => Time is not null || Coordinates is not null;
}

/// <summary>One line of the bar: text, font size and the box it is drawn in (texture pixels).</summary>
internal readonly record struct InfoBarLine(string Text, int Size, Rectangle Box, StringAlignment Align);

/// <summary>The bar in texture pixels (Width: the bar picture's own width, at most the wrist panel's texture width; it is narrower when the content is narrower: the time alone, the coordinates alone, or the time with two coordinate lines; only the time with one coordinate line is as wide as the panel); Height 0 = nothing to show. OneLineCoordinates: position and rotation share one line.</summary>
internal sealed record InfoBarLayout(int Width, int Height, InfoBarLine[] Lines, bool SideBySide, bool OneLineCoordinates = false);

internal static class WristInfoBar
{
    // ---- Style block (texture pixels of the wrist panel; the bar is as wide as the panel, or as its content needs) ----
    internal const int Inset = 3;                // like the panel's own inset: the glass starts 3 px inside the picture
    internal const int PadX = 24, PadY = 10;     // between the glass edge and the text
    internal const int ColumnGap = 28;           // time left, coordinates right: least space between them
    internal const int StackGap = 6;             // time above coordinates (narrow grids)
    internal const int Gap = 4;                  // between the panel's top edge and the bar (both have their own inset)
    internal const int TimeMax = 40, TimeMin = 26, CoordMax = 26, CoordMin = 22, FloorSize = 6;
    internal const int CoordLineMax = 34, CoordLineMin = 28; // size range when position and rotation share one line
    internal const string CoordSeparator = "  ·  "; // between position and rotation on one line
    internal const string PatternKey = "WristInfoBar"; // seeds the lit pattern of the bar
    internal const int TimeOverCoordinates = 4;  // the time is at least this much bigger than the coordinates when side by side
    internal const float Radius = 22, LineFactor = 1.3f;

    /// <summary>The clock the time text reads (tests replace it).</summary>
    internal static Func<DateTime> Clock = () => DateTime.Now;

    /// <summary>The two options as texts: the local time in the Windows short time format, and the header's coordinate lines.</summary>
    internal static InfoBarTexts Texts(bool showTime, bool showCoordinates, DateTime now, Vector3 offset, Vector3? headRotation) => new(
        showTime ? TimeText(now, CultureInfo.CurrentCulture) : null,
        showCoordinates ? string.Join('\n', DashboardPanel.CoordinateLines(offset, headRotation)) : null);

    /// <summary>
    /// The short time of the culture. A 12 hour pattern without AM/PM (Windows can give "hh:mm") gets the designator appended (AM/PM when the culture's own is blank); on a 12 hour clock the designator is always in capitals; a 24 hour pattern is unchanged.
    /// </summary>
    internal static string TimeText(DateTime now, CultureInfo culture)
    {
        string pattern = culture.DateTimeFormat.ShortTimePattern;
        bool twelveHour = false, hasDesignator = false;
        for (int i = 0; i < pattern.Length; i++)
        {
            char c = pattern[i];
            if (c is '\'' or '"')
            {
                int end = pattern.IndexOf(c, i + 1);
                i = end < 0 ? pattern.Length : end;
            }
            else if (c == '\\') i++;
            else if (c == 'h') twelveHour = true;
            else if (c == 't') hasDesignator = true;
        }
        string designator = now.Hour < 12 ? culture.DateTimeFormat.AMDesignator : culture.DateTimeFormat.PMDesignator;
        if (!twelveHour) return now.ToString("t", culture);
        // A 12 hour clock always shows its AM/PM in capitals (Windows can give "pm").
        bool blank = string.IsNullOrWhiteSpace(designator);
        string upper = blank ? now.Hour < 12 ? "AM" : "PM" : culture.TextInfo.ToUpper(designator);
        if (!hasDesignator || blank) return now.ToString(pattern, culture).Trim() + " " + upper;
        if (upper == designator) return now.ToString("t", culture);
        var capitals = (DateTimeFormatInfo)culture.DateTimeFormat.Clone();
        capitals.AMDesignator = culture.TextInfo.ToUpper(capitals.AMDesignator);
        capitals.PMDesignator = culture.TextInfo.ToUpper(capitals.PMDesignator);
        return now.ToString("t", capitals);
    }

    private static int LineHeight(int size) => (int)MathF.Ceiling(size * LineFactor);

    private static StringFormat Format(StringAlignment align) =>
        new(StringFormat.GenericTypographic) { Alignment = align, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip };

    /// <summary>Width in texture pixels of a text drawn at <paramref name="size"/> (the measure the layout fits with).</summary>
    internal static float TextWidth(Graphics g, string text, int size)
    {
        using var font = InterfaceStyle.CreateFont(size, semibold: true);
        using var format = Format(StringAlignment.Near);
        return g.MeasureString(text, font, PointF.Empty, format).Width;
    }

    private static int Widest(Graphics g, string[] lines, int size) => (int)MathF.Ceiling(lines.Max(line => TextWidth(g, line, size)));

    /// <summary>The biggest size from <paramref name="max"/> down to <paramref name="floor"/> at which every line fits <paramref name="width"/>; 0 when none does.</summary>
    private static int Fit(Graphics g, string[] lines, int max, int width, int floor)
    {
        for (int size = max; size >= floor; size--)
            if (Widest(g, lines, size) <= width) return size;
        return 0;
    }

    internal static Graphics MeasureGraphics(out Bitmap bitmap)
    {
        bitmap = new Bitmap(1, 1);
        var g = Graphics.FromImage(bitmap);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        return g;
    }

    /// <summary>
    /// Both: the time at the left (bigger), the coordinates right-aligned on one line across the whole panel width; with two coordinate lines the bar is fitted to the content (time, gap, coordinates), so both texts sit closer to the middle;
    /// when that does not fit at a readable size (narrow grids) they are stacked, time above, in a bar as wide as the widest line.
    /// One of them: centred. Every text is fitted to the width (never cut off); the bar is as high as its lines need.
    /// </summary>
    internal static InfoBarLayout Layout(InfoBarTexts texts, int textureWidth)
    {
        if (!texts.Any) return new(textureWidth, 0, [], false);
        // The sizes, the side-by-side choice and the boxes come from the widest possible texts, so the bar keeps its size and place while the numbers change.
        var worst = new InfoBarTexts(
            texts.Time is null ? null : TimeTemplate(),
            texts.Coordinates is null ? null : texts.Coordinates.Split('\n') is [var position, _] ? string.Join('\n', PositionTemplate(IntegerDigits(position)), WorstRotation()) : texts.Coordinates);
        var shape = LayoutCache.GetOrAdd((worst, textureWidth), key => Build(key.Texts, key.Width));
        var actual = new List<string>();
        if (texts.Time is not null) actual.Add(texts.Time);
        if (texts.Coordinates is not null)
        {
            var coordLines = texts.Coordinates.Split('\n');
            if (shape.OneLineCoordinates) actual.Add(string.Join(CoordSeparator, coordLines));
            else actual.AddRange(coordLines);
        }
        return shape with { Lines = [.. shape.Lines.Select((line, i) => line with { Text = actual[i] })] };
    }

    // Formatted with the current culture on every call (a decimal comma is as wide as it prints).
    private static string WorstRotation() => DashboardPanel.CoordinateLines(new(0, 0, 0), new Vector3(-188.8f, -188.8f, -188.8f))[1];

    /// <summary>The most integer digits of the numbers in a position line (a text like "X 10.00  Y -0.50  Z 3.40 m"; any decimal sign: a digit run followed by one non-digit and a digit); at least 1.</summary>
    internal static int IntegerDigits(string positionLine) =>
        Math.Max(1, System.Text.RegularExpressions.Regex.Matches(positionLine, @"\d+(?=\D\d)").Select(m => m.Length).DefaultIfEmpty(1).Max());

    /// <summary>The position line with every number as minus sign, <paramref name="digits"/> times 8, decimal sign and 88 (the minus slot is always there, so a sign change never changes the layout).</summary>
    internal static string PositionTemplate(int digits)
    {
        var format = CultureInfo.CurrentCulture.NumberFormat;
        string n = format.NegativeSign + new string('8', Math.Max(1, digits)) + format.NumberDecimalSeparator + "88";
        return $"X {n}  Y {n}  Z {n} m";
    }
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(InfoBarTexts Texts, int Width), InfoBarLayout> LayoutCache = new();

    /// <summary>The widest time text of the current culture: a two digit hour in the afternoon, every digit as 8.</summary>
    private static string TimeTemplate() =>
        TimeTemplates.GetOrAdd(CultureInfo.CurrentCulture.Name + "|" + CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern + "|" + CultureInfo.CurrentCulture.DateTimeFormat.LongTimePattern, _ => BuildTimeTemplate());
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> TimeTemplates = new();

    private static string BuildTimeTemplate()
    {
        string Template(int hour) => new(TimeText(new DateTime(2000, 1, 1, hour, 44, 0), CultureInfo.CurrentCulture).Select(c => char.IsDigit(c) ? '8' : c).ToArray());
        string morning = Template(10), evening = Template(22);
        var measure = MeasureGraphics(out var measureBitmap);
        using var bitmapOwner = measureBitmap;
        using var g = measure;
        return TextWidth(g, morning, TimeMax) > TextWidth(g, evening, TimeMax) ? morning : evening;
    }

    private static InfoBarLayout Build(InfoBarTexts texts, int textureWidth)
    {
        string[] coords = texts.Coordinates?.Split('\n') ?? [];
        bool hasTime = texts.Time is not null, hasCoords = coords.Length > 0;
        if (!hasTime && !hasCoords) return new(textureWidth, 0, [], false);
        int x0 = Inset + PadX, avail = textureWidth - 2 * x0;
        var measure = MeasureGraphics(out var measureBitmap);
        using var bitmapOwner = measureBitmap; // disposed after the graphics (declared first)
        using var g = measure;
        int timeSize = 0, coordSize = 0;
        bool side = false, oneLine = false;
        string[] joined = coords.Length == 2 ? [string.Join(CoordSeparator, coords)] : [];
        if (hasTime && joined.Length == 1)
        {
            for (int size = TimeMax; size >= TimeMin && !side; size -= 2)
            {
                int room = avail - ColumnGap - 4 - (int)MathF.Ceiling(TextWidth(g, texts.Time!, size));
                int fit = Fit(g, joined, Math.Min(CoordLineMax, size - TimeOverCoordinates), room, CoordLineMin);
                if (fit > 0) (timeSize, coordSize, side, oneLine) = (size, fit, true, true);
            }
        }
        if (hasTime && hasCoords && !side)
        {
            for (int size = TimeMax; size >= TimeMin; size -= 2)
            {
                int room = avail - ColumnGap - 4 - (int)MathF.Ceiling(TextWidth(g, texts.Time!, size));
                int fit = Fit(g, coords, Math.Min(CoordMax, size - TimeOverCoordinates), room, CoordMin);
                if (fit <= 0) continue;
                (timeSize, coordSize, side) = (size, fit, true);
                break;
            }
        }
        if (!side)
        {
            if (hasTime && !hasCoords)
            {
                // The clock alone: a small bar, a bit wider than the biggest time text.
                timeSize = TimeMax;
                int width = (int)MathF.Ceiling(TextWidth(g, texts.Time!, timeSize)) + 2 * x0;
                if (width > textureWidth)
                {
                    timeSize = Math.Max(FloorSize, Fit(g, [texts.Time!], TimeMax, avail, FloorSize));
                    width = textureWidth;
                }
                (textureWidth, avail) = (width, width - 2 * x0);
            }
            else if (hasTime) timeSize = Math.Max(FloorSize, Fit(g, [texts.Time!], TimeMax, avail, FloorSize));
            if (!hasTime && joined.Length == 1)
            {
                int fit = Fit(g, joined, CoordLineMax, avail, CoordMin);
                if (fit > 0) (coordSize, oneLine) = (fit, true);
            }
            if (hasCoords && !oneLine) coordSize = Math.Max(FloorSize, Fit(g, coords, CoordMax, avail, FloorSize));
            if (!hasTime)
            {
                // The coordinates alone: a bar a bit wider than the widest line, like the clock alone.
                int width = Math.Min(textureWidth, Widest(g, oneLine ? joined : coords, coordSize) + 2 * x0);
                (textureWidth, avail) = (width, width - 2 * x0);
            }
            else if (hasTime && hasCoords)
            {
                // Time above two coordinate lines: a bar as wide as the widest line.
                int width = Math.Min(textureWidth, Math.Max(Widest(g, [texts.Time!], timeSize), Widest(g, coords, coordSize)) + 2 * x0);
                (textureWidth, avail) = (width, width - 2 * x0);
            }
        }
        if (oneLine) coords = joined;
        int timeHeight = hasTime ? LineHeight(timeSize) : 0, coordHeight = hasCoords ? coords.Length * LineHeight(coordSize) : 0;
        int content = side ? Math.Max(timeHeight, coordHeight) : timeHeight + (hasTime && hasCoords ? StackGap : 0) + coordHeight;
        int height = 2 * (Inset + PadY) + content, top = Inset + PadY;
        var lines = new List<InfoBarLine>();
        if (side)
        {
            int timeWidth = (int)MathF.Ceiling(TextWidth(g, texts.Time!, timeSize)) + 2, coordWidth = Widest(g, coords, coordSize) + 2;
            int coordX = x0 + avail - coordWidth;
            if (!oneLine)
            {
                // Time and two coordinate lines side by side: the bar is as wide as they need, the coordinates right after the gap.
                textureWidth = Math.Min(textureWidth, 2 * x0 + timeWidth + ColumnGap + coordWidth);
                (avail, coordX) = (textureWidth - 2 * x0, x0 + timeWidth + ColumnGap);
            }
            lines.Add(new(texts.Time!, timeSize, new(x0, top + (content - timeHeight) / 2, timeWidth, timeHeight), StringAlignment.Near));
            int y = top + (content - coordHeight) / 2;
            foreach (string line in coords)
            {
                lines.Add(new(line, coordSize, new(coordX, y, coordWidth, LineHeight(coordSize)), StringAlignment.Far));
                y += LineHeight(coordSize);
            }
        }
        else
        {
            int y = top;
            if (hasTime)
            {
                lines.Add(new(texts.Time!, timeSize, new(x0, y, avail, timeHeight), StringAlignment.Center));
                y += timeHeight + (hasCoords ? StackGap : 0);
            }
            foreach (string line in coords)
            {
                lines.Add(new(line, coordSize, new(x0, y, avail, LineHeight(coordSize)), StringAlignment.Center));
                y += LineHeight(coordSize);
            }
        }
        return new(textureWidth, height, [.. lines], side, oneLine);
    }

    /// <summary>The uploaded picture size: the bar's texture size in the wrist panel's upload scale.</summary>
    internal static Size UploadSizeFor(InfoBarLayout layout, WristLayout panel)
    {
        float scale = panel.UploadSize.Width / (float)panel.TextureWidth;
        return new(Math.Max(1, (int)MathF.Round(layout.Width * scale)), Math.Max(1, (int)MathF.Round(layout.Height * scale)));
    }

    // Render keeps its bitmap (while the size stays), the line fonts per size and the three line formats; all use is inside lock (renderLock).
    private static readonly object renderLock = new();
    private static Bitmap? renderBitmap;
    private static readonly Dictionary<int, Font> renderFonts = [];
    private static readonly Dictionary<StringAlignment, StringFormat> renderFormats = [];

    /// <summary>
    /// The lit bar (the active wrist button's look, no ring or glow) with its lines as RGBA pixels of <paramref name="upload"/> size (the layout is scaled into it).
    /// With <paramref name="reuse"/> of exactly the right length the pixels are written into that array and it is returned (the caller must not hold the old picture any longer); otherwise a new array.
    /// </summary>
    internal static byte[] Render(InfoBarLayout layout, Size upload, byte[]? reuse = null)
    {
        lock (renderLock)
        {
            if (renderBitmap is null || renderBitmap.Width != upload.Width || renderBitmap.Height != upload.Height)
            {
                renderBitmap?.Dispose();
                renderBitmap = new Bitmap(upload.Width, upload.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            }
            using (var g = Graphics.FromImage(renderBitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                g.ScaleTransform(upload.Width / (float)layout.Width, upload.Height / (float)layout.Height);
                WristMenu.DrawLitSurface(g, new Rectangle(Inset, Inset, layout.Width - 2 * Inset, layout.Height - 2 * Inset), Radius, PatternKey);
                using var brush = new SolidBrush(WristMenu.LitLabel);
                foreach (var line in layout.Lines)
                {
                    if (!renderFonts.TryGetValue(line.Size, out var font)) renderFonts[line.Size] = font = InterfaceStyle.CreateFont(line.Size, semibold: true);
                    if (!renderFormats.TryGetValue(line.Align, out var format)) renderFormats[line.Align] = format = Format(line.Align);
                    g.DrawString(line.Text, font, brush, line.Box, format);
                }
            }
            int length = upload.Width * upload.Height * 4;
            var pixels = reuse is not null && reuse.Length == length ? reuse : new byte[length];
            DashboardPanel.CopyRgba(renderBitmap, pixels);
            return pixels;
        }
    }

    /// <summary>Metres: how high the bar is when it is <paramref name="width"/> metres wide.</summary>
    internal static float HeightMetres(float width, Size upload) => width * upload.Height / upload.Width;

    /// <summary>
    /// Where the bar sits relative to the controller: in the panel's plane (same tilt), centred above its top edge with a small gap (in panel scale).
    /// <paramref name="panelWidth"/>, <paramref name="panelHeight"/> and <paramref name="barHeight"/> are in metres.
    /// </summary>
    internal static Matrix34 PoseAbove(Matrix34 panelRelative, float panelWidth, float panelHeight, float barHeight, int textureWidth) =>
        WristMenu.Multiply(panelRelative, Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ,
            new Vector3(0, panelHeight / 2 + panelWidth * Gap / textureWidth + barHeight / 2, 0)));
}

/// <summary>
/// Decides when the bar's picture is made again: when what it shows or its size or accent changes; a change of only the coordinates at most every
/// <see cref="CoordinateIntervalMs"/> (the next call after that interval still brings the last value).
/// </summary>
internal sealed class WristInfoBarGate
{
    internal const long CoordinateIntervalMs = 100;
    private InfoBarTexts shown;
    private int shownAccent, shownWidth;
    private long shownPattern;
    private long drawnAt;
    private bool has;

    public bool Due(InfoBarTexts texts, int accentVersion, int textureWidth, long nowMs, long patternTime = 0)
    {
        bool sameFrame = has && accentVersion == shownAccent && textureWidth == shownWidth && patternTime == shownPattern;
        if (sameFrame && texts == shown) return false;
        if (sameFrame && texts.Time == shown.Time && texts.Coordinates is not null && shown.Coordinates is not null && nowMs - drawnAt < CoordinateIntervalMs) return false;
        (shown, shownAccent, shownWidth, shownPattern, drawnAt, has) = (texts, accentVersion, textureWidth, patternTime, nowMs, true);
        return true;
    }

    /// <summary>The next call draws again (a retry after a wrist failure, a new SteamVR connection, the bar was switched off).</summary>
    public void Clear() => has = false;
}
