// Main window: the moving lit patterns: the one pattern clock, when it runs, and the dashboard step (only the lit tiles are drawn again). The wrist menu's part is in UpdateWristMenuCore (its image key holds the pattern time).

internal sealed partial class MainWindow
{
    private readonly PatternClock patternClock = new();
    private bool patternActionHeld, wristLitShown, wristInfoLitShown, panelHiddenForTest, desktopStale;
    private bool? desktopWatchedForTest, vrSeesPanelForTest;
    private int patternRedraws, animationInvalidates;
    private readonly List<Rectangle> litInvalidated = [], litBoundsBuffer = [];

    /// <summary>
    /// Someone looks at the desktop copy of the panel: the window is visible, not minimized, and either the foreground window or has the mouse over the panel picture.
    /// A window in the background with no mouse over it is not watched (the user is in VR).
    /// </summary>
    private bool DesktopWatchedNow()
    {
        if (panelHiddenForTest) return false;
        if (desktopWatchedForTest is bool forced) return forced;
        return DesktopWatched(Visible, WindowState == FormWindowState.Minimized, ReferenceEquals(Form.ActiveForm, this), desktopPointer is not null);
    }

    /// <summary>The rule of <see cref="DesktopWatchedNow"/> without the window: visible, not minimized, and active or the mouse over the panel picture.</summary>
    internal static bool DesktopWatched(bool visible, bool minimized, bool active, bool pointerOver) => visible && !minimized && (active || pointerOver);

    /// <summary>The SteamVR side counts for the animation only when the panel would also be uploaded: dashboard open, this app's tab active (or its keyboard open).</summary>
    internal static bool VrUploadsPanel(bool dashboardVisible, bool dashboardAvailable, bool dashboardActive, bool keyboardOpen) =>
        dashboardVisible && dashboardAvailable && (dashboardActive || keyboardOpen);

    private bool VrSeesPanelNow()
    {
        if (panelHiddenForTest) return false;
        if (vrSeesPanelForTest is bool forced) return forced;
        return vr is not null && dashboardAvailable && DashboardVisibleNow() && VrUploadsPanel(true, true, DashboardActiveNow(), vr.NameKeyboardOpen);
    }

    /// <summary>Invalidates the desktop picture only where the lit tiles are (panel pixels scaled to control pixels, 2 px more on each side).</summary>
    private void InvalidateLitTiles()
    {
        litInvalidated.Clear();
        panel.CopyLitBounds(litBoundsBuffer);
        float sx = screen.Width / (float)DashboardPanel.Width, sy = screen.Height / (float)DashboardPanel.Height;
        foreach (var tile in litBoundsBuffer)
        {
            int left = (int)MathF.Floor(tile.Left * sx) - 2, top = (int)MathF.Floor(tile.Top * sy) - 2;
            int right = (int)MathF.Ceiling(tile.Right * sx) + 2, bottom = (int)MathF.Ceiling(tile.Bottom * sy) + 2;
            var area = Rectangle.FromLTRB(left, top, right, bottom);
            litInvalidated.Add(area);
            screen.Invalidate(area);
        }
        animationInvalidates++;
    }

    /// <summary>Lets every renderer of a lit pattern use the clock's time (0 while animation is off). A pinned clock (self-tests, previews) leaves <see cref="LitPattern.Time"/> alone.</summary>
    private void SyncPatternTime()
    {
        if (!patternClock.Pinned) LitPattern.Time = animatePatterns ? patternClock.Time : 0;
    }

    /// <summary>
    /// One tick of the pattern animation. The clock runs only while animation is on, Action is not held, and something lit is shown (a lit tile on the visible panel, a lit wrist button, or the wrist info bar).
    /// A new step (66 ms) redraws only the dashboard's lit tiles; the wrist menu notices the new time in its image key.
    /// The panel counts as shown only to someone who sees it: a watched desktop window, or the dashboard open on this app's tab.
    /// A dashboard that is seen again with an older picture than the clock (<c>behind</c>) is drawn at once, inside the same step.
    /// A step with only the VR side leaves the desktop control alone (<see cref="desktopStale"/>: the next watched tick repaints it).
    /// </summary>
    private void UpdatePatterns(long now)
    {
        bool lit = animatePatterns && panel.HasLitTiles;
        bool watched = lit && DesktopWatchedNow();
        bool dashboard = watched || (lit && VrSeesPanelNow());
        bool running = animatePatterns && !patternActionHeld && (dashboard || wristLitShown || wristInfoLitShown);
        bool moved = patternClock.Advance(now, running, patternSpeedPercent);
        SyncPatternTime();
        if (watched && desktopStale)
        {
            // The window is looked at again after steps that were only drawn for VR: repaint it once.
            desktopStale = false;
            litInvalidated.Clear();
            litInvalidated.Add(screen.ClientRectangle);
            screen.Invalidate();
            animationInvalidates++;
        }
        // Only the wrist was lit for a while: the clock ran but the dashboard picture did not, so when the panel is seen again it is drawn at once, not up to one step late.
        bool behind = dashboard && !patternClock.Pinned && panel.LitDrawnTime != LitPattern.Time;
        if ((moved || behind) && dashboard && panel.AnimateLit())
        {
            patternRedraws++;
            if (watched) InvalidateLitTiles(); else desktopStale = true;
            dashboardDirty = true;
        }
    }
}
