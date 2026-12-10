// Dashboard panel Wrist menu settings page (soft glass): its row list (drawn and hit-tested alike) and drawing.
internal sealed partial class DashboardPanel
{
    // Reset settings / Confirm reset sits left of Done / Cancel (46 high, 8 apart, right aligned); the help lines run under them.
    private static readonly Rectangle WristDoneTile = new(ContentRight - 140, 126, 140, 46), WristResetTile = new(WristDoneTile.X - ButtonGap - 190, 126, 190, 46);
    // The reset question sits in a short card in the middle; its two buttons take the places of Reset settings and Done.
    private static readonly Rectangle WristQuestionCard = new(ContentLeft, 236, FullTopWidth, 150), WristQuestionArea = new(ContentLeft + 30, 306, FullTopWidth - 60, 60);
    private static readonly Rectangle WristConfirmTile = WristResetTile, WristQuestionCancelTile = WristDoneTile;
    // The three help lines end below y 226, so the cards start 8 px under them.
    private static readonly int WristCardTop = CardTopAfterBlock(TopBlockKind.UnderButtons, 3);
    private static readonly Rectangle WristMenuCard = new(ContentLeft, WristCardTop, WideCardWidth, CardHeightFor(5)), WristVisibilityCard = new(RightCardLeft, WristCardTop, WideCardWidth, CardHeightFor(5));
    private const string WristHelp = "Point at the wrist menu with your other hand and pull the trigger to switch modes.\nTo move it, open the SteamVR dashboard, point the laser at it and hold the trigger.\nTo resize it there, point at it and push the joystick right (bigger) or left (smaller).";

    /// <summary>The wrist settings page's controls: the two top tiles, then (unless the reset is being confirmed) the rows of the two cards. Everything but the Wrist menu choice and the layout link is unavailable while the menu is off.</summary>
    internal static List<PanelRow> WristSettingsRows(PanelState state)
    {
        if (state.WristResetConfirm)
            return
            [
                new(RowKind.Button, WristConfirmTile, "Confirm reset", "", DashboardAction.WristResetConfirm),
                new(RowKind.Button, WristQuestionCancelTile, "Cancel", "", DashboardAction.WristResetCancel)
            ];
        bool on = state.WristMenu != WristMenuHand.Off;
        Rectangle Left(int row) => CardRow(WristMenuCard, row);
        Rectangle Right(int row) => CardRow(WristVisibilityCard, row);
        return
        [
            new(RowKind.Button, WristResetTile, "Reset settings", "", DashboardAction.WristResetSettings),
            new(RowKind.Button, WristDoneTile, "Done", "", DashboardAction.WristSettings),
            ControllerChoice(Left(0), "Wrist menu", state.WristMenu switch
            {
                WristMenuHand.Left => "Left controller",
                WristMenuHand.Right => "Right controller",
                _ => "Off"
            }, DashboardAction.WristMenu),
            new(RowKind.Stepper, Left(1), "Size", $"{state.WristMenuSizePercent}%", DashboardAction.WristSizeDown, DashboardAction.WristSizeUp, Enabled: on),
            new(RowKind.Stepper, Left(2), "Transparency", $"{state.WristMenuTransparency}%", DashboardAction.WristTransparencyDown, DashboardAction.WristTransparencyUp, Enabled: on),
            new(RowKind.Link, Left(3), "Items on the wrist menu", "Edit layout", DashboardAction.WristLayoutEdit),
            new(RowKind.Stepper, Right(0), "Hide at angle", state.WristMenuHideAngle > 0 ? $"{state.WristMenuHideAngle}°" : "Off", DashboardAction.WristHideAngleDown, DashboardAction.WristHideAngleUp, Enabled: on),
            new(RowKind.Stepper, Right(1), "Transparency when pointed at", $"{state.WristMenuPointedTransparency}%", DashboardAction.WristPointedDown, DashboardAction.WristPointedUp, Enabled: on, AtMin: state.WristMenuPointedTransparency <= 0, AtMax: state.WristMenuPointedTransparency >= state.WristMenuTransparency),
            new(RowKind.Switch, Right(2), "Outline always visible", "", DashboardAction.WristOutlineAlways, On: state.WristMenuOutlineAlways && on, Enabled: on),
            new(RowKind.Switch, Right(3), "Button background", "", DashboardAction.WristBackground, On: state.WristMenuBackground && on, Enabled: on),
            new(RowKind.Switch, CardHalf(WristVisibilityCard, 4, false), "Show time", "", DashboardAction.WristShowTime, On: state.WristMenuShowTime && on, Enabled: on),
            new(RowKind.Switch, CardHalf(WristVisibilityCard, 4, true), "Show coordinates", "", DashboardAction.WristShowCoordinates, On: state.WristMenuShowCoordinates && on, Enabled: on)
        ];
    }

    private static void DrawWristSettings(Graphics g, PanelState state)
    {
        if (state.WristResetConfirm)
        {
            DrawTopBlock(g, "Wrist menu settings", ContentLeft, 424, FullTopWidth, TopBlockKind.UnderButtons, []);
            // Same confirmation as deleting a pattern: the page is replaced by the question card and its two buttons.
            GlassCard(g, WristQuestionCard, "Reset", GlassIcon.Reset);
            foreach (var row in WristSettingsRows(state)) DrawRow(g, row);
            Text(g, "Reset all wrist menu settings to their defaults?\nWhich controller wears the menu stays as chosen.", WristQuestionArea, 20, InterfaceStyle.Text, minSize: 20);
            return;
        }
        DrawTopBlock(g, "Wrist menu settings", ContentLeft, 424, FullTopWidth, TopBlockKind.UnderButtons, SecondaryLines(WristHelp.Split('\n')));
        GlassCard(g, WristMenuCard, "Menu", GlassIcon.Wrist);
        GlassCard(g, WristVisibilityCard, "Visibility", GlassIcon.Info);
        foreach (var row in WristSettingsRows(state)) DrawRow(g, row);
        int items = WristSlots(state).Count(key => key is not null && !WristLayout.IsSpanMarker(key));
        Text(g, $"{items} items on a {WristColumnsOf(state)} x {WristRowsOf(state)} grid", new(WristMenuCard.X + 30, RowTop(WristMenuCard.Y, 3) + RowHeight + 6, WristMenuCard.Width - 54, 28), 18, InterfaceStyle.Muted, minSize: 18);
    }
}
