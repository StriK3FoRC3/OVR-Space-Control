// Frame pump decisions without OpenVR or WinForms (so the self-tests can check them): new frame, fallback timer, one posted tick at a time.

/// <summary>When the per-tick logic runs: once per headset frame, with the old timer as the fallback while frames do not flow.</summary>
internal static class FrameSync
{
    /// <summary>The fallback timer stays quiet this long after a frame tick (a 72 Hz frame is 13.9 ms, the timer fires every ~15.6 ms).</summary>
    public const int FallbackGraceMs = 25;

    /// <summary>The "no frame seen yet" value for <see cref="FrameAdvanced"/> (after connecting or switching to a new OpenVR instance).</summary>
    public const ulong NoFrame = ulong.MaxValue;

    /// <summary>True when the compositor's frame counter moved since the last one seen (any change, so a restarted counter counts too).</summary>
    public static bool FrameAdvanced(ulong last, ulong current) => current != last;

    /// <summary>The fallback timer runs a tick only when no frame-synced tick ran in the last <see cref="FallbackGraceMs"/> ms.</summary>
    public static bool TimerShouldRun(long nowMs, long lastFrameTickMs) => nowMs - lastFrameTickMs > FallbackGraceMs;
}

/// <summary>Lets one posted tick wait or run at a time: the pump thread never builds a queue on the UI thread. Thread-safe.</summary>
internal sealed class FramePostGate
{
    private int busy;

    /// <summary>True for the caller that may post (the gate is now taken); false when a posted tick is still waiting or running.</summary>
    public bool TryEnter() => Interlocked.Exchange(ref busy, 1) == 0;

    /// <summary>Frees the gate (the posted tick finished, or the post failed).</summary>
    public void Exit() => Volatile.Write(ref busy, 0);

    public bool Busy => Volatile.Read(ref busy) != 0;
}
