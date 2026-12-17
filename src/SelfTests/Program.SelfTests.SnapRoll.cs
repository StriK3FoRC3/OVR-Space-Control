// Self-tests: Snap Roll (TestSnapRoll). The pure core (axis, queue, epochs, ack / settle / give-up), and the live path on SmoothResetRig (the model of Driver.cpp with its turn block): rolls about every pivot, timing on the driver's clock,
// queue and settle, every refusal and every cancel path, glide / bob / every mode, settings and migration, the page, the wrist, Upright after rolls, Reset, Smooth Reset and the coordinates.
using System.Numerics;

internal static partial class Program
{
    // The topic is split into TestSnapRollCore / Cancel / Ui / Upright / Direction / Delay / Point / Absolute / Offset in the table of Program.SelfTests.cs (the runner puts the test clock back after each).

    private static SmoothResetRig SnapRig(TeleportMode mode = TeleportMode.SpaceDrag, bool bobbing = false, bool instant = false, DragPivot pivot = DragPivot.Headset, int ms = 500, int lag = 0, int turnVersion = 4)
    {
        var rig = new SmoothResetRig(mode, Quaternion.Identity, Vector3.Zero, bobbing: bobbing, turnVersion: turnVersion) { HeadLag = lag };
        rig.Window.ApplySavedForTest(rig.Window.SettingsNow with { SnapRollInstant = instant, SnapRollPivot = pivot, SnapRollMs = ms });
        rig.Tick();
        rig.Tick();
        return rig;
    }

    private static TrackedPose SnapPose(Vector3 position, bool tracked = true) =>
        new() { Matrix = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, position), Valid = (byte)(tracked ? 1 : 0), Connected = 1, TrackingResult = 200 };

    /// <summary>The horizontal part of the raw head's right: what a roll turns about (the calibration's up is +Y in these rigs).</summary>
    private static Vector3 SnapRightOf(Quaternion rawHead, Vector3? up = null)
    {
        var u = up ?? Vector3.UnitY;
        var right = Vector3.Transform(Vector3.UnitX, rawHead);
        return Vector3.Normalize(right - u * Vector3.Dot(right, u));
    }

    /// <summary>Ticks until no roll is running and none waits (null: it never ended). Returns the ticks it took.</summary>
    private static int? SnapRun(SmoothResetRig rig, int limit = 800)
    {
        for (int tick = 1; tick <= limit; tick++)
        {
            rig.Tick();
            if (!rig.Window.SnapRollerForTest.Busy) return tick;
        }
        return null;
    }

    private static void SnapPress(SmoothResetRig rig, params DashboardAction[] actions)
    {
        foreach (var action in actions) rig.Window.Act(action);
    }

    /// <summary>The epoch in the channel's turn block (0 = no roll, also for a channel without the block).</summary>
    private static int SnapBlockEpoch(SmoothResetRig rig) => rig.Channel is { } channel && channel.View.Capacity >= 748 ? channel.View.ReadInt32(712) : 0;

    private static Quaternion SnapQuarter(Vector3 axis, float degrees) => Quaternion.CreateFromAxisAngle(axis, degrees * MathF.PI / 180f);
    /// <summary>The angle between two rotations is under <paramref name="toleranceRad"/> (1e-3 rad = 0.06 degree; the angle is taken from the difference's vector part, which stays exact for small angles where 1 - |dot| does not).</summary>
    private static bool SnapSame(Quaternion a, Quaternion b, float toleranceRad = 1e-3f)
    {
        var d = Quaternion.Normalize(a) * Quaternion.Conjugate(Quaternion.Normalize(b));
        return 2 * Math.Atan2(Math.Sqrt((double)d.X * d.X + (double)d.Y * d.Y + (double)d.Z * d.Z), Math.Abs((double)d.W)) < toleranceRad;
    }
    private static Quaternion SnapSeenOrientation(SmoothResetRig rig) => Quaternion.Normalize(rig.Rotation * rig.RawOrientation);

    // The pure core: roll sign, axis, epochs, queue, ack / settle / give-up.
    private static void SnapRollCoreChecks()
    {
        Check(MathF.Abs(SnapRoller.Radians(90, true) + MathF.PI / 2) < 1e-6f && MathF.Abs(SnapRoller.Radians(45, false) - MathF.PI / 4) < 1e-6f && SnapRoller.Radians(45, true) < 0 && SnapRoller.Radians(90, false) > 0,
            "Roll forward is a negative turn about the right axis, roll back a positive one (45 and 90 degrees)");

        // Axis: the user's own right with the up part taken out; the sideways head uses the facing; degenerate cases are refused.
        var up = Vector3.UnitY;
        foreach (var head in new[] { Quaternion.Identity, Quaternion.CreateFromYawPitchRoll(.9f, 0, 0), Quaternion.CreateFromYawPitchRoll(-2.2f, .7f, 0), Quaternion.CreateFromYawPitchRoll(.3f, -1.1f, .2f) })
        {
            var axis = SnapRoller.Axis(Vector3.Transform(Vector3.UnitX, head), -Vector3.Transform(Vector3.UnitZ, head), up);
            var expected = SnapRightOf(head);
            Check(axis is { } a && a.Length() > .9999f && MathF.Abs(a.Y) < 1e-5f && Vector3.Distance(a, expected) < 1e-4f, "The roll axis is the head's right with the height taken out (yawed, pitched and slightly rolled heads)");
        }
        var tiltedUp = Vector3.Normalize(new Vector3(.3f, 1, -.2f));
        var tiltedHead = Quaternion.CreateFromYawPitchRoll(.6f, .2f, 0);
        var tiltedAxis = SnapRoller.Axis(Vector3.Transform(Vector3.UnitX, tiltedHead), -Vector3.Transform(Vector3.UnitZ, tiltedHead), tiltedUp);
        Check(tiltedAxis is { } ta && MathF.Abs(Vector3.Dot(ta, tiltedUp)) < 1e-5f && Vector3.Distance(ta, SnapRightOf(tiltedHead, tiltedUp)) < 1e-4f, "The roll axis is horizontal for the calibration's up, not for raw Y");
        var sideways = Quaternion.CreateFromYawPitchRoll(.4f, 0, 85f * MathF.PI / 180f); // the head on its ear: its right is nearly vertical
        var facing = -Vector3.Transform(Vector3.UnitZ, sideways);
        var fallback = SnapRoller.Axis(Vector3.Transform(Vector3.UnitX, sideways), facing, up);
        var level = Vector3.Normalize(new Vector3(facing.X, 0, facing.Z));
        Check(fallback is { } fb && Vector3.Distance(fb, Vector3.Normalize(Vector3.Cross(level, up))) < 1e-4f && MathF.Abs(fb.Y) < 1e-5f,
            "A head tilted sideways rolls about the right of where it faces instead");
        Check(SnapRoller.Axis(up, up, up) is null && SnapRoller.Axis(Vector3.Zero, Vector3.UnitZ, up) is null && SnapRoller.Axis(Vector3.UnitX, Vector3.UnitZ, Vector3.Zero) is null && SnapRoller.Axis(new Vector3(float.NaN, 0, 0), Vector3.UnitZ, up) is null,
            "An axis that cannot be made (right and facing both vertical, no right, no up, not a number) is refused");

        // Epochs: never 0, never repeated (also across the wrap), a new run starts from its own seed.
        var epochs = new SnapRoller(0x3FFFFFFD);
        var seen = new HashSet<int>();
        bool never0 = true, distinct = true;
        for (int i = 0; i < 20; i++)
        {
            int epoch = epochs.NextEpoch();
            never0 &= epoch != 0 && epoch > 0;
            distinct &= seen.Add(epoch);
        }
        Check(never0 && distinct && new SnapRoller(0).Epoch != 0 && new SnapRoller(-1).Epoch != 0 && new SnapRoller(int.MaxValue).Epoch != 0 && new SnapRoller(7).Epoch != new SnapRoller(8).Epoch,
            "Epochs are never 0 and never repeat (also across the wrap), and the counter starts from a seed");

        // The state machine: start, wait for the ack (right epoch and angle), settle for three fresh headset publishes, next roll; refusal and give-up.
        (int Pivot, Vector3 Axis)? Begin() => (3, Vector3.UnitX);
        var roller = new SnapRoller(100);
        bool queueCap = true;
        for (int i = 0; i < SnapRoller.MaxQueued; i++) queueCap &= roller.Roll(-1);
        queueCap &= !roller.Roll(-1) && roller.Queued == SnapRoller.MaxQueued;
        roller.Stop();
        roller.Roll(SnapRoller.Radians(90, true));
        roller.Roll(SnapRoller.Radians(45, false));
        var ev = roller.Step(1000, 10, false, 0, 0, 500, Begin, out var first);
        bool started = ev == SnapRollEvent.Started && first.Epoch == roller.Epoch && first.Epoch != 0 && first.Pivot == 3 && first.Axis == Vector3.UnitX && MathF.Abs(first.Angle + MathF.PI / 2) < 1e-6f && first.Seconds == .5f && roller.Running && roller.Queued == 1;
        bool waits = roller.Step(1100, 12, true, 0, 0, 500, Begin, out _) == SnapRollEvent.None && roller.Step(1100, 12, true, first.Epoch + 1, first.Angle, 500, Begin, out _) == SnapRollEvent.None &&
            roller.Step(1100, 12, true, first.Epoch, first.Angle * .5f, 500, Begin, out _) == SnapRollEvent.None && roller.Step(1100, 12, false, first.Epoch, first.Angle, 500, Begin, out _) == SnapRollEvent.None && roller.Running;
        bool acked = roller.Step(1600, 20, true, first.Epoch, first.Angle, 500, Begin, out _) == SnapRollEvent.None && roller.Settling && !roller.Running;
        bool settles = roller.Step(1610, 21, true, first.Epoch, first.Angle, 500, Begin, out _) == SnapRollEvent.None && roller.Step(1620, 22, true, first.Epoch, first.Angle, 500, Begin, out _) == SnapRollEvent.None && roller.Settling;
        ev = roller.Step(1630, 23, true, first.Epoch, first.Angle, 500, Begin, out var second);
        bool next = ev == SnapRollEvent.Started && second.Epoch != first.Epoch && second.Epoch != 0 && MathF.Abs(second.Angle - MathF.PI / 4) < 1e-6f && roller.Queued == 0;
        Check(queueCap && started && waits && acked && settles && next, "The core starts a roll, waits for the ack with its epoch and angle, settles for three publishes, then starts the next one with a new epoch");
        bool giveUpLate = roller.Step(1630 + 1500, 24, false, 0, 0, 500, Begin, out _) == SnapRollEvent.None; // 500 ms planned + 1000 ms: not yet past it
        bool gaveUp = roller.Step(1630 + 1501, 24, false, 0, 0, 500, Begin, out _) == SnapRollEvent.GaveUp && !roller.Busy;
        roller.Roll(-1);
        var instant = roller.Step(5000, 30, false, 0, 0, 0, Begin, out var instantStart);
        bool instantGives = instant == SnapRollEvent.Started && instantStart.Seconds == 0 && roller.Step(5000 + 1000, 30, false, 0, 0, 0, Begin, out _) == SnapRollEvent.None && roller.Step(5000 + 1001, 30, false, 0, 0, 0, Begin, out _) == SnapRollEvent.GaveUp;
        roller.Roll(-1);
        roller.Roll(-1);
        bool refused = roller.Step(9000, 40, false, 0, 0, 500, () => null, out _) == SnapRollEvent.Refused && !roller.Busy && roller.Queued == 0;
        roller.Roll(-1);
        roller.Step(9100, 41, false, 0, 0, 500, Begin, out _);
        roller.Stop();
        Check(giveUpLate && gaveUp && instantGives && refused && !roller.Busy && !roller.Running, "An ack that is not complete 1000 ms after the planned end gives up (an instant roll too), an unreadable pivot drops the roll and the queue, Stop clears everything");
    }

    // Live: forward / back, 90 / 45, every pivot, the sums, body-relative and calibration-up axis.
    private static void SnapRollRollChecks()
    {
        // Forward 90 about the headset: the head's up ends where it faced, its forward points down, the seen head does not move at any pose.
        using (var rig = SnapRig())
        {
            var before = SnapSeenOrientation(rig);
            Vector3 headBefore = rig.SeenHead, forwardBefore = Vector3.Transform(-Vector3.UnitZ, before), upBefore = Vector3.Transform(Vector3.UnitY, before);
            SnapPress(rig, DashboardAction.WristRollForward90);
            int? ticks = SnapRun(rig);
            var after = SnapSeenOrientation(rig);
            var right = SnapRightOf(rig.RawOrientation);
            bool headFixed = rig.Poses.All(pose => Vector3.Distance(pose.Head, headBefore) < 1e-4f);
            Check(ticks is not null && SnapSame(rig.Rotation, SnapQuarter(right, -90)) && headFixed && Vector3.Distance(Vector3.Transform(Vector3.UnitY, after), forwardBefore) < 1e-4f &&
                Vector3.Distance(Vector3.Transform(-Vector3.UnitZ, after), -upBefore) < 1e-4f && rig.Channel!.View.ReadInt32(4) != 0 && rig.Window.ReadyTextsForTest().Ready != "",
                $"Roll forward 90 about the headset: the head's up ends where it faced, its forward points down, the head stays put at every pose (ticks {ticks})");
            Check(rig.Channel!.View.ReadInt32(712) == rig.Window.SnapRollerForTest.Epoch && rig.Channel.View.ReadInt32(716) == 0 && Vector3.Distance(new(rig.Channel.View.ReadSingle(720), rig.Channel.View.ReadSingle(724), rig.Channel.View.ReadSingle(728)), right) < 1e-4f &&
                MathF.Abs(rig.Channel.View.ReadSingle(732) + MathF.PI / 2) < 1e-5f && MathF.Abs(rig.Channel.View.ReadSingle(736) - .5f) < 1e-6f,
                "The block holds the epoch, pivot 0 (headset), the raw right axis, -90 degrees and 0.5 s");
        }

        // The sums: 2 x forward 90 upside down, 4 x level, forward then back level, 8 x 45 level (offset rotation back within 1e-4 rad), back is the other way.
        foreach (var (name, actions, degrees) in new (string, DashboardAction[], float)[]
        {
            ("2 x Roll forward 90", [DashboardAction.WristRollForward90, DashboardAction.WristRollForward90], 180),
            ("4 x Roll forward 90", [.. Enumerable.Repeat(DashboardAction.WristRollForward90, 4)], 0),
            ("Roll forward 90 then back 90", [DashboardAction.WristRollForward90, DashboardAction.WristRollBack90], 0),
            ("8 x Roll forward 45", [.. Enumerable.Repeat(DashboardAction.WristRollForward45, 4)], 180),
            ("Roll back 45 then back 90", [DashboardAction.WristRollBack45, DashboardAction.WristRollBack90], 135),
        })
        {
            using var rig = SnapRig(instant: true);
            var seenBefore = SnapSeenOrientation(rig);
            Vector3 headBefore = rig.SeenHead;
            SnapPress(rig, actions);
            int? ticks = SnapRun(rig);
            var right = SnapRightOf(rig.RawOrientation);
            float sign = actions[0] is DashboardAction.WristRollBack45 or DashboardAction.WristRollBack90 ? 1 : -1;
            bool same = degrees == 0 ? RotationDegrees(rig.Rotation) < .0057 && rig.Translation.Length() < 1e-3f : SnapSame(rig.Rotation, SnapQuarter(right, sign * degrees));
            Check(ticks is not null && same && Vector3.Distance(rig.SeenHead, headBefore) < 1e-3f, $"{name} ends at {degrees} degrees about the head's right (rotation {RotationDegrees(rig.Rotation):0.000} degrees, ticks {ticks})");
        }
        using (var rig = SnapRig(instant: true))
        {
            SnapPress(rig, [.. Enumerable.Repeat(DashboardAction.WristRollForward45, 4)]);
            SnapRun(rig);
            SnapPress(rig, [.. Enumerable.Repeat(DashboardAction.WristRollForward45, 4)]);
            SnapRun(rig);
            Check(RotationDegrees(rig.Rotation) < .0057 && rig.Translation.Length() < 1e-3f, $"8 x Roll forward 45 is level again (offset rotation {RotationDegrees(rig.Rotation) * MathF.PI / 180:0.000000} rad)");
        }

        // Body-relative: with a 3D tilt already in the driver the roll is still about the user's own right (the raw head's), turned on top of it.
        using (var rig = SnapRig(instant: true))
        {
            var tilt = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(.4f, .2f, -1)), 55f * MathF.PI / 180f);
            rig.SetOffset(tilt, new Vector3(.3f, -.1f, .5f));
            rig.Tick();
            Vector3 head = rig.SeenHead;
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            Check(SnapSame(rig.Rotation, Quaternion.Normalize(tilt * SnapQuarter(SnapRightOf(rig.RawOrientation), -90))) && Vector3.Distance(rig.SeenHead, head) < 1e-3f,
                "With a tilt in the driver the roll is about the user's own right axis (the raw head's), on top of the tilt, and the head stays");
        }

        // The calibration's up, not raw Y: the axis has no part along it.
        using (var rig = SnapRig(instant: true))
        {
            var tiltedOrigin = Matrix34.FromBasis(Vector3.Normalize(new Vector3(1, .1f, 0)), Vector3.Normalize(new Vector3(-.1f, 1, .3f)), Vector3.Normalize(Vector3.Cross(Vector3.Normalize(new Vector3(1, .1f, 0)), Vector3.Normalize(new Vector3(-.1f, 1, .3f)))), Vector3.Zero);
            rig.Calibration = new CalibrationSnapshot(tiltedOrigin, rig.Calibration.Corners);
            var calibrationUp = Vector3.Normalize(tiltedOrigin.Rotate(Vector3.UnitY));
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            Check(SnapSame(rig.Rotation, SnapQuarter(SnapRightOf(rig.RawOrientation, calibrationUp), -90)) && !SnapSame(rig.Rotation, SnapQuarter(SnapRightOf(rig.RawOrientation), -90), .01f),
                "The axis is horizontal for the calibration's up (the one Upright uses), so Upright undoes a roll exactly");
        }

        // A head on its ear: the axis comes from where it faces.
        using (var rig = SnapRig(instant: true))
        {
            rig.RawOrientation = Quaternion.CreateFromYawPitchRoll(.4f, 0, 85f * MathF.PI / 180f);
            rig.Tick();
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            var facing = -Vector3.Transform(Vector3.UnitZ, rig.RawOrientation);
            var expected = Vector3.Normalize(Vector3.Cross(Vector3.Normalize(new Vector3(facing.X, 0, facing.Z)), Vector3.UnitY));
            Check(SnapSame(rig.Rotation, SnapQuarter(expected, -90)), "A roll with the head on its ear is about the right of the head's facing");
        }

        // A controller or a tracker as the pivot: its seen point stays at every pose, the head moves.
        foreach (var (name, pivot, index) in new[] { ("the left controller", DragPivot.LeftController, 1), ("the right controller", DragPivot.RightController, 2), ("tracker 3", DragPivot.FirstTracker + 2, 5) })
        {
            using var rig = SnapRig(pivot: pivot);
            rig.SetDevice(index, new Vector3(.8f, 1.1f, -.6f));
            rig.Tick();
            var seenDevice = rig.PivotPose(pivot).Pose.Matrix.Position;
            Vector3 head = rig.SeenHead;
            SnapPress(rig, DashboardAction.WristRollForward90);
            float worst = 0;
            int? ticks = null;
            for (int tick = 1; tick <= 400 && ticks is null; tick++)
            {
                rig.Tick();
                worst = MathF.Max(worst, Vector3.Distance(rig.PivotPose(pivot).Pose.Matrix.Position, seenDevice));
                if (!rig.Window.SnapRollerForTest.Busy) ticks = tick;
            }
            Check(ticks is not null && worst < 1e-4f && Vector3.Distance(rig.SeenHead, head) > .3f && rig.Channel!.View.ReadInt32(716) == index + 1 && SnapSame(rig.Rotation, SnapQuarter(SnapRightOf(rig.RawOrientation), -90)),
                $"Roll about {name}: its seen point stays within {worst * 1000:0.000} mm at every pose, the head moves {Vector3.Distance(rig.SeenHead, head):0.00} m, the block names device {index} + 1");
        }
    }

    // Timing: the driver eases it on its own clock (smoothstep), also with an app that stalls; instant is one step.
    private static void SnapRollTimingChecks()
    {
        using (var rig = SnapRig(ms: 800))
        {
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            int startPose = rig.Poses.FindIndex(pose => RotationDegrees(pose.Rotation) > 1e-4);
            double t0 = rig.Poses[startPose - 1].Time;
            double worst = 0;
            foreach (var pose in rig.Poses.Skip(startPose - 1))
            {
                double progress = Math.Clamp((pose.Time - t0) / .8, 0, 1);
                worst = Math.Max(worst, Math.Abs(RotationDegrees(pose.Rotation) - 90 * progress * progress * (3 - 2 * progress)));
            }
            var half = rig.Poses.First(pose => pose.Time >= t0 + .4);
            Check(worst < .05 && Math.Abs(RotationDegrees(half.Rotation) - 45) < 1.5, $"A smooth 800 ms roll follows the smoothstep on the driver's clock (worst {worst:0.000} degrees, half way {RotationDegrees(half.Rotation):0.0} degrees)");
        }
        using (var rig = SnapRig())
        {
            // The app writes the block once and then stalls (no tick for 700 ms): the driver finishes by itself.
            SnapPress(rig, DashboardAction.WristRollForward90);
            rig.Tick();
            rig.DriverRuns(70);
            bool doneByDriver = RotationDegrees(rig.Rotation) > 89.99;
            var ack = rig.Window.SnapRollerForTest;
            SnapRun(rig);
            Check(doneByDriver && rig.Channel!.View.ReadInt32(740) == ack.Epoch && MathF.Abs(rig.Channel.View.ReadSingle(744) + MathF.PI / 2) < 1e-5f,
                "A roll finishes on the driver's clock while the app stalls for 700 ms, and the ack shows its epoch and angle");
        }
        using (var rig = SnapRig())
        {
            SnapPress(rig, DashboardAction.WristRollForward90);
            for (int tick = 0; tick < 10; tick++) rig.Tick(ms: 400); // an app that only ticks every 400 ms
            Check(!rig.Window.SnapRollerForTest.Busy && RotationDegrees(rig.Rotation) > 89.99, "An app that ticks every 400 ms still gets the whole roll");
        }
        using (var rig = SnapRig(instant: true))
        {
            SnapPress(rig, DashboardAction.WristRollForward90);
            rig.Tick();
            rig.DriverRuns(2);
            Check(RotationDegrees(rig.Rotation) > 89.99 && rig.Channel!.View.ReadSingle(736) == 0, "An instant roll is applied by the first headset pose after it is written");
        }
    }

    // Queue, settle and epochs through the window.
    private static void SnapRollQueueChecks()
    {
        using (var rig = SnapRig(instant: true))
        {
            SnapPress(rig, [.. Enumerable.Repeat(DashboardAction.WristRollForward45, 15), DashboardAction.WristRollForward90, .. Enumerable.Repeat(DashboardAction.WristRollForward45, 2)]);
            int queued = rig.Window.SnapRollerForTest.Queued;
            SnapRun(rig);
            Check(queued == SnapRoller.MaxQueued && SnapRoller.MaxQueued == 16 && SnapSame(rig.Rotation, SnapQuarter(SnapRightOf(rig.RawOrientation), -765)), $"The queue holds sixteen presses (queued {queued}): the two after them are ignored, 15 x 45 + 90 is 765 degrees");
        }
        // An instant roll followed by a queued one: the SteamVR head pose of the app is two publishes behind; the next roll still turns about the right axis (it reads it after the settle).
        using (var rig = SnapRig(instant: true, lag: 2))
        {
            SnapPress(rig, DashboardAction.WristRollForward90, DashboardAction.WristRollForward90);
            int? ticks = SnapRun(rig);
            Check(ticks is not null && SnapSame(rig.Rotation, SnapQuarter(SnapRightOf(rig.RawOrientation), -180)),
                "An instant roll followed by a queued one turns about the right axis even when the app's head pose is two publishes old (the settle)");
        }
        using (var rig = SnapRig(instant: false, lag: 2, turnVersion: 2)) // an old driver (turn version 2) cannot join: separate rolls
        {
            SnapPress(rig, DashboardAction.WristRollForward90, DashboardAction.WristRollBack45, DashboardAction.WristRollForward45);
            var epochs = new List<int>();
            for (int tick = 0; tick < 800 && (rig.Window.SnapRollerForTest.Busy || tick < 3); tick++)
            {
                rig.Tick();
                int epoch = rig.Channel!.View.ReadInt32(712);
                if (epoch != 0 && (epochs.Count == 0 || epochs[^1] != epoch)) epochs.Add(epoch);
            }
            Check(epochs.Count == 3 && epochs.Distinct().Count() == 3 && epochs.All(epoch => epoch != 0) && epochs[0] < epochs[1] && epochs[1] < epochs[2] && SnapSame(rig.Rotation, SnapQuarter(SnapRightOf(rig.RawOrientation), -90)),
                $"Three queued smooth rolls run one after another with three different epochs ({string.Join(", ", epochs)}) and add up to forward 90");
        }
    }

    // Every refusal and its text; nothing moves.
    private static void SnapRollRefusalChecks()
    {
        const string noDriver = "Snap Roll needs the SteamVR driver (install it in Settings, then restart SteamVR).", oldDriver = "Snap Roll needs the updated driver. Restart SteamVR.";
        Check(MainWindow.SnapRollRefusal(false, false, false, false, false, false, false) == noDriver && MainWindow.SnapRollRefusal(true, false, false, false, false, false, false) == oldDriver &&
            MainWindow.SnapRollRefusal(true, true, true, false, false, false, false) == "Wait until the space is turned back." && MainWindow.SnapRollRefusal(true, true, false, true, false, false, false) == "Wait until the space is turned back." &&
            MainWindow.SnapRollRefusal(true, true, false, false, true, false, false) == "Wait until the flight back has landed." && MainWindow.SnapRollRefusal(true, true, false, false, false, true, false) == "Release Action to roll." &&
            MainWindow.SnapRollRefusal(true, true, false, false, false, false, true) == "Stop the pattern to roll." && MainWindow.SnapRollRefusal(true, true, false, false, false, false, false) is null,
            "The refusal table: no driver, old driver, a gimmick turning back or levelling, Smooth Reset flying, Action held, a Custom pattern playing; otherwise allowed");

        void Refused(string name, SmoothResetRig rig, string text, int ticks = 20, bool held = false, bool fixedRotation = true)
        {
            var before = rig.Rotation;
            var plain = rig.Window.SnapRollerForTest;
            SnapPress(rig, DashboardAction.WristRollForward90);
            string said = rig.Window.ReadyTextsForTest().Ready;
            for (int tick = 0; tick < ticks; tick++) rig.Tick(held ? PadHeld() : default);
            Check(said == text && !plain.Busy && (!fixedRotation || rig.Rotation == before) && SnapBlockEpoch(rig) == 0, $"{name}: refused with \"{text}\" and nothing moves (said \"{said}\")");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, withDriver: false)) Refused("No driver", rig, noDriver);
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, legacyDriver: true))
        {
            Check(rig.Channel!.Driver.Outdated && !rig.Channel.Driver.SupportsTurn, "A 636 byte version 2 driver is Outdated and has no turn block");
            Refused("An older driver (version 2)", rig, oldDriver);
        }
        using (var channel = new FlightStandIn(704, 3))
        {
            Check(channel.Driver.Ready && channel.Driver.SupportsHandover && !channel.Driver.SupportsTurn && channel.Driver.Outdated, "A 704 byte version 3 driver (no turn block) is Outdated now");
            using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, channelBytes: 704);
            Refused("A 704 byte driver without the turn block", rig, oldDriver);
        }
        using (var rig = SnapRig()) { rig.HeadTracked = false; Refused("Head untracked", rig, "Can't roll: the headset is not tracked."); }
        using (var rig = SnapRig(pivot: DragPivot.FirstTracker)) Refused("A tracker that is not connected", rig, "Can't roll: tracker 1 is not connected.");
        using (var rig = SnapRig(pivot: DragPivot.LeftController)) { rig.SetDevice(1, new Vector3(.5f, 1, 0), tracked: false); Refused("A controller that is not tracked", rig, "Can't roll: the left controller is not tracked."); }
        using (var rig = SnapRig(pivot: DragPivot.RightController)) Refused("A controller that is not there", rig, "Can't roll: the right controller is not tracked.");
        using (var rig = SnapRig(TeleportMode.SpaceDrag3D))
        {
            ulong held = 0;
            rig.Window.HoldForTest = origin => held = origin;
            rig.Tick(PadPressed());
            rig.Tick(PadHeld());
            Refused("Action held (3D Space Drag)", rig, "Release Action to roll.", held: true);
        }
        using (var rig = SnapRig()) { rig.Window.StartCustomPlaybackForTest(new SavedPattern([Vector3.Zero, Vector3.UnitX], 1000)); Refused("A Custom pattern playing", rig, "Stop the pattern to roll.", ticks: 0); }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, SmoothTurned, SmoothFar))
        {
            rig.Tick();
            rig.Window.Act(DashboardAction.WristSmoothReset);
            rig.Tick();
            Check(rig.Window.SmoothResetRunning, "A Smooth Reset flight is started for the refusal");
            Refused("Smooth Reset flying", rig, "Wait until the flight back has landed.", fixedRotation: false); // the flight itself moves the offset
        }
        // A gimmick that is on: the buttons are greyed and a press does nothing at all (no text).
        using (var rig = SnapRig())
        {
            rig.Window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
            rig.Tick();
            rig.Window.SetReadyTextsForTest("before");
            var plain = rig.Window.SnapRollerForTest;
            SnapPress(rig, DashboardAction.WristRollForward90);
            for (int tick = 0; tick < 10; tick++) rig.Tick();
            Check(rig.Window.IsGimmickOn && !plain.Busy && rig.Window.ReadyTextsForTest().Ready == "before" && rig.Rotation == Quaternion.Identity && SnapBlockEpoch(rig) == 0,
                "With a gimmick on a Roll press does nothing at all, silently (the buttons are greyed)");
        }
    }
}
