// BobServo: pure (no OpenVR, no WinForms) controller that turns Idle Bobbing's per-tick displacement into the velocity the driver's flight block integrates.
using System.Numerics;

/// <summary>
/// The driver integrates a velocity with its own clock and holds each one until the next write, so the app can only say how fast to move. The displacement of a tick is sent as
/// feed-forward (pending / dt); because the driver applies a velocity over the NEXT interval, not the one it was computed for, a slow feedback on the driver's reported flight
/// offset (target minus what the driver really moved) removes the drift. Everything is in the frame the apps see (the frame of the driver's flight offset).
/// </summary>
internal sealed class BobServo
{
    /// <summary>Longest speed the servo ever asks for (m/s).</summary>
    internal const float MaxSpeed = 2f;
    /// <summary>Feedback gain (1/s) and the most speed it may add (m/s).</summary>
    internal const float Gain = 3f, FeedbackLimit = .1f;
    /// <summary>
    /// An error beyond this (m) is not corrected: the baseline moves instead (the offset was changed by something else). It is 0.3 m because an app stall of up to 300 ms lets the driver
    /// hold the last velocity for 250 ms and then fade it, so at the fastest bob (0.63 m/s) the driver overshoots by up to 0.29 s * 0.63 m/s = 0.18 m; that is the bob's own error and
    /// the feedback (Gain, FeedbackLimit) must remove it, not adopt it as a new centre.
    /// </summary>
    internal const float RebaselineDistance = .3f;
    /// <summary>
    /// The first reads after <see cref="Start"/> that only set the baseline and are never corrected (not counted in <see cref="Rebaselines"/>). A bob that starts right after a real flight
    /// finds the driver still moving at flight speed until the first bob write lands, and the published offset lags: those reads hold motion that is not the bob's, and with the wide
    /// <see cref="RebaselineDistance"/> they would be "corrected" by sliding the user back.
    /// </summary>
    internal const int SettleReads = 3;
    /// <summary>
    /// A flight offset larger than this (m) is no data: the driver publishes float32, whose step is about 1 mm at 8 km, so beyond that the feedback would act on rounding steps. Not
    /// smaller, because after a long flight every later bob would otherwise run without feedback for the whole session.
    /// </summary>
    internal const float PlausibleOffset = 10000f;
    internal const long MinStepMs = 4, MaxStepMs = 60, FirstStepMs = 11;

    private Vector3 target, baseOffset;
    private long last;
    private int seenSequence;
    private bool started;
    private int settleLeft;

    public bool Started => started;
    /// <summary>The summed displacement commanded since <see cref="Start"/>.</summary>
    public Vector3 Target => target;
    /// <summary>How often the baseline had to move (the error was too big to correct).</summary>
    public int Rebaselines { get; private set; }

    /// <summary>Begins a run at the driver's flight offset <paramref name="offset"/> (counter <paramref name="sequence"/>) read at <paramref name="nowMs"/>.</summary>
    public void Start(Vector3 offset, long nowMs, int sequence)
    {
        target = Vector3.Zero;
        baseOffset = offset;
        last = nowMs - FirstStepMs; // the first step counts as one ordinary frame
        seenSequence = sequence;
        started = true;
        settleLeft = SettleReads;
        Rebaselines = 0;
    }

    public void Reset() => started = false;

    /// <summary>The constants above were made for a peak speed of this (m/s): 20 cm in 1 s.</summary>
    internal const float DesignPeakSpeed = .63f;

    /// <summary>The factor (1 or more) that stretches MaxSpeed, FeedbackLimit and RebaselineDistance for a bob of <paramref name="amplitudeMeters"/> and <paramref name="seconds"/> (one up and down); <paramref name="easing"/> adds the 2 m/s a changing intensity may add.</summary>
    internal static float ScaleFor(float amplitudeMeters, float seconds, bool easing) =>
        MathF.Max(1f, (MathF.PI * amplitudeMeters / seconds + (easing ? 2f : 0f)) / DesignPeakSpeed);

    /// <summary>
    /// Whether the driver may carry this bob. It holds the last velocity for about 0.29 s when the app stalls: below 1 s that overshoot is larger than the bob, so the app moves such a bob
    /// itself (exact positions, a stall only freezes it). From 1 s on (or up to the design peak speed) the driver carries it.
    /// </summary>
    internal static bool DriverMayCarry(float amplitudeMeters, float seconds) =>
        seconds >= .9999f || MathF.PI * amplitudeMeters / seconds <= DesignPeakSpeed + .001f;

    /// <summary>
    /// One tick: <paramref name="pending"/> is the displacement the tick asks for. With a good read (<paramref name="readOk"/>, a counter that moved since the last tick and a plausible
    /// offset) the speed also corrects the distance still missing, except on the first <see cref="SettleReads"/> usable reads after <see cref="Start"/> (they only set the baseline).
    /// Returns the velocity to write (zero when nothing is asked and nothing is missing).
    /// </summary>
    public Vector3 Step(long nowMs, Vector3 pending, bool readOk, Vector3 offset, int sequence, float scale = 1f)
    {
        if (!(scale >= 1f) || !float.IsFinite(scale)) scale = 1f;
        target += pending;
        long dt = Math.Clamp(nowMs - last, MinStepMs, MaxStepMs);
        last = nowMs;
        Vector3 velocity = pending / (dt / 1000f);
        bool usable = readOk && sequence != seenSequence && sequence != 0 && float.IsFinite(offset.LengthSquared()) && offset.Length() < PlausibleOffset;
        if (usable)
        {
            seenSequence = sequence;
            Vector3 error = target - (offset - baseOffset);
            if (settleLeft > 0)
            {
                settleLeft--;
                baseOffset = offset - target;
            }
            else if (error.Length() < RebaselineDistance * scale)
            {
                Vector3 correction = error * Gain;
                float length = correction.Length();
                if (length > FeedbackLimit * scale) correction *= FeedbackLimit * scale / length;
                velocity += correction;
            }
            else
            {
                baseOffset = offset - target;
                Rebaselines++;
            }
        }
        float speed = velocity.Length();
        if (!float.IsFinite(speed)) return Vector3.Zero;
        return speed > MaxSpeed * scale ? velocity * (MaxSpeed * scale / speed) : velocity;
    }
}
