// Debug report and log export.
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

// Debug logging and log export for the main window (Settings > Debug); the page itself is drawn by DashboardPanel.
internal sealed partial class MainWindow
{
    // These stay plain fields so the panel state compares equal between ticks (see State).
    private bool debugLogging, debugPageOpen, debugExporting;
    private string? debugStatus;
    private TeleportMode debugMode;
    private string? debugSeenStatus, debugMotion, debugConnectFailure;
    private long debugNextSample;
    private long debugRateAt, debugRateFrames, debugRateTimers;
    private readonly long[] debugWarnedAt = new long[4];
    private DriverDiagnostics? debugPrevious;
    private bool debugActionHeld, debugResetHeld;

    private void SetDebugLogging(bool on)
    {
        if (on == debugLogging) return;
        if (!on) DebugLog.Write("Log", "Debug logging turned off");
        debugLogging = on;
        DebugLog.SetEnabled(on);
        if (on) LogSnapshot("Debug logging turned on");
    }

    /// <summary>The system and app snapshot: written to the log on enable and on each connect, and as system-info.txt in the export.</summary>
    private string BuildSystemInfo()
    {
        var text = new StringBuilder();
        var ci = CultureInfo.InvariantCulture;
        text.AppendLine(string.Create(ci, $"OVR Space Control snapshot {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}"));
        var assembly = Assembly.GetExecutingAssembly();
        text.AppendLine($"App: version {assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? assembly.GetName().Version?.ToString()}, " +
            $"{RuntimeInformation.ProcessArchitecture}, folder {AppContext.BaseDirectory}");
        text.AppendLine($"OS: {RuntimeInformation.OSDescription} (Windows {Environment.OSVersion.Version}), 64-bit OS {Environment.Is64BitOperatingSystem}");
        text.AppendLine($".NET: {RuntimeInformation.FrameworkDescription}");
        text.AppendLine(OpenVr.DescribeRuntime());
        text.AppendLine($"SteamVR connection: connected {vr is not null}, status \"{connectionStatus}\", dashboard overlay {dashboardAvailable}");
        if (vr is not null)
        {
            text.AppendLine($"Tracking: head poses are read in the standing universe (1) and the raw universe (2); chaperone calibration state {vr.Calibration}");
            text.AppendLine($"Binding labels: action {vr.BindingLabels.Action ?? "unavailable"}, reset {vr.BindingLabels.Reset ?? "unavailable"}, boost {vr.BindingLabels.Boost ?? "unavailable"}");
            text.AppendLine("Devices:");
            text.Append(vr.DescribeDevices());
        }
        string dll = Path.Combine(AppContext.BaseDirectory, "SteamVR", "driver", "bin", "win64", "driver_OVRSpaceControl.dll");
        text.AppendLine($"Driver: registered {rotationDriver.Registered}, ready {rotationDriver.Ready}, busy {rotationDriver.Busy}, install message \"{rotationDriver.InstallMessage}\"");
        text.AppendLine(File.Exists(dll)
            ? string.Create(ci, $"Bundled driver DLL: {new FileInfo(dll).Length} bytes, written {File.GetLastWriteTime(dll):yyyy-MM-dd HH:mm:ss}")
            : "Bundled driver DLL: missing");
        text.AppendLine($"Driver registrations: {string.Join("; ", RotationDriver.RegisteredDriverFolders())}");
        text.AppendLine(rotationDriver.Connected
            ? $"Driver channel {rotationDriver.Channel}: view {rotationDriver.ViewSize} bytes, server pid {rotationDriver.ServerPid}, command {rotationDriver.Command}, " +
              $"display correction required {rotationDriver.RequiresDisplayCorrection}, last display correction {(rotationDriver.DisplayFrameAgeMs is long age ? age + " ms ago" : "never")}"
            : $"Driver channel {rotationDriver.Channel}: not connected (SteamVR not running or the driver is not loaded)");
        text.AppendLine(rotationDriver.Connected ? "Driver diagnostics: " + (rotationDriver.ReadDiagnostics()?.ToString() ?? RotationDriver.DiagnosticsUnavailable) : "Driver diagnostics: not connected");
        var flightOffset = rotationDriver.ReadFlightOffset();
        text.AppendLine(string.Create(ci, $"Flight motion: in the driver {rotationDriver.SupportsFlight}, driver offset ({flightOffset.X:0.000}, {flightOffset.Y:0.000}, {flightOffset.Z:0.000})"));
        text.AppendLine($"Spiderman mode: on {spidermanMode}, turned {spiderman.Active}, walls {spidermanWalls.Count}, wall {(spiderman.Active ? spiderman.Wall + 1 : 0)}, surface {(!spiderman.Active ? "none" : spiderman.OnFloor ? "floor" : spiderman.OnCeiling ? "ceiling" : "wall")}, ceiling {(spidermanCeilingOff ? "off" : ceilingCm + " cm")}, flip time {spidermanFlipMs} ms, gravity delay {spidermanGravityDelayMs} ms, standing height {spiderman.RestDistance:0.00} m");
        text.AppendLine($"Thumbstick inversion: driver supports it {rotationDriver.SupportsStickInvert}, stick axes found by the driver {rotationDriver.StickHandles}, invert toggle {australianInvertLeftRight}, inverted now {rotationDriver.StickInverted}");
        text.AppendLine($"Thumbstick lock: driver supports it {rotationDriver.SupportsStickBlock}, locked now {rotationDriver.StickBlocked}");
        var band = rotationDriver.ReadBand();
        text.AppendLine($"Rubber Band: on {rubberBandMode}, running {RubberBandNow}, driver supports it {rotationDriver.SupportsBand}, driver state {band.State} (0 off, 1 held, 2 returning, 3 at rest, 4 paused), epoch {rubberBandEpoch}, driver ack {band.AckEpoch}, floor limit {rubberBandFloorLimit.ToString("0.000", ci)} m, strength {rubberBandStrength} %, return rotation {rubberBandReturnRotation}, rotation resistance {rubberBandTurnResistance} %");
        var freeze = rotationDriver.ReadFreeze();
        text.AppendLine(string.Create(ci, $"Freeze: on {freezeMode}, running {FreezeNow}, driver supports it {rotationDriver.SupportsFreeze}, height too {freezeHeight}, epoch {freezeEpoch}, driver ack {freeze.AckEpoch}, shift ({freeze.Shift.X:0.000}, {freeze.Shift.Y:0.000}, {freeze.Shift.Z:0.000}) m, trackers {freezeTrackers}, held devices 0x{freezeWritten?.Devices ?? 0:X}, driver holds devices {rotationDriver.SupportsFreezeDevices}, paused by dashboard {freezeMode && DashboardVisibleNow()}"));
        var swing = rotationDriver.ReadSwing();
        text.AppendLine(string.Create(ci, $"Swing: on {swingMode}, settling {swingSettling}, driver supports it {rotationDriver.SupportsSwing}, epoch {swingEpoch}, driver ack {swing.AckEpoch}, driver state {swing.State} (0 off, 1 swinging, 2 settling, 3 at rest, 4 paused), angle {swing.Angle:0.000} rad, rate {swing.Rate:0.000} rad/s, pivot height {swingPivotCm} cm, boost {swingBoostPercent} %, brake {swingBrakePercent} %"));
        text.AppendLine(string.Create(ci, $"Swing kick: on {swingKick}, feet {(kickFeet.Length == 0 ? "none" : string.Join("/", kickFeet) + (kickFeetByRole ? " by role" : " by height"))}, last speed {kickDetector.Speed:0.00} m/s"));
        text.AppendLine(string.Create(ci, $"Reset offset: picked slot {resetOffsetSlot}, slots {string.Join("/", resetOffsetCm)} cm, picked height {ResetOffsetMetersNow:0.00} m, flip rule {ResetOffsetFlipOn}, last reset height (resetRaiseApplied) {resetRaiseApplied:0.00} m, " +
            $"advanced {resetOffsetAdvanced}, offset from {(resetOffsetFromHeadset ? "headset" : "center")}, X {string.Join("/", resetOffsetXCm)} cm, Z {string.Join("/", resetOffsetZCm)} cm, yaw {string.Join("/", resetOffsetYawDeg)}, pitch {string.Join("/", resetOffsetPitchDeg)}, roll {string.Join("/", resetOffsetRollDeg)} deg, picked pose {ResetOffsetPoseNow}"));
        text.AppendLine($"Mode: {mode}, enabled {teleportEnabled}, status \"{status}\"");
        text.AppendLine("Settings: " + SettingsFile.ToCompactJson(CurrentSettings));
        return text.ToString();
    }

    private void LogSnapshot(string reason)
    {
        try { DebugLog.Block("Snapshot", reason, BuildSystemInfo()); }
        catch (Exception ex) { DebugLog.Error("Could not build the system snapshot", ex); }
    }

    private void LogInputs(DigitalAction action, DigitalAction reset)
    {
        if (action.Held != debugActionHeld)
        {
            debugActionHeld = action.Held;
            DebugLog.Write("Input", action.Held ? $"Action pressed (mode {mode}, device {vr!.ControllerIndex(action.Origin)})" : $"Action released (mode {mode})");
        }
        if (reset.Held != debugResetHeld)
        {
            debugResetHeld = reset.Held;
            DebugLog.Write("Input", reset.Held ? $"Reset pressed (mode {mode})" : $"Reset released (mode {mode})");
        }
    }

    /// <summary>Called every tick while logging is on: cheap change detection, plus a 2 Hz sample only during a drag, flight or turn.</summary>
    private void DebugTick()
    {
        long now = AppClock.Ms;
        LogTickRate(now);
        if (mode != debugMode)
        {
            DebugLog.Write("Mode", $"{debugMode} -> {mode}");
            debugMode = mode;
        }
        if (!ReferenceEquals(status, debugSeenStatus) && status != debugSeenStatus)
        {
            debugSeenStatus = status;
            DebugLog.Write("Status", status);
        }
        string? motion = drag.HasValue ? "drag" : flyStarted != 0 ? "fly" : rotationDriver.Holding ? "driver-hold" : spaceDragFalling ? "glide" : null;
        if (motion != debugMotion)
        {
            DebugLog.Write("Motion", motion is null ? $"{debugMotion} ended" : debugMotion is null ? $"{motion} started" : $"{debugMotion} -> {motion}");
            debugMotion = motion;
            if (motion is null) debugPrevious = null;
        }
        if (motion is null || now < debugNextSample) return;
        debugNextSample = now + 500;
        LogSample(motion, now);
    }

    /// <summary>About every 10 s: ticks per second and how many came from the frame pump versus the fallback timer.</summary>
    private void LogTickRate(long now)
    {
        if (debugRateAt == 0 || now - debugRateAt > 60000) { (debugRateAt, debugRateFrames, debugRateTimers) = (now, frameTicks, timerTicks); return; }
        if (now - debugRateAt < 10000) return;
        long frames = frameTicks - debugRateFrames, timers = timerTicks - debugRateTimers;
        double seconds = (now - debugRateAt) / 1000.0;
        DebugLog.Write("Ticks", string.Create(CultureInfo.InvariantCulture, $"{(frames + timers) / seconds:0.0} ticks/s over {seconds:0.0} s: {frames} from the frame pump, {timers} from the fallback timer"));
        (debugRateAt, debugRateFrames, debugRateTimers) = (now, frameTicks, timerTicks);
    }

    private void LogSample(string motion, long now)
    {
        var ci = CultureInfo.InvariantCulture;
        var head = vr!.RawHeadPose();
        var (driverShift, driverTurn) = rotationDriver.ReadOffset();
        var appShift = space!.Offset;
        var diag = rotationDriver.ReadDiagnostics();
        string counters = "diagnostics unavailable (old driver, restart SteamVR)";
        if (diag is { } d)
        {
            var p = debugPrevious ?? d;
            counters = $"deltas hmdPoses +{d.HmdPoseUpdates - p.HmdPoseUpdates}, otherPoses +{d.OtherPoseUpdates - p.OtherPoseUpdates}, displaySubmits +{d.DisplaySubmits - p.DisplaySubmits}, " +
                $"displayMatched +{d.DisplayMatched - p.DisplayMatched}, displayCorrected +{d.DisplayCorrected - p.DisplayCorrected} (totals {d.HmdPoseUpdates}/{d.DisplaySubmits}/{d.DisplayCorrected})";
        }
        DebugLog.Write("Sample", string.Create(ci,
            $"mode {mode}, {motion}, command {rotationDriver.Command}, app offset ({appShift.X:0.000}, {appShift.Y:0.000}, {appShift.Z:0.000}), " +
            $"driver poseOffset ({driverShift.X:0.000}, {driverShift.Y:0.000}, {driverShift.Z:0.000}) rot ({driverTurn.X:0.000}, {driverTurn.Y:0.000}, {driverTurn.Z:0.000}, {driverTurn.W:0.000}), " +
            $"raw HMD ({head.Matrix.TX:0.000}, {head.Matrix.TY:0.000}, {head.Matrix.TZ:0.000}) tracking result {head.TrackingResult} valid {head.Valid} connected {head.Connected}, " +
            $"displayFrame age {(rotationDriver.DisplayFrameAgeMs is long age ? age + " ms" : "never")}, requiresDisplayCorrection {rotationDriver.RequiresDisplayCorrection}, {counters}"));
        if (diag is { } current)
        {
            bool offset = appShift.LengthSquared() > 1e-5f || driverShift.LengthSquared() > 1e-5f || MathF.Abs(driverTurn.W) < .99999f;
            if (offset && debugPrevious is { } before)
            {
                if (current.HmdPoseUpdates == before.HmdPoseUpdates)
                    Warn(0, now, $"The play space offset is non-zero but the driver's HMD pose counter is not increasing (stuck at {current.HmdPoseUpdates}). The driver is not seeing headset poses, so the real headset pose will not follow the offset.");
                if (current.DisplayHook && current.DisplaySubmits > before.DisplaySubmits && current.DisplayMatched == before.DisplayMatched)
                    Warn(1, now, $"The display hook sees eye poses ({current.DisplaySubmits - before.DisplaySubmits} new) but none match the moved headset, so none are corrected. The image and the headset pose can disagree.");
            }
            // A wrapper driver's display is not a streaming module by name; the driver still says the headset needs correction.
            bool needsCorrection = current.StreamingDisplay || rotationDriver.RequiresDisplayCorrection;
            if (!needsCorrection && current.DisplayModule.Length > 0 && current.DisplayCorrected == 0)
                Warn(2, now, $"The headset's DirectMode display ({current.DisplayModule}, headset driver {(current.HmdModule.Length > 0 ? current.HmdModule : "unknown")}) is not a known streaming driver (vrlink/oculus) and no eye pose has been corrected during this drag or flight. " +
                    "The rendered image may move while the real headset pose does not (or the reverse).");
            if (needsCorrection && !current.DisplayHook)
                Warn(3, now, $"The display ({current.DisplayModule}) needs correction, but the display hook is not installed.");
        }
        debugPrevious = diag;
    }

    /// <summary>One line per kind of warning, at most once every 10 seconds.</summary>
    private void Warn(int kind, long now, string message)
    {
        if (debugWarnedAt[kind] != 0 && now - debugWarnedAt[kind] < 10000) return;
        debugWarnedAt[kind] = now;
        DebugLog.Write("WARNING", message);
    }

    private async Task ExportLogs()
    {
        if (debugExporting) return;
        debugExporting = true;
        debugStatus = null;
        RefreshPanel();
        try
        {
            string info = BuildSystemInfo();
            string settingsPath = settingsFile?.FilePath ?? Path.Combine(AppContext.BaseDirectory, "settings.json");
            string[] driverFolders = RotationDriver.RegisteredDriverFolders();
            DebugLog.Write("Export", "Exporting logs");
            string path = await Task.Run(() => LogExport.Create(info, settingsPath, driverFolders));
            debugStatus = $"Logs saved to Desktop: {Path.GetFileName(path)}";
            DebugLog.Write("Export", debugStatus);
            try { LogExport.Reveal(path); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { DebugLog.Error("Could not open Explorer", ex); }
        }
        catch (Exception ex)
        {
            string reason = ex.Message.Length > 70 ? ex.Message[..70] + "..." : ex.Message;
            debugStatus = $"Could not export logs. {reason}";
            DebugLog.Error("Log export failed", ex);
        }
        finally
        {
            debugExporting = false;
            if (!closing && !IsDisposed) RefreshPanel();
        }
    }
}
