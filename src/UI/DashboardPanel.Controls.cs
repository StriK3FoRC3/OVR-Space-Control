// Dashboard panel controls: accent color picker, buttons, text drawing, preview save and Dispose.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed partial class DashboardPanel
{
    private static void DrawCenterColorPicker(Graphics g, int rgb, int transparency, int size, bool scaleWithDistance, bool discardPrompt)
    {
        Text(g, "Accent color", new(286, 141, 500, 44), 32, InterfaceStyle.Text, bold: true);
        string[] labels = ["Red", "Green", "Blue"];
        for (int channel = 0; channel < labels.Length; channel++)
        {
            var bounds = ColorChannel(channel);
            int shift = (2 - channel) * 8;
            int mask = 255 << shift;
            int value = (rgb & mask) >> shift;
            int baseRgb = rgb & ~mask;
            Text(g, labels[channel], new(286, bounds.Y, 100, bounds.Height), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
            Text(g, value.ToString(), new(863, bounds.Y, 70, bounds.Height), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
            using var gradient = new LinearGradientBrush(bounds, OpaqueRgb(baseRgb), OpaqueRgb(baseRgb | mask), 0f);
            using var shape = InterfaceStyle.Rounded(bounds, 7);
            g.FillPath(gradient, shape);
            DrawColorSliderThumb(g, bounds, value / 255f);
        }
        var alphaBounds = ColorChannel(TransparencyChannel);
        Text(g, "Transparency applies to the center marker and flight line.\nSize applies only to the center marker.", new(286, alphaBounds.Y - 62, 674, 54), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize);
        Text(g, "Transparency", new(286, alphaBounds.Y, 178, alphaBounds.Height), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        Text(g, $"{transparency}%", new(863, alphaBounds.Y, 70, alphaBounds.Height), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        using var checker = new HatchBrush(HatchStyle.LargeCheckerBoard, Color.FromArgb(115, 115, 115), Color.FromArgb(65, 65, 65));
        using var track = InterfaceStyle.Rounded(alphaBounds, 7);
        g.FillPath(checker, track);
        using var alphaGradient = new LinearGradientBrush(alphaBounds, OpaqueRgb(rgb), Color.FromArgb(0, OpaqueRgb(rgb)), 0f);
        g.FillPath(alphaGradient, track);
        DrawColorSliderThumb(g, alphaBounds, transparency / 100f);
        var sizeBounds = ColorChannel(SizeChannel);
        Text(g, "Size", new(286, sizeBounds.Y, 178, sizeBounds.Height), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        Text(g, $"{size}%", new(863, sizeBounds.Y, 85, sizeBounds.Height), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        InterfaceStyle.FillRounded(g, sizeBounds, 7, InterfaceStyle.Button);
        DrawColorSliderThumb(g, sizeBounds, (size - MinCenterSize) / (float)(MaxCenterSize - MinCenterSize));

        using var preview = InterfaceStyle.Rounded(new Rectangle(286, 540, 70, 48), 8);
        g.FillPath(checker, preview);
        using var previewColor = new SolidBrush(Color.FromArgb((100 - transparency) * 255 / 100, OpaqueRgb(rgb)));
        g.FillPath(previewColor, preview);
        Text(g, $"#{rgb:X6}", new(374, 540, 180, 48), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        Text(g, "Scale with distance", new(502, 540, 232, 48), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        Button(g, ScaleCenterWithDistance, scaleWithDistance ? "On" : "Off", scaleWithDistance);
        if (discardPrompt)
        {
            Text(g, "Discard changes?", new(286, 612, 280, 48), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
            Button(g, CancelColorPicker, "Discard");
            Button(g, CloseColorPicker, "Keep editing");
            return;
        }
        Button(g, CancelColorPicker, "Cancel");
        Button(g, CloseColorPicker, "Save");
    }

    private static void DrawColorSliderThumb(Graphics g, Rectangle bounds, float fraction)
    {
        float x = bounds.Left + fraction * (bounds.Width - 1);
        using var edge = new Pen(Color.Black, 5);
        using var highlight = new Pen(Color.White, 2);
        g.DrawLine(edge, x, bounds.Top - 2, x, bounds.Bottom + 2);
        g.DrawLine(highlight, x, bounds.Top - 2, x, bounds.Bottom + 2);
    }

    private static void Button(Graphics g, Rectangle bounds, string label, bool selected = false, bool available = true, int textSize = ControlTextSize)
    {
        DrawButtonFace(g, bounds, available ? InterfaceStyle.Button : InterfaceStyle.Card, selected);
        void DrawLabel(Graphics target)
        {
            if (label is "+" or MinusGlyph)
            {
                // Stepper symbols: bigger and bold (muted when the button is unavailable).
                int symbolSize = Math.Min(34, bounds.Height - 8);
                Text(target, label, Rectangle.Inflate(bounds, -2, -2), symbolSize, available ? InterfaceStyle.Text : InterfaceStyle.Muted, centered: true, bold: true, minSize: ControlTextSize);
            }
            else
                Text(target, label, Rectangle.Inflate(bounds, -4, -2), textSize, available ? InterfaceStyle.Text : InterfaceStyle.Muted, centered: true, minSize: textSize);
        }
        DrawLabel(g);
        if (destructiveTargets.Contains(bounds) && label.Length > 0) destructiveContent[bounds] = DrawLabel;
    }

    private static void DrawButtonFace(Graphics g, Rectangle bounds, Color face, bool selected)
    {
        InterfaceStyle.FillRounded(g, bounds, 9, face);
        if (!selected) return;
        Rectangle outline = Rectangle.Inflate(bounds, -1, -1);
        using var path = InterfaceStyle.Rounded(outline, 8);
        using var pen = new Pen(fixedPurple ? InterfaceStyle.Purple : InterfaceStyle.Accent, 2);
        g.DrawPath(pen, path);
    }
    /// <summary>Set while the custom pattern editor draws: it keeps the original purple instead of the accent colour.</summary>
    private static bool fixedPurple;
    private const int HeaderCoordinatesLeft = 468, HeaderCoordinatesWidth = 242, HeaderBindingsLeft = 716, HeaderRight = 990;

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
    private static readonly Dictionary<(bool Centered, bool Right, bool NoWrap), StringFormat> formatCache = [];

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
        bool centered = false, bool bold = false, int minSize = 12, bool right = false, bool wrap = false, bool measureOnly = false)
    {
        var style = bold ? FontStyle.Bold : FontStyle.Regular;
        lock (textCache)
        {
            if (brushCache.Count > 64) { foreach (var old in brushCache.Values) old.Dispose(); brushCache.Clear(); }
            if (!brushCache.TryGetValue(color.ToArgb(), out var brush)) brushCache[color.ToArgb()] = brush = new SolidBrush(color);
            var formatKey = (centered, right, noWrap: !wrap && !value.Contains('\n'));
            if (!formatCache.TryGetValue(formatKey, out var format))
            {
                formatCache[formatKey] = format = new StringFormat
                {
                    Alignment = centered ? StringAlignment.Center : right ? StringAlignment.Far : StringAlignment.Near,
                    LineAlignment = centered ? StringAlignment.Center : StringAlignment.Near,
                    Trimming = StringTrimming.EllipsisCharacter
                };
                if (formatKey.noWrap) format.FormatFlags |= StringFormatFlags.NoWrap;
            }
            for (int fontSize = size; ; fontSize--)
            {
                if (!fontCache.TryGetValue((fontSize, style), out var font))
                    fontCache[(fontSize, style)] = font = new Font("Segoe UI", fontSize, style, GraphicsUnit.Pixel);
                SizeF measured = g.MeasureString(value, font, new SizeF(bounds.Width, 10000), format,
                    out int fitted, out _);
                bool fits = fitted == value.Length && measured.Width <= bounds.Width && measured.Height <= bounds.Height;
                if (fontSize <= Math.Min(size, minSize) || fits)
                {
                    // Fixed-size text (minSize >= size) never shrinks; record anything that gets cut off so the self-test catches it.
                    if (measureOnly) return fontSize;
                    if (!fits && minSize >= size) RecordOverflow($"\"{value}\" at {size}px in {bounds.Width}x{bounds.Height}");
                    g.DrawString(value, font, brush, bounds, format);
                    return fontSize;
                }
            }
        }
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
