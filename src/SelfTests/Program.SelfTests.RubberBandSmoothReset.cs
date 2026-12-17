// Self-tests: Smooth Reset with Rubber Band on (part of topic TestRubberBand, called by RubberBandLiveChecks): on SmoothResetRig with its band model (the driver's capture takes the band's velocity and spin, the band yields), behind the real tick (SmoothResetInputForTest = RunTick): full flights from a pulling and a resting band, no step at the hand-over, the band block untouched until the ack and quiet during the flight, the landing arms the band at the start, Reset Offset, stops, landing at once, the controller's Reset, the gates, Idle Bobbing.
using System.Numerics;

internal static partial class Program
{
    private static readonly Quaternion BandSmoothTilt = Quaternion.CreateFromYawPitchRoll(.8f, 0, 0);
    private static readonly Vector3 BandSmoothWhere = new(4, .5f, -2);

    /// <summary>Band on at 20 % strength (the returns stay under the Smooth Reset's own acceleration), dragged away (with a turn when 3D mode is on), let go and still pulling back.</summary>
    private static SmoothResetRig BandPulledRig(bool turn3D, Quaternion? tilt = null, Vector3? where = null, bool bobbing = false)
    {
        var rig = BandRig(tilt, where, bobbing, settings: s => s with { RubberBand3D = turn3D, RubberBandStrength = 50 }); // omega 2.34 (the old 20 % was 2.4)
        BandOn(rig);
        BandTicks(rig, 4);
        BandDrag(rig, new Vector3(1.1f, .3f, .6f), 1, turn3D ? 1.2f : 0);
        rig.Tick(); // let go: the band takes the hand's motion over
        BandTicks(rig, 8);
        return rig;
    }

    private sealed class BandFlightFacts
    {
        public bool Started, Landed, UntouchedBeforeAck = true, Quiet = true, BandStayedOff = true;
        public int Seq0, Epoch0, AckSeq = -1, StartingTicks, FlyingTicks;
    }

    /// <summary>Presses the wrist button and ticks until the flight ended: what the band block did (untouched until the ack, then one write, then quiet) and whether the band stayed off.</summary>
    private static BandFlightFacts BandFly(SmoothResetRig rig, bool press = true, int limitTicks = 30000)
    {
        var before = BandBlock(rig);
        var facts = new BandFlightFacts { Seq0 = before.Sequence, Epoch0 = before.Epoch };
        if (press) rig.Window.Act(DashboardAction.WristSmoothReset);
        facts.Started = rig.Window.SmoothResetRunning;
        for (int tick = 0; tick < limitTicks && rig.Window.SmoothResetRunning; tick++)
        {
            rig.Tick();
            if (!rig.Window.SmoothResetRunning) break;
            var block = BandBlock(rig);
            if (facts.AckSeq < 0 && rig.Window.SmoothResetPhaseForTest == "Starting")
            {
                facts.StartingTicks++;
                facts.UntouchedBeforeAck &= block.Sequence == facts.Seq0 && block.Epoch == facts.Epoch0;
            }
            else
            {
                if (facts.AckSeq < 0) facts.AckSeq = block.Sequence;
                facts.FlyingTicks++;
                facts.Quiet &= block.Sequence == facts.AckSeq && block.Epoch == 0;
                facts.BandStayedOff &= !rig.BandIsOn && rig.BandState == 0;
            }
        }
        facts.Landed = !rig.Window.SmoothResetRunning;
        return facts;
    }

    /// <summary>After a landing: the band is armed with a new epoch, the driver acks it, rests (state 3) with command 2, and the offset is the start's.</summary>
    private static bool BandArmedAtStart(SmoothResetRig rig, out string text)
    {
        var armed = rig.Window.RubberBandArmForTest;
        BandTicks(rig, 40);
        var block = BandBlock(rig);
        bool ok = !armed.NeedsArm && block.Epoch == armed.Epoch && block.Ack == armed.Epoch && block.State == 3 && rig.Channel!.View.ReadInt32(4) == 2 && rig.Translation.Length() < 1e-3f && RotationDegrees(rig.Rotation) < .01;
        text = $"epoch {block.Epoch}/{armed.Epoch}, ack {block.Ack}, state {block.State}, command {rig.Channel!.View.ReadInt32(4)}, offset {rig.Translation.Length() * 1000:0.0} mm";
        return ok;
    }

    private static void BandSmoothResetChecks()
    {
        try
        {
            BandSmoothFlightChecks();
            BandSmoothRestAndOffsetChecks();
            BandSmoothStopChecks();
            BandSmoothLandChecks();
            BandSmoothGateChecks();
            BandSmoothBobChecks();
            BandSmoothFloorChecks();
            BandSmoothMidFlightChecks();
        }
        finally { AppClock.TestNow = null; }
    }

    // A full flight from a band that is still pulling (3D mode on with a turn, and off): no step at the hand-over, the block untouched until the ack and quiet after it, the end is the twin's instant Reset, the band is armed at the start again.
    private static void BandSmoothFlightChecks()
    {
        foreach (var (name, turn3D) in new[] { ("3D mode on, with a turn", true), ("3D mode off", false) })
        {
            using var rig = BandPulledRig(turn3D, turn3D ? BandSmoothTilt : null, BandSmoothWhere);
            using var twin = BandPulledRig(turn3D, turn3D ? BandSmoothTilt : null, BandSmoothWhere);
            bool pulled = rig.BandState == 2 && rig.BandIsOn && (rig.Translation - rig.BandAnchorNow.Translation).Length() > .3f;
            var facts = BandFly(rig);
            Check(pulled && facts.Started && facts.Landed, $"Rubber Band, {name}: a Smooth Reset from a band that is still pulling starts, flies and lands (pulled {pulled}, started {facts.Started}, landed {facts.Landed})");
            if (!facts.Landed) continue;

            int c = rig.CaptureIndex;
            var feel = c < 3 ? default : HandoverFeel(rig, c - 2, c + 30);
            double bound = 1.3 * Math.Max(8, 1.4) * HandoverTick + .01, turnBound = 1.3 * Math.Max(SmoothReturn.SpinBrake(8), 1.2 * 0.23) * HandoverTick + .001;
            Check(c >= 3 && rig.CapturedVelocity.Length() > .3f && (!turn3D || rig.CapturedSpin.Length() > .3f) && feel.MaxSpeedStep <= bound && feel.MaxTurnStep <= turnBound && feel.MinSpeed > 0,
                $"Rubber Band, {name}: the band's speed and turn go into the hand-over without a step (captured {rig.CapturedVelocity.Length():0.00} m/s and {rig.CapturedSpin.Length():0.00} rad/s; speed step {feel.MaxSpeedStep * 100:0.0} cm/s of {bound * 100:0.0}, turn step {feel.MaxTurnStep:0.000} rad/s of {turnBound:0.000}, lowest speed {feel.MinSpeed:0.00} m/s)");
            Check(facts.UntouchedBeforeAck && facts.AckSeq == facts.Seq0 + 2 && facts.Quiet && facts.BandStayedOff && facts.FlyingTicks > 20,
                $"Rubber Band, {name}: the band block is untouched until the hand-over is acked ({facts.StartingTicks} ticks), then taken back with one write (epoch 0) and not written again during the {facts.FlyingTicks} flying ticks (no re-send); the band stays off");

            twin.Window.ResetPlaySpaceForTest();
            bool endIsReset = rig.Calibration.Matches(twin.Calibration) && rig.Channel!.View.ReadInt32(4) == 0 && twin.Channel!.View.ReadInt32(4) == 0 && rig.Channel.Velocity == Vector3.Zero &&
                rig.Window.ReadyTextsForTest().Ready == twin.Window.ReadyTextsForTest().Ready && rig.Window.FlightMotionKindForTest == 0 && rig.Window.RubberBandArmForTest.Epoch == twin.Window.RubberBandArmForTest.Epoch &&
                !rig.Window.RubberBandArmForTest.NeedsArm && rig.Window.RubberBandSwitchedOn;
            Check(endIsReset, $"Rubber Band, {name}: the touchdown is the twin's instant Reset (calibration, command 0, flight block zero, text \"{rig.Window.ReadyTextsForTest().Ready}\", the band armed with a new epoch {rig.Window.RubberBandArmForTest.Epoch})");
            Check(BandArmedAtStart(rig, out string text), $"Rubber Band, {name}: after the landing the band is armed at the start: the driver acks the new epoch, rests and keeps the offset ({text})");
            BandDrag(rig, new Vector3(.8f, 0, .3f), .6, turn3D ? .8f : 0);
            rig.Tick();
            BandSeconds(rig, 16);
            Check(BandAtAnchor(rig) && rig.Translation.Length() < .002f && RotationDegrees(rig.Rotation) < .05 && rig.Calibration.Matches(rig.Start), $"Rubber Band, {name}: a new drag and release after the landing returns to the start ({rig.Translation.Length() * 1000:0.0} mm off, state {rig.BandState})");
        }

        // The block is not touched while the driver has not acked yet (no poses run: the wait ends by the 250 ms limit, never by a write), then one StopBand at the ack.
        using (var rig = BandPulledRig(true, BandSmoothTilt, BandSmoothWhere))
        {
            var before = BandBlock(rig);
            rig.PosesRun = false;
            rig.Window.Act(DashboardAction.WristSmoothReset);
            bool starting = rig.Window.SmoothResetPhaseForTest == "Starting";
            for (int tick = 0; tick < 15; tick++) rig.Tick();
            var waiting = BandBlock(rig);
            bool untouched = starting && rig.Window.SmoothResetRunning && waiting.Sequence == before.Sequence && waiting.Epoch == before.Epoch && waiting.Epoch != 0;
            rig.PosesRun = true;
            for (int tick = 0; tick < 6; tick++) rig.Tick();
            var after = BandBlock(rig);
            Check(untouched && after.Epoch == 0 && after.Sequence == before.Sequence + 2 && rig.Window.SmoothResetPhaseForTest == "Flying",
                $"Rubber Band: while the driver has not acked the hand-over the block stays as it is (epoch {waiting.Epoch}, sequence {waiting.Sequence}); after the ack it is taken back once (epoch {after.Epoch}, sequence {after.Sequence})");
        }
    }

    // A band at rest, a Reset Offset height, and a Smooth Reset right after a Reset (command 0: no hand-over, the block goes at the start).
    private static void BandSmoothRestAndOffsetChecks()
    {
        using (var rig = BandRig(BandSmoothTilt, BandSmoothWhere))
        using (var twin = BandRig(BandSmoothTilt, BandSmoothWhere))
        {
            BandOn(rig);
            BandOn(twin);
            BandTicks(rig, 6);
            BandTicks(twin, 6);
            bool resting = rig.BandState == 3 && rig.Translation.Length() > 3;
            float away = rig.Translation.Length();
            var facts = BandFly(rig);
            twin.Window.ResetPlaySpaceForTest();
            Check(resting && facts.Started && facts.Landed && rig.CaptureIndex >= 0 && rig.CapturedVelocity.Length() < 1e-3f && rig.CapturedSpin.Length() < 1e-3f && facts.UntouchedBeforeAck && facts.AckSeq == facts.Seq0 + 2 && facts.Quiet && rig.Calibration.Matches(twin.Calibration),
                $"Rubber Band at rest, anchored {away:0.0} m from the start: the hand-over carries nothing, the band yields, the flight lands where the twin's Reset does (captured {rig.CapturedVelocity.Length():0.0000} m/s)");
            Check(BandArmedAtStart(rig, out string text), $"Rubber Band at rest: armed at the start again after the landing ({text})");
        }

        // A picked Reset Offset: the flight ends at the start plus 150 cm and the band's floor limit is the one of that Reset.
        using (var rig = BandPulledRig(false, null, BandSmoothWhere))
        using (var twin = BandPulledRig(false, null, BandSmoothWhere))
        {
            ResetOffsetPick(rig, 1, 150);
            ResetOffsetPick(twin, 1, 150);
            bool still = rig.BandIsOn && rig.BandState == 2;
            var facts = BandFly(rig);
            twin.Window.ResetPlaySpaceForTest();
            var armed = rig.Window.RubberBandArmForTest;
            Check(still && facts.Landed && NearCalibration(rig.Calibration, ResetOffsetRaised(rig, 1.5f)) && rig.Calibration.Matches(twin.Calibration) && MathF.Abs(rig.Window.FloorRaiseForTest - 1.5f) < 1e-6f &&
                MathF.Abs(armed.FloorLimit - twin.Window.RubberBandArmForTest.FloorLimit) < 1e-6f && MathF.Abs(armed.FloorLimit - (1.5f - rig.Space.Offset.Y)) < 1e-5f,
                $"Rubber Band with Reset Offset 150 cm: the flight ends at the start plus 1.5 m like the twin's Reset (height {rig.Space.Offset.Y:0.00} m) and the band's floor limit is {armed.FloorLimit:0.000} m");
            Check(BandArmedAtStart(rig, out string text) && MathF.Abs(BandBlock(rig).Limit - armed.FloorLimit) < 1e-5f, $"Rubber Band with Reset Offset: armed at the raised start (block limit {BandBlock(rig).Limit:0.000} m; {text})");
        }

        // A Smooth Reset pressed in the tick right after a Reset (the driver has seen no pose since): the flight still ends at the start and the landing arms the band again.
        using (var rig = BandPulledRig(false, null, BandSmoothWhere))
        {
            rig.Window.ResetPlaySpaceForTest();
            var facts = BandFly(rig);
            bool landedAtStart = facts.Landed && rig.Calibration.Matches(rig.Start);
            Check(BandArmedAtStart(rig, out string text) && landedAtStart, $"Rubber Band: a Smooth Reset right after a Reset ends at the start and arms the band again ({text})");
        }
    }

    // Stopped on the way: Action leaves the user where they are, no hold in that tick, and the band anchors THERE; a mode choice turns the band off and it can be switched on again.
    private static void BandSmoothStopChecks()
    {
        using (var rig = BandPulledRig(false, null, BandSmoothWhere))
        {
            bool began = SmoothBegin(rig, out long startAt, out var plan);
            SmoothTickUntil(rig, startAt, plan!.Duration / 2);
            int oldEpoch = rig.Window.RubberBandArmForTest.Epoch;
            rig.Tick(PadPressed());
            bool stopped = !rig.Window.SmoothResetRunning && rig.Window.ReadyTextsForTest().Ready == "Smooth Reset stopped." && rig.Channel!.View.ReadInt32(4) is > 0 and < 16;
            var armedAfterStop = rig.Window.RubberBandArmForTest;
            rig.Tick(PadHeld());
            var block = BandBlock(rig);
            bool rearmed = block.Epoch != 0 && block.Epoch != oldEpoch && block.Epoch == rig.Window.RubberBandArmForTest.Epoch && !rig.Window.RubberBandArmForTest.NeedsArm;
            BandTicks(rig, 3, PadHeld());
            bool holds = rig.Channel!.View.ReadInt32(4) >= 16;
            Vector3 place = rig.Translation;
            bool anchoredHere = (rig.BandAnchorNow.Translation - place).Length() < .001f && rig.BandState == 1 && (place - rig.Start.Origin.Position).Length() > 1;
            Check(began && stopped && armedAfterStop.NeedsArm && rearmed && holds && anchoredHere,
                $"Rubber Band: Action during the flight stops it where the user is, takes no hold in that tick (command {rig.Channel.View.ReadInt32(4)} after the next tick: hold), arms a new epoch {block.Epoch} the tick after and anchors there ({(rig.BandAnchorNow.Translation - place).Length() * 1000:0.0} mm off the place)");
            BandDrag(rig, new Vector3(.9f, 0, .2f), .6);
            rig.Tick();
            BandSeconds(rig, 18);
            Check(BandAtAnchor(rig) && (rig.Translation - place).Length() < .002f && rig.BandState == 3, $"Rubber Band: after the stop a drag and release returns to the place where the flight was stopped ({(rig.Translation - place).Length() * 1000:0.0} mm off)");
        }

        // A mode choice mid-flight: the flight is dropped, the band is off (a mode pick turns a gimmick off), nothing stays suspended; switched on again it anchors where the user is.
        using (var rig = BandPulledRig(false, null, BandSmoothWhere))
        {
            bool began = SmoothBegin(rig, out long startAt, out var plan);
            SmoothTickUntil(rig, startAt, plan!.Duration / 3);
            rig.Window.SelectMode(TeleportMode.SpaceDrag3D);
            BandTicks(rig, 4);
            Vector3 place = rig.Translation;
            bool off = !rig.Window.SmoothResetRunning && !rig.Window.RubberBandSwitchedOn && BandBlock(rig).Epoch == 0 && !rig.BandIsOn;
            BandOn(rig);
            BandTicks(rig, 40);
            var block = BandBlock(rig);
            Check(began && off && rig.Window.RubberBandSwitchedOn && block.Epoch != 0 && block.Ack == block.Epoch && rig.BandState == 3 && (rig.BandAnchorNow.Translation - place).Length() < .001f,
                $"Rubber Band: a mode choice during the flight drops it and turns the band off; switched on again it arms where the user is (epoch {block.Epoch}, ack {block.Ack}, state {rig.BandState})");
        }
    }

    // Landing at once (a second wrist press, the Reset button, the dashboard opening, a dashboard tick) and the controller's Reset with the override on and off.
    private static void BandSmoothLandChecks()
    {
        foreach (var (name, land) in new (string, Action<SmoothResetRig>)[]
        {
            ("a second wrist press", rig => rig.Window.Act(DashboardAction.WristSmoothReset)),
            ("a second Reset press", rig => rig.Tick(reset: PadPressed())),
            ("the dashboard opening", rig => rig.Window.DashboardOpenedForTest()),
            ("a dashboard tick", rig => rig.Tick(dashboard: true)),
        })
        {
            using var rig = BandPulledRig(true, BandSmoothTilt, BandSmoothWhere);
            using var twin = BandPulledRig(true, BandSmoothTilt, BandSmoothWhere);
            bool began = SmoothBegin(rig, out long startAt, out var plan);
            SmoothTickUntil(rig, startAt, plan!.Duration / 2);
            bool flying = rig.Window.SmoothResetRunning;
            land(rig);
            twin.Window.ResetPlaySpaceForTest();
            Check(began && flying && !rig.Window.SmoothResetRunning && SmoothAtStart(rig) && rig.Calibration.Matches(twin.Calibration) && rig.Channel!.Velocity == Vector3.Zero && rig.Window.FlightMotionKindForTest == 0 &&
                rig.Window.RubberBandArmForTest.Epoch == twin.Window.RubberBandArmForTest.Epoch,
                $"Rubber Band: {name} lands at once, the end state is the instant Reset's and the band is armed with a new epoch ({rig.Window.RubberBandArmForTest.Epoch})");
            if (name != "a dashboard tick") Check(BandArmedAtStart(rig, out string text), $"Rubber Band: after {name} the band rests at the start and keeps the offset ({text})");
        }

        // The controller's Reset: with the override on a flight (and it lands armed), with it off the instant Reset (armed too).
        using (var rig = BandPulledRig(false, null, BandSmoothWhere))
        {
            rig.Window.Act(DashboardAction.SmoothResetOnController);
            rig.Tick(reset: PadPressed());
            bool started = rig.Window.SmoothResetRunning && rig.Window.ReadyTextsForTest().Ready == "Flying back to your start position.";
            for (int tick = 0; tick < 10; tick++) rig.Tick(reset: PadHeld());
            bool goesOn = rig.Window.SmoothResetRunning;
            for (int tick = 0; tick < 30000 && rig.Window.SmoothResetRunning; tick++) rig.Tick();
            bool landedAtStart = started && goesOn && !rig.Window.SmoothResetRunning && rig.Calibration.Matches(rig.Start);
            Check(BandArmedAtStart(rig, out string text) && landedAtStart, $"Rubber Band with Override Reset button on: the controller's Reset starts the flight, holding Reset does not cancel it, the landing arms the band ({text})");
        }
        using (var rig = BandPulledRig(false, null, BandSmoothWhere))
        {
            rig.Tick(reset: PadPressed());
            bool instant = !rig.Window.SmoothResetRunning && SmoothAtStart(rig);
            Check(BandArmedAtStart(rig, out string text) && instant, $"Rubber Band with Override Reset button off: the Reset button resets at once and arms the band ({text})");
        }
    }

    // The gates: the wrist button is lit for Smooth Reset only while the band runs (the other gimmicks, a band that is arming and a band without its driver grey it), a held Action refuses, Roll and Upright stay greyed.
    private static void BandSmoothGateChecks()
    {
        using var rig = BandPulledRig(false, null, BandSmoothWhere);
        rig.Window.SetWristGrid(6, 2, ["toggle:SmoothReset", "toggle:Upright", "toggle:RollForward90", "toggle:RubberBand", "toggle:DirectWalk", "toggle:ResetOffset"]);
        rig.Tick();
        rig.Tick();
        rig.Window.Act(DashboardAction.WristSmoothReset); // a flight to look at while the gates change
        var running = rig.Window.WristToggles();
        bool greyBits = !running.IsUnavailable(WristToggle.SmoothReset) && running.IsUnavailable(WristToggle.Upright) && running.IsUnavailable(WristToggle.RollForward90) && !running.IsUnavailable(WristToggle.RubberBand) && !running.IsUnavailable(WristToggle.ResetOffset);
        Check(rig.Window.SmoothResetRunning && greyBits, "Rubber Band running: the Smooth reset button is usable, Upright and the Roll buttons stay greyed, the gimmick button and Offset are usable");
        rig.Window.Act(DashboardAction.WristSmoothReset); // lands
        BandTicks(rig, 40);

        // A held drag refuses with the usual text.
        BandDrag(rig, new Vector3(.5f, 0, 0), .3);
        rig.Window.Act(DashboardAction.WristSmoothReset);
        Check(!rig.Window.SmoothResetRunning && rig.Window.ReadyTextsForTest().Ready == "Release Action to fly back.", "Rubber Band: a held drag refuses the wrist button (\"Release Action to fly back.\")");
        rig.Tick();
        BandSeconds(rig, 14);

        // A band that is still arming (a flip gimmick turning back) greys the button, the press does nothing, the controller's Reset is instant.
        rig.Window.SetSpidermanReturningForTest(true);
        bool armingGrey = rig.Window.WristToggles().IsUnavailable(WristToggle.SmoothReset) && !rig.Window.RubberBandNow;
        rig.Window.Act(DashboardAction.WristSmoothReset);
        bool armingPress = !rig.Window.SmoothResetRunning;
        rig.Window.Act(DashboardAction.SmoothResetOnController);
        rig.Tick(reset: PadPressed());
        bool armingReset = !rig.Window.SmoothResetRunning && SmoothAtStart(rig);
        rig.Window.Act(DashboardAction.SmoothResetOnController);
        rig.Window.SetSpidermanReturningForTest(false);
        Check(armingGrey && armingPress && armingReset, $"Rubber Band still arming (the space turning back): the button is greyed ({armingGrey}), the press starts nothing ({armingPress}), the controller's Reset is instant ({armingReset})");

        // A flight that is running when the band stops being usable is stopped where the user is.
        BandTicks(rig, 40);
        rig.Window.AssumeDriverReady(true);
        BandDrag(rig, new Vector3(1.1f, .3f, .6f), 1);
        BandTicks(rig, 9);
        bool began = SmoothBegin(rig, out long startAt, out var plan);
        SmoothTickUntil(rig, startAt, 0.05);
        rig.Window.SetSpidermanReturningForTest(true);
        rig.Tick();
        string stopText = rig.Window.ReadyTextsForTest().Ready + "|" + rig.Window.ReadyTextsForTest().Status;
        bool stopped = !rig.Window.SmoothResetRunning && rig.Window.ReadyTextsForTest().Ready == "Smooth Reset stopped.";
        rig.Window.SetSpidermanReturningForTest(false);
        BandTicks(rig, 40);
        var block = BandBlock(rig);
        Check(began && plan is not null && stopped && block.Epoch != 0 && block.Ack == block.Epoch, $"Rubber Band: a flip gimmick turning back during the flight stops it where the user is, and the band arms again when it is usable (began {began}, stopped {stopped}, text \"{stopText}\", epoch {block.Epoch}, ack {block.Ack})");

        // No band driver (the band cannot run): greyed, nothing starts.
        rig.Window.AssumeDriverReady(false);
        bool noDriverGrey = rig.Window.WristToggles().IsUnavailable(WristToggle.SmoothReset);
        rig.Window.Act(DashboardAction.WristSmoothReset);
        Check(noDriverGrey && !rig.Window.SmoothResetRunning, "Rubber Band without a driver that carries it: the Smooth reset button is greyed and starts nothing");
        rig.Window.AssumeDriverReady(true);

        // Another gimmick keeps refusing: Direct Walk on (the band goes off), the button is greyed, the Reset button is instant.
        using var other = BandRig(BandSmoothTilt, BandSmoothWhere);
        other.Window.SetWristGrid(6, 2, ["toggle:SmoothReset", "toggle:DirectWalk"]);
        other.Window.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
        other.Window.Act(DashboardAction.SmoothResetOnController);
        other.Window.Act(DashboardAction.WristSmoothReset);
        bool refusedPress = !other.Window.SmoothResetRunning && other.Window.WristToggles().IsUnavailable(WristToggle.SmoothReset) && other.Window.IsGimmickOn && !other.Window.RubberBandSwitchedOn;
        other.Tick();
        other.Tick(reset: PadPressed());
        Check(refusedPress && !other.Window.SmoothResetRunning && other.Channel!.View.ReadInt32(4) == 0, "Another gimmick (Direct Walk) on: Smooth Reset stays greyed and refused, the Reset button is instant");
    }

    // Idle Bobbing: the bob stops while the flight runs (the touchdown is exactly the start) and runs again once the band rests.
    private static void BandSmoothBobChecks()
    {
        using var rig = BandRig(BandSmoothTilt, BandSmoothWhere, bobbing: true);
        BandOn(rig);
        BandSeconds(rig, 3);
        float last = rig.Space.Offset.Y;
        float bobbed = 0;
        BandSeconds(rig, 2, r => { bobbed += MathF.Abs(r.Space.Offset.Y - last); last = r.Space.Offset.Y; });
        var facts = BandFly(rig);
        bool atStart = rig.Calibration.Matches(rig.Start);
        BandSeconds(rig, 3);
        last = rig.Space.Offset.Y;
        float resumed = 0;
        BandSeconds(rig, 3, r => { resumed += MathF.Abs(r.Space.Offset.Y - last); last = r.Space.Offset.Y; });
        Check(bobbed > .003f && facts.Landed && atStart && rig.BandState == 3 && resumed > .003f,
            $"Rubber Band with Idle Bobbing: the bob ran before the flight ({bobbed * 1000:0.0} mm in 2 s), the flight lands exactly at the start (no bob left on the calibration), and the bob runs again once the band rests ({resumed * 1000:0.0} mm in 3 s)");
    }

    // The band's armed floor guards the hand-over's carry: pulled up 1.2 m and let go, the band falls onto its floor (the anchor, Floor collision on); a Smooth Reset pressed on the way down never takes the head below it.
    private static void BandSmoothFloorChecks()
    {
        using var rig = BandRig(null, BandSmoothWhere, settings: s => s with { RubberBandFloor = true, RubberBandGravity = 0, RubberBandSpringiness = 30, RubberBandStrength = 100 });
        BandOn(rig);
        BandTicks(rig, 4);
        BandDrag(rig, new Vector3(0, 1.2f, 0), .8);
        rig.Tick();
        float last = rig.HeadHeight(Vector3.UnitY);
        for (int tick = 0; tick < 3000; tick++)
        {
            rig.Tick();
            float height = rig.HeadHeight(Vector3.UnitY);
            if (height < .35f && height < last) break;
            last = height;
        }
        bool falling = rig.BandState == 2 && rig.BandFloorArmedNow && rig.HeadHeight(Vector3.UnitY) is > .02f and < .4f;
        rig.Window.Act(DashboardAction.WristSmoothReset);
        float lowest = rig.HeadHeight(Vector3.UnitY);
        for (int tick = 0; tick < 30000 && rig.Window.SmoothResetRunning; tick++)
        {
            rig.Tick();
            lowest = Math.Min(lowest, rig.HeadHeight(Vector3.UnitY));
        }
        Check(falling && rig.CaptureIndex >= 0 && rig.CapturedVelocity.Y < -1.5f && !rig.Window.SmoothResetRunning && lowest > -.02f && rig.Calibration.Matches(rig.Start),
            $"Rubber Band falling onto its floor: a Smooth Reset's hand-over (captured {rig.CapturedVelocity.Y:0.00} m/s down) never takes the head below the floor (lowest {lowest * 1000:0.0} mm)");
    }

    // A driver that stops being Ready in mid-flight (a stale display frame) does not stop the flight (plain 3D Space Drag does not stop either) and does not grey the button that lands it; stopping the band from the wrist and a Disconnect drop the flight and leave nothing suspended.
    private static void BandSmoothMidFlightChecks()
    {
        using (var rig = BandPulledRig(false, null, BandSmoothWhere))
        {
            rig.Window.SetWristGrid(6, 2, ["toggle:SmoothReset", "toggle:RubberBand"]);
            rig.Tick();
            bool began = SmoothBegin(rig, out long startAt, out var plan);
            SmoothTickUntil(rig, startAt, plan!.Duration / 4);
            rig.Window.AssumeDriverReady(false);
            BandSeconds(rig, 1.2);
            bool goesOn = rig.Window.SmoothResetRunning && !rig.Window.WristToggles().IsUnavailable(WristToggle.SmoothReset) && rig.Window.ReadyTextsForTest().Ready != "Smooth Reset stopped.";
            rig.Window.AssumeDriverReady(true);
            for (int tick = 0; tick < 30000 && rig.Window.SmoothResetRunning; tick++) rig.Tick();
            bool armed = BandArmedAtStart(rig, out string text);
            Check(began && goesOn && !rig.Window.SmoothResetRunning && rig.Calibration.Matches(rig.Start) && armed,
                $"Rubber Band: a driver that is not Ready for 1.2 s in mid-flight does not stop the flight (still flying {goesOn}), it lands at the start and the band arms there ({text})");
        }
        using (var rig = BandPulledRig(true, BandSmoothTilt, BandSmoothWhere))
        {
            rig.Window.SetWristGrid(6, 2, ["toggle:SmoothReset", "toggle:RubberBand"]);
            rig.Tick();
            bool began = SmoothBegin(rig, out long startAt, out var plan);
            SmoothTickUntil(rig, startAt, plan!.Duration / 4);
            rig.Window.AssumeDriverReady(false);
            BandSeconds(rig, 1.2);
            rig.Window.Act(DashboardAction.WristSmoothReset); // the second press still lands
            bool landed = !rig.Window.SmoothResetRunning && SmoothAtStart(rig);
            rig.Window.AssumeDriverReady(true);
            bool armed = BandArmedAtStart(rig, out string text);
            Check(began && landed && armed, $"Rubber Band: with a driver that is not Ready in mid-flight the second wrist press still lands at once and the band arms at the start ({text})");
        }

        // The Rubber band wrist button switched off in mid-flight: the flight is dropped, the block is gone, nothing stays suspended (switched on again it arms where the user is).
        using (var rig = BandPulledRig(false, null, BandSmoothWhere))
        {
            rig.Window.SetWristGrid(6, 2, ["toggle:SmoothReset", "toggle:RubberBand"]);
            rig.Tick();
            var entry = rig.Window.WristLayoutNow.Entries.First(e => e.Toggle == WristToggle.RubberBand);
            bool began = SmoothBegin(rig, out long startAt, out var plan);
            SmoothTickUntil(rig, startAt, plan!.Duration / 3);
            rig.Window.ActivateWrist(entry);
            int sequence = BandBlock(rig).Sequence;
            BandTicks(rig, 6);
            Vector3 place = rig.Translation;
            bool off = !rig.Window.SmoothResetRunning && !rig.Window.RubberBandSwitchedOn && BandBlock(rig).Epoch == 0 && BandBlock(rig).Sequence == sequence && !rig.BandIsOn;
            rig.Window.ActivateWrist(entry);
            BandTicks(rig, 40);
            var block = BandBlock(rig);
            Check(began && off && rig.Window.RubberBandSwitchedOn && block.Epoch != 0 && block.Ack == block.Epoch && rig.BandState == 3 && (rig.BandAnchorNow.Translation - place).Length() < .001f,
                $"Rubber Band: the wrist button switched off in mid-flight drops the flight and leaves the block at epoch 0 (written again: {BandBlock(rig).Sequence != sequence}); switched on again it arms where the user is (epoch {block.Epoch}, ack {block.Ack}, state {rig.BandState})");
        }

        // A Disconnect in mid-flight: the flight is dropped, the gimmick stays on, the block is gone; after the reconnect the band arms again with a new epoch (the suspension is over).
        using (var rig = BandPulledRig(false, null, BandSmoothWhere))
        {
            int epoch = BandBlock(rig).Epoch;
            bool began = SmoothBegin(rig, out long startAt, out var plan);
            SmoothTickUntil(rig, startAt, plan!.Duration / 3);
            rig.Window.DisconnectForTest();
            bool dropped = !rig.Window.SmoothResetRunning && rig.Window.RubberBandSwitchedOn && BandBlock(rig).Epoch == 0;
            rig.Window.UseSpaceForTest(rig.Space);
            BandTicks(rig, 40);
            var block = BandBlock(rig);
            Check(began && dropped && block.Epoch != 0 && block.Epoch != epoch && block.Ack == block.Epoch && rig.BandIsOn && rig.BandState == 3,
                $"Rubber Band: a Disconnect in mid-flight drops the flight, the band is back (epoch 0) and the gimmick stays on; after the reconnect it arms again with a new epoch ({epoch} -> {block.Epoch}, ack {block.Ack}, state {rig.BandState})");
        }

        // The wrist button is greyed (and refuses) with Australian or Spiderman on, as with any other gimmick but a running Rubber Band; the Reset button is the instant one.
        foreach (var (name, page, toggle) in new[] { ("Australian", Gimmicks.AustralianPage, "toggle:Australian"), ("Spiderman", Gimmicks.SpidermanPage, "toggle:Spiderman") })
        {
            using var rig = BandRig(BandSmoothTilt, BandSmoothWhere);
            rig.Window.SetWristGrid(6, 2, ["toggle:SmoothReset", toggle]);
            BandOn(rig);
            BandTicks(rig, 10);
            rig.Window.Act(DashboardAction.GimmickToggle + page);
            BandTicks(rig, 4);
            bool grey = rig.Window.WristToggles().IsUnavailable(WristToggle.SmoothReset) && rig.Window.IsGimmickOn && !rig.Window.RubberBandSwitchedOn;
            rig.Window.Act(DashboardAction.WristSmoothReset);
            bool refused = !rig.Window.SmoothResetRunning;
            rig.Window.Act(DashboardAction.SmoothResetOnController);
            rig.Tick(reset: PadPressed());
            Check(grey && refused && !rig.Window.SmoothResetRunning, $"{name} on: the Smooth reset button is greyed ({grey}) and refuses ({refused}), the controller's Reset starts no flight");
        }
    }
}
