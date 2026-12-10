// Core: DashboardSetup (when a failed SteamVR dashboard setup runs again, and how often the cosmetic dashboard icon is tried); pure, no OpenVR or WinForms.
internal sealed class DashboardSetup
{
    /// <summary>Wait after a failure before the dashboard setup (or the icon) is tried again.</summary>
    public const long RetryMs = 3000;
    /// <summary>The most icon tries in total (each failing try can block the UI thread about 1 s).</summary>
    public const int IconTries = 10;

    /// <summary>The longest wait between two setup tries (the wait doubles with every failure: 3, 6, 12, 24, 30 s).</summary>
    public const long MaxRetryMs = 30000;

    private long? failedAt;
    private int failures;
    private long lastIconTry;
    private int iconTries;
    private bool iconSet;

    public bool Failed => failedAt is not null;
    public int IconTriesMade => iconTries;
    public bool IconIsSet => iconSet;

    /// <summary>The wait after the failures so far: <see cref="RetryMs"/>, doubled for every further failure, at most <see cref="MaxRetryMs"/>.</summary>
    public long WaitMs => Math.Min(RetryMs << Math.Clamp(failures - 1, 0, 8), MaxRetryMs);

    /// <summary>Notes a failed dashboard setup; the next try is allowed <see cref="WaitMs"/> later (a try can block the tick for the SteamVR reply timeout).</summary>
    public void Fail(long nowMs)
    {
        failedAt = nowMs;
        failures++;
    }

    public void Clear()
    {
        failedAt = null;
        failures = 0;
    }

    /// <summary>True when there was no failure, or the retry time has come.</summary>
    public bool MayRun(long nowMs) => failedAt is not long at || nowMs - at >= WaitMs;

    /// <summary>True when the icon is not set, fewer than <see cref="IconTries"/> tries were made and the last one was at least <see cref="RetryMs"/> ago (the first try is always allowed).</summary>
    public bool IconMayTry(long nowMs) => !iconSet && iconTries < IconTries && (iconTries == 0 || nowMs - lastIconTry >= RetryMs);

    /// <summary>Notes one icon try. A failed icon never makes the dashboard unavailable.</summary>
    public void IconTried(bool worked, long nowMs)
    {
        iconTries++;
        lastIconTry = nowMs;
        iconSet |= worked;
    }

    /// <summary>A new connection starts fresh.</summary>
    public void Reset()
    {
        failedAt = null;
        failures = 0;
        lastIconTry = 0;
        iconTries = 0;
        iconSet = false;
    }
}
