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
            nextConnectAttempt = Environment.TickCount64 + 3000;
        }
        if (!closing) RefreshPanel();
    }

    private static bool SteamVrServerRunning()
    {
        using var current = System.Diagnostics.Process.GetCurrentProcess();
        bool running = false;
        foreach (var process in System.Diagnostics.Process.GetProcessesByName("vrserver"))
        {
            using (process)
            {
                try { running |= process.SessionId == current.SessionId && !process.HasExited; }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { return true; }
            }
        }
        return running;
    }

    private void RefreshPanel()
    {
        long now = Environment.TickCount64;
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
            if (vr is not null && space is not null && mode == TeleportMode.Custom && activePattern is null && !settingsOpen)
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
        panel.Render(next);
        screen.Invalidate();
        dashboardDirty = true;
        rendered = next;
    }

    private void UploadPanel()
    {
        Rectangle bounds = vrPointer is Point position ? DashboardPanel.HitTarget(position, State).Bounds : Rectangle.Empty;
        long now = Environment.TickCount64;
        if (bounds != hoverBounds)
        {
            hoverBounds = bounds;
            hoverStarted = now;
        }
        byte opacity = HoverOpacity(bounds, now - hoverStarted);
        var pointer = new DashboardPointerFrame(vrPointer, bounds, opacity);
        if (!dashboardDirty && pointer == uploadedPointer) return;
        vr!.UploadDashboard(panel.CopyBgra(pointer));
        dashboardDirty = false;
        uploadedPointer = pointer;
    }

    private void HideTarget()
    {
        vr?.Preview(null);
        if (!recording) vr?.ShowCustomGuide(null, null);
        shownTarget = null;
    }

    private void CancelAction()
    {
        flyStarted = hoverTick = bobSample = 0;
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
        rotationDriver.Reset();
        rotationDriver.SetFlip(SpaceFlip.None);
        rotationDriver.SetStickInvert(false);
        australian.Stop();
        australianReturning = false;
        if (closing) timer.Stop();
        vrPointer = null;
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
            vr?.Dispose();
            vr = null;
            space = null;
            dashboardAvailable = false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            rotationDriver.Dispose();
            tray.Dispose();
            trayMenu.Dispose();
            timer.Dispose();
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
