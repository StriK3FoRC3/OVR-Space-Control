// Main window: driver registration, SteamVR connect/disconnect, panel refresh/upload, dispose.
using System.Numerics;

internal sealed partial class MainWindow : Form
{
    private async Task ChangeDriverRegistration(bool remove, bool firstLaunch = false)
    {
        await rotationDriver.ChangeRegistration(remove, firstLaunch);
        if (!closing && !IsDisposed) RefreshPanel();
    }

    private void ResetPlaySpace()
    {
        EndSpaceTurn();
        CancelAction();
        CancelDriverLevel();
        rotationDriver.Reset();
        ready = status = space?.Reset() ?? "Play space is already at its original position.";
        displayedOffset = Vector3.Zero;
    }

    private async Task ConnectAsync()
    {
        connecting = true;
        RefreshPanel();
        var connection = Task.Run(() =>
        {
            var runtime = new OpenVr();
            try
            {
                var playSpace = new PlaySpace(runtime);
                return (Runtime: runtime, Space: playSpace, Status: playSpace.Reset() ?? "");
            }
            catch
            {
                runtime.Dispose();
                throw;
            }
        });

        try
        {
            if (await Task.WhenAny(connection, Task.Delay(TimeSpan.FromSeconds(5))) != connection && !closing)
            {
                connectionStatus = "SteamVR is taking longer than expected to respond.";
                RefreshPanel();
            }
            var result = await connection;
            if (closing)
            {
                result.Runtime.Dispose();
                return;
            }
            vr = result.Runtime;
            SetFrameSource(vr);
            EnsureFramePump();
            autoLaunch = vr.GetAutoLaunch();
            space = result.Space;
            ready = status = result.Status;
            try
            {
                vr.CreateDashboard();
                dashboardAvailable = true;
                RefreshPanel();
                dashboardDirty = true;
                UploadPanel();
            }
            catch (Exception exception)
            {
                dashboardAvailable = false;
                ready = status = exception.Message;
                DebugLog.Error("Dashboard overlay could not be created", exception);
            }
            debugConnectFailure = null;
            if (DebugLog.Enabled) LogSnapshot("Connected to SteamVR");
            timer.Start();
        }
        catch (Exception exception)
        {
            if (closing) return;
            connectionStatus = string.IsNullOrWhiteSpace(exception.Message) ? "Waiting for SteamVR." : exception.Message;
            // Only when the reason changes: while SteamVR starts this fails every few seconds.
            if (DebugLog.Enabled && connectionStatus != debugConnectFailure) { debugConnectFailure = connectionStatus; DebugLog.Error("Could not connect to SteamVR", exception); }
        }
        finally
        {
            connecting = false;
            nextConnectAttempt = AppClock.Ms + 3000;
        }
        if (!closing) RefreshPanel();
    }

    // The vrserver process once found: later checks only ask it HasExited instead of snapshotting the whole process table on the UI thread.
    private System.Diagnostics.Process? vrServerProcess;

    private bool SteamVrServerRunning()
    {
        if (vrServerProcess is not null)
        {
            try
            {
                if (!vrServerProcess.HasExited) return true;
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { return true; }
            vrServerProcess.Dispose();
            vrServerProcess = null;
        }
        using var current = System.Diagnostics.Process.GetCurrentProcess();
        bool running = false;
        foreach (var process in System.Diagnostics.Process.GetProcessesByName("vrserver"))
        {
            bool keep = false;
            try
            {
                if (process.SessionId == current.SessionId && !process.HasExited)
                {
                    running = true;
                    if (vrServerProcess is null) vrServerProcess = process;
                    keep = ReferenceEquals(vrServerProcess, process);
                }
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { running = true; }
            if (!keep) process.Dispose();
        }
        return running;
    }

    /// <summary>
    /// Whether anything shows the panel image: the SteamVR dashboard, or the desktop window (shown and not minimized). With no SteamVR connection
    /// (self-tests, previews) it is always drawn. While nothing shows it the render is skipped; it draws on the first refresh after it is shown again.
    /// </summary>
    internal static bool PanelVisible(bool vrConnected, bool windowShown, Func<bool> dashboardVisible) => !vrConnected || windowShown || dashboardVisible();

    private void RefreshPanel()
    {
        long now = AppClock.Ms;
        if (now >= nextOffsetSample)
        {
            displayedRotation = null;
            headsetPose = null;
            if (space is not null)
            {
                var (translation, rotation) = rotationDriver.ReadOffset();
                var applied = space.AppliedPose(translation, rotation);
                displayedOffset = RoundPose(applied.Position, 2);
                float degrees = 180f / MathF.PI;
                displayedRotation = RoundPose(new Vector3(
                    MathF.Asin(Math.Clamp(applied.Forward.Y, -1, 1)),
                    PlaySpace.Heading(applied), MathF.Atan2(applied.YX, applied.YY)) * degrees, 1);
            }
            if (vr is not null && space is not null && mode == TeleportMode.Custom && activePattern is null && !settingsOpen && !infoOpen && !GimmicksViewOpen)
            {
                var head = vr.RawHeadPose();
                if (head.Tracked)
                {
                    var standing = space.StandingPose(head.Matrix);
                    var position = standing.Position;
                    var angles = PlaySpace.HeadAngles(standing) * (180f / MathF.PI);
                    headsetPose = $"Headset   X {position.X:0.###}   Y {position.Y:0.###}   Z {position.Z:0.###} m\n" +
                        $"Yaw {angles.Y:0.###}°   Pitch {angles.X:0.###}°   Roll {angles.Z:0.###}°";
                }
            }
            nextOffsetSample = now + 100;
        }
        if (vr is null) headsetPose = null;
        var next = State;
        if (next == rendered) return;
        bool windowShown = Visible && WindowState != FormWindowState.Minimized;
        if (!PanelVisible(vr is not null, windowShown, () => vr!.DashboardVisible)) return;
        panel.Render(next);
        screen.Invalidate();
        dashboardDirty = true;
        rendered = next;
    }

    private void UploadPanel()
    {
        Rectangle bounds = vrPointer is Point position ? DashboardPanel.HitTarget(position, State).Bounds : Rectangle.Empty;
        long now = AppClock.Ms;
        if (bounds != hoverBounds)
        {
            hoverBounds = bounds;
            hoverStarted = now;
        }
        byte opacity = HoverOpacity(bounds, now - hoverStarted);
        var pointer = new DashboardPointerFrame(vrPointer, bounds, opacity);
        if (!dashboardDirty && pointer == uploadedPointer) return;
        // Only the laser ring or the hover fade changed: at most ~30 uploads a second (each is a 3 MB copy and a GPU wait on the UI thread).
        if (!dashboardDirty && now - lastDashboardUpload < PointerUploadMs) return;
        vr!.UploadDashboard(panel.CopyBgra(pointer));
        dashboardDirty = false;
        uploadedPointer = pointer;
        lastDashboardUpload = now;
    }

    private const int PointerUploadMs = 33;
    private long lastDashboardUpload;

    private void HideTarget()
    {
        vr?.Preview(null);
        if (!recording) vr?.ShowCustomGuide(null, null);
        shownTarget = null;
    }

    private void CancelAction()
    {
        flyStarted = hoverTick = bobSample = 0;
        flightInDriver = glideActive = false;
        flightMotionKind = 0;
        rotationDriver.StopFlight();
        flightResumeWeight = 0;
        previousMomentum = Vector3.Zero;
        dragTranslationRemainder = Vector3.Zero;
        routingDrag = false;
        spaceDragFalling = false;
        if (flight3D && mode == TeleportMode.Fly && rotationDriver.Holding) rotationDriver.Finish(false);
        else rotationDriver.StopMotion();
        if (pattern is not null) ready = mode == TeleportMode.Sweep ? "Sweep stopped." : "Circle stopped.";
        if (customPlayback is not null) ready = "Pattern stopped.";
        if (drag.HasValue) ready = "Space Drag released.";
        if (normalTransition.HasValue) ready = "Smooth transition stopped.";
        normalTransition = null;
        pattern = null;
        customPlayback = null;
        if ((mode == TeleportMode.ControllerTurn || mode == TeleportMode.Custom && editorDrag3D) && drag is { } cancelled) space?.RestorePreview(cancelled.Anchor);
        drag = null;
        gesture.Cancel();

        HideTarget();
    }

    private void Disconnect()
    {
        CancelDriverLevel();
        rotationDriver.Reset();
        rotationDriver.SetFlip(SpaceFlip.None);
        rotationDriver.SetStickInvert(false);
        ReleaseDriverLock();
        australian.Stop();
        australianReturning = false;
        spiderman.Stop();
        spidermanReturning = false;
        if (closing) timer.Stop();
        vrPointer = null;
        (stickCaptured, turnWasActive, stickPending, lastDelivered, undeliveredSince) = (false, false, false, false, 0);
        repeatedStep = DashboardAction.None;
        try
        {
            EndSpaceTurn();
            CancelAction();
            space?.EndPreview();
        }
        catch (Exception exception)
        {
            status = exception.Message;
            DebugLog.Error("Cleanup while disconnecting failed", exception);
        }
        finally
        {
            if (vr is not null) DebugLog.Write("SteamVR", "Disconnected");
            SetFrameSource(null);
            vr?.Dispose();
            vr = null;
            wallsSent = spidermanWallsSent = null;
            space = null;
            dashboardAvailable = false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopFramePump();
            rotationDriver.Dispose();
            tray.Dispose();
            trayMenu.Dispose();
            timer.Dispose();
            vrServerProcess?.Dispose();
            screen.Image = null;
            panel.Dispose();
        }
        base.Dispose(disposing);
    }

    private void Run(Action action)
    {
        try { action(); }
        catch (Exception exception)
        {
            DebugLog.ErrorLimited("Error in the main loop", exception);
            try { EndSpaceTurn(); CancelAction(); }
            catch (InvalidOperationException) { shownTarget = null; }
            ready = status = exception.Message;
        }
        if (!closing) RefreshPanel();
    }
}
