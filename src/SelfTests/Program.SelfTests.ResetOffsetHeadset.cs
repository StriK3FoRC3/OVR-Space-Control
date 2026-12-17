// Self-tests: Reset Offset Advanced, Offset from Headset (topic TestResetOffsetHeadset): the pose counts from the head and the way it looks at the Reset; instant and Smooth Reset on the live rig, edge cases, settings, page.
// The expected poses are built here from the formula with System.Numerics matrices (seen = T(h + A P) Ry(yaw) (A Q A^-1) T(-h) * s), never with ResetPose / ResetTarget / DriverTurn.
using System.Numerics;

internal static partial class Program
{
    private static void TestResetOffsetHeadset(SelfTestContext ctx)
    {
        try
        {
            HeadsetInstantChecks();
            HeadsetRollChecks();
            HeadsetEdgeChecks();
            HeadsetSmoothChecks();
            HeadsetDriverChecks();
            HeadsetSettingsChecks();
            HeadsetPageChecks();
        }
        finally { AppClock.TestNow = null; }
    }

    private const float HdRad = MathF.PI / 180;
    /// <summary>The head's own place in the start's standing coordinates: off the centre of the play space.</summary>
    private static readonly Vector3 HdHead = new(.45f, 1.65f, -.7f);
    private static readonly Vector3[] HdPoints = [Vector3.Zero, new(1.5f, 0, 0), new(0, 1.5f, 0), new(0, 0, 1.5f), HdHead];
    private static readonly AdvSlot HdMixed = new(30, 50, -40, -70, 25, 15);

    /// <summary>The 4x4 matrix (row vector convention of System.Numerics) of a pose: standing coordinates to raw.</summary>
    private static Matrix4x4 HdOf(Matrix34 m) => new(m.XX, m.YX, m.ZX, 0, m.XY, m.YY, m.ZY, 0, m.XZ, m.YZ, m.ZZ, 0, m.TX, m.TY, m.TZ, 1);

    /// <summary>The product A * B * C in the usual order (C is applied first); System.Numerics multiplies the other way round.</summary>
    private static Matrix4x4 HdMul(params Matrix4x4[] steps)
    {
        var product = Matrix4x4.Identity;
        foreach (var step in steps) product = step * product;
        return product;
    }

    /// <summary>The heading of a raw head orientation in the start's standing coordinates (0 looks along -Z, + is left), from the view direction.</summary>
    private static float HdPsi(Matrix34 start, Quaternion rawOrientation)
    {
        Matrix4x4.Invert(HdOf(start), out var inverse);
        var forward = Vector3.TransformNormal(Vector3.Transform(-Vector3.UnitZ, rawOrientation), inverse);
        return MathF.Atan2(-forward.X, -forward.Z);
    }

    /// <summary>
    /// The map from a start standing point to where it is seen after the Reset, M = T(h + A P) Ry(yaw) (A Q A^-1) T(-h) with Q = Rx(pitch) Rz(roll), A = Ry(psi) and h the head's standing position
    /// (Headset); Center is h = 0 and psi = 0 (T(P) Ry Q). <paramref name="psi"/> in radians.
    /// </summary>
    private static Matrix4x4 HdExpected(AdvSlot s, Matrix34 start, Vector3 rawHead, float psi, bool headset)
    {
        Matrix4x4.Invert(HdOf(start), out var startInverse);
        var h = headset ? Vector3.Transform(rawHead, startInverse) : Vector3.Zero;
        var a = Matrix4x4.CreateRotationY(headset ? psi : 0);
        var aInverse = Matrix4x4.CreateRotationY(headset ? -psi : 0);
        var q = HdMul(Matrix4x4.CreateRotationX(s.Pitch * HdRad), Matrix4x4.CreateRotationZ(s.Roll * HdRad));
        var p = new Vector3(s.X, s.H, s.Z) / 100f;
        return HdMul(Matrix4x4.CreateTranslation(h + Vector3.TransformNormal(p, a)), Matrix4x4.CreateRotationY(s.Yaw * HdRad), a, q, aInverse, Matrix4x4.CreateTranslation(-h));
    }

    /// <summary>Where the rig shows a start standing point now: the start's raw point, through the driver's offset, then into the shown calibration.</summary>
    private static Vector3 HdSeen(SmoothResetRig rig, Matrix34 start, Vector3 s)
    {
        var seenRaw = Vector3.Transform(start.Transform(s), rig.Rotation) + rig.Translation;
        return rig.Calibration.Origin.Unrotate(seenRaw - rig.Calibration.Origin.Position);
    }

    /// <summary>The largest distance between where the rig shows five start points (the origin, three axis points, the head's place) and where the expected map puts them.</summary>
    private static float HdWorst(SmoothResetRig rig, Matrix34 start, Matrix4x4 expected) =>
        HdPoints.Max(point => Vector3.Distance(HdSeen(rig, start, point), Vector3.Transform(point, expected)));

    private static double HdAngle(Vector3 a, Vector3 b) => Math.Atan2(Vector3.Cross(a, b).Length(), Vector3.Dot(a, b)) * 180 / Math.PI;

    /// <summary>The rig's head faces <paramref name="facingDeg"/> in the start's standing coordinates (0 looks along -Z, + is left) with the given pitch, at <see cref="HdHead"/>: physical, before any driver offset.</summary>
    private static void HdFace(SmoothResetRig rig, float facingDeg, float pitchDeg = 10)
    {
        var start = rig.Start.Origin;
        rig.RawHead = start.Transform(HdHead);
        rig.RawOrientation = Quaternion.Normalize(FlightSteering.Orientation(start) * Quaternion.CreateFromYawPitchRoll(facingDeg * HdRad, pitchDeg * HdRad, 0));
    }

    private static CalibrationSnapshot? HdStart(bool moved)
    {
        var upright = NewUprightCalibration();
        return moved ? upright.TurnAroundHead(upright.Origin.Position + new Vector3(.4f, 0, .2f), .9f).Shift(new Vector3(1.3f, 0, -.7f)) : null;
    }

    private static SmoothResetRig HdRig(TeleportMode mode, bool moved, Quaternion rotation, Vector3 translation, float facingDeg, float pitchDeg = 10, int turnVersion = 4, bool withDriver = true)
    {
        var rig = new SmoothResetRig(mode, rotation == default ? Quaternion.Identity : rotation, translation, withDriver: withDriver, turnVersion: turnVersion, start: HdStart(moved));
        HdFace(rig, facingDeg, pitchDeg);
        return rig;
    }

    /// <summary>Picks slot 1 with the given numbers, Advanced on and Offset from set as asked (the settings load path).</summary>
    private static void HdPick(SmoothResetRig rig, AdvSlot slot, bool headset, bool advanced = true)
    {
        AdvPick(rig, advanced, 1, slot);
        rig.Window.ApplySavedForTest(rig.Window.SettingsNow with { ResetOffsetFromHeadset = headset });
    }

    // The instant Reset: every single value and two mixed poses, four facings, on a plain start and on a yawed, moved start with an old 3D drag offset (tilt and move) in the driver. The head's place is seen at h + A P,
    // every start point at M * it, the header shows the true pose (also right after the Reset, before the next sample).
    private static void HeadsetInstantChecks()
    {
        foreach (float facing in new[] { 0f, 90, 180, -135 })
            foreach (bool hard in new[] { false, true })
                foreach (var (name, slot) in AdvPoses)
                {
                    using var rig = hard ? HdRig(TeleportMode.SpaceDrag3D, true, SmoothTurned, SmoothFar, facing) : HdRig(TeleportMode.SpaceDrag, false, Quaternion.Identity, Vector3.Zero, facing);
                    var start = rig.Start.Origin;
                    HdPick(rig, slot, true);
                    rig.Tick();
                    rig.Window.ResetPlaySpaceForTest();
                    var right = rig.Window.PanelStateNow.Offset; // the header's number right after the Reset, before the next sample
                    AdvSettle(rig);
                    var expected = HdExpected(slot, start, rig.RawHead, facing * HdRad, true);
                    var truth = Vector3.Transform(Vector3.Zero, expected);
                    var (offset, _) = rig.Window.DisplayedPoseForTest();
                    float worst = HdWorst(rig, start, expected);
                    // Headset is not Center: any turn or tilt is about the head, a move follows the way it faces (facing 0 has the play space's directions, so a plain move is the same there).
                    bool mustDiffer = slot.Yaw != 0 || slot.Pitch != 0 || slot.Roll != 0 || (slot.X != 0 || slot.Z != 0) && facing != 0;
                    float fromCenter = HdWorst(rig, start, HdExpected(slot, start, rig.RawHead, 0, false));
                    Check(worst < 2e-3f && Vector3.Distance(offset, truth) < .011f && Vector3.Distance(right, truth) < 1e-3f && (!mustDiffer || fromCenter > .02f),
                        $"Headset Reset {name}, facing {facing}{(hard ? " (yawed, moved start, old tilt and move in the driver)" : "")}: every start point is seen at the formula's place (worst {worst * 1000:0.0} mm), the header shows the true pose (shown {offset}, right after the Reset {right}, expected {truth}; Center would be {fromCenter * 1000:0} mm off)");
                }
    }

    private static bool IsHeightOnly(this AdvSlot slot) => slot.X == 0 && slot.Z == 0 && slot.Yaw == 0 && slot.Pitch == 0 && slot.Roll == 0;

    // Roll 20 shows as 20 degrees of roll to the left relative to the head's own view, whatever way the head faces: the view direction stays, the up leans to the head's left; the head's place stays.
    // Center rolls about the play space's own axis: facing 90 that is a pitch for the head (the contrast that makes this check mean something).
    private static void HeadsetRollChecks()
    {
        foreach (float facing in new[] { 0f, 90, 180, -135 })
            foreach (bool hard in new[] { false, true })
            {
                foreach (bool headset in new[] { true, false })
                {
                    if (!headset && facing != 90 && facing != -135) continue;
                    using var rig = hard ? HdRig(TeleportMode.SpaceDrag3D, true, SmoothTurned, SmoothFar, facing, 0) : HdRig(TeleportMode.SpaceDrag, false, Quaternion.Identity, Vector3.Zero, facing, 0);
                    var start = rig.Start.Origin;
                    HdPick(rig, new AdvSlot(Roll: 20), headset);
                    rig.Tick();
                    rig.Window.ResetPlaySpaceForTest();
                    AdvSettle(rig);
                    float psi = facing * HdRad;
                    Vector3 forward = new(-MathF.Sin(psi), 0, -MathF.Cos(psi)), right = new(MathF.Cos(psi), 0, -MathF.Sin(psi));
                    var origin = HdSeen(rig, start, Vector3.Zero);
                    Vector3 SeenDirection(Vector3 direction) => HdSeen(rig, start, direction) - origin;
                    var seenForward = SeenDirection(forward);
                    var seenUp = SeenDirection(Vector3.UnitY);
                    bool headStays = Vector3.Distance(HdSeen(rig, start, HdHead), HdHead) < 2e-3f;
                    if (headset)
                        Check(headStays && Vector3.Distance(seenForward, forward) < 3e-3f && Math.Abs(HdAngle(seenUp, Vector3.UnitY) - 20) < .3 && Math.Abs(Vector3.Dot(seenUp, -right) - MathF.Sin(20 * HdRad)) < 5e-3f,
                            $"Headset Roll 20, facing {facing}{(hard ? " (yawed start, old offset)" : "")}: the head's place and view direction stay, its up leans {HdAngle(seenUp, Vector3.UnitY):0.0} degrees to its own left (view moved {Vector3.Distance(seenForward, forward):0.000}, left lean {Vector3.Dot(seenUp, -right):0.000})");
                    else
                        Check(Vector3.Distance(seenForward, forward) > .2f, $"Center Roll 20 with the head facing {facing}: the roll is about the play space's own axis, so the view direction moves ({Vector3.Distance(seenForward, forward):0.00})");
                }
            }
    }

    // Looking straight down or up (the heading comes from the head's right side), a head that is not tracked, a height-only pose, Center as before, Advanced off.
    private static void HeadsetEdgeChecks()
    {
        foreach (float pitch in new[] { -100f, -90.5f, -90, -89.5f, 70, 89.5f, 90, 90.5f, 100 }) // a little past straight up must not turn the heading round
            foreach (var (name, slot) in new[] { ("mixed", HdMixed), ("Roll 20", new AdvSlot(Roll: 20)), ("Yaw 40", new AdvSlot(Yaw: 40)) })
            {
                using var rig = HdRig(TeleportMode.SpaceDrag, true, Quaternion.Identity, Vector3.Zero, 135, pitch);
                var start = rig.Start.Origin;
                HdPick(rig, slot, true);
                rig.Tick();
                rig.Window.ResetPlaySpaceForTest();
                AdvSettle(rig);
                float worst = HdWorst(rig, start, HdExpected(slot, start, rig.RawHead, 135 * HdRad, true));
                Check(worst < 2e-3f, $"Headset Reset {name} looking {(pitch < 0 ? "down" : "up")} (pitch {pitch}): the heading comes from the head's right side, as when it faces 135 (worst {worst * 1000:0.0} mm)");
            }
        // The head is not tracked: Center, in the calibration (a level pose: the tilt model does not publish without a head).
        var level = new AdvSlot(30, 50, -40, -70);
        using (var rig = HdRig(TeleportMode.SpaceDrag, true, Quaternion.Identity, Vector3.Zero, 90))
        using (var twin = HdRig(TeleportMode.SpaceDrag, true, Quaternion.Identity, Vector3.Zero, 90))
        {
            rig.HeadTracked = false;
            HdPick(rig, level, true);
            HdPick(twin, level, false);
            rig.Tick();
            twin.Tick();
            rig.Window.ResetPlaySpaceForTest();
            twin.Window.ResetPlaySpaceForTest();
            AdvSettle(twin);
            rig.HeadTracked = true;
            AdvSettle(rig);
            var start = rig.Start.Origin;
            Check(NearCalibration(rig.Calibration, twin.Calibration) && HdWorst(rig, start, HdExpected(level, start, rig.RawHead, 90 * HdRad, false)) < 2e-3f && rig.Window.ReadyTextsForTest().Ready == "Play space restored at offset 1.",
                "Headset with no tracked head falls back to Center: the same calibration as the Center Reset");
        }
        // A pose with nothing but a height is the same in both modes and takes today's path: the same calibration to the bit, the same text, the driver cleared.
        using (var headsetRig = HdRig(TeleportMode.SpaceDrag, true, Quaternion.Identity, Vector3.Zero, -135))
        using (var centerRig = HdRig(TeleportMode.SpaceDrag, true, Quaternion.Identity, Vector3.Zero, -135))
        {
            HdPick(headsetRig, new AdvSlot(H: 120), true);
            HdPick(centerRig, new AdvSlot(H: 120), false);
            headsetRig.Tick();
            centerRig.Tick();
            bool noAnchor = headsetRig.Window.ResetOffsetPoseNow.Anchor is null;
            headsetRig.Window.ResetPlaySpaceForTest();
            centerRig.Window.ResetPlaySpaceForTest();
            Check(noAnchor && headsetRig.Calibration.Origin == centerRig.Calibration.Origin && headsetRig.Calibration.Matches(centerRig.Calibration) && headsetRig.Window.ReadyTextsForTest().Ready == "Play space restored at 120 cm." &&
                headsetRig.Window.ReadyTextsForTest().Ready == centerRig.Window.ReadyTextsForTest().Ready && headsetRig.Channel!.View.ReadInt32(4) == 0 && headsetRig.Window.FloorRaiseForTest == centerRig.Window.FloorRaiseForTest,
                "A height-only pose gives the same Reset with Headset and with Center (the same calibration to the bit, the same text, the driver cleared, the same floor raise)");
        }
        // Center is the old Reset: with Offset from = Center every pose lands where T(P) Ry Q puts it, for any facing, and the same as a pose handed in without an anchor.
        foreach (float facing in new[] { 90f, -135 })
            foreach (var (name, slot) in AdvPoses)
            {
                using var rig = HdRig(TeleportMode.SpaceDrag, true, Quaternion.Identity, Vector3.Zero, facing);
                using var plain = HdRig(TeleportMode.SpaceDrag, true, Quaternion.Identity, Vector3.Zero, facing);
                HdPick(rig, slot, false);
                AdvPick(plain, true, 1, slot);
                rig.Tick();
                plain.Tick();
                rig.Window.ResetPlaySpaceForTest();
                var unanchored = ResetPose.FromSlot(slot.X, slot.H, slot.Z, slot.Yaw, slot.Pitch, slot.Roll);
                plain.Window.ResetPlaySpaceForTest(unanchored, 1); // the old API: a pose without an anchor
                AdvSettle(rig);
                AdvSettle(plain);
                var start = rig.Start.Origin;
                float worst = HdWorst(rig, start, HdExpected(slot, start, rig.RawHead, 0, false));
                Check(worst < 2e-3f && rig.Calibration.Origin == plain.Calibration.Origin && rig.Rotation == plain.Rotation && rig.Translation == plain.Translation,
                    $"Center {name}, head facing {facing}: the same as before this option (T(P) Ry Q, worst {worst * 1000:0.0} mm; the same calibration and driver offset as a pose without an anchor)");
            }
        // Advanced off ignores the setting: only the height counts, so nothing is anchored and the Reset is the old one.
        using (var off = HdRig(TeleportMode.SpaceDrag, false, Quaternion.Identity, Vector3.Zero, 90))
        using (var twin = HdRig(TeleportMode.SpaceDrag, false, Quaternion.Identity, Vector3.Zero, 90))
        {
            HdPick(off, new AdvSlot(40, 150, -30, 25, 20, 10), true, advanced: false);
            HdPick(twin, new AdvSlot(40, 150, -30, 25, 20, 10), false, advanced: false);
            off.Tick();
            twin.Tick();
            bool ignored = !off.Window.ResetFromHeadsetNow && off.Window.ResetOffsetPoseNow is { Anchor: null } pose && pose.IsHeightOnly;
            off.Window.ResetPlaySpaceForTest();
            twin.Window.ResetPlaySpaceForTest();
            Check(ignored && off.Calibration.Origin == twin.Calibration.Origin && off.Window.ReadyTextsForTest().Ready == "Play space restored at 150 cm.", "With Advanced off the Offset from setting is ignored (the setting stays saved)");
            Check(off.Window.SettingsNow.ResetOffsetFromHeadset, "Advanced off keeps the saved Offset from choice");
        }
        // A second Reset with the head still gives the same pose (it starts from the start, never from where it is); with the head turned it follows the new view and does not pile up.
        using (var rig = HdRig(TeleportMode.SpaceDrag, true, Quaternion.Identity, Vector3.Zero, 90))
        {
            var start = rig.Start.Origin;
            HdPick(rig, HdMixed, true);
            rig.Tick();
            rig.Window.ResetPlaySpaceForTest();
            AdvSettle(rig);
            var first = (Calibration: rig.Calibration, rig.Rotation, rig.Translation);
            rig.Window.ResetPlaySpaceForTest();
            AdvSettle(rig);
            bool same = NearCalibration(first.Calibration, rig.Calibration) && Vector3.Distance(first.Translation, rig.Translation) < 1e-4f && RotationDegrees(Quaternion.Normalize(first.Rotation * Quaternion.Inverse(rig.Rotation))) < .01;
            rig.RawOrientation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, 45 * HdRad) * rig.RawOrientation);
            rig.Tick();
            rig.Window.ResetPlaySpaceForTest();
            AdvSettle(rig);
            float worst = HdWorst(rig, start, HdExpected(HdMixed, start, rig.RawHead, HdPsi(start, rig.RawOrientation), true));
            Check(same && worst < 2e-3f && Math.Abs(HdPsi(start, rig.RawOrientation) - (90 + 45) * HdRad) < 1e-3f, $"A second Headset Reset gives the same pose; after the head turned 45 degrees the next one follows the new view from the start (worst {worst * 1000:0.0} mm)");
        }
    }

    private readonly record struct HdSample(Vector3 Origin, Vector3 X, Vector3 Y);

    /// <summary>Where a fixed start point and the two directions of the start are seen now: the flight's own motion, whatever the head does.</summary>
    private static HdSample HdSampleOf(SmoothResetRig rig, Matrix34 start)
    {
        var origin = HdSeen(rig, start, Vector3.Zero);
        return new(origin, HdSeen(rig, start, Vector3.UnitX) - origin, HdSeen(rig, start, Vector3.UnitY) - origin);
    }

    private static double HdTurn(HdSample a, HdSample b) => Math.Max(HdAngle(a.X, b.X), HdAngle(a.Y, b.Y));

    // Smooth Reset in Headset mode: ends exactly at the pose the anchor frozen at the first plan gives; way and turn end together; no step at the touchdown.
    private static void HeadsetSmoothChecks()
    {
        var cases = new (string Name, TeleportMode Mode, Quaternion Rotation, Vector3 Translation, bool Moved, int Kind, float Facing)[]
        {
            ("from rest", TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, false, 0, 90),
            ("from rest on a yawed, moved start", TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, true, 0, -135),
            ("from a far tilted offset", TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, false, 0, 180),
            ("from a far tilted offset on a yawed, moved start", TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, true, 0, 90),
            ("with a glide handed over", TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, false, 3, 0),
            ("with a 400 ms app stall (replan)", TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, false, 1, -135),
            ("with the head moved 20 cm and turned 60 degrees during the flight", TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, false, 4, 90),
            ("with the head moved and turned, then a stall (replan)", TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, true, 5, 180),
        };
        foreach (var (name, mode, rotation, translation, moved, kind, facing) in cases)
        {
            using var rig = HdRig(mode, moved, rotation, translation, facing);
            using var twin = HdRig(mode, moved, rotation, translation, facing);
            var start = rig.Start.Origin;
            var (head0, orientation0) = (rig.RawHead, rig.RawOrientation);
            HdPick(rig, HdMixed, true);
            HdPick(twin, HdMixed, true);
            rig.Tick();
            if (kind == 3)
            {
                rig.StartGlide(new Vector3(6, 0, 0), new Vector3(0, 1.2f, 0), rig.RawHead + new Vector3(.4f, 0, 0), 20, 20);
                for (int tick = 0; tick < 12; tick++) rig.Tick();
            }
            var samples = new List<HdSample>();
            int flying = 0;
            var run = SmoothFly(rig, each: r =>
            {
                samples.Add(HdSampleOf(r, start));
                flying++;
                if (kind is 4 or 5 && flying is >= 3 and < 23) // 20 cm and 60 degrees over twenty ticks, while the flight goes on
                {
                    r.RawHead += new Vector3(.01f, 0, 0);
                    r.RawOrientation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, 3 * HdRad) * r.RawOrientation);
                }
                if (kind == 1 && flying == 15 || kind == 5 && flying == 30) r.Tick(ms: 400);
            });
            rig.PosesRun = true;
            AdvSettle(rig);
            twin.Window.ResetPlaySpaceForTest();
            AdvSettle(twin);
            var expected = HdExpected(HdMixed, start, head0, facing * HdRad, true);
            var truth = Vector3.Transform(Vector3.Zero, expected);
            float worst = HdWorst(rig, start, expected), twinWorst = HdWorst(twin, start, expected);
            var (offset, _) = rig.Window.DisplayedPoseForTest();
            Check(run is not null && !rig.Window.SmoothResetRunning && worst < 3e-3f && twinWorst < 2e-3f && Vector3.Distance(offset, truth) < .011f && rig.Window.ReadyTextsForTest().Ready == "Play space restored at offset 1.",
                $"Headset Smooth Reset {name}: it ends exactly at the pose the frozen anchor gives, as the instant Reset (worst {worst * 1000:0.0} mm, instant {twinWorst * 1000:0.0} mm, ran {run?.EndAt - run?.StartAt} ms)");
            if (kind is 4 or 5)
            {
                var movedExpected = HdExpected(HdMixed, start, rig.RawHead, HdPsi(start, rig.RawOrientation), true);
                float turned = MathF.IEEERemainder((HdPsi(start, rig.RawOrientation) - HdPsi(start, orientation0)) / HdRad, 360), apart = HdWorst(rig, start, movedExpected);
                Check(apart > .05f && Vector3.Distance(rig.RawHead, head0 + new Vector3(.2f, 0, 0)) < 1e-3f && Math.Abs(turned - 60) < .5f,
                    $"Headset Smooth Reset {name}: the head really moved 20 cm and turned {turned:0.0} degrees, and the end is not where the new view would put it ({apart * 1000:0} mm away): the anchor was frozen");
            }
            if (run is null || samples.Count < 6) continue;
            float biggest = 0;
            double biggestTurn = 0;
            for (int i = 1; i < samples.Count; i++)
            {
                biggest = Math.Max(biggest, Vector3.Distance(samples[i].Origin, samples[i - 1].Origin));
                biggestTurn = Math.Max(biggestTurn, HdTurn(samples[i], samples[i - 1]));
            }
            var end = HdSampleOf(rig, start);
            float lastStep = Vector3.Distance(samples[^1].Origin, end.Origin);
            double lastTurn = HdTurn(samples[^1], end);
            Check(lastStep <= biggest * 1.5f + .003f && lastTurn <= biggestTurn * 1.5 + .2,
                $"Headset Smooth Reset {name}: no step at the touchdown (the start point moves {lastStep * 1000:0.0} mm against the largest step {biggest * 1000:0.0} mm, the turn {lastTurn:0.00} degrees against {biggestTurn:0.00})");
            int near = samples.FindIndex(s => Vector3.Distance(s.Origin, end.Origin) < .05f);
            double turnThere = near < 0 ? 999 : HdTurn(samples[near], end), turnAtStart = HdTurn(samples[0], end);
            Check(near >= 0 && turnThere < Math.Max(4, turnAtStart * .1), $"Headset Smooth Reset {name}: way and turn end together (5 cm from the end the turn still has {turnThere:0.0} of {turnAtStart:0.0} degrees to go; {samples.Count} samples)");
        }
        // No flight starts (no head source until it would): the instant Reset takes its own anchor and goes where the head is.
        using (var rig = HdRig(TeleportMode.SpaceDrag, true, Quaternion.Identity, Vector3.Zero, 90))
        {
            var start = rig.Start.Origin;
            HdPick(rig, HdMixed, true);
            rig.Tick();
            rig.Window.Act(DashboardAction.WristSmoothReset);
            rig.Window.Act(DashboardAction.WristSmoothReset); // a second press lands it at once, before any plan
            AdvSettle(rig);
            float worst = HdWorst(rig, start, HdExpected(HdMixed, start, rig.RawHead, 90 * HdRad, true));
            Check(!rig.Window.SmoothResetRunning && worst < 3e-3f, $"A Headset Smooth Reset landed before its first plan ends at the pose of the head as it is then (worst {worst * 1000:0.0} mm)");
        }
        // Recenter under a held preview: the anchor is raw, so the Reset counts from the NEW start, for the instant Reset and for the flight.
        foreach (bool smooth in new[] { false, true })
        {
            using var rig = HdRig(TeleportMode.SpaceDrag, false, Quaternion.Identity, Vector3.Zero, 90);
            HdPick(rig, HdMixed, true);
            rig.Tick();
            rig.Space.Drag(rig.Start, new Vector3(0, .3f, 0)); // the app's own preview is held
            var recentred = rig.Start.TurnAroundHead(rig.Start.Origin.Position + new Vector3(-.5f, 0, .8f), -.7f).Shift(new Vector3(.9f, 0, -.4f));
            rig.Calibration = recentred; // SteamVR recentered
            if (smooth) SmoothFly(rig);
            else rig.Window.ResetPlaySpaceForTest();
            rig.PosesRun = true;
            AdvSettle(rig);
            var start = recentred.Origin;
            float worst = HdWorst(rig, start, HdExpected(HdMixed, start, rig.RawHead, HdPsi(start, rig.RawOrientation), true));
            Check(worst < 3e-3f && Math.Abs(HdPsi(start, rig.RawOrientation) - 90 * HdRad) > .3f, $"Recenter under a held preview, {(smooth ? "Smooth" : "instant")} Reset in Headset mode: the head's place and heading are taken in the new start (worst {worst * 1000:0.0} mm)");
        }
    }

    // The older driver (the level part with its yaw about the head works, the tilt is dropped with today's text), no driver, the flip rule, Rubber Band.
    private static void HeadsetDriverChecks()
    {
        foreach (var (name, turnVersion, withDriver, text) in new[]
        {
            ("an older driver (turn version 3)", 3, true, "Play space restored at offset 1. Pitch and Roll need the updated driver. Restart SteamVR."),
            ("turn version 2", 2, true, "Play space restored at offset 1. Pitch and Roll need the updated driver. Restart SteamVR."),
            ("no driver", 4, false, "Play space restored at offset 1. Pitch and Roll need the SteamVR driver."),
        })
            foreach (float facing in new[] { 90f, -135 })
            {
                using var rig = HdRig(TeleportMode.SpaceDrag, true, Quaternion.Identity, Vector3.Zero, facing, turnVersion: turnVersion, withDriver: withDriver);
                var start = rig.Start.Origin;
                HdPick(rig, HdMixed, true);
                rig.Tick();
                rig.Window.ResetPlaySpaceForTest();
                AdvSettle(rig);
                var levelOnly = HdMixed with { Pitch = 0, Roll = 0 };
                float worst = HdWorst(rig, start, HdExpected(levelOnly, start, rig.RawHead, facing * HdRad, true));
                Check(worst < 2e-3f && rig.Window.ReadyTextsForTest().Ready == text && RotationDegrees(rig.Rotation) < .01 && rig.Translation.Length() < 1e-4f,
                    $"Headset Reset with {name}, facing {facing}: X, height, Z and the yaw about the head work, the tilt is left out with today's text, the driver is untouched (worst {worst * 1000:0.0} mm, {rig.Window.ReadyTextsForTest().Ready})");
            }
        // The flip rule: with Spiderman on no offset applies at all, anchored or not.
        using (var flip = HdRig(TeleportMode.SpaceDrag, false, Quaternion.Identity, Vector3.Zero, 90))
        {
            HdPick(flip, HdMixed, true);
            flip.Space.Drag(flip.Start, new Vector3(0, .3f, 0));
            flip.Window.Act(DashboardAction.GimmickToggle + Gimmicks.SpidermanPage);
            bool none = flip.Window.ResetOffsetPoseNow.IsNone;
            flip.Window.ResetPlaySpaceForTest();
            Check(flip.Window.IsGimmickOn && none && flip.Calibration.Matches(flip.Start) && flip.Window.FloorRaiseForTest == 0 && flip.Window.ReadyTextsForTest().Ready == "Play space restored.",
                "With Spiderman mode on a Headset Reset goes to the start and applies no offset (flip rule)");
        }
        // Rubber Band on: the band anchors at the Headset pose (tilt about the head) and stays there.
        using (var band = BandRig(null, null, false, settings: s => s))
        {
            HdFace(band, -135);
            BandOn(band);
            BandTicks(band, 4);
            HdPick(band, HdMixed, true);
            band.Window.ResetPlaySpaceForTest();
            BandTicks(band, 6);
            var start = band.Start.Origin;
            float worst = HdWorst(band, start, HdExpected(HdMixed, start, band.RawHead, -135 * HdRad, true));
            var anchor = band.BandAnchorNow;
            bool anchored = Vector3.Distance(anchor.Translation, band.Translation) < 1e-4f && RotationDegrees(Quaternion.Normalize(anchor.Rotation * Quaternion.Inverse(band.Rotation))) < .01;
            var before = (band.Translation, band.Rotation);
            BandTicks(band, 40);
            bool stays = Vector3.Distance(before.Translation, band.Translation) < 1e-4f && RotationDegrees(Quaternion.Normalize(before.Rotation * Quaternion.Inverse(band.Rotation))) < .01;
            Check(band.BandIsOn && worst < 3e-3f && anchored && stays, $"Rubber Band on: a Headset Reset lands at the formula's pose (worst {worst * 1000:0.0} mm), the band's anchor is the tilted pose and nothing pulls it back (anchored {anchored}, stays {stays})");
        }
    }

    private static void HeadsetSettingsChecks()
    {
        Check(new AppSettings().ResetOffsetFromHeadset && AppSettings.FreshDefaults.ResetOffsetFromHeadset && AppSettings.DefaultResetOffsetFromHeadset && new PanelState(true, TeleportMode.Teleport, CircleControls.Default, "", true) is { ResetOffsetFromHeadset: true },
            "Offset from defaults to Headset");
        string path = Path.Combine(Path.GetTempPath(), $"ovr-headset-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            file.Save(new AppSettings { ResetOffsetAdvanced = true, ResetOffsetFromHeadset = true, ResetOffsetSlot = 1, ResetOffset1Cm = 20 });
            bool roundTrip = file.Load() is { ResetOffsetFromHeadset: true, ResetOffsetAdvanced: true };
            using (var window = new MainWindow(connectOnShow: false))
            {
                window.ApplySavedForTest(file.Load()!);
                roundTrip &= window.SettingsNow.ResetOffsetFromHeadset && window.PanelStateNow.ResetOffsetFromHeadset && window.ResetFromHeadsetNow && window.SystemInfoForTest().Contains("offset from headset");
                window.Act(DashboardAction.ResetOffsetAdvanced); // Advanced off: the choice is kept but does not count
                roundTrip &= window.SettingsNow.ResetOffsetFromHeadset && !window.ResetFromHeadsetNow;
                window.Act(DashboardAction.ResetOffsetAdvanced);
                window.Act(DashboardAction.ResetOffsetFromHeadset);
                bool toggled = !window.SettingsNow.ResetOffsetFromHeadset && !window.PanelStateNow.ResetOffsetFromHeadset && window.SystemInfoForTest().Contains("offset from center");
                window.Act(DashboardAction.ResetOffsetFromHeadset);
                roundTrip &= toggled && window.SettingsNow.ResetOffsetFromHeadset;
            }
            File.WriteAllText(path, "{ \"ResetOffsetAdvanced\": true, \"ResetOffset1Cm\": 40, \"ResetOffsetSlot\": 1 }");
            bool oldFile = file.Load() is { ResetOffsetFromHeadset: true, ResetOffsetAdvanced: true, ResetOffset1Cm: 40 };
            Check(roundTrip && oldFile, $"Offset from: saved and loaded (round trip {roundTrip}), an old file without the key is the default Headset ({oldFile}), the live window toggles it and the debug line shows it");
        }
        finally { File.Delete(path); }
    }

    private static void HeadsetPageChecks()
    {
        int page = Gimmicks.ResetOffsetPage;
        using var window = new MainWindow(connectOnShow: false);
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + page);
        var off = AdvancedPageState(window, false);
        var center = AdvancedPageState(window, true, 2, new ResetOffsetValues(-12, 34, 56, -78, 90, -45)) with { ResetOffsetFromHeadset = false };
        var headset = center with { ResetOffsetFromHeadset = true };
        // Advanced off: the page is as it was.
        Check(DashboardPanel.GimmickRows(off with { ResetOffsetFromHeadset = true }).Count == 4 && DashboardPanel.GimmickRows(off).All(row => row.Kind == RowKind.Stepper) && !DashboardPanel.GimmickHintText(off with { ResetOffsetFromHeadset = true }).Contains("head"),
            "Advanced off: four steppers, no Offset from row, whatever the setting");
        var rows = DashboardPanel.GimmickRows(center);
        var headsetRows = DashboardPanel.GimmickRows(headset);
        Check(rows.Count == 8 && rows[1] is { Kind: RowKind.Segment, Label: "Offset from", Value: "Center|Headset", Chips: 2, On: false, Action: DashboardAction.ResetOffsetFromHeadset } && headsetRows[1].On && headsetRows[1].PickedChip == 1 && rows[1].PickedChip == 0 &&
            rows[0].Tile.Y == rows[1].Tile.Y && rows[1].Tile.X > rows[0].Tile.X && rows[1].Tile.Height == DashboardPanel.RowHeight && rows[1].Tile.Right == rows.Max(row => row.Tile.Right),
            "Advanced on: Edit offset stays left, the Offset from Segment row (two chips Center | Headset, the picked one follows the setting) sits right of it in the same row at the shared height");
        // Hints: one line under each of the first row's cells, as under the other rows.
        var centerLines = DashboardPanel.GimmickHintLines(center);
        var headsetLines = DashboardPanel.GimmickHintLines(headset);
        var left = centerLines.FirstOrDefault(line => line.Text == "All values 0 = off.");
        var centerRight = centerLines.FirstOrDefault(line => line.Text == "Turns around the play space center.");
        var headsetRight = headsetLines.FirstOrDefault(line => line.Text == "Counts from your head and where you look.");
        Check(left.Text is not null && centerRight.Text is not null && headsetRight.Text is not null && left.Bounds.Y == centerRight.Bounds.Y && left.Bounds.Y == headsetRight.Bounds.Y && left.Bounds.Y > rows[0].Tile.Bottom && left.Bounds.Y < rows[0].Tile.Bottom + 10 &&
            centerLines.Count == 8 && headsetLines.Count == 8 && !DashboardPanel.GimmickHintText(center).Contains("Counts from") && !DashboardPanel.GimmickHintText(headset).Contains("Turns around"),
            $"The first row's hints are one line each: \"All values 0 = off.\" on the left, \"Turns around the play space center.\" (Center) or \"Counts from your head and where you look.\" (Headset) on the right, {centerLines.Count} / {headsetLines.Count} lines in all");
        // Hits: the chip that is not picked answers with the action, the picked one does not; the Edit offset chips still give their slots; every control answers its middle.
        bool centerHits = ClickCentreGives(center, DashboardAction.ResetOffsetFromHeadset) && TargetOf(center, DashboardAction.ResetOffsetFromHeadset).X >= rows[1].Chip(1).X - 1 && TargetOf(center, DashboardAction.ResetOffsetFromHeadset).X <= rows[1].Chip(1).X + 1;
        bool headsetHits = ClickCentreGives(headset, DashboardAction.ResetOffsetFromHeadset) && TargetOf(headset, DashboardAction.ResetOffsetFromHeadset).X >= headsetRows[1].Chip(0).X - 1 && TargetOf(headset, DashboardAction.ResetOffsetFromHeadset).X <= headsetRows[1].Chip(0).X + 1;
        bool editHits = new[] { DashboardAction.ResetOffsetEdit1, DashboardAction.ResetOffsetEdit3, DashboardAction.ResetOffsetEdit4 }.All(action => ClickCentreGives(headset, action)) && !HasTarget(headset, DashboardAction.ResetOffsetEdit2);
        Check(centerHits && headsetHits && editHits && (int)DashboardAction.ResetOffsetFromHeadset == 2605 && Enum.GetValues<DashboardAction>().Count(a => (int)a == 2605) == 1,
            $"Offset from answers a click on its unpicked chip (Center state {centerHits}, Headset state {headsetHits}), the Edit offset chips still give their slots ({editHits}), the action number is 2605");
        // Hover and press bob: the drawn target under the picked chip is the whole chip column (as for every Segment row).
        var pickedChip = Centre(headsetRows[1].Chip(1));
        var drawn = DashboardPanel.DrawnTargetAt(pickedChip, headset);
        Check(!drawn.IsEmpty && drawn.Contains(pickedChip) && drawn.Height == headsetRows[1].Tile.Height, "The picked Offset from chip has a drawn target (hover, press bob) as high as the tile");
        // Sizes and fit: inside the page, the shared sizes, no text overflow in either state and with the widest values.
        var (bottomCenter, _) = DashboardPanel.GimmickPageFit(center);
        var (bottomHeadset, _) = DashboardPanel.GimmickPageFit(headset);
        DashboardPanel.TextOverflows.Clear();
        var widest = headset with { ResetOffsetEdit = 4, ResetOffsetEditValues = new ResetOffsetValues(-1000, -1000, -1000, -180, -180, -180) };
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            foreach (var state in new[] { center, headset, widest, widest with { ResetOffsetFromHeadset = false } })
                DashboardPanel.DrawResetOffsetPage(graphics, state);
        Check(bottomCenter <= DashboardPanel.GimmickPageBottom && bottomHeadset <= DashboardPanel.GimmickPageBottom && DashboardPanel.GimmickHeaderButton(headset) is not null && DashboardPanel.TextOverflows.Count == 0 &&
            rows.Concat(headsetRows).All(row => row.Tile.Height == DashboardPanel.RowHeight && row.Tile.Bottom <= DashboardPanel.GimmickPageBottom),
            $"The Advanced page with the Offset from row ends at y {bottomCenter} / {bottomHeadset} (limit {DashboardPanel.GimmickPageBottom}), keeps its header and uses the shared sizes; texts fit: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct()));
    }
}
