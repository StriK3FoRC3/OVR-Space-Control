// Program entry point: Main, the --probe diagnostic and RunDiagnostic (previews and self-tests live in Program.Previews.cs / Program.SelfTests*.cs).
internal static partial class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--self-test", var testOutput])
            return RunDiagnostic(testOutput, Test);
        if (args is ["--preview-ui", var folder])
            return PreviewUi(folder);
        if (args is ["--bench-ui", var benchOutput])
            return BenchUi(benchOutput);
        if (args is ["--probe", var probeOutput])
            return RunDiagnostic(probeOutput, () =>
            {
                using var vr = new OpenVr();
                var calibration = vr.ReadCalibration();
                var (action, reset, _, _) = vr.ReadControls();
                var (head, _) = vr.Poses(action.Origin);
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    vr.RefreshBindingLabels(AppClock.Ms);
                    if (vr.BindingLabels is { Action: not null, Reset: not null }) break;
                    if (attempt < 2) Thread.Sleep(1050);
                }
                return $"SteamVR connected. Calibration {vr.Calibration}, {calibration.Corners.Length / 4} boundary quads, " +
                    $"headset connected {head.Connected != 0}, headset tracking {head.Tracked}, " +
                    $"teleport action active {action.Active != 0}, reset action active {reset.Active != 0}. " +
                    $"Action binding: {vr.BindingLabels.Action ?? "unavailable"}. Reset binding: {vr.BindingLabels.Reset ?? "unavailable"}.";
            });

        LitPattern.Randomize();
        using var instance = new Mutex(true, "Local\\StriK3.OVRSpaceControl", out bool first);
        // A named event lets a second launch ask the running copy to show its window (it may sit in the tray).
        // "--steamvr" marks an automatic start by SteamVR, which must stay silent.
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\StriK3.OVRSpaceControl.Show");
        if (!first)
        {
            if (!args.Contains("--steamvr")) showSignal.Set();
            return 0;
        }
        ApplicationConfiguration.Initialize();
        // Anything that escapes the app's own handlers goes to the debug log (a no-op while debug logging is off).
        // Rate limited: an exception in a paint or timer handler can repeat many times a second.
        Application.ThreadException += (_, error) => DebugLog.ErrorLimited("Unhandled UI thread exception", error.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, error) =>
        {
            var exception = error.ExceptionObject as Exception ?? new InvalidOperationException(error.ExceptionObject?.ToString());
            DebugLog.Error(error.IsTerminating ? "Unhandled exception (the app is closing)" : "Unhandled exception", exception);
            if (error.IsTerminating) DebugLog.Fatal("Unhandled exception (the app is closing)", exception); // logs\crash.log, also with debug logging off
        };
        TaskScheduler.UnobservedTaskException += (_, error) => DebugLog.Error("Unobserved task exception", error.Exception);
        PatternClock.Live = true; // only the running app moves the lit patterns (self-tests and previews stay at time 0)
        bool timerOptOut = TimerResolution.Apply(); // before the window: a minimized window must keep the 1 ms timer period
        MainWindow window;
        try { window = new MainWindow(); }
        catch (Exception exception)
        {
            DebugLog.Fatal("The main window could not be created", exception);
            throw;
        }
        DebugLog.Write("Timer", timerOptOut ? "Timer resolution opt-out applied (1 ms period kept while minimized)" : "Timer resolution opt-out not available on this Windows");
        var listener = ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) => window.ShowFromSecondLaunch(), null, Timeout.Infinite, executeOnlyOnce: false);
        Application.Run(window);
        listener.Unregister(null);
        return 0;
    }

    private static int RunDiagnostic(string output, Func<string> run)
    {
        try
        {
            File.WriteAllText(output, run());
            return 0;
        }
        catch (Exception exception)
        {
            try { File.WriteAllText(output, exception.ToString()); }
            catch { Console.Error.WriteLine(exception); }
            return 1;
        }
    }
}
