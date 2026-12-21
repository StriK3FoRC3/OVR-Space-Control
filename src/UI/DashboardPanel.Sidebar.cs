// Dashboard panel sidebar (soft glass): the sidebar card, the Teleport page's mode items and saved patterns list (rectangles, controls, drawing).
internal sealed partial class DashboardPanel
{
    /// <summary>The sidebar card: items x 28..210 (182 wide); the content of the page starts at x 234.</summary>
    private static readonly Rectangle SidebarCard = new(16, 126, 206, 578);
    private const int SidebarItemX = 28, SidebarItemWidth = 182, ContentCardLeft = 234;
    internal const int ContentCardWidth = ContentRight - ContentCardLeft;

    private static Rectangle TeleportTab(int index) => new(SidebarItemX, 138 + index * 54, SidebarItemWidth, 48);
    private static readonly Rectangle SavedTitle = new(SidebarItemX, 362, SidebarItemWidth, 30), SavedEmpty = new(SidebarItemX, 398, SidebarItemWidth, 66);
    private static readonly Rectangle PagerDown = new(28, 558, 87, 40), PagerUp = new(123, 558, 87, 40), NewPatternTile = new(SidebarItemX, 644, SidebarItemWidth, 48);
    private static Rectangle SavedRow(int row) => new(SidebarItemX, 398 + row * 52, SidebarItemWidth, 46);

    /// <summary>The saved patterns list controls: the pattern rows, the pager (a button that does not apply has action None: drawn unavailable, no answer) and New pattern (while a pattern is selected).</summary>
    private static IEnumerable<(Rectangle Bounds, string Label, DashboardAction Action, bool Selected)> SavedControls(CustomEditorState editor)
    {
        if (editor.Selected >= 0)
            yield return (NewPatternTile, "New pattern", DashboardAction.Custom, false);
        if (editor.Names is not { Length: > 0 } names) yield break;
        for (int row = 0; row < PatternsPerPage; row++)
        {
            int index = editor.Page * PatternsPerPage + row;
            if (index >= names.Length) break;
            yield return (SavedRow(row), names[index], DashboardAction.PatternRow + row, editor.Selected == index);
        }
        if (names.Length > PatternsPerPage)
        {
            yield return (PagerDown, "‹", editor.Page > 0 ? DashboardAction.PageDown : DashboardAction.None, false);
            yield return (PagerUp, "›", (editor.Page + 1) * PatternsPerPage < names.Length ? DashboardAction.PageUp : DashboardAction.None, false);
        }
    }

    /// <summary>A sidebar item: button tile; semibold label; selected = accent ring on an accent tile with a Heading label. A long label shrinks to <paramref name="minSize"/>, then ends with an ellipsis.</summary>
    private static void SidebarItem(Graphics g, Rectangle bounds, string label, bool selected, int minSize = ControlTextSize)
    {
        FillSurface(g, bounds, 14, selected ? InterfaceStyle.AccentTile : InterfaceStyle.Button, .07f);
        if (selected) RingRounded(g, bounds, 14, InterfaceStyle.Accent);
        Text(g, label, Rectangle.Inflate(bounds, -8, 0), ControlTextSize, selected ? InterfaceStyle.Heading : InterfaceStyle.Text, centered: true, bold: true, minSize: minSize);
        Hoverable(bounds, 14);
    }

    /// <summary>A pager button: a chevron on a button tile, dashed and faint when there is no such page.</summary>
    private static void PagerButton(Graphics g, Rectangle bounds, bool next, bool available)
    {
        if (available) FillSurface(g, bounds, 14, InterfaceStyle.Button, .07f);
        else DashedOutline(g, bounds, 14);
        GlassIcons.Draw(g, next ? GlassIcon.ChevronRight : GlassIcon.ChevronLeft, new RectangleF(bounds.X + (bounds.Width - 20) / 2f, bounds.Y + (bounds.Height - 20) / 2f, 20, 20),
            available ? InterfaceStyle.Text : InterfaceStyle.Faint);
        if (available) Hoverable(bounds, 14);
    }

    /// <summary>The Teleport sidebar: the four mode items, the "Saved patterns" title and list with its pager, and New pattern.</summary>
    private static void DrawTeleportSidebar(Graphics g, PanelState state)
    {
        FillSurface(g, SidebarCard, CardRadius, InterfaceStyle.Card, .08f);
        for (int i = 0; i < TeleportModes.Length; i++)
            SidebarItem(g, TeleportTab(i), TeleportModes[i].Label, TeleportModes[i].Mode == state.Mode);
        Text(g, "Saved patterns", SavedTitle, 20, InterfaceStyle.Heading, bold: true, middle: true, minSize: 20);
        if (state.Custom.Names is not { Length: > 0 })
            Text(g, "Your recordings appear here.", SavedEmpty, 18, InterfaceStyle.Muted, wrap: true, minSize: 18);
        foreach (var (bounds, label, action, selected) in SavedControls(state.Custom))
        {
            if (action == DashboardAction.PageDown || action == DashboardAction.PageUp || bounds == PagerDown || bounds == PagerUp)
                PagerButton(g, bounds, bounds == PagerUp, action != DashboardAction.None);
            else if (action == DashboardAction.Custom) ButtonTile(g, bounds, label, GlassIcon.Plus, radius: 14);
            else SidebarItem(g, bounds, label, selected, minSize: ControlTextSize - 2);
        }
    }
}
