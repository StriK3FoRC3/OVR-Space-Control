// Dashboard panel Info page scrolling: paragraph measuring, scroll range, scroll bar track and thumb.
using System.Runtime.CompilerServices;

internal sealed partial class DashboardPanel
{
    public static readonly Rectangle InfoScrollTrack = new(ContentRight - 24, InfoBodyTop, 14, InfoBodyBottom - InfoBodyTop);
    private const int InfoTextWidth = ContentRight - InfoTextLeft - 30, InfoScrollTextWidth = InfoTextWidth - 24;

    private static readonly object infoMeasure = new();
    private static Bitmap? infoMeasureBitmap;
    private static Graphics? infoMeasureGraphics;
    private static readonly ConditionalWeakTable<InfoTopic, StrongBox<int>> infoContentCache = new();

    /// <summary>Height of a topic's paragraphs (plus gaps) at a text width, measured as DrawInfoPage draws them.</summary>
    private static int InfoContentHeight(Graphics g, InfoTopic topic, int width, List<int>? heights = null)
    {
        using var font = InterfaceStyle.CreateFont(ControlTextSize);
        using var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter };
        int total = 0;
        foreach (var paragraph in topic.Paragraphs)
        {
            int height = (int)Math.Ceiling(g.MeasureString(paragraph, font, new SizeF(width, 10000), format).Height) + 2;
            heights?.Add(height);
            total += height + InfoParagraphGap;
        }
        return Math.Max(0, total - InfoParagraphGap);
    }

    /// <summary>How far a topic's text runs past the body (0 when it fits, so it neither scrolls nor shows a bar).</summary>
    private static int InfoScrollMax(Graphics g, InfoTopic topic) =>
        InfoContentHeight(g, topic, InfoTextWidth) > InfoBody.Height ? InfoContentHeight(g, topic, InfoScrollTextWidth) - InfoBody.Height : 0;

    /// <summary>The scroll range of a topic (content height minus body height, at least 0).</summary>
    internal static int InfoScrollMax(int topic)
    {
        if (InfoPages.Topics.Count == 0) return 0;
        var item = InfoPages.Topics[Math.Clamp(topic, 0, InfoPages.Topics.Count - 1)];
        if (infoContentCache.TryGetValue(item, out var cached)) return Math.Max(0, cached.Value);
        lock (infoMeasure)
        {
            infoMeasureBitmap ??= new Bitmap(1, 1);
            infoMeasureGraphics ??= Graphics.FromImage(infoMeasureBitmap);
            int max = Math.Max(0, InfoScrollMax(infoMeasureGraphics, item));
            infoContentCache.AddOrUpdate(item, new StrongBox<int>(max));
            return max;
        }
    }

    public static Rectangle InfoScrollThumb(int scroll, int topic)
    {
        var track = InfoScrollTrack;
        int max = InfoScrollMax(topic);
        int height = Math.Clamp(track.Height * InfoBody.Height / Math.Max(1, max + InfoBody.Height), 30, track.Height);
        int offset = max == 0 ? 0 : (int)Math.Round(Math.Clamp(scroll, 0, max) * (track.Height - height) / (double)max);
        return new(track.X + 2, track.Y + offset, track.Width - 4, height);
    }
}
