// Self-tests: Snap Roll about a fixed raw point (called by TestSnapRoll): the driver's turn version 2 (pivot 65 + the turn point at offset 748) on SmoothResetRig's model of Driver.cpp, and the earlier turn version 1 driver (channelBytes 748).
using System.Numerics;

internal static partial class Program
{
    private static void SnapRollPointChecks()
    {
        var point = new Vector3(1.5f, .25f, -2.5f);
        var axis = Vector3.Normalize(new Vector3(.6f, .8f, 0));
        var startRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f);
        static Quaternion Turned(Quaternion from, Vector3 about, float angle) => Quaternion.Normalize(from * Quaternion.CreateFromAxisAngle(about, angle));
        static double Gap(Quaternion a, Quaternion b) => RotationDegrees(Quaternion.Inverse(a) * b);

        using (var rig = SnapRig())
        {
            var driver = rig.Channel!.Driver;
            var view = rig.Channel.View;
            Vector3 SeenPoint() => Vector3.Transform(point, rig.Rotation) + rig.Translation;
            // The model of the block as the driver reads it (no consistent read for a block written by hand with a bad point).
            void WriteBlock(int epoch, int pivot, Vector3 p, float angle, float seconds)
            {
                int sequence = view.ReadInt32(708) & ~1;
                view.Write(708, sequence + 1);
                view.Write(712, epoch); view.Write(716, pivot);
                view.Write(720, axis.X); view.Write(724, axis.Y); view.Write(728, axis.Z);
                view.Write(732, angle); view.Write(736, seconds);
                view.Write(748, p.X); view.Write(752, p.Y); view.Write(756, p.Z);
                view.Write(708, sequence + 2);
            }
            Check(driver.SupportsTurn && driver.SupportsTurnPoint && view.Capacity == 840, "The rig's driver is the current one (840 bytes, turn version 2) and supports the turn point");
            rig.SetOffset(startRotation, new Vector3(.3f, -.2f, .1f));
            rig.HeadTracked = false; // no fresh headset pose: a roll about the headset waits, a roll about a point does not
            rig.DriverRuns(40); // the last headset pose is over 300 ms old now
            var before = SeenPoint();
            var headBefore = rig.SeenHead;
            driver.SetTurn(30, 0, axis, 1f, 0);
            rig.DriverRuns(12);
            Check(rig.Rotation == startRotation && rig.TurnAppliedNow == 0, "A roll about the headset waits while there is no fresh headset pose");
            driver.StopTurn();
            rig.DriverRuns(2);
            Check(driver.SetTurn(31, 0, axis, 1.2f, 1f, point) && view.ReadInt32(716) == 65, "A roll about the point is written with pivot 65");
            double worst = 0, middle = -1;
            for (int step = 0; step < 120; step++)
            {
                rig.DriverRuns(1);
                worst = Math.Max(worst, Vector3.Distance(SeenPoint(), before));
                if (step == 44) middle = rig.TurnAppliedNow;
            }
            Check(worst < 5e-5 && Gap(Turned(startRotation, axis, 1.2f), rig.Rotation) < .01 && Math.Abs(rig.TurnAppliedNow - 1.2) < 1e-5 && middle > .3 && middle < .9 && Vector3.Distance(rig.SeenHead, headBefore) > .05f,
                $"A point roll with no headset pose: the point's seen position stays within {worst:0.000000} m through the whole roll, the rotation ends at start x axis-angle, it is eased (about {middle:0.00} rad at half time), the rest of the space turns");
            Check(view.ReadInt32(740) != 31, "No headset pose, no ack yet");
            rig.HeadTracked = true;
            rig.DriverRuns(2);
            Check(view.ReadInt32(740) == 31 && Math.Abs(view.ReadSingle(744) - 1.2f) < 1e-5f, "The ack reports the point roll's epoch and angle once the offset is published");
            // instant
            var rolled = rig.Rotation;
            before = SeenPoint();
            driver.SetTurn(32, 0, axis, -.7f, 0, point);
            rig.DriverRuns(2);
            Check(Vector3.Distance(SeenPoint(), before) < 5e-5f && Gap(Turned(rolled, axis, -.7f), rig.Rotation) < .01 && view.ReadInt32(740) == 32 && Math.Abs(view.ReadSingle(744) + .7f) < 1e-5f,
                "An instant point roll lands at once about the same point and acks it");
            // a point that is not finite or too far applies nothing; the limit itself is allowed; pivot 67 applies nothing (66 is the SET since turn version 4)
            driver.StopTurn();
            rig.DriverRuns(2);
            var held = rig.Rotation;
            Vector3[] bad = [new(float.NaN, 0, 0), new(0, float.PositiveInfinity, 0), new(100001, 0, 0), new(0, 0, -100001)];
            bool ignored = true;
            for (int i = 0; i < bad.Length; i++)
            {
                WriteBlock(40 + i, 65, bad[i], 1f, 0);
                rig.DriverRuns(3);
                ignored &= rig.Rotation == held;
            }
            WriteBlock(50, 67, point, 1f, 0);
            rig.DriverRuns(3);
            ignored &= rig.Rotation == held;
            Check(ignored, "A point that is not finite or beyond 100000 m, and pivot 67, apply nothing");
            WriteBlock(51, 65, new Vector3(100000, 0, -100000), 1f, 0);
            rig.DriverRuns(3);
            Check(Gap(Turned(held, axis, 1f), rig.Rotation) < .01, "A point on the limit (+-100000 m) is used");
            // another pivot does not look at the point
            driver.StopTurn();
            rig.DriverRuns(2);
            held = rig.Rotation;
            var headSeen = rig.SeenHead;
            WriteBlock(52, 0, new Vector3(float.NaN, 1e9f, 0), 1f, 0);
            rig.DriverRuns(3);
            Check(Gap(Turned(held, axis, 1f), rig.Rotation) < .01 && Vector3.Distance(rig.SeenHead, headSeen) < 5e-5f, "A roll about the headset ignores the point (even a bad one)");
            // a hold ends a point roll that is easing: nothing more lands, the ack keeps the angle really applied
            driver.StopTurn();
            rig.DriverRuns(2);
            driver.SetTurn(53, 0, axis, 1.2f, 1f, point);
            rig.DriverRuns(40);
            view.Write(4, 16 + 3);
            rig.DriverRuns(5);
            double stopped = rig.TurnAppliedNow;
            view.Write(4, 2);
            rig.DriverRuns(80);
            Check(stopped > .1 && stopped < 1.1 && rig.TurnAppliedNow == stopped && Math.Abs(view.ReadSingle(744) - stopped) < 1e-5 && view.ReadInt32(740) == 53, "A hold ends a point roll like any roll: it stays where it was, the ack keeps the angle");
            driver.StopTurn();
        }

        // The earlier driver (turn version 1, 748 bytes): rolls about the headset and devices work, a point does not.
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, channelBytes: 748))
        {
            var driver = rig.Channel!.Driver;
            var view = rig.Channel.View;
            rig.Tick();
            rig.Tick();
            Check(view.Capacity == 748 && driver.SupportsTurn && !driver.SupportsTurnPoint && driver.Outdated, "A turn version 1 driver on the rig: turn block, no turn point, older than the app");
            int sequence = view.ReadInt32(708);
            Check(!driver.SetTurn(60, 0, axis, 1f, 0, point) && view.ReadInt32(708) == sequence && view.ReadInt32(712) == 0, "SetTurn with a point writes nothing to it");
            Check(driver.SetTurn(61, 0, axis, 1f, 0) && view.ReadInt32(716) == 0, "SetTurn without a point still works");
            rig.DriverRuns(3);
            Check(Math.Abs(rig.TurnAppliedNow - 1) < 1e-6 && Gap(Turned(Quaternion.Identity, axis, 1f), rig.Rotation) < .01 && view.ReadInt32(740) == 61, "A normal roll about the headset runs on a turn version 1 driver and is acked");
            // pivot 65 written by a newer app means nothing there
            driver.StopTurn();
            rig.DriverRuns(2);
            var held = rig.Rotation;
            int next = view.ReadInt32(708) & ~1;
            view.Write(708, next + 1);
            view.Write(712, 62); view.Write(716, 65);
            view.Write(720, axis.X); view.Write(724, axis.Y); view.Write(728, axis.Z);
            view.Write(732, 1f); view.Write(736, 0f);
            view.Write(708, next + 2);
            rig.DriverRuns(3);
            Check(rig.Rotation == held, "Pivot 65 applies nothing on a turn version 1 driver");
        }
    }
}
