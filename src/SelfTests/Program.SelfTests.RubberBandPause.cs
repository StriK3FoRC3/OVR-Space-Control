// Self-tests: the driver model's band version 3 rules on SmoothResetRig with no app logic in between (the block goes in through RotationDriver.SetBand; part of topic TestRubberBand, called by RubberBandLiveChecks): the pause (state 4), the free turn, the floor under a hold, the arming tolerance. The same rules run in Driver.cpp (PoseTests.cpp).
using System.Numerics;

internal static partial class Program
{
    /// <summary>Runs the driver for <paramref name="poses"/> more headset poses (a call is 11 ms, a pose comes every 1/90 s).</summary>
    private static void BandRunPoses(SmoothResetRig rig, int poses)
    {
        int target = rig.Poses.Count + poses;
        for (int guard = 0; rig.Poses.Count < target && guard < poses * 4 + 8; guard++) rig.DriverRuns(1);
    }

    private static bool BandBlockV3(SmoothResetRig rig, int epoch, bool rotate, bool floor, float limit, float turnDamping, bool free = false, bool paused = false, float omega = 3)
        => rig.Channel!.Driver.SetBand(epoch, rotate, floor, omega, BandDampingFor(omega), 0, Vector3.UnitY, limit, turnDamping, false, free, paused);

    private static float BandDampingFor(float omega) => (float)(2 * RubberBand.Zeta(30) * omega);

    private static double BandTurnDegrees(Quaternion from, Quaternion to) => RotationDegrees(Quaternion.Normalize(to * Quaternion.Inverse(from)));

    /// <summary>The offset turned by <paramref name="radians"/> about up with the raw head kept where it is seen.</summary>
    private static void BandTurnAboutHead(SmoothResetRig rig, float radians)
    {
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, radians);
        rig.SetOffset(turned, rig.RawHead - Vector3.Transform(rig.RawHead, turned));
    }

    private static void BandModelV3Checks()
    {
        // The pause: it stops in the pose that sees the flag, nothing moves while it is set, it goes on from speed 0 through state 2 (never straight to 3) and ends at the old anchor.
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            rig.SetOffset(Quaternion.Identity, Vector3.Zero);
            BandBlockV3(rig, 1, false, false, 0, BandDampingFor(3));
            BandRunPoses(rig, 3);
            rig.SetOffset(Quaternion.Identity, new Vector3(.5f, 0, 0)); // something else moved the offset: the band returns from there
            BandRunPoses(rig, 10);
            bool moving = rig.BandState == 2 && rig.Translation.X > 0 && rig.Translation.X < .5f;
            BandBlockV3(rig, 1, false, false, 0, BandDampingFor(3), paused: true);
            BandRunPoses(rig, 1);
            var held = rig.Translation;
            bool still = rig.BandState == 4 && rig.Channel!.View.ReadInt32(808) == 4;
            for (int i = 0; i < 100; i++)
            {
                BandRunPoses(rig, 1);
                still &= rig.Translation == held && rig.BandState == 4;
            }
            Check(moving && still, $"Band model: a paused band stands still in the pose that sees the flag and for 100 poses, state 4 in the channel (moving {moving}, still {still})");
            BandBlockV3(rig, 1, false, false, 0, BandDampingFor(3));
            BandRunPoses(rig, 1);
            bool wokeAt2 = rig.BandState == 2 && rig.Translation == held;
            BandRunPoses(rig, 1);
            bool slowStart = (rig.Translation - held).Length() < 1e-3f && rig.BandState == 2;
            BandRunPoses(rig, 900);
            Check(wokeAt2 && slowStart && rig.BandState == 3 && Math.Abs(rig.Translation.X) < 1e-3f, $"Band model: after the pause it goes on from speed 0 through state 2 and rests at the old anchor (state {rig.BandState}, x {rig.Translation.X:0.0000})");
        }

        // The free turn: no rotational spring, the spin goes on (constant with C = 0, slowed by C otherwise), the head is the pivot.
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            rig.SetOffset(Quaternion.Identity, Vector3.Zero);
            BandBlockV3(rig, 2, true, false, 0, BandDampingFor(3));
            BandRunPoses(rig, 3);
            BandTurnAboutHead(rig, .6f);
            BandRunPoses(rig, 8); // the band turns it back: it spins
            var returning = rig.Rotation;
            BandRunPoses(rig, 1);
            double lastReturn = BandTurnDegrees(returning, rig.Rotation);
            var startHead = rig.SeenHead;
            BandBlockV3(rig, 2, true, false, 0, 0, free: true);
            var turns = new List<double>();
            bool headStays = true;
            for (int i = 0; i < 90; i++)
            {
                var before = rig.Rotation;
                BandRunPoses(rig, 1);
                turns.Add(BandTurnDegrees(before, rig.Rotation));
                headStays &= (rig.SeenHead - startHead).Length() < 1e-4f;
            }
            double spread = turns.Max() - turns.Min();
            Check(lastReturn > .2 &&Math.Abs(turns[0] - lastReturn) < .2 * lastReturn && spread < 1e-3 * turns[0] && rig.BandState == 2 && headStays,
                $"Band model: switched to the free turn with C = 0 the spin carries on without a jump ({lastReturn:0.000} -> {turns[0]:0.000} degrees a pose) and stays constant for 90 poses (spread {spread:0.00000}); the head stays ({headStays})");
            // C > 0: the spin decays as exp(-C t)
            BandBlockV3(rig, 2, true, false, 0, .8f, free: true);
            BandRunPoses(rig, 1);
            var mark = rig.Rotation;
            BandRunPoses(rig, 1);
            double early = BandTurnDegrees(mark, rig.Rotation);
            BandRunPoses(rig, 88);
            mark = rig.Rotation;
            BandRunPoses(rig, 1);
            double late = BandTurnDegrees(mark, rig.Rotation);
            double want = early * Math.Exp(-.8 * 89 / 90.0);
            Check(early > .2 &&Math.Abs(late - want) < .03 * want, $"Band model: with C = 0.8 the spin decays as exp(-C t) over 89 poses ({early:0.000} -> {late:0.000}, want {want:0.000} degrees a pose)");
            // free -> return: nothing turns back, it ends where the rotation was at the switch
            var atSwitch = rig.Rotation;
            BandBlockV3(rig, 2, true, false, 0, BandDampingFor(3));
            BandRunPoses(rig, 900);
            Check(rig.BandState == 3 && BandTurnDegrees(atSwitch, rig.Rotation) < .01, $"Band model: free -> return rests at the rotation of the switch ({BandTurnDegrees(atSwitch, rig.Rotation):0.0000} degrees off, state {rig.BandState})");
        }

        // Free -> return during a pause: the anchor takes the rotation of the pause pose, so nothing turns back (the same with the switch in the very block of the pause).
        for (int variant = 0; variant < 2; variant++)
        {
            using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero);
            rig.SetOffset(Quaternion.Identity, Vector3.Zero);
            BandBlockV3(rig, 3, true, false, 0, BandDampingFor(3));
            BandRunPoses(rig, 3);
            BandTurnAboutHead(rig, .6f);
            BandRunPoses(rig, 8);
            BandBlockV3(rig, 3, true, false, 0, 0, free: true);
            BandRunPoses(rig, 20); // spinning in free mode
            if (variant == 0) { BandBlockV3(rig, 3, true, false, 0, 0, free: true, paused: true); BandRunPoses(rig, 1); }
            BandBlockV3(rig, 3, true, false, 0, BandDampingFor(3), paused: true); // Return rotation comes on while paused (variant 1: in the block that pauses)
            BandRunPoses(rig, 1);
            var atPause = rig.Rotation;
            BandRunPoses(rig, 30);
            bool steady = rig.BandState == 4 && rig.Rotation == atPause;
            BandBlockV3(rig, 3, true, false, 0, BandDampingFor(3));
            BandRunPoses(rig, 900);
            Check(steady && rig.BandState == 3 && BandTurnDegrees(atPause, rig.Rotation) < .01, $"Band model: free -> return during a pause (variant {variant}) turns nothing back ({BandTurnDegrees(atPause, rig.Rotation):0.0000} degrees off, state {rig.BandState})");
        }

        // An older app (V17) never writes the turn damping word (812 stays 0) and sets no turn flag: in return mode the rotation must not swing forever, it is damped like the position and comes back to rest.
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            rig.SetOffset(Quaternion.Identity, Vector3.Zero);
            BandBlockV3(rig, 4, true, false, 0, 0);
            BandRunPoses(rig, 3);
            BandTurnAboutHead(rig, .6f);
            BandRunPoses(rig, 1500);
            Check(rig.BandState == 3 && BandTurnDegrees(Quaternion.Identity, rig.Rotation) < .01, $"Band model: a block without a turn damping (older app) in return mode rests at the anchor ({BandTurnDegrees(Quaternion.Identity, rig.Rotation):0.0000} degrees off, state {rig.BandState})");
        }

        // The floor under a hold: a drag down keeps the head on the limit at every pose, the way back up moves at once; a hold that starts below stays free; the floor arms from 5 mm below.
        var holdCommand = 16 + 1 + 64 * 3;
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            rig.SetOffset(Quaternion.Identity, Vector3.Zero);
            BandBlockV3(rig, 4, false, true, 0, BandDampingFor(3));
            BandRunPoses(rig, 20);
            bool armed = rig.BandFloorArmedNow;
            rig.Channel!.View.Write(4, holdCommand);
            float lowest = 0;
            for (int i = 0; i < 100; i++)
            {
                rig.HoldMove(new Vector3(0, -.011f, 0), Quaternion.Identity);
                BandRunPoses(rig, 1);
                lowest = MathF.Min(lowest, rig.HeadHeight(Vector3.UnitY));
            }
            bool onLimit = Math.Abs(rig.HeadHeight(Vector3.UnitY)) < 1e-5f;
            rig.HoldMove(new Vector3(0, .011f, 0), Quaternion.Identity);
            BandRunPoses(rig, 1);
            Check(armed && lowest >= -1e-5f && onLimit && rig.HeadHeight(Vector3.UnitY) > .005f && rig.BandFloorArmedNow,
                $"Band model: a drag 1.1 m down into the floor keeps the head on the limit (lowest {lowest * 1000:0.000} mm), and the way back up moves at once ({rig.HeadHeight(Vector3.UnitY) * 1000:0.0} mm)");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            rig.SetOffset(Quaternion.Identity, Vector3.Zero);
            BandBlockV3(rig, 5, false, true, .5f, BandDampingFor(3)); // the head is .5 m below the limit
            BandRunPoses(rig, 20);
            bool unarmed = !rig.BandFloorArmedNow;
            rig.Channel!.View.Write(4, holdCommand);
            for (int i = 0; i < 50; i++)
            {
                rig.HoldMove(new Vector3(0, -.011f, 0), Quaternion.Identity);
                BandRunPoses(rig, 1);
            }
            Check(unarmed && !rig.BandFloorArmedNow && rig.HeadHeight(Vector3.UnitY) < -.5f, $"Band model: a hold that starts below the limit stays free, not armed, not snapped ({rig.HeadHeight(Vector3.UnitY):0.000} m)");
        }
        for (int k = 0; k < 2; k++)
        {
            using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero);
            rig.SetOffset(Quaternion.Identity, Vector3.Zero);
            float limit = k == 0 ? .004f : .006f;
            BandBlockV3(rig, 6, false, true, limit, BandDampingFor(3));
            BandRunPoses(rig, 30);
            Check(rig.BandFloorArmedNow == (k == 0) && Math.Abs(rig.HeadHeight(Vector3.UnitY) - (k == 0 ? limit : 0)) < 1e-5f, $"Band model: the floor arms from 5 mm below the limit and puts the head on it, from {limit * 1000:0} mm below it does not (armed {rig.BandFloorArmedNow})");
        }
    }
}
