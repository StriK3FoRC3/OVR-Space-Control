// Main window: a new lit pattern each time a button goes from off to on (dashboard: HandleAction hook; wrist: TrackWristLit, the set of lit buttons per state).

internal sealed partial class MainWindow
{
    // Wrist: the state the lit set was last worked out for, the lit entry keys of it, and a counter in the wrist image key (a reroll always draws the panel and sprite again).
    private (TeleportMode? Mode, string Layout, string? Pattern, WristToggleState Toggles)? wristLitTracked;
    private HashSet<string> wristLitKeys = [];
    private int wristLitVersion;

    /// <summary>
    /// An action on a switch row that is off is its activation: that button gets a new pattern, and the render that follows draws it lit.
    /// Uses the rows of the last render of the panel; runs on every action, so it makes nothing when no off switch has the action.
    /// </summary>
    private void RerollDashboardLit(DashboardAction action)
    {
        foreach (string key in panel.UnlitSwitchKeys(action)) LitPattern.Reroll(LitPattern.DashboardScope, key);
    }

    /// <summary>
    /// Every wrist button that is lit now and was not lit at the last tracked state gets a new pattern. Called at the start of each wrist update, before anything is drawn,
    /// so the panel and the pressed-button sprite use the same new seed. The first call only remembers the state. Same state as before: nothing is done.
    /// </summary>
    internal void TrackWristLit(WristToggleState toggles)
    {
        var state = (Mode: WristShownMode, Layout: wristLayout.Key, Pattern: ActivePatternKey, Toggles: toggles);
        if (wristLitTracked == state) return;
        bool first = wristLitTracked is null;
        wristLitTracked = state;
        var lit = new HashSet<string>(WristMenu.LitKeys(state.Mode, wristLayout, state.Pattern, state.Toggles));
        if (!first)
            foreach (string key in lit)
                if (!wristLitKeys.Contains(key))
                {
                    LitPattern.Reroll(LitPattern.WristScope, key);
                    wristLitVersion++;
                }
        wristLitKeys = lit;
    }

    /// <summary>
    /// The key of the wrist panel and button sprite pictures: they are drawn again when it changes. It holds <c>wristLitVersion</c>, so a reroll always draws them again,
    /// even when a button went off and on again between two draws with everything else equal.
    /// </summary>
    private (TeleportMode? Mode, string Layout, int Accent, string? Pattern, bool OutlineOverlay, WristToggleState Toggles, bool Background, int BobSlot, int LitVersion) WristImageKeyNow(
        TeleportMode? shownMode, int accentShown, WristToggleState toggles, int bobSlot) =>
        (shownMode, wristLayout.Key, accentShown, ActivePatternKey, wristOutlineAlways, toggles, wristButtonBackground, bobSlot, wristLitVersion);
}
