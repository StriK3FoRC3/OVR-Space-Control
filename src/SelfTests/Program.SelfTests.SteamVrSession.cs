// Program: self-test checks for what counts as a running SteamVR (SteamVrSession: vrserver AND vrmonitor); pure, no real processes.
internal static partial class Program
{
    private static void TestSteamVrSession()
    {
        Check(SteamVrSession.IsSession(true, true), "vrserver with vrmonitor is a session");
        Check(!SteamVrSession.IsSession(true, false), "A bare vrserver is not a session");
        Check(!SteamVrSession.IsSession(false, true), "vrmonitor without vrserver is not a session");
        Check(!SteamVrSession.IsSession(false, false), "Neither process is not a session");

        int calls = 0;
        Func<bool> With(bool monitor) => () => { calls++; return monitor; };

        Check(!SteamVrSession.Seen(false, true, With(false)), "A bare vrserver is not seen as SteamVR");
        Check(SteamVrSession.Seen(false, true, With(true)), "vrserver with vrmonitor is seen as SteamVR");
        calls = 0;
        Check(!SteamVrSession.Seen(false, false, With(true)) && calls == 0, "Without vrserver nothing is seen and vrmonitor is not looked up");
        Check(SteamVrSession.Seen(true, true, With(false)) && calls == 0, "A session once seen stays seen and vrmonitor is not looked up");
        Check(SteamVrSession.Seen(true, false, With(false)) && calls == 0, "A session stays seen when both processes are gone");
    }
}
