// Program: self-test checks for Australian mode, stick invert and the flipped space.
using System.Numerics;

internal static partial class Program
{
    private static void AustralianChecks(MainWindow ui)
    {
        // Australian mode: the SteamVR driver turns the tracked space 180 degrees about the direction the user faces, the real floor becomes the ceiling plane.
        {
            static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < .001f;
            var turnedOrigin = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f)), Vector3.UnitY,
                Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f)), new Vector3(.3f, 0, -.2f));
            Vector3 Standing(Vector3 tracking) => turnedOrigin.Unrotate(tracking - turnedOrigin.Position);
            Vector3 standingHead = new(1.2f, 1.7f, -.7f);
            const float heading = .6f, ceiling = 2.5f;
            var flip = SpaceFlip.Australian(turnedOrigin, standingHead, heading);
            Vector3 facing = new(-MathF.Sin(heading), 0, -MathF.Cos(heading)), side = new(MathF.Cos(heading), 0, -MathF.Sin(heading));
            Check(Near(Standing(flip.Apply(turnedOrigin.Transform(standingHead))), standingHead) &&
                Near(turnedOrigin.Unrotate(flip.Rotate(turnedOrigin.Rotate(Vector3.UnitY))), -Vector3.UnitY),
                "Flipped 180 degrees about the head: the head stays exactly where it is in the world, its up vector (and the floor normal) pointing down");
            Check(Near(turnedOrigin.Unrotate(flip.Rotate(turnedOrigin.Rotate(facing))), facing) && Near(turnedOrigin.Unrotate(flip.Rotate(turnedOrigin.Rotate(side))), -side),
                "The flip is about the direction the user faces: they keep facing the same way and left and right swap");
            Check(Near(Standing(flip.Apply(turnedOrigin.Transform(standingHead + new Vector3(0, -1.7f, 0)))), standingHead + new Vector3(0, 1.7f, 0)) &&
                Near(Standing(flip.Apply(turnedOrigin.Transform(standingHead + facing))), standingHead + facing),
                "The real floor 1.7 m below the head rolls to 1.7 m above it, and a point straight ahead of the head stays on the axis");
            var half = SpaceFlip.Australian(turnedOrigin, standingHead, heading, MathF.PI / 2);
            Check(MathF.Abs(turnedOrigin.Unrotate(half.Rotate(turnedOrigin.Rotate(Vector3.UnitY))).Y) < .001f &&
                SpaceFlip.Australian(turnedOrigin, standingHead, heading, 0).Translation.Length() < .001f && SpaceFlip.None.IsNone,
                "Half way the head is on its side and a turn of 0 degrees changes nothing");

            // The flip block of the driver's shared memory: written and read back, an older driver (no version word) refuses it.
            string channel = @"Local\OVRSpaceControl.Poses.test" + Guid.NewGuid().ToString("N");
            using var shared = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(channel, 412);
            using var sharedView = shared.CreateViewAccessor(0, 412);
            void Stand(int version)
            {
                sharedView.Write(0, 1234);
                sharedView.Write(12, Environment.TickCount);
                sharedView.Write(376, version);
            }
            Stand(1);
            using var fakeDriver = new RotationDriver(channel);
            fakeDriver.Poll();
            bool supports = fakeDriver.SupportsFlip && sharedView.ReadInt32(380) == 2 && fakeDriver.ReadFlip().IsNone;
            fakeDriver.SetFlip(flip);
            bool carried = sharedView.ReadInt32(380) == 4 && sharedView.ReadSingle(384) == flip.Translation.X && sharedView.ReadSingle(388) == flip.Translation.Y &&
                sharedView.ReadSingle(392) == flip.Translation.Z && sharedView.ReadSingle(396) == flip.Rotation.X && sharedView.ReadSingle(400) == flip.Rotation.Y &&
                sharedView.ReadSingle(404) == flip.Rotation.Z && sharedView.ReadSingle(408) == flip.Rotation.W && fakeDriver.ReadFlip() == flip;
            fakeDriver.SetFlip(SpaceFlip.None);
            Check(supports && carried && fakeDriver.ReadFlip().IsNone && MathF.Abs(flip.Rotation.W) < .001f,
                "The driver's flip block carries the 180 degree turn (translation, then the rotation x, y, z, w) and turning back writes identity");
            string oldChannel = @"Local\OVRSpaceControl.Poses.test" + Guid.NewGuid().ToString("N");
            using var oldShared = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(oldChannel, 412);
            using var oldView = oldShared.CreateViewAccessor(0, 412);
            oldView.Write(0, 1234);
            oldView.Write(12, Environment.TickCount);
            using var oldDriver = new RotationDriver(oldChannel);
            oldDriver.Poll();
            oldDriver.SetFlip(flip);
            Check(oldDriver.Connected && !oldDriver.SupportsFlip && oldView.ReadInt32(380) == 0 && oldView.ReadSingle(384) == 0,
                "A driver from before the flip block is detected and never written to");
            string stickChannel = @"Local\OVRSpaceControl.Poses.test" + Guid.NewGuid().ToString("N");
            using var stickShared = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(stickChannel, 420);
            using var stickView = stickShared.CreateViewAccessor(0, 420);
            stickView.Write(0, 1234);
            stickView.Write(12, Environment.TickCount);
            stickView.Write(376, 2);
            stickView.Write(412, 1); // a stale wish left behind by a crashed app
            stickView.Write(416, 4); // the driver has seen four thumbstick axes
            using var stickDriver = new RotationDriver(stickChannel);
            stickDriver.Poll();
            bool stickFresh = stickDriver.SupportsStickInvert && stickView.ReadInt32(412) == 0 && !stickDriver.StickInverted && stickDriver.StickHandles == 4;
            stickDriver.SetStickInvert(MainWindow.StickInvertFor(true, false));
            bool stickWaits = stickView.ReadInt32(412) == 0;
            stickDriver.SetStickInvert(MainWindow.StickInvertFor(true, true));
            bool stickOn = stickView.ReadInt32(412) == 1 && stickDriver.StickInverted;
            stickDriver.SetStickInvert(MainWindow.StickInvertFor(false, true));
            Check(stickFresh && stickWaits && stickOn && stickView.ReadInt32(412) == 0 && !stickDriver.StickInverted && !oldDriver.SupportsStickInvert,
                "The driver's stick block is cleared on connecting and written only while the toggle is on and the world is past halfway; a driver without it is never written to");

            // Instant flip: the head stays put, gravity waits one second after each toggle, the ceiling stepper moves the surface live.
            var flipper = new AustralianFlipper();
            (Matrix34 Origin, Vector3 Head, float Heading, float Offset)? startedAt = (turnedOrigin, standingHead, heading, .3f);
            long clock = 1000;
            SpaceFlip? written = null;
            bool idleFirst = !flipper.Step(false, 250, clock, () => startedAt, out written) && !flipper.Active && written is null && !flipper.DelayPending;
            bool began = flipper.Step(true, 250, clock, () => startedAt, out written) && flipper.Active && written is { } turnedOn && MathF.Abs(turnedOn.Rotation.W) < .001f &&
                Near(Standing(turnedOn.Apply(turnedOrigin.Transform(standingHead))), standingHead) && MathF.Abs(flipper.RestOffset - (ceiling - 2 * (1.7f - .3f))) < .001f;
            Check(idleFirst && began, "Turning Australian mode on flips at once (no easing): the head stays where it was and the rest height puts the real floor at the ceiling plane");
            bool floating = flipper.GravityDelayed(clock + 500) && !flipper.DelayEnded(clock + 500) && flipper.GravityDelayed(clock + 999);
            bool dragStillFree = !flipper.Step(true, 250, clock + 500, () => startedAt, out _);
            bool falls = !flipper.GravityDelayed(clock + 1000) && flipper.DelayEnded(clock + 1000) && !flipper.DelayEnded(clock + 1001) && !flipper.DelayPending;
            Check(floating && dragStillFree && falls, "No gravity for the first second after turning on, then gravity starts exactly once");
            clock += 2000;
            bool quiet = !flipper.Step(true, 250, clock, () => startedAt, out _) && !flipper.CeilingMoved;
            bool followed = !flipper.Step(true, 300, clock + 100, () => startedAt, out _) && flipper.CeilingMoved && MathF.Abs(flipper.RestOffset - (3f - 2 * (1.7f - .3f))) < .001f &&
                !flipper.GravityDelayed(clock + 100);
            Check(quiet && followed, "Settled it reports nothing, and changing the ceiling moves the rest height (the surface) live without a new delay");
            clock += 3000;
            bool cleared = flipper.Step(false, 300, clock, () => startedAt, out written) && written is null && !flipper.Active && flipper.GravityDelayed(clock + 500) &&
                flipper.DelayEnded(clock + 1000);
            Check(cleared && !flipper.Step(false, 300, clock + 2000, () => startedAt, out _) && !flipper.DelayPending,
                "Turning off flips back at once, waits the same second before gravity brings the user down, and then costs nothing");

            // Eased flip: the head stays put the whole time, 180 degrees exactly at the flip time, gravity from the press (never before the roll ends).
            static float Degrees(SpaceFlip? turn) => turn is { } t ? 2 * MathF.Acos(Math.Clamp(MathF.Abs(t.Rotation.W), 0, 1)) * 180f / MathF.PI : 0;
            var easedFlipper = new AustralianFlipper();
            long easedAt = 50_000;
            bool easedStart = easedFlipper.Step(true, 250, easedAt, () => startedAt, out var easedFlip, 1000, 500) && easedFlipper.Active && easedFlipper.Turning && Degrees(easedFlip) < .01f;
            bool headStays = true, rising = true;
            float lastDegrees = 0;
            for (int ms = 0; ms <= 1000; ms += 50)
            {
                easedFlipper.Step(true, 250, easedAt + ms, () => startedAt, out easedFlip, 1000, 500);
                headStays &= easedFlip is { } arRolling && Near(Standing(arRolling.Apply(turnedOrigin.Transform(standingHead))), standingHead);
                float deg = Degrees(easedFlip);
                rising &= deg >= lastDegrees - .01f;
                lastDegrees = deg;
                if (ms == 250) rising &= deg < 45f;
                if (ms == 500) rising &= MathF.Abs(deg - 90f) < .5f;
            }
            bool rollDone = MathF.Abs(lastDegrees - 180f) < .01f && !easedFlipper.Turning && easedFlipper.Active && !easedFlipper.Step(true, 250, easedAt + 1500, () => startedAt, out _, 1000, 500);
            Check(easedStart && headStays && rising && rollDone,
                "With a flip time the roll eases in and out about the head (the head never moves, 90 degrees half way) and is exactly 180 degrees at the flip time");
            // Invert left/right: the thumbstick left/right axes are swapped (by the driver) only once the world is at least 90 degrees over, both ways.
            var halfFlipper = new AustralianFlipper();
            long halfAt = 120_000;
            halfFlipper.Step(true, 250, halfAt, () => startedAt, out _, 1000, 0);
            bool halfOn = !halfFlipper.PastHalfway;
            halfFlipper.Step(true, 250, halfAt + 400, () => startedAt, out _, 1000, 0);
            halfOn &= !halfFlipper.PastHalfway;
            halfFlipper.Step(true, 250, halfAt + 600, () => startedAt, out _, 1000, 0);
            halfOn &= halfFlipper.PastHalfway;
            halfFlipper.Step(true, 250, halfAt + 1200, () => startedAt, out _, 1000, 0);
            halfFlipper.Step(false, 250, halfAt + 2000, () => startedAt, out _, 1000, 0, standingHead);
            bool halfOff = halfFlipper.PastHalfway;
            halfFlipper.Step(false, 250, halfAt + 2600, () => startedAt, out _, 1000, 0, standingHead);
            halfOff &= !halfFlipper.PastHalfway;
            halfFlipper.Step(false, 250, halfAt + 3100, () => startedAt, out _, 1000, 0, standingHead);
            Check(halfOn && halfOff && !halfFlipper.PastHalfway && MainWindow.StickInvertFor(true, true) && !MainWindow.StickInvertFor(true, false) &&
                !MainWindow.StickInvertFor(false, true) && !MainWindow.StickInvertFor(false, false),
                "The thumbstick inversion is wanted only with the toggle on and the world at least 90 degrees over (not in the first or last half of the roll, not with the toggle or Australian mode off)");
            var delayedFlipper = new AustralianFlipper();
            long delayedAt = 80_000;
            delayedFlipper.Step(true, 250, delayedAt, () => startedAt, out _, 1000, 500);
            bool waitsForRoll = delayedFlipper.GravityDelayed(delayedAt + 999) && !delayedFlipper.GravityDelayed(delayedAt + 1000) && delayedFlipper.DelayEnded(delayedAt + 1000);
            var longDelay = new AustralianFlipper();
            longDelay.Step(true, 250, delayedAt, () => startedAt, out _, 1000, 3000);
            bool waitsForDelay = longDelay.GravityDelayed(delayedAt + 2999) && !longDelay.GravityDelayed(delayedAt + 3000) && !longDelay.DelayEnded(delayedAt + 2999) && longDelay.DelayEnded(delayedAt + 3000);
            var noDelay = new AustralianFlipper();
            noDelay.Step(true, 250, delayedAt, () => startedAt, out _, 0, 0);
            Check(waitsForRoll && waitsForDelay && !noDelay.GravityDelayed(delayedAt) && noDelay.DelayEnded(delayedAt),
                "The gravity delay counts from the button press and gravity never starts before the roll is done (0 = at once)");
            // Turning off with a flip time: rolls back about the head seen at the press, then the play space moves exactly as the instant turn-off does.
            Vector3 offRaw = turnedOrigin.Transform(standingHead + new Vector3(.2f, -.1f, .15f));
            Vector3 offSeen = flip.Apply(offRaw);
            bool offStays = true;
            SpaceFlip? offFlip = null;
            easedAt += 10_000;
            easedFlipper.Step(false, 250, easedAt, () => startedAt, out offFlip, 800, 300, offSeen);
            for (int ms = 0; ms <= 800; ms += 40)
            {
                easedFlipper.Step(false, 250, easedAt + ms, () => startedAt, out offFlip, 800, 300, offSeen);
                if (ms < 800) offStays &= offFlip is { } arBack && Near(arBack.Apply(offRaw), offSeen);
            }
            bool offEnds = offFlip is null && !easedFlipper.Active && easedFlipper.EndedFlip is { } arEnded && Near(arEnded.Apply(offRaw), offSeen) &&
                Near(arEnded.HeadShift(turnedOrigin, offSeen), flip.HeadShift(turnedOrigin, offSeen)) && easedFlipper.GravityDelayed(easedAt + 799) && !easedFlipper.GravityDelayed(easedAt + 800);
            Check(offStays && offEnds, "Turning off with a flip time rolls back with the head fixed and ends upright, moving the play space the same as the instant turn-off");

            // Gravity: Australian mode uses its own percentage even when Space Drag's gravity is 0, and the user falls to the ceiling surface and stands on it.
            bool ownGravity = MainWindow.PullPercent(true, 100, 0) == 100 && MainWindow.PullPercent(false, 100, 0) == 0 && MainWindow.PullPercent(true, 0, 80) == 0;
            bool Lands(float startOffset, float rest, int pull, out float finalOffset, bool bounceFloor = false)
            {
                float offset = startOffset, speed = 0, drag = 0;
                for (int i = 0; i < 1200; i++)
                {
                    float delta = 0;
                    MainWindow.Fall(-1, -9.80665f * pull / 100f, .016f, ref delta, ref speed);
                    drag = MainWindow.SettleOnSurface(-1, pull, false, bounceFloor, .016f, offset, rest, ref delta, ref speed, drag);
                    offset += delta;
                    if (offset > rest + .0001f && startOffset < rest) { finalOffset = offset; return false; }
                }
                finalOffset = offset;
                return MathF.Abs(offset - rest) < .0001f && speed == 0;
            }
            bool fallsFromAbove = Lands(.3f, 1.2f, MainWindow.PullPercent(true, 100, 0), out _) && Lands(.3f, 1.2f, 20, out _);
            bool risesFromBelow = Lands(2f, 1.2f, MainWindow.PullPercent(true, 100, 0), out _);
            bool noGravityNoFall = !Lands(.3f, 1.2f, MainWindow.PullPercent(true, 0, 100), out float heldAt) && MathF.Abs(heldAt - .3f) < .0001f;
            Check(ownGravity && fallsFromAbove && risesFromBelow && noGravityNoFall,
                "Australian gravity replaces Space Drag's (it still works with Space Drag gravity 0, and Off means no fall), the user lands exactly on the ceiling surface and stays there with floor bounce off");

            // Turning off mirrors turning on: after the delay Australian's gravity (Space Drag's is 0 here) pulls the user down to the real floor (offset 0) and they land.
            bool ReturnLands(float startOffset, int pull, out float fallSeconds)
            {
                float offset = startOffset, speed = 0;
                fallSeconds = 0;
                for (int i = 0; i < 2000; i++)
                {
                    float delta = 0;
                    MainWindow.Fall(1, -9.80665f * pull / 100f, .016f, ref delta, ref speed);
                    MainWindow.SettleOnSurface(1, pull, false, false, .016f, offset, 0, ref delta, ref speed, 0);
                    offset += delta;
                    fallSeconds += .016f;
                    if (offset <= .001f) return MathF.Abs(offset) < .0001f && speed == 0 && offset >= -.0001f;
                }
                return false;
            }
            var returnFlipper = new AustralianFlipper();
            long returnAt = 50_000;
            returnFlipper.Step(true, 300, returnAt - 10_000, () => (turnedOrigin, standingHead, heading, 0f), out _);
            returnFlipper.Step(false, 300, returnAt, () => null, out var returnFlip, 0, 1000, standingHead);
            bool returnDelay = returnFlip is null && !returnFlipper.Active && returnFlipper.GravityDelayed(returnAt + 999) && !returnFlipper.GravityDelayed(returnAt + 1000);
            bool returnFalls = ReturnLands(.9f, 100, out float fallTime) && fallTime is > .3f and < .6f && ReturnLands(.9f, 20, out float slowTime) && slowTime > fallTime && !ReturnLands(.9f, 0, out _);
            Check(returnDelay && returnFalls,
                "Turning off waits for the gravity delay, then Australian's gravity (even with Space Drag gravity 0) brings the user down to the real floor where they stop; gravity 0 means no fall");

            // Turning off keeps the head in the world: the play space moves by what undoes the turn at the head.
            var upright0 = new CalibrationSnapshot(turnedOrigin, [new Vector3(1, 0, -1), new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1)]);
            Vector3 realHead = turnedOrigin.Transform(standingHead + new Vector3(.2f, -.1f, .15f)); // the user has moved since the flip started
            Vector3 seenHead = flip.Apply(realHead);
            var afterOff = upright0.Shift(flip.HeadShift(turnedOrigin, seenHead), true);
            Check(Near(afterOff.Origin.Unrotate(realHead - afterOff.Origin.Position), turnedOrigin.Unrotate(seenHead - turnedOrigin.Position)),
                "Turning off moves the play space so the head is exactly where it was in the world just before");

            // The boundary SteamVR is given follows the flip; the calibration origin is untouched (poses are turned by the driver).
            var upright = new CalibrationSnapshot(Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Zero),
                [new Vector3(1, 0, -1), new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1)]);
            var shown = new List<CalibrationSnapshot>();
            var flippedSpace = new PlaySpace(() => upright, shown.Add, () => { });
            var standingFlip = SpaceFlip.Australian(upright.Origin, standingHead, heading);
            flippedSpace.SetFlip(standingFlip);
            var flippedWorld = shown[^1];
            Check(flippedSpace.Flip == standingFlip && flippedWorld.Origin.Matches(upright.Origin) && flippedWorld.Corners.All(corner => MathF.Abs(corner.Y - 2 * standingHead.Y) < .001f) &&
                Enumerable.Range(0, 4).All(i => Near(flippedWorld.Corners[i], standingFlip.Apply(upright.Corners[i]))),
                "With the space flipped the boundary rolls around the head and the play space origin is untouched");
            flippedSpace.Jump(new Vector3(.5f, 0, -.25f));
            Check(shown[^1].Corners.All(corner => MathF.Abs(corner.Y - 2 * standingHead.Y) < .001f) && !shown[^1].Origin.Matches(upright.Origin),
                "A drag while flipped moves the play space as usual and keeps showing the rolled boundary");
            flippedSpace.SetFlip(null);
            Check(flippedSpace.Flip is null && shown[^1].Corners.All(corner => MathF.Abs(corner.Y) < .001f) && shown[^1].Matches(flippedSpace.CurrentCalibration()),
                "Turning the flip off puts the boundary back on the floor");
        }
    }

    /// <summary>The rules for every gimmick: one registry, wrist-only on/off, everything else ignored while one is on, everything back when it is off.</summary>
    private static void GimmickRuleChecks()
    {
        // One registry feeds the Gimmicks list, the wrist editor catalog and the wrist toggles; Australian keeps its saved wrist key.
        var catalog = WristLayout.Catalog(null);
        bool registry = Gimmicks.All.Length > 0 && Gimmicks.All.Length <= DashboardPanel.MaxGimmicks &&
            Gimmicks.All.All(gimmick => catalog.Any(entry => entry.Toggle == gimmick.Toggle && entry.Label == gimmick.WristLabel) &&
                WristLayout.Palette([], null).Any(entry => entry.Toggle == gimmick.Toggle) && WristMenu.Toggles.Any(toggle => toggle.Toggle == gimmick.Toggle)) &&
            WristEntry.ForToggle(Array.FindIndex(WristMenu.Toggles, toggle => toggle.Toggle == WristToggle.Australian)).Key == "toggle:Australian" && Gimmicks.All[0].Toggle == WristToggle.Australian;
        Check(registry, "Every gimmick of the registry is in the wrist editor list, and Australian keeps its wrist key");

        using var window = new MainWindow(connectOnShow: false);
        window.AssumeDriverReady(true);
        // Non-default Space Drag settings and toggles, then another mode is selected.
        window.SelectMode(TeleportMode.SpaceDrag);
        foreach (var action in new[] { DashboardAction.Bounce, DashboardAction.CeilingToggle, DashboardAction.IdleHoverBobbing, DashboardAction.DragRotate, DashboardAction.DragHeightLock,
            DashboardAction.MultiplierUp, DashboardAction.MultiplierUp, DashboardAction.StrengthUp, DashboardAction.ResistanceDown, DashboardAction.GravityUp, DashboardAction.ShowDragGrids })
            window.Act(action);
        window.SelectMode(TeleportMode.Flight);
        window.SetWristGrid(4, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:Australian", "toggle:FloorBounce"]);
        var before = window.SettingsNow;
        var australian = window.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Australian);
        bool configured = before.SpaceDragFloorBounce && before.SpaceDragCeilingBounce && before.IdleBobbing == true && before.SpaceDragRotate && before.SpaceDragLockHeight &&
            before.SpaceDrag.Multiplier > DragControls.Default.Multiplier && before.SpaceDragResistance < AppSettings.FreshDefaults.SpaceDragResistance && !window.IsGimmickOn;

        window.ActivateWrist(australian);
        var on = window.SettingsNow;
        bool overridden = window.IsGimmickOn && window.DragNow == DragControls.Default && window.BrakeNow == AppSettings.DefaultBrakeStrength && window.SpaceDragResistanceNow == AppSettings.FreshDefaults.SpaceDragResistance &&
            window.BobbingNow && !window.SpaceDragLockHeightNow && !window.SpaceDragRotateNow && !window.SpaceDragFloorBounceNow && !window.SpaceDragCeilingBounceNow &&
            !window.KeepSpaceDragActiveNow && !window.WallsBlock && !window.ShowDragGridsNow && !window.PlacingWallsNow;
        Check(configured && overridden, "While a gimmick is on, Space Drag's drag feel is the fresh install's and bounces, height lock, rotate, keep active, walls and grids are off (idle bobbing is global and stays on)");
        Check(on == before with { AustralianMode = true } && on.Mode == TeleportMode.Flight,
            "Turning a gimmick on changes no saved setting (only the Australian flag), and the previous mode is still the saved mode");

        // Wrist feature toggles are unavailable and do nothing; the gimmick's own button still works; the panel shows its page.
        var toggles = window.WristToggles();
        window.Act(DashboardAction.WristFloorBounceAll);
        window.Act(DashboardAction.WristCeilingBounceAll);
        window.Act(DashboardAction.DragWalls);
        window.Act(DashboardAction.ShowDragGrids);
        bool unavailable = WristMenu.Toggles.Where(toggle => !Gimmicks.IsGimmickToggle(toggle.Toggle) && toggle.Toggle is not (WristToggle.Boundaries or WristToggle.IdleBobbing)).All(toggle => toggles.IsUnavailable(toggle.Toggle)) && !toggles.IsUnavailable(WristToggle.Australian) &&
            window.SettingsNow == on && !WristMenu.Render(null, window.WristLayoutNow, null, true, toggles).SequenceEqual(WristMenu.Render(null, window.WristLayoutNow, null, true, toggles with { UnavailableMask = 0 }));
        var rest = window.PanelStateNow;
        bool page = rest is { GimmicksOpen: true, Gimmick: 0, AustralianMode: true, SettingsOpen: false };
        window.Act(DashboardAction.Settings);
        bool settingsWins = window.PanelStateNow.SettingsOpen;
        window.Act(DashboardAction.Settings);
        Check(unavailable && page && settingsWins && window.PanelStateNow.GimmicksOpen, "Wrist feature toggles are greyed and do nothing while a gimmick is on; the panel shows its page at rest and Settings still opens");

        // Off: everything is exactly as before (mode, every setting and toggle).
        window.ActivateWrist(australian);
        var restored = window.SettingsNow;
        bool back = !window.IsGimmickOn && restored == before && window.PanelStateNow.Mode == TeleportMode.Flight && !window.PanelStateNow.GimmicksOpen && window.DragNow == window.SettingsNow.SpaceDrag &&
            window.SpaceDragFloorBounceNow && window.SpaceDragRotateNow && window.WristToggles().UnavailableMask == 0;
        Check(back, "Turning a gimmick off brings back the previous mode and every setting and toggle exactly as before");

        // A mode choice ends it and switches to that mode; the Gimmicks page cannot turn it on.
        window.ActivateWrist(australian);
        window.SelectMode(TeleportMode.Circle);
        Check(!window.IsGimmickOn && window.PanelStateNow.Mode == TeleportMode.Circle && window.SettingsNow == before with { Mode = TeleportMode.Circle },
            "Picking a mode ends the gimmick and switches to that mode without changing any setting");

        // Greyed wrist buttons get no hover highlight and no click; Idle Bobbing and the gimmick's own button stay usable.
        using var grey = new MainWindow(connectOnShow: false);
        grey.AssumeDriverReady(true);
        grey.SetWristGrid(4, 2, ["SpaceDrag", "toggle:Australian", "toggle:FloorBounce", "toggle:IdleBobbing"]);
        int Slot(WristToggle toggle) => grey.WristLayoutNow.Entries.ToList().FindIndex(entry => entry.Toggle == toggle);
        var greyAustralian = grey.WristLayoutNow.Entries[Slot(WristToggle.Australian)];
        int floorSlot = Slot(WristToggle.FloorBounce), idleSlot = Slot(WristToggle.IdleBobbing), gimmickSlot = Slot(WristToggle.Australian);
        bool freeBefore = grey.WristHoverable(floorSlot, grey.WristToggles()) == floorSlot;
        grey.ActivateWrist(greyAustralian);
        var greyToggles = grey.WristToggles();
        Check(freeBefore && greyToggles.IsUnavailable(WristToggle.FloorBounce) && grey.WristHoverable(floorSlot, greyToggles) == -1 &&
            grey.WristHoverable(idleSlot, greyToggles) == idleSlot && grey.WristHoverable(idleSlot, greyToggles with { UnavailableMask = -1 }) == idleSlot &&
            grey.WristHoverable(gimmickSlot, greyToggles) == gimmickSlot && grey.WristHoverable(0, greyToggles) == 0 && grey.WristHoverable(-1, greyToggles) == -1,
            "A greyed wrist toggle gives no hover or click; Idle Bobbing, the gimmick's own button and mode buttons stay usable");
    }
}
