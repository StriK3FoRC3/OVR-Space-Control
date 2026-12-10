// Program: self-test checks for the wrist accent gate (textures follow the accent at most every 200 ms) and the wrist retry timing (3 s after a failure).
internal static partial class Program
{
    private static void TestWristAccentGate()
    {
        var gate = new WristAccentGate();
        Check(gate.Version(5, 1000) == 5 && gate.Version(5, 1001) == 5, "The wrist accent gate adopts the first value at once and keeps the same value");
        Check(gate.Version(6, 1199) == 5 && gate.Version(6, 1200) == 6, "A change 199 ms after the last adopted change is held, at 200 ms it is adopted");

        var burst = new WristAccentGate();
        int adopted = 0, last = burst.Version(100, 0);
        long t;
        int version = 100;
        for (t = 11; t <= 2000; t += 11)
        {
            version++;
            int shown = burst.Version(version, t);
            if (shown != last) { adopted++; last = shown; }
        }
        long end = t - 11;
        long shownAt = end;
        while (burst.Version(version, shownAt) != version && shownAt < end + 1000) shownAt++;
        Check(adopted <= 11 && adopted >= 8 && burst.Version(version, shownAt) == version && shownAt - end <= WristAccentGate.MinIntervalMs,
            "A 2 second accent burst gives at most 11 wrist texture changes and the last value shows within 200 ms");

        var quiet = new WristAccentGate();
        quiet.Version(1, 0);
        Check(quiet.Version(2, 60000) == 2, "A single change after a long quiet time is adopted at once");

        var retry = new WristRetry();
        Check(retry.MayRun(0), "The wrist menu runs when it has not failed");
        retry.Fail(10000);
        Check(!retry.MayRun(10000) && !retry.MayRun(12999) && retry.MayRun(13000), "After a wrist failure the retry waits 3000 ms, then runs");
        retry.Fail(13000);
        Check(!retry.MayRun(15999) && retry.MayRun(16000), "A second failure waits again");
        retry.Clear();
        Check(retry.MayRun(16001), "A worked retry clears the wait");
    }
}
