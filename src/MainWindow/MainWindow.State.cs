// Main window: tray, State, CurrentSettings, SaveSettings and desktop hover.
using System.Numerics;

internal sealed partial class MainWindow
{
    private void RememberWindowPosition()
    {
        if (!autoConnect || !Visible || WindowState != FormWindowState.Normal) return;
        if (windowPosition == Location) return;
        windowPosition = Location;
        if (settingsLoadFailed) return; // moving the window must not replace an unreadable settings file with defaults
        saveSettingsAt = AppClock.Ms + 250;
    }

    private void HideToTray()
    {
        tray.Visible = true;
        Hide();
    }

    /// <summary>Called from any thread when the app is started a second time: brings this window back.</summary>
    public void ShowFromSecondLaunch()
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(RestoreFromTray); }
        catch (InvalidOperationException) { } // the window is closing
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        RememberWindowPosition();
        tray.Visible = false;
    }

    private PanelState State => new(teleportEnabled, mode, settings, settingsError ?? status, vr is not null, dragSettings,
        displayedOffset, turnSettings, new CustomEditorState(recording, editorDrag, lockDragHeight, activePattern?.Points.Length ?? customPoints.Count,
            activePattern?.IntervalMs ?? SavedPattern.DefaultIntervalMs, naming ? EditingName : activePattern?.Name ?? draftName,
            naming, confirmDelete, patternPage, patternNames, selectedPattern, activePattern?.Repeat ?? true, activePattern?.RandomOrder ?? false, saveRotation, headsetPose, saveHeight, activePattern, editPoint < 0 ? -1 : pointScroll.Pixels, editorDrag3D), settingsOpen, showCoordinates, autoLaunch, closeToTray, minimizeToTray, startMinimized, sweepSettings, rotationDriver.Ready, rotationDriver.Registered, rotationDriver.InstallMessage ?? rotationDriver.StateNote, rotationDriver.Busy, mode == TeleportMode.Fly ? flightResistance : RegularDragSettings ? spaceDragResistance : glideResistance, turnDragSteps, turnStrength, spinResistance, RegularDragSettings ? spaceDragFloorBounce : floorBounce, RegularDragSettings ? spaceDragFloorOffsetCm : floorOffsetCm, resistanceLocked, mode == TeleportMode.Fly ? flightGravity : RegularDragSettings ? spaceDragGravity : gravity3D, spaceDragLockHeight, RegularDragSettings ? spaceDragCeilingBounce : ceilingBounce, ceilingCm, displayedRotation, connectionStatus, spaceDragRotate, walls.Count, placingWalls, keepSpaceDragActive, showDragGrids, AppClock.Ms < desktopBindingsNoticeUntil, rotationPivot, showPlaySpaceCenter, playSpaceCenterColor, centerColorPickerOpen, playSpaceCenterTransparency, playSpaceCenterSize, scalePlaySpaceCenterWithDistance, flySpeed, flyDirection, flyTopSpeed, flyAcceleration, flyRotationSmoothing,
            flyPitchOffset, flyYawOffset, flightDirectionLineCm, directFlight, idleBobbing, bobbingIntensity, vr?.BindingLabels ?? default, BrakeStrengthForMode, flight3D, wristMenuHand, wristMenuSizePercent, wristSettingsOpen, wristMenuTransparency, wristMenuHideAngle, wristMenuPointedTransparency, wristSlots, flyBoostSpeed, wristColumns, wristLayoutOpen, vr is null ? null : trackerNames, wristRows, WristPatternList, wristScroll.Pixels, wristOutlineAlways, wristButtonBackground,
            debugPageOpen, debugLogging, debugStatus, debugExporting, wristResetConfirm, discardPrompt, WristEditorOpen ? wristDrag : null,
            GimmicksViewOpen, australianMode, ceilingCm, australianGravity, australianFlipMs, australianGravityDelayMs, australianInvertLeftRight, stickAxes, gimmickIndex, infoOpen, infoTopic,
            spidermanMode, spidermanFlipMs, spidermanGravityDelayMs, spidermanWalls.Count, placingSpidermanWalls, spidermanWallWalk, spidermanWalkSpeed, spidermanLockSticks, spidermanCeilingOff ? 0 : ceilingCm, bobbingTimeTenths,
            directWalkMode, directWalkSpeed, directWalkTurnMultiplier, directWalkLockSticks, InfoScrollOpen ? infoScroll.Pixels : 0, RegularDragSettings ? spaceDragFloorOffsetAuto : floorOffsetAuto, accentColor2, accentColorPick2, animatePatterns,
            hexTyping && settingsOpen && centerColorPickerOpen ? hexText : null, patternSpeedPercent, wristShowTime, wristShowCoordinates, EditingWalls, walls.Count > 0 && GimmickSettling);

    private string EditingName
    {
        get => activePattern is null ? draftName : renameName;
        set
        {
            if (activePattern is null) draftName = value;
            else renameName = value;
        }
    }

    private SavedWall[] wallsArray = [];

    /// <summary>The saved form of <see cref="walls"/>; the same array while the walls are unchanged (so `before != CurrentSettings` means a real change).</summary>
    private SavedWall[] WallsForSave()
    {
        var array = SavedWall.From(walls);
        return wallsArray.AsSpan().SequenceEqual(array) ? wallsArray : wallsArray = array;
    }

    /// <summary>Saves soon after the walls changed outside HandleAction (placing a wall).</summary>
    private void SaveWallsSoon()
    {
        if (settingsFile is not null) saveSettingsAt = AppClock.Ms + 250;
    }

    // AppSettings is a record, so an array member compares by reference: hand out the same array while the pose is unchanged (so `before != CurrentSettings` means a real change).
    private float[]? leftPoseArray, rightPoseArray;

    private static float[]? PoseArray(Matrix34? pose, ref float[]? cache)
    {
        if (pose is not Matrix34 matrix) return cache = null;
        float[] array = WristMenu.ToArray(matrix);
        return cache is not null && cache.AsSpan().SequenceEqual(array) ? cache : cache = array;
    }

    private AppSettings CurrentSettings => new()
    {
        DriverSetupAttempted = driverSetupAttempted,
        DebugLogging = debugLogging,
        Mode = IsGimmickOn ? gimmickPreviousMode ?? mode : mode,
        Enabled = teleportEnabled,
        Circle = settings,
        Sweep = sweepSettings,
        Gravity3D = gravity3D,
        SpaceDragResistance = spaceDragResistance,
        SpaceDragGravity = spaceDragGravity,
        FlightGravity = flightGravity,
        FlightResistance = flightResistance,
            SpaceDragBrakeStrength = spaceDragBrakeStrength,
            SpaceDrag3DBrakeStrength = spaceDrag3DBrakeStrength,
            IdleBobbing = idleBobbing, BobbingIntensity = bobbingIntensity, BobbingTimeTenths = bobbingTimeTenths,
            FlyBoostSpeed = flyBoostSpeed, DirectFlight = directFlight, Flight3D = flight3D, FlyPitchOffset = flyPitchOffset, FlyYawOffset = flyYawOffset, FlightDirectionLineCm = flightDirectionLineCm,
            FlySpeed = flySpeed, FlyTopSpeed = flyTopSpeed, FlyAcceleration = flyAcceleration, FlyRotationSmoothing = flyRotationSmoothing, FlyDirection = flyDirection, EditorDrag = editorDrag, EditorDrag3D = editorDrag3D,
        KeepSpaceDragActive = keepSpaceDragActive,
        SpaceDragRotate = spaceDragRotate,
        RotationPivot = rotationPivot,
        SpaceDragLockHeight = spaceDragLockHeight,
        CeilingBounce = ceilingBounce,
        SharedCeilingCm = ceilingCm,
        SpidermanCeilingOff = spidermanCeilingOff,
        Walls = WallsForSave(),
        TurnStrength = turnStrength,
        TurnDragSteps = turnDragSteps,
        ResistanceLocked = resistanceLocked,
        FloorOffsetCm = floorOffsetCm,
        FloorOffsetAuto = floorOffsetAuto,
        FloorBounce = floorBounce,
        SpaceDragFloorBounce = spaceDragFloorBounce,
        SpaceDragFloorOffsetCm = spaceDragFloorOffsetCm,
        SpaceDragFloorOffsetAuto = spaceDragFloorOffsetAuto,
        SpaceDragCeilingBounce = spaceDragCeilingBounce,
        AustralianMode = australianMode,
        AustralianGravity = australianGravity,
        AustralianFlipMs = australianFlipMs,
        AustralianGravityDelayMs = australianGravityDelayMs,
        AustralianInvertLeftRight = australianInvertLeftRight,
        SpidermanFlipMs = spidermanFlipMs,
        SpidermanGravityDelayMs = spidermanGravityDelayMs,
        SpidermanWallWalk = spidermanWallWalk,
        SpidermanWalkSpeed = spidermanWalkSpeed,
        SpidermanLockSticks = spidermanLockSticks,
        DirectWalkSpeed = directWalkSpeed,
        DirectWalkTurnMultiplier = directWalkTurnMultiplier,
        DirectWalkLockSticks = directWalkLockSticks,
        SpinResistance = spinResistance,
        GlideResistance = glideResistance,
        Drag = dragSettings,
        Turn = turnSettings,
        StartMinimized = startMinimized,
        WindowPosition = windowPosition,
        CloseToTray = closeToTray,
        MinimizeToTray = minimizeToTray,
        ShowCoordinates = showCoordinates,
            ShowPlaySpaceCenter = showPlaySpaceCenter,
            PlaySpaceCenterColor = playSpaceCenterColor,
            AccentColor2 = accentColor2,
            PlaySpaceCenterTransparency = playSpaceCenterTransparency,
            PlaySpaceCenterSize = playSpaceCenterSize,
            ScalePlaySpaceCenterWithDistance = scalePlaySpaceCenterWithDistance,
            BobInDriver = bobInDriver,
            AnimatePatterns = animatePatterns,            PatternSpeedPercent = patternSpeedPercent,
        LockDragHeight = lockDragHeight,
        WristMenu = wristMenuHand,
        WristMenuSizePercent = wristMenuSizePercent,
        WristMenuTransparency = wristMenuTransparency,
        WristMenuHideAngle = wristMenuHideAngle,
        WristMenuPointedTransparency = wristMenuPointedTransparency,
        WristMenuOutlineAlwaysVisible = wristOutlineAlways,
        WristMenuButtonBackground = wristButtonBackground,
        WristMenuShowTime = wristShowTime,
        WristMenuShowCoordinates = wristShowCoordinates,
        WristMenuColumns = wristColumns,
        WristMenuRows = wristRows,
        WristMenuSlots = wristSlots,
        WristMenuLeftPose = PoseArray(wristLeftPose, ref leftPoseArray),
        WristMenuRightPose = PoseArray(wristRightPose, ref rightPoseArray),
        SaveRotation = saveRotation,
        SaveHeight = saveHeight,
    };

    /// <summary>The start when settings.json could not be read: the fresh-install values (mode, colours, window position), then the failure handler. The order matters: ApplySaved resets driverSetupAttempted and the handler sets it.</summary>
    internal void StartFromFailedLoad(SettingsFile file, Exception exception)
    {
        ApplySaved(AppSettings.FreshDefaults);
        HandleSettingsLoadFailure(file, exception);
    }

    /// <summary>
    /// settings.json exists but could not be read. Keep a copy of it, treat the start as not the first one (no first-launch save
    /// or driver registration) and keep the notice until the user changes a setting. If the copy fails, nothing is saved this session.
    /// </summary>
    internal void HandleSettingsLoadFailure(SettingsFile file, Exception exception)
    {
        driverSetupAttempted = true;
        settingsLoadFailed = true;
        saveSettingsAt = null;
        string? backup = file.BackUpBadFile();
        if (backup is null)
        {
            settingsSaveBlocked = true;
            settingsError = "Could not load settings. Nothing is saved.";
            DebugLog.Error("Could not load settings and could not back up the file. Settings are not saved this session", exception);
        }
        else
        {
            settingsError = "Could not load settings. Using defaults.";
            DebugLog.Error($"Could not load settings. The file was copied to {backup}", exception);
        }
    }

    private void SaveSettings()
    {
        if (settingsFile is null || saveSettingsAt is null) return;
        if (settingsSaveBlocked)
        {
            saveSettingsAt = null;
            return;
        }
        try
        {
            settingsFile.Save(CurrentSettings);
            saveSettingsAt = null;
            settingsError = null;
            settingsLoadFailed = false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            settingsError = "Could not save settings. Retrying.";
            DebugLog.ErrorLimited("Could not save settings", exception);
            saveSettingsAt = AppClock.Ms + 2000;
        }
    }

    private PointF DesktopPanelPoint(Point position) => new(
        position.X * (float)DashboardPanel.Width / screen.Width,
        position.Y * (float)DashboardPanel.Height / screen.Height);

    private DashboardAction DesktopAction(Point position) => DashboardPanel.HitTest(DesktopPanelPoint(position), State);

    private static byte HoverOpacity(Rectangle bounds, long elapsed) =>
        bounds.IsEmpty ? (byte)0 : (byte)(90 + Math.Min(100, elapsed) * 130 / 100);

    private void UpdateDesktopHover()
    {
        var bounds = desktopPointer is Point point ? DashboardPanel.HitTarget(DesktopPanelPoint(point), State).Bounds : Rectangle.Empty;
        long now = AppClock.Ms;
        bool changed = bounds != desktopHoverBounds;
        if (changed)
        {
            desktopHoverBounds = bounds;
            desktopHoverStarted = now;
        }
        byte opacity = HoverOpacity(bounds, now - desktopHoverStarted);
        if (!changed && opacity == desktopHoverOpacity) return;
        desktopHoverOpacity = opacity;
        screen.Invalidate();
    }

}
