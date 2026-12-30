// Self-tests: SmoothResetRig's model of the driver's Swing block (Driver.cpp readSwing / stopSwing / stepSwing, offset 888, swingVersion 1). The law itself is Swing.cs's SwingMotion; here are the epochs and the offset.
using System.Numerics;

internal static partial class Program
{
    private sealed partial class SmoothResetRig
    {
        // The last valid block (epoch 0 = off), what a dead app left behind, the epoch running, the block that yielded to a hand-over, and the offset at angle 0 and as last written.
        private (int Epoch, int Flags, int Pushes, int Homes, Vector3 Point, Vector3 Axis, SwingForces Forces) swingNow;
        private int swingSeqAtDeath, swingEpochSeen, swingYieldEpoch, swingPushSeen, swingHomeSeen;
        private bool swingWrites, swingEpochOn;
        private Vector3 swingStartT, swingWrittenT, swingPoint, swingAxis;
        private Quaternion swingStartR = Quaternion.Identity, swingWrittenR = Quaternion.Identity;
        public readonly SwingMotion Swung = new();

        /// <summary>readSwing and stopSwing: before Freeze and everything else.</summary>
        private void ReadSwingBlock(int command)
        {
            var view = Channel!.View;
            if (view.Capacity < 984) return;
            if (BandAppDead)
            {
                ClearSwingModel();
                (swingNow, swingSeqAtDeath, swingYieldEpoch) = (default, view.ReadInt32(892), 0);
            }
            else
            {
                int sequence = view.ReadInt32(892);
                if (sequence != 0 && (sequence & 1) == 0 && sequence != swingSeqAtDeath)
                {
                    int epoch = view.ReadInt32(896);
                    var point = new Vector3(view.ReadSingle(904), view.ReadSingle(908), view.ReadSingle(912));
                    var axis = new Vector3(view.ReadSingle(916), view.ReadSingle(920), view.ReadSingle(924));
                    float omega2 = view.ReadSingle(928), drag = view.ReadSingle(932), brake = view.ReadSingle(936), friction = view.ReadSingle(940), zone = view.ReadSingle(944), pushRate = view.ReadSingle(952);
                    float length = axis.Length();
                    bool valid = omega2 is >= .01f and <= 1000 && drag is >= 0 and <= 50 && brake is >= 0 and <= 50 && friction is >= 0 and <= 200 && zone is >= .01f and <= 3.15f && pushRate is >= 0 and <= 50 &&
                        MathF.Abs(point.X) <= 100000 && MathF.Abs(point.Y) <= 100000 && MathF.Abs(point.Z) <= 100000 && length is >= .5f and <= 1.5f;
                    if (epoch == 0) swingNow.Epoch = 0;
                    else if (valid) swingNow = (epoch, view.ReadInt32(900), view.ReadInt32(948), view.ReadInt32(956), point, axis / length, new(omega2, drag, brake, friction, zone, pushRate));
                }
            }
            swingEpochOn = swingNow.Epoch != 0 || swingEpochSeen != 0;
            // A swing whose epoch is over goes home: every stop ends level at the low point.
            if (swingEpochSeen == 0 || swingNow.Epoch == swingEpochSeen) return;
            if (swingWrites && command != 0)
            {
                SwingRebase();
                (Translation, Rotation) = (swingStartT, swingStartR);
            }
            ClearSwingModel();
        }

        private void ClearSwingModel()
        {
            Swung.Off();
            (swingStartT, swingStartR, swingWrittenT, swingWrittenR) = (Vector3.Zero, Quaternion.Identity, Vector3.Zero, Quaternion.Identity);
            (swingEpochSeen, swingWrites) = (0, false);
        }

        private static (Vector3 T, Quaternion R) SwingTurned(Vector3 translation, Quaternion rotation, Vector3 axis, double angle, Vector3 point)
        {
            var turn = Quaternion.CreateFromAxisAngle(axis, (float)angle);
            return (Vector3.Transform(point - Vector3.Transform(point, turn), rotation) + translation, Quaternion.Normalize(rotation * turn));
        }

        private void SwingRebase()
        {
            if (Translation == swingWrittenT && Rotation == swingWrittenR) return;
            (swingStartT, swingStartR) = SwingTurned(Translation, Rotation, swingAxis, -Swung.Angle, swingPoint);
            (swingWrittenT, swingWrittenR) = (Translation, Rotation);
        }

        /// <summary>A SET is the new low point.</summary>
        private void SwingModelSet()
        {
            Swung.Recentre();
            (swingStartT, swingStartR, swingWrittenT, swingWrittenR) = (Translation, Rotation, Translation, Rotation);
        }

        private void SwingHandOver() => (swingYieldEpoch, swingWrites) = (swingNow.Epoch, false);

        /// <summary>stepSwing: where the band steps.</summary>
        private void StepSwingCurrent(double t, int command)
        {
            if (Channel!.View.Capacity < 984) return;
            if (swingNow.Epoch != swingYieldEpoch) swingYieldEpoch = 0;
            if (swingNow.Epoch == 0) return;
            bool cleared = command == 0, held = command >= 16;
            if (held) swingWrites = false;
            if (swingWrites && !cleared) SwingRebase();
            if (swingNow.Epoch != swingEpochSeen)
            {
                Swung.Home();
                (swingEpochSeen, swingPoint, swingAxis) = (swingNow.Epoch, swingNow.Point, swingNow.Axis);
                (swingStartT, swingStartR) = cleared ? (Vector3.Zero, Quaternion.Identity) : (Translation, Rotation);
                (swingWrittenT, swingWrittenR) = (swingStartT, swingStartR);
                (swingPushSeen, swingHomeSeen) = (swingNow.Pushes, swingNow.Homes); // the first counts are only the base
                swingWrites = !held && swingNow.Epoch != swingYieldEpoch;
            }
            uint pushes = unchecked((uint)swingNow.Pushes - (uint)swingPushSeen);
            swingPushSeen = swingNow.Pushes;
            bool home = swingNow.Homes != swingHomeSeen;
            swingHomeSeen = swingNow.Homes;
            bool settle = (swingNow.Flags & 1) != 0, pause = !settle && (swingNow.Flags & 2) != 0;
            if (!swingWrites)
            {
                Swung.Off();
                return;
            }
            if (cleared)
            {
                Swung.Cleared(settle, pause);
                (swingStartT, swingStartR, swingWrittenT, swingWrittenR) = (Vector3.Zero, Quaternion.Identity, Vector3.Zero, Quaternion.Identity);
                return;
            }
            if (home)
            {
                Swung.Home();
                (Translation, Rotation) = (swingStartT, swingStartR);
                (swingWrittenT, swingWrittenR) = (Translation, Rotation);
            }
            if (!Swung.Step(t, HeadTracked, swingNow.Forces, pushes, settle, pause)) return;
            (Translation, Rotation) = Swung.State == 3 ? (swingStartT, swingStartR) : SwingTurned(swingStartT, swingStartR, swingAxis, Swung.Angle, swingPoint);
            (swingWrittenT, swingWrittenR) = (Translation, Rotation);
        }

        /// <summary>The ack, state, angle and rate go out inside the pose counter's pair.</summary>
        private void PublishSwing()
        {
            var view = Channel!.View;
            if (view.Capacity < 984) return;
            view.Write(960, swingEpochSeen);
            view.Write(964, Swung.State);
            view.Write(968, (float)Swung.Angle); view.Write(972, (float)Swung.Rate);
        }
    }
}
