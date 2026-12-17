// Self-tests: Rubber Band on the live path (topic TestRubberBand, part 2): SmoothResetRig's model of the driver's band block and hold (Program.SelfTests.RubberBandModel.cs) behind the real tick: arming, the block with the settings' values, the ack, drag / release / return to the anchor, overshoot, the 3D bit, a tilted anchor, gravity, the floor and its limit, no level without a tilt (the turn upright with a tilt is in Program.SelfTests.RubberBandUpright.cs).
using System.Numerics;

internal static partial class Program
{
    /// <summary>The Band strength the live checks run with unless a check sets its own: 100 % (omega 4.68 rad/s, the top of the scale), a band that returns in a few seconds. The fresh-install default (35 %, omega 1.638) is much softer; the checks of the defaults are in the page checks.</summary>
    private const int BandTestStrength = 100;

    private static SmoothResetRig BandRig(Quaternion? tilt = null, Vector3? where = null, bool bobbing = false, Func<AppSettings, AppSettings>? settings = null, int channelBytes = 0, TeleportMode mode = TeleportMode.SpaceDrag)
    {
        var rig = new SmoothResetRig(mode, tilt ?? Quaternion.Identity, where ?? Vector3.Zero, bobbing: bobbing, channelBytes: channelBytes);
        rig.Window.HoldDevicesForTest = _ => (1u, 0u); // the headset's controller lookup: controller 1, the headset as the rotation pivot
        var baseline = rig.Window.SettingsNow with { RubberBandStrength = BandTestStrength };
        rig.Window.ApplySavedForTest(settings is null ? baseline : settings(baseline));
        rig.Tick();
        rig.Tick();
        return rig;
    }

    private static void BandOn(SmoothResetRig rig) => rig.Window.Act(DashboardAction.GimmickToggle + Gimmicks.RubberBandPage);

    private static void BandTicks(SmoothResetRig rig, int ticks, DigitalAction action = default, Action<SmoothResetRig>? each = null)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            rig.Tick(action);
            each?.Invoke(rig);
        }
    }

    private static void BandSeconds(SmoothResetRig rig, double seconds, Action<SmoothResetRig>? each = null) => BandTicks(rig, (int)Math.Round(seconds * 1000 / 11), each: each);

    /// <summary>The band block as it stands in the channel (768..803 are the app's, 804 / 808 the driver's).</summary>
    private static (int Epoch, int Flags, float Omega, float Damping, float Gravity, Vector3 Axis, float Limit, int Sequence, int Ack, int State) BandBlock(SmoothResetRig rig)
    {
        var view = rig.Channel!.View;
        return (view.ReadInt32(768), view.ReadInt32(772), view.ReadSingle(776), view.ReadSingle(780), view.ReadSingle(784),
            new Vector3(view.ReadSingle(788), view.ReadSingle(792), view.ReadSingle(796)), view.ReadSingle(800), view.ReadInt32(764), view.ReadInt32(804), view.ReadInt32(808));
    }

    /// <summary>A drag with Action: press (two ticks, so the driver's pose sees the hold), then <paramref name="seconds"/> of hand motion (the offset moves by <paramref name="total"/> and turns by <paramref name="yaw"/> about up), the press still down. Returns the ticks of the motion.</summary>
    private static int BandDrag(SmoothResetRig rig, Vector3 total, double seconds = 1, float yaw = 0, Action<SmoothResetRig>? each = null)
    {
        rig.Tick(PadHeld());
        rig.Tick(PadHeld());
        int ticks = Math.Max(1, (int)Math.Round(seconds * 1000 / 11));
        double span = ticks * .011;
        for (int tick = 0; tick < ticks; tick++)
        {
            rig.HoldMove(total / ticks, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw / ticks), total / (float)span, new Vector3(0, yaw / (float)span, 0));
            rig.Tick(PadHeld());
            each?.Invoke(rig);
        }
        return ticks;
    }

    private static bool BandAtAnchor(SmoothResetRig rig, float meters = .001f, double degrees = .05) =>
        (rig.Translation - rig.BandAnchorNow.Translation).Length() < meters && RotationDegrees(Quaternion.Normalize(rig.Rotation * Quaternion.Inverse(rig.BandAnchorNow.Rotation))) < degrees;

    private static void RubberBandLiveChecks()
    {
        BandArmChecks();
        BandReturnChecks();
        BandFloorChecks();
        BandStartChecks();
        BandLiveChecks2();
        BandTuningChecks(); // the soft end and the Return rotation switch (Program.SelfTests.RubberBandTuning.cs)
        BandSmoothResetChecks(); // Smooth Reset with Rubber Band on (Program.SelfTests.RubberBandSmoothReset.cs)
        BandDashboardChecks(); // the dashboard pause, Rotation resistance and the floor on the live path (Program.SelfTests.RubberBandDashboard.cs)
        BandModelV3Checks(); // the band version 3 rules of the driver model: pause, free turn, the floor under a hold (Program.SelfTests.RubberBandPause.cs)
        BandUprightChecks(); // switching it on with a tilt turns you upright first (Program.SelfTests.RubberBandUpright.cs)
    }

    // The arm: the block with the settings' values (epoch, floor bit, omega, damping, gravity, axis, limit), the ack, "keep the offset", and no level without a tilt.
    private static void BandArmChecks()
    {
        using (var rig = BandRig())
        {
            Check(BandBlock(rig).Epoch == 0 && rig.Channel!.View.ReadInt32(768) == 0, "Rubber Band: before the gimmick is on nothing is written to the band block");
            BandOn(rig);
            BandTicks(rig, 4);
            var block = BandBlock(rig);
            double zeta = RubberBand.Zeta(30);
            double omegaWanted = RubberBand.Omega(BandTestStrength);
            Check(rig.Window.RubberBandSwitchedOn && rig.Window.RubberBandNow && block.Epoch != 0 && block.Epoch == rig.Window.RubberBandArmForTest.Epoch && block.Flags == 2 &&
                Math.Abs(block.Omega - omegaWanted) < 1e-6 && Math.Abs(omegaWanted - 4.68) < 1e-9 && Math.Abs(block.Damping - 2 * zeta * omegaWanted) < 1e-5 &&block.Gravity == 0 && (block.Axis - Vector3.UnitY).Length() < 1e-6f && block.Limit == 0 && block.Sequence % 2 == 0 && block.Sequence > 0,
                $"Rubber Band: the first tick writes the block with the settings' values (epoch {block.Epoch}, flags {block.Flags} = floor on, 3D off, omega {block.Omega}, damping {block.Damping:0.0000}, gravity {block.Gravity}, axis {block.Axis}, limit {block.Limit})");
            int command = rig.Channel!.View.ReadInt32(4);
            Check(block.Ack == block.Epoch && block.State == 3 && rig.BandIsOn && command == 2 && rig.Translation == Vector3.Zero,
                $"Rubber Band: the driver acks the epoch (ack {block.Ack}), rests at the anchor (state {block.State}) and the app keeps the offset (command {command})");
        }

        // Every setting reaches the block: 3D mode, floor off, Springiness 55, strength 80, resistance 50, gravity 50.
        using (var rig = BandRig(settings: s => s with { RubberBand3D = true, RubberBandFloor = false, RubberBandSpringiness = 55, RubberBandStrength = 80, RubberBandResistance = 50, RubberBandGravity = 50 }))
        {
            BandOn(rig);
            BandTicks(rig, 4);
            var block = BandBlock(rig);
            Check(block.Flags == 1 && Math.Abs(block.Omega - RubberBand.Omega(80)) < 1e-5 && Math.Abs(block.Damping - RubberBand.Damping(55, 80, 50)) < 1e-4 && Math.Abs(block.Gravity - RubberBand.GravityMs2(50)) < 1e-5,
                $"Rubber Band: 3D mode, floor off, Springiness 55, strength 80, resistance 50 and gravity 50 land in the block (flags {block.Flags}, omega {block.Omega}, damping {block.Damping:0.0000}, gravity {block.Gravity:0.000})");
        }

        // No tilt, no level at the start: a moved, turned (yaw only) offset stays exactly as it is, the band arms at once and it is the anchor.
        var turned = Quaternion.CreateFromYawPitchRoll(.3f, 0, 0);
        using (var rig = BandRig(turned, new Vector3(1.2f, .5f, -.7f)))
        {
            BandOn(rig);
            bool levelled = rig.Window.DriverLevellingNow;
            BandTicks(rig, 4);
            bool armedAtOnce = BandBlock(rig).Epoch != 0 && rig.Window.RubberBandNow;
            BandTicks(rig, 116);
            var where = new Vector3(1.2f, .5f, -.7f);
            Check(!levelled && armedAtOnce && !rig.Window.DriverLevellingNow && RotationDegrees(Quaternion.Normalize(rig.Rotation * Quaternion.Inverse(turned))) < 1e-3 && Vector3.Distance(rig.Translation, where) < 1e-5f && rig.BandIsOn &&
                RotationDegrees(Quaternion.Normalize(rig.BandAnchorNow.Rotation * Quaternion.Inverse(turned))) < 1e-3 && Vector3.Distance(rig.BandAnchorNow.Translation, where) < 1e-5f && rig.BandState == 3,
                "Rubber Band: with no tilt nothing levels at the start: the band arms at once and the driver's turn and lift stay and are the anchor");
        }

        // A running Upright turn is replaced by the start: it goes on from where it had got to, upright, and the band anchors there.
        var tilt = Quaternion.CreateFromYawPitchRoll(.3f, .35f, -.2f);
        using (var rig = BandRig(tilt, new Vector3(0, .2f, 0)))
        {
            rig.Window.Act(DashboardAction.WristUpright);
            BandTicks(rig, 4);
            bool running = rig.Window.DriverLevellingNow;
            BandOn(rig);
            float tiltAtSwitch = MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation);
            bool band = rig.Window.DriverLevellingNow && BandBlock(rig).Epoch == 0;
            BandTicks(rig, 150);
            float tiltLeft = MainWindow.TiltAngle(Vector3.UnitY, rig.Rotation);
            Check(running && band && tiltAtSwitch > .05f && !rig.Window.DriverLevellingNow && tiltLeft < .0002f && rig.BandIsOn && BandAtAnchor(rig),
                $"Rubber Band: switching it on replaces a running Upright turn: it goes on from {tiltAtSwitch * 180 / MathF.PI:0.0} degrees to upright ({tiltLeft * 180 / MathF.PI:0.000} left) and the band anchors there (running {running}, band waits {band})");
        }
    }

    /// <summary>
    /// A rig whose band is anchored on a TILTED offset: the band is switched on upright, then the tilt and place are put into the driver model and the band arms again there (the same way the tilted anchor of a tilted Reset Offset comes about;
    /// switching it on with a tilt turns the user upright first).
    /// </summary>
    private static SmoothResetRig BandRigTiltedAnchor(Quaternion tilt, Vector3 where, bool bobbing = false, Func<AppSettings, AppSettings>? settings = null)
    {
        var rig = BandRig(null, null, bobbing, settings);
        BandOn(rig);
        BandTicks(rig, 4);
        rig.PosesRun = false; // no driver pose between the put offset and the new arm: the old anchor must not pull first
        rig.SetOffset(tilt, where);
        rig.Window.RubberBandRearmForTest();
        rig.Tick();
        rig.PosesRun = true;
        BandTicks(rig, 4);
        return rig;
    }

    // Drag, release, return; overshoot; the 3D bit; a tilted anchor; the hold's own values; a new press while the band pulls.
    private static void BandReturnChecks()
    {
        // The hold carries the gimmick's own drag multiplier (8 quarters = 2x), acceleration strength (2 -> 8 steps) and the rotation pivot; brake 100.
        using (var rig = BandRig(settings: s => s with { RubberBandDragSteps = 8, RubberBandAcceleration = 2m }))
        {
            BandOn(rig);
            BandTicks(rig, 4);
            var view = rig.Channel!.View;
            rig.Tick(PadHeld());
            Check(view.ReadInt32(4) == 16 + 1 + 64 * 7 && view.ReadInt32(20) == 8 && view.ReadInt32(168) == 100 && view.ReadInt32(164) == 1 && rig.Window.ReadyTextsForTest().Status == "Rubber Band drag active.",
                $"Rubber Band: the press holds controller 1 with the gimmick's own steps (command {view.ReadInt32(4)}, acceleration steps {view.ReadInt32(20)}, brake {view.ReadInt32(168)}, pivot word {view.ReadInt32(164)})");
            rig.Tick(PadHeld());
            Check(rig.BandState == 1, "Rubber Band: while Action is held the driver's state is held (1)");
            rig.Tick();
            Check(view.ReadInt32(4) == 2 && rig.Window.RubberBandNow, $"Rubber Band: letting go writes command 2 (keep the offset, glide nothing): {view.ReadInt32(4)}");
        }

        // Drag 1 m away at 1 m/s and let go: the hand's speed carries on (it goes on a little), the band overshoots and settles back at the anchor.
        using (var rig = BandRig())
        {
            BandOn(rig);
            BandTicks(rig, 4);
            BandDrag(rig, new Vector3(1, 0, 0), 1);
            float released = rig.Translation.X;
            float maxX = released, minX = released;
            rig.Tick();
            BandSeconds(rig, 12, r => { maxX = MathF.Max(maxX, r.Translation.X); minX = MathF.Min(minX, r.Translation.X); });
            Check(released > .99f && maxX > released + .01f && minX < -.05f && BandAtAnchor(rig) && rig.BandState == 3 && rig.Channel!.View.ReadInt32(4) == 2,
                $"Rubber Band: drag 1 m, let go: the hand's speed carries on (to {maxX:0.000} m), it overshoots ({minX:0.000} m) and rests at the anchor (off by {(rig.Translation - rig.BandAnchorNow.Translation).Length() * 1000:0.00} mm, state {rig.BandState})");
        }

        // From rest the first overshoot is Springiness % of the release distance (30 % of 1 m = 0.30 m, within 3 %).
        foreach (int springiness in new[] { 30, 60 })
        {
            using var rig = BandRig(settings: s => s with { RubberBandSpringiness = springiness });
            BandOn(rig);
            BandTicks(rig, 4);
            BandDrag(rig, new Vector3(1, 0, 0), .5);
            rig.HoldMove(Vector3.Zero, Quaternion.Identity, Vector3.Zero); // the hand stops: no speed at the release
            rig.Tick(PadHeld());
            rig.Tick();
            float start = rig.Translation.X, minX = start;
            BandSeconds(rig, 8, r => minX = MathF.Min(minX, r.Translation.X));
            double overshoot = -minX / start;
            Check(Math.Abs(overshoot - springiness / 100.0) < .03 * springiness / 100.0 + .004, $"Rubber Band: from rest the first overshoot is Springiness {springiness} % of the release distance ({overshoot * 100:0.0} %)");
        }

        // 3D mode: the hold turns the offset too (yaw 40 degrees) and the band brings the rotation back with the position. Off: the hold never rotates.
        foreach (bool threeD in new[] { true, false })
        {
            using var rig = BandRig(settings: s => s with { RubberBand3D = threeD });
            BandOn(rig);
            BandTicks(rig, 4);
            BandDrag(rig, new Vector3(.5f, .1f, 0), 1, yaw: .7f);
            double heldDegrees = RotationDegrees(rig.Rotation);
            rig.Tick();
            BandSeconds(rig, 14);
            Check(threeD ? heldDegrees > 35 : heldDegrees < 1e-4, $"Rubber Band: with 3D mode {(threeD ? "on" : "off")} the hold {(threeD ? "turns" : "never turns")} the offset ({heldDegrees:0.00} degrees)");
            Check(BandAtAnchor(rig, .002f, .1) && rig.BandState == 3, $"Rubber Band: 3D mode {(threeD ? "on" : "off")}: the band brings the offset back to the anchor, position and rotation ({(rig.Translation - rig.BandAnchorNow.Translation).Length() * 1000:0.00} mm)");
        }

        // A tilted, moved anchor is kept: the drag and the return end on the tilted anchor, not on the identity.
        {
            var tilt = Quaternion.CreateFromYawPitchRoll(.25f, .3f, -.15f);
            using var rig = BandRigTiltedAnchor(tilt, new Vector3(2, .3f, -1), settings: s => s with { RubberBand3D = true });
            var anchor = (rig.Translation, rig.Rotation);
            BandDrag(rig, new Vector3(.4f, .2f, -.3f), 1, yaw: -.5f);
            rig.Tick();
            BandSeconds(rig, 14);
            Check(BandAtAnchor(rig, .002f, .1) && (rig.BandAnchorNow.Translation, rig.BandAnchorNow.Rotation) == anchor && RotationDegrees(rig.Rotation) > 10, "Rubber Band: a tilted anchor is kept: the band returns to the tilt and place it was switched on at");
        }

        // A new Action press while the band pulls grabs at once: the hold starts, the band stops pulling, the offset moves only with the hand.
        using (var rig = BandRig())
        {
            BandOn(rig);
            BandTicks(rig, 4);
            BandDrag(rig, new Vector3(1.2f, 0, 0), 1);
            rig.Tick();
            BandTicks(rig, 20);
            float pulling = rig.Translation.X;
            bool returning = rig.BandState == 2 && pulling > .3f;
            rig.Tick(PadHeld());
            rig.Tick(PadHeld());
            float grabbedAt = rig.Translation.X;
            BandTicks(rig, 30, PadHeld());
            Check(returning && rig.Channel!.View.ReadInt32(4) >= 16 && rig.BandState == 1 && Math.Abs(rig.Translation.X - grabbedAt) < 1e-6f,
                $"Rubber Band: a press while the band pulls ({pulling:0.00} m left) grabs at once: held state {rig.BandState}, the offset stays put while the hand is still ({Math.Abs(rig.Translation.X - grabbedAt) * 1000:0.000} mm)");
            rig.Tick();
            BandSeconds(rig, 14);
            Check(BandAtAnchor(rig), "Rubber Band: let go again, it returns to the anchor");
        }
    }

    // Gravity (the sag), the floor (never below, no bounce, rest on it), a drag into the floor (the head stays on it), and the limit captured once per arm.
    private static void BandFloorChecks()
    {
        // Gravity 50 % with the floor off: the band rests at the sag g / omega^2 below the anchor.
        using (var rig = BandRig(settings: s => s with { RubberBandGravity = 50, RubberBandFloor = false }))
        {
            BandOn(rig);
            BandSeconds(rig, 10);
            double sag = RubberBand.GravityMs2(50) / (RubberBand.Omega(BandTestStrength) * RubberBand.Omega(BandTestStrength));
            Check(Math.Abs(rig.HeadHeight(Vector3.UnitY) + sag) < .002 && rig.BandState == 3, $"Rubber Band: gravity sags the rest {sag * 100:0.0} cm below the anchor (floor off): {rig.HeadHeight(Vector3.UnitY) * 100:0.00} cm, state {rig.BandState}");
        }
        // The same with the floor on: the anchor is the floor, the head rests on it.
        using (var rig = BandRig(settings: s => s with { RubberBandGravity = 100, RubberBandFloor = true }))
        {
            BandOn(rig);
            BandSeconds(rig, 10);
            Check(Math.Abs(rig.HeadHeight(Vector3.UnitY)) < .002 && rig.BandState == 3 && rig.BandFloorArmedNow, $"Rubber Band: with the floor on the anchor is the floor: the head rests on it ({rig.HeadHeight(Vector3.UnitY) * 1000:0.00} mm)");

            // Drag 0.6 m up, let go with gravity: it falls onto the floor, never goes below it, never bounces (after the first touch the height never rises) and rests on it.
            BandDrag(rig, new Vector3(0, .6f, 0), .5);
            rig.Tick();
            float lowest = 0, rise = 0;
            bool touched = false;
            float before = rig.HeadHeight(Vector3.UnitY), lastHeight = before;
            BandSeconds(rig, 14, r =>
            {
                float h = r.HeadHeight(Vector3.UnitY);
                lowest = MathF.Min(lowest, h);
                if (touched) rise = MathF.Max(rise, h - lastHeight);
                if (h <= 1e-4f) touched = true;
                lastHeight = h;
            });
            Check(before > .55f && lowest >= -1e-4f && touched && rise < 1e-4f && Math.Abs(rig.HeadHeight(Vector3.UnitY)) < .002 && rig.BandState == 3,
                $"Rubber Band: from 0.6 m ({before:0.00}) with gravity it falls onto the floor, never below it (lowest {lowest * 1000:0.000} mm), never up again after the first touch (largest rise {rise * 1000:0.000} mm), and rests on it ({rig.HeadHeight(Vector3.UnitY) * 1000:0.00} mm, state {rig.BandState})");

            // A drag down into the floor: the head stays on it all the way (no drag through the floor, no snap up either), and the way back up moves at once.
            float lowestDrag = 0;
            BandDrag(rig, new Vector3(0, -.3f, 0), .5, each: r => lowestDrag = MathF.Min(lowestDrag, r.HeadHeight(Vector3.UnitY)));
            float onFloor = rig.HeadHeight(Vector3.UnitY);
            float step = 0, previous = onFloor;
            BandSeconds(rig, 3, r =>
            {
                float h = r.HeadHeight(Vector3.UnitY);
                step = MathF.Max(step, MathF.Abs(h - previous));
                previous = h;
            });
            Check(lowestDrag >= -1e-4f && Math.Abs(onFloor) < 1e-3f && step < .05f && Math.Abs(rig.HeadHeight(Vector3.UnitY)) < .002 && rig.BandState == 3,
                $"Rubber Band: a drag 0.3 m down into the floor keeps the head on it (lowest {lowestDrag * 1000:0.000} mm, {onFloor * 1000:0.00} mm at the release), no step (largest tick step {step * 1000:0.0} mm), and it rests on the floor");
            BandDrag(rig, new Vector3(0, .3f, 0), .5);
            Check(rig.HeadHeight(Vector3.UnitY) > .25f, $"Rubber Band: dragging back up from the floor moves at once ({rig.HeadHeight(Vector3.UnitY):0.000} m)");
            rig.Tick();
            BandSeconds(rig, 14);
        }

        // The floor limit is captured once per arm: the Idle Bob moves the calibration layer (Offset.Y), the block's limit stays.
        using (var rig = BandRig(bobbing: true, settings: s => s with { RubberBandGravity = 100 }))
        {
            BandOn(rig);
            BandTicks(rig, 4);
            float armedLimit = BandBlock(rig).Limit;
            float lowestY = 0, highestY = 0;
            bool limitStays = true;
            BandSeconds(rig, 12, r =>
            {
                lowestY = MathF.Min(lowestY, r.Space.Offset.Y);
                highestY = MathF.Max(highestY, r.Space.Offset.Y);
                limitStays &= BandBlock(r).Limit == armedLimit;
            });
            Check(armedLimit == 0 && highestY - lowestY > .005f && limitStays && BandBlock(rig).Epoch == rig.Window.RubberBandArmForTest.Epoch,
                $"Rubber Band: the floor limit stays {armedLimit} while the Idle Bob moves the calibration layer by {(highestY - lowestY) * 1000:0.0} mm");
        }

        // A Reset offset: the raised floor and the calibration's lift both go into the limit (raise - Offset.Y), captured at the start and again at a Reset.
        using (var rig = BandRig())
        {
            ResetOffsetPick(rig, 1, 150);
            rig.Window.Act(DashboardAction.Reset); // Reset to 1.5 m: the calibration is lifted by 1.5 and the floor rests at 1.5
            rig.Space.Drag(rig.Space.CurrentCalibration(), new Vector3(0, .3f, 0)); // then Space Drag lifted it another 0.3 m
            BandOn(rig);
            BandTicks(rig, 4);
            var started = BandBlock(rig);
            Check(Math.Abs(started.Limit - (1.5f - rig.Space.Offset.Y)) < 1e-5 && Math.Abs(started.Limit + .3f) < 1e-5, $"Rubber Band: with a Reset offset of 150 cm and 30 cm of lift on top the limit is raise - lift = {started.Limit:0.000} m");
            rig.Window.Act(DashboardAction.Reset);
            BandTicks(rig, 6);
            var after = BandBlock(rig);
            Check(after.Epoch != started.Epoch && Math.Abs(after.Limit) < 1e-5 && after.Ack == after.Epoch,
                $"Rubber Band: a Reset re-arms with a new epoch ({started.Epoch} -> {after.Epoch}) and the limit of that Reset's raise ({after.Limit:0.000})");
        }
    }

    // The start: a glide left running is stopped by turning it on (SetGimmick's CancelAction); a glide started later is taken over by the next tick; Action ignored while the arm waits; Action refused with no driver.
    private static void BandStartChecks()
    {
        using (var rig = BandRig())
        {
            rig.StartGlide(new Vector3(1, 0, 0), Vector3.Zero, Vector3.Zero, 50, 50); // a glide the stop of a drag left running
            BandTicks(rig, 2);
            BandOn(rig); // the real path: SetGimmick stops the glide before the start hook
            int command = rig.Channel!.View.ReadInt32(4);
            var at = rig.Translation;
            BandTicks(rig, 20);
            Check((command == 2 || command == 3) && rig.Window.RubberBandArmForTest.Epoch != 0 && (rig.Translation - at).Length() < 1e-4f,
                $"Rubber Band: turning it on stops a glide left running (command {command}), the offset no longer moves and it arms");
        }
        using (var rig = BandRig())
        {
            BandOn(rig);
            BandTicks(rig, 4);
            rig.Channel!.View.Write(4, -51); // a glide started after the start: every tick takes it over
            rig.Tick();
            Check(rig.Channel.View.ReadInt32(4) == 2, "Rubber Band: a glide command is replaced by command 2 on the next tick");
        }

        // Still arming (a flip gimmick is turning back): Action does nothing and no block is written; then it arms with a fresh epoch and works.
        using (var rig = BandRig())
        {
            rig.Window.SetSpidermanReturningForTest(true);
            BandOn(rig);
            BandTicks(rig, 6);
            rig.Tick(PadHeld());
            BandTicks(rig, 4, PadHeld());
            Check(!rig.Window.RubberBandNow && BandBlock(rig).Epoch == 0 && rig.Channel!.View.ReadInt32(4) < 16 && !rig.Window.ReadyTextsForTest().Status.Contains("Rubber Band drag"),
                "Rubber Band: while a flip gimmick still turns back it is not running: no block is written and Action does nothing");
            rig.Tick();
            rig.Window.SetSpidermanReturningForTest(false);
            BandTicks(rig, 4);
            var armed = BandBlock(rig);
            rig.Tick(PadHeld());
            rig.Tick(PadHeld());
            Check(rig.Window.RubberBandNow && armed.Epoch != 0 && armed.Ack == armed.Epoch && rig.Channel!.View.ReadInt32(4) >= 16, "Rubber Band: once the flip gimmick is done it arms (epoch, ack) and Action drags");
        }

        // The driver goes away while it is on: no band block, never an app-side drag; the app's own Space Drag is never reached.
        using (var rig = BandRig())
        {
            BandOn(rig);
            BandTicks(rig, 4);
            int shown = rig.Shown;
            rig.Window.AssumeDriverReady(false);
            bool threw = false;
            try { rig.Tick(PadHeld()); BandTicks(rig, 6, PadHeld()); }
            catch (NullReferenceException) { threw = true; } // the app's own UpdateDrag needs SteamVR: reaching it would throw here
            Check(!threw && rig.Window.ReadyTextsForTest().Status == "Rubber Band needs the SteamVR driver." && rig.Channel!.View.ReadInt32(4) < 16 && rig.Shown == shown && rig.Window.RubberBandSwitchedOn,
                "Rubber Band: with the driver not ready Action never starts the app's own drag (the text says why, no preview, no hold)");
            rig.Tick();
            rig.Window.AssumeDriverReady(true);
            BandTicks(rig, 6);
            rig.Tick(PadHeld());
            rig.Tick(PadHeld());
            Check(rig.Channel!.View.ReadInt32(4) >= 16, "Rubber Band: the driver ready again, Action holds again");
        }
    }
}
