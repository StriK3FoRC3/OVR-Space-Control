// Self-tests: Snap Roll's Offset down (cm) (SnapRollOffsetChecks, called by TestSnapRoll): the stepper rule, the raw point N cm straight below the headset along the real up (also Floor, a tilted / moved driver offset, earlier rolls,
// a head that walks between queued rolls), offset 0 = the old bytes, a controller / tracker Rotation point ignoring it, the older driver, Instant and the delay, Upright and Reset, unreadable reads, the setting, the page row and its text fit.
using System.Numerics;

internal static partial class Program
{
    private const string SnapOffsetOldDriverText = "The offset needs the updated driver. Restart SteamVR.";

    private static void SnapRollOffsetChecks()
    {
        SnapOffsetPureChecks();
        SnapOffsetPointChecks();
        SnapOffsetFloorChecks();
        SnapOffsetFrameChecks();
        SnapOffsetBehaviourChecks();
        SnapOffsetDriverChecks();
        SnapOffsetSettingsChecks();
        SnapOffsetPageChecks();
    }

    private static Vector3 SnapBlockPoint(SmoothResetRig rig)
    {
        var view = rig.Channel!.View;
        return new(view.ReadSingle(748), view.ReadSingle(752), view.ReadSingle(756));
    }

    private static List<int> SnapBlockWords(SmoothResetRig rig)
    {
        var view = rig.Channel!.View;
        var words = new List<int>();
        for (int at = 704; at < 760; at += 4)
            if (at != 712 && at != 740) words.Add(view.ReadInt32(at)); // the epochs count up for the whole run: the rest of the block is what is compared
        return words;
    }

    // The stepper rule and the clamps (pure).
    private static void SnapOffsetPureChecks()
    {
        int floor = AppSettings.SnapRollOffsetFloor;
        bool consts = floor == -1 && AppSettings.DefaultSnapRollOffsetCm == 0 && AppSettings.MaxSnapRollOffsetCm == 300;
        bool steps = MainWindow.StepSnapRollOffset(floor, true) == 0 && MainWindow.StepSnapRollOffset(0, true) == 1 && MainWindow.StepSnapRollOffset(0, false) == floor && MainWindow.StepSnapRollOffset(floor, false) == floor &&
            MainWindow.StepSnapRollOffset(1, false) == 0 && MainWindow.StepSnapRollOffset(299, true) == 300 && MainWindow.StepSnapRollOffset(300, true) == 300 && MainWindow.StepSnapRollOffset(300, false) == 299;
        int value = floor, ups = 0;
        while (MainWindow.StepSnapRollOffset(value, true) != value) { value = MainWindow.StepSnapRollOffset(value, true); ups++; }
        bool walk = value == 300 && ups == 301;
        bool clamps = MainWindow.ClampSnapRollOffset(-5) == floor && MainWindow.ClampSnapRollOffset(-1) == floor && MainWindow.ClampSnapRollOffset(0) == 0 && MainWindow.ClampSnapRollOffset(150) == 150 && MainWindow.ClampSnapRollOffset(300) == 300 &&
            MainWindow.ClampSnapRollOffset(301) == 300 && MainWindow.ClampSnapRollOffset(900) == 300 && MainWindow.ClampSnapRollOffset(int.MinValue) == floor && MainWindow.ClampSnapRollOffset(int.MaxValue) == 300;
        bool texts = DashboardPanel.SnapRollOffsetText(floor) == "Floor" && DashboardPanel.SnapRollOffsetText(0) == "0" && DashboardPanel.SnapRollOffsetText(300) == "300" && DashboardPanel.SnapRollOffsetText(-7) == "Floor";
        Check(consts && steps && walk && clamps && texts, "The Offset down steps are Floor, 0, 1 ... 300 (Down from 0 gives Floor, Down from Floor stays, Up from Floor gives 0, Up stops at 300: 301 steps up), the clamps and the value texts");
    }

    // Live: N cm below the headset. The raw point N cm straight below the head keeps its seen position through an eased roll and at its end; the head moves on an arc of radius N cm (the owner's example head, Absolute off and on).
    private static void SnapOffsetPointChecks()
    {
        foreach (bool absolute in new[] { false, true })
            foreach (int cm in new[] { 1, 20, 80, 300 })
                foreach (var direction in cm == 80 ? Enum.GetValues<SnapRollDirection>() : [SnapRollDirection.ForwardBack])
                {
                    using var rig = SnapAbsRig(direction, instant: false, absolute: absolute, owner: true, offsetCm: cm);
                    float radius = cm / 100f;
                    Vector3 raw = rig.RawHead, point = raw - Vector3.UnitY * radius, seenPoint = SnapSeenPoint(rig, point);
                    SnapPress(rig, DashboardAction.WristRollForward90);
                    float worst = 0, arc = 0;
                    int? ticks = null;
                    for (int tick = 1; tick <= 400 && ticks is null; tick++)
                    {
                        rig.Tick();
                        worst = MathF.Max(worst, Vector3.Distance(SnapSeenPoint(rig, point), seenPoint));
                        arc = MathF.Max(arc, MathF.Abs(Vector3.Distance(rig.SeenHead, SnapSeenPoint(rig, point)) - radius));
                        if (!rig.Window.SnapRollerForTest.Busy) ticks = tick;
                    }
                    // A turn about that point puts the head at the point's seen position plus the turned arm; a vertical arm turned 90 degrees about a horizontal axis moves the head r * sqrt 2 (Turn: about the vertical, the head stays).
                    var expectedHead = seenPoint + Vector3.Transform(raw - point, rig.Rotation);
                    float moved = Vector3.Distance(rig.SeenHead, raw), chord = direction == SnapRollDirection.Turn ? 0 : radius * MathF.Sqrt(2);
                    Check(ticks is not null && ticks > 30 && worst < 1e-3f && arc < 1e-3f && MathF.Abs(moved - chord) < 2e-3f && Vector3.Distance(rig.SeenHead, expectedHead) < 1e-3f && MathF.Abs((float)RotationDegrees(rig.Rotation) - 90) < .05f &&
                        rig.Channel!.View.ReadInt32(716) == 65 && Vector3.Distance(SnapBlockPoint(rig), point) < 1e-5f,
                        $"Offset {cm} cm, {direction}, Absolute {(absolute ? "on" : "off")}: the point {cm} cm below the head stays within {worst * 1000:0.000} mm through the roll, the head moved {moved:0.000} m on an arc of radius {radius:0.00} m (off by {arc * 1000:0.000} mm), the block has pivot 65 and the point");
                }
    }

    // Floor: the point on the floor straight below the head, whatever the head height is; a head below the floor keeps the point at the head.
    private static void SnapOffsetFloorChecks()
    {
        foreach (bool absolute in new[] { false, true })
        {
            foreach (float height in new[] { 1.2f, 1.8f })
            {
                using var rig = SnapAbsRig(SnapRollDirection.ForwardBack, instant: false, absolute: absolute, owner: true, offsetCm: AppSettings.SnapRollOffsetFloor);
                rig.RawHead = new Vector3(rig.RawHead.X, height, rig.RawHead.Z);
                rig.Tick();
                rig.Tick();
                Vector3 raw = rig.RawHead, point = new(raw.X, 0, raw.Z), seenPoint = SnapSeenPoint(rig, point);
                SnapPress(rig, DashboardAction.WristRollForward90);
                float worst = 0, arc = 0;
                int? ticks = null;
                for (int tick = 1; tick <= 400 && ticks is null; tick++)
                {
                    rig.Tick();
                    worst = MathF.Max(worst, Vector3.Distance(SnapSeenPoint(rig, point), seenPoint));
                    arc = MathF.Max(arc, MathF.Abs(Vector3.Distance(rig.SeenHead, SnapSeenPoint(rig, point)) - height));
                    if (!rig.Window.SnapRollerForTest.Busy) ticks = tick;
                }
                Check(ticks is not null && worst < 1e-3f && arc < 1e-3f && Vector3.Distance(SnapBlockPoint(rig), point) < 1e-5f && rig.Channel!.View.ReadInt32(716) == 65 && MathF.Abs(Vector3.Distance(rig.SeenHead, raw) - height * MathF.Sqrt(2)) < 2e-3f,
                    $"Floor, head at {height:0.0} m, Absolute {(absolute ? "on" : "off")}: the point on the floor below the head stays within {worst * 1000:0.000} mm, the head swings on an arc of radius {height:0.0} m (feet at the floor)");
            }

            // The play space origin is the floor: an origin at 5 cm puts the point there.
            using (var rig = SnapAbsRig(SnapRollDirection.ForwardBack, instant: true, absolute: absolute, offsetCm: AppSettings.SnapRollOffsetFloor))
            {
                SnapAbsInstall(rig, SnapAbsCalibration(.4f, new Vector3(.3f, .05f, -.2f)));
                Vector3 raw = rig.RawHead, point = new(raw.X, .05f, raw.Z), seenPoint = SnapSeenPoint(rig, point);
                SnapPress(rig, DashboardAction.WristRollForward90);
                SnapRun(rig);
                Check(Vector3.Distance(SnapBlockPoint(rig), point) < 1e-5f && Vector3.Distance(SnapSeenPoint(rig, point), seenPoint) < 1e-3f, $"Floor with the play space origin 5 cm above zero (Absolute {(absolute ? "on" : "off")}): the point is at the origin's height");
            }

            // A head below the floor: the point is the head, nothing moves it.
            using (var rig = SnapAbsRig(SnapRollDirection.ForwardBack, instant: false, absolute: absolute, offsetCm: AppSettings.SnapRollOffsetFloor))
            {
                rig.RawHead = new Vector3(.1f, -.1f, -.3f);
                rig.Tick();
                rig.Tick();
                Vector3 head = rig.SeenHead;
                SnapPress(rig, DashboardAction.WristRollForward90);
                float worst = 0;
                for (int tick = 0; tick < 400 && (tick == 0 || rig.Window.SnapRollerForTest.Busy); tick++)
                {
                    rig.Tick();
                    worst = MathF.Max(worst, Vector3.Distance(rig.SeenHead, head));
                }
                Check(!rig.Window.SnapRollerForTest.Busy && worst < 1e-3f && Vector3.Distance(SnapBlockPoint(rig), rig.RawHead) < 1e-5f && RotationDegrees(rig.Rotation) > 89.9,
                    $"Floor with the head below the floor (Absolute {(absolute ? "on" : "off")}): the point is the head, which stays within {worst * 1000:0.000} mm");
            }
        }
    }

    // The frame of the point: raw tracking frame, straight below the head in the REAL room, whatever tilt or move the driver offset has, after earlier rolls, with the offset seam, and a head that walks between queued rolls.
    private static void SnapOffsetFrameChecks()
    {
        var tilt = Quaternion.CreateFromYawPitchRoll(.5f, .35f, -.2f);
        var shift = new Vector3(.4f, .3f, -.2f);
        foreach (bool absolute in new[] { false, true })
            foreach (bool seam in new[] { false, true })
            {
                using var rig = SnapAbsRig(SnapRollDirection.ForwardBack, instant: true, absolute: absolute, offsetCm: 50);
                rig.SetOffset(tilt, shift);
                rig.Tick();
                rig.Tick();
                if (seam) rig.Window.DriverOffsetForTest = (shift, tilt);
                Vector3 raw = rig.RawHead, point = raw - Vector3.UnitY * .5f, alongSeenUp = raw - Vector3.Transform(Vector3.UnitY, Quaternion.Inverse(tilt)) * .5f, seenPoint = SnapSeenPoint(rig, point);
                float seenBelow = Vector3.Dot(rig.SeenHead - seenPoint, Vector3.Transform(Vector3.UnitY, tilt));
                SnapPress(rig, DashboardAction.WristRollForward90);
                SnapRun(rig);
                Check(Vector3.Distance(SnapBlockPoint(rig), point) < 1e-5f && Vector3.Distance(SnapBlockPoint(rig), alongSeenUp) > .1f && Vector3.Distance(SnapSeenPoint(rig, point), seenPoint) < 1e-3f && MathF.Abs(seenBelow - .5f) < 1e-3f,
                    $"Offset 50 cm with a tilted, moved driver offset ({(seam ? "through DriverOffsetForTest" : "from the channel")}, Absolute {(absolute ? "on" : "off")}): the raw point is straight below the head along the real up, not along the tilted seen up, and its seen position stays");
            }

        // Earlier rolls change the offset again: the next roll's point is still 50 cm below the head in the real room.
        using (var rig = SnapAbsRig(SnapRollDirection.Sideways, instant: true, absolute: false, offsetCm: 50))
        {
            rig.SetOffset(tilt, shift);
            rig.Tick();
            rig.Tick();
            SnapPress(rig, DashboardAction.WristRollForward45);
            SnapRun(rig);
            Vector3 raw = rig.RawHead, point = raw - Vector3.UnitY * .5f, seenPoint = SnapSeenPoint(rig, point);
            bool turned = RotationDegrees(rig.Rotation) > 20;
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            Check(turned && Vector3.Distance(SnapBlockPoint(rig), point) < 1e-5f && Vector3.Distance(SnapSeenPoint(rig, point), seenPoint) < 1e-3f, "Offset 50 cm after an earlier roll in a tilted offset: the point is still straight below the head in the real room and stays");
        }

        // Each queued roll reads its own point at its own start: the head walks and the offset is changed after the first roll began.
        using (var rig = SnapAbsRig(SnapRollDirection.ForwardBack, instant: true, absolute: false, offsetCm: 50))
        {
            Vector3 raw = rig.RawHead;
            SnapPress(rig, DashboardAction.WristRollForward45, DashboardAction.WristRollForward45);
            int guard = 0;
            while (SnapBlockEpoch(rig) == 0 && guard++ < 20) rig.Tick();
            int firstEpoch = SnapBlockEpoch(rig);
            var firstPoint = SnapBlockPoint(rig);
            rig.Tick();
            rig.Tick();
            rig.RawHead += new Vector3(1f, 0, -.5f);
            rig.Window.ApplySavedForTest(rig.Window.SettingsNow with { SnapRollOffsetCm = 100 });
            int? ticks = SnapRun(rig);
            var second = rig.RawHead - Vector3.UnitY;
            Check(ticks is not null && firstEpoch != 0 && SnapBlockEpoch(rig) != firstEpoch && Vector3.Distance(firstPoint, raw - Vector3.UnitY * .5f) < 1e-5f && Vector3.Distance(SnapBlockPoint(rig), second) < 1e-5f && RotationDegrees(rig.Rotation) > 89.9,
                "Two queued rolls: the first took its point 50 cm below the head, the second (after the head walked and the offset became 100) its own point 100 cm below the head where it stood then");
        }

        // A device-pivot roll right after an offset roll must not send the offset roll's point.
        using (var rig = SnapAbsRig(SnapRollDirection.ForwardBack, instant: true, absolute: false, offsetCm: 50))
        {
            SnapPress(rig, DashboardAction.WristRollForward90);
            int? firstTicks = SnapRun(rig);
            bool firstUsedPoint = rig.Channel!.View.ReadInt32(716) == 65 && SnapBlockPoint(rig) != Vector3.Zero;
            rig.SetDevice(2, rig.RawHead + new Vector3(.3f, -.5f, -.2f));
            rig.Tick();
            rig.Window.ApplySavedForTest(rig.Window.SettingsNow with { SnapRollPivot = DragPivot.RightController, SnapRollOffsetCm = 50 });
            SnapPress(rig, DashboardAction.WristRollForward90);
            int? secondTicks = SnapRun(rig);
            Check(firstTicks is not null && firstUsedPoint && secondTicks is not null && rig.Channel!.View.ReadInt32(716) == 3 && SnapBlockPoint(rig) == Vector3.Zero && !rig.Window.SnapRollerForTest.Busy,
                "Snap Roll offset: a controller roll right after an offset roll uses the controller and sends no point");
        }
    }

    // Offset 0 writes what was written before; a controller / tracker Rotation point ignores the offset; Instant and the delay; Upright and Reset; unreadable reads.
    private static void SnapOffsetBehaviourChecks()
    {
        foreach (bool absolute in new[] { false, true })
        {
            // Offset 0: pivot 0, no point, the same bytes as a window whose offset was set and put back by the triple-press reset.
            using var plain = SnapAbsRig(SnapRollDirection.ForwardBack, instant: true, absolute: absolute, owner: true, offsetCm: 0);
            using var touched = SnapAbsRig(SnapRollDirection.ForwardBack, instant: true, absolute: absolute, owner: true, offsetCm: 80);
            touched.Window.ResetStepper(DashboardAction.SnapRollOffsetDown);
            foreach (var rig in new[] { plain, touched })
            {
                SnapPress(rig, DashboardAction.WristRollForward90);
                SnapRun(rig);
            }
            var view = plain.Channel!.View;
            var axis = new Vector3(view.ReadSingle(720), view.ReadSingle(724), view.ReadSingle(728));
            var wanted = absolute ? SnapAbsAxis(SnapRollDirection.ForwardBack, plain.Start) : SnapRightOf(plain.RawOrientation);
            Check(view.ReadInt32(716) == 0 && SnapBlockPoint(plain) == Vector3.Zero && Vector3.Distance(axis, wanted) < 1e-4f && MathF.Abs(view.ReadSingle(732) + MathF.PI / 2) < 1e-5f && SnapBlockWords(plain).SequenceEqual(SnapBlockWords(touched)),
                $"Offset 0 (Absolute {(absolute ? "on" : "off")}) writes the old block: the headset pivot, the axis, a zero point, the same bytes as an offset that was set and reset (apart from the epoch counters)");
        }

        // A controller or tracker as Rotation point: the offset is not used (device pivot, no point), also on the earlier driver.
        foreach (var (pivot, index, bytes) in new[] { (DragPivot.RightController, 2, 0), (DragPivot.FirstTracker + 2, 5, 0), (DragPivot.LeftController, 1, 748) })
            foreach (bool absolute in new[] { false, true })
            {
                using var rig = SnapAbsRig(SnapRollDirection.ForwardBack, instant: false, pivot: pivot, absolute: absolute, owner: true, offsetCm: 150, channelBytes: bytes);
                rig.SetDevice(index, rig.RawHead + new Vector3(.3f, -.5f, -.2f));
                rig.Tick();
                var seenDevice = rig.PivotPose(pivot).Pose.Matrix.Position;
                SnapPress(rig, DashboardAction.WristRollForward90);
                float worst = 0;
                int? ticks = null;
                for (int tick = 1; tick <= 400 && ticks is null; tick++)
                {
                    rig.Tick();
                    worst = MathF.Max(worst, Vector3.Distance(rig.PivotPose(pivot).Pose.Matrix.Position, seenDevice));
                    if (!rig.Window.SnapRollerForTest.Busy) ticks = tick;
                }
                Check(ticks is not null && worst < 1e-4f && rig.Channel!.View.ReadInt32(716) == index + 1 && (bytes != 0 || SnapBlockPoint(rig) == Vector3.Zero) && RotationDegrees(rig.Rotation) > 89.9,
                    $"A {SnapRollPivotNameForTest(pivot)} as Rotation point with offset 150 (Absolute {(absolute ? "on" : "off")}{(bytes != 0 ? ", earlier driver" : "")}): the device pivot, no point, its seen point stays within {worst * 1000:0.000} mm");
            }

        // Instant and a delay: nothing is written while the press waits, then the instant roll lands about the point.
        using (var rig = SnapAbsRig(SnapRollDirection.Sideways, delay: 300, owner: true, offsetCm: 60))
        {
            Vector3 point = rig.RawHead - Vector3.UnitY * .6f, seenPoint = SnapSeenPoint(rig, point);
            SnapPress(rig, DashboardAction.WristRollBack90);
            int tick = 0;
            bool nothingEarly = true;
            while (tick < 60 && SnapBlockEpoch(rig) == 0)
            {
                rig.Tick();
                tick++;
                if (tick <= 20) nothingEarly &= SnapBlockEpoch(rig) == 0 && rig.Window.SnapRollerForTest.Waiting;
            }
            int startedAt = tick;
            SnapRun(rig);
            Check(nothingEarly && startedAt > 20 && startedAt < 40 && Vector3.Distance(SnapSeenPoint(rig, point), seenPoint) < 1e-3f && Vector3.Distance(SnapBlockPoint(rig), point) < 1e-5f && RotationDegrees(rig.Rotation) > 89.9,
                $"Offset 60 cm with Instant and a 300 ms delay (Absolute): nothing is written while it waits (the roll began at tick {startedAt}), then it lands about the point");
        }
        using (var rig = SnapAbsRig(SnapRollDirection.ForwardBack, instant: false, delay: 200, absolute: false, offsetCm: 40))
        {
            Vector3 point = rig.RawHead - Vector3.UnitY * .4f, seenPoint = SnapSeenPoint(rig, point);
            SnapPress(rig, DashboardAction.WristRollForward45);
            float worst = 0;
            for (int tick = 0; tick < 500 && rig.Window.SnapRollerForTest.Busy; tick++)
            {
                rig.Tick();
                worst = MathF.Max(worst, Vector3.Distance(SnapSeenPoint(rig, point), seenPoint));
            }
            Check(!rig.Window.SnapRollerForTest.Busy && worst < 1e-3f && RotationDegrees(rig.Rotation) > 44.9, "Offset 40 cm with a smooth roll and a 200 ms delay: the point's seen position stays through the whole roll");
        }

        // Upright after offset rolls brings the space level with the head where it was; Reset is the plain Reset.
        using (var rig = SnapAbsRig(SnapRollDirection.ForwardBack, absolute: false, offsetCm: 100))
        {
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            float tilt = MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation) * 180 / MathF.PI;
            Vector3 head = rig.SeenHead;
            rig.Window.Act(DashboardAction.WristUpright);
            for (int tick = 0; tick < 80; tick++) rig.Tick();
            Check(tilt > 80 && MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation) < .01f && Vector3.Distance(rig.SeenHead, head) < 2e-3f && !rig.Window.DriverLevellingNow,
                $"Upright after an offset roll (100 cm, tilt {tilt:0} degrees) ends level with the head where it was");
        }
        foreach (int cm in new[] { 100, AppSettings.SnapRollOffsetFloor })
        {
            using var rig = SnapAbsRig(SnapRollDirection.ForwardBack, absolute: cm < 0, offsetCm: cm);
            SnapPress(rig, DashboardAction.WristRollForward90, DashboardAction.WristRollBack45);
            SnapRun(rig);
            bool rolled = RotationDegrees(rig.Rotation) > 40 && rig.Translation.Length() > .05f;
            rig.Window.ResetPlaySpaceForTest();
            rig.Tick();
            Check(rolled && RotationDegrees(rig.Rotation) < .001 && rig.Translation == Vector3.Zero && rig.Channel!.View.ReadInt32(4) == 0 && rig.Calibration.Matches(rig.Start) && SnapBlockEpoch(rig) == 0,
                $"Reset after offset rolls ({(cm < 0 ? "Floor" : cm + " cm")}) is the plain Reset");
        }

        // An offset read that finds no consistent copy refuses with the driver text (also for Absolute with an offset); Absolute without an offset does not read it.
        foreach (bool absolute in new[] { false, true })
        {
            using var rig = SnapAbsRig(SnapRollDirection.ForwardBack, absolute: absolute, offsetCm: 50);
            rig.Channel!.View.Write(60, 7); // an odd counter: the driver is writing the offset
            SnapPress(rig, DashboardAction.WristRollForward90);
            string said = rig.Window.ReadyTextsForTest().Ready;
            Check(said == "Can't roll: the driver did not answer." && !rig.Window.SnapRollerForTest.Busy && rig.Window.SnapRollerForTest.Queued == 0 && SnapBlockEpoch(rig) == 0,
                $"An unreadable driver offset refuses an offset roll (Absolute {(absolute ? "on" : "off")}): \"{said}\", nothing queued");
        }
        using (var rig = SnapAbsRig(SnapRollDirection.ForwardBack, absolute: true, offsetCm: 0))
        {
            rig.Channel!.View.Write(60, 7);
            SnapPress(rig, DashboardAction.WristRollForward90);
            Check(rig.Window.SnapRollerForTest.Busy, "An Absolute roll with offset 0 needs no offset read: an unreadable one does not refuse it");
        }

        // A point that is not finite (a zero offset rotation) is refused with its own text, nothing queued.
        using (var rig = SnapAbsRig(SnapRollDirection.ForwardBack, absolute: true, offsetCm: 50))
        {
            rig.Window.DriverOffsetForTest = (new Vector3(float.NaN, 0, 0), Quaternion.Identity);
            SnapPress(rig, DashboardAction.WristRollForward90);
            string said = rig.Window.ReadyTextsForTest().Ready;
            Check(said == "Can't roll: the rotation point can't be read." && !rig.Window.SnapRollerForTest.Busy && SnapBlockEpoch(rig) == 0, $"A rotation point that is not finite refuses the roll (\"{said}\")");
        }
    }

    private static string SnapRollPivotNameForTest(DragPivot pivot) => pivot switch
    {
        DragPivot.LeftController => "left controller",
        DragPivot.RightController => "right controller",
        _ => "tracker"
    };

    // The earlier driver (turn version 1): an offset in use is refused with its text, nothing queued or written; offset 0 rolls.
    private static void SnapOffsetDriverChecks()
    {
        foreach (int cm in new[] { 50, AppSettings.SnapRollOffsetFloor })
            foreach (bool absolute in new[] { false, true })
            {
                using var rig = SnapAbsRig(SnapRollDirection.ForwardBack, channelBytes: 748, absolute: absolute, offsetCm: cm);
                var view = rig.Channel!.View;
                int sequence = view.ReadInt32(708);
                SnapPress(rig, DashboardAction.WristRollForward90);
                rig.Tick();
                rig.Tick();
                Check(!rig.Window.SnapRollerForTest.Busy && rig.Window.SnapRollerForTest.Queued == 0 && rig.Window.ReadyTextsForTest().Ready == SnapOffsetOldDriverText && view.ReadInt32(708) == sequence && SnapBlockEpoch(rig) == 0 && RotationDegrees(rig.Rotation) < 1e-6,
                    $"On the earlier driver an offset roll ({(cm < 0 ? "Floor" : cm + " cm")}, Absolute {(absolute ? "on" : "off")}) says \"{SnapOffsetOldDriverText}\", queues nothing and writes nothing");
            }
        using (var rig = SnapAbsRig(SnapRollDirection.ForwardBack, channelBytes: 748, absolute: false, offsetCm: 0))
        {
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            Check(SnapSame(rig.Rotation, SnapQuarter(SnapRightOf(rig.RawOrientation), -90)) && rig.Channel!.View.ReadInt32(716) == 0, "On the earlier driver a roll with offset 0 still works as before");
        }
    }

    private static void SnapOffsetSettingsChecks()
    {
        int floor = AppSettings.SnapRollOffsetFloor;
        Check(new AppSettings().SnapRollOffsetCm == 0 && AppSettings.FreshDefaults.SnapRollOffsetCm == 0 && new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true).SnapRollOffsetCm == 0, "The offset is 0 in the settings, a fresh install and the panel state");
        using (var window = new MainWindow(connectOnShow: false))
            Check(window.SettingsNow.SnapRollOffsetCm == 0 && window.PanelStateNow.SnapRollOffsetCm == 0, "A new window starts with offset 0");

        string path = Path.Combine(Path.GetTempPath(), $"space-teleporter-snaproll-offset-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            bool roundTrip = true, applied = true;
            foreach (int cm in new[] { 0, 150, 300, floor })
            {
                file.Save(new AppSettings { SnapRollOffsetCm = cm });
                roundTrip &= file.Load().SnapRollOffsetCm == cm;
                using var loaded = new MainWindow(connectOnShow: false);
                loaded.ApplySavedForTest(file.Load());
                applied &= loaded.SettingsNow.SnapRollOffsetCm == cm && loaded.PanelStateNow.SnapRollOffsetCm == cm;
            }
            bool clamps = true;
            foreach (var (saved, wanted) in new[] { (-5, floor), (-1, floor), (900, 300), (301, 300), (int.MinValue, floor), (int.MaxValue, 300), (299, 299) })
            {
                using var window = new MainWindow(connectOnShow: false);
                window.ApplySavedForTest(AppSettings.FreshDefaults with { SnapRollOffsetCm = saved });
                clamps &= window.SettingsNow.SnapRollOffsetCm == wanted && window.PanelStateNow.SnapRollOffsetCm == wanted;
            }
            File.WriteAllText(path, "{ \"SnapRollPivot\": 2, \"SnapRollInstant\": true, \"SnapRollMs\": 900, \"SnapRollAbsolute\": true }");
            var old = file.Load();
            using var oldWindow = new MainWindow(connectOnShow: false);
            oldWindow.ApplySavedForTest(old);
            File.WriteAllText(path, "{ \"SnapRollOffsetCm\": 40 }");
            var only = file.Load();
            Check(roundTrip && applied && clamps && old is { SnapRollOffsetCm: 0, SnapRollMs: 900, SnapRollAbsolute: true } && oldWindow.SettingsNow.SnapRollOffsetCm == 0 && only.SnapRollOffsetCm == 40,
                "The offset (0, 150, 300, Floor) survives a reload, a window clamps bad values (below 0 gives Floor, above 300 gives 300), and a file without the key gives 0");
        }
        finally { File.Delete(path); }
    }

    private static void SnapOffsetPageChecks()
    {
        int page = Gimmicks.SnapRollPage;
        int floor = AppSettings.SnapRollOffsetFloor;
        using var window = new MainWindow(connectOnShow: false);
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + page);
        var shown = window.PanelStateNow with { TrackerNames = ["Vive Tracker 3.0 (LHR-0A1B2C3D)", "Tundra Tracker (LHR-9F8E7D6C)"] };
        var rows = DashboardPanel.GimmickRows(shown);
        string[] labels = ["Direction", "Direction from", "Rotation point", "Offset down (cm)", "Rotation", "Roll time (ms)", "Delay (ms)"];
        RowKind[] kinds = [RowKind.Choice, RowKind.Segment, RowKind.Choice, RowKind.Stepper, RowKind.Segment, RowKind.Stepper, RowKind.Stepper];
        var row = rows[3];
        bool order = rows.Count == 7 && rows.Select(r => r.Label).SequenceEqual(labels) && rows.Select(r => r.Kind).SequenceEqual(kinds);
        bool values = row.Value == "0" && DashboardPanel.GimmickRows(shown with { SnapRollOffsetCm = floor })[3].Value == "Floor" && DashboardPanel.GimmickRows(shown with { SnapRollOffsetCm = 300 })[3].Value == "300" &&
            DashboardPanel.GimmickRows(shown with { SnapRollOffsetCm = 150 })[3].Value == "150";
        bool hint = DashboardPanel.GimmickHintText(shown).Contains("How far below the headset the rotation point is. Floor: at your feet.");
        bool enabled = row.Enabled && row.Action == DashboardAction.SnapRollOffsetDown && row.Up == DashboardAction.SnapRollOffsetUp;
        Check(order && values && hint && enabled, "The Snap Roll page has seven rows in order (Direction, Direction from, Rotation point, Offset down (cm), Rotation, Roll time, Delay) with the right kinds; Offset down is a stepper with its hint, the number or Floor");

        // Enabled with the headset (also in Absolute, also Floor); dimmed and silent with a controller or tracker as Rotation point.
        var floored = shown with { SnapRollOffsetCm = floor, SnapRollAbsolute = true };
        var controller = shown with { SnapRollPivot = DragPivot.RightController, SnapRollOffsetCm = 120 };
        var tracker = shown with { SnapRollPivot = DragPivot.FirstTracker + 1, SnapRollOffsetCm = 120 };
        bool hits = new[] { shown, floored, shown with { SnapRollOffsetCm = 300 }, shown with { SnapRollInstant = true } }.All(state => new[] { DashboardAction.SnapRollOffsetDown, DashboardAction.SnapRollOffsetUp }.All(action => ClickCentreGives(state, action)));
        bool dimmed = new[] { controller, tracker, shown with { SnapRollPivot = DragPivot.LeftController } }.All(state => !DashboardPanel.GimmickRows(state)[3].Enabled && !HasTarget(state, DashboardAction.SnapRollOffsetDown) && !HasTarget(state, DashboardAction.SnapRollOffsetUp) &&
            DashboardPanel.GimmickRows(state)[3].Value == DashboardPanel.GimmickRows(state with { SnapRollPivot = DragPivot.Headset })[3].Value) &&
            HasTarget(controller, DashboardAction.SnapRollPivot) && HasTarget(controller, DashboardAction.SnapRollTimeUp) && HasTarget(controller, DashboardAction.SnapRollDelayUp);
        Check(hits && dimmed, "The Offset down buttons are hit by a click on both ends (Absolute, Floor, 300, Instant); with a controller or tracker as Rotation point the row is dimmed and silent, the other rows still answer");

        // Steps: Floor, 0, 1 ... 300, limits; value texts; triple-press reset; hold repeat on its page with the headset only.
        window.Act(DashboardAction.SnapRollOffsetDown);
        bool toFloor = window.PanelStateNow.SnapRollOffsetCm == floor && window.SettingsNow.SnapRollOffsetCm == floor && DashboardPanel.GimmickRows(window.PanelStateNow)[3].Value == "Floor";
        window.Act(DashboardAction.SnapRollOffsetDown);
        bool stays = window.PanelStateNow.SnapRollOffsetCm == floor;
        window.Act(DashboardAction.SnapRollOffsetUp);
        bool zero = window.PanelStateNow.SnapRollOffsetCm == 0;
        window.Act(DashboardAction.SnapRollOffsetUp);
        window.Act(DashboardAction.SnapRollOffsetUp);
        bool two = window.PanelStateNow.SnapRollOffsetCm == 2 && window.SettingsNow.SnapRollOffsetCm == 2;
        window.ApplySavedForTest(window.SettingsNow with { SnapRollOffsetCm = 299 });
        window.Act(DashboardAction.SnapRollOffsetUp);
        bool top = window.PanelStateNow.SnapRollOffsetCm == 300 && DashboardPanel.GimmickRows(window.PanelStateNow)[3].Value == "300";
        window.Act(DashboardAction.SnapRollOffsetUp);
        bool capped = window.PanelStateNow.SnapRollOffsetCm == 300;
        window.Act(DashboardAction.SnapRollOffsetDown);
        bool down = window.PanelStateNow.SnapRollOffsetCm == 299;
        var value = GimmickValuePoint(window.PanelStateNow, DashboardAction.SnapRollOffsetDown);
        for (int press = 0; press < 3; press++)
        {
            window.PointerAt(value, true);
            window.PointerAt(value, false);
        }
        bool reset = window.PanelStateNow.SnapRollOffsetCm == 0 && window.SettingsNow.SnapRollOffsetCm == 0;
        Check(toFloor && stays && zero && two && top && capped && down && reset, "The offset steps Floor, 0, 1 ... 300 (Down at 0 gives Floor, Down at Floor stays, Up at 300 stays) and three presses on its value put it back to 0");

        bool repeats = MainWindow.IsStepAction(DashboardAction.SnapRollOffsetDown) && MainWindow.IsStepAction(DashboardAction.SnapRollOffsetUp) && window.RepeatAllowedNow(DashboardAction.SnapRollOffsetUp) && window.RepeatAllowedNow(DashboardAction.SnapRollOffsetDown);
        window.Act(DashboardAction.SnapRollRotation);
        bool whileInstant = window.PanelStateNow.SnapRollInstant && window.RepeatAllowedNow(DashboardAction.SnapRollOffsetUp) && !window.RepeatAllowedNow(DashboardAction.SnapRollTimeUp);
        window.Act(DashboardAction.SnapRollRotation);
        var upPoint = Centre(TargetOf(window.PanelStateNow, DashboardAction.SnapRollOffsetUp));
        window.ApplySavedForTest(window.SettingsNow with { SnapRollPivot = DragPivot.RightController, SnapRollOffsetCm = 150 });
        bool dimmedWindow = !window.RepeatAllowedNow(DashboardAction.SnapRollOffsetUp) && !window.RepeatAllowedNow(DashboardAction.SnapRollOffsetDown) && !DashboardPanel.GimmickRows(window.PanelStateNow)[3].Enabled;
        // A press and a hold on where its buttons were, and three presses on its value: nothing changes.
        window.PointerAt(upPoint, true);
        window.PointerAt(upPoint, false);
        var dimmedValue = GimmickValuePoint(window.PanelStateNow, DashboardAction.SnapRollOffsetDown);
        for (int press = 0; press < 3; press++)
        {
            window.PointerAt(dimmedValue, true);
            window.PointerAt(dimmedValue, false);
        }
        bool silent = window.SettingsNow.SnapRollOffsetCm == 150;
        window.ApplySavedForTest(window.SettingsNow with { SnapRollPivot = DragPivot.Headset });
        window.Act(DashboardAction.GimmickItem);
        bool onlyOnItsPage = !window.RepeatAllowedNow(DashboardAction.SnapRollOffsetUp) && !window.RepeatAllowedNow(DashboardAction.SnapRollOffsetDown);
        Check(repeats && whileInstant && dimmedWindow && silent && onlyOnItsPage, "Holding the Offset down buttons repeats on the Snap Roll page with the headset as Rotation point (also while Instant) and nowhere else; with a controller they and a press do nothing");

        // Every text fits: the largest numbers, Floor, Absolute, a controller (dimmed row), all directions.
        DashboardPanel.TextOverflows.Clear();
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            foreach (var direction in Enum.GetValues<SnapRollDirection>())
                foreach (var state in new[] { shown, floored, shown with { SnapRollOffsetCm = 300, SnapRollAbsolute = true, SnapRollMs = 600000, SnapRollDelayMs = 600000 }, controller, tracker, shown with { SnapRollOffsetCm = 188, SnapRollInstant = true } })
                    DashboardPanel.DrawSnapRollPage(graphics, state with { SnapRollDirection = direction });
        Check(DashboardPanel.TextOverflows.Count == 0, "Every text of the Snap Roll page fits with the Offset down row (300, Floor, Absolute, a controller, a tracker, all directions): " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(6)));
        DashboardPanel.TextOverflows.Clear();
        using (var panel = new DashboardPanel())
        {
            panel.Render(floored);
            panel.Render(controller);
            panel.Render(shown with { SnapRollOffsetCm = 300, SnapRollInstant = true, SnapRollDirection = SnapRollDirection.Sideways, SnapRollDelayMs = 1500 });
        }
        Check(DashboardPanel.TextOverflows.Count == 0, "The whole Snap Roll page with the Offset down row fits (description, rows, hints, sidebar hint): " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(6)));
    }
}
