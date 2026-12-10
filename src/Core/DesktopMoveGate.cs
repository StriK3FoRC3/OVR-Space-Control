// Core: DesktopMoveGate (how often a desktop mouse drag may render the panel: at most every 16 ms, the last move is flushed later); pure, no OpenVR or WinForms.
internal sealed class DesktopMoveGate
{
    public const long MinIntervalMs = 16;

    private bool rendered;
    private long renderedAt;

    /// <summary>True while a mouse move is waiting for its render.</summary>
    public bool Pending { get; private set; }

    /// <summary>A drag move was applied. True: render now. False: too soon, the move stays pending for <see cref="Flush"/>.</summary>
    public bool Move(long nowMs)
    {
        if (Due(nowMs))
        {
            Rendered(nowMs);
            return true;
        }
        Pending = true;
        return false;
    }

    /// <summary>True (and the pending move is cleared) when a move is waiting and <see cref="MinIntervalMs"/> has passed since the last render.</summary>
    public bool Flush(long nowMs)
    {
        if (!Pending || !Due(nowMs)) return false;
        Rendered(nowMs);
        return true;
    }

    /// <summary>The panel was refreshed by another path (click, release): nothing is pending any more.</summary>
    public void Rendered(long nowMs)
    {
        rendered = true;
        renderedAt = nowMs;
        Pending = false;
    }

    // A clock that went backwards counts as due, so no stuck state.
    private bool Due(long nowMs) => !rendered || nowMs < renderedAt || nowMs - renderedAt >= MinIntervalMs;
}
