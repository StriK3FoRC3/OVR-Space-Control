// Dashboard panel Debug page (soft glass): its row list (drawn and hit-tested alike) and drawing.
internal sealed partial class DashboardPanel
{
    private static readonly Rectangle DebugDone = new(ContentRight - 140, 126, 140, 46);
    private static readonly Rectangle LoggingCard = new(ContentLeft, CardTop, WideCardWidth, 420), HelpCard = new(RightCardLeft, CardTop, WideCardWidth, 420);
    private const string DebugHelp = "Having problems? Turn on debug logging, then do the thing that causes the problem again. After that, click Export logs and send the zip file from your Desktop to the developer.\n\nThe zip includes this app's logs, settings, connected device names and SteamVR's logs. Personal info like your Windows user name, PC name, Steam account and IP addresses is removed.";
    /// <summary>Where the help text is drawn in the Help card.</summary>
    internal static Rectangle DebugHelpBox => CardTextBox(HelpCard, RowTop(CardTop, 0), HelpCard.Bottom - CardBottomPad - RowTop(CardTop, 0));

    private const string ClearPlaySpaceHint = "Like closing the app: stops all motion and ends the preview.";

    /// <summary>The Debug page's controls: Done, the logging switch, the export button (it does not answer while exporting) and Clear play space.</summary>
    internal static List<PanelRow> DebugRows(PanelState state) =>
    [
        new(RowKind.Button, DebugDone, "Done", "", DashboardAction.DebugPage),
        new(RowKind.Switch, CardRow(LoggingCard, 0), "Debug logging", "", DashboardAction.DebugLogging, On: state.DebugLogging),
        new(RowKind.Button, CardRow(LoggingCard, 1), state.DebugExporting ? "Exporting..." : "Export logs", "", DashboardAction.DebugExport, Enabled: !state.DebugExporting),
        new(RowKind.Button, CardRow(LoggingCard, 2), "Clear play space", "", DashboardAction.DebugClearPlaySpace)
    ];

    private static void DrawDebugPage(Graphics g, PanelState state)
    {
        DrawTopBlock(g, "Debug", ContentLeft, 424, FullTopWidth, TopBlockKind.UnderButtons, []);
        GlassCard(g, LoggingCard, "Logging", GlassIcon.Bug);
        GlassCard(g, HelpCard, "Help", GlassIcon.Info);
        foreach (var row in DebugRows(state)) DrawRow(g, row);
        int statusWidth = LoggingCard.Width - 46;
        Text(g, ClearPlaySpaceHint, new(LoggingCard.X + 30, RowTop(CardTop, 3) - 4, statusWidth, 28), 18, InterfaceStyle.Secondary, wrap: true, minSize: 18);
        if (!string.IsNullOrEmpty(state.DebugStatus))
        {
            // Broken at spaces only (GDI+ would also break inside the date at its hyphens); a word longer than the line still wraps by itself.
            Text(g, string.Join("\n", GimmickWrap(state.DebugStatus, statusWidth + 24, 0, statusWidth + 24)), new(LoggingCard.X + 30, RowTop(CardTop, 3) + 30, statusWidth, 76), 18, InterfaceStyle.Secondary, wrap: true, minSize: 18);
        }
        Text(g, DebugHelp, DebugHelpBox, 20, InterfaceStyle.Text, wrap: true, minSize: 20);
    }
}
