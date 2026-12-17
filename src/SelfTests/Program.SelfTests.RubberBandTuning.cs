// Self-tests: Rubber Band tuning round (part of topic TestRubberBand, called by RubberBandLiveChecks): the soft end of Band strength (1 %: no overshoot, no jump, ends at rest) and the Return rotation switch on the live path (flag bit 2 in the block, the turn stays, the head returns, a toggle while returning, 3D off unchanged, a Reset, band version 1 refused).
using System.Numerics;

internal static partial class Program
{
    private static void BandTuningChecks()
    {
        BandSoftEndChecks();
        BandEndlessSwingChecks();
        BandReturnRotationChecks();
        BandReturnRotationMidChecks();
        BandReturnRotationDriverChecks();
    }

    private static double BandAngle(Quaternion a, Quaternion b) => RotationDegrees(Quaternion.Normalize(a * Quaternion.Inverse(b))) * Math.PI / 180;

    // Band strength 1 % with Springiness 0 (omega 0.0468, critical): a 1 m pull comes back without an overshoot, no pose moves it by more than 0.5 mm, and it ends at rest (state 3) at the anchor (after about 215 s).
    private static void BandSoftEndChecks()
    {
        using var rig = BandRig(settings: s => s with { RubberBandStrength = 1, RubberBandSpringiness = 0 });
        BandOn(rig);
        BandTicks(rig, 4);
        var block = BandBlock(rig);
        Check(Math.Abs(block.Omega - .0468f) < 1e-6 && Math.Abs(block.Damping - .0936f) < 1e-6 && block.Omega >= .01f, $"Rubber Band: strength 1 % and Springiness 0 write omega {block.Omega} and damping {block.Damping} (critical, above the driver's lowest 0.01)");
        rig.Tick(PadHeld());
        rig.Tick(PadHeld());
        for (int tick = 0; tick < 90; tick++)
        {
            rig.HoldMove(new Vector3(1f / 90, 0, 0), Quaternion.Identity); // no speed at the release
            rig.Tick(PadHeld());
        }
        rig.HoldMove(Vector3.Zero, Quaternion.Identity, Vector3.Zero);
        rig.Tick(PadHeld());
        float start = rig.Translation.X, previous = start, lowest = start, biggest = 0;
        rig.Tick();
        int ticks = 0;
        for (; ticks < 45000 && rig.BandState != 3; ticks++)
        {
            rig.Tick();
            float x = rig.Translation.X;
            biggest = MathF.Max(biggest, MathF.Abs(x - previous));
            previous = x;
            lowest = MathF.Min(lowest, x);
        }
        double seconds = ticks * .011;
        Check(start > .99f && lowest > -.0005f && biggest <= .0005f + 1e-6f && rig.BandState == 3 && BandAtAnchor(rig, .0006f) && Math.Abs(rig.Translation.Y) < 1e-4f && Math.Abs(rig.Translation.Z) < 1e-4f && seconds > 150 && seconds < 400,
            $"Rubber Band: strength 1 %, Springiness 0, a {start:0.00} m pull comes back with no overshoot (lowest {lowest * 1000:0.00} mm), the biggest step of one pose is {biggest * 1000:0.000} mm, it ends at rest (state {rig.BandState}) at the anchor after {seconds:0} s");
    }

    // Springiness 100 %: no loss. After a minute the swing is as wide as at the start (way and turn), and it never rests. Movement resistance then slows the way only: the turn swings on (the driver must not take the position's damping for it).
    private static void BandEndlessSwingChecks()
    {
        foreach (int resistance in new[] { 0, 90 })
        {
            using var rig = BandRig(settings: s => s with { RubberBand3D = true, RubberBandFloor = false, RubberBandSpringiness = 100, RubberBandResistance = resistance });
            BandOn(rig);
            BandTicks(rig, 4);
            BandDrag(rig, new Vector3(.6f, 0, 0), 1, yaw: .5f);
            rig.Tick();
            (float Way, double Turn) Widest(double seconds)
            {
                float way = 0;
                double turn = 0;
                BandSeconds(rig, seconds, r =>
                {
                    way = MathF.Max(way, (r.SeenHead - Vector3.Transform(r.RawHead, r.BandAnchorNow.Rotation) - r.BandAnchorNow.Translation).Length()); // the head: the offset alone also moves with the turn
                    turn = Math.Max(turn, BandAngle(r.Rotation, r.BandAnchorNow.Rotation));
                });
                return (way, turn);
            }
            var first = Widest(3);
            BandSeconds(rig, 54);
            var last = Widest(3);
            bool wayOk = resistance == 0 ? Math.Abs(last.Way - first.Way) < .01f * first.Way : last.Way < .01f;
            Check(first.Way > .5f && first.Turn > .4 && wayOk && Math.Abs(last.Turn - first.Turn) < .01 * first.Turn && rig.BandState == 2,
                $"Rubber Band: Springiness 100 % with Movement resistance {resistance} % still swings after a minute (way {first.Way:0.000} -> {last.Way:0.000} m, turn {first.Turn:0.000} -> {last.Turn:0.000} rad, state {rig.BandState})");
        }
    }

    // Keep the turn (flag bit 2: Rotation resistance 100 % with 3D mode on): a drag turns the user, the release keeps the turn, the head's seen point returns to where it was at the anchor, nothing spins on, and the band rests (state 3).
    // The same words with Return rotation on (3D mode on, Rotation resistance 0): the band turns you back as before (flags 3).
    private static void BandReturnRotationChecks()
    {
        foreach (bool returnRotation in new[] { false, true })
        {
            using var rig = BandRig(settings: s => s with { RubberBand3D = true, RubberBandReturnRotation = returnRotation, RubberBandTurnResistance = returnRotation ? 0 : 100 });
            BandOn(rig);
            BandTicks(rig, 4);
            var anchorHead = rig.SeenHead;
            var anchorRotation = rig.Rotation;
            var block = BandBlock(rig);
            Check(block.Flags == (returnRotation ? 3 : 7), $"Rubber Band: with 3D mode on and {(returnRotation ? "Return rotation on, Rotation resistance 0" : "Rotation resistance 100 %")} the block's flags are {block.Flags} (rotate 1 + floor 2{(returnRotation ? "" : " + keep the turn 4")})");
            BandDrag(rig, new Vector3(.5f, .1f, 0), 1, yaw: .7f);
            var held = rig.Rotation;
            double heldDegrees = RotationDegrees(held);
            rig.Tick();
            double worst = 0, farthest = 0;
            BandSeconds(rig, 14, r =>
            {
                worst = Math.Max(worst, BandAngle(r.Rotation, held));
                farthest = Math.Max(farthest, (r.SeenHead - anchorHead).Length());
            });
            double headOff = (rig.SeenHead - anchorHead).Length() * 1000;
            if (!returnRotation)
                Check(heldDegrees > 35 && worst < 1e-4 && headOff < 1 && rig.BandState == 3 && farthest > .3 && BandAngle(rig.Rotation, held) < 1e-4 && BandAngle(rig.BandAnchorNow.Rotation, held) < 1e-4,
                    $"Rubber Band: Rotation resistance 100 %: the turn ({heldDegrees:0.0} degrees) stays at the release value for the whole return (largest change {worst:0.000000} rad), the head's seen point is back at the anchor ({headOff:0.00} mm) and the band rests (state {rig.BandState})");
            else
                Check(heldDegrees > 35 && worst > .3 && headOff < 2 && BandAngle(rig.Rotation, anchorRotation) < .002 && rig.BandState == 3,
                    $"Rubber Band: Return rotation on: the band turns you back too (moved {worst:0.00} rad from the release value, ends {BandAngle(rig.Rotation, anchorRotation):0.0000} rad off the anchor, head {headOff:0.00} mm)");
        }

        // 3D mode off: the flag changes no motion (the hold never turns, so there is nothing to keep); the block only differs in bit 2.
        var paths = new List<List<Vector3>>();
        var flags = new List<int>();
        foreach (bool returnRotation in new[] { true, false })
        {
            using var rig = BandRig(settings: s => s with { RubberBand3D = false, RubberBandReturnRotation = returnRotation });
            BandOn(rig);
            BandTicks(rig, 4);
            flags.Add(BandBlock(rig).Flags);
            var path = new List<Vector3>();
            BandDrag(rig, new Vector3(.8f, .2f, -.3f), 1, yaw: .7f);
            rig.Tick();
            BandSeconds(rig, 8, r => path.Add(r.Translation));
            paths.Add(path);
        }
        float apart = 0;
        for (int i = 0; i < Math.Min(paths[0].Count, paths[1].Count); i++) apart = MathF.Max(apart, (paths[0][i] - paths[1][i]).Length());
        Check(paths[0].Count == paths[1].Count && paths[0].Count > 100 && apart < 1e-6f && flags[0] == 2 && flags[1] == 6 && paths[0][^1].Length() < paths[0][0].Length(),
            $"Rubber Band: with 3D mode off the Return rotation switch changes no motion (largest difference {apart * 1000:0.0000} mm over {paths[0].Count} ticks); the block's flags are {flags[0]} and {flags[1]} (floor 2, keep the turn 4)");
    }

    // Rotation resistance pressed up to 100 % while the band returns: the same epoch, the turn freezes where it is, the head still comes back; set back to 0 nothing moves by itself, and the next drag returns to the turn that stayed.
    private static void BandReturnRotationMidChecks()
    {
        using var rig = BandRig(settings: s => s with { RubberBand3D = true });
        BandOn(rig);
        BandTicks(rig, 4);
        var first = BandBlock(rig);
        var anchorHead = rig.SeenHead;
        var anchorRotation = rig.Rotation;
        BandDrag(rig, new Vector3(.5f, .1f, 0), 1, yaw: .7f);
        rig.Tick();
        BandSeconds(rig, .3);
        double turned = BandAngle(rig.Rotation, anchorRotation);
        bool returning = rig.BandState == 2 && turned > .1;
        for (int press = 0; press < 40 && rig.Window.SettingsNow.RubberBandTurnResistance < 100; press++) rig.Window.Act(DashboardAction.RubberBandTurnResistanceUp); // 100 %
        BandTicks(rig, 4);
        var second = BandBlock(rig);
        var frozen = rig.Rotation;
        double worst = 0;
        BandSeconds(rig, 12, r => worst = Math.Max(worst, BandAngle(r.Rotation, frozen)));
        double headOff = (rig.SeenHead - anchorHead).Length() * 1000;
        Check(returning && second.Epoch == first.Epoch && second.Sequence > first.Sequence && second.Flags == 7 && rig.BandEpochSeenNow == first.Epoch && worst < 1e-4 && headOff < 1 && rig.BandState == 3 && BandAngle(frozen, anchorRotation) > .1,
            $"Rubber Band: Rotation resistance set to 100 % while returning (turned {turned:0.00} rad): the same epoch {second.Epoch}, flags {second.Flags}, the turn freezes (largest change {worst:0.000000} rad), the head is back ({headOff:0.00} mm), state {rig.BandState}");
        // set back to 0: nothing moves by itself
        rig.Window.ResetStepper(DashboardAction.RubberBandTurnResistanceDown);
        var rest = (rig.Translation, rig.Rotation);
        BandTicks(rig, 4);
        var third = BandBlock(rig);
        var atRest = (rig.Translation, rig.Rotation);
        bool still = true;
        BandTicks(rig, 100, each: r => still &= r.BandState == 3 && (r.Translation, r.Rotation) == atRest);
        Check(third.Epoch == first.Epoch && third.Flags == 3 && still && (atRest.Translation - rest.Translation).Length() < 1e-6f && BandAngle(atRest.Rotation, rest.Rotation) < 1e-6,
            $"Rubber Band: Rotation resistance back to 0 at rest: the same epoch, flags {third.Flags}, nothing moves by itself (the turn that stayed is the anchor now)");
        // the next drag returns to the turn that stayed, not to the first anchor
        BandDrag(rig, new Vector3(-.4f, 0, .3f), 1, yaw: -.5f);
        rig.Tick();
        BandSeconds(rig, 14);
        Check(BandAngle(rig.Rotation, frozen) < .002 && BandAngle(frozen, anchorRotation) > .1 && rig.BandState == 3 && (rig.SeenHead - anchorHead).Length() < .002f,
            $"Rubber Band: with the turn back on the next drag returns to the turn that stayed ({BandAngle(rig.Rotation, frozen):0.0000} rad off it, {BandAngle(rig.Rotation, anchorRotation):0.00} rad off the first anchor)");

        // A Reset is the identity as before, with the switch off (a free turn that still spins).
        using var reset = BandRig(settings: s => s with { RubberBand3D = true, RubberBandReturnRotation = false });
        BandOn(reset);
        BandTicks(reset, 4);
        BandDrag(reset, new Vector3(.5f, .1f, 0), 1, yaw: .7f);
        reset.Tick();
        BandTicks(reset, 30);
        reset.Window.Act(DashboardAction.Reset);
        BandTicks(reset, 40);
        Check(reset.Translation == Vector3.Zero && reset.Rotation == Quaternion.Identity && reset.BandState == 3 && reset.BandAnchorNow == (Vector3.Zero, Quaternion.Identity),
            "Rubber Band: a Reset with Return rotation off clears the offset to the identity and the band rests there");
    }

    // A band version 1 driver (before the "turn stays" flag) and a band version 2 one (before the turn damping, the free turn and the pause) are refused with the update text.
    private static void BandReturnRotationDriverChecks()
    {
        const string updateText = "Rubber Band needs the updated driver. Restart SteamVR.";
        for (int bandVersion = 1; bandVersion <= 2; bandVersion++)
        {
            using var older = new FlightStandIn(size: 840, flightVersion: 3, turnVersion: 2, bandVersion: bandVersion);
            using var window = new MainWindow(connectOnShow: false);
            window.UseDriverForTest(older.Driver);
            window.Act(DashboardAction.GimmickToggle + Gimmicks.RubberBandPage);
            Check(older.Driver.Ready && !older.Driver.SupportsBand && older.Driver.Outdated && window.RubberBandCannotStart == updateText && !window.RubberBandSwitchedOn && window.ReadyTextsForTest() == (updateText, updateText),
                $"A band version {bandVersion} driver (840 bytes) is refused with \"Rubber Band needs the updated driver. Restart SteamVR.\"");
        }
    }
}
