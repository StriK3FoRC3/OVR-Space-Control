// Self-tests: Rubber Band and the SteamVR dashboard, the turn words and the floor on the live path (SmoothResetRig's driver model behind the real tick; part of topic TestRubberBand, called by RubberBandLiveChecks): the dashboard open stops the band (pause flag in the block, one write with the same epoch each way), a hold let go where it is,
// falling, spinning, a Reset and a changed setting while it is open; Rotation resistance and Return rotation (keep / free / spring words, the spin's decay); the floor after a Reset offset and when switched on at the floor.
using System.Numerics;

internal static partial class Program
{
    private static void BandDashboardChecks()
    {
        BandDashboardPullChecks();
        BandDashboardHoldChecks();
        BandDashboardFallChecks();
        BandDashboardSpinChecks();
        BandDashboardResetChecks();
        BandDashboardSettingChecks();
        BandTurnResistanceChecks();
        BandTurnWordsChecks();
        BandFloorStartChecks();
    }

    /// <summary>Ticks of an open SteamVR dashboard (TickCore's dashboard branch: the band's block carries the pause flag, no UpdateInput).</summary>
    private static void BandOpenTicks(SmoothResetRig rig, int ticks, Action<SmoothResetRig>? each = null)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            rig.Tick(dashboard: true);
            each?.Invoke(rig);
        }
    }

    private static void BandOpenSeconds(SmoothResetRig rig, double seconds, Action<SmoothResetRig>? each = null) => BandOpenTicks(rig, (int)Math.Round(seconds * 1000 / 11), each);

    /// <summary>The turn damping word at 812 (the app writes it inside the same sequence pair as 768..803).</summary>
    private static float BandTurnDampingWord(SmoothResetRig rig) => rig.Channel!.View.ReadSingle(812);

    /// <summary>The angle the offset turns through in <paramref name="seconds"/> of idle ticks (the sum of the single steps).</summary>
    private static double BandTurnedIn(SmoothResetRig rig, double seconds)
    {
        double total = 0;
        var previous = rig.Rotation;
        BandSeconds(rig, seconds, r =>
        {
            total += BandAngle(r.Rotation, previous);
            previous = r.Rotation;
        });
        return total;
    }

    // The dashboard opens while the band pulls: from the next driver pose on nothing moves, for seconds; closing pulls to the same anchor from standing still. One block write each way, the same epoch.
    private static void BandDashboardPullChecks()
    {
        using var rig = BandRig();
        BandOn(rig);
        BandTicks(rig, 4);
        var anchor = rig.BandAnchorNow;
        BandDrag(rig, new Vector3(1, 0, 0), .5);
        rig.Tick();
        BandTicks(rig, 20);
        var before = BandBlock(rig);
        float x0 = rig.Translation.X;
        bool pulling = rig.BandState == 2 && x0 > .3f;
        rig.Tick(dashboard: true);
        var open = BandBlock(rig);
        rig.Tick(dashboard: true);
        var atOpen = rig.Translation;
        float moved = 0;
        BandOpenSeconds(rig, 6, r => moved = MathF.Max(moved, Vector3.Distance(r.Translation, atOpen)));
        var later = BandBlock(rig);
        Check(pulling && open.Epoch == before.Epoch && open.Flags == (before.Flags | 16) && open.Sequence == before.Sequence + 2 && later.Sequence == open.Sequence && moved < 1e-6f && rig.BandState == 4 && Math.Abs(x0 - atOpen.X) < .06f && rig.BandEpochSeenNow == before.Epoch,
            $"Rubber Band: the dashboard opening while the band pulls ({x0:0.00} m left) is one block write (flags {before.Flags} -> {open.Flags}, the same epoch), then nothing moves for 6 s ({moved * 1000:0.000} mm, state {rig.BandState}) and nothing is written again");
        rig.Tick();
        var closed = BandBlock(rig);
        var restart = rig.Translation;
        BandTicks(rig, 3);
        float firstMove = Vector3.Distance(rig.Translation, restart);
        BandSeconds(rig, 14);
        Check(closed.Epoch == before.Epoch && closed.Flags == before.Flags && closed.Sequence == open.Sequence + 2 && firstMove < .02f && BandAtAnchor(rig) && rig.BandAnchorNow == anchor && rig.BandState == 3 && rig.BandEpochSeenNow == before.Epoch,
            $"Rubber Band: closing the dashboard is one write with the same epoch, the band pulls again from standing still ({firstMove * 1000:0.0} mm in 3 ticks) to the same anchor ({(rig.Translation - anchor.Translation).Length() * 1000:0.00} mm off, state {rig.BandState})");
    }

    // The dashboard opens during a hold: you stay where you are (no jump back to the hold's start), the band waits, and after closing it pulls you back to the anchor.
    private static void BandDashboardHoldChecks()
    {
        using var rig = BandRig();
        BandOn(rig);
        BandTicks(rig, 4);
        BandDrag(rig, new Vector3(1, 0, 0), .5);
        rig.Tick();
        BandTicks(rig, 20);
        float mid = rig.Translation.X;
        BandDrag(rig, new Vector3(0, 0, .5f), .3); // the new hold started at (mid, 0, 0)
        var held = rig.Translation;
        var epoch = BandBlock(rig).Epoch;
        bool holding = rig.Channel!.View.ReadInt32(4) >= 16 && rig.BandState == 1;
        rig.Tick(dashboard: true);
        int command = rig.Channel.View.ReadInt32(4);
        rig.Tick(dashboard: true);
        float far = 0;
        BandOpenSeconds(rig, 5, r => far = MathF.Max(far, Vector3.Distance(r.Translation, held)));
        var open = BandBlock(rig);
        Check(mid > .05f && holding && held.Z > .45f && command == 2 && far < 1e-4f && open.Epoch == epoch && (open.Flags & 16) != 0 && rig.BandState == 4,
            $"Rubber Band: the dashboard opening during a hold lets go where you are (command {command}, z {held.Z:0.00}, moved at most {far * 1000:0.000} mm in 5 s, no jump back to the hold's start), the band waits (state {rig.BandState})");
        rig.Tick();
        BandSeconds(rig, 14);
        Check(BandAtAnchor(rig) && rig.BandState == 3 && BandBlock(rig).Epoch == epoch && rig.BandAnchorNow.Translation == Vector3.Zero,
            $"Rubber Band: after closing the dashboard the band pulls you back to the same anchor ({(rig.Translation - rig.BandAnchorNow.Translation).Length() * 1000:0.00} mm off)");

        // Idle, nothing held: the dashboard opening writes no command over the band's (the hold hook does nothing).
        using var idle = BandRig();
        BandOn(idle);
        BandTicks(idle, 4);
        int commandBefore = idle.Channel!.View.ReadInt32(4);
        idle.Tick(dashboard: true);
        Check(commandBefore == 2 && idle.Channel.View.ReadInt32(4) is 2 or 3 && Vector3.Distance(idle.Translation, Vector3.Zero) < 1e-6f, "Rubber Band: the dashboard opening with nothing held moves nothing");
    }

    // The dashboard opens while gravity pulls the band down onto its floor: the fall stops, closing lets it fall on; never below the floor, no bounce.
    private static void BandDashboardFallChecks()
    {
        using var rig = BandRig(settings: s => s with { RubberBandGravity = 100, RubberBandFloor = true });
        BandOn(rig);
        BandSeconds(rig, 2);
        BandDrag(rig, new Vector3(0, 1f, 0), .5);
        rig.Tick();
        BandTicks(rig, 12);
        float falling = rig.HeadHeight(Vector3.UnitY);
        bool inAir = falling > .3f && rig.BandState == 2;
        rig.Tick(dashboard: true);
        rig.Tick(dashboard: true);
        float heightAtOpen = rig.HeadHeight(Vector3.UnitY);
        float drift = 0;
        BandOpenSeconds(rig, 5, r => drift = MathF.Max(drift, MathF.Abs(r.HeadHeight(Vector3.UnitY) - heightAtOpen)));
        Check(inAir && heightAtOpen > .25f && drift < 1e-6f && rig.BandState == 4,
            $"Rubber Band: the dashboard opening mid-fall ({falling:0.00} m up, gravity 100 %) stops the fall (moved {drift * 1000:0.000} mm in 5 s, state {rig.BandState})");
        rig.Tick();
        float lowest = 0, rise = 0, last = rig.HeadHeight(Vector3.UnitY);
        bool touched = false;
        BandSeconds(rig, 12, r =>
        {
            float h = r.HeadHeight(Vector3.UnitY);
            lowest = MathF.Min(lowest, h);
            if (touched) rise = MathF.Max(rise, h - last);
            if (h <= 1e-4f) touched = true;
            last = h;
        });
        Check(touched && lowest >= -1e-4f && rise < 1e-4f && Math.Abs(rig.HeadHeight(Vector3.UnitY)) < .002f && rig.BandState == 3,
            $"Rubber Band: closing the dashboard lets the band fall on to the floor: never below it (lowest {lowest * 1000:0.000} mm), no bounce (largest rise {rise * 1000:0.000} mm), at rest on it ({rig.HeadHeight(Vector3.UnitY) * 1000:0.00} mm)");
    }

    // The dashboard opens while you spin (3D mode, Return rotation off, Rotation resistance 0 = a free turn): the spin stops at once; closing brings the head back and the turn stays where it stopped.
    private static void BandDashboardSpinChecks()
    {
        using var rig = BandRig(settings: s => s with { RubberBand3D = true, RubberBandReturnRotation = false, RubberBandTurnResistance = 0 });
        BandOn(rig);
        BandTicks(rig, 4);
        var block = BandBlock(rig);
        var anchorHead = rig.SeenHead;
        BandDrag(rig, new Vector3(.4f, 0, 0), 1, yaw: .8f);
        rig.Tick();
        BandTicks(rig, 10);
        double spinning = BandTurnedIn(rig, .5);
        rig.Tick(dashboard: true);
        rig.Tick(dashboard: true);
        var atOpen = rig.Rotation;
        double turned = 0, headMoved = 0;
        var headAtOpen = rig.SeenHead;
        BandOpenSeconds(rig, 5, r =>
        {
            turned = Math.Max(turned, BandAngle(r.Rotation, atOpen));
            headMoved = Math.Max(headMoved, (r.SeenHead - headAtOpen).Length());
        });
        Check(block.Flags == 11 && spinning > .2 && turned < 1e-5 && headMoved < 1e-5 && rig.BandState == 4,
            $"Rubber Band: the dashboard opening while you spin (free turn, {spinning:0.000} rad in half a second) stops the spin and the head (turned {turned:0.000000} rad, head moved {headMoved * 1000:0.000} mm in 5 s, state {rig.BandState})");
        rig.Tick();
        double after = BandTurnedIn(rig, 8);
        Check(after < 1e-3 && (rig.SeenHead - anchorHead).Length() < .005f && BandAngle(rig.Rotation, atOpen) < 1e-3 && rig.BandState == 3,
            $"Rubber Band: after closing the free turn has no spin left (turned {after:0.00000} rad in 8 s): the turn stays where it stopped and the head is back ({(rig.SeenHead - anchorHead).Length() * 1000:0.00} mm off)");
    }

    // A Reset while the dashboard is open: a new epoch anchors at the reset pose, paused at once (nothing waits for state 3), and after closing the band rests there.
    private static void BandDashboardResetChecks()
    {
        using var rig = BandRig();
        BandOn(rig);
        BandTicks(rig, 4);
        BandDrag(rig, new Vector3(1, .3f, 0), .5);
        rig.Tick();
        BandTicks(rig, 15);
        int epochBefore = BandBlock(rig).Epoch;
        rig.Tick(dashboard: true);
        rig.Tick(dashboard: true);
        rig.Window.Act(DashboardAction.Reset); // the dashboard's Reset button
        BandOpenTicks(rig, 30);
        var block = BandBlock(rig);
        Check(rig.Translation == Vector3.Zero && rig.Rotation == Quaternion.Identity && block.Epoch != epochBefore && block.Epoch == rig.Window.RubberBandArmForTest.Epoch && (block.Flags & 16) != 0 && rig.BandEpochSeenNow == block.Epoch &&
            rig.BandAnchorNow == (Vector3.Zero, Quaternion.Identity) && block.Ack == block.Epoch && rig.BandState == 4,
            $"Rubber Band: a Reset while the dashboard is open clears the offset, arms a new epoch ({epochBefore} -> {block.Epoch}) that anchors paused at once (state {rig.BandState}, ack {block.Ack})");
        rig.Tick();
        BandTicks(rig, 10);
        Check(rig.Translation == Vector3.Zero && rig.BandState == 3 && BandBlock(rig).Epoch == block.Epoch && (BandBlock(rig).Flags & 16) == 0,
            $"Rubber Band: after closing the dashboard the band rests at the reset pose (state {rig.BandState})");
        BandDrag(rig, new Vector3(0, 0, .8f), 1);
        rig.Tick();
        BandSeconds(rig, 12);
        Check(BandAtAnchor(rig) && rig.Translation.Length() < .001f, "Rubber Band: a drag after that returns to the reset pose");

        // A reconnect while the dashboard is open (the same path as a new driver generation: the old epoch is forgotten): it arms a new epoch, paused, acked at once.
        using var reconnect = BandRig();
        BandOn(reconnect);
        BandTicks(reconnect, 4);
        int oldEpoch = BandBlock(reconnect).Epoch;
        reconnect.Tick(dashboard: true);
        reconnect.Window.DisconnectForTest();
        reconnect.Window.UseSpaceForTest(reconnect.Space);
        BandOpenTicks(reconnect, 8);
        var again = BandBlock(reconnect);
        Check(again.Epoch != 0 && again.Epoch != oldEpoch && (again.Flags & 16) != 0 && again.Ack == again.Epoch && reconnect.BandState == 4,
            $"Rubber Band: a reconnect while the dashboard is open arms a new epoch ({oldEpoch} -> {again.Epoch}) that is paused and acked at once (state {reconnect.BandState})");
    }

    // A setting changed while the dashboard is open (the page is where you change it): one write each time with the same epoch, the pause flag kept, nothing moves; after closing it acts.
    private static void BandDashboardSettingChecks()
    {
        using var rig = BandRig(settings: s => s with { RubberBand3D = true });
        BandOn(rig);
        BandTicks(rig, 4);
        var anchorHead = rig.SeenHead;
        BandDrag(rig, new Vector3(1, 0, 0), .5, yaw: .4f);
        rig.Tick();
        BandTicks(rig, 15);
        rig.Tick(dashboard: true);
        rig.Tick(dashboard: true);
        var open = BandBlock(rig);
        var atOpen = (rig.Translation, rig.Rotation);
        rig.Window.Act(DashboardAction.RubberBandStrengthDown); // 100 -> 99
        rig.Window.Act(DashboardAction.RubberBandStrengthDown); // -> 98
        BandOpenTicks(rig, 3);
        var second = BandBlock(rig);
        for (int press = 0; press < 40 && rig.Window.SettingsNow.RubberBandTurnResistance < 100; press++) rig.Window.Act(DashboardAction.RubberBandTurnResistanceUp);
        BandOpenTicks(rig, 3);
        var third = BandBlock(rig);
        BandOpenSeconds(rig, 3);
        var still = BandBlock(rig);
        Check(open.Epoch == second.Epoch && second.Epoch == third.Epoch && second.Sequence == open.Sequence + 2 && third.Sequence == second.Sequence + 2 && still.Sequence == third.Sequence &&
            Math.Abs(second.Omega - RubberBand.Omega(98)) < 1e-5 && (second.Flags & 16) != 0 && (third.Flags & 16) != 0 && (third.Flags & 4) != 0 && rig.BandEpochSeenNow == open.Epoch && (rig.Translation, rig.Rotation) == atOpen,
            $"Rubber Band: settings changed while the dashboard is open are one write each with the same epoch {open.Epoch} (omega {second.Omega}, flags {open.Flags} -> {second.Flags} -> {third.Flags}) and nothing moves");
        rig.Tick();
        var closed = BandBlock(rig);
        BandSeconds(rig, 14);
        Check(closed.Epoch == open.Epoch && (closed.Flags & 16) == 0 && (closed.Flags & 4) != 0 && (rig.SeenHead - anchorHead).Length() < .005f && rig.BandState == 3,
            $"Rubber Band: after closing, the changed settings act (flags {closed.Flags}: the turn stays, the head comes back, {(rig.SeenHead - anchorHead).Length() * 1000:0.00} mm off the anchor)");
    }

    // Return rotation off (3D mode on): a free turn. Rotation resistance 0 % keeps spinning after the release, 50 % halves the spin in one second, 100 % stops it at once. Return rotation on with 0 % is the old path.
    private static void BandTurnResistanceChecks()
    {
        double Ratio(int resistance, out float word, out int flags, out double first)
        {
            using var rig = BandRig(settings: s => s with { RubberBand3D = true, RubberBandReturnRotation = false, RubberBandTurnResistance = resistance });
            BandOn(rig);
            BandTicks(rig, 4);
            var block = BandBlock(rig);
            flags = block.Flags;
            word = BandTurnDampingWord(rig);
            BandDrag(rig, Vector3.Zero, 1, yaw: .8f);
            rig.Tick();
            first = BandTurnedIn(rig, 1);
            double second = BandTurnedIn(rig, 1);
            return first > 1e-9 ? second / first : 0;
        }
        double ratio0 = Ratio(0, out float word0, out int flags0, out double first0);
        Check(flags0 == 11 && Math.Abs(word0) < 1e-6 && first0 > .5 && Math.Abs(ratio0 - 1) < .01,
            $"Rubber Band: Return rotation off, Rotation resistance 0 %: a free turn (flags {flags0}, turn damping {word0}) keeps spinning after the release ({first0:0.000} rad in the first second, the next second {ratio0:0.000} of it)");
        double ratio50 = Ratio(50, out float word50, out int flags50, out double first50);
        Check(flags50 == 11 && Math.Abs(word50 - Math.Log(2)) < 1e-5 && first50 > .2 && Math.Abs(ratio50 - .5) < .03,
            $"Rubber Band: Rotation resistance 50 % halves the spin in one second (flags {flags50}, turn damping {word50:0.0000}, the second second turns {ratio50:0.000} of the first)");
        double ratio100 = Ratio(100, out float word100, out int flags100, out double first100);
        Check(flags100 == 7 && first100 < 1e-4,
            $"Rubber Band: Rotation resistance 100 % stops the turn at once (flags {flags100} = keep the turn; {first100:0.000000} rad in the first second after the release)");
        double ratio99 = Ratio(99, out float word99, out int flags99, out double first99);
        Check(flags99 == 11 && Math.Abs(word99 - RubberBand.Drag(99)) < 1e-4 && first99 > 0 && first99 < .2,
            $"Rubber Band: Rotation resistance 99 % is still a free turn that dies out quickly (flags {flags99}, turn damping {word99:0.00}, {first99:0.000} rad in the first second)");
    }

    // The words of the block: Return rotation on = the spring (+ Rotation resistance's drag), Movement resistance only slows the position (780), 3D mode off ignores Rotation resistance.
    private static void BandTurnWordsChecks()
    {
        double zeta = RubberBand.Zeta(30), omega = RubberBand.Omega(BandTestStrength);
        foreach (var (movement, rotation, threeD, wantPosition, wantTurn, wantFlags) in new (int, int, bool, double, double, int)[]
        {
            (0, 0, true, 2 * zeta * omega, 2 * zeta * omega, 3),
            (50, 0, true, 2 * zeta * omega + Math.Log(2), 2 * zeta * omega, 3),
            (0, 50, true, 2 * zeta * omega, 2 * zeta * omega + Math.Log(2), 3),
            (40, 70, true, 2 * zeta * omega + RubberBand.Drag(40), 2 * zeta * omega + RubberBand.Drag(70), 3),
            (0, 100, true, 2 * zeta * omega, 2 * zeta * omega, 7),
            (0, 70, false, 2 * zeta * omega, 2 * zeta * omega, 2),
            (60, 100, false, 2 * zeta * omega + RubberBand.Drag(60), 2 * zeta * omega, 2),
        })
        {
            using var rig = BandRig(settings: s => s with { RubberBand3D = threeD, RubberBandResistance = movement, RubberBandTurnResistance = rotation });
            BandOn(rig);
            BandTicks(rig, 4);
            var block = BandBlock(rig);
            float turn = BandTurnDampingWord(rig);
            Check(block.Flags == wantFlags && Math.Abs(block.Damping - wantPosition) < 1e-4 && Math.Abs(turn - wantTurn) < 1e-4,
                $"Rubber Band: Movement resistance {movement} %, Rotation resistance {rotation} %, 3D mode {(threeD ? "on" : "off")}, Return rotation on: flags {block.Flags}, position damping {block.Damping:0.0000} (want {wantPosition:0.0000}), turn damping {turn:0.0000} (want {wantTurn:0.0000})");
        }
        // Return rotation on, 3D mode off, with a turn resistance: the same path as before the setting (nothing differs from a rig with 0 %).
        var paths = new List<List<Vector3>>();
        foreach (int rotation in new[] { 0, 80 })
        {
            using var rig = BandRig(settings: s => s with { RubberBand3D = false, RubberBandTurnResistance = rotation });
            BandOn(rig);
            BandTicks(rig, 4);
            var path = new List<Vector3>();
            BandDrag(rig, new Vector3(.8f, .2f, -.3f), 1);
            rig.Tick();
            BandSeconds(rig, 8, r => path.Add(r.Translation));
            paths.Add(path);
        }
        float apart = 0;
        for (int i = 0; i < Math.Min(paths[0].Count, paths[1].Count); i++) apart = MathF.Max(apart, (paths[0][i] - paths[1][i]).Length());
        Check(paths[0].Count == paths[1].Count && paths[0].Count > 100 && apart < 1e-6f, $"Rubber Band: with 3D mode off Rotation resistance changes no motion (largest difference {apart * 1000:0.0000} mm over {paths[0].Count} ticks)");
        // Return rotation on with 0 % (3D mode on) turns you back to the anchor as before the setting existed.
        using (var rig = BandRig(settings: s => s with { RubberBand3D = true }))
        {
            BandOn(rig);
            BandTicks(rig, 4);
            BandDrag(rig, new Vector3(.5f, .1f, 0), 1, yaw: .7f);
            rig.Tick();
            BandSeconds(rig, 14);
            Check(BandAtAnchor(rig, .002f, .1) && rig.BandState == 3 && BandBlock(rig).Flags == 3, "Rubber Band: Return rotation on with Rotation resistance 0 % turns you back to the anchor (flags 3, the old path)");
        }
        // Return rotation on with a Rotation resistance: the turn comes back slower than with 0 % (Springiness 0: critical, with the drag over-damped).
        double Back(int rotation)
        {
            using var rig = BandRig(settings: s => s with { RubberBand3D = true, RubberBandSpringiness = 0, RubberBandTurnResistance = rotation });
            BandOn(rig);
            BandTicks(rig, 4);
            BandDrag(rig, Vector3.Zero, 1, yaw: .8f);
            rig.Tick();
            BandSeconds(rig, .75);
            return BandAngle(rig.Rotation, rig.BandAnchorNow.Rotation);
        }
        double left0 = Back(0), left80 = Back(80);
        Check(left80 > left0 + .05, $"Rubber Band: with Return rotation on Rotation resistance slows the turn back ({left0:0.000} rad of the turn left after 0.75 s at 0 %, {left80:0.000} at 80 %)");
    }

    // The floor: no drag through it after a Reset with a Reset Offset (raised and lowered), when the gimmick is switched on standing on it (also 3 mm below it, inside the arming tolerance), and gravity does not sink the head either.
    private static void BandFloorStartChecks()
    {
        foreach (int cm in new[] { 150, 137, -35 })
        {
            using var rig = BandRig(settings: s => s with { RubberBandGravity = 100, RubberBandFloor = true });
            ResetOffsetPick(rig, 1, cm);
            rig.Window.Act(DashboardAction.Reset);
            BandTicks(rig, 6);
            BandOn(rig);
            BandSeconds(rig, 3);
            float limit = BandBlock(rig).Limit;
            int rest = rig.Poses.Count;
            BandSeconds(rig, 2);
            float lowestRest = BandLowestPose(rig, rest, limit);
            int drag = rig.Poses.Count;
            BandDrag(rig, new Vector3(0, -.4f, 0), .5);
            float onFloor = Vector3.Dot(rig.Poses[^1].Head - rig.RawHead, Vector3.UnitY) - limit; // the last published pose
            rig.Tick();
            BandSeconds(rig, 8);
            float lowest = BandLowestPose(rig, drag, limit);
            Check(rig.BandFloorArmedNow && lowestRest >= -1e-4f && lowest >= -1e-4f && Math.Abs(onFloor) < 1e-3f && Math.Abs(rig.HeadHeight(Vector3.UnitY) - limit) < .002f && rig.BandState == 3,
                $"Rubber Band: after a Reset with an offset of {cm} cm (limit {limit:0.000} m) gravity 100 % keeps the head on the floor (lowest {lowestRest * 1000:0.000} mm) and a drag 0.4 m down stops at it (lowest {lowest * 1000:0.000} mm, {onFloor * 1000:0.00} mm at the release), armed {rig.BandFloorArmedNow}");
        }
        foreach (float below in new[] { 0f, .003f })
        {
            using var rig = BandRig(null, new Vector3(0, -below, 0), settings: s => s with { RubberBandGravity = 100, RubberBandFloor = true });
            BandOn(rig);
            BandSeconds(rig, 3);
            float limit = BandBlock(rig).Limit;
            int drag = rig.Poses.Count;
            BandDrag(rig, new Vector3(0, -.4f, 0), .5);
            rig.Tick();
            BandSeconds(rig, 6);
            float lowest = BandLowestPose(rig, drag, limit);
            Check(rig.BandFloorArmedNow && lowest >= -1e-4f && Math.Abs(rig.HeadHeight(Vector3.UnitY) - limit) < .002f && rig.BandState == 3,
                $"Rubber Band: switched on standing {below * 1000:0} mm below the floor (inside the 5 mm tolerance) the floor is armed, the head is on it and a drag 0.4 m down stops at it (lowest {lowest * 1000:0.000} mm)");
        }
    }

    /// <summary>The lowest height of the published poses from index <paramref name="from"/> on, relative to the floor limit (a tick that ran no pose has no published height: the driver only ever shows the poses it computed).</summary>
    private static float BandLowestPose(SmoothResetRig rig, int from, float limit)
    {
        float lowest = 0;
        for (int i = from; i < rig.Poses.Count; i++) lowest = MathF.Min(lowest, Vector3.Dot(rig.Poses[i].Head - rig.RawHead, Vector3.UnitY) - limit);
        return lowest;
    }
}
