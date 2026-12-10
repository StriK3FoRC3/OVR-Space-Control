// Program: self-test checks for the Idle Bobbing soft start: BobEasedTime (pure), a run's first 1.5 s on the driver path (Space Drag, 3D Space Drag) and the app path, no drift over 20 stop/start cycles, the restart gap rule.
internal static partial class Program
{
    private static void TestBobSoftStart()
    {
        try
        {
            BobEasedTimeChecks();
            BobSoftStartRunChecks();
            BobSoftStartCycleChecks();
            BobSoftStartGapChecks();
        }
        finally { AppClock.TestNow = null; }
    }

    private static void BobEasedTimeChecks()
    {
        float first = FlightSteering.BobEasedTime(0, .011f);
        float worstLow = float.MaxValue, worstOver = float.MinValue, sum = 0;
        float t = 0;
        for (int i = 0; i < 91; i++)
        {
            float dt = .011f, eased = FlightSteering.BobEasedTime(t, dt);
            worstLow = Math.Min(worstLow, eased);
            worstOver = Math.Max(worstOver, eased - dt);
            t += dt;
        }
        // The whole ease (0..1 s) in 1 ms steps.
        for (int i = 0; i < 1000; i++) sum += FlightSteering.BobEasedTime(i * .001f, .001f);
        float after = FlightSteering.BobEasedTime(2f, .011f), whole = FlightSteering.BobEasedTime(0, 1f);
        float big = FlightSteering.BobEasedTime(.3f, .044f), small = 0;
        for (int i = 0; i < 4; i++) small += FlightSteering.BobEasedTime(.3f + i * .011f, .011f);
        Check(first < .0001f, $"Bob soft start: the first 11 ms step of a run gives almost nothing ({first * 1000:0.0000} ms of 11 ms)");
        Check(worstLow >= 0 && worstOver <= 1e-6f, $"Bob soft start: the eased time is never negative (lowest {worstLow:0.0000000}) and never above the step (most over {worstOver:0.0000000})");
        Check(Math.Abs(sum - .5f) < 1e-4f && Math.Abs(whole - .5f) < 1e-6f, $"Bob soft start: the whole ease (0..1 s) passes 0.5 s of bob time (1 ms steps {sum:0.000000} s, one step {whole:0.000000} s)");
        Check(Math.Abs(after - .011f) < 1e-6f, $"Bob soft start: after the ease the step is whole ({after * 1000:0.0000} ms of 11 ms)");
        Check(Math.Abs(big - small) < 1e-6f, $"Bob soft start: one 44 ms step = four 11 ms steps ({big * 1000:0.00000} ms vs {small * 1000:0.00000} ms)");
        Check(FlightSteering.BobEasedTime(-1, .01f) == FlightSteering.BobEasedTime(0, .01f) && FlightSteering.BobEasedTime(1, 0) == 0 && FlightSteering.BobEasedTime(1, -.1f) == 0, "Bob soft start: a negative run time counts as 0, a step of 0 or less gives 0");
    }

    /// <summary>Waits until the bob owns the flight block (still-wait included), then runs <paramref name="ticks"/> ticks of 11 ms and returns the height change and the phase after each.</summary>
    private static (float Y, float Phase)[] BobSoftRun(BobRig rig, Action step, int ticks)
    {
        for (int i = 0; i < 1000 && !rig.Window.BobStateForTest.Owns && rig.Window.HoverPhaseForTest == 1f; i++) rig.Tick(step, 11);
        var list = new (float, float)[ticks];
        for (int i = 0; i < ticks; i++)
        {
            float before = (float)rig.Moved.Y;
            rig.Tick(step, 11);
            list[i] = ((float)rig.Moved.Y - before, rig.Window.HoverPhaseForTest);
        }
        return list;
    }

    private static void BobSoftStartRunChecks()
    {
        int intensity = AppSettings.DefaultBobbingIntensity;
        float tenths = 60, phaseSpeed = 40f / tenths;   // phase per second at full speed
        float peak = .005f * intensity * MathF.PI / 2 * phaseSpeed;   // m/s at phase 1
        var cases = new (string Name, Func<BobRig> Make, Func<BobRig, Action> Step)[]
        {
            ("Space Drag, driver", () => NewBobRig(TeleportMode.SpaceDrag, "Space Drag idle"), rig => BobPathStep(rig, "Space Drag idle")),
            ("3D Space Drag, driver", () => NewTurn3DRig(0, 0, 0, true), Turn3DStep),
            ("Space Drag, app path", () => NewBobRig(TeleportMode.SpaceDrag, "Space Drag idle", bobInDriver: false), rig => BobPathStep(rig, "Space Drag idle")),
        };
        foreach (var (name, make, stepOf) in cases)
        {
            using var rig = make();
            rig.Window.SetHoverPhaseForTest(1f);
            float startHeight = FlightSteering.HoverOffset(1f, intensity);
            float y0 = (float)rig.Moved.Y;
            var run = BobSoftRun(rig, stepOf(rig), 165);
            // About one tick in 100 holds no pose of the driver stand-in (ticks are 11 ms, its poses come every 11.11 ms), so the height does not change on it: a sampling gap, not a stop. Leave that tick out.
            run = run.Where((r, i) => i < 10 || r.Y != 0).ToArray();
            // Speed per tick (m/s); the biggest change between two consecutive ticks in the first 1.2 s (109 ticks).
            float worst = 0;
            for (int i = 1; i < 109; i++) worst = Math.Max(worst, Math.Abs(run[i].Y - run[i - 1].Y) / .011f);
            float share = worst / peak;
            // After 1.5 s (136 ticks) the speed is the plain wave's speed at that phase.
            float worstLate = 0;
            for (int i = 138; i < run.Length; i++)
            {
                float expected = (FlightSteering.HoverOffset(run[i].Phase, intensity) - FlightSteering.HoverOffset(run[i - 1].Phase, intensity)) / .011f;
                worstLate = Math.Max(worstLate, Math.Abs(run[i].Y / .011f - expected));
            }
            float moved = (float)rig.Moved.Y - y0, wave = FlightSteering.HoverOffset(rig.Window.HoverPhaseForTest, intensity) - startHeight;
            Check(share <= .1f, $"Bob soft start ({name}): the biggest speed change between two ticks in the first 1.2 s is {share * 100:0.0}% of the wave's peak speed ({worst * 1000:0.00} of {peak * 1000:0.00} mm/s; old behaviour about 100%)");
            Check(worstLate / peak <= .05f, $"Bob soft start ({name}): after 1.5 s the speed matches the plain wave (worst difference {worstLate * 1000:0.00} mm/s, {worstLate / peak * 100:0.0}% of the peak)");
            Check(Math.Abs(moved - wave) <= .001f, $"Bob soft start ({name}): the height moved ({moved * 1000:0.00} mm) equals the wave from the start phase to the end phase ({wave * 1000:0.00} mm), no drift");
        }
    }

    // Stop and start 20 times mid-wave: the centre stays where the wave puts it.
    private static void BobSoftStartCycleChecks()
    {
        int intensity = AppSettings.DefaultBobbingIntensity;
        foreach (var turn3D in new[] { false, true })
        {
            using var rig = turn3D ? NewTurn3DRig(0, 0, 0, true) : NewBobRig(TeleportMode.SpaceDrag, "Space Drag idle");
            var step = turn3D ? Turn3DStep(rig) : BobPathStep(rig, "Space Drag idle");
            rig.Window.SetHoverPhaseForTest(.7f);
            float startHeight = FlightSteering.HoverOffset(.7f, intensity);
            float y0 = (float)rig.Moved.Y, worstError = 0;
            for (int cycle = 0; cycle < 20; cycle++)
            {
                for (int i = 0; i < 70; i++) rig.Tick(step, 11);
                for (int i = 0; i < 20; i++) rig.Tick(() => { }, 11);
                if (cycle % 2 == 1) rig.Window.CancelActionForTest();   // every other stop drops the hover as a real stop does (hoverTick 0)
                for (int i = 0; i < 20; i++) rig.Tick(() => { }, 11);
                float error = (float)rig.Moved.Y - y0 - (FlightSteering.HoverOffset(rig.Window.HoverPhaseForTest, intensity) - startHeight);
                if (Math.Abs(error) > Math.Abs(worstError)) worstError = error;
            }
            for (int i = 0; i < 300 && !rig.Window.BobStateForTest.Owns; i++) rig.Tick(step, 11);
            for (int i = 0; i < 20; i++) rig.Tick(step, 11);
            float moved = (float)rig.Moved.Y - y0, wave = FlightSteering.HoverOffset(rig.Window.HoverPhaseForTest, intensity) - startHeight;
            // Each stop loses a bounded bit of the driver's last steps (the error swings between 0 and -3 mm, it does not add up over the cycles).
            Check(Math.Abs(moved - wave) <= .004f && Math.Abs(worstError) <= .004f, $"Bob soft start ({(turn3D ? "3D Space Drag" : "Space Drag")}): after 20 stop/start cycles the offset still matches the wave (moved {moved * 1000:0.00} mm, wave {wave * 1000:0.00} mm, worst error on the way {worstError * 1000:0.00} mm)");
        }
    }

    // A pause over 500 ms with hoverTick kept eases in again, a 200 ms pause does not.
    private static void BobSoftStartGapChecks()
    {
        float Advance(BobRig rig, long now)
        {
            float before = rig.Window.HoverPhaseForTest;
            rig.Window.IdleBobForTest(BobPath.SpaceDrag, now);
            return rig.Window.HoverPhaseForTest - before;
        }
        using var rig = new BobRig(TeleportMode.SpaceDrag);
        long t = 5000;
        Advance(rig, t);
        for (int i = 0; i < 140; i++) Advance(rig, t += 11);
        float full = Advance(rig, t += 11);
        float afterLong = Advance(rig, t += 600), nextLong = Advance(rig, t += 11);
        for (int i = 0; i < 140; i++) Advance(rig, t += 11);
        float afterShort = Advance(rig, t += 200);   // 200 ms: no restart, but one step is clamped to 60 ms of full speed
        float fullShort = .06f * 40f / 60;
        Check(afterLong == 0 && nextLong < full * .1f, $"Bob soft start: after a 600 ms pause the run eases in again (first step {afterLong:0.00000}, next {nextLong:0.000000} of a full {full:0.000000})");
        Check(Math.Abs(afterShort - fullShort) < 1e-5f, $"Bob soft start: a 200 ms pause does not restart it (step {afterShort:0.00000} of {fullShort:0.00000})");
    }
}
