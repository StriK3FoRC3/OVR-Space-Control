// Program: self-test checks for the scrolling Info page: scroll range, scroll bar thumb, hits on the bar, no overflow when a long topic is drawn.
internal static partial class Program
{
    /// <summary>A topic of many paragraphs, far taller than the Info page's body.</summary>
    internal static InfoTopic LongInfoTopic() => new("Long test", "Long test topic",
        [.. Enumerable.Range(1, 14).Select(i => $"Paragraph {i}. This is a long test paragraph that has to wrap over several lines of the Info page so that the whole topic is taller than the page body and must be scrolled to be read.")]);

    private static void TestInfoScroll(SelfTestContext ctx)
    {
        var saved = InfoPages.Topics[0];
        var panel = new PanelState(true, TeleportMode.SpaceDrag, CircleControls.Default, "", true, InfoOpen: true);
        try
        {
            InfoPages.Topics[0] = new InfoTopic("Short test", "Short test topic", ["One short paragraph."]);
            int shortMax = DashboardPanel.InfoScrollMax(0);
            var middle = new Point(DashboardPanel.InfoScrollTrack.X + 7, DashboardPanel.InfoScrollTrack.Y + 100);
            bool shortHit = DashboardPanel.HitTest(middle, panel) == DashboardAction.None;

            InfoPages.Topics[0] = LongInfoTopic();
            int max = DashboardPanel.InfoScrollMax(0);
            var track = DashboardPanel.InfoScrollTrack;
            var top = DashboardPanel.InfoScrollThumb(0, 0);
            var bottom = DashboardPanel.InfoScrollThumb(max, 0);
            Check(shortMax == 0 && max > 0 && shortHit &&
                top.Top == track.Top && bottom.Bottom == track.Bottom && top.Height < track.Height && DashboardPanel.InfoScrollThumb(max / 2, 0).Top > top.Top,
                "A long Info topic scrolls (range above 0, thumb from the top to the bottom of the bar); a short one does not and its bar area hits nothing");
            Check(DashboardPanel.HitTest(middle, panel) == DashboardAction.InfoScroll &&
                DashboardPanel.HitTest(new Point(500, 400), panel) == DashboardAction.None,
                "The Info scroll bar is hit only when the topic scrolls; the text itself has no buttons");

            using var preview = new DashboardPanel();
            DashboardPanel.TextOverflows.Clear();
            foreach (int scroll in new[] { 0, max / 2, max, max + 500 })
                preview.Render(panel with { InfoScroll = scroll });
            Check(DashboardPanel.TextOverflows.Count == 0, "A long Info topic draws at any scroll position without overflow: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(6)));

            InfoPages.Topics[0] = new InfoTopic("Long test", "Long test topic", ["One short paragraph."]);
            Check(DashboardPanel.InfoScrollMax(0) == 0, "Changed Info texts are measured again (the scroll range follows the text)");
        }
        finally { InfoPages.Topics[0] = saved; }
    }
}
