// Self-tests: SmoothResetRig's model of the driver's Freeze block (Driver.cpp readFreeze / stepFreeze, offset 840, freezeVersion 3; held devices move no offset, so they are not modelled): the head's raw movement is taken off the offset, before everything else.
using System.Numerics;

internal static partial class Program
{
    private sealed partial class SmoothResetRig
    {
        // The last valid block (epoch 0 = off), the sequence a dead app left behind, the epoch being counted and the raw head at the last pose.
        private (int Epoch, int Flags, Vector3 Up) freezeNow;
        private int freezeSeqAtDeath, freezeEpochSeen;
        private Vector3 freezeRaw;
        /// <summary>The head movement the model has taken off the offset so far (raw frame); what it publishes at 872.</summary>
        public Vector3 FreezeShift { get; private set; }

        private void ReadFreezeBlock()
        {
            var view = Channel!.View;
            if (BandAppDead)
            {
                (freezeNow, freezeSeqAtDeath) = (default, view.ReadInt32(844));
                return;
            }
            int sequence = view.ReadInt32(844);
            if (sequence == 0 || (sequence & 1) != 0 || sequence == freezeSeqAtDeath) return;
            int epoch = view.ReadInt32(848), flags = view.ReadInt32(852);
            var up = new Vector3(view.ReadSingle(856), view.ReadSingle(860), view.ReadSingle(864));
            if (epoch == 0)
            {
                freezeNow.Epoch = 0;
                return;
            }
            float length = up.Length();
            if (length >= .5f && length <= 1.5f) freezeNow = (epoch, flags, up / length); // NaN fails this too
        }

        private void StepFreezeCurrent(int command)
        {
            if (Channel!.View.Capacity < 984) return;
            ReadFreezeBlock();
            bool cleared = command == 0 || BandAppDead, excluded = bandNow.Epoch != 0 || swingEpochOn;
            if (cleared) FreezeShift = default;
            if (freezeNow.Epoch == 0)
            {
                freezeEpochSeen = 0;
                return;
            }
            if (!HeadTracked) return;
            var moved = RawHead - freezeRaw;
            freezeRaw = RawHead;
            bool start = freezeNow.Epoch != freezeEpochSeen; // a new epoch: count from this pose, no shift in it
            freezeEpochSeen = freezeNow.Epoch;
            if (cleared || excluded || start) return;
            if ((freezeNow.Flags & 1) == 0) moved -= freezeNow.Up * Vector3.Dot(freezeNow.Up, moved);
            Translation -= Vector3.Transform(moved, Rotation);
            bandBeforeHoldT -= Vector3.Transform(moved, bandBeforeHoldR);
            glidePivot += moved;
            FreezeShift += moved;
        }

        /// <summary>The ack and the shift go out inside the pose counter's pair.</summary>
        private void PublishFreeze()
        {
            var view = Channel!.View;
            if (view.Capacity < 984) return;
            view.Write(868, freezeEpochSeen);
            view.Write(872, FreezeShift.X); view.Write(876, FreezeShift.Y); view.Write(880, FreezeShift.Z);
        }
    }
}
