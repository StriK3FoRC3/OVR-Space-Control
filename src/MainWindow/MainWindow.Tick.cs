// Main window: the per-frame Tick and UpdateInput.
using System.Numerics;

internal sealed partial class MainWindow
{
    /// <summary>Turns the turn set off and forgets that it was a capture, so the next capture is checked against the sticks again.</summary>
    private void ReleaseTurnSet()
    {
        // The driver's block first and the state reset in a finally: ReleaseTurn throws on a SteamVR input error, and the game's sticks must never stay dead because of it.
        ReleaseDriverLock();
        try { vr?.ReleaseTurn(); }
        finally { (stickCaptured, turnWasActive, stickPending, lastDelivered, undeliveredSince) = (false, false, false, false, 0); }
    }

    /// <summary>Lets the sticks go back to the apps (dashboard open, Space Turn ended, disconnect).</summary>
    private void ReleaseDriverLock()
    {
        rotationDriver.SetStickBlock(false);
        if (DebugLog.Enabled && driverLockOn) DebugLog.Write("Sticks", "Driver stick lock off");
        (driverLockOn, driverLockWhy) = (false, null);
        (heldLeftAt, heldRightAt) = (0, 0);
    }

    /// <summary>The driver's stick of one device; a failed read keeps the last good value for a moment (see <see cref="StickLock.HoldStick"/>).</summary>
    private bool ReadDriverStick(uint device, ref Vector2 held, ref long heldAt, long now, out Vector2 stick)
    {
        if (rotationDriver.TryReadStick(device, out stick)) { (held, heldAt) = (stick, now); return true; }
        stick = held;
        return StickLock.HoldStick(heldAt, now);
    }

    /// <summary>One tick. The dashboard's visible / active state is read from SteamVR at most once in it (see DashboardVisibleNow).</summary>
    // Kept once: a method group would make a new delegate on every tick.
    private Action? tickCore;

    private void Tick() => RunTick(tickCore ??= TickCore);

    /// <summary>The one tick wrapper (also used by the self-tests): reads of the dashboard state around <paramref name="core"/>, and the one write of the flight block for the idle bob at the end (also after the dashboard return, without VR and after an exception).</summary>
    private void RunTick(Action core)
    {
        BeginTickReads();
        try { core(); }
        finally
        {
            try { FlushBob(AppClock.Ms); }
            finally { EndTickReads(); }
        }
    }

    private void TickCore()
    {
        if (autoConnect) rotationDriver.Poll();
        if (autoConnect && AppClock.Ms >= nextRuntimeCheck)
        {
            nextRuntimeCheck = AppClock.Ms + 1000;
            bool running = SteamVrServerRunning();
            if (runtimeSeen && !running)
            {
                quitRequested = true;
                Close();
                return;
            }
            runtimeSeen = SteamVrSession.Seen(runtimeSeen, running, SteamVrSession.MonitorRunning);
        }
        AdvanceScrolls();
        DropStaleHexTyping();
        UpdateDesktopHover();
        UpdatePatterns(AppClock.Ms);
        UpdatePressBob(AppClock.Ms);
        RepeatStep();
        SavePendingPattern();
        if (AppClock.Ms >= saveSettingsAt) SaveSettings();
        if (vr is null || space is null)
        {
            if (autoConnect && !closing && !connecting && runtimeSeen && AppClock.Ms >= nextConnectAttempt)
                _ = ConnectAsync();
            return;
        }
        if (vr.QuitRequested())
        {
            quitRequested = true;
            Close();
            return;
        }
        PassChaperoneEvent(vr.TakeChaperoneEvent());
        RetryDashboardSetup(AppClock.Ms);
        if (DebugLog.Enabled) DebugTick();
        if (vr.RefreshBindingLabels(AppClock.Ms)) Visual("panel refresh", RefreshPanel);
        if (AppClock.Ms >= nextTrackerScan)
        {
            // Trackers come and go while the app runs: keep the pivot list and its label current.
            nextTrackerScan = AppClock.Ms + 1000;
            var scanned = vr.ConnectedTrackerNames();
            if (!scanned.SequenceEqual(trackerNames))
            {
                trackerNames = scanned;
                Visual("panel refresh", RefreshPanel);
            }
        }
        Visual("play space center", () => vr.ShowPlaySpaceCenter(showPlaySpaceCenter, playSpaceCenterColor, playSpaceCenterTransparency, playSpaceCenterSize, scalePlaySpaceCenterWithDistance));
        // Only one gimmick writes the driver's flip per tick (see WriteFlip): Australian first, then Spiderman.
        flipWritten = false;
        StepDriverLevel(AppClock.Ms);
        StepSmoothReset(AppClock.Ms);
        UpdateSnapRoll();
        UpdateAustralian();
        UpdateRubberBand();
        UpdateFreeze();
        UpdateSwing();
        UpdateSpiderman();
        UpdateStickInvert();
        Visual("walls, floor and ceiling", UpdateBoundaryOverlays);
        Visual("custom guide", () => vr.ShowCustomGuide(recording && mode == TeleportMode.Custom && activePattern is null ? customPoints : null, null, clearAimOnly: true));
        bool dashboardVisible = DashboardVisibleNow();
        UpdateWristMenu(vr, dashboardVisible);
        if (dashboardVisible)
        {
            ReleaseTurnSet();
            patternActionHeld = false;
            // Hovering (idle bobbing) is a deliberate stop at a height: remember it from the tick the dashboard opened, before CancelAction clears it.
            DashboardTakesOverUpright();
            DashboardLandsSmoothReset();
            dashboardWasVisible = true;
            lastTurnTick = AppClock.Ms;
            ReleaseRubberBandForDashboard();
            CancelAction();
            WallBoostIdle();
            status = DashboardStatus();
            if (dashboardAvailable && (DashboardActiveNow() || vr.NameKeyboardOpen))
            {
                for (int i = 0; i < 128 && vr.TryReadDashboardPointer(out var point, out var down, out var name, out bool keyboardClosed); i++)
                {
                    if (keyboardClosed && editingCell.HasValue)
                        FinishPointInput(name);
                    else if (keyboardClosed && naming)
                    {
                        if (name is not null)
                        {
                            EditingName = name;
                            HandleAction(DashboardAction.FinishName);
                        }
                        else naming = false;
                    }
                    else if (keyboardClosed && hexTyping)
                        FinishHexKeyboard(name);
                    vrPointer = point is PointF p && p.X >= 0 && p.X < DashboardPanel.Width &&
                        p.Y >= 0 && p.Y < DashboardPanel.Height ? Point.Truncate(p) : null;
                    if (down is null && colorDragChannel >= 0 && colorDragInVr && vrPointer is Point colorPointer)
                        HandleAction(DashboardPanel.CenterChannelAction(colorDragChannel, colorPointer.X));
                    if (vrPointer is Point scrollPointer) MoveScrollers(true, scrollPointer.Y);
                    if (wristDrag is not null) MoveWristDrag(true);
                    if (point is PointF click && down is bool pressed)
                        PointerPress(click, pressed, inVr: true);
                }
                Visual("dashboard panel", () => { RefreshPanel(); UploadPanel(); });
            }
            else
            {
                vrPointer = null;
                CancelVrColorDrag();
            }
            return;
        }
        if (vr.NameKeyboardOpen)
        {
            vr.HideNameKeyboard();
            FinishPointInput(null);
            naming = false;
            EndHexTyping(apply: false);
        }
        vrPointer = null;
        CancelVrColorDrag();
        wristScroll.Cancel(true);
        pointScroll.Cancel(true);
        infoScroll.Cancel(true);
        CancelWristDrag(true);
        long now = AppClock.Ms;
        // The game regained focus (or the dashboard went away): SteamVR drops the stick block, so start the dense re-apply window again.
        bool focusEvent = vr.TakeFocusEvent();
        if (dashboardWasVisible || focusEvent)
        {
            dashboardClosedAt = now;
            turnReasserts = 0;
        }
        if (dashboardWasVisible)
        {
            dashboardWasVisible = false;
            // The user may have recentred or run room setup in the dashboard: the play space is read again once, also when SteamVR sent no event for it.
            NoteDashboardClosed();
            // The dashboard cancelled any fall or glide every tick it was open: a regular drag mode that was above its rest height falls on.
            TryResumeFall(now, dashboardHovering, ResumeFallHeight(space));
        }
        float turnSeconds = Math.Clamp((now - lastTurnTick) / 1000f, 0, .06f);
        lastTurnTick = now;
        // A flying Smooth Reset ended the Normal-mode turn when it started (EndSpaceTurn), and no stick turns the play space while it flies.
        bool turnActive = !SmoothResetRunning && teleportEnabled && normalTeleported && turnSettings.Enabled || WallWalkNow || DirectWalkNow;
        // The wall walk's and Direct Walk's sticks are taken from the game only with their "Lock sticks" on; the Normal-mode Space Turn always takes them.
        bool captureSticks = WallWalkNow ? spidermanLockSticks : !DirectWalkNow || directWalkLockSticks;
        var (action, resetButton, stick, walkStick, bound) = ReadTurnControls(vr, now, turnActive, captureSticks);
        // A new Action press starts from a fresh read of the play space (one read per press), in case an outside change sent no event. patternActionHeld still holds the last tick's state here.
        // The press only makes that live read stale; it never checks the start (rule R4: the main modes press Action about once a second and nothing new may happen on it).
        if (action.Held && !patternActionHeld) NoteActionPress();
        patternActionHeld = action.Held; // the pattern clock stands still while the user drags or flies
        if (DebugLog.Enabled) LogInputs(action, resetButton);
        // Spiderman's wall walk: the left stick walks, the right stick turns (the turn set captures both while it is on a wall).
        if (WallWalkNow) UpdateWallWalk(stick, walkStick, turnSeconds);
        // Direct Walk: the same on the normal floor.
        if (DirectWalkNow) UpdateDirectWalk(stick, walkStick, turnSeconds);
        // The Gimmicks tab with a gimmick's page, that gimmick off and Keep Space Drag active on: input works exactly like Space Drag mode, whatever mode is selected.
        bool pageDrag = PageDragNow;
        if (pageDrag != pageDragActive)
        {
            pageDragActive = pageDrag;
            CancelAction();
        }
        var selectedMode = mode;
        if (pageDrag) { pickedModeInSwap = selectedMode; mode = TeleportMode.SpaceDrag; }
        try { UpdateInput(now, turnSeconds, turnActive, action, resetButton, stick, bound); }
        finally { mode = selectedMode; pickedModeInSwap = null; }
    }

    /// <summary>
    /// Reads Action, Reset and the sticks. With a driver that offers the stick lock (and has both hands' sticks) the driver holds the sticks at center for the game and reports the
    /// real values: no turn action set, no pending state, no re-apply window. Otherwise the old path: SteamVR's capture, applied only with centered sticks (see StickLock).
    /// </summary>
    private (DigitalAction Action, DigitalAction Reset, float Stick, Vector2 WalkStick, bool Bound) ReadTurnControls(OpenVr vr, long now, bool turnActive, bool captureSticks)
    {
        bool wanted = turnActive && captureSticks;
        bool driverLock = false;
        uint left = uint.MaxValue, right = uint.MaxValue;
        Vector2 leftStick = default, rightStick = default;
        if (wanted)
        {
            bool supported = rotationDriver.SupportsStickBlock, leftEntry = false, rightEntry = false;
            if (supported)
            {
                left = vr.LeftHandIndex;
                right = vr.RightHandIndex;
                leftEntry = ReadDriverStick(left, ref heldLeftStick, ref heldLeftAt, now, out leftStick);
                rightEntry = ReadDriverStick(right, ref heldRightStick, ref heldRightAt, now, out rightStick);
            }
            driverLock = StickLock.DriverLockUsable(supported, leftEntry, rightEntry);
            string? why = StickLock.DriverLockWhy(supported, leftEntry, rightEntry);
            if (DebugLog.Enabled && why != driverLockWhy) DebugLog.Write("Sticks", why is null ? "Driver stick lock is usable again" : $"Stick lock wanted but the driver lock is not usable: {why}; using SteamVR's stick capture");
            driverLockWhy = why;
        }
        else (driverLockWhy, heldLeftAt, heldRightAt) = (null, 0, 0);
        // Every tick on this path: the driver also drops the block itself 2 s after the heartbeat stops.
        rotationDriver.SetStickBlock(driverLock);
        if (DebugLog.Enabled && driverLock != driverLockOn)
            DebugLog.Write("Sticks", driverLock ? $"Driver stick lock on (left device {left}, right device {right})" : "Driver stick lock off");
        driverLockOn = driverLock;
        if (driverLock)
        {
            var (turnStick, walk) = StickLock.DriverSticks(vr.IsDeviceConnected(left), leftStick, vr.IsDeviceConnected(right), rightStick);
            var (driverAction, driverReset, _, _) = vr.ReadControls(false);
            (stickCaptured, turnWasActive, stickPending, lastDelivered, undeliveredSince) = (false, false, false, false, 0);
            (lastTurnStick, lastWalkStick) = (turnStick, walk);
            return (driverAction, driverReset, turnStick, walk, true);
        }
        // The block is only applied or re-applied with both sticks centered (see StickLock); until then the set runs at normal priority and the features ignore the sticks.
        bool reassertDue = turnActive && StickLock.ReassertDue(dashboardClosedAt, now, turnReasserts);
        var lockStep = StickLock.Decide(turnActive, captureSticks, stickCaptured, turnWasActive, StickLock.GateOpen(lastTurnStick, lastWalkStick, lastDelivered, undeliveredSince == 0 ? 0 : now - undeliveredSince), reassertDue);
        var (action, resetButton, stick, bound) = vr.ReadControls(turnActive, lockStep.Capture);
        lastTurnStick = stick;
        lastWalkStick = vr.WalkStick;
        lastDelivered = vr.SticksDelivered;
        undeliveredSince = turnActive && !lastDelivered ? (undeliveredSince == 0 ? now : undeliveredSince) : 0;
        // SteamVR drops the overlay-global stick block when the game regains focus after the dashboard closes, so re-apply it often for a while
        // (off for the rest of this tick, back on next tick at the other priority).
        if (reassertDue) turnReasserts = StickLock.ReassertsAfter(dashboardClosedAt, now, turnReasserts);
        if (lockStep.Reassert) vr.ReassertTurnSet();
        if (DebugLog.Enabled && stickPending && turnActive && !lockStep.Pending && lockStep.Capture)
            DebugLog.Write("Sticks", "Sticks centered: the pending stick lock is applied");
        stickCaptured = turnActive && lockStep.Capture;
        stickPending = turnActive && lockStep.Pending;
        turnWasActive = turnActive;
        var walkStick = vr.WalkStick;
        if (stickPending) (stick, walkStick) = (0, default); // a captured stick is deflected: the game still has the sticks, so the app's own stick features must not move the user too
        return (action, resetButton, stick, walkStick, bound);
    }

    private readonly Dictionary<string, long> visualStatusAt = [];

    /// <summary>
    /// Runs visual-only work (overlays, the panel image). A failure is logged (rate limited per call site) and input and motion still run this tick.
    /// The status shows it (the log is off by default) at most once per 10 s per call site, so a site that keeps failing and recovering does not keep replacing a mode's own prompt.
    /// </summary>
    private void Visual(string what, Action work)
    {
        try
        {
            work();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            DebugLog.ErrorLimited("Overlay error in Tick (" + what + ")", exception);
            long now = AppClock.Ms;
            if (!visualStatusAt.TryGetValue(what, out long last) || now - last >= 10000)
            {
                visualStatusAt[what] = now;
                ready = status = $"Could not update {what}: {exception.Message}";
            }
        }
    }

    /// <summary>What the last steady (non-fading) ShowWalls call sent for a wall set.</summary>
    internal sealed record WallsSent(DragWall[] Walls, float Opacity);

    private WallsSent? wallsSent, spidermanWallsSent;

    /// <summary>True when sending <paramref name="walls"/> at <paramref name="opacity"/> again would change nothing the overlays show.</summary>
    internal static bool WallsUnchanged(WallsSent? last, IReadOnlyList<DragWall> walls, float opacity) =>
        last is not null && last.Opacity == opacity && last.Walls.AsSpan().SequenceEqual(walls.ToArray());

    /// <summary>
    /// ShowWalls costs several overlay calls per wall, so a steady set (same walls, same opacity) is sent once (FollowWalls then only moves the grids that follow the head). While placing, the placing code sends
    /// its own preview, so nothing is remembered then and the first tick after it sends the set again.
    /// </summary>
    private void ShowWallsIfChanged(bool second, IReadOnlyList<DragWall> walls, float opacity)
    {
        if (PlacingWallsNow || PlacingSpidermanWallsNow)
        {
            wallsSent = spidermanWallsSent = null;
            vr!.ShowWalls(walls, opacity, null, second);
            return;
        }
        if (WallsUnchanged(second ? spidermanWallsSent : wallsSent, walls, opacity))
        {
            if (opacity > 0) vr!.FollowWalls(walls, second); // nothing to send, but the grids still follow the head
            return;
        }
        vr!.ShowWalls(walls, opacity, null, second);
        var sent = new WallsSent(walls.ToArray(), opacity);
        if (second) spidermanWallsSent = sent; else wallsSent = sent;
    }

    /// <summary>
    /// While Space Drag walls are placed, the tick draws them only when UpdatePlacing does not (dashboard open, or no placing mode). Placing stays on in Flight Mode, but UpdatePlacing
    /// does not run there (PlacingNow): the tick draws then (opacity 0 for GridMode Fly), so the last placing frame does not stay frozen.
    /// </summary>
    internal static bool TickDrawsPlacedWalls(bool dashboardVisible, bool dragMode, TeleportMode mode) => dashboardVisible || !(dragMode && mode != TeleportMode.Flight);

    /// <summary>Space Drag's walls, Spiderman's walls, the gimmick surface, the ceiling and the floor grid for this tick.</summary>
    private void UpdateBoundaryOverlays()
    {
        var vr = this.vr!;
        ReleaseWallHighlight(DashboardVisibleNow());
        // Space Drag's boundaries stop showing without their toggle going off (a gimmick page opened): fade them out at the height that was showing.
        bool dragGrids = ShowDragGridsNow;
        if (dragGridsWereShown && !dragGrids && showDragGrids && !IsGimmickOn)
        {
            wallFadeUntil = AppClock.Ms;
            ceilingPreviewCm = ceilingCm;
            ceilingPreviewUntil = wallFadeUntil;
        }
        dragGridsWereShown = dragGrids;
        if (PlacingWallsNow ? TickDrawsPlacedWalls(DashboardVisibleNow(), IsDragMode, mode) : ShowDragGridsNow || wallFadeUntil != 0)
        {
            float opacity = PlacingWallsNow || ShowDragGridsNow ? 1 : Math.Clamp((wallFadeUntil - AppClock.Ms) / 500f, 0, 1);
            Visual("walls", () => ShowWallsIfChanged(false, walls, GridMode == TeleportMode.Flight ? 0 : opacity));
            if (opacity == 0) wallFadeUntil = 0;
        }
        // Spiderman's walls have overlays of their own: placing shows them (UpdateWallPlacement), Show boundaries keeps them, and otherwise they fade out after placing like Space Drag's.
        // With the SteamVR dashboard open UpdateWallPlacement does not run: the set is sent again without the ghost wall (the same as Space Drag's above).
        if (PlacingSpidermanWallsNow && DashboardVisibleNow())
            Visual("Spiderman walls", () => ShowWallsIfChanged(true, spidermanWalls, 1));
        if (!PlacingSpidermanWallsNow && !PlacingWallsNow) // slot 1 is drawn by Space Drag placing meanwhile
        {
            if (ShowSpidermanWallsNow)
            {
                Visual("Spiderman walls", () => ShowWallsIfChanged(true, spidermanWalls, 1));
                spidermanWallsShown = true;
            }
            else if (spidermanWallFadeUntil != 0)
            {
                float opacity = Math.Clamp((spidermanWallFadeUntil - AppClock.Ms) / 500f, 0, 1);
                spidermanWallsSent = null;
                Visual("Spiderman walls fade", () => vr.ShowWalls(spidermanWalls, opacity, null, true));
                if (opacity == 0) spidermanWallFadeUntil = 0;
            }
            else if (spidermanWallsShown)
            {
                spidermanWallsSent = null;
                Visual("Spiderman walls hide", () => vr.ShowWalls(spidermanWalls, 0, null, true));
                spidermanWallsShown = false;
            }
        }
        // Australian mode's surface (its ceiling plane) shows with Show boundaries while its page is open or it is on.
        // Spiderman's ceiling plane (when it has one) shows on the same grid while Show boundaries draws its walls.
        float? surfaceHeight = GimmickSurfaceHeight;
        bool australianSurface = surfaceHeight is not null;
        if (australianSurface || australianSurfaceShown)
        {
            Visual("Gimmick surface", () => vr.ShowSurface(surfaceHeight));
            australianSurfaceShown = australianSurface;
        }
        // The Gimmicks page's ceiling preview shows in every mode (Flight Mode otherwise has no ceiling).
        bool australianPreview = GimmicksViewOpen && !settingsOpen && ceilingPreviewUntil != 0;
        if (GridMode == TeleportMode.Flight && !australianPreview) Visual("ceiling off", () => vr.ShowCeiling(0, 0));
        if (ShowDragGridsNow && GridMode != TeleportMode.Flight)
        {
            // Upside down (Australian mode): the surface you stand on is the ceiling plane, the normal ceiling limit is off.
            int height = ceilingCm;
            Visual("ceiling", () => vr.ShowCeiling(height / 100f, 1));
        }
        // The floor grid is not tied to Space Drag's boundaries: it shows in every tab and with a gimmick on, and follows the user.
        if (ShowFloorGridNow) Visual("floor grid", () => vr.ShowFloor(0f));
        else Visual("floor off", () => vr.ShowFloor(null));
        if ((GridMode != TeleportMode.Flight || australianPreview) && !ShowDragGridsNow && ceilingPreviewUntil != 0)
        {
            long remaining = ceilingPreviewUntil - AppClock.Ms;
            Visual("ceiling preview", () => vr.ShowCeiling(ceilingPreviewCm / 100f, Math.Clamp(remaining / 500f, 0, 1)));
            if (remaining <= 0) ceilingPreviewUntil = 0;
        }
    }

    /// <summary>
    /// Whether a fall cancelled by the SteamVR dashboard starts again: only in the regular drag modes (Australian mode and Spiderman mode re-arm their own),
    /// with nothing dragged, no hovering, gravity above 0, the height not locked and the play space above its rest height.
    /// </summary>
    internal static bool FallShouldResume(TeleportMode mode, bool dragging, bool hovering, bool gimmickActive, int gravity, bool heightLocked, float height) =>
        mode is TeleportMode.SpaceDrag or TeleportMode.SpaceDrag3D or TeleportMode.Flight &&
        !dragging && !hovering && !gimmickActive && gravity > 0 && !heightLocked && height > .002f;

    /// <summary>Starts the fall again (from rest, a cancelled glide stays cancelled) when <see cref="FallShouldResume"/> says so.</summary>
    private bool TryResumeFall(long now, bool hovering, float height)
    {
        // A Gimmicks page that stands in for Space Drag (Keep Space Drag active) parked the driver's 3D offset on purpose: no driver fall then.
        var mode = PageDragNow ? TeleportMode.SpaceDrag : this.mode;
        int gravity = mode == TeleportMode.Flight ? flightGravity : mode == TeleportMode.SpaceDrag3D ? gravity3D : spaceDragGravity;
        bool gimmickActive = IsGimmickOn || AustralianOn || spiderman.Active || australian.GravityDelayed(now) || spiderman.GravityDelayed(now);
        // 3D Space Drag with the driver: the height and the fall live in the driver's offset, so measure that and let the driver fall (the dashboard stopped its motion).
        bool driverFall = mode == TeleportMode.SpaceDrag3D && space is not null && rotationDriver.Ready;
        if (driverFall) height = DriverDragHeight;
        if (!FallShouldResume(mode, drag.HasValue || driverFall && rotationDriver.Holding, hovering, gimmickActive, gravity, mode == TeleportMode.SpaceDrag && SpaceDragLockHeightNow, height)) return false;
        if (driverFall)
        {
            ReleaseSpaceDrag(fromRest: true);
            return true;
        }
        spaceDragFalling = true;
        glideEnded = false;
        verticalSpeed = 0;
        dragVelocity = Vector3.Zero;
        dragYawVelocity = 0;
        gravityTick = now;
        return true;
    }

    /// <summary>The controllers' input for one tick (Action, Reset, the sticks), as the selected mode handles it.</summary>
    private void UpdateInput(long now, float turnSeconds, bool turnActive, DigitalAction action, DigitalAction resetButton, float stick, bool bound)
    {
        var vr = this.vr!;
        var space = this.space!;
        if (PlacingNow(out bool placingForSpiderman))
        {
            UpdatePlacing(action, resetButton, placingForSpiderman);
            return;
        }
        WallBoostIdle();
        // Swing: Action does nothing, Reset brakes or homes and Boost pushes. With the driver lost Reset is the normal Reset again.
        if (swingMode && SwingDriverOk)
        {
            status = ready; // no drag path runs here: the dashboard's text must not stay
            SwingInput(resetButton, BoostHeldForTest?.Invoke() ?? this.vr?.BoostHeld() ?? false, WristSelectHeldForTest?.Invoke() ?? this.vr?.ReadWristButtons().Select.Held ?? false, now);
            return;
        }
        if (resetButton.Held)
        {
            if (resetButton.JustPressed && (action.Held || gesture.InProgress))
            {
                CancelAction();
                ready = status = "Action cancelled.";
            }
            else if (resetButton.JustPressed && SmoothResetRunning) FinishSmoothReset(); // a second Reset lands at once
            else if (mode == TeleportMode.Custom && activePattern is null && recording)
            {
                if (resetButton.JustPressed) CaptureCustomPoint();
            }
            else if (resetButton.JustPressed) ControllerReset();
            else if (!SmoothResetRunning) CancelAction(); // holding Reset must not cancel the flight it started
            return;
        }
        if (SmoothResetRunning || smoothResetLanded)
        {
            // Nothing else moves the user while the Smooth Reset flies (the mode paths would stop its flight block) or in the tick it landed; the idle gesture stays armed.
            if (!action.Held || smoothResetLanded)
            {
                gesture.Update(action); // a press in the landing tick waits for the next one: the driver has to see command 0 first
                return;
            }
            StopSmoothReset(); // the same press goes on below and starts the drag, flight or aim
            if (rubberBandMode)
            {
                // Rubber Band: no hold in this tick. The band was suspended and arms where the user is on the next tick (UpdateRubberBand), the press takes its hold after that.
                gesture.Update(action);
                return;
            }
        }
        // Direct Walk: the Action button does nothing (Reset above still works); the sticks are handled in Tick. Space Drag's idle part still runs
        // (its stand-in mode, never a drag), so Idle Bobbing and gravity work as with the other gimmicks.
        if (ActionIgnoredNow)
        {
            UpdateDrag(0, false);
            if (freezeMode && action.Held) status = "Freeze is on. Space Drag is off."; // the headset may be off: a bumped button must not move the space
            return;
        }
        if (!teleportEnabled && mode != TeleportMode.Custom && !BackgroundDragEnabled)
        {
            status = PausedStatus();
            return;
        }
        if (normalTransition is { } transition)
        {
            if (action.Held || action.Active == 0 || !vr.RawHeadPose().Tracked)
            {
                CancelAction();
                status = ready;
                return;
            }

            float progress = Math.Clamp((now - transition.Started) / (float)transition.DurationMs, 0, 1);
            space.Drag(transition.Anchor, transition.Movement * progress);
            if (progress >= 1)
            {
                normalTransition = null;
                normalTeleported = true;
                ready = status = NormalLandingStatus();
            }
            return;
        }
        if (pattern is not null)
        {
            if (action.Held || action.Active == 0)
            {
                CancelAction();
                status = ready;
            }
            else AdvancePattern(AppClock.Ms);
            return;
        }
        if (customPlayback is not null)
        {
            if (action.Held || action.Active == 0) { CancelAction(); status = ready; }
            else AdvanceCustom(now);
            return;
        }

        bool circle = mode == TeleportMode.Circle;
        bool sweep = mode == TeleportMode.Sweep;
        bool custom = mode == TeleportMode.Custom;
        bool wasAiming = gesture.InProgress;
        var (origin, release) = gesture.Update(action);
        if (rubberBandMode) { RubberBandInput(origin, release, now); return; } // Rubber Band: the driver's hold and the band, never the app's own drag
        // A real Action press (a drag, a 3D hold, a flight, the Custom editor's drag) ends a running Snap Roll before it writes the driver; plain aiming for a teleport does not.
        if (origin != 0 && !release && !wasAiming && (mode is TeleportMode.SpaceDrag or TeleportMode.SpaceDrag3D or TeleportMode.Flight || custom && activePattern is null && editorDrag)) CancelSnapRoll();
        // Idle Bobbing in the Teleport tab stops while Action is held; it starts again once the play space has been still for a moment.
        if (origin != 0 && DashboardPanel.IsTeleportCategory(mode)) IdleBobDelta(false, now);
        if (BackgroundDragEnabled)
        {
            if (origin == 0)
            {
                if (routingDrag && drag.HasValue) UpdateDrag(0, false);
                routingDrag = false;
                // Bobs as in Space Drag: gravity rests while it bobs.
                float bobDelta = IdleBobDelta(TeleportBobsNow(keepActive: true), now, requireStill: true, BobPath.KeepActive);
                ApplySpaceDragGravity(applyGravity: hoverTick == 0, bobDelta: bobDelta);
            }
            else if (!release && !routingDrag && !wasAiming)
            {
                var (head, controller) = vr.Poses(origin);
                if (head.Tracked && controller.Tracked)
                    routingDrag = !teleportEnabled || PlaySpace.Aim(head.Matrix, controller.Matrix, circle || sweep) is not { CanTeleport: true };
                if (routingDrag) CancelSnapRoll(); // Keep Space Drag active: the press starts a drag
                if (!routingDrag || BrakeNow == 100) spaceDragFalling = false;
            }

            if (routingDrag)
            {
                HideTarget();
                UpdateDrag(origin, release);
                if (release) routingDrag = false;
                return;
            }
            if (!teleportEnabled)
            {
                status = PausedStatus();
                return;
            }
        }
        if (custom)
        {
            if (activePattern is { } saved && !confirmDelete && !naming && editPoint < 0)
            {
                if (release)
                {
                    Vector3? customStart = shownTarget;
                    HideTarget();
                    if (customStart is Vector3 start)
                    {
                        CancelSnapRoll(); // the pattern's playback writes absolute orientations
                        customPlayback = new CustomPlayback(saved, start);
                        AdvanceCustom(now);
                    }
                    else status = "Aim at the floor to place the pattern.";
                }
                else if (origin != 0)
                {
                    var (head, controller) = vr.Poses(origin);
                    var aim = head.Tracked && controller.Tracked ? PlaySpace.Aim(head.Matrix, controller.Matrix, true) : null;
                    shownTarget = aim is { CanTeleport: true } valid ? valid.FloorPoint : null;
                    Visual("aim preview", () =>
                    {
                        vr.Preview(aim, head.Matrix.Position);
                        vr.ShowCustomGuide(shownTarget.HasValue ? saved.Points : null, shownTarget);
                    });
                    status = shownTarget.HasValue ? "Release to start the pattern." : "Aim at the floor to place the pattern.";
                }
                else { HideTarget(); status = ready; TeleportIdleBob(now); }
            }
            else if (activePattern is null && editorDrag && !naming)
            {
                if (editorDrag3D) UpdateControllerTurn(origin, release);
                else UpdateDrag(origin, release);
            }
            else status = ready;
            return;
        }
        if (mode == TeleportMode.Flight)
        {
            UpdateFly(origin, release, now);
            return;
        }
        if (mode == TeleportMode.SpaceDrag)
        {
            UpdateDrag(origin, release);
            return;
        }
        if (mode == TeleportMode.SpaceDrag3D)
        {
            UpdateControllerTurn(origin, release);
            return;
        }
        if (origin == 0)
        {
            HideTarget();
            if (turnActive && bound && !action.Held) UpdateSpaceTurn(stick, turnSeconds);
            // With Keep Space Drag active the bobbing ran in its idle step above.
            if (!BackgroundDragEnabled) TeleportIdleBob(now);
            status = action.Active == 0 ? "Waiting for a controller binding." : ready;
            return;
        }
        if (!release)
        {
            var (head, controller) = vr.Poses(origin);
            AimPreview? aim = head.Tracked && controller.Tracked ? PlaySpace.Aim(head.Matrix, controller.Matrix, circle || sweep) : null;
            Visual("aim preview", () => vr.Preview(aim, head.Matrix.Position, circle ? settings : null, sweep ? sweepSettings : null));
            shownTarget = aim is { CanTeleport: true } valid ? valid.FloorPoint : null;
            shownHeadPosition = head.Matrix.Position;
            status = shownTarget.HasValue ? (circle || sweep ? "Release to start the pattern." : "Release to teleport.") :
                aim?.FloorPoint is not null ? "Aim farther from your feet." : "Aim down at the tracking floor.";
            return;
        }

        Vector3? previewed = shownTarget;
        HideTarget();
        if (previewed is Vector3 destination)
        {
            var (head, _) = vr.Poses(0);
            if (circle || sweep)
            {
                if (!head.Tracked)
                {
                    ready = status = "Pattern cancelled. Headset tracking was lost.";
                    return;
                }
                var anchor = space.CurrentCalibration();
                pattern = sweep
                    ? new FloorPattern(anchor, destination, shownHeadPosition, sweepSettings)
                    : new FloorPattern(anchor, destination, shownHeadPosition,
                        new CircleSettings((float)settings.Radius, settings.Points, settings.Random,
                            TimeSpan.FromMilliseconds(settings.IntervalMs), settings.SmoothTransition));
                AdvancePattern(AppClock.Ms);
                return;
            }
            Vector3? movement = head.Tracked ? PlaySpace.ReleaseMovement(head.Matrix, destination) : null;
            if (movement is Vector3 jump)
            {
                if (turnSettings.SmoothTransition)
                {
                    EndSpaceTurn();
                    normalTransition = (space.CurrentCalibration(), jump, AppClock.Ms, turnSettings.TransitionMs);
                    ready = "Moving to target. Press Action to stop.";
                }
                else
                {
                    space.Jump(jump);
                    normalTeleported = true;
                    ready = NormalLandingStatus();
                }
            }
            else ready = "Teleport cancelled. Tracking was lost or the destination is too close.";
        }
        status = ready;
    }
}
