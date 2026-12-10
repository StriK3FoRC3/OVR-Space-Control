// Dashboard panel Settings page (soft glass): its row list (drawn and hit-tested alike) and drawing.
internal sealed partial class DashboardPanel
{
    // The three tiles top right (46 high, 8 apart) and the driver message line under them.
    private static readonly Rectangle DriverInstall = new(ContentRight - 190, 126, 190, 46), DriverRemove = new(DriverInstall.X - ButtonGap - 190, 126, 190, 46), DebugOpen = new(DriverRemove.X - ButtonGap - 140, 126, 140, 46);
    /// <summary>The pivot hint (two lines at most) sits under the fifth row, inside the card; both cards end 14 px under it.</summary>
    private const int SettingsHintTop = CardTop + CardHeader + 4 * RowStep + RowHeight + 4, SettingsHintHeight = 52;
    private const int SettingsCardHeight = SettingsHintTop + SettingsHintHeight + CardBottomPad - CardTop;
    private static readonly Rectangle SettingsLeftCard = new(ContentLeft, CardTop, WideCardWidth, SettingsCardHeight), SettingsRightCard = new(RightCardLeft, CardTop, WideCardWidth, SettingsCardHeight);

    /// <summary>The Settings page's controls in drawing order: the top tiles, then the rows of the two cards.</summary>
    internal static List<PanelRow> SettingsRows(PanelState state)
    {
        Rectangle Left(int row) => CardRow(SettingsLeftCard, row);
        Rectangle Right(int row) => CardRow(SettingsRightCard, row);
        // Unregistered (e.g. after the one-time first-launch setup): the middle slot installs instead of uninstalling.
        return
        [
            new(RowKind.Button, DebugOpen, "Debug", "", DashboardAction.DebugPage, Icon: GlassIcon.Bug),
            new(RowKind.Button, DriverRemove, state.DriverRegistered ? "Uninstall driver" : "Install driver", "", state.DriverRegistered ? DashboardAction.DriverRemove : DashboardAction.DriverInstall, Enabled: !state.DriverBusy),
            new(RowKind.Button, DriverInstall, "Repair driver", "", DashboardAction.DriverInstall, Enabled: !state.DriverBusy),
            new(RowKind.Switch, Left(0), "Start with SteamVR", "Offline", DashboardAction.SteamStartup, On: state.AutoLaunch && state.Connected, Enabled: state.Connected),
            new(RowKind.Switch, Left(1), "Close to tray", "", DashboardAction.CloseToTray, On: state.CloseToTray),
            new(RowKind.Switch, Left(2), "Minimize to tray", "", DashboardAction.MinimizeToTray, On: state.MinimizeToTray),
            new(RowKind.Switch, Left(3), "Start minimized", "", DashboardAction.StartMinimized, On: state.StartMinimized),
            new(RowKind.Link, Left(4), "Wrist menu settings", "Customize", DashboardAction.WristSettings),
            new(RowKind.Switch, Right(0), "Show offset coordinates in app", "", DashboardAction.Coordinates, On: state.ShowCoordinates),
            new(RowKind.Stepper, Right(1), "Flight direction line", state.FlightDirectionLineCm > 0 ? $"{state.FlightDirectionLineCm} cm" : "Off", DashboardAction.FlightLineDown, DashboardAction.FlightLineUp),
            new(RowKind.Switch, Right(2), "Show play space center", "", DashboardAction.PlaySpaceCenter, On: state.ShowPlaySpaceCenter),
            new(RowKind.Link, Right(3), "Accent color", "Choose color", DashboardAction.PickCenterColor, Swatch: state.PlaySpaceCenterColor),
            ControllerChoice(Right(4), "Space Drag rotation pivot", state.RotationPivot switch
            {
                DragPivot.LeftController => "Left controller",
                DragPivot.Headset => "Headset",
                DragPivot.RightController => "Right controller",
                _ => $"Tracker {(int)state.RotationPivot - (int)DragPivot.FirstTracker + 1}"
            }, DashboardAction.RotationPivot)
        ];
    }

    private static void DrawSettingsPage(Graphics g, PanelState state)
    {
        var rows = SettingsRows(state);
        // The driver message wraps to the page width under the button row; a third line (a very long message) joins the second.
        var message = WrapLines(g, state.DriverMessage ?? (state.DriverReady ? "3D rotation driver connected" : state.DriverRegistered ? "Driver registered. Restart SteamVR to load it." : "Optional driver adds pitch and roll to 3D Space Drag."), FullTopWidth - 32, 18);
        if (message.Count > 2) message = [message[0], string.Join(" ", message.Skip(1))];
        DrawTopBlock(g, "Settings", ContentLeft, 424, FullTopWidth, TopBlockKind.UnderButtons, SecondaryLines(message));
        GlassCard(g, SettingsLeftCard, "Startup and window", GlassIcon.Window);
        GlassCard(g, SettingsRightCard, "VR display and controls", GlassIcon.Headset);
        foreach (var row in rows) DrawRow(g, row);
        Text(g, PivotHint(state), new(SettingsRightCard.X + 30, SettingsHintTop, SettingsRightCard.Width - 54, SettingsHintHeight), 18, InterfaceStyle.Muted, wrap: true, minSize: 18);
    }
}
