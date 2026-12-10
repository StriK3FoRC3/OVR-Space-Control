// Main window: self-test hooks (Act, PointerAt, SettingsNow, wrist and pattern helpers).

internal sealed partial class MainWindow
{
    // Self-test hooks: click a panel action and read the state the panel would draw, with a test pattern library.
    internal PanelState PanelStateNow => State;
    /// <summary>Self-test hook: the settings that would be saved now.</summary>
    internal AppSettings SettingsNow => CurrentSettings;
    /// <summary>Self-test hook: starts the window from these settings, as a loaded settings file would (no file, no SteamVR).</summary>
    internal void ApplySavedForTest(AppSettings saved) => ApplySaved(saved);
    /// <summary>Self-test hook: the Animate patterns setting without a click (the default is off).</summary>
    internal void SetAnimatePatternsForTest(bool on) => animatePatterns = on;
    internal void DisconnectForTest() => Disconnect();
    /// <summary>Self-test hooks: the dashboard setup as the tick runs it (at a fake time, with CreateDashboardForTest in place of SteamVR), the first try as ConnectAsync makes it, and what the panel shows.</summary>
    internal void RetryDashboardSetupForTest(long now) => RetryDashboardSetup(now);
    internal void TryCreateDashboardForTest(long now) => TryCreateDashboard(now);
    internal bool DashboardAvailableNow => dashboardAvailable;
    internal (string Ready, string Status) ReadyTextsForTest() => (ready, status);
    internal void SetReadyTextsForTest(string text) => ready = status = text;
    /// <summary>Self-test hook: runs the wrist lit tracker (the one UpdateWristMenuCore runs first) without SteamVR; the version is what the wrist image key carries.</summary>
    internal int TrackWristLitForTest() { TrackWristLit(WristToggles()); return wristLitVersion; }
    /// <summary>Self-test hook: the key of the wrist panel and sprite pictures for the current state (no accent change, no bob).</summary>
    internal object WristImageKeyForTest() => WristImageKeyNow(WristShownMode, 0, WristToggles(), -1);
    /// <summary>Self-test hook: gives the window a settings file and says whether SaveWallsSoon schedules a save after the load failed (the file is never written).</summary>
    internal bool WallSaveScheduledAfterFailedLoad(SettingsFile file)
    {
        settingsFile = file;
        HandleSettingsLoadFailure(file, new IOException("test"));
        saveSettingsAt = null;
        SaveWallsSoon();
        bool scheduled = saveSettingsAt is not null;
        saveSettingsAt = null;
        settingsFile = null;
        return scheduled;
    }
    /// <summary>Self-test hook: one floor bounce step at the given feet height (Floor offset Auto needs no head). Returns the cut movement and the vertical speed after it.</summary>
    internal (float Movement, float Speed) FloorBounceForTest(float movement, float speed, float feetHeight)
    {
        (verticalSpeed, dragVelocity) = (speed, System.Numerics.Vector3.Zero);
        ApplySpaceDragBounce(Matrix34.FromBasis(System.Numerics.Vector3.UnitX, System.Numerics.Vector3.UnitY, System.Numerics.Vector3.UnitZ, System.Numerics.Vector3.Zero), ref movement, -9.80665f, 0, true, false, 70, 0, feetHeight: feetHeight);
        return (movement, verticalSpeed);
    }
    internal SavedPattern? OpenedPattern => activePattern;
    internal int SelectedPatternNow => selectedPattern;
    internal void OpenPatternForTest(SavedPattern pattern, int selected) => (activePattern, selectedPattern) = (pattern, selected);
    internal bool AustralianActiveForTest => australian.Active;
    /// <summary>Self-test hook: the Spiderman flipper, so a test can put it on a wall or in a turn.</summary>
    internal SpidermanFlipper SpidermanForTest => spiderman;
    /// <summary>Self-test hook: runs Spiderman's per-tick update (with no play space it only passes the placing state on to the flipper).</summary>
    internal void UpdateSpidermanForTest() => UpdateSpiderman();
    internal void SetSpidermanReturningForTest(bool value) => spidermanReturning = value;
    /// <summary>Self-test hooks: whether the first-launch setup counts as done, and whether saving is blocked after a failed backup.</summary>
    internal bool DriverSetupAttemptedNow => driverSetupAttempted;
    internal bool SettingsSaveBlockedNow => settingsSaveBlocked;
    /// <summary>Self-test hooks: the ceiling grid preview, the gimmick surface grid height, and the fall to the real floor on a play space of its own (no VR).</summary>
    internal bool CeilingPreviewShowingNow => ceilingPreviewUntil > AppClock.Ms;
    internal float? GimmickSurfaceHeightNow => GimmickSurfaceHeight;
    internal void UseSpaceForTest(PlaySpace playSpace) => space = playSpace;
    /// <summary>Self-test hook: what the tick does with the chaperone event flag the SteamVR event poll took (true = an event passed by).</summary>
    internal void ChaperoneEventForTest(bool taken) => PassChaperoneEvent(taken);
    internal bool StepFloorReturnForTest(long now, int gravityPercent) => StepFloorReturn(now, gravityPercent, false);
    internal void Act(DashboardAction action) => HandleAction(action);
    /// <summary>Self-test seam: the head the apps see (offset applied), in place of SteamVR's; null = the real one. The driver level and Upright paths read the head only through it.</summary>
    internal Func<TrackedPose>? HeadPoseForTest;
    /// <summary>Self-test hooks for the driver level / Upright turn: one StepDriverLevel at a fake time, the pending resume, the fold flag, and the running states a turn must refuse or yield to.</summary>
    internal void StepDriverLevelForTest(long now) => StepDriverLevel(now);
    internal bool UprightResumePendingForTest => uprightResume;
    internal bool LevelFoldForTest => levelFold;
    internal bool HoveringNow => hoverTick != 0;
    /// <summary>Self-test hooks: exactly the call Tick makes on every dashboard tick, and what the dashboard remembered as hovering.</summary>
    internal void DashboardTakesOverUprightForTest() => DashboardTakesOverUpright();
    internal bool DashboardHoveringForTest => dashboardHovering;
    internal bool PatternRunningNow => pattern is not null;
    internal void StartPatternForTest(FloorPattern running) => pattern = running;
    internal void StartDragForTest(CalibrationSnapshot anchor) => drag = (anchor, System.Numerics.Vector3.Zero, System.Numerics.Vector3.Zero, AppClock.Ms);
    internal void StartFlyForTest(long at) => flyStarted = at;
    internal void StartCustomPlaybackForTest(SavedPattern saved) => customPlayback = new CustomPlayback(saved);
    internal void StartTransitionForTest(CalibrationSnapshot anchor) => normalTransition = (anchor, System.Numerics.Vector3.Zero, AppClock.Ms, 1000);
    /// <summary>Self-test hook: pretends the SteamVR driver is (not) connected, which Australian mode needs before it turns on.</summary>
    internal void AssumeDriverReady(bool driverReady) => driverReadyForTests = driverReady;
    /// <summary>Self-test hook: whether holding this stepper would keep repeating on the page and mode the window is in now.</summary>
    internal bool RepeatAllowedNow(DashboardAction action) => RepeatAllowed(action);
    /// <summary>Self-test hook: the VR dashboard pointer at a panel position, optionally pressing (true) or releasing (false) there.</summary>
    internal void PointerAt(Point panelPoint, bool? down)
    {
        vrPointer = panelPoint;
        if (wristDrag is not null) MoveWristDrag(true);
        if (down is bool pressed) PointerPress(panelPoint, pressed, inVr: true);
    }
    /// <summary>Self-test hook: one idle bobbing step at this tick (milliseconds), as the movement code takes it.</summary>
    internal float BobStepForTest(long now) => AdvanceBob(now);
    /// <summary>Self-test hooks: the fall resumes (or not) as after the SteamVR dashboard closed, with the play space at this height; and whether a fall is running.</summary>
    internal bool ResumeFallForTest(float height, bool hovering = false) => TryResumeFall(AppClock.Ms, hovering, height);
    internal bool FallingNow => spaceDragFalling;
    /// <summary>Self-test hook: one Space Drag step as the tick takes it (the controller held with <paramref name="origin"/> not 0, or released with <paramref name="release"/>, or nothing held).</summary>
    internal void DragStepForTest(ulong origin, bool release) => UpdateDrag(origin, release);
    /// <summary>Self-test hooks: a desktop colour slider drag (move at a fake clock, tick flush) and how often the panel was rendered.</summary>
    internal int PanelRendersNow => panelRenders;
    internal void StartDesktopColorDragForTest(int channel) => (colorDragChannel, colorDragInVr) = (channel, false);
    /// <summary>Self-test hooks: a VR colour slider drag, whether any colour drag is on, and the two ways it ends without a release (mouse capture lost; VR pointer gone: dashboard hidden / not active, disconnect).</summary>
    internal void StartVrColorDragForTest(int channel) => (colorDragChannel, colorDragInVr) = (channel, true);
    internal bool ColorDragOnNow => colorDragChannel >= 0;
    internal void CaptureLostForTest() => CancelDesktopDrags();
    internal void VrPointerGoneForTest() => CancelVrColorDrag();
    internal void DesktopMoveForTest(float panelX, long nowMs)
    {
        moveClockForTest = nowMs;
        DesktopMouseMove(new Point((int)(panelX * screen.Width / DashboardPanel.Width), 10));
    }
    internal void DesktopTickForTest(long nowMs)
    {
        moveClockForTest = nowMs;
        Run(() => { }, flush: true);
    }
    /// <summary>Self-test hooks for the pattern clock: the clock (unpin it to move it), one step of the animation at a fake time, the wrist menu's lit state, a hidden panel, and how often the tiles were redrawn.</summary>
    internal PatternClock PatternClockForTest => patternClock;
    internal void StepPatternsForTest(long nowMs, bool actionHeld)
    {
        patternActionHeld = actionHeld;
        UpdatePatterns(nowMs);
    }
    internal void SetWristLitForTest(bool lit) => wristLitShown = lit;
    internal void SetWristInfoLitForTest(bool lit) => wristInfoLitShown = lit;
    internal void SetPanelHiddenForTest(bool hidden) => panelHiddenForTest = hidden;
    internal int PatternRedrawsNow => patternRedraws;
    /// <summary>Self-test hook: the flag that makes the next tick upload the dashboard picture (read, and set when a value is given).</summary>
    internal bool DashboardDirtyForTest(bool? set = null) { bool was = dashboardDirty; if (set is bool value) dashboardDirty = value; return was; }
    /// <summary>Self-test hooks: says whether the desktop window is "watched" (null = the real rule) and whether the VR side sees the panel (null = the real rule, which is false without SteamVR); how often the animation invalidated the desktop control, and the rectangles of the last partial invalidation.</summary>
    internal void SetDesktopWatchedForTest(bool? watched) => desktopWatchedForTest = watched;
    internal void SetVrSeesPanelForTest(bool? sees) => vrSeesPanelForTest = sees;
    internal int AnimationInvalidatesNow => animationInvalidates;
    internal IReadOnlyList<Rectangle> LitInvalidatedNow => litInvalidated;
    internal Size ScreenSizeNow => screen.Size;
    /// <summary>Self-test hooks for the dashboard press bob: the bob as drawn now, the bob itself, one step at a fake time, the control-pixel rectangles of the last repaint and how often the bob repainted, and a desktop mouse press / release (PointerAt is the VR one).</summary>
    internal PanelBob PressBobNow => pressBob.Now;
    internal DashboardPressBob PressBobForTest => pressBob;
    internal void StepPressBobForTest(long nowMs) => UpdatePressBob(nowMs);
    internal IReadOnlyList<Rectangle> PressBobInvalidatedNow => pressBobInvalidated;
    internal int PressBobInvalidatesNow => pressBobInvalidates;
    internal void DesktopPressForTest(Point panelPoint, bool down) => Run(() => PointerPress(panelPoint, down, inVr: false)); // Run draws the panel again, as the desktop mouse handlers do
    /// <summary>Self-test hooks for the press bob's two outputs: the dashboard upload with a sink instead of SteamVR (the frame UploadPanel builds and the pixels it would upload), and the desktop picture as screen.Paint makes it (the panel picture stretched to the control, then the overlay).</summary>
    internal void SetUploadSinkForTest(Action<DashboardPointerFrame, byte[]>? sink) => uploadSinkForTest = sink;
    internal void UploadPanelForTest() => UploadPanel();
    internal Bitmap ScreenPictureForTest()
    {
        var picture = new Bitmap(screen.Width, screen.Height);
        using var g = Graphics.FromImage(picture);
        g.DrawImage(panel.Frame, 0, 0, picture.Width, picture.Height);
        g.ResetTransform();
        PaintScreenOverlay(g);
        return picture;
    }
    /// <summary>Self-test hook: the panel refresh the tick makes after the pointer loop (a VR press does not draw by itself).</summary>
    internal void RefreshPanelForTest() => RefreshPanel();
    /// <summary>Self-test hooks for the once-per-tick dashboard read: a fake SteamVR source, the native read count, and a block of reads inside one tick (a read outside a tick follows).</summary>
    internal void SetDashboardVisibleSourceForTest(Func<bool>? source) => dashboardVisibleSource = source;
    internal int DashboardVisibleReadsNow => dashboardVisibleReads;
    internal void ReadDashboardVisibleForTest(int readsInTick) => RunTick(() => { for (int i = 0; i < readsInTick; i++) DashboardVisibleNow(); });
    internal bool DashboardVisibleOutsideTickForTest() => DashboardVisibleNow();
    internal DashboardPanel PanelForTest => panel;
    internal void ActivateWrist(WristEntry entry) => ActivateWristEntry(entry);
    /// <summary>Self-test hooks: click a wrist menu slot as the laser click does, and read the press bob.</summary>
    internal void ClickWristSlotForTest(int slot) => ClickWristSlot(slot);
    internal WristPressBob WristBobNow => wristBob;
    internal void SetWristPosesForTest(Matrix34? left, Matrix34? right) => (wristLeftPose, wristRightPose) = (left, right);
    internal WristLayout WristLayoutNow => wristLayout;
    internal string?[] WristSlotsNow => wristSlots;
    internal void SetWristGrid(int columns, int rows, string?[] slots)
    {
        (wristColumns, wristRows, wristSlots) = (columns, rows, slots);
        RebuildWristLayout();
    }
    /// <summary>Self-test hook: the Debug page's export line and whether an export is running.</summary>
    internal void SetDebugStatusForTest(string? text, bool exporting) => (debugStatus, debugExporting) = (text, exporting);
    /// <summary>Self-test hooks: a settings file that is never written (no tick runs), whether a save is scheduled, and forgetting the schedule.</summary>
    internal void UseSettingsFileForTest(SettingsFile file) => settingsFile = file;
    internal bool SaveScheduledNow => saveSettingsAt is not null;
    internal void ClearSaveScheduleForTest() => saveSettingsAt = null;
    internal void UsePatternLibrary(PatternLibrary library)
    {
        patternLibrary = library;
        RefreshPatterns();
    }
    /// <summary>
    /// Self-test hooks for wall editing (placing needs the VR laser): one placing tick's Boost as UpdatePlacing / UpdateWallPlacement take it (the held state, the aim ray; null = no aim),
    /// an Action press with a wall on the floor, a tick with no placing, the highlight release of the boundary update, and the highlighted wall.
    /// </summary>
    internal void WallBoostForTest(bool held, System.Numerics.Vector3? start, System.Numerics.Vector3? direction, bool dragging = false)
    {
        AimPreview? aim = start is { } from && direction is { } along ? new AimPreview(from, System.Numerics.Vector3.Normalize(along), null, false) : null;
        if (WallBoostPress(held, dragging)) ApplyWallBoost(aim);
        UpdateWallHighlight(aim);
    }
    /// <summary>Whether Space Drag's / Spiderman's wall fade is running (set by every end of placing and removal; the overlay update clears it).</summary>
    internal (bool Drag, bool Spiderman) WallFadesNow => (wallFadeUntil != 0, spidermanWallFadeUntil != 0);
    internal void ClearWallFadesForTest() => wallFadeUntil = spidermanWallFadeUntil = 0;
    internal void WallPlaceForTest(DragWall wall) => PlaceWall(walls, placingSpidermanWalls, wall);
    internal void WallBoostIdleForTest() => WallBoostIdle();
    internal void ReleaseWallHighlightForTest(bool dashboardVisible = false) => ReleaseWallHighlight(dashboardVisible);
    internal int WallHighlightNow => wallHighlight;
    internal int WallHighlightSendsNow => wallHighlightSends;
    internal void FinishCell(int point, int field, string text)
    {
        editingCell = (point, field);
        FinishPointInput(text);
    }
    /// <summary>Self-test hook: opens a point cell in the desktop text box (as typed text, not yet confirmed).</summary>
    internal void TypeInCell(int point, int field, string text)
    {
        editingCell = (point, field);
        cellInTextBox = true;
        pointInput.Text = text;
    }
    internal bool CellOpenNow => editingCell is not null;
    /// <summary>Self-test hooks for hex typing: whether it is on, the typed digits, one key as the window's key handler takes it, a pasted text, and the SteamVR keyboard (pretend open / its result).</summary>
    internal bool HexTypingNow => hexTyping;
    internal string HexTextNow => hexText;
    internal void HexKeyForTest(char key) => HexKey(key);
    internal void HexPasteForTest(string? text) => HexPaste(text);
    internal void HexKeyboardOpenForTest() => hexKeyboard = hexTyping;
    internal void HexKeyboardResultForTest(string? text) => FinishHexKeyboard(text);
    internal string DashboardStatusForTest() => DashboardStatus();
    internal void DropStaleHexTypingForTest() => DropStaleHexTyping();
    internal int Color1Now => playSpaceCenterColor;
    internal int Color2Now => accentColor2;
    internal bool ColorPicker2Now => accentColorPick2;
    /// <summary>Self-test hooks: a stepper hold (press and release) and the write that follows the release.</summary>
    internal void HoldStepper(DashboardAction step) { repeatedStep = step; HandleAction(step); }
    internal void ReleaseStepper() => repeatedStep = DashboardAction.None;
    internal void TickPatternSave() => SavePendingPattern();
    internal bool PatternSavePendingNow => patternSavePending;
    /// <summary>Self-test hook: what the window closing does with a change that is still only in memory.</summary>
    internal void FlushPatternSaveForClose() => SavePendingPattern(force: true);

    /// <summary>Opens the Info page on its first topic when no settings file exists yet (the very first start). Independent of driverSetupAttempted.</summary>
    internal void ApplyFirstStart(string settingsPath)
    {
        if (!InfoPages.IsFirstStart(settingsPath)) return;
        infoOpen = true;
        infoTopic = 0;
    }
}
