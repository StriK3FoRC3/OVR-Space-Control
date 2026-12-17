// SnapRoller: Snap Roll's pure core (roll axis, press queue, epochs, the running roll's ack / settle / give-up; no OpenVR, no WinForms).
using System.Numerics;

/// <summary>Which way the wrist's + / - Roll buttons turn you (one saved setting for all four buttons, read when a button is pressed). Forward / back: + rolls forward. Sideways: + rolls to the right. Turn: + turns to the right (the heading, no tilt).</summary>
internal enum SnapRollDirection { ForwardBack = 0, Sideways = 1, Turn = 2 }

/// <summary>
/// One roll as it is handed to the driver's turn block: epoch (never 0), pivot (device index + 1, 0 = headset), axis (unit, the RAW tracking frame), total angle (radians) and duration (0 = at once). Direction is the one the press was made with (for the log).
/// Absolute: the press was made with Snap Roll's Absolute switch on (the axis comes from the play space's own directions; the pivot is the Rotation point as without it). The owner writes the raw-frame point (<paramref name="Point"/>, the Offset down point) to the driver itself; Pivot is then ignored.
/// </summary>
internal readonly record struct SnapRollStart(int Epoch, int Pivot, Vector3 Axis, float Angle, float Seconds, SnapRollDirection Direction = SnapRollDirection.ForwardBack, bool Absolute = false, Vector3? Point = null);

/// <summary>What one <see cref="SnapRoller.Step"/> did.</summary>
internal enum SnapRollEvent
{
    /// <summary>Nothing to hand over or report.</summary>
    None,
    /// <summary>A queued roll began: write <see cref="SnapRollStart"/> to the driver.</summary>
    Started,
    /// <summary>The next queued roll's pivot or axis could not be read: it and the rest of the queue are dropped.</summary>
    Refused,
    /// <summary>Queued presses joined the running roll: write <see cref="SnapRollStart"/> (same epoch, pivot and axis, the new TOTAL angle and seconds) to the driver again.</summary>
    Joined,
    /// <summary>The driver's ack did not complete in time: everything is dropped (the caller writes StopTurn).</summary>
    GaveUp
}

/// <summary>
/// Snap Roll. Each press turns the driver's offset by 45 or 90 degrees about one of the user's own axes (right, back or up, by the press's <see cref="SnapRollDirection"/>), through a pivot (headset, a controller or a tracker); the DRIVER eases the turn on its own clock, so
/// it stays smooth when the app stalls. Presses queue (<see cref="MaxQueued"/> waiting behind the running one) and run one after another, except that a press that waits behind a running smooth roll JOINS it (see <see cref="Step"/>: one motion to the total, no stop); each reads its axis and pivot only when it starts. A roll is
/// Running until the driver's ack says it applied the whole angle, then Settling for <see cref="SettlePoses"/> fresh headset publishes (so the next roll's axis is read from a head pose that already contains
/// this roll), then the next one starts. An ack that is still incomplete <see cref="GiveUpMs"/> after the planned end gives up. Costs nothing while idle.
/// </summary>
internal sealed class SnapRoller
{
    /// <summary>Rolls that may wait behind the running one; a press with that many waiting is ignored.</summary>
    public const int MaxQueued = 16;
    /// <summary>A joined roll's total time (the driver's block takes 600 s at most) and total angle (100 turns) stay within these.</summary>
    public const float MaxJoinSeconds = 600, MaxJoinAngle = 100 * 2 * MathF.PI;
    /// <summary>The head tilted sideways: below this horizontal share of the head's right vector the roll axis comes from the head's facing instead.</summary>
    public const float MinRightShare = .2f;
    /// <summary>Fresh headset publishes to wait after a roll's ack before the next roll reads its axis.</summary>
    public const int SettlePoses = 3;
    /// <summary>The ack of a roll that is not complete this long after its planned end gives up.</summary>
    public const int GiveUpMs = 1000;
    /// <summary>The ack's angle matches the roll's when it is within this many radians.</summary>
    public const float AckToleranceRad = 1e-4f;

    private enum Phase { Idle, Running, Settling }

    private readonly Queue<(float Radians, SnapRollDirection Direction, long ReadyAt, bool Absolute)> queue = new();
    private Phase phase;
    private long clock;
    private int epoch;
    private float angle;
    private long startMs, plannedMs;
    private float lastAckAngle;
    private SnapRollStart run; // what the running roll was written as (after a join: with the totals)
    private bool joined; // the running roll was joined: its ack only completes at the planned time
    private int settleBase;

    /// <summary>Epochs are never 0 and the counter starts from a seed (the clock at app start), so a new run does not reuse the last run's epochs the driver may still remember.</summary>
    public SnapRoller(int seed) => epoch = (seed & 0x3FFFFFFF) | 1;

    /// <summary>The epoch of the roll that runs now, or of the last one that ran.</summary>
    public int Epoch => epoch;
    /// <summary>A roll is running (waiting for the ack or settling) or presses are waiting (also for their delay).</summary>
    public bool Busy => phase != Phase.Idle || queue.Count > 0;
    /// <summary>Nothing runs and the first press waits for its delay (its ready-at time has not come yet): no roll has begun, nothing was written to the driver.</summary>
    public bool Waiting => phase == Phase.Idle && queue.Count > 0 && queue.Peek().ReadyAt > clock;
    /// <summary>Nothing runs and the first press is due at <paramref name="now"/> (its ready-at time is reached; a press without delay is always due): it would start now if the driver could take it.</summary>
    public bool Due(long now) => phase == Phase.Idle && queue.Count > 0 && queue.Peek().ReadyAt <= now;
    /// <summary>The block was written and its ack is awaited.</summary>
    public bool Running => phase == Phase.Running;
    /// <summary>The roll is acked and the next one waits for fresh headset poses.</summary>
    public bool Settling => phase == Phase.Settling;
    public int Queued => queue.Count;
    /// <summary>The running roll's total angle (radians).</summary>
    public float Angle => angle;
    /// <summary>The direction of the roll that is being started: valid while the <c>begin</c> callback of <see cref="Step"/> runs (a queued press keeps the direction it was pressed with).</summary>
    public SnapRollDirection BeginDirection { get; private set; }
    /// <summary>Whether the roll that is being started was pressed with Absolute on: valid while the <c>begin</c> callback of <see cref="Step"/> runs (a queued press keeps it like its direction).</summary>
    public bool BeginAbsolute { get; private set; }

    /// <summary>The next epoch: +1, never 0.</summary>
    public int NextEpoch()
    {
        epoch = epoch >= 0x3FFFFFFF ? 1 : epoch + 1;
        return epoch;
    }

    /// <summary>Roll forward (the head tips down, its up vector goes to the former forward) is a negative turn about the right axis, roll back a positive one.</summary>
    public static float Radians(int degrees, bool forward) => (forward ? -1 : 1) * degrees * MathF.PI / 180f;

    /// <summary>
    /// Queues a roll of <paramref name="radians"/> (negative = "+": forward, to the right, a turn to the right) in <paramref name="direction"/>. False when the queue is full (the press is ignored).
    /// <paramref name="nowMs"/> is the press time and <paramref name="delayMs"/> the delay set at that press (both on the AppClock.Ms clock): the roll may start at nowMs + delayMs at the earliest, never before it is first in the queue and the roller is idle (0 or less = no delay).
    /// <paramref name="absolute"/> is the Absolute switch at that press (kept with the press: see <see cref="BeginAbsolute"/>).
    /// </summary>
    public bool Roll(float radians, SnapRollDirection direction = SnapRollDirection.ForwardBack, long nowMs = 0, int delayMs = 0, bool absolute = false)
    {
        if (queue.Count >= MaxQueued) return false;
        clock = Math.Max(clock, nowMs);
        queue.Enqueue((radians, direction, delayMs > 0 ? nowMs + delayMs : long.MinValue, absolute));
        return true;
    }

    /// <summary>Drops the running roll and everything waiting (the caller writes StopTurn; the driver keeps what it has applied).</summary>
    public void Stop()
    {
        queue.Clear();
        phase = Phase.Idle;
        joined = false;
    }

    /// <summary>
    /// The axis a roll turns about, in the RAW tracking frame: the user's own right direction (<paramref name="right"/>, +X of the raw head) with its part along <paramref name="up"/> removed and normalized.
    /// It stays horizontal through forward and back rolls, so presses add up the same way even upside down. When the head's right is nearly vertical (horizontal share below <see cref="MinRightShare"/>: the
    /// head is tilted sideways) it is the right-hand horizontal direction of the head's facing (<paramref name="forward"/> made horizontal, then forward x up). Null when that is degenerate too.
    /// </summary>
    public static Vector3? Axis(Vector3 right, Vector3 forward, Vector3 up)
    {
        float length = right.Length();
        if (!float.IsFinite(length) || length < 1e-6f || !float.IsFinite(up.LengthSquared()) || up.LengthSquared() < 1e-6f) return null;
        up = Vector3.Normalize(up);
        Vector3 flat = right - up * Vector3.Dot(right, up);
        if (flat.Length() / length < MinRightShare)
        {
            Vector3 level = forward - up * Vector3.Dot(forward, up);
            flat = Vector3.Cross(level, up);
            if (!float.IsFinite(flat.Length()) || flat.Length() < 1e-4f) return null;
        }
        return Vector3.Normalize(flat);
    }

    private const float SidewaysBlendLow = 0.15f, SidewaysBlendHigh = 0.3f;

    /// <summary>
    /// The axis of a roll in <paramref name="direction"/>, in the RAW tracking frame. Forward / back: <see cref="Axis(Vector3, Vector3, Vector3)"/>. Sideways: the head's back direction (minus <paramref name="forward"/>)
    /// made horizontal against <paramref name="up"/>; when the head looks nearly straight up or down (horizontal share of forward below <see cref="MinRightShare"/>) it is right made horizontal x up (blended smoothly between a horizontal share of 0.15 and 0.3, so a rolled head has no jump). Turn: <paramref name="up"/>.
    /// With these axes "+" is always a negative angle. Null when the inputs are degenerate.
    /// </summary>
    public static Vector3? Axis(SnapRollDirection direction, Vector3 right, Vector3 forward, Vector3 up)
    {
        if (direction == SnapRollDirection.ForwardBack) return Axis(right, forward, up);
        if (!float.IsFinite(up.LengthSquared()) || up.LengthSquared() < 1e-6f) return null;
        up = Vector3.Normalize(up);
        if (direction == SnapRollDirection.Turn) return up;
        float length = forward.Length();
        Vector3? back = null;
        float share = 0;
        if (float.IsFinite(length) && length > 1e-6f)
        {
            Vector3 level = forward - up * Vector3.Dot(forward, up);
            share = level.Length() / length;
            if (float.IsFinite(share) && level.Length() > 1e-6f) back = Vector3.Normalize(-level);
        }
        Vector3? side = null;
        float rightLength = right.Length();
        if (float.IsFinite(rightLength) && rightLength > 1e-6f)
        {
            Vector3 flat = Vector3.Cross(right - up * Vector3.Dot(right, up), up);
            if (float.IsFinite(flat.Length()) && flat.Length() >= 1e-4f) side = Vector3.Normalize(flat);
        }
        // Between SidewaysBlendLow and SidewaysBlendHigh the two candidates are blended, so a head that is also rolled about its facing has no jump of heading at the switch.
        float t = Math.Clamp((share - SidewaysBlendLow) / (SidewaysBlendHigh - SidewaysBlendLow), 0f, 1f);
        float w = t * t * (3 - 2 * t);
        if (back is not { } a) return side;
        if (side is not { } b || w >= 1) return a;
        if (w <= 0) return b;
        Vector3 mix = a * w + b * (1 - w);
        return mix.Length() < 1e-3f ? a : Vector3.Normalize(mix);
    }

    /// <summary>
    /// One tick. <paramref name="publishes"/> counts the driver's headset publishes (any monotonic counter of them; only differences matter), <paramref name="ackRead"/> says the ack below came from a consistent
    /// read. <paramref name="begin"/> gives the pivot (device index + 1, 0 = headset) and raw-frame axis of the next roll as they are now (null = cannot be read: that roll and the queue are dropped,
    /// <see cref="SnapRollEvent.Refused"/>). <paramref name="rollMs"/> 0 or less = instant. A queued roll starts in the same call that finishes the settle before it, but not before its ready-at time (the press time + the delay set at that press, see <see cref="Roll"/>; <paramref name="now"/> is on the same clock): until then the step returns None and <see cref="Waiting"/> is true.
    /// </summary>
    public SnapRollEvent Step(long now, int publishes, bool ackRead, int ackEpoch, float ackAngle, int rollMs, Func<(int Pivot, Vector3 Axis)?> begin, out SnapRollStart start, bool canJoin = false)
    {
        start = default;
        clock = now;
        if (phase == Phase.Running)
        {
            if (canJoin && TryJoin(rollMs, out start)) return SnapRollEvent.Joined;
            // A joined roll may pass its total angle on the way (an opposite press): it only counts as complete at its planned time.
            if (ackRead && ackEpoch == epoch && MathF.Abs(ackAngle - angle) <= AckToleranceRad && (!joined || now - startMs >= plannedMs))
            {
                phase = Phase.Settling;
                settleBase = publishes;
            }
            else if (ackRead && ackEpoch == epoch && MathF.Abs(ackAngle - lastAckAngle) > AckToleranceRad)
            {
                // The driver stretches a roll over a pose gap or a pivot that dropped out: while its ack still moves, the give-up time moves with it.
                lastAckAngle = ackAngle;
                plannedMs = Math.Max(plannedMs, now - startMs);
                return SnapRollEvent.None;
            }
            else if (now - startMs > plannedMs + GiveUpMs)
            {
                Stop();
                return SnapRollEvent.GaveUp;
            }
            else return SnapRollEvent.None;
        }
        if (phase == Phase.Settling)
        {
            if (unchecked(publishes - settleBase) < SettlePoses) return SnapRollEvent.None;
            phase = Phase.Idle;
        }
        if (queue.Count == 0 || queue.Peek().ReadyAt > now) return SnapRollEvent.None; // a press still waits for its delay: nothing is begun or written
        var (radians, direction, _, absolute) = queue.Dequeue();
        BeginDirection = direction;
        BeginAbsolute = absolute;
        if (begin() is not { } pivotAxis)
        {
            Stop();
            return SnapRollEvent.Refused;
        }
        float seconds = rollMs <= 0 ? 0 : rollMs / 1000f;
        angle = radians;
        NextEpoch();
        lastAckAngle = 0;
        (startMs, plannedMs, phase) = (now, (long)(seconds * 1000), Phase.Running);
        joined = false;
        start = run = new SnapRollStart(epoch, pivotAxis.Pivot, pivotAxis.Axis, radians, seconds, direction, absolute);
        return SnapRollEvent.Started;
    }

    /// <summary>
    /// The waiting presses at the head of the queue that may join the running roll, whatever their own delay (it is only for a roll that starts from standstill): same direction and Absolute state, a smooth roll (this press's
    /// <paramref name="rollMs"/> and the running roll's seconds above 0), total time within <see cref="MaxJoinSeconds"/>, total angle within <see cref="MaxJoinAngle"/>. Each adds its angle and its roll time to the totals. Only the head may join:
    /// the first that cannot ends it, nothing behind it passes. The running roll keeps its epoch, pivot, axis and start; the caller writes <paramref name="start"/> (the totals).
    /// </summary>
    private bool TryJoin(int rollMs, out SnapRollStart start)
    {
        start = default;
        if (rollMs <= 0 || run.Seconds <= 0) return false;
        float totalAngle = angle, totalSeconds = run.Seconds;
        long planned = plannedMs;
        bool any = false;
        while (queue.Count > 0)
        {
            var (radians, direction, _, absolute) = queue.Peek();
            float nextAngle = totalAngle + radians, nextSeconds = totalSeconds + rollMs / 1000f;
            if (direction != run.Direction || absolute != run.Absolute || !(nextSeconds <= MaxJoinSeconds) || !(MathF.Abs(nextAngle) <= MaxJoinAngle)) break;
            queue.Dequeue();
            (totalAngle, totalSeconds, planned, any) = (nextAngle, nextSeconds, planned + rollMs, true);
        }
        if (!any) return false;
        angle = totalAngle;
        plannedMs = planned;
        joined = true;
        start = run = run with { Angle = totalAngle, Seconds = totalSeconds };
        return true;
    }
}
