// Main window: driver registration, SteamVR connect/disconnect, panel refresh/upload, dispose.
using System.Numerics;

internal sealed partial class MainWindow : Form
{
    private async Task ChangeDriverRegistration(bool remove, bool firstLaunch = false)
    {
        await rotationDriver.ChangeRegistration(remove, firstLaunch);
        if (!closing && !IsDisposed) RefreshPanel();
    }

    /// <summary>
    /// The instant Reset. <paramref name="flightLanded"/>: a Smooth Reset flight just ended here; with it, or with an offset in the driver, the text says the space was restored.
    /// <paramref name="pose"/> (null = the picked Reset Offset slot now; a Smooth Reset passes the one it flew to, with <paramref name="slot"/> and <paramref name="tiltDropped"/> = it left the tilt out already): the level part goes
    /// to the calibration and the tilt (pitch, roll) to the driver in one SET (turn version 4), so no pose shows the cleared offset; without that driver the tilt is left out and the text says so.
    /// With Offset from: Headset the pose counts from the head as it is now (a Smooth Reset's pose brings the anchor it froze): read first, before anything below cancels or writes.
    /// </summary>
    private void ResetPlaySpace(bool flightLanded = false, ResetPose? pose = null, int slot = -1, bool tiltDropped = false)
    {
        ResetPose target = space is null ? ResetPose.None : (pose ?? (ResetFromHeadsetNow ? AnchoredNow(ResetOffsetPoseNow) : ResetOffsetPoseNow)).Sanitized(); // read once: the Reset Offset pose this Reset ends at (a Smooth Reset passes the one it flew to)
        int slotShown = slot >= 0 ? slot : resetOffsetSlot;
        if (swingMode) target = target.Level; // Swing keeps the view level: a slot's tilt is left out
        if (target.HasTilt && !ResetTiltDriverOk) (target, tiltDropped) = (target.Level, true);
        LogHeights(flightLanded ? "Smooth Reset landing" : "Reset pressed", target, slotShown);
        CancelSnapRoll(); // first: a roll must not land on the reset, or on any write below
        if (swingMode) TakeBackSwing(); // before the Reset: it arms again once the driver has seen it
        EndSpaceTurn();
        CancelAction();
        CancelDriverLevel();
        ReleaseBob(stop: true);
        ForgetBobPlace();
        bool driverHeldOffset = DriverHoldsOffset();
        string? restored;
        bool tilted = false;
        if (target.HasTilt)
        {
            // The band's old block goes first (it would pull back to the old anchor); the calibration is put back to the level part; then the driver's offset becomes the tilt about the start's centre in one pose.
            if (rubberBandMode) rotationDriver.StopBand();
            restored = space!.Reset(target.Level, flightLanded ? "Smooth Reset landing" : "Reset pressed");
            var start = (space.StartingCalibration ?? space.CurrentCalibration()).Origin; // as it is AFTER the Reset (a recenter may have moved it)
            var turn = target.DriverTurn(start);
            tilted = rotationDriver.ResetToOffset(snapRoller.NextEpoch(), turn.Axis, turn.Angle, turn.Point);
            if (tilted && DriverOffsetForTest is not null) DriverOffsetForTest = (turn.Translation, turn.Rotation);
            if (!tilted)
            {
                rotationDriver.Reset(); // the driver refused the SET: the level part only
                if (DriverOffsetForTest is not null) DriverOffsetForTest = (Vector3.Zero, Quaternion.Identity);
                (target, tiltDropped) = (target.Level, true);
            }
        }
        else
        {
            rotationDriver.Reset();
            if (DriverOffsetForTest is not null) DriverOffsetForTest = (Vector3.Zero, Quaternion.Identity);
            restored = space?.Reset(target, flightLanded ? "Smooth Reset landing" : "Reset pressed");
        }
        float raised = target.Height;
        string text = restored is null && !tilted ? flightLanded || driverHeldOffset ? "Play space restored." : "Play space is already at its original position."
            : !target.IsHeightOnly ? slotShown is >= 1 and <= AppSettings.ResetOffsetSlots ? $"Play space restored at offset {slotShown}." : "Play space restored at the offset."
            : raised != 0 ? $"Play space restored at {(int)MathF.Round(raised * 100)} cm." : restored ?? "Play space restored.";
        ready = status = tiltDropped ? text + ResetTiltDropText : text;
        displayedOffset = restored is null && !tilted ? Vector3.Zero : target.Anchor is null ? new Vector3(target.X, raised, target.Z) : target.SeenCentre((space!.StartingCalibration ?? space.CurrentCalibration()).Origin); // from the head: the true pose, not the numbers entered
        resetRaiseApplied = raised;
        if (rubberBandMode) ArmRubberBand(); // Rubber Band anchors at the reset pose: a new epoch, and the floor limit of the raise (the driver's command 0 rests at the identity until it is seen; a SET already holds the tilted pose)
        RearmFreeze(); // Freeze pins you where you stand now: a new epoch once the driver has seen the Reset
    }

    private async Task ConnectAsync()
    {
        connecting = true;
        try { RefreshPanel(); }
        catch (Exception ex) // any render error (GDI+ reports many as OutOfMemoryException, which Visual lets through) must not leave connecting set
        {
            DebugLog.ErrorLimited("Overlay error in Connect (panel refresh)", ex);
        }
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
            space.Trace = TraceSpace;
            ready = status = result.Status;
            TryCreateDashboard(AppClock.Ms);
            debugConnectFailure = null;
            connectionStatus = "Connected.";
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

    // Timing of the dashboard setup retries; the ready text from before the failure (put back once the setup works) and the failure's own text.
    private readonly DashboardSetup dashboardSetup = new();
    private string? dashboardFailureText, readyBeforeDashboardFailure;
    /// <summary>Self-test seam: runs instead of the SteamVR dashboard setup; null in the app.</summary>
    internal Action? CreateDashboardForTest;

    /// <summary>One try of the dashboard setup. Never throws: a failure leaves the dashboard unavailable and the tick tries again (see <see cref="RetryDashboardSetup"/>).</summary>
    private void TryCreateDashboard(long nowMs)
    {
        try
        {
            (CreateDashboardForTest ?? vr!.CreateDashboard)();
        }
        catch (Exception exception)
        {
            bool first = !dashboardSetup.Failed;
            dashboardSetup.Fail(nowMs);
            dashboardAvailable = false;
            // A text set since the last failure (not the failure's own) is the one to put back.
            if (dashboardFailureText is null || ready != dashboardFailureText) readyBeforeDashboardFailure = ready;
            dashboardFailureText = ready = status = exception.Message;
            // The first failure is written in full, the repeats (with a growing wait, 3 s to 30 s) only now and then.
            if (first) DebugLog.Error("Dashboard overlay could not be created", exception);
            else DebugLog.ErrorLimited("Dashboard overlay could not be created", exception);
            return;
        }
        dashboardSetup.Clear();
        dashboardAvailable = true;
        if (dashboardFailureText is not null)
        {
            // The failure text must not stay on the panel: back to the text from before it.
            if (ready == dashboardFailureText) ready = readyBeforeDashboardFailure ?? "";
            if (status == dashboardFailureText) status = ready;
            (dashboardFailureText, readyBeforeDashboardFailure) = (null, null);
        }
        // A failed first picture is not a failed setup: the panel is drawn again with the next change.
        try
        {
            RefreshPanel();
            dashboardDirty = true;
            if (vr is not null) UploadPanel();
        }
        catch (Exception exception)
        {
            DebugLog.ErrorLimited("Dashboard panel could not be drawn", exception);
        }
    }

    /// <summary>Every tick with SteamVR: runs a failed dashboard setup again (after 3 s, then 6, 12, 24, 30 s), and the dashboard icon while it is not set. Never throws.</summary>
    private void RetryDashboardSetup(long nowMs)
    {
        try
        {
            if (!dashboardAvailable)
            {
                if (dashboardSetup.MayRun(nowMs)) TryCreateDashboard(nowMs);
            }
            else vr?.RetryDashboardIcon(nowMs);
        }
        catch (Exception exception)
        {
            DebugLog.ErrorLimited("Dashboard retry failed", exception);
        }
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

    /// <summary>The driver's offset now (3D tilt, a Snap Roll, Idle Bobbing's flight offset ...), or the test stand-in.</summary>
    private (Vector3 Translation, Quaternion Rotation) DriverOffsetNow() => DriverOffsetForTest ?? rotationDriver.ReadOffset();

    /// <summary>The header / wrist info bar coordinates: the driver's offset with the flip written to it on top (the driver applies the flip over its offset), so Australian / Spiderman turns show too (a Snap Roll is in the driver's offset).</summary>
    private void UpdateDisplayedPose()
    {
        var (translation, rotation) = DriverOffsetNow();
        var applied = space!.DisplayedPose(translation, rotation);
        displayedOffset = RoundPose(applied.Position, 2);
        float degrees = 180f / MathF.PI;
        displayedRotation = RoundPose(new Vector3(
            MathF.Asin(Math.Clamp(applied.Forward.Y, -1, 1)),
            PlaySpace.Heading(applied), MathF.Atan2(applied.YX, applied.YY)) * degrees, 1);
    }

    private void RefreshPanel()
    {
        long now = AppClock.Ms;
        if (now >= nextOffsetSample)
        {
            displayedRotation = null;
            headsetPose = null;
            if (space is not null) UpdateDisplayedPose();
            if (vr is not null && space is not null && mode == TeleportMode.Custom && activePattern is null && !settingsOpen && !infoOpen && !GimmicksViewOpen)
            {
                var head = vr.RawHeadPose();
                if (head.Tracked)
                {
                    var standing = space.StandingPose(head.Matrix);
                    var position = standing.Position;
                    var angles = PlaySpace.HeadAngles(standing) * (180f / MathF.PI);
                    headsetPose = DashboardPanel.HeadsetPoseLine(position, angles);
                }
            }
            nextOffsetSample = now + 100;
        }
        if (vr is null) headsetPose = null;
        var next = State;
        if (next == rendered) return;
        bool windowShown = Visible && WindowState != FormWindowState.Minimized;
        if (!PanelVisible(vr is not null, windowShown, DashboardVisibleNow)) return;
        SyncPatternTime();
        panel.Render(next);
        panelRenders++;
        screen.Invalidate();
        dashboardDirty = true;
        rendered = next;
        DropGonePressBob(next);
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
        var pointer = new DashboardPointerFrame(vrPointer, bounds, opacity, pressBob.Now);
        // Only the laser ring or the hover fade changed: at most ~30 uploads a second (each is a 3 MB copy and a GPU wait on the UI thread); a moving bob is never held back.
        if (!PanelUploadDue(dashboardDirty, pointer, uploadedPointer, now - lastDashboardUpload)) return;
        var pixels = panel.CopyBgra(pointer);
        if (uploadSinkForTest is { } sink) sink(pointer, pixels);
        else vr!.UploadDashboard(pixels);
        dashboardDirty = false;
        uploadedPointer = pointer;
        lastDashboardUpload = now;
    }

    private const int PointerUploadMs = 33;
    private long lastDashboardUpload;
    private Action<DashboardPointerFrame, byte[]>? uploadSinkForTest;

    private void HideTarget()
    {
        vr?.Preview(null);
        if (!recording) vr?.ShowCustomGuide(null, null);
        shownTarget = null;
    }

    private void CancelAction()
    {
        if (SmoothResetRunning)
        {
            DropSmoothReset();
            ready = "Smooth Reset stopped.";
        }
        ReleaseBob(stop: true);
        rotationDriver.StopFlight();
        if (flight3D && mode == TeleportMode.Flight && rotationDriver.Holding) rotationDriver.Finish(false);
        else if (!BandUprightRunning) rotationDriver.StopMotion(); // Rubber Band's turn upright keeps its command (the dashboard calls this every tick)
        ClearActionState();
    }

    /// <summary>
    /// CancelAction without any write to the driver: the app's own state of the action (drag, glide, pattern, gesture, texts) is cleared. The Smooth Reset's hand-over uses it alone, so the driver
    /// keeps the motion it has (see BeginSmoothReset); CancelAction adds the driver writes first, in this order.
    /// </summary>
    private void ClearActionState()
    {
        flyStarted = hoverTick = bobSample = 0;
        flightInDriver = glideActive = false;
        flightMotionKind = 0;
        flightResumeWeight = 0;
        previousMomentum = Vector3.Zero;
        dragTranslationRemainder = Vector3.Zero;
        routingDrag = false;
        spaceDragFalling = false;
        if (pattern is not null) ready = mode == TeleportMode.Sweep ? "Sweep stopped." : "Circle stopped.";
        if (customPlayback is not null) ready = "Pattern stopped.";
        if (drag.HasValue) ready = "Space Drag released.";
        if (normalTransition.HasValue) ready = "Smooth transition stopped.";
        normalTransition = null;
        pattern = null;
        customPlayback = null;
        if ((mode == TeleportMode.SpaceDrag3D || mode == TeleportMode.Custom && editorDrag3D) && drag is { } cancelled) space?.RestorePreview(cancelled.Anchor);
        drag = null;
        gesture.Cancel();

        HideTarget();
    }

    private void Disconnect()
    {
        resetRaiseApplied = 0; // the preview ends: the raised floor goes with it
        CancelSnapRoll();
        CancelDriverLevel();
        ReleaseBob(stop: true);
        (bobWanted, bobPending) = (false, Vector3.Zero);
        rotationDriver.Reset();
        DisconnectRubberBand();
        DisconnectFreeze();
        DisconnectSwing();
        rotationDriver.SetFlip(SpaceFlip.None);
        rotationDriver.SetStickInvert(false);
        ReleaseDriverLock();
        australian.Stop();
        australianReturning = false;
        spiderman.Stop();
        spidermanReturning = false;
        if (closing) timer.Stop();
        vrPointer = null;
        CancelVrColorDrag();
        wristPointedBlend = 0;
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
            wallHighlight = -1; // the next SteamVR connection starts with every wall in the normal colour: tint again
            space = null;
            dashboardAvailable = false;
            dashboardSetup.Reset(); // the next connection starts fresh
            (dashboardFailureText, readyBeforeDashboardFailure) = (null, null);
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
            wristPanelCache.Dispose();
        }
        base.Dispose(disposing);
    }

    /// <summary>Desktop mouse move: a drag (colour slider, scroll thumb, wrist editor item) takes the value at once, but the panel is rendered paced (see Run).</summary>
    private void DesktopMouseMove(Point location)
    {
        desktopPointer = location;
        bool colorDrag = colorDragChannel >= 0 && !colorDragInVr;
        bool scrolling = WristEditorOpen || PointEditorOpen || InfoScrollOpen;
        if (colorDrag || scrolling || wristDrag is not null)
            Run(() =>
            {
                if (colorDrag) HandleAction(DashboardPanel.CenterChannelAction(colorDragChannel, DesktopPanelPoint(location).X));
                if (scrolling) MoveScrollers(false, DesktopPanelPoint(location).Y);
                if (wristDrag is not null) MoveWristDrag(false);
            }, move: true);
        UpdateDesktopHover();
    }

    /// <summary>
    /// <paramref name="move"/>: a desktop drag move, rendered at most every 16 ms (DesktopMoveGate), then painted at once so mouse input cannot starve the paint.
    /// <paramref name="flush"/>: a tick, which shows a waiting drag move once the 16 ms have passed. Anything else refreshes at once.
    /// </summary>
    private void Run(Action action, bool move = false, bool flush = false)
    {
        try { action(); }
        catch (Exception exception)
        {
            DebugLog.ErrorLimited("Error in the main loop", exception);
            // Separate tries: a SteamVR input error in ReleaseTurn must not leave the driver's flight / hold running.
            try { CancelAction(); }
            catch (InvalidOperationException) { shownTarget = null; }
            try { EndSpaceTurn(); }
            catch (InvalidOperationException) { shownTarget = null; }
            ready = status = exception.Message;
        }
        if (closing) return;
        long now = moveClockForTest ?? AppClock.Ms;
        // Only a drag move (or the tick that shows a waiting one) paints at once; a plain tick leaves the paint to the message loop as before.
        bool paintNow = move;
        if (move)
        {
            if (!desktopMoveGate.Move(now)) return;
        }
        else if (flush && desktopMoveGate.Pending)
        {
            if (!desktopMoveGate.Flush(now)) return;
            paintNow = true;
        }
        int renders = panelRenders;
        RefreshPanel();
        if (panelRenders != renders)
        {
            desktopMoveGate.Rendered(now);
            if (paintNow) screen.Update();
        }
    }
}
