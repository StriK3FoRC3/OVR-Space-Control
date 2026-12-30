// Core: SteamVrSession (what counts as a running SteamVR: vrserver AND vrmonitor, never a bare vrserver); no OpenVR or WinForms.
internal static class SteamVrSession
{
    /// <summary>A bare vrserver without vrmonitor is a short-lived helper other tools start through OpenVR; connecting to it makes SteamVR start fully.</summary>
    internal static bool IsSession(bool server, bool monitor) => server && monitor;

    /// <summary>Whether a session has been seen (once true it stays true). <paramref name="monitor"/> is only asked when needed: it snapshots the process table.</summary>
    internal static bool Seen(bool seen, bool server, Func<bool> monitor) => seen || (server && monitor());

    /// <summary>True when vrmonitor runs in this Windows session.</summary>
    internal static bool MonitorRunning()
    {
        using var current = System.Diagnostics.Process.GetCurrentProcess();
        bool running = false;
        foreach (var process in System.Diagnostics.Process.GetProcessesByName("vrmonitor"))
        {
            using (process)
            {
                try
                {
                    if (process.SessionId == current.SessionId && !process.HasExited) running = true;
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { running = true; }
            }
        }
        return running;
    }
}
