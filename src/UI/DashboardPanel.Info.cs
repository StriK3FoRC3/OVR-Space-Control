// Dashboard panel Info page (soft glass): the topic sidebar, the content card with heading, divider, scrolling text and scroll bar.
internal sealed partial class DashboardPanel
{
    // The Info page (opened by the logo, a view like Settings): a sidebar of topics (eleven fit) and the picked topic's text in one card. A topic longer than the card scrolls.
    public const int MaxInfoTopics = 11;
    private static readonly Rectangle InfoCard = new(ContentCardLeft, 126, ContentCardWidth, 578);
    private const int InfoBodyTop = 200, InfoBodyBottom = 688, InfoParagraphGap = 10, InfoTextLeft = 256;
    internal static readonly Rectangle InfoHeading = new(InfoTextLeft, 140, InfoTextWidth, 40), InfoBody = new(InfoTextLeft, InfoBodyTop, InfoTextWidth, InfoBodyBottom - InfoBodyTop);
    // The one exception to the size standard (spec section 15): the topic list keeps 44 px items with a 50 px step (the same 6 px gap) instead of the 48 / 54 of the other sidebars, because eleven topics must fit (last item ends at 682, the card at 704).
    internal static Rectangle InfoTab(int index) => new(SidebarItemX, 138 + index * 50, SidebarItemWidth, 44);

    /// <summary>The Info page: the picked topic's heading, a divider and its paragraphs (control text size, a long topic scrolls).</summary>
    private static void DrawInfoPage(Graphics g, PanelState state)
    {
        DrawSidebar(g, InfoPages.Topics.Count, InfoTab, i => InfoPages.Topics[i].Title, state.InfoTopic);
        int count = InfoPages.Topics.Count;
        var topic = InfoPages.Topics[Math.Clamp(state.InfoTopic, 0, count - 1)];
        FillSurface(g, InfoCard, CardRadius, InterfaceStyle.Card, .08f);
        Text(g, topic.Heading, InfoHeading, 30, InterfaceStyle.Heading, bold: true, middle: true, minSize: 24);
        using (var divider = new Pen(Color.FromArgb(20, Color.White), 1))
            g.DrawLine(divider, InfoTextLeft, 188, InfoCard.Right - 22, 188);
        // A long topic scrolls: its text gets narrower so it never runs under the scroll bar.
        int max = InfoScrollMax(g, topic);
        int width = max > 0 ? InfoScrollTextWidth : InfoTextWidth;
        int scroll = Math.Clamp(state.InfoScroll, 0, max);
        var heights = new List<int>();
        InfoContentHeight(g, topic, width, heights);
        using var outerClip = g.Clip;
        g.SetClip(InfoBody);
        int y = InfoBodyTop - scroll;
        for (int i = 0; i < topic.Paragraphs.Length; i++)
        {
            if (y < InfoBodyBottom && y + heights[i] > InfoBodyTop)
                Text(g, topic.Paragraphs[i], new(InfoTextLeft, y, width, heights[i]), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize, wrap: true);
            y += heights[i] + InfoParagraphGap;
        }
        g.Clip = outerClip;
        // Soft fade instead of a hard cut through a line at the clip edges.
        if (scroll > 0) FadeBand(g, new(InfoTextLeft, InfoBodyTop, InfoBody.Width, 22), true);
        if (scroll < max) FadeBand(g, new(InfoTextLeft, InfoBodyBottom - 22, InfoBody.Width, 22), false);
        if (max > 0)
        {
            InterfaceStyle.FillRounded(g, InfoScrollTrack, InfoScrollTrack.Width / 2f, InterfaceStyle.Background);
            var thumb = InfoScrollThumb(scroll, state.InfoTopic);
            InterfaceStyle.FillRounded(g, thumb, thumb.Width / 2f, InterfaceStyle.Secondary);
        }
    }

    /// <summary>Card colour fading to clear: opaque at the page edge (<paramref name="fromTop"/>: the top edge), clear toward the text.</summary>
    private static void FadeBand(Graphics g, Rectangle band, bool fromTop)
    {
        using var brush = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(band.X, band.Y - 1, band.Width, band.Height + 2),
            Color.FromArgb(255, InterfaceStyle.Card), Color.FromArgb(0, InterfaceStyle.Card), fromTop ? 90f : 270f);
        g.FillRectangle(brush, band);
    }
}
