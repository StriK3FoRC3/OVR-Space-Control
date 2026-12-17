// Self-tests: SmoothResetRig's model of the driver's Rubber Band block (Driver.cpp readBand / captureBandRelease / stepBand, channel 840 bytes, bandVersion 3: the turn damping at 812, the flags bit 2 "the turn stays", bit 3 "free turn", bit 4 "paused"): the block read with its validity rules and the dead app's forgetting, the hold stand-in (HoldMove; the floor under a drag is in the band step's hold branch, as in the driver), the release capture, the band step (RubberBand.Transition, the floor without bounce, the rest, the pause), the hand-over capture and the yield (BandHandOver, bandYieldEpoch), ack and state (0 off, 1 held, 2 returning, 3 at rest, 4 paused) published with the offset.
using System.Numerics;

internal static partial class Program
{
    private sealed partial class SmoothResetRig
    {
        /// <summary>A double vector for the band's own maths (the position error, its velocity, the rotation vector and its rate).</summary>
        private readonly record struct BandVec(double X, double Y, double Z)
        {
            public static BandVec operator +(BandVec a, BandVec b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
            public static BandVec operator -(BandVec a, BandVec b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            public static BandVec operator *(BandVec a, double s) => new(a.X * s, a.Y * s, a.Z * s);
            public static BandVec From(Vector3 v) => new(v.X, v.Y, v.Z);
            public Vector3 ToVector3() => new((float)X, (float)Y, (float)Z);
            public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
            public bool Finite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z);
            public static double Dot(BandVec a, BandVec b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
            /// <summary>q v q*, in double.</summary>
            public static BandVec Rotate(Quaternion q, BandVec v)
            {
                var u = new BandVec(q.X, q.Y, q.Z);
                var uv = Cross(u, v);
                var uuv = Cross(u, uv);
                return v + (uv * q.W + uuv) * 2;
            }
            public static BandVec Cross(BandVec a, BandVec b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        }

        private readonly record struct BandParams(int Epoch, int Flags, double Omega, double Damping, double Gravity, double Limit, BandVec Up, double TurnDamping);

        /// <summary>Driver.cpp bandFloorTolerance: the floor arms from this far below the limit, and then the head is put on the limit.</summary>
        private const double BandFloorTolerance = .005;

        // Driver.cpp's readBand: the last valid block. A dead app's block is forgotten (BandAppDead = the heartbeat lapsed): afterwards only a block whose sequence changed is taken.
        private BandParams bandNow;
        private bool bandOn, bandCapture, bandFloorArmed, bandHeldPrev, bandFreeSeen; // bandFreeSeen: the last step ran in free turn mode
        private int bandSeqAtDeath, bandEpochSeen, bandStateNow;
        private int bandYieldEpoch; // the epoch of the block that yielded to a hand-over: bandOn stays false while the block has this epoch (Driver.cpp bandYieldEpoch)
        private double bandLast = -1;
        private Vector3 bandAnchorT, bandWrittenT, bandBeforeHoldT;
        private Quaternion bandAnchorR = Quaternion.Identity, bandWrittenR = Quaternion.Identity, bandBeforeHoldR = Quaternion.Identity;
        private BandVec bandVelocity, bandE, bandERate, bandCaptureSpin;
        private Vector3 holdVelocity, holdSpin;

        /// <summary>The heartbeat lapsed more than 2 s: the driver forgets the band block and clears the offset (like the dead app's command 0), and later takes only a block with a changed sequence.</summary>
        public bool BandAppDead;
        public bool BandIsOn => bandOn;
        public int BandState => bandStateNow;
        public int BandEpochSeenNow => bandEpochSeen;
        public bool BandFloorArmedNow => bandFloorArmed;
        public (Vector3 Translation, Quaternion Rotation) BandAnchorNow => (bandAnchorT, bandAnchorR);
        public int BandBlockEpoch => bandNow.Epoch;
        /// <summary>The epoch the band yielded for at a hand-over (0 = none): the block with this epoch stays off.</summary>
        public int BandYieldEpochNow => bandYieldEpoch;
        /// <summary>How far the seen head is above the raw head along <paramref name="up"/> (the displacement the band's floor limit is about).</summary>
        public float HeadHeight(Vector3 up) => Vector3.Dot(SeenHead - RawHead, up);

        /// <summary>
        /// The stand-in for the driver's hold while the command is 16 or more: moves the offset as a drag with the hand would. The rotation (3D mode, bit 0 of the block's flags) turns the offset about the raw head, then the head moves by
        /// <paramref name="translation"/>; <paramref name="velocity"/> and <paramref name="spin"/> (the seen frame, the pivot is the head) are what the release takes into the band. With the band on and bit 0 clear a hold never rotates and its spin is 0.
        /// </summary>
        public void HoldMove(Vector3 translation, Quaternion rotation, Vector3 velocity = default, Vector3 spin = default)
        {
            bool rotates = !bandOn || (bandNow.Flags & 1) != 0;
            if (rotates)
            {
                var old = Rotation;
                Rotation = Quaternion.Normalize(rotation * old);
                Translation += Vector3.Transform(RawHead, old) - Vector3.Transform(RawHead, Rotation);
            }
            Translation += translation;
            (holdVelocity, holdSpin) = (velocity, rotates ? spin : Vector3.Zero);
        }

        private static BandVec BandAngularStep(Quaternion q)
        {
            if (q.W < 0) q = new Quaternion(-q.X, -q.Y, -q.Z, -q.W);
            double length = Math.Sqrt((double)q.X * q.X + (double)q.Y * q.Y + (double)q.Z * q.Z);
            return length > 1e-12 ? new BandVec(q.X, q.Y, q.Z) * (2 * Math.Atan2(length, q.W) / length) : default;
        }

        private static Quaternion BandFromVector(BandVec v)
        {
            double angle = v.Length;
            if (angle <= 1e-12 || !double.IsFinite(angle)) return Quaternion.Identity;
            var axis = v * (Math.Sin(angle * .5) / angle);
            return new Quaternion((float)axis.X, (float)axis.Y, (float)axis.Z, (float)Math.Cos(angle * .5));
        }

        private void BandClearMotion() => (bandVelocity, bandE, bandERate, bandCapture) = (default, default, default, false);

        /// <summary>readBand: once per pose, the block at 764..803 and 812 (an odd or unchanged-after-death sequence is ignored, epoch 0 means off whatever the floats say, a bad value ignores the whole block).</summary>
        private void ReadBandBlock()
        {
            var view = Channel!.View;
            if (view.Capacity < 840) return;
            if (BandAppDead)
            {
                bandNow = default;
                bandSeqAtDeath = view.ReadInt32(764);
                bandYieldEpoch = 0;
                bandOn = false;
                return;
            }
            int sequence = view.ReadInt32(764);
            if (sequence != 0 && (sequence & 1) == 0 && sequence != bandSeqAtDeath)
            {
                int epoch = view.ReadInt32(768), flags = view.ReadInt32(772);
                float omega = view.ReadSingle(776), damping = view.ReadSingle(780), gravity = view.ReadSingle(784), limit = view.ReadSingle(800), turnDamping = view.ReadSingle(812);
                float[] axis = [view.ReadSingle(788), view.ReadSingle(792), view.ReadSingle(796)];
                if (epoch == 0) bandNow = bandNow with { Epoch = 0 };
                else
                {
                    bool valid = float.IsFinite(omega) && float.IsFinite(damping) && float.IsFinite(gravity) && float.IsFinite(limit) && float.IsFinite(turnDamping) && axis.All(float.IsFinite);
                    valid = valid && omega >= .01f && omega <= 50f && damping >= 0 && damping <= 200 && turnDamping >= 0 && turnDamping <= 200 && gravity >= 0 && gravity <= 200 && MathF.Abs(limit) <= 100000;
                    var up = new BandVec(axis[0], axis[1], axis[2]);
                    double length = valid ? up.Length : 0;
                    bool usable = length >= .5 && length <= 2;
                    if (valid && (gravity > 0 || (flags & 2) != 0) && !usable) valid = false; // the axis is needed for gravity and for the floor
                    if (valid)
                    {
                        var next = new BandParams(epoch, flags, omega, damping, gravity, limit, usable ? up * (1 / length) : default, turnDamping);
                        // the same epoch with another floor limit, axis or floor flag: the floor arms again where the head is
                        if (next.Epoch == bandNow.Epoch && (next.Limit != bandNow.Limit || (next.Flags & 2) != (bandNow.Flags & 2) || next.Up != bandNow.Up)) bandFloorArmed = false;
                        bandNow = next;
                    }
                }
            }
            if (bandNow.Epoch != bandYieldEpoch) bandYieldEpoch = 0; // another epoch (0 too): the yield is over
            bandOn = bandNow.Epoch != 0 && bandNow.Epoch != bandYieldEpoch;
        }

        /// <summary>Driver.cpp bandWorldSpin: the world-frame angular velocity of R = fromVector(e) * ra moving at <paramref name="rate"/> (a 1 ms step); not finite = 0, at most 50 rad/s.</summary>
        private static BandVec BandWorldSpin(BandVec e, BandVec rate, Quaternion ra)
        {
            var r0 = Quaternion.Normalize(BandFromVector(e) * ra);
            var r1 = Quaternion.Normalize(BandFromVector(e + rate * 1e-3) * ra);
            var w = BandAngularStep(Quaternion.Normalize(r1 * Quaternion.Inverse(r0))) * 1e3;
            double speed = w.Length;
            if (!w.Finite || !double.IsFinite(speed)) return default;
            return speed > 50 ? w * (50 / speed) : w;
        }

        /// <summary>Driver.cpp bandAdoptRotation: the rotation <paramref name="cur"/> becomes the anchor's, with the anchor's head point (for the raw head <paramref name="h"/>) kept; returns the anchor's rotation.</summary>
        private Quaternion BandAdoptRotation(Quaternion cur, BandVec h)
        {
            var ra = bandAnchorR;
            if (cur != ra)
            {
                var ha = BandVec.Rotate(ra, h) + BandVec.From(bandAnchorT);
                (bandAnchorR, bandAnchorT) = (cur, (ha - BandVec.Rotate(cur, h)).ToVector3());
                ra = cur;
            }
            return ra;
        }

        /// <summary>
        /// Driver.cpp bandHandOver, called by Capture: while the band returns (state 2, its block anchored) its head velocity joins <paramref name="velocity"/> and its spin <paramref name="spin"/> (the world-frame angular velocity of
        /// R = fromVector(bandE) * anchor from a 1 ms step of bandE / bandERate, not finite = 0, at most 50 rad/s, 0 with the keep-turn flag; the free turn's spin too: bandE is 0 there); a paused band (state 4) hands over nothing; then the band yields in this very pose, whatever its state.
        /// </summary>
        private void BandHandOver(ref Vector3 velocity, ref Vector3 spin, out bool floorOn, out Vector3 floorNormal, out double floorGap)
        {
            (floorOn, floorNormal, floorGap) = (false, Vector3.Zero, 0);
            if (!bandOn) return;
            if ((bandNow.Flags & 2) != 0 && bandFloorArmed && bandNow.Epoch == bandEpochSeen) // the armed floor goes to the carry's floor guard: the gap is what the band step compares
                (floorOn, floorNormal, floorGap) = (true, bandNow.Up.ToVector3(), BandVec.Dot(BandVec.From(SeenHead - RawHead), bandNow.Up) - bandNow.Limit);
            if (bandStateNow == 2 && bandNow.Epoch == bandEpochSeen && bandVelocity.Finite)
            {
                velocity += bandVelocity.ToVector3();
                if ((bandNow.Flags & 4) == 0) spin += BandWorldSpin(bandE, bandERate, bandAnchorR).ToVector3();
            }
            (bandYieldEpoch, bandOn) = (bandNow.Epoch, false);
        }

        /// <summary>The hold's start and release as the driver sees them while the band is on: a hold starts the band's motion over; the first pose below 16 after it captures the hand's motion (a cancel, command 3, keeps none and restores the offset from before the hold).</summary>
        private void BandHoldEdges(int command)
        {
            if (command >= 16)
            {
                if (!bandHeldPrev && bandOn)
                {
                    (bandBeforeHoldT, bandBeforeHoldR) = (Translation, Rotation);
                    (holdVelocity, holdSpin) = (Vector3.Zero, Vector3.Zero);
                    BandClearMotion();
                    bandFreeSeen = false; // a new hold: the band's own motion is over (the floor stays armed)
                    bandHeldPrev = true;
                }
                return;
            }
            if (!bandHeldPrev) return;
            bandHeldPrev = false;
            if (bandOn)
            {
                if (command == 3) bandFloorArmed = false; // a cancel puts the offset from before the hold back: the floor arms again from there. A normal release keeps the floor armed
                (bandVelocity, bandCaptureSpin) = command == 3 ? (default, default) : (BandVec.From(holdVelocity), BandVec.From(holdSpin));
                bandCapture = true;
            }
            if (command == 3) (Translation, Rotation) = (bandBeforeHoldT, bandBeforeHoldR);
        }

        /// <summary>stepBand: one pose's share of the band, after the turn block and before the offset is published (see Driver.cpp for the rules).</summary>
        private void StepBandCurrent(double t, int command)
        {
            if (Channel!.View.Capacity < 840) return;
            if (!bandOn)
            {
                BandClearMotion();
                (bandStateNow, bandLast, bandEpochSeen, bandFloorArmed, bandFreeSeen) = (0, -1, 0, false, false);
                return;
            }
            if (command == 0)
            {
                (bandAnchorT, bandAnchorR, bandWrittenT, bandWrittenR) = (Vector3.Zero, Quaternion.Identity, Vector3.Zero, Quaternion.Identity);
                bandEpochSeen = bandNow.Epoch;
                BandClearMotion();
                (bandLast, bandFloorArmed, bandFreeSeen, bandStateNow) = (-1, false, false, 3);
                return;
            }
            if (bandNow.Epoch != bandEpochSeen)
            {
                (bandAnchorT, bandAnchorR, bandWrittenT, bandWrittenR) = (Translation, Rotation, Translation, Rotation);
                bandEpochSeen = bandNow.Epoch;
                BandClearMotion();
                (bandFloorArmed, bandFreeSeen, bandStateNow) = (false, false, 2);
            }
            if (command >= 16)
            {
                (bandStateNow, bandLast) = (1, t);
                if ((bandNow.Flags & 2) != 0 && HeadTracked) // a drag cannot go through the floor: after the hold's move of this pose the head is lifted back onto the limit (the hold is incremental, so moving up works at once)
                {
                    double heldHeight = BandVec.Dot(BandVec.From(SeenHead - RawHead), bandNow.Up);
                    if (!bandFloorArmed && heldHeight >= bandNow.Limit - BandFloorTolerance) bandFloorArmed = true;
                    if (bandFloorArmed && heldHeight < bandNow.Limit) Translation += (bandNow.Up * (bandNow.Limit - heldHeight)).ToVector3();
                }
                return;
            }
            if ((bandNow.Flags & 16) != 0) // the dashboard is open: stand still in this very pose, keep the anchor, the epoch and the armed floor; the first step after it wakes from speed 0
            {
                if (bandFreeSeen) BandAdoptRotation(Rotation, BandVec.From(RawHead)); // a switch to return mode during the pause must not turn the last free step back
                BandClearMotion();
                (bandLast, bandWrittenT, bandWrittenR, bandFreeSeen, bandStateNow) = (-1, Translation, Rotation, false, 4);
                return;
            }
            if (bandStateNow == 4) bandStateNow = 2; // the pause is over: it pulls again (never straight to "at rest")
            if (!HeadTracked) return;
            double dt = bandLast < 0 ? 0 : Math.Clamp(t - bandLast, 0, .1);
            bool wake = bandLast < 0;
            bandLast = t;
            var h = BandVec.From(RawHead);
            var ra = bandAnchorR;
            var ha = BandVec.Rotate(ra, h) + BandVec.From(bandAnchorT);
            bool keepTurn = (bandNow.Flags & 4) != 0;
            bool freeTurn = !keepTurn && (bandNow.Flags & 8) != 0; // the turn is free: no spring on the rotation, the spin carries on
            bool toFree = freeTurn && !bandFreeSeen && !bandCapture; // from return mode: the spin goes on without a jump
            var carriedSpin = toFree ? BandWorldSpin(bandE, bandERate, ra) : default;
            if (keepTurn || freeTurn || bandFreeSeen)
            {
                // the rotation the offset has now becomes the anchor's, with this pose's anchor head point kept: only the position is pulled back, the turn left is the spin (free) or nothing (keep). Free -> return does it once more, so nothing turns back
                ra = BandAdoptRotation(Rotation, h);
                bandE = default;
                if (toFree) bandERate = carriedSpin;
            }
            bandFreeSeen = freeTurn;
            if (keepTurn) bandCaptureSpin = default;
            var p =BandVec.Rotate(Rotation, h) + BandVec.From(Translation) - ha;
            bool moved = Translation != bandWrittenT || Rotation != bandWrittenR;
            if (bandCapture)
            {
                if (freeTurn) (bandE, bandERate) = (default, bandCaptureSpin); // the release keeps the hold's spin
                else
                {
                    var error = Quaternion.Normalize(Rotation * Quaternion.Inverse(ra));
                    bandE = BandAngularStep(error);
                    if (bandE.Length > Math.PI - .05) bandERate = bandCaptureSpin;
                    else bandERate = (BandAngularStep(Quaternion.Normalize(BandFromVector(bandCaptureSpin * 1e-3) * error)) - bandE) * 1e3;
                }
                double rate = bandERate.Length;
                if (!(rate <= 50)) bandERate = double.IsFinite(rate) ? bandERate * (50 / rate) : default;
                (bandCapture, bandStateNow) = (false, 2);
            }
            else if (wake || moved)
            {
                bandE = BandAngularStep(Quaternion.Normalize(Rotation * Quaternion.Inverse(ra)));
                if (moved) (bandVelocity, bandERate, bandStateNow) = (default, default, 2); // something else moved the offset: start from there
            }
            if (keepTurn) (bandE, bandERate) = (default, default); // the rotation error is zero by the adoption above
            else if (freeTurn) bandE = default; // the spin is all there is (bandERate: left turn in the frame of the offset)
            var up = bandNow.Up;
            bool floorOn = (bandNow.Flags & 2) != 0;
            double omega = bandNow.Omega, omega2 = omega * omega, damping = bandNow.Damping, gravity = bandNow.Gravity, limit = bandNow.Limit;
            if (floorOn && !bandFloorArmed && BandVec.Dot(ha + p - h, up) >= limit - BandFloorTolerance) bandFloorArmed = true;
            BandVec Sag(bool armed) => gravity > 0 && (!floorOn || armed) ? up * (-gravity / omega2) : default;
            int RestKind(BandVec pp, BandVec vv, BandVec ee, BandVec ss, bool armed, double position)
            {
                if (vv.Length >= .002 || ss.Length >= .002 || ee.Length >= .0005) return 0;
                var sag = Sag(armed);
                if ((pp - sag).Length < position) return 1;
                if (floorOn && armed)
                {
                    var side = pp - up * BandVec.Dot(pp, up);
                    if (BandVec.Dot(ha + pp - h, up) - limit < position && BandVec.Dot((pp - sag) * -omega2, up) < 0 && side.Length < position) return 2;
                }
                return 0;
            }
            if (bandStateNow == 3)
            {
                if (RestKind(p, default, bandE, default, bandFloorArmed, .001) != 0) return; // at rest: stay without writing (doubled position limit: no flicker)
                bandStateNow = 2;
            }
            if (dt <= 0) return;
            var restSag = Sag(bandFloorArmed);
            var q = p - restSag;
            var (a, b, c, d) = RubberBand.Transition(omega, damping, dt);
            var q1 = q * a + bandVelocity * b;
            var v1 = q * c + bandVelocity * d;
            var p1 = q1 + restSag;
            BandVec e1, s1; // the rotation: the spring on the rotation vector error with the turn damping (return), or the spin slowed by the turn damping alone (free: e1 = the turn made this step, bandE is 0)
            if (freeTurn)
            {
                double slow = bandNow.TurnDamping, gain = slow > 0 ? -double.ExpM1(-slow * dt) / slow : dt;
                (e1, s1) = (bandERate * gain, bandERate * Math.Exp(-slow * dt));
            }
            else
            {
                // A turn damping of 0 in return mode is an older app (it never writes 812): the position's damping is used, an undamped spring would swing forever.
                var (ta, tb, tc, td) = RubberBand.Transition(omega, bandNow.TurnDamping > 0 ? bandNow.TurnDamping : damping, dt);
                (e1, s1) = (bandE * ta + bandERate * tb, bandE * tc + bandERate * td);
            }
            bool armedNow = bandFloorArmed;
            if (floorOn && p1.Finite && v1.Finite)
            {
                double height = BandVec.Dot(ha + p1 - h, up);
                if (!armedNow && height >= limit - BandFloorTolerance) armedNow = true;
                if (armedNow && height < limit)
                {
                    // the head came through the floor: put it on it. The floor never bounces: the speed along up that went into it is 0, the sideways speed stays
                    double vn = BandVec.Dot(v1, up);
                    p1 += up * (limit - height);
                    if (vn < 0) v1 -= up * vn;
                }
            }
            var r1 = Quaternion.Normalize(BandFromVector(e1) * ra);
            var t1 = ha + p1 - BandVec.Rotate(r1, h);
            if (!p1.Finite || !v1.Finite || !e1.Finite || !s1.Finite || !t1.Finite || !float.IsFinite(r1.W + r1.X + r1.Y + r1.Z))
            {
                BandClearMotion(); // never a NaN into the offset
                return;
            }
            bandFloorArmed = armedNow;
            int kind = RestKind(p1, v1, freeTurn ? default : e1, s1, armedNow, .0005);
            if (kind != 0)
            {
                var settled = kind == 1 ? Sag(armedNow) : up * BandVec.Dot(p1, up);
                if (floorOn && armedNow)
                {
                    double below = limit - BandVec.Dot(ha + settled - h, up);
                    if (below > 0) settled += up * below; // an air rest never ends below the floor
                }
                Rotation = ra;
                Translation = (ha + settled - BandVec.Rotate(ra, h)).ToVector3();
                (bandWrittenT, bandWrittenR) = (Translation, Rotation);
                (bandVelocity, bandE, bandERate) = (default, default, default);
                bandStateNow = 3;
                return;
            }
            Rotation = r1;
            Translation = t1.ToVector3();
            (bandWrittenT, bandWrittenR) = (Translation, Rotation);
            (bandVelocity, bandE, bandERate) = (v1, freeTurn ? default : e1, s1); // free: the next step adopts this rotation
            bandStateNow = 2;
        }

        /// <summary>The ack and the state go out inside the pose counter's pair, next to the turn ack.</summary>
        private void PublishBand()
        {
            var view = Channel!.View;
            if (view.Capacity < 840) return;
            view.Write(804, bandEpochSeen);
            view.Write(808, bandStateNow);
        }
    }
}
