// TimerResolution: opts the process out of Windows 11's timer slowdown (a minimized or covered window ignores timeBeginPeriod(1), so Thread.Sleep(1) takes 15.5 ms).
using System.Runtime.InteropServices;

internal static class TimerResolution
{
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessPowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(nint process, int informationClass, ref ProcessPowerThrottlingState information, int size);

    private const int ProcessPowerThrottling = 4;
    private const uint CurrentVersion = 1;
    private const uint IgnoreTimerResolution = 4; // PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION

    /// <summary>The result of the last <see cref="Apply"/>: true when Windows accepted the opt-out.</summary>
    public static bool Applied { get; private set; }

    /// <summary>Asks Windows to honour this process's timer period even while its windows are hidden. False on older Windows; never throws.</summary>
    public static bool Apply()
    {
        try
        {
            // StateMask 0 with the control bit set = "never throttle the timer resolution".
            var state = new ProcessPowerThrottlingState { Version = CurrentVersion, ControlMask = IgnoreTimerResolution, StateMask = 0 };
            Applied = SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, ref state, Marshal.SizeOf<ProcessPowerThrottlingState>());
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException)
        {
            Applied = false;
        }
        return Applied;
    }

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentProcess();
}
