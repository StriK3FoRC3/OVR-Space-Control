// Self-tests: SmoothResetRig's model of the current driver (Driver.cpp, channel 984 bytes, freezeVersion 1 (the freeze step is in Program.SelfTests.FreezeModel.cs), flightVersion 3, turnVersion 4 (2 = the fixed turn point, 3 = joins, 4 = pivot 66 SET: the offset becomes a turn about a raw point; the rig runs as 2 or 3 with turnVersion: 2 / 3), bandVersion 3 (the band block is modelled in Program.SelfTests.RubberBandModel.cs); channelBytes 760 = the driver before the band block, 748 = the earlier turn version 1 driver): command glide, the flight's decay / fall / floor, the hand-over capture and carry, Snap Roll's turn block (stepTurn), published with the offset.
using System.Numerics;

internal static partial class Program
{
    private sealed partial class SmoothResetRig
    {
        // The command glide (cmd below 0): velocity in the frame of the offset, spin about a raw pivot, gravity speed along up.
        private Vector3 glideVelocity, glideSpin, glidePivot;
        private double glideTime, gravitySpeed, gravityPercent;
        private int glideResistance, glideSpinResistance;
        private bool glideTaken;
        // The flight block as the driver integrates it (epoch rules, decay toward a target speed, fall with gravity, a floor to land on).
        private Vector3 flightDirection, flightAxis, floorAxis;
        private double flightSpeed, flightSpinRate, flightFall, flightTarget, flightDecay, flightTurnDecay, flightGravity, floorLimit;
        private bool flightLoaded, flightFloorOn, flightMoving;
        private int flightEpochSeen;
        // The hand-over carry: up to two translation parts (the part into a floor stops sooner) and one spin, braked on the driver's own clock.
        private readonly Vector3[] carryVelocities = new Vector3[2];
        private readonly double[] carrySeconds = new double[2];
        private Vector3 carrySpinVector;
        private double carrySpinSeconds, carryElapsed, carryLast = -1;
        private bool carryActive;
        private int carryEpoch;

        /// <summary>The model's own H: the way a carry has gone in units of v0 * tau (x - P(x) up to 1, 0.5 from there on).</summary>
        private static double Gone(double x)
        {
            if (!(x > 0)) return 0;
            if (x >= 1) return .5;
            double x4 = x * x * x * x;
            return x - (2.5 * x4 - 3 * x4 * x + x4 * x * x);
        }

        /// <summary>The model's own 1 - S: the share of the speed that is left.</summary>
        private static double Left(double x)
        {
            x = Math.Clamp(x, 0, 1);
            return 1 - x * x * x * (10 + x * (-15 + 6 * x));
        }

        private double CarryEnd => Math.Max(Math.Max(carrySeconds[0], carrySeconds[1]), carrySpinSeconds);
        /// <summary>The seconds the driver's carry still has to run (what it publishes at 676).</summary>
        public double CarryLeftSeconds => carryActive ? Math.Max(0, CarryEnd - carryElapsed) : 0;
        public bool CarryRunning => carryActive;
        public Vector3 CarryVelocityNow()
        {
            var sum = Vector3.Zero;
            if (!carryActive) return sum;
            for (int i = 0; i < 2; i++) if (carrySeconds[i] > 0) sum += carryVelocities[i] * (float)Left(carryElapsed / carrySeconds[i]);
            return sum;
        }
        /// <summary>The flight block's velocity as the model integrates it now (direction * speed, plus the fall along the floor axis).</summary>
        public Vector3 FlightVelocityNow => flightMoving ? flightDirection * (float)flightSpeed + (flightFloorOn ? floorAxis * (float)flightFall : Vector3.Zero) : Vector3.Zero;
        /// <summary>The twist at the head the last capture summed (what the carry started with), before any braking; zero before the first capture.</summary>
        public Vector3 CapturedVelocity { get; private set; }
        /// <summary>The spin of the last capture and the index in <see cref="Poses"/> of the pose it ran in (-1 = none yet).</summary>
        public Vector3 CapturedSpin { get; private set; }
        public int CaptureIndex { get; private set; } = -1;
        public Vector3 CarrySpinNow() => carryActive && carrySpinSeconds > 0 ? carrySpinVector * (float)Left(carryElapsed / carrySpinSeconds) : Vector3.Zero;

        /// <summary>A 3D Space Drag throw (or any command glide): the driver coasts <paramref name="velocity"/> and spins about <paramref name="pivot"/> (raw) at <paramref name="spin"/>, command -1 - resistance.</summary>
        public void StartGlide(Vector3 velocity, Vector3 spin, Vector3 pivot, int resistance, int spinResistance, int gravityPercent = 0)
        {
            (glideVelocity, glideSpin, glidePivot, glideResistance, glideSpinResistance, this.gravityPercent) = (velocity, spin, pivot, resistance, spinResistance, gravityPercent);
            gravitySpeed = 0;
            glideTaken = false;
            glideTime = Now / 1000.0;
            Channel!.View.Write(4, -1 - resistance);
        }

        private void ClearCarry()
        {
            carryVelocities[0] = carryVelocities[1] = carrySpinVector = Vector3.Zero;
            carrySeconds[0] = carrySeconds[1] = carrySpinSeconds = carryElapsed = 0;
            carryActive = false;
        }

        private static void Coast(ref Vector3 velocity, int resistance, double seconds, out Vector3 moved)
        {
            moved = Vector3.Zero;
            if (resistance >= 100) { velocity = Vector3.Zero; return; }
            double damping = -Math.Log(1 - resistance / 100.0);
            double remaining = Math.Exp(-damping * seconds), distance = damping > 0 ? -double.ExpM1(-damping * seconds) / damping : seconds;
            moved = velocity * (float)distance;
            velocity *= (float)remaining;
        }

        private void GlideStep(double t)
        {
            double seconds = Math.Clamp(t - glideTime, 0, .1);
            Coast(ref glideSpin, glideSpinResistance, seconds, out var integrated);
            double angle = integrated.Length();
            if (angle > 1e-12)
            {
                var offset = Vector3.Transform(glidePivot, Rotation);
                Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(integrated / (float)angle, (float)angle) * Rotation);
                Translation += offset - Vector3.Transform(glidePivot, Rotation);
            }
            Coast(ref glideVelocity, glideResistance, seconds, out var moved);
            Translation += moved;
            double acceleration = -9.80665 * gravityPercent / 100;
            Translation += Vector3.UnitY * (float)((gravitySpeed + .5 * acceleration * seconds) * seconds);
            gravitySpeed += acceleration * seconds;
        }

        // Snap Roll's turn block as stepTurn runs it (after the hold block / flight / carry, before the offset is published). Devices' raw positions: a device is valid while its last tracked pose is at most 300 ms old.
        private int turnEpochSeen;
        private double turnApplied, turnClock, turnLast, headSeenAt = -1;
        private double turnFrom, turnSpeed, turnStart, turnGoal, turnEnd; // the running segment of Driver.cpp's turnPos / turnSpeedAt (a changed angle or seconds on the same epoch is a join)
        private bool turnEnded; // the epoch met a state where it may not run: no more steps, the ack keeps the angle really applied
        private readonly Dictionary<int, (Vector3 Raw, double SeenAt)> deviceRaw = [];
        private readonly HashSet<int> deviceTracked = [];
        /// <summary>The angle the model has applied for the epoch it saw last (what the ack shows).</summary>
        public double TurnAppliedNow => turnApplied;
        public int TurnEpochSeenNow => turnEpochSeen;
        /// <summary>Puts a device (index 1.. = controller / tracker) at a raw tracking position and says whether it publishes poses (a lost device stays valid for 300 ms).</summary>
        public void SetDevice(int index, Vector3 raw, bool tracked = true)
        {
            deviceRaw[index] = (raw, deviceRaw.TryGetValue(index, out var old) ? old.SeenAt : -1);
            if (tracked) deviceTracked.Add(index); else deviceTracked.Remove(index);
        }
        /// <summary>The device as the apps see it (the offset applied to its raw position) and its index, for <see cref="MainWindow.SnapRollPivotForTest"/>: 1 = left controller, 2 = right, 3.. = trackers.</summary>
        public (TrackedPose Pose, uint Device) PivotPose(DragPivot pivot)
        {
            int index = pivot switch { DragPivot.LeftController => 1, DragPivot.RightController => 2, _ => 3 + (pivot - DragPivot.FirstTracker) };
            if (pivot == DragPivot.Headset) return (SeenPose(), 0);
            if (!deviceRaw.TryGetValue(index, out var device)) return (default, (uint)index);
            var seen = Vector3.Transform(device.Raw, Rotation) + Translation;
            return (new TrackedPose { Matrix = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, seen), Valid = (byte)(deviceTracked.Contains(index) ? 1 : 0), Connected = 1, TrackingResult = 200 }, (uint)index);
        }

        private static double Smooth3(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

        private double TurnPos(double clock)
        {
            double span = turnEnd - turnStart;
            if (span <= 0 || clock >= turnEnd) return turnGoal;
            double u = Math.Clamp((clock - turnStart) / span, 0, 1);
            return turnFrom + (turnGoal - turnFrom) * Smooth3(u) + turnSpeed * span * u * (1 - u) * (1 - u);
        }

        private double TurnSpeedAt(double clock)
        {
            double span = turnEnd - turnStart;
            if (span <= 0 || clock >= turnEnd) return 0;
            double u = Math.Clamp((clock - turnStart) / span, 0, 1);
            return (turnGoal - turnFrom) * 6 * u * (1 - u) / span + turnSpeed * (1 - u) * (1 - 3 * u);
        }

        private void StepTurnCurrent(double t)
        {
            var view = Channel!.View;
            if (view.Capacity < 748) return; // a driver without the turn block
            int sequence = view.ReadInt32(708);
            if (sequence == 0 || (sequence & 1) != 0) return;
            Thread.MemoryBarrier();
            int epoch = view.ReadInt32(712), pivot = view.ReadInt32(716);
            var direction = new Vector3(view.ReadSingle(720), view.ReadSingle(724), view.ReadSingle(728));
            float angle = view.ReadSingle(732), seconds = view.ReadSingle(736);
            bool setPivot = pivot == RotationDriver.TurnSetPivot && view.Capacity >= 760 && view.ReadInt32(704) >= 4; // turn version 4: pivot 66 = SET (a version 3 driver treats 66 like any unknown pivot: nothing applies)
            bool pointPivot = (pivot == RotationDriver.TurnPointPivot || setPivot) && view.Capacity >= 760; // turn version 2: pivot 65 = the fixed raw point at 748 (a version 1 driver treats 65 like any unknown pivot: nothing applies)
            var point = pointPivot ? new Vector3(view.ReadSingle(748), view.ReadSingle(752), view.ReadSingle(756)) : Vector3.Zero;
            Thread.MemoryBarrier();
            if (sequence != view.ReadInt32(708)) return;
            if (!float.IsFinite(direction.LengthSquared() + angle + seconds)) return;
            if (pointPivot && !(float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z) && MathF.Abs(point.X) <= 100000 && MathF.Abs(point.Y) <= 100000 && MathF.Abs(point.Z) <= 100000)) return;
            if (epoch != 0 && direction.Length() <= .5f) return;
            if (epoch == 0)
            {
                (turnEpochSeen, turnApplied, turnEnded) = (0, 0, false);
                (turnFrom, turnSpeed, turnStart, turnGoal, turnEnd) = (0, 0, 0, 0, 0);
                return;
            }
            bool joins = view.ReadInt32(704) >= 3; // turn version 3: a changed angle or seconds on the same epoch is a join
            bool newEpoch = epoch != turnEpochSeen;
            if (setPivot)
            {
                // SET, once per epoch: where a command 0 pose would clear, the offset becomes the turn of angle about the axis through the point from the identity (seconds ignored); a changed angle on the same epoch does nothing
                if (!newEpoch) return;
                (turnEpochSeen, turnApplied, turnClock, turnLast, turnEnded) = (epoch, 0, 0, t, false);
                (turnFrom, turnSpeed, turnStart, turnGoal, turnEnd) = (0, 0, 0, angle, 0);
                Thread.MemoryBarrier();
                int setCommand = view.ReadInt32(4);
                if (setCommand == 0 || setCommand >= 16 || BandAppDead) { turnEnded = true; return; }
                (Total, seen, last) = (Vector3.Zero, 0, -1);
                FreezeShift = default; // a SET drops the walk Freeze took off with the old offset
                (flightSpeed, flightSpinRate, flightFall, flightMoving, flightLoaded) = (0, 0, 0, false, false);
                (glideVelocity, glideSpin, gravitySpeed, glideTaken) = (Vector3.Zero, Vector3.Zero, 0, false);
                ClearCarry();
                carryEpoch = 0;
                bandHeldPrev = false;
                var setRotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.Normalize(direction), angle));
                (Rotation, Translation) = (setRotation, point - Vector3.Transform(point, setRotation));
                turnApplied = angle;
                SwingModelSet();
                BandClearMotion();
                if (bandOn)
                {
                    (bandAnchorT, bandAnchorR, bandWrittenT, bandWrittenR) = (Translation, Rotation, Translation, Rotation);
                    (bandFloorArmed, bandFreeSeen) = (false, false);
                }
                return;
            }
            if (newEpoch)
            {
                (turnEpochSeen, turnApplied, turnClock, turnLast, turnEnded) = (epoch, 0, 0, t, false);
                (turnFrom, turnSpeed, turnStart, turnGoal, turnEnd) = (0, 0, 0, angle, seconds);
            }
            else if (!joins) (turnFrom, turnSpeed, turnStart, turnGoal, turnEnd) = (0, 0, 0, angle, seconds); // the old driver reads the block as it is every pose
            else if (angle != turnGoal || seconds != turnEnd)
            {
                turnSpeed = TurnSpeedAt(turnClock);
                (turnFrom, turnStart, turnGoal, turnEnd) = (turnApplied, turnClock, angle, seconds);
            }
            Thread.MemoryBarrier();
            int command = view.ReadInt32(4); // read again: the app writes it before the block, and the pose's own read may be older than the block
            if (command == 0 || command >= 16)
            {
                turnEnded = true; // a roll that may not run now is over; the ack keeps the angle really applied
                return;
            }
            if (turnEnded) return;
            double dt = Math.Clamp(t - turnLast, 0, .1);
            turnLast = t;
            Vector3 pivotRaw;
            if (pointPivot) pivotRaw = point; // no pose needed
            else if (pivot == 0)
            {
                if (headSeenAt < 0 || t - headSeenAt > .3) return;
                pivotRaw = RawHead;
            }
            else
            {
                int device = pivot - 1;
                if (pivot < 1 || pivot > 64 || !deviceRaw.TryGetValue(device, out var known) || known.SeenAt < 0 || t - known.SeenAt > .3) return;
                pivotRaw = known.Raw;
            }
            turnClock += dt; // a pose gap or a missing pivot stretches the roll
            if (joins && seconds > 0) turnClock = Math.Min(turnClock, turnEnd); // a join after the finish gets its full added time
            double wanted = TurnPos(turnClock), delta = wanted - turnApplied;
            if (Math.Abs(delta) <= 1e-7) return;
            var old = Rotation;
            var next = Quaternion.Normalize(old * Quaternion.CreateFromAxisAngle(Vector3.Normalize(direction), (float)delta));
            var oldT = Translation;
            Translation = oldT + Vector3.Transform(pivotRaw, old) - Vector3.Transform(pivotRaw, next);
            glidePivot = Vector3.Transform(Vector3.Transform(glidePivot, old) + oldT - Translation, Quaternion.Conjugate(next)); // the spin pivot's seen point stays
            Rotation = next;
            turnApplied = wanted;
        }

        // Upright's replay (command 4, a new even replay sequence): the rotation becomes target times the inverse of the raw head orientation, the raw head stays in place.
        private int lastReplay;
        /// <summary>The raw point the glide spins about (the driver's rotationPivot).</summary>
        public Vector3 GlidePivotRaw => glidePivot;
        private void ApplyReplay()
        {
            var view = Channel!.View;
            int sequence = view.ReadInt32(172);
            if (!HeadTracked || (sequence & 1) != 0 || sequence == lastReplay || sequence == 0) return;
            var target = new Quaternion(view.ReadSingle(176), view.ReadSingle(180), view.ReadSingle(184), view.ReadSingle(188));
            var next = Quaternion.Normalize(target * Quaternion.Inverse(RawOrientation));
            Translation += Vector3.Transform(RawHead, Rotation) - Vector3.Transform(RawHead, next);
            Rotation = next;
            lastReplay = sequence;
        }

        private void PoseCurrent(double t)
        {
            if (HeadTracked) headSeenAt = t;
            foreach (int index in deviceTracked) deviceRaw[index] = (deviceRaw[index].Raw, t);
            var view = Channel!.View;
            int command = view.ReadInt32(4);
            ReadBandBlock();
            ReadSwingBlock(command); // and homes a swing whose epoch is over, before anything takes the offset
            StepFreezeCurrent(command); // before everything else below, as in Driver.cpp
            if (command == 0 || BandAppDead)
            {
                (Translation, Rotation, Total, seen, last) = (Vector3.Zero, Quaternion.Identity, Vector3.Zero, 0, -1);
                (flightSpeed, flightSpinRate, flightFall, flightMoving, flightLoaded) = (0, 0, 0, false, false);
                (glideVelocity, glideSpin, gravitySpeed, glideTaken) = (Vector3.Zero, Vector3.Zero, 0, false);
                ClearCarry();
                carryEpoch = 0;
                BandClearMotion();
                bandHeldPrev = false; // Driver.cpp clears heldDevice here: no release is captured after a Reset
            }
            else
            {
                BandHoldEdges(command); // the band's release capture comes before anything below clears the glide state
                if (command >= 16) { ClearCarry(); glideTaken = false; }
                if (command >= 0 || bandOn) (glideVelocity, glideSpin, gravitySpeed, glideTaken) = (Vector3.Zero, Vector3.Zero, 0, false); // with the band on nothing glides, also under a negative command
                else if (HeadTracked && !glideTaken) GlideStep(t);
                if (command < 16) glideTime = t;
                if (command == 4) ApplyReplay();
                ReadFlightBlock(t, command);
                StepFlightCurrent(t);
                StepCarryCurrent(t);
            }
            StepTurnCurrent(t);
            StepSwingCurrent(t, command);
            StepBandCurrent(t, command);
            if (HeadTracked && (PublishEvery <= 1 || turnEpochSeen == 0 || turnEnded || ++publishPoses % PublishEvery == 0)) PublishCurrent();
            Poses.Add((t, SeenHead, Rotation));
            RememberHead();
        }

        private void ReadFlightBlock(double t, int command)
        {
            var view = Channel!.View;
            int sequence = view.ReadInt32(424);
            if (sequence != 0 && (sequence & 1) == 0 && sequence != seen)
            {
                var velocity = new Vector3(view.ReadSingle(436), view.ReadSingle(440), view.ReadSingle(444));
                var direction = new Vector3(view.ReadSingle(448), view.ReadSingle(452), view.ReadSingle(456));
                float rate = view.ReadSingle(460);
                var floorNormal = new Vector3(view.ReadSingle(480), view.ReadSingle(484), view.ReadSingle(488));
                float limit = view.ReadSingle(492), target = view.ReadSingle(504), decay = view.ReadSingle(508), turnDecay = view.ReadSingle(512), fall = view.ReadSingle(516), gravity = view.ReadSingle(520);
                bool floorOn = view.ReadInt32(496) != 0 && floorNormal.Length() > .5f;
                int epoch = view.ReadInt32(500);
                float acceleration = view.ReadSingle(636), turnAcceleration = view.ReadSingle(640), cap = view.ReadSingle(644);
                bool reload = epoch != flightEpochSeen || !flightLoaded, handover = reload && acceleration > 0;
                if (!handover || HeadTracked) // a hand-over waits for a valid headset pose
                {
                    seen = sequence;
                    lastWriteAt = t;
                    if (handover) Capture(t, command, acceleration, turnAcceleration, cap, epoch);
                    else if (reload) ClearCarry();
                    double speed = Math.Min(velocity.Length(), 1000);
                    bool turns = direction.Length() > .5f;
                    flightAxis = turns ? Vector3.Normalize(direction) : Vector3.Zero;
                    flightFloorOn = floorOn;
                    floorAxis = floorOn ? Vector3.Normalize(floorNormal) : Vector3.Zero;
                    floorLimit = floorOn ? limit : 0;
                    if (velocity.Length() > 1e-9f) flightDirection = Vector3.Normalize(velocity);
                    flightTarget = Math.Clamp(target, 0, 1000);
                    flightDecay = Math.Clamp(decay, 0, 50);
                    flightTurnDecay = Math.Clamp(turnDecay, 0, 50);
                    flightGravity = floorOn ? Math.Clamp(gravity, -200, 200) : 0;
                    (flightEpochSeen, flightLoaded) = (epoch, true);
                    if (reload || flightDecay <= 0) flightSpeed = speed;
                    if (reload || flightTurnDecay <= 0) flightSpinRate = turns ? Math.Clamp(rate, -50, 50) : 0;
                    if (reload || flightGravity == 0) flightFall = floorOn ? Math.Clamp(fall, -1000, 1000) : 0;
                }
            }
            flightMoving = t - lastWriteAt <= 1.5 && (flightSpeed > 1e-6 || Math.Abs(flightFall) > 1e-6 || flightGravity != 0 || Math.Abs(flightSpinRate) > 1e-9);
        }

        private void StepFlightCurrent(double t)
        {
            if (!flightMoving)
            {
                last = -1;
                return;
            }
            double before = last;
            last = t;
            double seconds = Math.Min(t - before, .1);
            if (!(before >= 0 && seconds > 0)) return;
            bool stale = t - lastWriteAt > .25;
            double fade = stale ? Math.Exp(-8 * seconds) : 1, fadeMean = stale ? (1 - fade) / (8 * seconds) : 1;
            double distance = flightSpeed * seconds;
            if (flightDecay > 0 && flightSpeed > flightTarget)
            {
                distance = flightTarget * seconds + (flightSpeed - flightTarget) * -double.ExpM1(-flightDecay * seconds) / flightDecay;
                flightSpeed = flightTarget + (flightSpeed - flightTarget) * Math.Exp(-flightDecay * seconds);
            }
            distance *= fadeMean;
            flightSpeed *= fade;
            var step = flightDirection * (float)distance;
            if (flightFloorOn)
            {
                if (stale)
                {
                    step += floorAxis * (float)(flightFall * seconds * fadeMean);
                    flightFall *= fade;
                }
                else
                {
                    step += floorAxis * (float)(flightFall * seconds + .5 * flightGravity * seconds * seconds);
                    flightFall = Math.Clamp(flightFall + flightGravity * seconds, -1000, 1000);
                }
            }
            Translation += step;
            Total += step;
            double angle = flightSpinRate * seconds;
            if (flightTurnDecay > 0)
            {
                angle = flightSpinRate * -double.ExpM1(-flightTurnDecay * seconds) / flightTurnDecay;
                flightSpinRate *= Math.Exp(-flightTurnDecay * seconds);
            }
            angle *= fadeMean;
            flightSpinRate *= fade;
            if (angle != 0 && flightAxis != Vector3.Zero)
            {
                var previous = Rotation;
                Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(flightAxis, (float)angle) * previous);
                Translation += Vector3.Transform(RawHead, previous) - Vector3.Transform(RawHead, Rotation); // the turn is about the raw head: the seen head stays
            }
            if (flightFloorOn)
            {
                double height = Vector3.Dot(Total, floorAxis);
                if (height < floorLimit)
                {
                    var lift = floorAxis * (float)(floorLimit - height);
                    Translation += lift;
                    Total += lift;
                    if (flightFall < 0) flightFall = 0;
                }
            }
            if (flightSpeed < 1e-5) flightSpeed = 0;
            if (Math.Abs(flightSpinRate) < 1e-7) flightSpinRate = 0;
        }

        private void StepCarryCurrent(double t)
        {
            if (!carryActive)
            {
                carryLast = t;
                return;
            }
            double seconds = Math.Clamp(t - carryLast, 0, .1);
            carryLast = t;
            if (seconds <= 0) return;
            double e = carryElapsed, e2 = e + seconds;
            var move = Vector3.Zero;
            for (int i = 0; i < 2; i++) if (carrySeconds[i] > 0) move += carryVelocities[i] * (float)(carrySeconds[i] * (Gone(e2 / carrySeconds[i]) - Gone(e / carrySeconds[i])));
            Translation += move;
            double rate = carrySpinVector.Length();
            if (carrySpinSeconds > 0 && rate > 0)
            {
                double angle = rate * carrySpinSeconds * (Gone(e2 / carrySpinSeconds) - Gone(e / carrySpinSeconds));
                if (angle != 0)
                {
                    var previous = Rotation;
                    Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(carrySpinVector / (float)rate, (float)angle) * previous);
                    Translation += Vector3.Transform(RawHead, previous) - Vector3.Transform(RawHead, Rotation);
                }
            }
            carryElapsed = e2;
            if (carryElapsed >= CarryEnd) carryActive = false;
        }

        /// <summary>Steps 1-6 of the capture: the old motion up to this pose, summed at the seen head, floor guard, the carry parts, the glide taken.</summary>
        private void Capture(double t, int command, double acceleration, double turnAcceleration, double maxSeconds, int epoch)
        {
            StepCarryCurrent(t);
            StepFlightCurrent(t);
            SwingHandOver(); // the swing yields to the capture, like the band
            if (bandOn) StepBandCurrent(t, command); // Driver.cpp bandStepToPose: the band steps to this pose first, so its velocity and spin below are those at this pose
            Vector3 head = Vector3.Transform(RawHead, Rotation) + Translation, v = Vector3.Zero, w = Vector3.Zero;
            if (command < 0 && !glideTaken)
            {
                v += glideVelocity + Vector3.UnitY * (float)gravitySpeed + Vector3.Cross(glideSpin, head - (Vector3.Transform(glidePivot, Rotation) + Translation));
                w += glideSpin;
            }
            if (flightMoving)
            {
                v += flightDirection * (float)flightSpeed + (flightFloorOn ? floorAxis * (float)flightFall : Vector3.Zero);
                w += flightAxis * (float)flightSpinRate; // the flight turns about the head: no part of it moves the head
            }
            if (carryActive)
            {
                v += CarryVelocityNow();
                w += CarrySpinNow();
            }
            BandHandOver(ref v, ref w, out bool bandFloor, out Vector3 bandNormal, out double bandGap); // Rubber Band on: the band's own motion joins the sum, its armed floor goes to the guard below, and the band yields
            CapturedVelocity = v;
            (CapturedSpin, CaptureIndex) = (w, Poses.Count);
            double cap = maxSeconds > 0 ? Math.Min(maxSeconds, 600) : 600, a = Math.Max(acceleration, .01);
            double Seconds(Vector3 vector) => vector.Length() < 1e-3 ? 0 : Math.Min(1.875 * vector.Length() / a, cap);
            (Vector3 Velocity, double Seconds) first = (v, Seconds(v)), second = (Vector3.Zero, 0);
            double floorGap = bandFloor ? bandGap : Vector3.Dot(Total, floorAxis) - floorLimit;
            if ((bandFloor || flightFloorOn) && double.IsFinite(floorGap)) // the driver skips the whole guard when the gap is not finite
            {
                var axis = bandFloor ? bandNormal : floorAxis;
                double along = Vector3.Dot(v, axis), gap = floorGap;
                if (along < 0 && first.Seconds > 0 && .5 * -along * first.Seconds > gap)
                {
                    var vertical = axis * (float)along;
                    first = (v - vertical, Seconds(v - vertical));
                    // The downward part travels exactly the gap; no gap drops it, less than 0.02 s of it scales the speed down.
                    if (gap > 0)
                    {
                        double scale = 2 * gap / -along < .02 ? 2 * gap / .02 / -along : 1;
                        second = (vertical * (float)scale, Math.Min(Math.Max(.02, 2 * gap / -along), cap));
                    }
                }
            }
            ClearCarry();
            (carryVelocities[0], carrySeconds[0]) = first;
            (carryVelocities[1], carrySeconds[1]) = second;
            carrySpinVector = w;
            carrySpinSeconds = w.Length() < 1e-4 ? 0 : Math.Min(1.875 * w.Length() / Math.Max(turnAcceleration, .01), cap);
            carryActive = CarryEnd > 0;
            carryEpoch = epoch;
            carryLast = t;
            (glideVelocity, glideSpin, gravitySpeed, glideTaken) = (Vector3.Zero, Vector3.Zero, 0, command < 0);
        }

        /// <summary>The driver publishes its offset only on headset poses but steps a roll on every device pose: N = 3 publishes on every third pose while a roll steps (a stopped roll, a replay and everything else publish at once), so the published offset lags by up to two poses of the roll.</summary>
        public int PublishEvery = 1;
        private int publishPoses;

        /// <summary>The pose offset with the carry in one pair of the pose counter, then the flight offset (as the driver publishes them on a valid headset pose).</summary>
        private void PublishCurrent()
        {
            var view = Channel!.View;
            view.Write(60, poseSequence + 1);
            Thread.MemoryBarrier();
            view.Write(64, Translation.X); view.Write(68, Translation.Y); view.Write(72, Translation.Z);
            view.Write(76, Rotation.X); view.Write(80, Rotation.Y); view.Write(84, Rotation.Z); view.Write(88, Rotation.W);
            var left = Vector3.Zero;
            var turnLeft = Vector3.Zero;
            if (carryActive)
            {
                for (int i = 0; i < 2; i++) if (carrySeconds[i] > 0) left += carryVelocities[i] * (float)(carrySeconds[i] * (.5 - Gone(carryElapsed / carrySeconds[i])));
                if (carrySpinSeconds > 0) turnLeft = carrySpinVector * (float)(carrySpinSeconds * (.5 - Gone(carryElapsed / carrySpinSeconds)));
            }
            var velocity = CarryVelocityNow();
            var spin = CarrySpinNow();
            view.Write(648, carryEpoch);
            view.Write(652, left.X); view.Write(656, left.Y); view.Write(660, left.Z);
            view.Write(664, turnLeft.X); view.Write(668, turnLeft.Y); view.Write(672, turnLeft.Z);
            view.Write(676, (float)CarryLeftSeconds);
            view.Write(680, velocity.X); view.Write(684, velocity.Y); view.Write(688, velocity.Z);
            view.Write(692, spin.X); view.Write(696, spin.Y); view.Write(700, spin.Z);
            if (view.Capacity >= 748)
            {
                view.Write(740, turnEpochSeen);
                view.Write(744, (float)turnApplied);
            }
            PublishBand();
            PublishFreeze();
            PublishSwing();
            Thread.MemoryBarrier();
            view.Write(60, poseSequence += 2);
            view.Write(464, offsetSequence + 1);
            Thread.MemoryBarrier();
            view.Write(468, Total.X); view.Write(472, Total.Y); view.Write(476, Total.Z);
            Thread.MemoryBarrier();
            view.Write(464, offsetSequence += 2);
        }
    }
}
