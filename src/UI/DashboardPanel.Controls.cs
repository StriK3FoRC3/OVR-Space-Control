// Dashboard panel text drawing (Text, TextWidth, overflow record, font cache), preview save and Dispose.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed partial class DashboardPanel
{
    /// <summary>Set while the custom pattern editor draws: it keeps the original purple instead of the accent colour.</summary>
    private static bool fixedPurple;

    /// <summary>Fixed-size text that did not fit its box (cut off with an ellipsis). Checked by the self-test.</summary>
    internal static readonly List<string> TextOverflows = [];
    private const int MaxRecordedOverflows = 200;

    /// <summary>Remember an overflow once; the list stays small however often the panel re-renders.</summary>
    private static void RecordOverflow(string message)
    {
        lock (TextOverflows)
            if (TextOverflows.Count < MaxRecordedOverflows && !TextOverflows.Contains(message)) TextOverflows.Add(message);
    }

    // GDI+ objects reused by Text(); every access holds the textCache lock. Freed in Dispose (they are recreated on demand).
    private static readonly object textCache = new();
    private static readonly Dictionary<(int Size, FontStyle Style), Font> fontCache = [];
    private static readonly Dictionary<int, SolidBrush> brushCache = [];
    private static readonly Dictionary<(bool Centered, bool Right, bool NoWrap, bool Middle), StringFormat> formatCache = [];

    /// <summary>Self-tests: while not null, every drawn text and the size it was drawn at is added here.</summary>
    internal static List<(string Value, int Size)>? TextLog;

    /// <summary>Self-tests: while not null, every drawn text's box and measured size are added here.</summary>
    internal static List<(string Value, Rectangle Bounds, SizeF Measured)>? TextPlaceLog;

    /// <summary>Self-tests: while not null, every text drawn in the regular (not semibold) weight is added here.</summary>
    internal static List<string>? RegularTextLog;

    internal static int TextCacheCount { get { lock (textCache) return fontCache.Count + brushCache.Count + formatCache.Count; } }

    private static void ClearTextCache()
    {
        lock (textCache)
        {
            foreach (var font in fontCache.Values) font.Dispose();
            foreach (var brush in brushCache.Values) brush.Dispose();
            foreach (var format in formatCache.Values) format.Dispose();
            fontCache.Clear();
            brushCache.Clear();
            formatCache.Clear();
        }
    }

    /// <summary>Draws text, shrinking it from size toward minSize until it fits; returns the size used. <paramref name="measureOnly"/> skips the drawing.</summary>
    private static int Text(Graphics g, string value, Rectangle bounds, int size, Color color,
        bool centered = false, bool bold = false, int minSize = 12, bool right = false, bool wrap = false, bool measureOnly = false, bool middle = false)
    {
        lock (textCache)
        {
            if (brushCache.Count > 64) { foreach (var old in brushCache.Values) old.Dispose(); brushCache.Clear(); }
            if (!brushCache.TryGetValue(color.ToArgb(), out var brush)) brushCache[color.ToArgb()] = brush = new SolidBrush(color);
            var formatKey = (centered, right, noWrap: !wrap && !value.Contains('\n'), middle);
            if (!formatCache.TryGetValue(formatKey, out var format))
            {
                formatCache[formatKey] = format = new StringFormat
                {
                    Alignment = centered ? StringAlignment.Center : right ? StringAlignment.Far : StringAlignment.Near,
                    LineAlignment = centered || middle ? StringAlignment.Center : StringAlignment.Near,
                    Trimming = StringTrimming.EllipsisCharacter
                };
                if (formatKey.noWrap) format.FormatFlags |= StringFormatFlags.NoWrap;
            }
            for (int fontSize = size; ; fontSize--)
            {
                var font = CachedFont(fontSize, bold);
                SizeF measured = g.MeasureString(value, font, new SizeF(bounds.Width, 10000), format,
                    out int fitted, out _);
                bool fits = fitted == value.Length && measured.Width <= bounds.Width && measured.Height <= bounds.Height;
                if (fontSize <= Math.Min(size, minSize) || fits)
                {
                    // Fixed-size text (minSize >= size) never shrinks; record anything that gets cut off so the self-test catches it.
                    if (measureOnly) return fontSize;
                    if (!fits && minSize >= size) RecordOverflow($"\"{value}\" at {size}px in {bounds.Width}x{bounds.Height}");
                    g.DrawString(value, font, brush, bounds, format);
                    TextLog?.Add((value, fontSize));
                    TextPlaceLog?.Add((value, bounds, measured));
                    if (!bold) RegularTextLog?.Add(value);
                    return fontSize;
                }
            }
        }
    }

    /// <summary>A cached font of the dashboard family; the caller holds the textCache lock.</summary>
    private static Font CachedFont(int size, bool bold)
    {
        var style = bold ? FontStyle.Bold : FontStyle.Regular;
        if (!fontCache.TryGetValue((size, style), out var font)) fontCache[(size, style)] = font = InterfaceStyle.CreateFont(size, bold);
        return font;
    }

    /// <summary>The value text of a percentage stepper row (Movement resistance, Gravity, Springiness ...); every page that has such a row uses this one.</summary>
    internal static string PercentText(int percent) => $"{percent}%";

    /// <summary>The value text of a multiplier / strength stepper row (Drag multiplier, Acceleration strength); every page that has such a row uses this one.</summary>
    internal static string MultiplierText(decimal value) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{value:0.##}x"); // a dot on every system, like the other panel numbers

    /// <summary>The Drag multiplier row of 3D Space Drag and Rubber Band: the value is kept in quarter steps.</summary>
    internal static string QuarterStepsText(int steps) => MultiplierText(steps * .25m);

    /// <summary>Width of a single line of text without the padding GDI+ adds around it.</summary>
    internal static float TextWidth(Graphics g, string value, int size, bool bold = false)
    {
        lock (textCache) return g.MeasureString(value, CachedFont(size, bold), int.MaxValue, StringFormat.GenericTypographic).Width;
    }

    public void SavePreview(string path) => Frame.Save(path, ImageFormat.Png);

    public void Dispose()
    {
        ClearTextCache();
        vrFrame.Dispose();
        Frame.Dispose();
        logo.Dispose();
    }
}
