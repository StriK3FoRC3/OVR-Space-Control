// Main window: self-test hooks (Act, PointerAt, SettingsNow, wrist and pattern helpers).

internal sealed partial class MainWindow
{
    // Self-test hooks: click a panel action and read the state the panel would draw, with a test pattern library.
    internal PanelState PanelStateNow => State;
    /// <summary>Self-test hook: the settings that would be saved now.</summary>
    internal AppSettings SettingsNow => CurrentSettings;
    internal void DisconnectForTest() => Disconnect();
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
    internal bool StepFloorReturnForTest(long now, int gravityPercent) => StepFloorReturn(now, gravityPercent, false);
    internal void Act(DashboardAction action) => HandleAction(action);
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
    internal void UsePatternLibrary(PatternLibrary library)
    {
        patternLibrary = library;
        RefreshPatterns();
    }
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
