// Main window: the SteamVR dashboard's visible / active state, read from SteamVR at most once per tick (both are native calls); outside a tick every call reads fresh.

internal sealed partial class MainWindow
{
    private bool inTickReads;
    private bool? tickDashboardVisible, tickDashboardActive;
    private int dashboardVisibleReads;
    private Func<bool>? dashboardVisibleSource;

    private void BeginTickReads() => (inTickReads, tickDashboardVisible, tickDashboardActive) = (true, null, null);

    private void EndTickReads() => (inTickReads, tickDashboardVisible, tickDashboardActive) = (false, null, null);

    /// <summary>Whether the SteamVR dashboard is open. Inside a tick the first call reads SteamVR and the others get that value; outside a tick it reads every time. False without SteamVR.</summary>
    private bool DashboardVisibleNow()
    {
        if (inTickReads && tickDashboardVisible is bool cached) return cached;
        dashboardVisibleReads++;
        bool visible = dashboardVisibleSource is { } source ? source() : vr?.DashboardVisible ?? false;
        if (inTickReads) tickDashboardVisible = visible;
        return visible;
    }

    /// <summary>Whether this app's dashboard tab is the active one (same once-per-tick rule as <see cref="DashboardVisibleNow"/>). False without SteamVR.</summary>
    private bool DashboardActiveNow()
    {
        if (inTickReads && tickDashboardActive is bool cached) return cached;
        bool active = vr?.DashboardActive ?? false;
        if (inTickReads) tickDashboardActive = active;
        return active;
    }

    /// <summary>Passes on what the event poll (vr.QuitRequested) saw, every tick: a chaperone or zero-pose event makes the play space's cached live calibration read stale, so it is read again (at most every 500 ms), and may ask for a start check (not when it is the app's own echo). Every call also runs a pending start check (a flag check when nothing is pending).</summary>
    private void PassChaperoneEvent(bool taken)
    {
        if (space is null) return;
        if (taken) space.NoteChaperoneChanged();
        CheckStartNow();
    }

    /// <summary>The SteamVR dashboard closed (not an event, never dropped as an echo): asks for a start check; it waits while the app showed or checked within 500 ms.</summary>
    private void NoteDashboardClosed()
    {
        if (space is null) return;
        space.NoteChaperoneChanged(start: false);
        space.AskStartCheck();
        CheckStartNow();
    }

    /// <summary>A new Action press: only makes the live read stale. It neither asks for a start check nor runs a pending one.</summary>
    private void NoteActionPress() => space?.NoteChaperoneChanged(start: false);

    private void CheckStartNow()
    {
        if (space!.SyncStart(changing: DropActionForNewStart, caller: "tick") && DebugLog.Enabled)
            DebugLog.Write("PlaySpace", "SteamVR changed the play space (recenter): it is the new start.");
    }

    /// <summary>Clean-up that runs with an adopted start: the held drag's anchor is from before the outside change, so it is dropped first (ClearActionState would show it again).</summary>
    private void DropActionForNewStart()
    {
        drag = null;
        CancelAction();
    }
}
