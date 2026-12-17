// Program: self-test checks for Idle Bobbing with a big intensity and a short or long time: stepper grids, 1000 cm on the driver, the app carrying 0.1 s bobs, easing down, new runs after Reset, Smooth Reset carry, the old law at 20 cm / 1 s.
using System.Numerics;

internal static partial class Program
{
    private static void TestBobBig()
    {
        try
        {
            BobBigStepperChecks();
            BobBigDriverChecks();
            BobBigFastChecks();
            BobBigEaseChecks();
            BobBigRunStartChecks();
            BobBigSwitchChecks();
            BobBigSmoothResetChecks();
            BobBigOldLawChecks();
        }
        finally { AppClock.TestNow = null; }
    }

    private static BobRig NewBigRig(int cm, int tenths, bool driver = true)
    {
        var rig = new BobRig(TeleportMode.SpaceDrag, driver);
        rig.Window.SetBobSettingsForTest(cm, tenths);
        for (int i = 0; i < 3; i++) rig.Tick(() => { }, 11);   // the stand-in publishes its offset
        return rig;
    }

    /// <summary>One idle bob step as the Space Drag path takes it: what the driver does not carry is applied to the play space here.</summary>
    private static Action BigBobStep(BobRig rig) => () =>
    {
        float step = rig.Window.IdleBobStepForTest(BobPath.SpaceDrag, rig.Now);
        if (step != 0) rig.Space.Drag(rig.Space.CurrentCalibration(), Vector3.UnitY * step);
    };

    private static float BigHeight(BobRig rig) => (float)rig.Moved.Y;
    private static float BigWave(BobRig rig) => FlightSteering.HoverOffset(rig.Window.HoverPhaseForTest, rig.Window.BobAmplitudeForTest);

    /// <summary>Ticks of 8 to 14 ms for <paramref name="seconds"/>; <paramref name="each"/> sees every tick.</summary>
    private static void BigRun(BobRig rig, Action step, double seconds, Action? each = null)
    {
        long until = rig.Now + (long)(seconds * 1000);
        for (int i = 0; rig.Now < until; i++)
        {
            rig.Tick(step, 8 + i % 7);
            each?.Invoke();
        }
    }

    // (a) The two steppers: grids, edges, snapping, all the way up and back.
    private static void BobBigStepperChecks()
    {
        static int Up(int cm) => FlightSteering.StepBobbingIntensity(cm, true);
        static int Down(int cm) => FlightSteering.StepBobbingIntensity(cm, false);
        static int TUp(int t) => FlightSteering.StepBobbingTime(t, true);
        static int TDown(int t) => FlightSteering.StepBobbingTime(t, false);
        Check(Up(1) == 2 && Up(19) == 20 && Up(20) == 25 && Up(95) == 100 && Up(99) == 100 && Up(100) == 110 && Up(990) == 1000 && Up(1000) == 1000,
            "Bob big: the intensity stepper goes up in 1 cm steps to 20, 5 cm steps to 100, then 10 cm, and stops at 1000");
        Check(Down(1000) == 990 && Down(110) == 100 && Down(100) == 95 && Down(25) == 20 && Down(20) == 19 && Down(2) == 1 && Down(1) == 1,
            "Bob big: going down uses the step of the range below (100 -> 95, 20 -> 19) and stops at 1");
        Check(Up(23) == 25 && Down(23) == 20 && Up(21) == 25 && Down(21) == 20 && Up(97) == 100 && Down(97) == 95 && Up(101) == 110 && Down(101) == 100 && Down(105) == 100 && Up(105) == 110,
            "Bob big: an off-grid intensity snaps to the next grid value in the direction pressed");
        Check(TUp(1) == 2 && TUp(99) == 100 && TUp(100) == 110 && TUp(990) == 1000 && TUp(1000) == 1000 && TDown(1000) == 990 && TDown(110) == 100 && TDown(100) == 99 && TDown(2) == 1 && TDown(1) == 1,
            "Bob big: the time stepper goes in 0.1 s steps to 10 s, then 1 s steps to 100 s; down from 10.0 s is 9.9 s");
        Check(TUp(123) == 130 && TDown(123) == 120 && TUp(101) == 110 && TDown(101) == 100 && TDown(109) == 100,
            "Bob big: an off-grid time (12.3 s) snaps up to 13.0 s and down to 12.0 s");
        var upList = new List<int> { 1 };
        while (upList[^1] < 1000 && upList.Count < 400) upList.Add(Up(upList[^1]));
        var back = new List<int> { 1000 };
        while (back[^1] > 1 && back.Count < 400) back.Add(Down(back[^1]));
        back.Reverse();
        var timeUp = new List<int> { 1 };
        while (timeUp[^1] < 1000 && timeUp.Count < 2000) timeUp.Add(TUp(timeUp[^1]));
        var timeBack = new List<int> { 1000 };
        while (timeBack[^1] > 1 && timeBack.Count < 2000) timeBack.Add(TDown(timeBack[^1]));
        timeBack.Reverse();
        Check(upList.Count == 126 && upList.SequenceEqual(back) && timeUp.Count == 190 && timeUp.SequenceEqual(timeBack),
            $"Bob big: 1 to 1000 cm takes {upList.Count - 1} presses (19 + 16 + 90) and 0.1 to 100.0 s takes {timeUp.Count - 1} (99 + 90); going back visits the same values");
        Check(AppSettings.MaxBobbingIntensity == 1000 && AppSettings.MinBobbingTimeTenths == 1 && AppSettings.MaxBobbingTimeTenths == 1000 &&
            new AppSettings { BobbingIntensity = 640, BobbingTimeTenths = 777 } is { BobbingIntensitySaved: 640, BobbingTimeTenthsSaved: 777 } &&
            new AppSettings { BobbingIntensity = 5000, BobbingTimeTenths = 5000 } is { BobbingIntensitySaved: 1000, BobbingTimeTenthsSaved: 1000 },
            "Bob big: the limits are 1000 cm and 0.1 to 100 s, saved values inside them load unchanged");
        Check(BobServo.DriverMayCarry(10f, 1f) && BobServo.DriverMayCarry(.2f, 1f) && !BobServo.DriverMayCarry(.2f, .5f) && BobServo.DriverMayCarry(.01f, .1f) && !BobServo.DriverMayCarry(10f, .1f) && !BobServo.DriverMayCarry(.3f, .5f) &&
            BobServo.ScaleFor(.2f, 1f, false) == 1f && BobServo.ScaleFor(.1f, 6f, false) == 1f && BobServo.ScaleFor(10f, 10f, false) > 4.9f,
            "Bob big: the driver carries a bob from 1 s on or up to the design peak speed; the servo scale is 1 for 20 cm / 1 s and 10 cm / 6 s");
    }

    // (b) 1000 cm on the driver in 10 s and in 1 s: the swing, the centre over 60 s, a 300 ms stall.
    private static void BobBigDriverChecks()
    {
        foreach (var (tenths, tolerance, swingTolerance) in new[] { (100, .25f, .3f), (10, 1f, .5f) })
        {
            using var rig = NewBigRig(1000, tenths);
            var step = BigBobStep(rig);
            float y0 = BigHeight(rig), low = float.MaxValue, high = float.MinValue, worst = 0;
            float[] windowLow = new float[6], windowHigh = new float[6];
            Array.Fill(windowLow, float.MaxValue);
            Array.Fill(windowHigh, float.MinValue);
            int windows = 0;
            long begin = rig.Now;
            bool owned = true;
            BigRun(rig, step, 60, () =>
            {
                float y = BigHeight(rig) - y0;
                if (rig.Now - begin > 2000) { low = Math.Min(low, y); high = Math.Max(high, y); }
                int w = Math.Min(5, (int)((rig.Now - begin) / 10_000));
                windowLow[w] = Math.Min(windowLow[w], y);
                windowHigh[w] = Math.Max(windowHigh[w], y);
                worst = Math.Max(worst, Math.Abs(y - BigWave(rig)));
                owned &= rig.Window.BobStateForTest.Owns || rig.Now - begin < 1000;
                windows++;
            });
            bool centred = true;
            for (int w = 1; w < 6; w++) centred &= Math.Abs((windowLow[w] + windowHigh[w]) / 2 - 5) <= .3f;
            Check(owned && Math.Abs(high - low - 10) <= swingTolerance && centred && worst <= tolerance,
                $"Bob big (1000 cm in {tenths / 10f:0.0} s, driver): swing {high - low:0.00} m, centre within 0.3 m of 5 m in every window (swing limit {swingTolerance} m), worst distance from the wave {worst:0.000} m (limit {tolerance} m)");
            // A stall of 300 ms: the driver holds its last velocity, then the feedback brings the user back to the wave.
            rig.Tick(step, 300);
            float stallError = Math.Abs(BigHeight(rig) - y0 - BigWave(rig));
            BigRun(rig, step, 6);
            float after = Math.Abs(BigHeight(rig) - y0 - BigWave(rig));
            Check(after <= tolerance && rig.Window.BobServoForTest.Rebaselines == 0,
                $"Bob big (1000 cm in {tenths / 10f:0.0} s, driver): after a 300 ms stall ({stallError:0.00} m off right after it) the user is back on the wave within 6 s ({after:0.000} m), the servo never moved its baseline");
        }
    }

    // (c) 1000 cm in 0.1 s: the app moves it, exactly on the wave.
    private static void BobBigFastChecks()
    {
        using var rig = NewBigRig(1000, 1);
        var step = BigBobStep(rig);
        float y0 = BigHeight(rig), worst = 0, low = float.MaxValue, high = float.MinValue;
        int writes = 0;
        bool blocked = rig.Window.BobBlockerForTest(BobPath.SpaceDrag) == "bob too fast for the driver";
        for (int i = 0; i < 2500; i++)
        {
            writes += rig.Tick(step, i == 1200 ? 300 : 8 + i % 7);
            float y = BigHeight(rig) - y0;
            worst = Math.Max(worst, Math.Abs(y - BigWave(rig)));
            low = Math.Min(low, y);
            high = Math.Max(high, y);
        }
        Check(blocked && writes == 0 && !rig.Window.BobStateForTest.Owns && rig.Driver.Total == Vector3.Zero && worst <= .005f && low >= -.005f && high <= 10.005f,
            $"Bob big (1000 cm in 0.1 s): the app carries it (blocker says so), nothing is written to the flight block ({writes} writes), every tick is on the wave within {worst * 1000:0.00} mm, a 300 ms stall moves nobody off it, the height stays in {low:0.000}..{high:0.000} m");
    }

    // (d) Lowering the intensity at the top brings the user down; the height speed stays near the wave's own plus 2 m/s.
    private static void BobBigEaseChecks()
    {
        foreach (bool driver in new[] { false, true })
        {
            using var rig = NewBigRig(1000, 100, driver);
            var step = BigBobStep(rig);
            float y0 = BigHeight(rig);
            for (int i = 0; i < 2000 && rig.Window.HoverPhaseForTest < 1.95f; i++) rig.Tick(step, 11);
            float top = BigHeight(rig) - y0;
            rig.Window.SetBobSettingsForTest(10, 100);
            float low = float.MaxValue, worstSpeed = 0, last = BigHeight(rig);
            long lastNow = rig.Now;
            float limitAt = 0;
            BigRun(rig, step, 40, () =>
            {
                float y = BigHeight(rig);
                float seconds = (rig.Now - lastNow) / 1000f;
                float own = MathF.PI * rig.Window.BobAmplitudeForTest / 100f / 10f;
                float speed = Math.Abs(y - last) / seconds - 2f - own * 1.02f;
                if (speed > worstSpeed) (worstSpeed, limitAt) = (speed, own);
                (last, lastNow) = (y, rig.Now);
                low = Math.Min(low, y - y0);
            });
            float end = BigHeight(rig) - y0;
            // The driver path is measured off the stand-in's poses (a tick without a pose moves 0, the next one twice): its speed is not judged, only where it ends.
            float speedLimit = driver ? 99f : .02f, floor = driver ? -.25f : -.01f;
            Check(top > 9.5f && rig.Window.BobAmplitudeForTest == 10f && end >= floor && end <= .11f + (driver ? .25f : 0) && low >= floor && worstSpeed <= speedLimit,
                $"Bob big (1000 -> 10 cm at the top, {(driver ? "driver" : "app")}): from {top:0.00} m up the user comes down onto the 10 cm wave ({end:0.000} m), never below the base ({low:0.000} m), speed over 2 m/s + the wave's own at most {worstSpeed:0.000} m/s");
        }
    }

    // (e) A new run after the user was moved: Reset, a plain displacement, and 20 stop/start cycles.
    private static void BobBigRunStartChecks()
    {
        foreach (var how in new[] { "Reset", "displacement" })
        {
            using var rig = NewBigRig(1000, 100);
            var step = BigBobStep(rig);
            float y0 = BigHeight(rig);
            for (int i = 0; i < 2000 && rig.Window.HoverPhaseForTest < 2f; i++) rig.Tick(step, 11);
            float top = BigHeight(rig) - y0;
            for (int i = 0; i < 100; i++) rig.Tick(() => { }, 11);   // the bob stops at the top (a pause over 500 ms)
            if (how == "Reset") rig.Window.ResetPlaySpaceForTest();
            else rig.Space.Drag(rig.Space.CurrentCalibration(), Vector3.UnitY * -(BigHeight(rig) - y0));
            for (int i = 0; i < 100; i++) rig.Tick(() => { }, 11);
            float floor = BigHeight(rig);
            float low = float.MaxValue, high = float.MinValue;
            BigRun(rig, step, 25, () => { low = Math.Min(low, BigHeight(rig)); high = Math.Max(high, BigHeight(rig)); });
            Check(top > 9.5f && Math.Abs(floor - y0) < .05f && low >= floor - .3f && high > floor + 9f && high <= floor + 10.3f,
                $"Bob big (stopped {top:0.0} m up, then {how}): the next run starts rising from the floor ({floor:0.00} m), lowest {low - floor:0.000} m, highest {high - floor:0.00} m above it");
        }
        foreach (bool cancel in new[] { false, true })
        {
            using var rig = NewBigRig(1000, 100);
            var step = BigBobStep(rig);
            float y0 = BigHeight(rig), low = float.MaxValue, high = float.MinValue;
            for (int cycle = 0; cycle < 20; cycle++)
            {
                BigRun(rig, step, 2.5 + cycle % 4 * 1.3, () => { low = Math.Min(low, BigHeight(rig) - y0); high = Math.Max(high, BigHeight(rig) - y0); });
                for (int i = 0; i < 120; i++) rig.Tick(() => { }, 11);
                if (cancel && cycle % 2 == 1) rig.Window.CancelActionForTest();
                low = Math.Min(low, BigHeight(rig) - y0);
                high = Math.Max(high, BigHeight(rig) - y0);
            }
            Check(low >= -.4f && high <= 10.4f,
                $"Bob big (20 stop/start cycles{(cancel ? ", every other stop drops the hover" : "")}): the user stays between the base and 10 m above it ({low:0.00} .. {high:0.00} m), no ratchet");
        }
    }

    // A setting changed during a run (the desktop window) switches between the driver and the app: no step is lost or doubled.
    private static void BobBigSwitchChecks()
    {
        using var rig = NewBigRig(1000, 100);
        var step = BigBobStep(rig);
        float y0 = BigHeight(rig), worst = 0;
        void Watch() => worst = Math.Max(worst, Math.Abs(BigHeight(rig) - y0 - BigWave(rig)));
        BigRun(rig, step, 12, Watch);
        bool driverFirst = rig.Window.BobStateForTest.Owns;
        rig.Window.SetBobSettingsForTest(1000, 1);
        BigRun(rig, step, 6, Watch);
        bool app = !rig.Window.BobStateForTest.Owns;
        rig.Window.SetBobSettingsForTest(1000, 100);
        BigRun(rig, step, 12, Watch);
        Check(driverFirst && app && rig.Window.BobStateForTest.Owns && worst <= .6f,
            $"Bob big: 10 s -> 0.1 s -> 10 s changed mid-run moves between the driver and the app, the user stays on the wave within {worst:0.00} m");
    }

    // (f) Smooth Reset begun during a bob the driver may not carry takes no speed; a slow one the app moves still does.
    private static void BobBigSmoothResetChecks()
    {
        foreach (var (tenths, carried) in new[] { (1, false), (100, true) })
        {
            using var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, Quaternion.Identity, Vector3.Zero, bobbing: true);
            rig.Window.SetBobInDriverForTest(false);
            rig.Window.SetBobSettingsForTest(1000, tenths);
            for (int i = 0; i < 700 && !(i > 400 && rig.Window.HoveringNow && rig.Window.BobAmplitudeForTest > 0); i++) rig.Tick();
            bool hovering = rig.Window.HoveringNow && !rig.Window.BobStateForTest.Owns;
            rig.Window.Act(DashboardAction.WristSmoothReset);
            var carry = rig.Window.SmoothResetCalibrationCarryForTest;
            Check(hovering && carry.None == !carried,
                $"Bob big (Smooth Reset during 1000 cm in {tenths / 10f:0.0} s): {(carried ? "the app-carried bob hands its speed to the brake" : "a bob the driver may not carry hands over no speed")} (hovering {hovering}, carry none {carry.None})");
        }
    }

    // (g) 20 cm / 1 s and 10 cm / 6 s: scale 1 and the written velocities are the old law's, byte for byte.
    private static void BobBigOldLawChecks()
    {
        foreach (var (cm, tenths) in new[] { (20, 10), (10, 60) })
        {
            using var rig = NewBigRig(cm, tenths);
            // The old law: phase from the clock, the servo with its fixed constants (2 m/s, 0.1 m/s, 0.3 m).
            float phase = 0, runSeconds = 0, previousScale = BobServo.ScaleFor(cm / 100f, tenths / 10f, false);
            long hoverTick = 0;
            Vector3 target = Vector3.Zero, baseOffset = default;
            long last = 0;
            int seen = 0, settle = 0;
            bool started = false;
            var step = BigBobStep(rig);
            var expected = new List<Vector3>();
            Action path = () =>
            {
                long now = rig.Now;
                float previous = FlightSteering.HoverOffset(phase, cm);
                if (hoverTick == 0 || now - hoverTick > FlightSteering.BobRestartGapMs) { hoverTick = now; runSeconds = 0; }
                float dt = Math.Clamp((now - hoverTick) / 1000f, 0, .06f);
                phase = (phase + FlightSteering.BobEasedTime(runSeconds, dt) * 40f / tenths) % 4f;
                runSeconds = MathF.Min(runSeconds + dt, FlightSteering.BobEaseSeconds);
                hoverTick = now;
                Vector3 pending = rig.Start.Origin.Rotate(Vector3.UnitY * (FlightSteering.HoverOffset(phase, cm) - previous));
                bool read = rig.Driver.Driver.TryReadFlightOffset(out var offset, out int sequence);
                if (!started) { (started, baseOffset, last, seen, settle) = (true, offset, now - BobServo.FirstStepMs, sequence, BobServo.SettleReads); target = Vector3.Zero; }
                target += pending;
                long ms = Math.Clamp(now - last, BobServo.MinStepMs, BobServo.MaxStepMs);
                last = now;
                Vector3 velocity = pending / (ms / 1000f);
                if (read && sequence != seen && sequence != 0 && float.IsFinite(offset.LengthSquared()) && offset.Length() < BobServo.PlausibleOffset)
                {
                    seen = sequence;
                    Vector3 error = target - (offset - baseOffset);
                    if (settle > 0) { settle--; baseOffset = offset - target; }
                    else if (error.Length() < .3f)
                    {
                        Vector3 correction = error * 3f;
                        float length = correction.Length();
                        if (length > .1f) correction *= .1f / length;
                        velocity += correction;
                    }
                    else baseOffset = offset - target;
                }
                float speed = velocity.Length();
                expected.Add(speed > 2f ? velocity * (2f / speed) : velocity);
                step();
            };
            float worst = 0;
            int compared = 0;
            for (int i = 0; i < 3500; i++)
            {
                rig.Tick(path, 8 + i % 7);
                if (rig.Window.BobStateForTest.Owns && expected.Count > 0)
                {
                    worst = Math.Max(worst, (rig.Driver.Velocity - expected[^1]).Length());
                    compared++;
                }
            }
            Check(previousScale == 1f && compared > 3000 && worst == 0f && rig.Window.BobAmplitudeForTest == cm,
                $"Bob big ({cm} cm in {tenths / 10f:0.0} s): servo scale is 1 and {compared} written velocities equal the old law (largest difference {worst:0.0000000} m/s)");
        }
    }
}
