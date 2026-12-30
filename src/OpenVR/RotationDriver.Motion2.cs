// RotationDriver, second part: the Freeze block (offset 840) and the Swing block (offset 888) of the pose channel, both in the 984-byte view (docs/Freeze-Swing-Design.md 2.1, 2.2).
using System.IO.MemoryMappedFiles;
using System.Numerics;

internal sealed partial class RotationDriver
{
    /// <summary>The driver can take the head's walking off the offset (the freeze block, Freeze). The version word decides: a mapping is rounded up to a page, so the 984-byte view also opens on an older 840-byte driver.</summary>
    public bool SupportsFreeze => view is not null && viewSize >= Motion2Size && view.ReadInt32(FreezeOffset) >= 1;

    /// <summary>The driver can also hold devices in place, their height only with the height flag (freeze version 3, Freeze trackers).</summary>
    public bool SupportsFreezeDevices => SupportsFreeze && view!.ReadInt32(FreezeOffset) >= 3;

    /// <summary>The driver can swing the tracked space (the swing block, Swing). Decided by the version word, like <see cref="SupportsFreeze"/>.</summary>
    public bool SupportsSwing => view is not null && viewSize >= Motion2Size && view.ReadInt32(SwingOffset) >= 1;

    /// <summary>
    /// Writes the freeze block: a changed non-zero <paramref name="epoch"/> makes the driver count from the head's pose now; <paramref name="height"/> pins the height too, else the movement along <paramref name="up"/>
    /// (the play space's up in the raw tracking frame, made a unit vector) passes through. <paramref name="devices"/>: bit n = hold device n's position (bit 0, the headset, is dropped; all of them without <see cref="SupportsFreezeDevices"/>).
    /// False: nothing was written (no freeze block, epoch 0, or no usable axis). It never writes the command (<see cref="KeepDriverOffset"/> does).
    /// </summary>
    internal bool SetFreeze(int epoch, bool height, Vector3 up, ulong devices = 0)
    {
        float length = up.Length();
        if (!SupportsFreeze || epoch == 0 || !float.IsFinite(length) || length < .5f) return false;
        devices = SupportsFreezeDevices ? devices & ~1UL : 0;
        WriteFreeze(epoch, unchecked((int)(uint)devices) | (height ? 1 : 0), unchecked((int)(uint)(devices >> 32)), up / length);
        return true;
    }

    /// <summary>Freeze off: epoch 0 (the driver keeps the offset where it is, so nothing jumps). Idempotent; writes nothing without <see cref="SupportsFreeze"/>.</summary>
    internal void StopFreeze()
    {
        if (SupportsFreeze) WriteFreeze(0, 0, 0, Vector3.Zero);
    }

    private void WriteFreeze(int epoch, int flags, int devicesHigh, Vector3 up)
    {
        int seq = view!.ReadInt32(FreezeOffset + 4) & ~1;
        view.Write(FreezeOffset + 4, seq + 1);
        Thread.MemoryBarrier();
        view.Write(FreezeOffset + 8, epoch);
        view.Write(FreezeOffset + 12, flags);
        view.Write(FreezeOffset + 16, up.X); view.Write(FreezeOffset + 20, up.Y); view.Write(FreezeOffset + 24, up.Z);
        view.Write(FreezeOffset + 44, devicesHigh);
        Thread.MemoryBarrier();
        view.Write(FreezeOffset + 4, seq + 2);
    }

    private (int AckEpoch, Vector3 Shift) lastFreeze;

    /// <summary>
    /// The epoch the driver counts for and the head movement it has taken off the offset so far (raw frame, metres; it stays after Freeze off, until a Reset), from the same copy as the offset (inside the pose seqlock).
    /// (0, zero) without <see cref="SupportsFreeze"/>; with no consistent copy the last good one.
    /// </summary>
    internal (int AckEpoch, Vector3 Shift) ReadFreeze()
    {
        if (!SupportsFreeze) return (0, default);
        for (int attempt = 0; attempt < 4; attempt++)
        {
            int sequence = view!.ReadInt32(60);
            if (sequence == 0) return (0, default);
            if ((sequence & 1) != 0) { Thread.SpinWait(100); continue; }
            Thread.MemoryBarrier();
            int epoch = view.ReadInt32(FreezeOffset + 28);
            Vector3 shift = new(view.ReadSingle(FreezeOffset + 32), view.ReadSingle(FreezeOffset + 36), view.ReadSingle(FreezeOffset + 40));
            Thread.MemoryBarrier();
            if (sequence != view.ReadInt32(60)) continue;
            if (!(MathF.Abs(shift.X) <= MaxTurnPoint && MathF.Abs(shift.Y) <= MaxTurnPoint && MathF.Abs(shift.Z) <= MaxTurnPoint)) break; // NaN fails this too
            return lastFreeze = (epoch, shift);
        }
        return lastFreeze;
    }

    /// <summary>
    /// The pose offset with Freeze's share put back (translation + rotate(rotation, shift)), both from the same driver publish: what the offset would be had the driver taken no walking off. For the tests of
    /// "is the play space still" and of the floor, where walking while frozen must not count. The same as <see cref="ReadOffset()"/> without <see cref="SupportsFreeze"/>.
    /// </summary>
    internal (Vector3 Translation, Quaternion Rotation) ReadUnfrozenOffset()
    {
        if (!SupportsFreeze) return ReadOffset();
        (Vector3 Translation, Quaternion Rotation) offset = default;
        Vector3 shift = default;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            int sequence = PoseSequence;
            offset = ReadOffset();
            shift = ReadFreeze().Shift;
            if (sequence == PoseSequence) break;
        }
        return (offset.Translation + Vector3.Transform(shift, offset.Rotation), offset.Rotation);
    }

    /// <summary>
    /// Every field of the swing block the app writes. <see cref="Epoch"/>: 0 = off, a new non-zero value = a new swing at angle 0, speed 0, with <see cref="Point"/> (the pivot, raw frame, metres) and <see cref="Axis"/>
    /// (raw, a positive angle moves the user forward) latched then. <see cref="Settle"/> = eased back to the low point (wins over <see cref="Pause"/>); <see cref="Omega2"/> = g / L (1/s^2); <see cref="Drag"/> (1/s) is always on;
    /// <see cref="Brake"/> (1/s) and <see cref="BrakeFriction"/> (rad/s^2) are the foot brake, full at the low point and gone from <see cref="BrakeZone"/> (rad) on; a changed <see cref="PushCount"/> pushes by
    /// <see cref="PushRate"/> (rad/s) each; a changed <see cref="HomeCount"/> puts the swing back at its low point at once.
    /// </summary>
    internal readonly record struct SwingBlock(int Epoch, bool Settle, bool Pause, Vector3 Point, Vector3 Axis, float Omega2, float Drag, float Brake, float BrakeFriction, float BrakeZone, int PushCount, float PushRate, int HomeCount);

    /// <summary>The driver's ranges for the swing block (it ignores a block with a value outside them); the point's limit is <see cref="MaxTurnPoint"/>.</summary>
    internal const float MinSwingOmega2 = .01f, MaxSwingOmega2 = 1000, MaxSwingDamping = 50, MaxSwingFriction = 200, MinSwingZone = .01f, MaxSwingZone = 3.15f, MaxSwingPushRate = 50;

    /// <summary>
    /// Writes the swing block between an odd and the next even sequence; values are clamped to the driver's ranges. False: nothing was written (no swing block, epoch 0, a value that is not finite, a point too far out or no
    /// usable axis). It never writes the command: a new epoch over command 0 or a hold does not swing, so the caller writes command 2 first.
    /// </summary>
    internal bool SetSwing(SwingBlock block)
    {
        if (!SupportsSwing || block.Epoch == 0) return false;
        float axisLength = block.Axis.Length();
        var point = block.Point;
        if (!float.IsFinite(axisLength) || axisLength < .5f) return false;
        if (!(MathF.Abs(point.X) <= MaxTurnPoint && MathF.Abs(point.Y) <= MaxTurnPoint && MathF.Abs(point.Z) <= MaxTurnPoint)) return false; // NaN fails this too
        if (!float.IsFinite(block.Omega2) || !float.IsFinite(block.Drag) || !float.IsFinite(block.Brake) || !float.IsFinite(block.BrakeFriction) || !float.IsFinite(block.BrakeZone) || !float.IsFinite(block.PushRate)) return false;
        WriteSwing(block with
        {
            Axis = block.Axis / axisLength,
            Omega2 = Math.Clamp(block.Omega2, MinSwingOmega2, MaxSwingOmega2),
            Drag = Math.Clamp(block.Drag, 0, MaxSwingDamping),
            Brake = Math.Clamp(block.Brake, 0, MaxSwingDamping),
            BrakeFriction = Math.Clamp(block.BrakeFriction, 0, MaxSwingFriction),
            BrakeZone = Math.Clamp(block.BrakeZone, MinSwingZone, MaxSwingZone),
            PushRate = Math.Clamp(block.PushRate, 0, MaxSwingPushRate)
        });
        return true;
    }

    /// <summary>Swing off: epoch 0 and zeros (the driver puts the offset back to the swing's low point in that pose). Idempotent; writes nothing without <see cref="SupportsSwing"/>.</summary>
    internal void StopSwing()
    {
        if (SupportsSwing) WriteSwing(default);
    }

    private void WriteSwing(SwingBlock block)
    {
        int seq = view!.ReadInt32(SwingOffset + 4) & ~1;
        view.Write(SwingOffset + 4, seq + 1);
        Thread.MemoryBarrier();
        view.Write(SwingOffset + 8, block.Epoch);
        view.Write(SwingOffset + 12, (block.Settle ? 1 : 0) | (block.Pause ? 2 : 0));
        view.Write(SwingOffset + 16, block.Point.X); view.Write(SwingOffset + 20, block.Point.Y); view.Write(SwingOffset + 24, block.Point.Z);
        view.Write(SwingOffset + 28, block.Axis.X); view.Write(SwingOffset + 32, block.Axis.Y); view.Write(SwingOffset + 36, block.Axis.Z);
        view.Write(SwingOffset + 40, block.Omega2);
        view.Write(SwingOffset + 44, block.Drag);
        view.Write(SwingOffset + 48, block.Brake);
        view.Write(SwingOffset + 52, block.BrakeFriction);
        view.Write(SwingOffset + 56, block.BrakeZone);
        view.Write(SwingOffset + 60, block.PushCount);
        view.Write(SwingOffset + 64, block.PushRate);
        view.Write(SwingOffset + 68, block.HomeCount);
        Thread.MemoryBarrier();
        view.Write(SwingOffset + 4, seq + 2);
    }

    private (int AckEpoch, int State, float Angle, float Rate) lastSwing;

    /// <summary>What <see cref="ReadSwing"/> believes: the driver clamps the rate to <see cref="SwingMotion.MaxRate"/> (1 more for rounding), and an angle (rad) beyond the limit is no swing.</summary>
    private const float MaxReadSwingRate = (float)SwingMotion.MaxRate + 1, MaxReadSwingAngle = 1000000;

    /// <summary>
    /// The epoch the driver swings for, its state (0 off, 1 swinging, 2 settling, 3 at rest after settle, 4 paused), the angle (rad, continuous) and its rate (rad/s), from the same copy as the offset (inside the
    /// pose seqlock). All zero without <see cref="SupportsSwing"/>; with no consistent copy the last good one.
    /// </summary>
    internal (int AckEpoch, int State, float Angle, float Rate) ReadSwing()
    {
        if (!SupportsSwing) return default;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            int sequence = view!.ReadInt32(60);
            if (sequence == 0) return default;
            if ((sequence & 1) != 0) { Thread.SpinWait(100); continue; }
            Thread.MemoryBarrier();
            var read = (view.ReadInt32(SwingOffset + 72), view.ReadInt32(SwingOffset + 76), view.ReadSingle(SwingOffset + 80), view.ReadSingle(SwingOffset + 84));
            Thread.MemoryBarrier();
            if (sequence != view.ReadInt32(60)) continue;
            if (!(read.Item2 is >= 0 and <= 4 && MathF.Abs(read.Item3) <= MaxReadSwingAngle && MathF.Abs(read.Item4) <= MaxReadSwingRate)) break; // NaN fails this too
            return lastSwing = read;
        }
        return lastSwing;
    }
}
