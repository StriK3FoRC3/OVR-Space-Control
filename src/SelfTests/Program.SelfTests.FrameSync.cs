// Program: self-test checks for the frame pump: AppClock (monotonic, 1 ms steps, same epoch as TickCount64) and the pure FrameSync decisions.
internal static partial class Program
{
    private static void TestFrameSync()
    {
        long a = AppClock.Ms, e0 = Environment.TickCount64;
        long previous = a;
        bool monotonic = true;
        var distinct = new HashSet<long>();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 60)
        {
            long now = AppClock.Ms;
            monotonic &= now >= previous;
            previous = now;
            distinct.Add(now);
        }
        long b = AppClock.Ms, e1 = Environment.TickCount64;
        Check(monotonic && b >= a, "AppClock.Ms never goes backwards");
        Check(distinct.Count >= 30, $"AppClock.Ms moves in about 1 ms steps (saw {distinct.Count} distinct values in 60 ms; TickCount64 would give about 4)");
        // TickCount64 only moves every ~15.6 ms, both when AppClock took its start value and now: the two can differ by up to one such step either way.
        Check(Math.Abs(a - e0) <= 20 && Math.Abs(b - e1) <= 20, $"AppClock.Ms is on the Environment.TickCount64 epoch (within one 15.6 ms clock step; saw {a - e0} and {b - e1} ms)");

        Check(FrameSync.FrameAdvanced(5, 6) && !FrameSync.FrameAdvanced(6, 6) && FrameSync.FrameAdvanced(FrameSync.NoFrame, 0) && FrameSync.FrameAdvanced(9, 2),
            "A frame counter change is a new frame (also the first one and a restarted counter); the same value is not");
        Check(!FrameSync.TimerShouldRun(1000, 990) && !FrameSync.TimerShouldRun(1000, 975) && FrameSync.TimerShouldRun(1000, 974) && FrameSync.TimerShouldRun(1000, 0),
            "The fallback timer stays quiet for 25 ms after a frame tick, then takes over (and runs when no frame tick ever ran)");

        var gate = new FramePostGate();
        bool first = gate.TryEnter(), second = gate.TryEnter(), busy = gate.Busy;
        gate.Exit();
        bool third = gate.TryEnter(), fourth = gate.TryEnter();
        gate.Exit();
        Check(first && !second && busy && third && !fourth && !gate.Busy, "The post gate lets one tick wait or run at a time and frees up on Exit");

        int entered = 0;
        var gate2 = new FramePostGate();
        Parallel.For(0, 64, _ => { if (gate2.TryEnter()) Interlocked.Increment(ref entered); });
        Check(entered == 1, "Many threads racing for the post gate: exactly one gets in");
    }

    [System.Runtime.InteropServices.DllImport("winmm.dll", ExactSpelling = true, EntryPoint = "timeBeginPeriod")]
    private static extern uint TimerTestBeginPeriod(uint milliseconds);
    [System.Runtime.InteropServices.DllImport("winmm.dll", ExactSpelling = true, EntryPoint = "timeEndPeriod")]
    private static extern uint TimerTestEndPeriod(uint milliseconds);

    // Windows 11 ignores timeBeginPeriod(1) for a minimized window unless the process opted out: Thread.Sleep(1) would take 15.5 ms and the frame pump run at 64 Hz.
    private static void TestTimerResolution()
    {
        bool applied = TimerResolution.Apply();
        Check(applied == TimerResolution.Applied, $"TimerResolution.Apply never throws and reports its result ({applied})");
        if (!applied)
        {
            Check(true, "TimerResolution: the opt-out is not available on this Windows (Apply returned false), the minimized sleep check is skipped");
            return;
        }
        using var form = new Form { ShowInTaskbar = false, Text = "timer resolution test" };
        form.Show();
        form.WindowState = FormWindowState.Minimized;
        Application.DoEvents();
        double average = double.NaN;
        var worker = Task.Run(() =>
        {
            TimerTestBeginPeriod(1);
            try
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                int sleeps = 0;
                while (watch.ElapsedMilliseconds < 400) { Thread.Sleep(1); sleeps++; }
                average = watch.Elapsed.TotalMilliseconds / sleeps;
            }
            finally { TimerTestEndPeriod(1); }
        });
        while (!worker.IsCompleted) { Application.DoEvents(); Thread.Sleep(5); }
        worker.Wait();
        form.Close();
        Check(average < 5, $"TimerResolution: with the window minimized Thread.Sleep(1) takes {average:0.0} ms on average (limit 5 ms; 15.5 ms without the opt-out)");
    }
}
