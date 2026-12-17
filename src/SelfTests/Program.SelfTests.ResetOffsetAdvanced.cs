// Self-tests: Reset Offset Advanced, instant Reset (TestResetOffsetAdvanced): the six numbers of a slot on the live rig, the header shows what was entered, level part in the calibration, tilt in the driver (SET).
using System.Numerics;

internal static partial class Program
{
    /// <summary>One Reset Offset slot as typed on the Advanced page: X, height and Z in cm, yaw, pitch and roll in degrees.</summary>
    private readonly record struct AdvSlot(int X = 0, int H = 0, int Z = 0, int Yaw = 0, int Pitch = 0, int Roll = 0);

    private static void TestResetOffsetAdvanced(SelfTestContext ctx)
    {
        try
        {
            AdvancedInstantChecks();
            AdvancedInstantRigChecks();
            AdvancedSmoothChecks();
            AdvancedSmoothRigChecks();
            AdvancedSettingsChecks();
            AdvancedPageChecks();
        }
        finally { AppClock.TestNow = null; }
    }

    /// <summary>Saves the four slots, the Advanced switch and the picked slot into the rig's window (the load path, as a settings file would).</summary>
    private static void AdvPick(SmoothResetRig rig, bool advanced, int slot, params AdvSlot[] slots)
    {
        AdvSlot At(int i) => i < slots.Length ? slots[i] : default;
        rig.Window.ApplySavedForTest(rig.Window.SettingsNow with
        {
            ResetOffsetAdvanced = advanced, ResetOffsetSlot = slot,
            ResetOffset1Cm = At(0).H, ResetOffset2Cm = At(1).H, ResetOffset3Cm = At(2).H, ResetOffset4Cm = At(3).H,
            ResetOffsetXCm = SlotInts.Of([At(0).X, At(1).X, At(2).X, At(3).X]), ResetOffsetZCm = SlotInts.Of([At(0).Z, At(1).Z, At(2).Z, At(3).Z]),
            ResetOffsetYawDeg = SlotInts.Of([At(0).Yaw, At(1).Yaw, At(2).Yaw, At(3).Yaw]), ResetOffsetPitchDeg = SlotInts.Of([At(0).Pitch, At(1).Pitch, At(2).Pitch, At(3).Pitch]),
            ResetOffsetRollDeg = SlotInts.Of([At(0).Roll, At(1).Roll, At(2).Roll, At(3).Roll]),
        });
    }

    /// <summary>M applied to a point of the start's play space: the slot's move after its turn (yaw about up, then pitch, then roll: R = Ry * Rx * Rz).</summary>
    private static Vector3 AdvM(AdvSlot s, Vector3 point)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, s.Yaw * MathF.PI / 180) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, s.Pitch * MathF.PI / 180) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, s.Roll * MathF.PI / 180);
        return new Vector3(s.X, s.H, s.Z) / 100f + Vector3.Transform(point, turn);
    }

    /// <summary>The rig after the driver and the app have run a few ticks: the SET (if any) is seen and the header read.</summary>
    private static void AdvSettle(SmoothResetRig rig)
    {
        rig.DriverRuns(3);
        rig.Tick();
        rig.Tick();
    }

    /// <summary>A rig whose start is yawed and moved (the play space was recentered somewhere else), with the window's start taken from it.</summary>
    private static SmoothResetRig AdvRig(TeleportMode mode, bool movedStart, Quaternion rotation = default, Vector3 translation = default)
    {
        var upright = NewUprightCalibration();
        return new SmoothResetRig(mode, rotation == default ? Quaternion.Identity : rotation, translation,
            start: movedStart ? upright.TurnAroundHead(upright.Origin.Position + new Vector3(.4f, 0, .2f), .9f).Shift(new Vector3(1.3f, 0, -.7f)) : null);
    }

    private static readonly (string Name, AdvSlot Slot)[] AdvPoses =
    [
        ("X 60 cm", new(X: 60)), ("Z -80 cm", new(Z: -80)), ("Height 120 cm", new(H: 120)), ("Yaw 40", new(Yaw: 40)), ("Pitch 30", new(Pitch: 30)), ("Roll -25", new(Roll: -25)),
        ("mixed 1", new(30, 50, -40, -70, 25, 15)), ("mixed 2", new(-100, -20, 60, 120, -35, -40)),
    ];

    // Every single coordinate and two mixed poses, on a plain start and a yawed, moved start: the header shows the entered numbers, the centre of the play space lands at (X, H, Z), a head off the centre at M * its start point.
    private static void AdvancedInstantRigChecks()
    {
        foreach (bool moved in new[] { false, true })
            foreach (var (name, slot) in AdvPoses)
            {
                using var rig = AdvRig(TeleportMode.SpaceDrag, moved);
                var start = rig.Space.StartingCalibration ?? rig.Start;
                var startHead = start.Origin.Unrotate(rig.RawHead - start.Origin.Position);
                AdvPick(rig, true, 1, slot);
                rig.Tick();
                rig.Window.ResetPlaySpaceForTest();
                AdvSettle(rig);
                var (offset, rotation) = rig.Window.DisplayedPoseForTest();
                var centre = rig.Calibration.Origin.Unrotate(Vector3.Transform(start.Origin.Position, rig.Rotation) + rig.Translation - rig.Calibration.Origin.Position);
                var expectedHead = AdvM(slot, startHead);
                var want = new Vector3(slot.X, slot.H, slot.Z) / 100f;
                bool header = Vector3.Distance(offset, want) < .011f && rotation is { } angles && MathF.Abs(angles.X - slot.Pitch) < .11f && MathF.Abs(angles.Y - slot.Yaw) < .11f && MathF.Abs(angles.Z - slot.Roll) < .11f;
                Check(header, $"Advanced Reset {name}{(moved ? " (yawed, moved start)" : "")}: the header shows the entered numbers (offset {offset}, pitch/yaw/roll {rotation})");
                Check(Vector3.Distance(centre, want) < 1e-3f && Vector3.Distance(rig.AppSeen, expectedHead) < 1.5e-3f,
                    $"Advanced Reset {name}{(moved ? " (yawed, moved start)" : "")}: the play space centre is seen at X/H/Z ({centre}), a head off the centre lands at M times its start point ({rig.AppSeen} against {expectedHead})");
                var seenBefore = (rig.Calibration, rig.Rotation, rig.Translation);
                rig.Window.ResetPlaySpaceForTest();
                AdvSettle(rig);
                var (offset2, rotation2) = rig.Window.DisplayedPoseForTest();
                Check(offset2 == offset && rotation2 == rotation && NearCalibration(seenBefore.Calibration, rig.Calibration) && Quaternion.Dot(seenBefore.Rotation, rig.Rotation) is > .99999f or < -.99999f && Vector3.Distance(seenBefore.Translation, rig.Translation) < 1e-4f,
                    $"Advanced Reset {name}{(moved ? " (yawed, moved start)" : "")}: a second Reset gives the same pose");
            }
    }

    // Height-only slots give exactly today's results, with Advanced on or off; Advanced off ignores the other values.
    private static void AdvancedInstantChecks()
    {
        foreach (bool advanced in new[] { false, true })
        {
            using var old = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero);
            using var twin = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero);
            AdvPick(old, advanced, 1, new AdvSlot(H: 150));
            old.Tick();
            old.Window.ResetPlaySpaceForTest();
            twin.Window.ResetPlaySpaceForTest(1.5f); // the old float way
            var raisedStart = old.Start.Shift(Vector3.UnitY * 1.5f, allowHeight: true); // what the height-only Reset has always done, built here
            Check(old.Calibration.Matches(raisedStart) && old.Calibration.Origin.Position == raisedStart.Origin.Position && old.Calibration.Matches(twin.Calibration) && old.Calibration.Origin.Position == twin.Calibration.Origin.Position && old.Window.ReadyTextsForTest().Ready == "Play space restored at 150 cm." && old.Channel!.View.ReadInt32(4) == 0,
                $"A height-only slot ({(advanced ? "Advanced on" : "Advanced off")}) gives the same Reset as before: the same calibration, the same text, the driver cleared (command 0)");
        }
        // A tilted Reset and a plain Reset right after it, before the driver ran a pose: the waiting SET is taken back (epoch 0), so it can never land later.
        using (var twice = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            AdvPick(twice, true, 1, new AdvSlot(Roll: 30));
            twice.Tick();
            twice.Window.ResetPlaySpaceForTest();
            int waiting = twice.Channel!.View.ReadInt32(704 + 8);
            AdvPick(twice, true, 0, new AdvSlot(Roll: 30));
            twice.Window.ResetPlaySpaceForTest();
            int left = twice.Channel.View.ReadInt32(704 + 8);
            AdvSettle(twice);
            Check(waiting != 0 && left == 0 && RotationDegrees(twice.Rotation) < .01, $"A plain Reset right after a tilted one takes the waiting tilt back (epoch {waiting}, then {left})");
        }
        using var off = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero);
        AdvPick(off, false, 1, new AdvSlot(40, 150, -30, 25, 20, 10));
        off.Tick();
        var heightOnly = off.Window.ResetOffsetPoseNow;
        off.Window.ResetPlaySpaceForTest();
        AdvSettle(off);
        var (position, angles) = off.Window.DisplayedPoseForTest();
        Check(heightOnly.IsHeightOnly && MathF.Abs(heightOnly.Height - 1.5f) < 1e-6f && MathF.Abs(position.X) < .011f && MathF.Abs(position.Z) < .011f && MathF.Abs(position.Y - 1.5f) < .011f && angles is { } a && MathF.Abs(a.X) < .11f && MathF.Abs(a.Y) < .11f && MathF.Abs(a.Z) < .11f,
            "With Advanced off only the height counts: X, Z, yaw, pitch and roll are kept but not used");
    }

    // The instant Reset with the driver the app has, an older one, none, Rubber Band on, a Snap Roll and Upright afterwards.
    private static void AdvancedSmoothChecks()
    {
        var tilted = new AdvSlot(30, 50, -40, -70, 25, 15);
        // An older driver (turn version 3): X, height, Z and yaw work, the tilt is left out and the text says what to do; no driver at all: another text.
        foreach (var (name, turnVersion, expected) in new[] { ("an older driver (turn version 3)", 3, "Play space restored at offset 1. Pitch and Roll need the updated driver. Restart SteamVR."), ("turn version 2", 2, "Play space restored at offset 1. Pitch and Roll need the updated driver. Restart SteamVR.") })
        {
            using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, turnVersion: turnVersion);
            AdvPick(rig, true, 1, tilted);
            rig.Tick();
            rig.Window.ResetPlaySpaceForTest();
            AdvSettle(rig);
            var (offset, rotation) = rig.Window.DisplayedPoseForTest();
            bool level = Vector3.Distance(offset, new Vector3(.3f, .5f, -.4f)) < .011f && rotation is { } a && MathF.Abs(a.X) < .11f && MathF.Abs(a.Z) < .11f && MathF.Abs(a.Y + 70) < .11f;
            Check(level && rig.Window.ReadyTextsForTest().Ready == expected && RotationDegrees(rig.Rotation) < .01 && rig.Translation.Length() < 1e-4f,
                $"A Reset with {name}: X, height, Z and yaw are applied in the calibration, pitch and roll are left out (driver untouched), the text says so ({rig.Window.ReadyTextsForTest().Ready})");
        }
        using (var none = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, withDriver: false))
        {
            AdvPick(none, true, 1, tilted);
            none.Window.ResetPlaySpaceForTest();
            Check(none.Window.ReadyTextsForTest().Ready == "Play space restored at offset 1. Pitch and Roll need the SteamVR driver." && none.Space.Offset.Y > .49f,
                $"A Reset without a driver applies the level part and says Pitch and Roll need the SteamVR driver ({none.Window.ReadyTextsForTest().Ready})");
        }
        // The text of a normal Reset: height-only as before, anything else names the slot.
        using (var text = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            AdvPick(text, true, 2, new AdvSlot(H: 150), new AdvSlot(Z: 50));
            text.Tick();
            text.Window.ResetPlaySpaceForTest();
            string second = text.Window.ReadyTextsForTest().Ready;
            AdvPick(text, true, 1, new AdvSlot(H: 150), new AdvSlot(Z: 50));
            text.Window.ResetPlaySpaceForTest();
            Check(second == "Play space restored at offset 2." && text.Window.ReadyTextsForTest().Ready == "Play space restored at 150 cm.", $"The Reset text: a slot with more than a height names the slot ({second}), a height-only one keeps its text");
        }
        // The flip rule: with Spiderman mode on no offset applies at all, not even a tilt.
        using (var flip = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            AdvPick(flip, true, 1, tilted);
            flip.Space.Drag(flip.Start, new Vector3(0, .3f, 0));
            flip.Window.Act(DashboardAction.GimmickToggle + Gimmicks.SpidermanPage);
            bool none = flip.Window.ResetOffsetPoseNow.IsNone;
            flip.Window.ResetPlaySpaceForTest();
            Check(flip.Window.IsGimmickOn && none && flip.Calibration.Matches(flip.Start) && flip.Window.FloorRaiseForTest == 0 && flip.Window.ReadyTextsForTest().Ready == "Play space restored.",
                "With Spiderman mode on a Reset with a tilted slot goes to the start and applies no offset (flip rule)");
        }
        // Rubber Band on: the band anchors at the tilted pose and stays there.
        using (var band = BandRig(null, null, false, settings: s => s))
        {
            BandOn(band);
            BandTicks(band, 4);
            AdvPick(band, true, 1, tilted);
            band.Window.ResetPlaySpaceForTest();
            BandTicks(band, 6);
            var (offset, rotation) = band.Window.DisplayedPoseForTest();
            var anchor = band.BandAnchorNow;
            bool atPose = Vector3.Distance(offset, new Vector3(.3f, .5f, -.4f)) < .011f && rotation is { } r && MathF.Abs(r.X - 25) < .11f && MathF.Abs(r.Y + 70) < .11f && MathF.Abs(r.Z - 15) < .11f;
            bool anchored = Vector3.Distance(anchor.Translation, band.Translation) < 1e-4f && RotationDegrees(Quaternion.Normalize(anchor.Rotation * Quaternion.Inverse(band.Rotation))) < .01;
            var before = (band.Translation, band.Rotation);
            BandTicks(band, 40);
            bool stays = Vector3.Distance(before.Translation, band.Translation) < 1e-4f && RotationDegrees(Quaternion.Normalize(before.Rotation * Quaternion.Inverse(band.Rotation))) < .01;
            Check(band.BandIsOn && atPose && anchored && stays, $"Rubber Band on: a Reset with a tilt shows the entered numbers, the band's anchor is the tilted pose and nothing pulls it back (at the pose {atPose}, anchored {anchored}, stays {stays})");
        }
    }

    // Smooth Reset into a tilted pose: the flight ends exactly where an instant Reset puts you, way and turn end together, no step at the touchdown.
    private static void AdvancedSmoothRigChecks()
    {
        var pose = new AdvSlot(30, 50, -40, -70, 25, 15);
        var cases = new (string Name, TeleportMode Mode, Quaternion Rotation, Vector3 Translation, bool Moved, int Kind)[]
        {
            ("from rest, nothing offset", TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, false, 0),
            ("from rest on a yawed, moved start", TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, true, 0),
            ("from a far tilted offset", TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, false, 0),
            ("from a far tilted offset on a yawed, moved start", TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, true, 0),
            ("with a 400 ms app stall (replan)", TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, false, 1),
            ("with a second press in the middle", TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, false, 2),
            ("with a glide handed over", TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, false, 3),
        };
        foreach (var (name, mode, rotation, translation, moved, kind) in cases)
        {
            using var rig = AdvRig(mode, moved, rotation, translation);
            using var twin = AdvRig(mode, moved, rotation, translation);
            AdvPick(rig, true, 1, pose);
            AdvPick(twin, true, 1, pose);
            rig.Tick();
            if (kind == 3)
            {
                rig.StartGlide(new Vector3(6, 0, 0), new Vector3(0, 1.2f, 0), rig.RawHead + new Vector3(.4f, 0, 0), 20, 20);
                for (int tick = 0; tick < 12; tick++) rig.Tick();
            }
            var samples = new List<(Vector3 Head, Quaternion Turn)>();
            int flying = 0;
            var run = SmoothFly(rig, each: r =>
            {
                samples.Add((r.AppSeen, Quaternion.Normalize(Quaternion.Conjugate(FlightSteering.Orientation(r.Calibration.Origin)) * r.Rotation)));
                flying++;
                if (kind == 1 && flying == 15) r.Tick(ms: 400); // the app stalls 400 ms while the driver runs on: the flight is planned again
                if (kind == 2 && flying == 20) r.Window.Act(DashboardAction.WristSmoothReset);
            });
            rig.PosesRun = true;
            AdvSettle(rig);
            twin.Window.ResetPlaySpaceForTest();
            AdvSettle(twin);
            var (offset, angles) = rig.Window.DisplayedPoseForTest();
            bool header = Vector3.Distance(offset, new Vector3(.3f, .5f, -.4f)) < .011f && angles is { } a && MathF.Abs(a.X - 25) < .11f && MathF.Abs(a.Y + 70) < .11f && MathF.Abs(a.Z - 15) < .11f;
            bool sameAsInstant = NearCalibration(rig.Calibration, twin.Calibration) && Vector3.Distance(rig.AppSeen, twin.AppSeen) < 2e-3f && RotationDegrees(Quaternion.Normalize(rig.Rotation * Quaternion.Inverse(twin.Rotation))) < .1;
            Check(run is not null && !rig.Window.SmoothResetRunning && header && sameAsInstant && rig.Window.ReadyTextsForTest().Ready == "Play space restored at offset 1.",
                $"Smooth Reset into a tilted pose {name}: it flies and lands exactly where the instant Reset puts you, the header shows the entered numbers (offset {offset}, angles {angles}, ran {run?.EndAt - run?.StartAt} ms)");
            if (run is null || samples.Count < 6 || kind == 2) continue;
            // No step at the touchdown: the move from the last flying sample to the end is no bigger than the largest step of the flight, for the head and for the turn.
            float biggest = 0;
            double biggestTurn = 0;
            for (int i = 1; i < samples.Count; i++)
            {
                biggest = Math.Max(biggest, Vector3.Distance(samples[i].Head, samples[i - 1].Head));
                biggestTurn = Math.Max(biggestTurn, RotationDegrees(Quaternion.Normalize(samples[i].Turn * Quaternion.Inverse(samples[i - 1].Turn))));
            }
            var endTurn = Quaternion.Normalize(Quaternion.Conjugate(FlightSteering.Orientation(rig.Calibration.Origin)) * rig.Rotation);
            float lastStep = Vector3.Distance(samples[^1].Head, rig.AppSeen);
            double lastTurn = RotationDegrees(Quaternion.Normalize(endTurn * Quaternion.Inverse(samples[^1].Turn)));
            Check(lastStep <= biggest * 1.5f + .003f && lastTurn <= biggestTurn * 1.5 + .2,
                $"Smooth Reset into a tilted pose {name}: no step at the touchdown (head {lastStep * 1000:0.0} mm against the largest step {biggest * 1000:0.0} mm, turn {lastTurn:0.00} degrees against {biggestTurn:0.00})");
            // Way and turn end together: when the head is within 5 cm of the end the turn is within a few degrees of its end too.
            int near = samples.FindIndex(s => Vector3.Distance(s.Head, rig.AppSeen) < .05f);
            double turnThere = near < 0 ? 999 : RotationDegrees(Quaternion.Normalize(endTurn * Quaternion.Inverse(samples[near].Turn)));
            double turnAtStart = RotationDegrees(Quaternion.Normalize(endTurn * Quaternion.Inverse(samples[0].Turn)));
            Check(near >= 0 && turnThere < Math.Max(4, turnAtStart * .1), $"Smooth Reset into a tilted pose {name}: way and turn end together (5 cm from the end the turn still has {turnThere:0.0} of {turnAtStart:0.0} degrees to go; {samples.Count} samples, the last {lastStep * 1000:0.0} mm from the end, the closest {samples.Min(s => Vector3.Distance(s.Head, rig.AppSeen)) * 1000:0.0} mm)");
        }
        // A second press while it flies, a Reset while it flies: the instant Reset ends the flight at the pose (a stopped flight does not stay half tilted).
        using (var rig = AdvRig(TeleportMode.SpaceDrag3D, false, SmoothTurned, SmoothFar))
        {
            AdvPick(rig, true, 1, pose);
            rig.Tick();
            int flying = 0;
            SmoothFly(rig, each: r =>
            {
                if (++flying == 25) r.Window.ResetPlaySpaceForTest();
            }, limitMs: 4000);
            AdvSettle(rig);
            var (offset, angles) = rig.Window.DisplayedPoseForTest();
            Check(!rig.Window.SmoothResetRunning && flying >= 25 && Vector3.Distance(offset, new Vector3(.3f, .5f, -.4f)) < .011f && angles is { } a && MathF.Abs(a.X - 25) < .11f && MathF.Abs(a.Y + 70) < .11f && MathF.Abs(a.Z - 15) < .11f,
                $"A Reset while the Smooth Reset flies stops the flight at the entered pose (offset {offset}, angles {angles})");
        }
        // The pick changes in the middle of the flight: the flight keeps the pose it started with.
        using (var rig = AdvRig(TeleportMode.SpaceDrag3D, false, SmoothTurned, SmoothFar))
        {
            AdvPick(rig, true, 1, pose, new AdvSlot(H: 100));
            rig.Tick();
            int flying = 0;
            SmoothFly(rig, each: r => { if (++flying == 20) r.Window.Act(DashboardAction.WristResetOffset); });
            AdvSettle(rig);
            var (offset, angles) = rig.Window.DisplayedPoseForTest();
            Check(rig.Window.PanelStateNow.ResetOffsetSlot == 2 && Vector3.Distance(offset, new Vector3(.3f, .5f, -.4f)) < .011f && angles is { } a && MathF.Abs(a.X - 25) < .11f,
                $"A wrist Offset press during a tilted Smooth Reset changes the pick only: the flight lands at the pose it started with (offset {offset}, angles {angles})");
        }
        // Height-only through the new code is bit-identical to the old plan: the plan has no tilt and the same height.
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        using (var old = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            AdvPick(rig, true, 1, new AdvSlot(H: 150));
            ResetOffsetPick(old, 1, 150);
            rig.Tick();
            old.Tick();
            var a = SmoothFly(rig);
            var b = SmoothFly(old);
            Check(a is not null && b is not null && a.Plan.Duration == b.Plan.Duration && a.Plan.Height == b.Plan.Height && a.EndAt - a.StartAt == b.EndAt - b.StartAt && rig.Calibration.Matches(old.Calibration) && rig.Translation == old.Translation && rig.Rotation == old.Rotation,
                "A height-only slot flies the same Smooth Reset as before (same plan, same time, same end)");
        }
    }

    // Settings: defaults, round trip, old file, bad values, the slot rules with Advanced on and off, the steppers and chips.
    private static void AdvancedSettingsChecks()
    {
        Check(!new AppSettings().ResetOffsetAdvanced && !AppSettings.FreshDefaults.ResetOffsetAdvanced && new AppSettings().ResetOffsetXCm == SlotInts.Zero && AppSettings.FreshDefaults.ResetOffsetRollDeg == SlotInts.Zero &&
            new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true) is { ResetOffsetAdvanced: false, ResetOffsetEdit: 1 } && AppSettings.MaxResetOffsetDegrees == 180,
            "Advanced Reset Offset defaults: off, every X, Z, yaw, pitch and roll 0, edited slot 1, turns up to 180 degrees");
        string path = Path.Combine(Path.GetTempPath(), $"ovr-advanced-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            file.Save(new AppSettings
            {
                ResetOffsetAdvanced = true, ResetOffsetSlot = 2, ResetOffset1Cm = 150, ResetOffsetXCm = SlotInts.Of([10, -20, 0, 7]), ResetOffsetZCm = SlotInts.Of([0, 30, 0, 0]),
                ResetOffsetYawDeg = SlotInts.Of([0, -90, 0, 0]), ResetOffsetPitchDeg = SlotInts.Of([0, 25, 0, 0]), ResetOffsetRollDeg = SlotInts.Of([0, -15, 0, 180]),
            });
            var loaded = file.Load();
            bool roundTrip = loaded is { ResetOffsetAdvanced: true, ResetOffsetSlot: 2, ResetOffset1Cm: 150 } && loaded.ResetOffsetXCm == SlotInts.Of([10, -20, 0, 7]) && loaded.ResetOffsetZCm == SlotInts.Of([0, 30, 0, 0]) &&
                loaded.ResetOffsetYawDeg == SlotInts.Of([0, -90, 0, 0]) && loaded.ResetOffsetPitchDeg == SlotInts.Of([0, 25, 0, 0]) && loaded.ResetOffsetRollDeg == SlotInts.Of([0, -15, 0, 180]);
            using (var window = new MainWindow(connectOnShow: false))
            {
                window.ApplySavedForTest(loaded);
                roundTrip &= window.SettingsNow.ResetOffsetXCm == loaded.ResetOffsetXCm && window.SettingsNow.ResetOffsetRollDeg == loaded.ResetOffsetRollDeg && window.SettingsNow.ResetOffsetAdvanced &&
                    window.ResetOffsetPoseNow == ResetPose.FromSlot(-20, 0, 30, -90, 25, -15);
            }
            File.WriteAllText(path, "{ \"ResetOffset1Cm\": 40, \"ResetOffsetSlot\": 1 }");
            bool oldFile = file.Load() is { ResetOffsetAdvanced: false, ResetOffset1Cm: 40, ResetOffsetSlot: 1 } old && old.ResetOffsetXCm == SlotInts.Zero && old.ResetOffsetPitchDeg == SlotInts.Zero;
            File.WriteAllText(path, "{ \"ResetOffsetAdvanced\": true, \"ResetOffsetXCm\": [5000, -5000, 3], \"ResetOffsetZCm\": null, \"ResetOffsetYawDeg\": [400, -400], \"ResetOffsetPitchDeg\": [\"a\", 1.5, 181, -181], \"ResetOffsetRollDeg\": [1, 2, 3, 4, 5, 6], \"ResetOffsetSlot\": 1 }");
            var bad = file.Load();
            bool clamps = bad is { ResetOffsetAdvanced: true } && bad.ResetOffsetXCm == SlotInts.Of([1000, -1000, 3, 0]) && bad.ResetOffsetZCm == SlotInts.Zero && bad.ResetOffsetYawDeg == SlotInts.Of([180, -180, 0, 0]) &&
                bad.ResetOffsetPitchDeg == SlotInts.Of([0, 0, 180, -180]) && bad.ResetOffsetRollDeg == SlotInts.Of([1, 2, 3, 4]) && bad.ResetOffsetSlot == 1;
            File.WriteAllText(path, "{ \"ResetOffsetAdvanced\": false, \"ResetOffsetXCm\": [9, 0, 0, 0], \"ResetOffsetSlot\": 1 }");
            bool advancedOffUnpicks = file.Load() is { ResetOffsetSlot: 0, ResetOffsetAdvanced: false }; // slot 1 has only an X and Advanced is off: nothing counts, so it loads as none
            Check(roundTrip && oldFile && clamps && advancedOffUnpicks, $"Advanced Reset Offset settings: round trip ({roundTrip}), an old file gives zeros ({oldFile}), bad values and odd lists are clamped or zeroed ({clamps}), a slot with nothing that counts loads as none ({advancedOffUnpicks})");
        }
        finally { File.Delete(path); }

        // The slot rules: a slot is set when a value that counts is not 0; Advanced off counts the height only.
        using (var window = new MainWindow(connectOnShow: false))
        {
            window.ApplySavedForTest(AppSettings.FreshDefaults with { ResetOffsetAdvanced = true, ResetOffsetYawDeg = SlotInts.Of([0, 30, 0, 0]), ResetOffset3Cm = 20, ResetOffsetRollDeg = SlotInts.Of([0, 0, 0, -5]) });
            window.Act(DashboardAction.WristResetOffset);
            int first = window.PanelStateNow.ResetOffsetSlot;
            string label = window.ResetOffsetLabel;
            window.Act(DashboardAction.WristResetOffset);
            int second = window.PanelStateNow.ResetOffsetSlot;
            string heightText = window.ReadyTextsForTest().Ready;
            window.Act(DashboardAction.WristResetOffset);
            int third = window.PanelStateNow.ResetOffsetSlot;
            string tiltText = window.ReadyTextsForTest().Ready;
            window.Act(DashboardAction.WristResetOffset);
            int none = window.PanelStateNow.ResetOffsetSlot;
            Check(first == 2 && label == "Offset 2" && second == 3 && third == 4 && none == 0 && heightText == "Reset offset 3: 20 cm. Reset to go there." && tiltText == "Reset offset 4 on. Reset to go there.",
                $"Advanced on: the Offset button goes through every slot with a value that counts (yaw only counts), a height-only slot keeps its text, the others say \"Reset offset N on\" ({first}, {second}, {third}, {none}; {heightText} / {tiltText})");
            window.Act(DashboardAction.WristResetOffset); // slot 2 (yaw only)
            window.Act(DashboardAction.ResetOffsetAdvanced);
            bool advancedOff = !window.PanelStateNow.ResetOffsetAdvanced && window.PanelStateNow.ResetOffsetSlot == 0 && window.ResetOffsetPoseNow.IsNone && window.SettingsNow.ResetOffsetYawDeg == SlotInts.Of([0, 30, 0, 0]);
            window.Act(DashboardAction.WristResetOffset);
            bool offCycle = window.PanelStateNow.ResetOffsetSlot == 3 && window.ResetOffsetLabel == "Offset" && window.ResetOffsetPoseNow == ResetPose.OfHeight(.2f);
            Check(advancedOff && offCycle, "Switching Advanced off unpicks a slot that then has nothing set, keeps the saved numbers, and only the heights count again (slot 3, 20 cm)");
            window.Act(DashboardAction.ResetOffsetAdvanced);
            window.Act(DashboardAction.ResetOffsetEdit2);
            window.Act(DashboardAction.ResetOffsetXUp);
            bool editedOnly = window.PanelStateNow is { ResetOffsetEdit: 2, ResetOffsetSlot: 3 } && window.PanelStateNow.ResetOffsetEditValues == new ResetOffsetValues(1, 0, 0, 30, 0, 0) && window.SettingsNow.ResetOffsetXCm == SlotInts.Of([0, 1, 0, 0]);
            Check(editedOnly, "The Edit offset chips only choose which slot the rows edit: the picked slot stays, the rows show and change that slot's numbers");
        }

        // Steppers: step 1, the limits, triple press to 0, the height row is the edited slot's, the picked slot is unpicked when it empties.
        using (var window = new MainWindow(connectOnShow: false))
        {
            window.ApplySavedForTest(AppSettings.FreshDefaults with { ResetOffsetAdvanced = true });
            var all = new[] { (DashboardAction.ResetOffsetXDown, DashboardAction.ResetOffsetXUp, 1000), (DashboardAction.ResetOffsetZDown, DashboardAction.ResetOffsetZUp, 1000), (DashboardAction.ResetOffsetYawDown, DashboardAction.ResetOffsetYawUp, 180),
                (DashboardAction.ResetOffsetPitchDown, DashboardAction.ResetOffsetPitchUp, 180), (DashboardAction.ResetOffsetRollDown, DashboardAction.ResetOffsetRollUp, 180) };
            bool limits = true, steps = true, triple = true, stepAll = true;
            window.Act(DashboardAction.ResetOffsetEdit3);
            foreach (var (down, up, limit) in all)
            {
                window.Act(up);
                steps &= ResetOffsetValueOf(window, down) == 1;
                for (int i = 0; i < limit + 20; i++) window.Act(up);
                limits &= ResetOffsetValueOf(window, down) == limit;
                for (int i = 0; i < 2 * limit + 20; i++) window.Act(down);
                limits &= ResetOffsetValueOf(window, down) == -limit;
                window.ResetStepper(down);
                triple &= ResetOffsetValueOf(window, down) == 0;
                stepAll &= MainWindow.IsStepAction(down) && MainWindow.IsStepAction(up) && (int)up - (int)down == 1;
            }
            Check(steps && limits && triple && stepAll, $"Advanced steppers move by 1 up to +-1000 cm and +-180 degrees, a triple press sets 0, every one is a step action ({steps}, {limits}, {triple}, {stepAll})");
            window.ApplySavedForTest(AppSettings.FreshDefaults with { ResetOffsetAdvanced = true, ResetOffsetSlot = 1, ResetOffsetPitchDeg = SlotInts.Of([1, 0, 0, 0]) });
            window.Act(DashboardAction.ResetOffsetEdit1);
            window.Act(DashboardAction.ResetOffsetPitchDown);
            Check(window.PanelStateNow.ResetOffsetSlot == 0 && window.SettingsNow.ResetOffsetPitchDeg == SlotInts.Zero && window.SettingsNow.ResetOffsetSlot == 0, "Taking the last value that counts out of the picked slot unpicks it");
        }
    }

    private static int ResetOffsetValueOf(MainWindow window, DashboardAction down)
    {
        var values = window.PanelStateNow.ResetOffsetEditValues;
        return down switch
        {
            DashboardAction.ResetOffsetXDown => values.X, DashboardAction.ResetOffsetZDown => values.Z, DashboardAction.ResetOffsetYawDown => values.Yaw,
            DashboardAction.ResetOffsetPitchDown => values.Pitch, DashboardAction.ResetOffsetRollDown => values.Roll, _ => values.Height,
        };
    }

    /// <summary>The Reset Offset page with Advanced on and the given values (and the edited slot).</summary>
    private static PanelState AdvancedPageState(MainWindow window, bool advanced, int edit = 1, ResetOffsetValues values = default)
    {
        var shown = window.PanelStateNow;
        return shown with { ResetOffsetAdvanced = advanced, ResetOffsetEdit = edit, ResetOffsetEditValues = values };
    }

    // The page: the Advanced button in the card's header line, the rows, hits, steppers, chips, no overflow.
    private static void AdvancedPageChecks()
    {
        int page = Gimmicks.ResetOffsetPage;
        using var window = new MainWindow(connectOnShow: false);
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + page);
        var off = AdvancedPageState(window, false);
        var rowsOff = DashboardPanel.GimmickRows(off);
        var button = DashboardPanel.GimmickHeaderButton(off);
        var card = DashboardPanel.GimmickCardBounds(off);
        int rowsRight = rowsOff.Max(row => row.Tile.Right);
        Check(rowsOff.Count == 4 && rowsOff.All(row => row.Kind == RowKind.Stepper) && button is { Label: "Advanced", Action: DashboardAction.ResetOffsetAdvanced, On: false, Kind: RowKind.Switch },
            "Advanced off: the page keeps its four steppers and the card has an Advanced button, not lit");
        Check(button is { } b && b.Tile.Right == rowsRight && Math.Abs(b.Tile.Y + b.Tile.Height / 2 - (card.Y + 34)) <= 1 && b.Tile.Y >= card.Y && b.Tile.Bottom <= card.Y + 64 && b.Tile.Height == 46,
            $"The Advanced button is on the right (its right edge {button?.Tile.Right} is the row tiles' right edge {rowsRight}) and centred on the Settings title (centre {button?.Tile.Y + button?.Tile.Height / 2} against {card.Y + 34}), inside the header line");
        Check(Enumerable.Range(0, Gimmicks.Pages.Length).Where(i => i != page).All(i => DashboardPanel.GimmickHeaderButton(off with { Gimmick = i }) is null),
            "No other Gimmicks page has the button");
        var on = AdvancedPageState(window, true, 2, new ResetOffsetValues(-12, 34, 56, -78, 90, -45)) with { ResetOffsetFromHeadset = false };
        var rows = DashboardPanel.GimmickRows(on);
        var lit = DashboardPanel.GimmickHeaderButton(on);
        string hints = DashboardPanel.GimmickHintText(on);
        Check(lit is { On: true } && rows.Count == 8 && rows[0] is { Kind: RowKind.Segment, Label: "Edit offset", Value: "1|2|3|4", Chips: 4, Picked: 1, Action: DashboardAction.ResetOffsetEdit1 } &&
            rows[1] is { Kind: RowKind.Segment, Label: "Offset from", Value: "Center|Headset", Chips: 2, On: false, Action: DashboardAction.ResetOffsetFromHeadset } &&
            rows.Skip(2).Select(row => (row.Label, row.Value)).SequenceEqual([("X (cm)", "-12"), ("Yaw (°)", "-78"), ("Height (cm)", "34"), ("Pitch (°)", "90"), ("Z (cm)", "56"), ("Roll (°)", "-45")]) &&
            new[] { "All values 0 = off.", "Turns around the play space center.", "+ moves you to the right.", "+ turns you to the left.", "+ moves you up.", "+ tips your view up.", "+ moves you back.", "+ tilts your head to the left." }.All(hints.Contains),
            "Advanced on: a lit button, the Edit offset chips 1|2|3|4 (slot 2 picked), the Offset from chips Center|Headset (Center picked), a hint under each, and the rows X | Yaw, Height | Pitch, Z | Roll with plain numbers and a hint for each");
        Check(rows.Skip(1).Where(row => row.Label.StartsWith("Height")).All(row => row.Action == DashboardAction.ResetOffset2Down && row.Up == DashboardAction.ResetOffset2Up) &&
            DashboardPanel.GimmickRows(AdvancedPageState(window, true, 4)).Skip(1).First(row => row.Label.StartsWith("Height")) is { Action: DashboardAction.ResetOffset4Down, Value: "0" },
            "The Height row of the Advanced page is the edited slot's height row, and 0 shows as 0");
        // Every control answers a click in its middle; chips: the picked one does not, the others give the edit action; the button too.
        var coordinates = new[] { DashboardAction.ResetOffsetXDown, DashboardAction.ResetOffsetXUp, DashboardAction.ResetOffsetZDown, DashboardAction.ResetOffsetZUp, DashboardAction.ResetOffsetYawDown, DashboardAction.ResetOffsetYawUp,
            DashboardAction.ResetOffsetPitchDown, DashboardAction.ResetOffsetPitchUp, DashboardAction.ResetOffsetRollDown, DashboardAction.ResetOffsetRollUp, DashboardAction.ResetOffset2Down, DashboardAction.ResetOffset2Up };
        bool clicks = coordinates.All(action => ClickCentreGives(on, action)) && ClickCentreGives(on, DashboardAction.ResetOffsetAdvanced) && ClickCentreGives(off, DashboardAction.ResetOffsetAdvanced);
        var targets = PanelTargets(on);
        bool chips = new[] { DashboardAction.ResetOffsetEdit1, DashboardAction.ResetOffsetEdit3, DashboardAction.ResetOffsetEdit4 }.All(action => ClickCentreGives(on, action)) && !targets.Any(t => t.Action == DashboardAction.ResetOffsetEdit2);
        Check(clicks && chips && Enumerable.Range(0, 10).Select(i => (int)DashboardAction.ResetOffsetXDown + i).SequenceEqual(coordinates.Take(10).Select(a => (int)a)) &&
            (int)DashboardAction.ResetOffsetAdvanced == 2600 && (int)DashboardAction.ResetOffsetEdit1 == 2601 && (int)DashboardAction.ResetOffsetEdit4 == 2604 && (int)DashboardAction.ResetOffsetRollUp == 2619,
            $"Every control of the Advanced page answers a click in its middle, the chips give their slot (the picked one does not), the action numbers are in their own range (clicks {clicks}, chips {chips})");
        // Sizes: the shared sizes (rows 58 high, steppers 184 wide, the chips as high as the pill), everything inside the page limit.
        var steppers = rows.Where(row => row.Kind == RowKind.Stepper).ToList();
        var (bottom, _) = DashboardPanel.GimmickPageFit(on);
        bool sizes = rows.All(row => row.Tile.Height == DashboardPanel.RowHeight) && steppers.All(row => ClickCentreGives(on, row.Action) && TargetOf(on, row.Up).Right - TargetOf(on, row.Action).X == DashboardPanel.ControlWidth) &&
            rows[0].Chip(0).Height == rows[0].Chip(3).Height && rows[0].Chip(3).Right == rows[0].Pill.Right && Enumerable.Range(1, 3).All(i => rows[0].Chip(i).X - rows[0].Chip(i - 1).Right == 4 && rows[0].Chip(i).Width == rows[0].Chip(0).Width);
        Check(sizes && bottom <= DashboardPanel.GimmickPageBottom, $"The Advanced page uses the shared sizes (rows {DashboardPanel.RowHeight} high, steppers {DashboardPanel.ControlWidth} wide, four equal chips) and ends at y {bottom} (limit {DashboardPanel.GimmickPageBottom})");
        // The two-chip rows are unchanged: the chip maths for two chips is the old halves.
        var two = new PanelRow(RowKind.Segment, new Rectangle(100, 100, 400, 58), "x", "a|b", DashboardAction.None);
        Check(two.Chips == 2 && Enumerable.Range(0, 2).All(i => two.Chip(i).X == two.Pill.X + i * (two.Pill.Width / 2 + 2) && two.Chip(i).Y == two.Pill.Y && two.Chip(i).Width == two.Pill.Width / 2 - 2),
            "A two-chip Segment row has the same two chips as before");
        // The widest values fit: every text of the page, drawn with -1000 cm and -180 degrees in the longest slot, and with 1000.
        DashboardPanel.TextOverflows.Clear();
        var widest = AdvancedPageState(window, true, 4, new ResetOffsetValues(-1000, -1000, -1000, -180, -180, -180));
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            foreach (var state in new[] { off, on, widest, widest with { ResetOffsetEditValues = new ResetOffsetValues(1000, 1000, 1000, 180, 180, 180) }, widest with { ResetOffsetAdvanced = false } })
                DashboardPanel.DrawResetOffsetPage(graphics, state);
        Check(DashboardPanel.TextOverflows.Count == 0 && DashboardPanel.GimmickPageFit(widest).Bottom <= DashboardPanel.GimmickPageBottom, "The Advanced page texts fit with the widest values: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct()));
        // Clicking the live window: the button toggles, a chip edits, a coordinate step moves the edited slot.
        window.Act(DashboardAction.ResetOffsetAdvanced);
        bool toggled = window.PanelStateNow.ResetOffsetAdvanced && window.SettingsNow.ResetOffsetAdvanced;
        window.Act(DashboardAction.ResetOffsetEdit3);
        window.Act(DashboardAction.ResetOffsetRollUp);
        window.Act(DashboardAction.ResetOffset3Up);
        bool edited = window.PanelStateNow is { ResetOffsetEdit: 3 } && window.PanelStateNow.ResetOffsetEditValues == new ResetOffsetValues(0, 1, 0, 0, 0, 1) && window.SettingsNow is { ResetOffset3Cm: 1 } && window.SettingsNow.ResetOffsetRollDeg == SlotInts.Of([0, 0, 1, 0]);
        window.Act(DashboardAction.ResetOffsetAdvanced);
        Check(toggled && edited && !window.PanelStateNow.ResetOffsetAdvanced, "On the live window the Advanced button toggles, a chip chooses the edited slot, the steppers change that slot (also its height) and the settings follow");
        string debug = window.SystemInfoForTest();
        Check(debug.Contains("advanced False") && debug.Contains("roll 0/0/1/0"), "The debug report line has the Advanced switch and the six numbers");
    }
}
