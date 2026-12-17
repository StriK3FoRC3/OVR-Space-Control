// Program: self-test checks for the idle bob's robustness in the driver: an app stall (the overshoot is corrected, not adopted), a start right after a fast flight, a far-off flight offset, the fallback's deferred stop, the frame of a tilted play space, the one tick wrapper.
using System.Numerics;

internal static partial class Program
{
    /// <summary>The fastest bob: intensity 20 cm and one full up and down per second (peak speed about 0.63 m/s).</summary>
    private static void FastBob(BobRig rig)
    {
        for (int i = 0; i < 10; i++) rig.Window.Act(DashboardAction.HoverIntensityUp);
        for (int i = 0; i < 50; i++) rig.Window.Act(DashboardAction.BobbingTimeDown);
    }

    /// <summary>Runs one whole period of a fast bob and returns the centre of the driven height (mean of the lowest and the highest) and how far it swings.</summary>
    private static double BobCentre(BobRig rig, Action path, Func<int> ms, out double swing)
    {
        double low = double.MaxValue, high = double.MinValue;
        long until = rig.Now + 1010;
        while (rig.Now < until)
        {
            rig.Tick(path, ms());
            double y = rig.Moved.Y;
            low = Math.Min(low, y);
            high = Math.Max(high, y);
        }
        swing = high - low;
        return (low + high) / 2;
    }

    // (k) An app stall lets the driver run on at the last velocity (held 250 ms, then faded): the bob's centre must come back, not move for good.
    private static void BobStallChecks()
    {
        foreach (int stall in new[] { 300, 150 })
        {
            using var rig = new BobRig(TeleportMode.SpaceDrag);
            rig.Driver.Detailed = true;
            FastBob(rig);
            var path = BobPathStep(rig, "Space Drag idle");
            var random = new Random(5);
            int Ms() => random.Next(8, 15);
            for (int i = 0; i < 400; i++) rig.Tick(path, Ms());
            double before = BobCentre(rig, path, Ms, out double swing);
            // Mid-swing near the fastest point (phase 1 of 0..4), then no tick at all for the stall.
            for (int i = 0; i < 200 && !(rig.Window.HoverPhaseForTest is > .95f and < 1.05f); i++) rig.Tick(path, Ms());
            float phaseAtStall = rig.Window.HoverPhaseForTest;
            rig.Tick(path, stall);
            for (int i = 0; i < 600; i++) rig.Tick(path, Ms());
            double after = BobCentre(rig, path, Ms, out _);
            Check(swing > .19 && swing < .21 && phaseAtStall is > .95f and < 1.05f, $"Bob stall ({stall} ms): the test bob swings 20 cm and the stall comes mid-swing at the fastest point (swing {swing * 1000:0.0} mm, phase {phaseAtStall:0.00})");
            Check(Math.Abs(after - before) < .003 && rig.Window.BobServoForTest.Rebaselines == 0 && rig.Window.BobStateForTest.Owns,
                $"Bob stall ({stall} ms): 6 s later the bob's centre is where it was (off by {(after - before) * 1000:0.000} mm) and the baseline never moved ({rig.Window.BobServoForTest.Rebaselines} rebaselines)");
        }
    }

    // (l) A bob that starts while the driver still flies fast: the first reads hold the flight's motion (the driver runs on until the bob's first write lands, and the offset it
    // published lags). That is not the bob's, so the user must not be slid back. The lag depends on where the headset pose falls among the other poses: twelve different starts.
    private static void BobSettleChecks()
    {
        double worst = 0, worstLag = 0;
        int laggingRuns = 0, samples = 0, rebaselines = 0, notOwned = 0;
        double flightSpeed = 0;
        for (int run = 0; run < 12; run++)
        {
            using var rig = new BobRig(TeleportMode.Flight);
            rig.Driver.Detailed = true;
            for (int i = 0; i < 10; i++) rig.Window.Act(DashboardAction.HoverIntensityUp); // 20 cm in 6 s (peak 0.1 m/s): the driver applies a velocity one tick late, so a faster bob lags by centimetres by nature
            var idle = BobPathStep(rig, "Flight idle");
            var random = new Random(8 + run);
            int Ms() => random.Next(9, 14);
            var flight = new Vector3(0, .6f, .8f) * 20;
            for (int i = 0; i < 30 + run; i++) rig.Tick(() => rig.Driver.Driver.SetFlight(flight, 0, Vector3.Zero, 0), Ms());
            // The takeover tick, at a moment when the published offset lags (a controller pose came after the last headset pose): no flight write any more, the bob wants the block,
            // the driver still moves at 20 m/s.
            flightSpeed = rig.Driver.Velocity.Length();
            for (int ahead = 0; ahead < 30; ahead++)
            {
                rig.Now++;
                AppClock.TestNow = rig.Now;
                rig.Driver.AdvanceTo(rig.Now);
                rig.Driver.Driver.TryReadFlightOffset(out var seen, out _);
                if (Vector3.Distance(rig.Driver.Total, seen) > .08) break;
            }
            rig.Tick(idle, 0);
            if (!rig.Window.BobStateForTest.Owns) notOwned++;
            // What the servo's first read lacks: the motion since the headset pose that published the offset (it holds the flight's speed, not the bob's).
            rig.Driver.Driver.TryReadFlightOffset(out var published, out _);
            double lag = Vector3.Distance(rig.Driver.Total, published);
            worstLag = Math.Max(worstLag, lag);
            if (lag > .05) laggingRuns++;
            var servo = rig.Window.BobServoForTest;
            long takeover = rig.Now;
            Vector3 anchorTotal = default, anchorTarget = default;
            bool anchored = false;
            while (rig.Now < takeover + 2100)
            {
                rig.Tick(idle, Ms());
                if (!anchored && rig.Now >= takeover + 100)
                {
                    (anchorTotal, anchorTarget, anchored) = (rig.Driver.Total, servo.Target, true);
                    continue;
                }
                if (!anchored) continue;
                worst = Math.Max(worst, Vector3.Distance(rig.Driver.Total - anchorTotal, servo.Target - anchorTarget));
                samples++;
            }
            rebaselines += servo.Rebaselines;
        }
        Check(notOwned == 0 && flightSpeed > 19 && laggingRuns >= 10, $"Bob after a fast flight: the bob takes the block while the driver moves at {flightSpeed:0.0} m/s and the published offset lags by up to {worstLag * 1000:0} mm ({laggingRuns} of 12 starts lag by more than 5 cm at the takeover)");
        Check(worst < .003 && rebaselines == 0, $"Bob after a fast flight: from 100 ms after the takeover the driver position follows only the bob within 3 mm for 2 s in all 12 starts (worst {worst * 1000:0.000} mm, {rebaselines} rebaselines)");
    }

    // (m) The flight offset far from the origin: 2,000 m is data (the feedback works), 20,000 m is not (feed-forward only, nothing breaks).
    private static void BobFarOffsetChecks()
    {
        foreach (float height in new[] { 2000f, 20_000f })
        {
            using var channel = new FlightStandIn { Total = new Vector3(0, height, 0) };
            channel.View.Write(4, 2); // a command of 0 would clear the offset on every pose
            var servo = new BobServo();
            var random = new Random(9);
            float phase = 0;
            long now = 10_000, hoverTick = 0;
            double sum = 0, worstAfter = 0, errorAtHitch = 0;
            long hitchAt = -1;
            float maxSpeed = 0;
            bool finite = true;
            float BobStep()
            {
                float previous = FlightSteering.HoverOffset(phase, 20);
                if (hoverTick == 0) hoverTick = now;
                phase = (phase + Math.Clamp((now - hoverTick) / 1000f, 0, .06f) * 40f / 60) % 4f;
                hoverTick = now;
                return FlightSteering.HoverOffset(phase, 20) - previous;
            }
            for (int i = 0; i < 1500; i++)
            {
                int ms = 11;
                // One 100 ms hitch near the fastest point of the swing (20 cm in 6 s: the steady lag of one tick stays under 2 mm), after the run settled.
                if (hitchAt < 0 && i > 300 && phase is > .95f and < 1.05f) { ms = 100; hitchAt = now + ms; }
                now += ms;
                channel.AdvanceTo(now);
                float d = BobStep();
                bool read = channel.Driver.TryReadFlightOffset(out var offset, out int sequence);
                if (!servo.Started) servo.Start(offset, now, sequence);
                var velocity = servo.Step(now, Vector3.UnitY * d, read, offset, sequence);
                finite &= float.IsFinite(velocity.LengthSquared());
                maxSpeed = Math.Max(maxSpeed, velocity.Length());
                channel.Driver.SetBob(velocity);
                sum += d;
                double error = Math.Abs(channel.Total.Y - height - sum);
                if (hitchAt > 0 && now <= hitchAt + 20) errorAtHitch = Math.Max(errorAtHitch, error);
                if (hitchAt > 0 && now >= hitchAt + 2000) worstAfter = Math.Max(worstAfter, error);
            }
            if (height < 10_000)
                Check(hitchAt > 0 && errorAtHitch > .004 && worstAfter < .002 && servo.Rebaselines == 0,
                    $"Bob far from the origin (offset {height:0} m): a 100 ms hitch (error {errorAtHitch * 1000:0.0} mm) is corrected within 2 s (error then {worstAfter * 1000:0.000} mm): the feedback is on");
            else
                Check(finite && maxSpeed <= BobServo.MaxSpeed && servo.Rebaselines == 0,
                    $"Bob far from the origin (offset {height:0} m): feed-forward only, no NaN, the speed stays within the maximum (speed {maxSpeed:0.000}, {servo.Rebaselines} rebaselines)");
        }
    }

    // (n) The fallback writes the deferred stop: a real flight's (or a glide's) velocity must not stay in the driver when the bob falls back to the app's path.
    private static void BobFallbackStopChecks()
    {
        string logFolder = Path.Combine(Path.GetTempPath(), "ovr-bobstop-" + Guid.NewGuid().ToString("N"));
        try
        {
            DebugLog.Configure(logFolder, 1_000_000);
            DebugLog.SetEnabled(true);
            using var rig = new BobRig(TeleportMode.Flight);
            using var reference = new BobRig(TeleportMode.Flight, bobInDriver: false);
            var idle = BobPathStep(rig, "Flight idle");
            var referenceIdle = BobPathStep(reference, "Flight idle");
            int BobLines() => File.Exists(DebugLog.FilePath) ? File.ReadAllLines(DebugLog.FilePath).Count(line => line.Contains("[Bobbing]")) : 0;
            // The bob's phase runs through the app first (the setting is off), so the step of the test tick is not the first, zero one.
            rig.Window.SetBobInDriverForTest(false);
            for (int i = 0; i < 5; i++) { rig.Tick(idle); reference.Tick(referenceIdle); }
            rig.Window.SetBobInDriverForTest(true);
            // A real flight velocity is in the block (written by SetFlight), then the driver's offset can not be read.
            rig.Tick(() => rig.Driver.Driver.SetFlight(new Vector3(0, 0, 3), 0, Vector3.Zero, 0));
            reference.Tick(() => { });
            bool velocityWas = rig.Driver.Velocity.Z > 2.9f;
            rig.Driver.Hang = true;
            int shownBefore = rig.Shown, linesBefore = BobLines();
            int writes = rig.Tick(idle);
            reference.Tick(referenceIdle);
            bool stopped = rig.Driver.Velocity == Vector3.Zero && !rig.Window.BobStateForTest.Owns;
            bool once = rig.Shown - shownBefore == 1 && Vector3.Distance(rig.Space.Offset, reference.Space.Offset) < 1e-6f && rig.Space.Offset != Vector3.Zero;
            Check(velocityWas && stopped && writes == 1, $"Bob fallback stop: a real flight's velocity in the block is stopped when the offset is unreadable (velocity {rig.Driver.Velocity.Length():0.00}, {writes} writes in the tick)");
            Check(once, $"Bob fallback stop: the step went through the play space exactly once ({rig.Shown - shownBefore} previews, off by {Vector3.Distance(rig.Space.Offset, reference.Space.Offset) * 1000:0.000} mm from the old path)");
            int writesLater = 0;
            for (int i = 0; i < 3; i++) { writesLater += rig.Tick(idle); reference.Tick(referenceIdle); }
            int newLines = BobLines() - linesBefore;
            Check(writesLater == 0 && Vector3.Distance(rig.Space.Offset, reference.Space.Offset) < 1e-6f, $"Bob fallback stop: the next unreadable ticks write nothing ({writesLater}) and stay with the old path");
            Check(newLines == 1 && File.ReadAllText(DebugLog.FilePath).Contains("Idle bob by the app: flight offset unreadable"), $"Bob fallback stop: four unreadable ticks make one new Bobbing log line, not one per tick ({newLines} new)");
        }
        finally
        {
            DebugLog.SetEnabled(false);
            DebugLog.Configure(Path.Combine(AppContext.BaseDirectory, "logs"), DebugLog.DefaultMaxBytes);
            if (Directory.Exists(logFolder)) Directory.Delete(logFolder, true);
        }
    }

    // (o) The frame: the bob's step is in the play space's own frame and the driver's offset in the apps' frame; with the origin tilted by 0.5 rad a forgotten Origin.Rotate is centimetres off.
    private static void BobFrameChecks()
    {
        var tilt = Quaternion.CreateFromYawPitchRoll(.4f, .5f, .3f);
        using var rig = new BobRig(TeleportMode.Flight, originTurn: tilt);
        using var reference = new BobRig(TeleportMode.Flight, bobInDriver: false, originTurn: tilt);
        var idle = BobPathStep(rig, "Flight idle");
        var referenceIdle = BobPathStep(reference, "Flight idle");
        double worst = 0, reach = 0, frameGap = 0;
        for (int i = 0; i < 800; i++)
        {
            int ms = 8 + i % 7;
            rig.Tick(idle, ms);
            reference.Tick(referenceIdle, ms);
            worst = Math.Max(worst, Vector3.Distance(rig.Moved, reference.Moved));
            reach = Math.Max(reach, reference.Moved.Length());
            frameGap = Math.Max(frameGap, Vector3.Distance(rig.Driver.Total, rig.Moved));
        }
        Check(rig.Window.BobStateForTest.Owns && reach > .09 && frameGap > .04, $"Bob frame: the test bob moves {reach * 1000:0} mm and the driver's frame differs from the play space's by up to {frameGap * 1000:0} mm, so the check can see a wrong frame");
        Check(worst < .002, $"Bob frame: with the play-space origin tilted by 0.5 rad the driver bob and the old path agree within 2 mm (worst {worst * 1000:0.000} mm)");
    }

    // (p) The one tick wrapper: a wanted bob is flushed exactly once per tick, also when the tick's work throws, and the real Tick uses the same wrapper.
    private static void BobTickWrapperChecks()
    {
        using var rig = new BobRig(TeleportMode.Flight);
        var idle = BobPathStep(rig, "Flight idle");
        int writes = 0;
        for (int i = 0; i < 30; i++) writes += rig.Tick(idle);
        bool owned = rig.Window.BobStateForTest.Owns;
        // The tick's work throws after it noted the bob step: the flush still happens, once.
        int throwWrites = rig.Tick(idle, throwAfter: true);
        Check(owned && writes == 30 && rig.Threw && throwWrites == 1, $"Tick wrapper: a wanted bob is flushed once per tick ({writes} writes in 30 ticks) and once in a tick whose work throws ({throwWrites})");
        // A tick that does not want the bob any more gets the one stop write from the flush.
        int stopWrites = rig.Tick(() => { });
        Check(!rig.Window.BobStateForTest.Owns && stopWrites == 1 && rig.Driver.Velocity == Vector3.Zero, $"Tick wrapper: a tick that does not want the bob any more gets the one stop write from the flush ({stopWrites})");
        // The real Tick (no SteamVR: its work returns early) ends in the same flush: a bob noted by the tick's own work is written once, not lost and not twice.
        int realWrites = rig.Tick(() => rig.Window.WantBobForTest(new Vector3(0, .001f, 0)), real: true);
        Check(realWrites == 1 && rig.Window.BobStateForTest.Owns, $"Tick wrapper: the real Tick flushes a wanted bob at its end, once ({realWrites} writes)");
    }
}
