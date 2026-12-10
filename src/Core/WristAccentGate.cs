// Core: WristAccentGate (limits how often the wrist textures follow the accent colour) and WristRetry (when a failed wrist menu may run again); pure, no OpenVR or WinForms.
internal sealed class WristAccentGate
{
    public const long MinIntervalMs = 200;

    private bool started;
    private int shown;
    private long changedAt;

    /// <summary>The accent version the wrist textures should show now: the first value at once, a new one only after <see cref="MinIntervalMs"/> since the last adopted change.</summary>
    public int Version(int accentVersion, long nowMs)
    {
        if (!started || (accentVersion != shown && nowMs - changedAt >= MinIntervalMs))
        {
            started = true;
            shown = accentVersion;
            changedAt = nowMs;
        }
        return shown;
    }
}

internal sealed class WristRetry
{
    public const long WristRetryMs = 3000;

    private long? failedAt;

    /// <summary>Notes a failure; the next run is allowed <see cref="WristRetryMs"/> later.</summary>
    public void Fail(long nowMs) => failedAt = nowMs;

    public void Clear() => failedAt = null;

    /// <summary>True when there was no failure, or the retry time has come.</summary>
    public bool MayRun(long nowMs) => failedAt is not long at || nowMs - at >= WristRetryMs;
}
