// Core: PatternClock (the one clock of the moving lit patterns: real time only while animation runs, stands still without a jump, a new picture every 66 ms of real time, speed in percent, 100% = 1.5 x real time) and PatternSpeed (the allowed speeds); pure, no OpenVR or WinForms.
internal static class PatternSpeed
{
    /// <summary>The allowed animation speeds in percent, in the order the Speed tile steps through them.</summary>
    public static readonly int[] Values = [50, 75, 100, 150, 200, 300];
    public const int Default = 100;

    /// <summary>The allowed speed nearest to <paramref name="percent"/> (a smaller one wins a tie).</summary>
    public static int Snap(int percent)
    {
        int best = Values[0];
        foreach (int value in Values)
            if (Math.Abs(value - percent) < Math.Abs(best - percent)) best = value;
        return best;
    }

    /// <summary>The speed after <paramref name="percent"/> (snapped first); the last one wraps to the first.</summary>
    public static int Next(int percent) => Values[(Array.IndexOf(Values, Snap(percent)) + 1) % Values.Length];
}

internal sealed class PatternClock
{
    /// <summary>A new pattern picture at most this often in real time (about 15 a second), at every speed.</summary>
    public const long StepMs = 66;
    /// <summary>The most real time one call may add, so a stalled UI thread does not make the drops jump.</summary>
    public const long MaxGapMs = 250;

    /// <summary>True in the running app. The self-tests and previews leave it off, so a clock made there stays pinned (pattern time 0) unless a test says otherwise.</summary>
    public static bool Live;

    private long? lastMs;
    private int? lastPercent;
    private long pendingMs;
    private long scaledTime; // pattern time in 1/200 ms: each real step adds StepMs x speed percent x 3 (the base rate is 1.5 x real time at 100%)

    /// <summary>Pattern time units per millisecond, and the base rate in those units per percent: 100% runs 1.5 x as fast as real time.</summary>
    private const long UnitsPerMs = 200, UnitsPerPercentMs = 3;

    /// <summary>A pinned clock never moves (its time stays where it is). A test turns it off to move the clock.</summary>
    public bool Pinned { get; set; } = !Live;

    /// <summary>Pattern time in milliseconds. At 100% it moves by StepMs x 1.5 per real step (the speed in percent scales that).</summary>
    public long Time => scaledTime / UnitsPerMs;

    /// <summary>
    /// Moves the clock to <paramref name="nowMs"/> while <paramref name="running"/> (animation on, something lit shown, Action not held).
    /// Pattern time advances by the real time x 1.5 x <paramref name="speedPercent"/> / 100, in steps of <see cref="StepMs"/> real time.
    /// While it is not running the clock stands still, and the next running call goes on from the same value (the gap is not counted).
    /// On the call where the speed changed the clock adds at most one step, still at the old speed, so it never jumps; the new speed starts with the next step.
    /// </summary>
    /// <returns>True when <see cref="Time"/> changed (a new picture is due).</returns>
    public bool Advance(long nowMs, bool running, int speedPercent = PatternSpeed.Default)
    {
        if (!running || Pinned)
        {
            lastMs = null;
            return false;
        }
        long before = scaledTime;
        if (lastMs is long last) pendingMs += Math.Clamp(nowMs - last, 0, MaxGapMs);
        lastMs = nowMs;
        long steps = pendingMs / StepMs;
        int rate = speedPercent;
        if (lastPercent is int old && old != speedPercent) (steps, rate) = (Math.Min(steps, 1), old); // the change tick still runs at the old speed
        lastPercent = speedPercent;
        pendingMs -= steps * StepMs;
        if (pendingMs >= StepMs) pendingMs %= StepMs;
        scaledTime += steps * StepMs * Math.Max(rate, 0) * UnitsPerPercentMs;
        return scaledTime != before;
    }

    /// <summary>Self-test hook: sets the time (rounded down to a step) and forgets the last call.</summary>
    internal void SetForTest(long timeMs)
    {
        scaledTime = timeMs / StepMs * StepMs * UnitsPerMs;
        pendingMs = 0;
        lastMs = null;
        lastPercent = null;
    }
}
