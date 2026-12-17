// Program: self-test checks for the Settings button on a Settings sub-page (back to the Settings page, nothing put back).
internal static partial class Program
{
    private static void TestSettingsBack()
    {
        using var ui = new MainWindow(connectOnShow: false);
        static bool OnSettingsPage(PanelState s) => s.SettingsOpen && !s.WristSettingsOpen && !s.WristLayoutOpen && !s.WristResetConfirm && !s.DebugPageOpen && !s.CenterColorPickerOpen && !s.DiscardPrompt;
        (string Name, Action Open)[] pages =
        [
            ("wrist menu settings", () => ui.Act(DashboardAction.WristSettings)),
            ("wrist layout editor", () => { ui.Act(DashboardAction.WristSettings); ui.Act(DashboardAction.WristLayoutEdit); }),
            ("wrist reset question", () => { ui.Act(DashboardAction.WristSettings); ui.Act(DashboardAction.WristResetSettings); }),
            ("Accent color page with a changed colour", () => { ui.Act(DashboardAction.PickCenterColor); ui.Act(DashboardAction.CenterColorChannel + 0 * DashboardPanel.ColorChannelValues + 0x11); }),
            ("Accent color page with the discard question", () =>
            {
                ui.Act(DashboardAction.PickCenterColor);
                ui.Act(DashboardAction.CenterColorChannel + 0 * DashboardPanel.ColorChannelValues + 0x22);
                ui.Act(DashboardAction.CancelColorPicker);
            }),
            ("Debug page", () => ui.Act(DashboardAction.DebugPage))
        ];
        foreach (var (name, open) in pages)
        {
            ui.SelectMode(TeleportMode.Flight);
            ui.Act(DashboardAction.Settings);
            bool fromMode = OnSettingsPage(ui.PanelStateNow);
            open();
            var opened = ui.PanelStateNow;
            bool onSubPage = opened.SettingsOpen && !OnSettingsPage(opened);
            ui.Act(DashboardAction.Settings);
            var back = ui.PanelStateNow;
            bool colourKept = back.PlaySpaceCenterColor == opened.PlaySpaceCenterColor && back.AccentColor2 == opened.AccentColor2;
            ui.Act(DashboardAction.Settings);
            var closed = ui.PanelStateNow;
            Check(fromMode && onSubPage && OnSettingsPage(back) && colourKept && !closed.SettingsOpen,
                $"Settings on the {name} shows the Settings page (colours kept), a second press closes Settings (open {fromMode}, sub {onSubPage}, back {OnSettingsPage(back)}, kept {colourKept}, closed {!closed.SettingsOpen})");
        }
        // the changed colour really differs from the start, so "kept" means something
        ui.SelectMode(TeleportMode.Flight);
        ui.Act(DashboardAction.Settings);
        int start = ui.PanelStateNow.PlaySpaceCenterColor;
        ui.Act(DashboardAction.PickCenterColor);
        ui.Act(DashboardAction.CenterColorChannel + 0 * DashboardPanel.ColorChannelValues + (((start >> 16) & 0xff) ^ 0x55));
        int changed = ui.PanelStateNow.PlaySpaceCenterColor;
        ui.Act(DashboardAction.Settings);
        Check(changed != start && ui.PanelStateNow.PlaySpaceCenterColor == changed && OnSettingsPage(ui.PanelStateNow) && ui.SettingsNow.AccentColor1 == changed,
            "The Settings press on the Accent color page keeps the changed colour (also in the saved settings state)");

        // An old export result does not come back when the Debug page is opened again (an export that is still running keeps its text).
        ui.Act(DashboardAction.Settings);
        ui.SelectMode(TeleportMode.Flight);
        ui.Act(DashboardAction.Settings);
        ui.Act(DashboardAction.DebugPage);
        ui.SetDebugStatusForTest("Logs saved to Desktop: old.zip", exporting: false);
        ui.Act(DashboardAction.DebugPage);
        ui.Act(DashboardAction.DebugPage);
        bool cleared = ui.PanelStateNow is { DebugPageOpen: true, DebugStatus: null };
        ui.Act(DashboardAction.DebugPage);
        ui.SetDebugStatusForTest("Exporting logs to your Desktop...", exporting: true);
        ui.Act(DashboardAction.DebugPage);
        bool kept = ui.PanelStateNow is { DebugPageOpen: true, DebugStatus: "Exporting logs to your Desktop..." };
        Check(cleared && kept, "The Debug page drops an old export result when opened again, and keeps the text of an export that is still running");
    }
}
