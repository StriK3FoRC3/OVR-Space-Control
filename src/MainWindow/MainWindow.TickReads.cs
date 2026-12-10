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

    /// <summary>Passes on what the event poll (vr.QuitRequested) saw: a chaperone or zero-pose event makes the play space's cached live calibration read stale, so it is read again (at most every 500 ms).</summary>
    private void PassChaperoneEvent(bool taken)
    {
        if (taken) space?.NoteChaperoneChanged();
    }
}
