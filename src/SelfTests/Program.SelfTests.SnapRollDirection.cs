// Self-tests: Snap Roll's direction setting (forward / back, sideways, turn): the pure axes, every direction's +90 / -90 outcome on the live path (headset, controller and tracker pivots), sums, mixed and queued presses,
// Turn leaves no tilt, Upright and Reset after rolls, the setting (default, round trip, bad value, old files), the Direction row of the page and the +45° / −45° / +90° / −90° wrist labels.
using System.Numerics;

internal static partial class Program
{
    private static void SnapRollDirectionChecks()
    {
        SnapDirectionAxisChecks();
        SnapDirectionOutcomeChecks();
        SnapDirectionComposeChecks();
        SnapDirectionSettingsChecks();
        SnapDirectionPageChecks();
        SnapDirectionWristChecks();
    }

    private static SmoothResetRig SnapDirRig(SnapRollDirection direction, bool instant = true, DragPivot pivot = DragPivot.Headset, float yaw = .7f)
    {
        var rig = SnapRig(instant: instant, pivot: pivot);
        rig.Window.ApplySavedForTest(rig.Window.SettingsNow with { SnapRollDirection = direction });
        rig.RawOrientation = Quaternion.CreateFromYawPitchRoll(yaw, 0, 0);
        rig.Tick();
        rig.Tick();
        return rig;
    }

    /// <summary>The axis a direction rolls about, worked out here on its own: the head's own right, back or up, levelled (a level raw head, raw Y is up in these rigs).</summary>
    private static Vector3 SnapDirAxis(SnapRollDirection direction, Quaternion rawHead) => direction switch
    {
        SnapRollDirection.Sideways => Vector3.Normalize(Vector3.Transform(Vector3.UnitZ, rawHead) * new Vector3(1, 0, 1)),
        SnapRollDirection.Turn => Vector3.UnitY,
        _ => SnapRightOf(rawHead)
    };

    private static void SnapDirectionAxisChecks()
    {
        var up = Vector3.UnitY;
        // Sideways: the head's back made horizontal; Turn: up; ForwardBack: exactly the old axis.
        foreach (var head in new[] { Quaternion.Identity, Quaternion.CreateFromYawPitchRoll(.9f, 0, 0), Quaternion.CreateFromYawPitchRoll(-2.2f, .7f, 0), Quaternion.CreateFromYawPitchRoll(.3f, -1.1f, .2f), Quaternion.CreateFromYawPitchRoll(1.4f, .5f, -.3f) })
        {
            var right = Vector3.Transform(Vector3.UnitX, head);
            var forward = -Vector3.Transform(Vector3.UnitZ, head);
            var back = SnapRoller.Axis(SnapRollDirection.Sideways, right, forward, up);
            var level = new Vector3(-forward.X, 0, -forward.Z);
            var turn = SnapRoller.Axis(SnapRollDirection.Turn, right, forward, up);
            var plain = SnapRoller.Axis(SnapRollDirection.ForwardBack, right, forward, up);
            Check(back is { } b && Math.Abs(b.Length() - 1) < 1e-5f && Math.Abs(b.Y) < 1e-5f && Vector3.Distance(b, Vector3.Normalize(level)) < 1e-4f && turn is { } t && Vector3.Distance(t, up) < 1e-6f &&
                plain == SnapRoller.Axis(right, forward, up),
                "The Sideways axis is the head's back made horizontal, the Turn axis is up, Forward / back is the old axis (level, yawed, pitched and rolled heads)");
        }
        // A tilted calibration: horizontal against ITS up, Turn is that up.
        var tiltedUp = Vector3.Normalize(new Vector3(.3f, 1, -.2f));
        var tiltedHead = Quaternion.CreateFromYawPitchRoll(.6f, .2f, 0);
        var tiltedBack = SnapRoller.Axis(SnapRollDirection.Sideways, Vector3.Transform(Vector3.UnitX, tiltedHead), -Vector3.Transform(Vector3.UnitZ, tiltedHead), tiltedUp);
        var tiltedTurn = SnapRoller.Axis(SnapRollDirection.Turn, Vector3.UnitX, -Vector3.UnitZ, new Vector3(.9f, 3, -.6f));
        Check(tiltedBack is { } tb && Math.Abs(Vector3.Dot(tb, tiltedUp)) < 1e-5f && Vector3.Dot(tb, Vector3.Transform(Vector3.UnitZ, tiltedHead)) > .5f && tiltedTurn is { } tt && Vector3.Distance(tt, Vector3.Normalize(new Vector3(.9f, 3, -.6f))) < 1e-5f,
            "On a tilted calibration the Sideways axis is horizontal for that up and the Turn axis is that up, normalized");
        // Looking nearly straight down / up: the Sideways axis is the right (made horizontal) x up, still the head's back side.
        foreach (float pitch in new[] { -85f, 85f, -90f, 90f })
        {
            var head = Quaternion.CreateFromYawPitchRoll(.5f, pitch * MathF.PI / 180f, 0);
            var right = Vector3.Transform(Vector3.UnitX, head);
            var forward = -Vector3.Transform(Vector3.UnitZ, head);
            var axis = SnapRoller.Axis(SnapRollDirection.Sideways, right, forward, up);
            var yawBack = Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromYawPitchRoll(.5f, 0, 0));
            Check(axis is { } a && Math.Abs(a.Y) < 1e-5f && Math.Abs(a.Length() - 1) < 1e-5f && Vector3.Distance(a, Vector3.Normalize(Vector3.Cross(SnapRightOf(head), up))) < 1e-4f && Vector3.Distance(a, yawBack) < 1e-3f,
                $"Looking {(pitch < 0 ? "down" : "up")} at {Math.Abs(pitch)} degrees the Sideways axis falls back to the right made horizontal x up (the body's back)");
        }
        // A head rolled 20 degrees about its facing, pitched through the old 0.2 switch (77 / 79 degrees): the Sideways axis moves smoothly (no jump of about the roll angle).
        Vector3? previous = null;
        for (float pitch = 70f; pitch <= 88f; pitch += 0.5f)
        {
            var head = Quaternion.CreateFromYawPitchRoll(0, pitch * MathF.PI / 180f, 0) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 20f * MathF.PI / 180f);
            var axis = SnapRoller.Axis(SnapRollDirection.Sideways, Vector3.Transform(Vector3.UnitX, head), -Vector3.Transform(Vector3.UnitZ, head), up);
            Check(axis is { } cur && (previous is not { } prev || Vector3.Dot(prev, cur) > MathF.Cos(3f * MathF.PI / 180f)),
                $"The Sideways axis of a rolled head changes by under 3 degrees per half degree of pitch (pitch {pitch})");
            previous = axis;
        }
        // Degenerate: both vertical, no up, not a number: refused (Turn needs only a usable up).
        Check(SnapRoller.Axis(SnapRollDirection.Sideways, up, up, up) is null && SnapRoller.Axis(SnapRollDirection.Sideways, Vector3.Zero, Vector3.Zero, up) is null && SnapRoller.Axis(SnapRollDirection.Sideways, Vector3.UnitX, -Vector3.UnitZ, Vector3.Zero) is null &&
            SnapRoller.Axis(SnapRollDirection.Sideways, new Vector3(float.NaN, 0, 0), new Vector3(float.NaN, 0, 0), up) is null && SnapRoller.Axis(SnapRollDirection.Turn, Vector3.UnitX, -Vector3.UnitZ, Vector3.Zero) is null &&
            SnapRoller.Axis(SnapRollDirection.Turn, Vector3.Zero, Vector3.Zero, up) is { } turnAxis && turnAxis == up,
            "A Sideways axis that cannot be made (right and facing both vertical, nothing to read, no up, not a number) is refused; Turn only needs an up");

        // The queue keeps each press's direction (also across settle) and hands it to begin when that roll starts.
        var roller = new SnapRoller(1);
        var begun = new List<SnapRollDirection>();
        (int, Vector3)? Begin() { begun.Add(roller.BeginDirection); return (0, Vector3.UnitY); }
        roller.Roll(-1, SnapRollDirection.Turn);
        roller.Roll(-1, SnapRollDirection.Sideways);
        roller.Roll(-1);
        roller.Step(1000, 10, false, 0, 0, 0, Begin, out var first);
        roller.Step(1000, 10, true, first.Epoch, first.Angle, 0, Begin, out _);
        roller.Step(1010, 14, true, first.Epoch, first.Angle, 0, Begin, out var second);
        roller.Step(1020, 14, true, second.Epoch, second.Angle, 0, Begin, out _);
        roller.Step(1030, 18, true, second.Epoch, second.Angle, 0, Begin, out var third);
        Check(first.Direction == SnapRollDirection.Turn && second.Direction == SnapRollDirection.Sideways && third.Direction == SnapRollDirection.ForwardBack && begun.SequenceEqual([SnapRollDirection.Turn, SnapRollDirection.Sideways, SnapRollDirection.ForwardBack]),
            "A queued press keeps the direction it was pressed with (Turn, Sideways, Forward / back in order)");
    }

    // Live: the outcome of +90 / -90 in each direction with the headset as the pivot, and the pivot's seen point staying for controllers and trackers.
    private static void SnapDirectionOutcomeChecks()
    {
        foreach (var direction in Enum.GetValues<SnapRollDirection>())
            foreach (bool plus in new[] { true, false })
            {
                using var rig = SnapDirRig(direction);
                var before = SnapSeenOrientation(rig);
                Vector3 head = rig.SeenHead, up0 = Vector3.Transform(Vector3.UnitY, before), right0 = Vector3.Transform(Vector3.UnitX, before), forward0 = Vector3.Transform(-Vector3.UnitZ, before);
                SnapPress(rig, plus ? DashboardAction.WristRollForward90 : DashboardAction.WristRollBack90);
                int? ticks = SnapRun(rig);
                var after = SnapSeenOrientation(rig);
                Vector3 up1 = Vector3.Transform(Vector3.UnitY, after), right1 = Vector3.Transform(Vector3.UnitX, after), forward1 = Vector3.Transform(-Vector3.UnitZ, after);
                float s = plus ? 1 : -1;
                bool outcome = direction switch
                {
                    SnapRollDirection.ForwardBack => Vector3.Distance(up1, s * forward0) < 1e-4f && Vector3.Distance(forward1, -s * up0) < 1e-4f,
                    SnapRollDirection.Sideways => Vector3.Distance(up1, s * right0) < 1e-4f && Vector3.Distance(right1, -s * up0) < 1e-4f,
                    _ => Vector3.Distance(forward1, s * right0) < 1e-4f && Vector3.Distance(up1, up0) < 1e-4f
                };
                Check(ticks is not null && outcome && Vector3.Distance(rig.SeenHead, head) < 1e-3f && SnapSame(rig.Rotation, SnapQuarter(SnapDirAxis(direction, rig.RawOrientation), plus ? -90 : 90)),
                    $"{direction} {(plus ? "+" : "-")}90 about the headset: " + direction switch
                    {
                        SnapRollDirection.ForwardBack => plus ? "the seen up ends where the head faced, forward points down" : "the seen up ends behind the head, forward points up",
                        SnapRollDirection.Sideways => plus ? "the seen up ends where the head's right pointed, its right points down" : "the seen up ends where the head's left pointed, its right points up",
                        _ => plus ? "the seen forward ends where the head's right pointed, up unchanged" : "the seen forward ends where the head's left pointed, up unchanged"
                    });
            }

        // A controller or a tracker as the pivot: its seen point stays at every pose in each direction, the head moves (the pivot is off to the side).
        foreach (var direction in Enum.GetValues<SnapRollDirection>())
            foreach (var (name, pivot, index) in new[] { ("the left controller", DragPivot.LeftController, 1), ("tracker 3", DragPivot.FirstTracker + 2, 5) })
            {
                using var rig = SnapDirRig(direction, instant: false, pivot);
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
                Check(ticks is not null && worst < 1e-4f && Vector3.Distance(rig.SeenHead, head) > .3f && SnapSame(rig.Rotation, SnapQuarter(SnapDirAxis(direction, rig.RawOrientation), -90)) && rig.Channel!.View.ReadInt32(716) == index + 1,
                    $"{direction} +90 about {name}: its seen point stays within {worst * 1000:0.000} mm at every pose, the head moves {Vector3.Distance(rig.SeenHead, head):0.00} m");
            }
    }

    // Sums, mixed and queued presses, Turn leaves no tilt, Upright and Reset, the coordinates.
    private static void SnapDirectionComposeChecks()
    {
        foreach (var direction in new[] { SnapRollDirection.Sideways, SnapRollDirection.Turn, SnapRollDirection.ForwardBack })
        {
            using (var rig = SnapDirRig(direction))
            {
                SnapPress(rig, [.. Enumerable.Repeat(DashboardAction.WristRollForward90, 4)]);
                SnapRun(rig);
                Check(RotationDegrees(rig.Rotation) < .0057 && rig.Translation.Length() < 1e-3f, $"{direction}: 4 x +90 is level again (the heading is the starting heading), rotation {RotationDegrees(rig.Rotation):0.0000} degrees");
            }
            using (var rig = SnapDirRig(direction))
            {
                SnapPress(rig, DashboardAction.WristRollForward90, DashboardAction.WristRollBack90);
                SnapRun(rig);
                Check(RotationDegrees(rig.Rotation) < .0057 && rig.Translation.Length() < 1e-3f, $"{direction}: +90 then -90 is back where it started");
            }
            using (var rig = SnapDirRig(direction))
            {
                SnapPress(rig, [.. Enumerable.Repeat(DashboardAction.WristRollBack45, 3), DashboardAction.WristRollForward45]);
                SnapRun(rig);
                Check(SnapSame(rig.Rotation, SnapQuarter(SnapDirAxis(direction, rig.RawOrientation), 90)), $"{direction}: 3 x -45 then +45 is -90 (the 45 and 90 buttons share one sign)");
            }
        }

        // Mixed presses (forward / back +90, then sideways +90, then turn +90, the setting changed between the presses) equal the composition in order; each queued press keeps its direction.
        using (var rig = SnapDirRig(SnapRollDirection.ForwardBack))
        {
            var window = rig.Window;
            SnapPress(rig, DashboardAction.WristRollForward90);
            window.SetSnapRollDirectionForTest(SnapRollDirection.Sideways);
            SnapPress(rig, DashboardAction.WristRollForward90);
            window.SetSnapRollDirectionForTest(SnapRollDirection.Turn);
            SnapPress(rig, DashboardAction.WristRollForward90);
            window.SetSnapRollDirectionForTest(SnapRollDirection.Sideways); // changed again before the first roll starts: the queued presses keep theirs
            SnapRun(rig);
            var raw = rig.RawOrientation;
            var expected = SnapQuarter(SnapDirAxis(SnapRollDirection.ForwardBack, raw), -90) * SnapQuarter(SnapDirAxis(SnapRollDirection.Sideways, raw), -90) * SnapQuarter(SnapDirAxis(SnapRollDirection.Turn, raw), -90);
            var wrongOrder = SnapQuarter(SnapDirAxis(SnapRollDirection.Turn, raw), -90) * SnapQuarter(SnapDirAxis(SnapRollDirection.Sideways, raw), -90) * SnapQuarter(SnapDirAxis(SnapRollDirection.ForwardBack, raw), -90);
            var allSideways = SnapQuarter(SnapDirAxis(SnapRollDirection.Sideways, raw), -270);
            Check(SnapSame(rig.Rotation, expected) && !SnapSame(rig.Rotation, wrongOrder, .05f) && !SnapSame(rig.Rotation, allSideways, .05f),
                "Forward / back, Sideways and Turn +90 pressed in that order (the setting changed between and after the presses) end as their composition in that order");
        }
        // A smooth queue too: the second roll starts after the setting changed, from the stored direction.
        using (var rig = SnapDirRig(SnapRollDirection.Turn, instant: false))
        {
            SnapPress(rig, DashboardAction.WristRollForward90);
            rig.Window.SetSnapRollDirectionForTest(SnapRollDirection.Sideways);
            SnapPress(rig, DashboardAction.WristRollBack90);
            rig.Window.SetSnapRollDirectionForTest(SnapRollDirection.ForwardBack);
            SnapRun(rig);
            var raw = rig.RawOrientation;
            Check(SnapSame(rig.Rotation, SnapQuarter(SnapDirAxis(SnapRollDirection.Turn, raw), -90) * SnapQuarter(SnapDirAxis(SnapRollDirection.Sideways, raw), 90)), "A queued smooth press keeps its direction when the setting changes before its roll starts");
        }

        // A Turn leaves no tilt: the Upright button says there is nothing to do and the heading changed by 90 degrees.
        using (var rig = SnapDirRig(SnapRollDirection.Turn))
        {
            Vector3 facingBefore = SnapFlatForward(SnapSeenOrientation(rig));
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            double turned = SnapAngleBetween(SnapFlatForward(SnapSeenOrientation(rig)), facingBefore);
            float tilt = MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation);
            rig.Window.Act(DashboardAction.WristUpright);
            rig.Tick();
            Check(Math.Abs(turned - 90) < .1 && tilt < .001f && rig.Window.ReadyTextsForTest().Ready == "Already upright." && !rig.Window.DriverLevellingNow, $"A Turn leaves no tilt (turned {turned:0.0} degrees, tilt {tilt * 180 / MathF.PI:0.000}), Upright says \"Already upright.\"");
        }

        // The coordinates show a Turn (the yaw changes by 90 degrees, the pitch stays).
        using (var rig = SnapDirRig(SnapRollDirection.Turn))
        {
            var level = rig.Window.DisplayedPoseForTest().Rotation;
            SnapPress(rig, DashboardAction.WristRollForward90);
            SnapRun(rig);
            var turnedPose = rig.Window.DisplayedPoseForTest().Rotation;
            float dYaw = turnedPose is { } t && level is { } l ? MathF.Abs(MathF.IEEERemainder(t.Y - l.Y, 360)) : 0;
            Check(turnedPose is { } tp && level is { } lp && Math.Abs(dYaw - 90) < .5f && MathF.Abs(tp.X - lp.X) < .2f, $"The header coordinates show a Turn: yaw changed by {dYaw:0.0} degrees, pitch {level?.X:0.0} to {turnedPose?.X:0.0}");
        }

        // Upright after 2 x +90 Sideways: level again, the heading kept within 12 degrees.
        using (var rig = SnapDirRig(SnapRollDirection.Sideways))
        {
            Vector3 facingBefore = SnapFlatForward(SnapSeenOrientation(rig)), position = rig.SeenHead;
            SnapPress(rig, DashboardAction.WristRollForward90, DashboardAction.WristRollForward90);
            SnapRun(rig);
            float tilt = MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation) * 180 / MathF.PI;
            rig.Window.Act(DashboardAction.WristUpright);
            for (int tick = 0; tick < 80; tick++) rig.Tick();
            double facing = SnapAngleBetween(SnapFlatForward(SnapSeenOrientation(rig)), facingBefore);
            Check(tilt > 170 && MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation) < .01f && facing < 12 && Vector3.Distance(rig.SeenHead, position) < 2e-3f && !rig.Window.DriverLevellingNow,
                $"Upright after 2 x +90 Sideways (tilt {tilt:0} degrees) ends level, facing {facing:0.0} degrees off the heading before");
        }

        // Reset after rolls in each direction is the plain Reset.
        foreach (var direction in Enum.GetValues<SnapRollDirection>())
        {
            using var rig = SnapDirRig(direction, pivot: DragPivot.LeftController);
            rig.SetDevice(1, new Vector3(.7f, 1.0f, -.4f));
            rig.Tick();
            SnapPress(rig, DashboardAction.WristRollForward90, DashboardAction.WristRollBack45);
            SnapRun(rig);
            bool rolled = RotationDegrees(rig.Rotation) > 40 && rig.Translation.Length() > .1f;
            rig.Window.ResetPlaySpaceForTest();
            rig.Tick();
            Check(rolled && RotationDegrees(rig.Rotation) < .001 && rig.Translation == Vector3.Zero && rig.Channel!.View.ReadInt32(4) == 0 && rig.Calibration.Matches(rig.Start) && SnapBlockEpoch(rig) == 0, $"{direction}: Reset after rolls is the plain Reset");
        }
    }

    private static void SnapDirectionSettingsChecks()
    {
        Check(new AppSettings().SnapRollDirection == SnapRollDirection.ForwardBack && AppSettings.FreshDefaults.SnapRollDirection == SnapRollDirection.ForwardBack &&
            new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true).SnapRollDirection == SnapRollDirection.ForwardBack && (int)SnapRollDirection.ForwardBack == 0 && (int)SnapRollDirection.Sideways == 1 && (int)SnapRollDirection.Turn == 2 &&
            Enum.GetValues<SnapRollDirection>().Length == 3, "Snap Roll's direction defaults to Forward / back in the settings, a fresh install and the panel state");
        using (var window = new MainWindow(connectOnShow: false))
            Check(window.SettingsNow.SnapRollDirection == SnapRollDirection.ForwardBack && window.PanelStateNow.SnapRollDirection == SnapRollDirection.ForwardBack, "A new window starts with Forward / back");

        string path = Path.Combine(Path.GetTempPath(), $"space-teleporter-snaproll-dir-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            foreach (var direction in Enum.GetValues<SnapRollDirection>())
            {
                file.Save(new AppSettings { SnapRollDirection = direction });
                using var loaded = new MainWindow(connectOnShow: false);
                loaded.ApplySavedForTest(file.Load());
                Check(file.Load().SnapRollDirection == direction && loaded.SettingsNow.SnapRollDirection == direction && loaded.PanelStateNow.SnapRollDirection == direction && File.ReadAllText(path).Contains("SnapRollDirection"),
                    $"The direction {direction} survives a save and load (settings, window, panel state)");
            }
            // A bad value loads as Forward / back, in the file and when the window loads it.
            File.WriteAllText(path, "{ \"SnapRollDirection\": 9 }");
            var bad = new SettingsFile(path).Load();
            File.WriteAllText(path, "{ \"SnapRollDirection\": -3, \"SnapRollMs\": 700 }");
            var negative = new SettingsFile(path).Load();
            using var clamped = new MainWindow(connectOnShow: false);
            clamped.ApplySavedForTest(AppSettings.FreshDefaults with { SnapRollDirection = (SnapRollDirection)42 });
            Check(bad.SnapRollDirection == SnapRollDirection.ForwardBack && negative is { SnapRollDirection: SnapRollDirection.ForwardBack, SnapRollMs: 700 } && clamped.SettingsNow.SnapRollDirection == SnapRollDirection.ForwardBack,
                "A direction outside the enum loads as Forward / back (file and window)");
            // An old file without the key, and the user's real Somersault file: Forward / back; the migration still works.
            File.WriteAllText(path, "{ \"SnapRollPivot\": 2, \"SnapRollInstant\": true, \"SnapRollMs\": 900 }");
            var oldFile = new SettingsFile(path).Load();
            File.WriteAllText(path, """
                {
                  "SomersaultPivot": 5, "SomersaultInstant": false, "SomersaultMs": 500,
                  "WristMenuSlots": ["SpaceDrag", "Fly", "toggle:Somersault", "toggle:RollForward90", "toggle:RollBack90", null, "toggle:Walls"]
                }
                """);
            var real = new SettingsFile(path).Load();
            Check(oldFile is { SnapRollDirection: SnapRollDirection.ForwardBack, SnapRollInstant: true, SnapRollMs: 900 } &&
                real is { SnapRollDirection: SnapRollDirection.ForwardBack, SnapRollInstant: false, SnapRollMs: 500 } && real.SnapRollPivot == DragPivot.FirstTracker + 2 &&
                real.WristMenuSlots!.SequenceEqual(["SpaceDrag", "Flight", null, "toggle:RollForward90", "toggle:RollBack90", null, "toggle:Walls"]),
                "A file without the key gives Forward / back, and the three-generation migration (Somersault, Tracker 3, Smooth, 500 ms) still works with no direction key");
        }
        finally { File.Delete(path); }
    }

    private static void SnapDirectionPageChecks()
    {
        int page = Gimmicks.SnapRollPage;
        using var window = new MainWindow(connectOnShow: false);
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + page);
        var shown = window.PanelStateNow with { TrackerNames = ["Vive Tracker 3.0 (LHR-0A1B2C3D)"] };
        var rows = DashboardPanel.GimmickRows(shown);
        Check(rows.Count == 7 && rows[0].Kind == RowKind.Choice && rows[0].Label == "Direction" && rows[0].Action == DashboardAction.SnapRollDirection && rows[1].Label == "Direction from" && rows[2].Label == "Rotation point" && rows[3].Label == "Offset down (cm)" && rows[4].Label == "Rotation" && rows[5].Label == "Roll time (ms)" && rows[6].Label == "Delay (ms)" &&
            (int)DashboardAction.SnapRollDirection == 2478 && (int)DashboardAction.SnapRollDelayDown == 2479 && (int)DashboardAction.SnapRollDelayUp == 2480 && (int)DashboardAction.SnapRollAbsolute == 2481 && (int)DashboardAction.SnapRollOffsetDown == 2482 && (int)DashboardAction.SnapRollOffsetUp == 2483 && (int)DashboardAction.WristRollBack90 == 2477 && (int)DashboardAction.InfoItem == 2500,
            "The Snap Roll page has seven rows (Direction, Direction from, Rotation point, Offset down, Rotation, Roll time, Delay), the new actions have the explicit values 2478 to 2483 and the others did not move");

        string[] values = ["Forward / back", "Sideways", "Turn"];
        string[] hints = ["+ rolls you forward, − backward.", "+ rolls you to the right, − to the left.", "+ turns you to the right, − to the left."];
        bool texts = true;
        foreach (var direction in Enum.GetValues<SnapRollDirection>())
        {
            var state = shown with { SnapRollDirection = direction };
            var row = DashboardPanel.GimmickRows(state)[0];
            texts &= row.Value == values[(int)direction] && DashboardPanel.GimmickHintText(state).Contains(hints[(int)direction]) && ClickCentreGives(state, DashboardAction.SnapRollDirection);
            foreach (var other in hints.Where(hint => hint != hints[(int)direction])) texts &= !DashboardPanel.GimmickHintText(state).Contains(other);
        }
        Check(texts, "The Direction row shows Forward / back, Sideways or Turn with its own hint under it, and a click on it hits the row");

        // Pressing goes to the next value and wraps; it is saved.
        var seen = new List<SnapRollDirection> { window.PanelStateNow.SnapRollDirection };
        for (int i = 0; i < 4; i++)
        {
            window.Act(DashboardAction.SnapRollDirection);
            seen.Add(window.PanelStateNow.SnapRollDirection);
        }
        Check(seen.SequenceEqual([SnapRollDirection.ForwardBack, SnapRollDirection.Sideways, SnapRollDirection.Turn, SnapRollDirection.ForwardBack, SnapRollDirection.Sideways]) && window.SettingsNow.SnapRollDirection == SnapRollDirection.Sideways && window.SnapRollDirectionNow == SnapRollDirection.Sideways,
            "The Direction row goes Forward / back, Sideways, Turn and wraps to Forward / back; the setting follows");

        // Every text fits, Roll time stays dimmed while Instant.
        DashboardPanel.TextOverflows.Clear();
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            foreach (var direction in Enum.GetValues<SnapRollDirection>())
                foreach (var state in new[] { shown with { SnapRollDirection = direction }, shown with { SnapRollDirection = direction, SnapRollInstant = true }, shown with { SnapRollDirection = direction, SnapRollPivot = DragPivot.RightController, SnapRollMs = 600000, SnapRollDelayMs = 600000 } })
                    DashboardPanel.DrawSnapRollPage(graphics, state);
        var instant = shown with { SnapRollInstant = true, SnapRollDirection = SnapRollDirection.Turn };
        Check(DashboardPanel.TextOverflows.Count == 0 && !HasTarget(instant, DashboardAction.SnapRollTimeUp) && HasTarget(instant, DashboardAction.SnapRollDirection) && HasTarget(shown, DashboardAction.SnapRollTimeUp),
            "Every text of the Snap Roll page fits in all three directions, and Roll time is still dimmed while Instant: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(6)));
        DashboardPanel.TextOverflows.Clear();
        using (var panelBitmap = new DashboardPanel())
            foreach (var direction in Enum.GetValues<SnapRollDirection>())
                panelBitmap.Render(shown with { SnapRollDirection = direction });
        Check(DashboardPanel.TextOverflows.Count == 0, "The whole page (description, rows, hints, sidebar hint) fits with the new texts: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(6)));
        Check(Gimmicks.Pages[page].Description.Contains("+ / −") && Gimmicks.Pages[page].WristHint.Contains("+45°, −45°, +90° and −90°"), "The page description and the sidebar hint name the + / − buttons");
    }

    private static void SnapDirectionWristChecks()
    {
        WristToggle[] rolls = [WristToggle.RollForward45, WristToggle.RollBack45, WristToggle.RollForward90, WristToggle.RollBack90];
        string[] labels = ["+45°", "−45°", "+90°", "−90°"];
        string[] names = ["Roll +45°", "Roll −45°", "Roll +90°", "Roll −90°"];
        bool texts = true;
        for (int i = 0; i < 4; i++)
        {
            var item = WristMenu.Toggles.First(toggle => toggle.Toggle == rolls[i]);
            var entry = WristLayout.Catalog(null).First(e => e.Toggle == rolls[i]);
            texts &= item.Label == labels[i] && item.Name == names[i] && entry.Label == labels[i] && entry.Name == names[i] && entry.Key == "toggle:" + rolls[i];
        }
        Check(texts && labels[1][0] == '−' && names[3].Contains('−') && !labels.Concat(names).Any(text => text.Contains("forward", StringComparison.OrdinalIgnoreCase) || text.Contains("back", StringComparison.OrdinalIgnoreCase)),
            "The four wrist buttons read +45°, −45°, +90°, −90° (real minus sign) and are named Roll +45° ... Roll −90° in the editor, with their old keys");

        // A saved layout with the old keys still loads onto the same four buttons.
        var layout = WristLayout.Create(["toggle:RollForward45", "toggle:RollBack45", "toggle:RollForward90", "toggle:RollBack90"], 4, 1, null);
        Check(layout.Entries.Select(entry => entry.Toggle).SequenceEqual(rolls.Select(toggle => (WristToggle?)toggle)), "A saved layout with toggle:RollForward45 / RollBack45 / RollForward90 / RollBack90 still loads onto the same four buttons");

        // The labels fit a button at the full label size on every grid width.
        bool fits = true;
        string worst = "";
        using var bitmap = new Bitmap(8, 8);
        using var g = Graphics.FromImage(bitmap);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var format = new StringFormat { FormatFlags = StringFormatFlags.NoWrap };
        for (int columns = WristLayout.MinColumns; columns <= WristLayout.MaxColumns; columns++)
        {
            var grid = WristLayout.Create(["toggle:RollForward45", "toggle:RollBack45", "toggle:RollForward90", "toggle:RollBack90"], columns, 1, null);
            for (int slot = 0; slot < Math.Min(4, columns); slot++)
            {
                var bounds = grid.Bounds(slot);
                using var font = InterfaceStyle.CreateFont(Math.Min(34, bounds.Height * 5 / 10), semibold: true);
                float width = g.MeasureString(labels[slot], font, 10000, format).Width;
                if (width > bounds.Width - 24) { fits = false; worst = $"{labels[slot]} {width:0} of {bounds.Width} at {columns} columns"; }
            }
        }
        Check(fits, "The four labels fit their button at the full label size at every grid width 1 to 10 " + worst);
    }
}
