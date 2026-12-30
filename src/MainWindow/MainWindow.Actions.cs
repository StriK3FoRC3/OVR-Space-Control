// Main window: SelectMode, ApplyMode, HandleAction (every panel action) and wrist grid resize.

internal sealed partial class MainWindow : Form
{
    internal void SelectMode(TeleportMode next)
    {
        settingsOpen = gimmicksOpen = infoOpen = false;
        centerColorPickerOpen = false;
        EndHexTyping(apply: false);
        wristSettingsOpen = wristLayoutOpen = debugPageOpen = false;
        colorDragChannel = -1;
        discardPrompt = wristResetConfirm = false;
        colorSnapshot = null;
        pointSnapshot = null;
        pointsChanged = false;
        // Choosing a mode ends the gimmick, which only stands in for the selected one while it is on.
        EndGimmickForModeChoice();
        ApplyMode(next);
    }

    private void ApplyMode(TeleportMode next)
    {
        SavePendingPattern(force: true); // the open pattern goes away below
        CloseCellInput();
        if (mode == next && (next != TeleportMode.Custom || activePattern is null)) return;
        activePattern = null;
        editPoint = -1;
        selectedPattern = -1;
        confirmDelete = false;
        EndSpaceTurn();
        CancelAction();
        repeatedStep = DashboardAction.None;
        mode = next;
        status = ready;
        RefreshPanel();
    }

    /// <summary>One step (10 cm) of the shared ceiling height, never below <see cref="AppSettings.MinCeilingCm"/>.</summary>
    private void StepCeiling(bool up) =>
        ceilingCm = (int)Math.Clamp((long)ceilingCm + (up ? 10 : -10), AppSettings.MinCeilingCm, int.MaxValue);

    private void HandleAction(DashboardAction action)
    {
        if (action == DashboardAction.None) return;
        RerollDashboardLit(action);
        EndHexTyping(apply: true); // any action first ends hex typing: a valid text is applied, anything else dropped
        if (action is not (DashboardAction.EditName or DashboardAction.FinishName or DashboardAction.Backspace))
        {
            vr?.HideNameKeyboard();
            naming = false;
        }
        AppSettings before = CurrentSettings;
        switch (action)
        {
            case DashboardAction.RotationPivot:
                if (vr is not null) trackerNames = vr.ConnectedTrackerNames();
                int trackerCount = vr is null ? 0 : trackerNames.Length;
                var nextPivot = rotationPivot + 1;
                rotationPivot = (int)nextPivot < (int)DragPivot.FirstTracker + trackerCount ? nextPivot : DragPivot.RightController;
                break;
            case DashboardAction.Settings:
                CloseCellInput();
                // On a sub-page of Settings (wrist menu, wrist layout editor, Accent color, Debug) it goes back to the Settings page itself.
                // Nothing is put back: the colours stay as set, the wrist layout is saved as it is made.
                bool leavesSubPage = settingsOpen && (wristSettingsOpen || centerColorPickerOpen || debugPageOpen);
                if (leavesSubPage)
                {
                    EndHexTyping(apply: false); // a hex code being typed is dropped, the colour stays as set
                    centerColorPickerOpen = false;
                    wristSettingsOpen = wristLayoutOpen = debugPageOpen = false;
                    colorDragChannel = -1;
                    discardPrompt = wristResetConfirm = false;
                    colorSnapshot = null;
                    wristLayoutSnapshot = null;
                    wristDrag = null;
                    repeatedStep = DashboardAction.None;
                    break;
                }
                settingsOpen = !settingsOpen;
                gimmicksOpen = infoOpen = false;
                centerColorPickerOpen = false;
                wristSettingsOpen = wristLayoutOpen = debugPageOpen = false;
                colorDragChannel = -1;
                discardPrompt = wristResetConfirm = false;
                colorSnapshot = null;
                if (settingsOpen) rotationDriver.ReadRegistration();
                repeatedStep = DashboardAction.None;
                break;
            case DashboardAction.Gimmicks:
                // A view like Settings: the selected mode stays as it is; the other top tabs and Settings leave it.
                CloseCellInput();
                gimmicksOpen = true;
                settingsOpen = infoOpen = false;
                centerColorPickerOpen = false;
                wristSettingsOpen = wristLayoutOpen = debugPageOpen = false;
                colorDragChannel = -1;
                discardPrompt = wristResetConfirm = false;
                colorSnapshot = null;
                repeatedStep = DashboardAction.None;
                break;
            case DashboardAction.Info:
                // A view like Settings: no mode or setting changes; the logo again closes it, and Settings and the tabs leave it.
                CloseCellInput();
                infoOpen = !infoOpen;
                infoScroll.To(0, 0, false);
                if (infoOpen) settingsOpen = gimmicksOpen = false;
                centerColorPickerOpen = false;
                wristSettingsOpen = wristLayoutOpen = debugPageOpen = false;
                colorDragChannel = -1;
                discardPrompt = wristResetConfirm = false;
                colorSnapshot = null;
                repeatedStep = DashboardAction.None;
                break;
            case >= DashboardAction.InfoItem and < DashboardAction.InfoItem + DashboardPanel.MaxInfoTopics:
                infoTopic = Math.Clamp(action - DashboardAction.InfoItem, 0, InfoPages.Topics.Count - 1);
                infoScroll.To(0, 0, false);
                break;
            case >= DashboardAction.GimmickItem and < DashboardAction.GimmickItem + DashboardPanel.MaxGimmicks:
                gimmickIndex = Math.Min(action - DashboardAction.GimmickItem, Gimmicks.Pages.Length - 1);
                repeatedStep = DashboardAction.None;
                break;
            case >= DashboardAction.GimmickToggle and < DashboardAction.GimmickToggle + DashboardPanel.MaxGimmicks:
                // Only the wrist menu (and the self-tests) reach this: no button of the panel turns a gimmick on or off.
                if (action - DashboardAction.GimmickToggle < Gimmicks.All.Length)
                {
                    var gimmick = Gimmicks.All[action - DashboardAction.GimmickToggle];
                    // Swing in mid-swing eases back to its low point first; it goes off when the driver is there (UpdateSwing).
                    if (gimmick.Toggle == WristToggle.Swing && gimmick.IsOn(this) && BeginSwingSettle()) break;
                    SetGimmick(gimmick, !gimmick.IsOn(this));
                }
                break;
            case DashboardAction.AustralianInvertLeftRight:
                australianInvertLeftRight = !australianInvertLeftRight;
                break;
            case DashboardAction.AustralianCeilingDown:
            case DashboardAction.AustralianCeilingUp:
                StepCeiling(action == DashboardAction.AustralianCeilingUp);
                ceilingPreviewCm = ceilingCm;
                ceilingPreviewUntil = AppClock.Ms + 5500;
                break;
            case DashboardAction.AustralianGravityDown:
            case DashboardAction.AustralianGravityUp:
                australianGravity = PercentStep(australianGravity, action == DashboardAction.AustralianGravityUp, 5, -100, 100);
                break;
            case DashboardAction.AustralianFlipDown:
            case DashboardAction.AustralianFlipUp:
                australianFlipMs = Math.Clamp(australianFlipMs + (action == DashboardAction.AustralianFlipUp ? 50 : -50), 0, AppSettings.MaxAustralianFlipMs);
                break;
            case DashboardAction.AustralianDelayDown:
            case DashboardAction.AustralianDelayUp:
                australianGravityDelayMs = Math.Clamp(australianGravityDelayMs + (action == DashboardAction.AustralianDelayUp ? 100 : -100), 0, AppSettings.MaxAustralianGravityDelayMs);
                break;
            case DashboardAction.SpidermanFlipDown:
            case DashboardAction.SpidermanFlipUp:
                spidermanFlipMs = Math.Clamp(spidermanFlipMs + (action == DashboardAction.SpidermanFlipUp ? 50 : -50), 0, AppSettings.MaxSpidermanFlipMs);
                break;
            case DashboardAction.SpidermanDelayDown:
            case DashboardAction.SpidermanDelayUp:
                spidermanGravityDelayMs = Math.Clamp(spidermanGravityDelayMs + (action == DashboardAction.SpidermanDelayUp ? 100 : -100), 0, AppSettings.MaxSpidermanGravityDelayMs);
                break;
            case DashboardAction.SpidermanWalkSpeedDown:
            case DashboardAction.SpidermanWalkSpeedUp:
                spidermanWalkSpeed = Math.Clamp(MathF.Round(spidermanWalkSpeed * 10 + (action == DashboardAction.SpidermanWalkSpeedUp ? 1 : -1)) / 10, AppSettings.MinSpidermanWalkSpeed, AppSettings.MaxWalkSpeed);
                break;
            case DashboardAction.SpidermanCeilingDown:
            case DashboardAction.SpidermanCeilingUp:
                // Up while on and down above the minimum edit the shared height; down at the minimum turns Spiderman's ceiling off, up while off turns it back on (height unchanged).
                if (action == DashboardAction.SpidermanCeilingUp)
                {
                    if (spidermanCeilingOff) spidermanCeilingOff = false;
                    else StepCeiling(true);
                }
                else if (!spidermanCeilingOff)
                {
                    if (ceilingCm <= AppSettings.MinCeilingCm) spidermanCeilingOff = true;
                    else StepCeiling(false);
                }
                ShowSpidermanCeilingPreview();
                break;
            case DashboardAction.SpidermanLockSticks:
                spidermanLockSticks = !spidermanLockSticks;
                break;
            case DashboardAction.DirectWalkSpeedDown:
            case DashboardAction.DirectWalkSpeedUp:
                directWalkSpeed = Math.Clamp(MathF.Round(directWalkSpeed * 10 + (action == DashboardAction.DirectWalkSpeedUp ? 1 : -1)) / 10, AppSettings.MinDirectWalkSpeed, AppSettings.MaxWalkSpeed);
                break;
            case DashboardAction.DirectWalkTurnDown:
            case DashboardAction.DirectWalkTurnUp:
                directWalkTurnMultiplier = Math.Clamp(directWalkTurnMultiplier + (action == DashboardAction.DirectWalkTurnUp ? .25m : -.25m), AppSettings.MinDirectWalkTurnMultiplier, AppSettings.MaxDirectWalkTurnMultiplier);
                break;
            case DashboardAction.DirectWalkLockSticks:
                directWalkLockSticks = !directWalkLockSticks;
                break;
            case DashboardAction.SmoothResetOnController:
                smoothResetOnController = !smoothResetOnController;
                ready = status = smoothResetOnController ? "The Reset button now flies you back." : "The Reset button now resets at once.";
                break;
            case DashboardAction.SmoothResetSpeedDown:
            case DashboardAction.SmoothResetSpeedUp:
                smoothResetSpeed = SmoothReturn.StepSpeed(smoothResetSpeed, action == DashboardAction.SmoothResetSpeedUp);
                break;
            case DashboardAction.SmoothResetAccelerationDown:
            case DashboardAction.SmoothResetAccelerationUp:
                smoothResetAcceleration = SmoothReturn.StepAcceleration(smoothResetAcceleration, action == DashboardAction.SmoothResetAccelerationUp);
                break;
            case DashboardAction.SmoothResetSmoothnessDown:
            case DashboardAction.SmoothResetSmoothnessUp:
                smoothResetSmoothness = SmoothReturn.StepSmoothness(smoothResetSmoothness, action == DashboardAction.SmoothResetSmoothnessUp);
                break;
            case DashboardAction.SmoothResetMaxTimeDown:
            case DashboardAction.SmoothResetMaxTimeUp:
                smoothResetMaxSeconds = SmoothReturn.StepMaxSeconds(smoothResetMaxSeconds, action == DashboardAction.SmoothResetMaxTimeUp);
                break;
            case DashboardAction.ResetOffset1Down or DashboardAction.ResetOffset1Up or DashboardAction.ResetOffset2Down or DashboardAction.ResetOffset2Up or
                DashboardAction.ResetOffset3Down or DashboardAction.ResetOffset3Up or DashboardAction.ResetOffset4Down or DashboardAction.ResetOffset4Up:
                StepResetOffset(action);
                break;
            case DashboardAction.ResetOffsetXDown or DashboardAction.ResetOffsetXUp or DashboardAction.ResetOffsetZDown or DashboardAction.ResetOffsetZUp or DashboardAction.ResetOffsetYawDown or DashboardAction.ResetOffsetYawUp or
                DashboardAction.ResetOffsetPitchDown or DashboardAction.ResetOffsetPitchUp or DashboardAction.ResetOffsetRollDown or DashboardAction.ResetOffsetRollUp: // the Advanced page's rows: the edited slot's value
                StepResetOffsetCoordinate(action);
                break;
            case DashboardAction.ResetOffsetAdvanced:
                ToggleResetOffsetAdvanced();
                break;
            case DashboardAction.ResetOffsetFromHeadset: // the Offset from choice: the chip that is not picked answers
                resetOffsetFromHeadset = !resetOffsetFromHeadset;
                break;
            case DashboardAction.ResetOffsetEdit1 or DashboardAction.ResetOffsetEdit2 or DashboardAction.ResetOffsetEdit3 or DashboardAction.ResetOffsetEdit4: // which slot the rows edit; nothing is picked for a Reset
                resetOffsetEdit = action - DashboardAction.ResetOffsetEdit1 + 1;
                break;
            case DashboardAction when IsRubberBandStep(action): // the Rubber Band page's steppers
                StepRubberBand(action);
                break;
            case DashboardAction.RubberBandFloor:
                rubberBandFloor = !rubberBandFloor;
                break;
            case DashboardAction.RubberBand3D:
                rubberBand3D = !rubberBand3D;
                break;
            case DashboardAction.RubberBandReturnRotation:
                rubberBandReturnRotation = !rubberBandReturnRotation;
                break;
            case DashboardAction.FreezeHeight:
                freezeHeight = !freezeHeight; // while on, the tick writes the same epoch with the new flag
                break;
            case DashboardAction.FreezeTrackers:
                (freezeTrackers, freezeTrackerMaskAt) = (!freezeTrackers, null); // same epoch too; the trackers are read again at once
                break;
            case DashboardAction when IsSwingStep(action): // the Swing page's steppers
                StepSwingSetting(action);
                break;
            case DashboardAction.SwingFromCenter:
                swingFromCenter = !swingFromCenter; // a running swing keeps its line, the next arm reads this
                break;
            case DashboardAction.SwingKick:
                swingKick = !swingKick;
                kickChosenAt = null; // the feet are looked for at once
                ResetSwingKick();
                break;
            case DashboardAction.WristResetOffset when ResetOffsetFlipOn || swingMode: // a greyed button (Australian, Spiderman or Swing) does nothing
                break;
            case DashboardAction.WristResetOffset:
                CycleResetOffset();
                break;
            case DashboardAction.SpidermanWalls:
                // The shared walls, placed from Spiderman's page in any selected mode; changing them while a gimmick is on would pull the floor from under it.
                // Placed walls: this press edits them (Edit walls) or only removes them (editing not possible now, or already editing: always possible).
                bool removingSpidermanWalls = EditingWalls || !PlacingAnyWalls && spidermanWalls.Count > 0;
                // Placing works while Spiderman mode is on and started (the poses are turned by its flip, the placing code works in standing coordinates).
                if (removingSpidermanWalls ? !PrepareWallRemoval() : !PlacingAnyWalls && !SpidermanPlacingOk && (IsGimmickOn || australian.Active || spiderman.Active)) // still rolling back after a gimmick: the poses are turned
                {
                    if (!removingSpidermanWalls) ready = status = spidermanMode && !spiderman.Active ? "Spiderman mode is still starting." : "Turn the gimmick off to place walls.";
                    break;
                }
                if (StartWallEditing(true)) break;
                CancelAction();
                wallEditFlag = false;
                placingSpidermanWalls = !PlacingAnyWalls && spidermanWalls.Count == 0; // a press while either list is being placed cancels
                placingWalls = false;
                walls.Clear();
                SaveWallsSoon();
                spidermanWallFadeUntil = wallFadeUntil = AppClock.Ms; // either set may be what is on screen (the edit started from the other button)
                ready = status = placingSpidermanWalls ? "Aim the laser at the floor and press Action to place a wall." : removingSpidermanWalls ? "Walls removed." : "Walls cleared.";
                break;
            case DashboardAction.SpidermanNextWall:
                NextSpidermanWall();
                break;
            case DashboardAction.SnapRollPivot:
                if (vr is not null) trackerNames = vr.ConnectedTrackerNames();
                var nextSnapRollPivot = snapRollPivot + 1;
                snapRollPivot = (int)nextSnapRollPivot < (int)DragPivot.FirstTracker + (vr is null ? 0 : trackerNames.Length) ? nextSnapRollPivot : DragPivot.RightController;
                break;
            case DashboardAction.SnapRollDirection:
                snapRollDirection = snapRollDirection == SnapRollDirection.Turn ? SnapRollDirection.ForwardBack : snapRollDirection + 1;
                break;
            case DashboardAction.SnapRollRotation:
                snapRollInstant = !snapRollInstant;
                break;
            case DashboardAction.SnapRollAbsolute:
                snapRollAbsolute = !snapRollAbsolute; // a press already queued keeps the state it was pressed with
                break;
            case DashboardAction.SnapRollOffsetDown:
            case DashboardAction.SnapRollOffsetUp:
                snapRollOffsetCm = StepSnapRollOffset(snapRollOffsetCm, action == DashboardAction.SnapRollOffsetUp);
                break;
            case DashboardAction.SnapRollTimeDown:
            case DashboardAction.SnapRollTimeUp:
                snapRollMs = Math.Clamp(snapRollMs + (action == DashboardAction.SnapRollTimeUp ? AppSettings.SnapRollStepMs : -AppSettings.SnapRollStepMs), AppSettings.MinSnapRollMs, AppSettings.MaxSnapRollMs);
                break;
            case DashboardAction.SnapRollDelayDown:
            case DashboardAction.SnapRollDelayUp:
                snapRollDelayMs = Math.Clamp(snapRollDelayMs + (action == DashboardAction.SnapRollDelayUp ? AppSettings.SnapRollStepMs : -AppSettings.SnapRollStepMs), 0, AppSettings.MaxSnapRollDelayMs);
                break;
            case DashboardAction.WristRollForward45 when !IsGimmickOn: // a greyed button while a gimmick is on does nothing
            case DashboardAction.WristRollBack45 when !IsGimmickOn:
            case DashboardAction.WristRollForward90 when !IsGimmickOn:
            case DashboardAction.WristRollBack90 when !IsGimmickOn:
                SnapRollPress(action);
                break;
            case DashboardAction.WristRollForward45:
            case DashboardAction.WristRollBack45:
            case DashboardAction.WristRollForward90:
            case DashboardAction.WristRollBack90:
                break;
            case DashboardAction.WristUpright when SmoothResetRunning:
                ready = status = "Smooth Reset turns you upright on the way.";
                break;
            case DashboardAction.WristUpright when !IsGimmickOn: // a greyed button while a gimmick is on does nothing
                BeginUprightTurn();
                break;
            case DashboardAction.WristUpright:
                break;
            case DashboardAction.WristSmoothReset when SmoothResetGimmickBlocks || DashboardPanel.IsTeleportCategory(mode): // a greyed button (a gimmick but a running Rubber Band is on, teleport mode) does nothing
                break;
            case DashboardAction.WristSmoothReset:
                WristSmoothReset();
                break;
            case DashboardAction.SpidermanWallWalk:
                spidermanWallWalk = !spidermanWallWalk;
                break;
            case DashboardAction.DriverInstall:
            case DashboardAction.DriverRemove:
                _ = ChangeDriverRegistration(action == DashboardAction.DriverRemove);
                break;
            case DashboardAction.DebugPage:
                debugPageOpen = !debugPageOpen;
                if (debugPageOpen && !debugExporting) debugStatus = null; // an old export result does not come back on the next visit
                repeatedStep = DashboardAction.None;
                break;
            case DashboardAction.DebugLogging:
                SetDebugLogging(!debugLogging);
                break;
            case DashboardAction.DebugExport:
                _ = ExportLogs();
                break;
            case DashboardAction.DebugClearPlaySpace:
                ClearPlaySpace();
                break;
            case DashboardAction.SteamStartup:
                if (vr is not null)
                {
                    vr.SetAutoLaunch(!vr.GetAutoLaunch());
                    autoLaunch = vr.GetAutoLaunch();
                }
                break;
            case DashboardAction.BrakeStrengthDown:
            case DashboardAction.BrakeStrengthUp:
                BrakeStrengthForMode = PercentStep(BrakeStrengthForMode, action == DashboardAction.BrakeStrengthUp, 5, 0, 100);
                break;
            case DashboardAction.FlightLineDown:
                flightDirectionLineCm = Math.Max(0, flightDirectionLineCm - 1);
                break;
            case DashboardAction.FlightLineUp:
                flightDirectionLineCm = Math.Min(200, flightDirectionLineCm + 1);
                break;
            case DashboardAction.CloseToTray: closeToTray = !closeToTray; break;
            case DashboardAction.StartMinimized: startMinimized = !startMinimized; break;
            case DashboardAction.MinimizeToTray: minimizeToTray = !minimizeToTray; break;
            case DashboardAction.ScaleCenterWithDistance:
                scalePlaySpaceCenterWithDistance = !scalePlaySpaceCenterWithDistance;
                break;
            case DashboardAction.AnimatePatterns:
                animatePatterns = !animatePatterns;
                break;
            case DashboardAction.PatternSpeed:
                if (animatePatterns) patternSpeedPercent = PatternSpeed.Next(patternSpeedPercent);
                break;
            case DashboardAction.PickCenterColor:
                // Opening remembers both colours, transparency and size so Cancel can put them back; Save keeps what was set. It opens with Color 1 picked.
                centerColorPickerOpen = !centerColorPickerOpen;
                discardPrompt = false;
                accentColorPick2 = false;
                colorSnapshot = centerColorPickerOpen ? (playSpaceCenterColor, accentColor2, playSpaceCenterTransparency, playSpaceCenterSize, scalePlaySpaceCenterWithDistance) : null;
                break;
            case DashboardAction.AccentColorPick:
                accentColorPick2 = !accentColorPick2;
                break;
            case DashboardAction.CancelColorPicker:
                if (colorSnapshot is { } opened && opened != (playSpaceCenterColor, accentColor2, playSpaceCenterTransparency, playSpaceCenterSize, scalePlaySpaceCenterWithDistance))
                    discardPrompt = true;
                else
                {
                    centerColorPickerOpen = false;
                    colorSnapshot = null;
                    colorDragChannel = -1;
                }
                break;
            case DashboardAction.CancelPointEdit:
                if (pointsChanged) discardPrompt = true;
                else
                {
                    FinishPointInput(null);
                    editPoint = -1;
                    pointSnapshot = null;
                }
                break;
            case DashboardAction.KeepEditing: discardPrompt = false; break;
            case DashboardAction.DiscardChanges:
                discardPrompt = false;
                if (centerColorPickerOpen && colorSnapshot is { } colors)
                {
                    (playSpaceCenterColor, accentColor2, playSpaceCenterTransparency, playSpaceCenterSize, scalePlaySpaceCenterWithDistance) = colors;
                    centerColorPickerOpen = false;
                    colorSnapshot = null;
                    colorDragChannel = -1;
                }
                else if (editPoint >= 0 && pointSnapshot is { } original && selectedPattern >= 0)
                {
                    FinishPointInput(null);
                    patternSavePending = false;
                    patternLibrary.Save(patternIds[selectedPattern], original);
                    activePattern = original;
                    editPoint = -1;
                    pointSnapshot = null;
                    pointsChanged = false;
                    ready = status = "Changes discarded.";
                }
                break;
            case >= DashboardAction.CenterColorChannel and < DashboardAction.CenterColorChannel + DashboardPanel.ColorChannelCount * DashboardPanel.ColorChannelValues:
                int channelValue = action - DashboardAction.CenterColorChannel;
                int channel = channelValue / DashboardPanel.ColorChannelValues;
                int value = channelValue % DashboardPanel.ColorChannelValues;
                if (channel == DashboardPanel.TransparencyChannel)
                {
                    playSpaceCenterTransparency = value;
                    break;
                }
                if (channel == DashboardPanel.SizeChannel)
                {
                    playSpaceCenterSize = DashboardPanel.MinCenterSize + value;
                    break;
                }
                int shift = (2 - channel) * 8;
                SetPickedColor((PickedColor & ~(255 << shift)) | (value << shift));
                break;
            case DashboardAction.HexField1:
            case DashboardAction.HexField2:
                if (centerColorPickerOpen) BeginHexTyping(action == DashboardAction.HexField2);
                break;
            case DashboardAction.PlaySpaceCenter: showPlaySpaceCenter = !showPlaySpaceCenter; break;
            case DashboardAction.Coordinates: showCoordinates = !showCoordinates; break;
            case DashboardAction.WristResetSettings: wristResetConfirm = true; break;
            case DashboardAction.WristResetCancel: wristResetConfirm = false; break;
            case DashboardAction.WristResetConfirm:
                // Every wrist menu setting back to default (size, transparency, hide angle, positions, and any added later);
                // which controller wears it stays as chosen.
                wristResetConfirm = false;
                ApplyWristSettings(WristMenuSettings.Reset(CurrentSettings));
                break;
            case DashboardAction.WristTransparencyDown:
            case DashboardAction.WristTransparencyUp:
                wristMenuTransparency = PercentStep(wristMenuTransparency, action == DashboardAction.WristTransparencyUp, 5, 0, WristMenu.MaxTransparency);
                wristMenuPointedTransparency = WristMenu.LimitPointed(wristMenuPointedTransparency, wristMenuTransparency); // never more transparent than normal
                break;
            case DashboardAction.WristPointedDown:
            case DashboardAction.WristPointedUp:
                wristMenuPointedTransparency = PercentStep(wristMenuPointedTransparency, action == DashboardAction.WristPointedUp, 5, 0, wristMenuTransparency);
                break;
            case DashboardAction.WristOutlineAlways:
                wristOutlineAlways = !wristOutlineAlways;
                break;
            case DashboardAction.WristBackground:
                wristButtonBackground = !wristButtonBackground;
                break;
            case DashboardAction.WristShowTime:
                wristShowTime = !wristShowTime;
                break;
            case DashboardAction.WristShowCoordinates:
                wristShowCoordinates = !wristShowCoordinates;
                break;
            case DashboardAction.WristColumnsDown or DashboardAction.WristColumnsUp or DashboardAction.WristRowsDown or DashboardAction.WristRowsUp:
            {
                // The grid grows or shrinks; every item keeps its row and column, and those in cells that no longer exist go back to the list.
                ResizeWristGrid(wristColumns + (action == DashboardAction.WristColumnsUp ? 1 : action == DashboardAction.WristColumnsDown ? -1 : 0),
                    wristRows + (action == DashboardAction.WristRowsUp ? 1 : action == DashboardAction.WristRowsDown ? -1 : 0));
                break;
            }
            case DashboardAction.WristBobbingAll when swingMode: // a greyed button while Swing is on does nothing
                break;
            case DashboardAction.WristBobbingAll:
                // Idle bobbing is global: it works in every mode and with every gimmick.
                idleBobbing = !idleBobbing;
                hoverTick = 0;
                break;
            case DashboardAction.WristFloorBounceAll when !IsGimmickOn:
                floorBounce = spaceDragFloorBounce = !WristToggleOn(WristToggle.FloorBounce);
                break;
            case DashboardAction.WristCeilingBounceAll when !IsGimmickOn:
                ceilingBounce = spaceDragCeilingBounce = !WristToggleOn(WristToggle.CeilingBounce);
                if (mode is TeleportMode.SpaceDrag or TeleportMode.SpaceDrag3D)
                {
                    ceilingPreviewCm = ceilingCm;
                    ceilingPreviewUntil = ceilingBounce ? AppClock.Ms + 5500 : AppClock.Ms;
                }
                break;
            case DashboardAction.WristHideAngleDown:
            case DashboardAction.WristHideAngleUp:
                wristMenuHideAngle = WristMenu.StepHideAngle(wristMenuHideAngle, action == DashboardAction.WristHideAngleUp);
                break;
            case DashboardAction.WristSettings:
                wristSettingsOpen = !wristSettingsOpen;
                wristResetConfirm = false;
                wristLayoutOpen = false;
                repeatedStep = DashboardAction.None;
                break;
            case DashboardAction.WristLayoutEdit:
                // Opening the editor remembers the layout so Cancel can bring it back; Save just closes (changes are saved as they are made).
                if (!wristLayoutOpen) wristLayoutSnapshot = (wristColumns, wristRows, wristSlots.ToArray());
                wristLayoutOpen = !wristLayoutOpen;
                wristDrag = null;
                wristScroll.To(0, 0, false);
                wristGlide.Stop();
                break;
            case DashboardAction.WristLayoutCancel:
                if (wristLayoutSnapshot is var (columns0, rows0, slots0))
                {
                    (wristColumns, wristRows, wristSlots) = (columns0, rows0, slots0.ToArray());
                    RebuildWristLayout();
                    saveSettingsAt = AppClock.Ms + 250;
                }
                wristLayoutSnapshot = null;
                wristLayoutOpen = false;
                wristDrag = null;
                wristScroll.To(0, 0, false);
                wristGlide.Stop();
                break;
            case DashboardAction.WristMenu:
                wristMenuHand = wristMenuHand switch
                {
                    WristMenuHand.Off => WristMenuHand.Left,
                    WristMenuHand.Left => WristMenuHand.Right,
                    _ => WristMenuHand.Off
                };
                wristGrabOffset = null;
                wristFailed = false;
                break;
            case DashboardAction.WristSizeDown:
            case DashboardAction.WristSizeUp:
                wristMenuSizePercent = Math.Clamp(wristMenuSizePercent + (action == DashboardAction.WristSizeUp ? WristMenu.SizeStepPercent : -WristMenu.SizeStepPercent), WristMenu.MinSizePercent, WristMenu.MaxSizePercent);
                wristSizeExact = wristMenuSizePercent;
                break;
            case DashboardAction.Bindings: vr?.OpenBindings(); break;
            case DashboardAction.UndoPoint:
                if (customPoints.Count == 0) break;
                customPoints.RemoveAt(customPoints.Count - 1);
                customAngles.RemoveAt(customAngles.Count - 1);
                ready = status = "Last point removed.";
                break;
            case DashboardAction.Normal: SelectMode(TeleportMode.Teleport); break;
            case DashboardAction.Circle: SelectMode(TeleportMode.Circle); break;
            case DashboardAction.Sweep: SelectMode(TeleportMode.Sweep); break;
            case DashboardAction.SweepDirection: sweepSettings = sweepSettings.Stacked ? sweepSettings with { Stacked = false, Vertical = false }
                    : sweepSettings.Vertical ? sweepSettings with { Stacked = true, Vertical = false }
                    : sweepSettings with { Vertical = true };
                break;
            case DashboardAction.Fly: SelectMode(TeleportMode.Flight); break;
            case DashboardAction.HoverIntensityDown:
            case DashboardAction.HoverIntensityUp:
                bobbingIntensity = FlightSteering.StepBobbingIntensity(bobbingIntensity, action == DashboardAction.HoverIntensityUp);
                break;
            case DashboardAction.BobbingTimeDown:
            case DashboardAction.BobbingTimeUp:
                bobbingTimeTenths = FlightSteering.StepBobbingTime(bobbingTimeTenths, action == DashboardAction.BobbingTimeUp);
                break;
            case DashboardAction.IdleHoverBobbing when swingMode:
                ready = status = "Turn Swing off to change Idle bobbing.";
                break;
            case DashboardAction.IdleHoverBobbing:
                idleBobbing = !idleBobbing;
                hoverTick = 0;
                break;
            case DashboardAction.BoostSpeedDown:
            case DashboardAction.BoostSpeedUp:
                flyBoostSpeed = FlightSteering.AdjustBoostSpeed(flyBoostSpeed, action == DashboardAction.BoostSpeedUp);
                break;
            case DashboardAction.DirectFlight:
                CancelAction();
                directFlight = !directFlight;
                break;
            case DashboardAction.Flight3D:
                CancelAction();
                flight3D = !flight3D;
                break;
            case DashboardAction.FlyDirection:
                CancelAction();
                flyDirection = flyDirection == DragPivot.Headset ? DragPivot.RightController : flyDirection + 1;
                break;
            case DashboardAction.FlySpeedDown:
            case DashboardAction.FlySpeedUp:
                flySpeed = Math.Max(.25m, flySpeed + (action == DashboardAction.FlySpeedUp ? .25m : -.25m));
                if (flyTopSpeed > 0) flyTopSpeed = Math.Max(flySpeed, flyTopSpeed);
                break;
            case DashboardAction.FlyTopSpeedDown:
            case DashboardAction.FlyTopSpeedUp:
                flyTopSpeed = FlightSteering.AdjustTopSpeed(flyTopSpeed, flySpeed, action == DashboardAction.FlyTopSpeedUp);
                break;
            case DashboardAction.FlyPitchDown:
            case DashboardAction.FlyPitchUp:
                flyPitchOffset = Math.Clamp(flyPitchOffset + (action == DashboardAction.FlyPitchUp ? 1 : -1),
                    -FlightSteering.MaxOffset, FlightSteering.MaxOffset);
                break;
            case DashboardAction.FlyYawDown:
            case DashboardAction.FlyYawUp:
                flyYawOffset = Math.Clamp(flyYawOffset + (action == DashboardAction.FlyYawUp ? 1 : -1),
                    -FlightSteering.MaxOffset, FlightSteering.MaxOffset);
                break;
            case DashboardAction.FlySmoothingDown:
            case DashboardAction.FlySmoothingUp:
                flyRotationSmoothing = PercentStep(flyRotationSmoothing, action == DashboardAction.FlySmoothingUp, 5, 0, 100);
                break;
            case DashboardAction.FlyAccelerationDown:
            case DashboardAction.FlyAccelerationUp:
                flyAcceleration = Math.Clamp(flyAcceleration + (action == DashboardAction.FlyAccelerationUp ? .25m : -.25m), 0m, 30m);
                break;
            case DashboardAction.SpaceDrag: SelectMode(TeleportMode.SpaceDrag); break;
            case DashboardAction.ControllerTurn: SelectMode(TeleportMode.SpaceDrag3D); break;
            case DashboardAction.Custom: SelectMode(TeleportMode.Custom); break;
            case DashboardAction.CustomRecord: ToggleRecording(); break;
            case DashboardAction.CustomDrag:
                CancelAction();
                if (!editorDrag) { editorDrag = true; editorDrag3D = false; }
                else if (!editorDrag3D) editorDrag3D = true;
                else { editorDrag = false; editorDrag3D = false; }
                break;
            case DashboardAction.SaveHeight: saveHeight = !saveHeight; break;
            case DashboardAction.SaveRotation: saveRotation = !saveRotation; break;
            case DashboardAction.LockHeight:
                lockDragHeight = !lockDragHeight;
                break;
            case DashboardAction.EditName:
                if (!naming && activePattern is { } pattern) renameName = pattern.Name ?? "";
                naming = true;
                break;
            case DashboardAction.FinishName:
                if (naming && activePattern is { } saved)
                {
                    string name = renameName.Trim();
                    if (name.Length == 0)
                    {
                        status = "Enter a pattern name.";
                        break;
                    }
                    int id = patternIds[selectedPattern];
                    string? oldKey = patternKeys[selectedPattern];
                    var updated = saved with { Name = name };
                    patternLibrary.Save(id, updated);
                    RemapWristPattern(oldKey, patternLibrary.KeyOf(id));
                    activePattern = updated;
                    RefreshPatterns();
                    ready = status = "Pattern renamed.";
                }
                naming = false;
                break;
            case DashboardAction.Backspace:
                if (EditingName.Length > 0) EditingName = EditingName[..^1];
                break;
            case DashboardAction.CancelCustom:
                confirmDelete = false;
                break;
            case DashboardAction.DeletePattern: confirmDelete = true; CancelAction(); break;
            case DashboardAction.ConfirmDelete:
                if (selectedPattern < 0 || !confirmDelete) break;
                RemapWristPattern(patternKeys[selectedPattern], null);
                patternSavePending = false; // the pattern is gone, nothing to write
                patternLibrary.Delete(patternIds[selectedPattern]);
                SelectMode(TeleportMode.Custom);
                RefreshPatterns();
                ready = status = "Pattern deleted.";
                break;
            case DashboardAction.PageUp: patternPage++; break;
            case DashboardAction.PageDown: patternPage--; break;
            case DashboardAction.EditPoints when activePattern is not null:
                CancelAction();
                editPoint = 0;
                pointSnapshot = activePattern;
                pointsChanged = false;
                discardPrompt = false;
                pointScroll.To(0, 0, false);
                break;
            case DashboardAction.DonePoints:
                CloseCellInput(); // commits the value typed in the open cell
                editPoint = -1;
                pointSnapshot = null;
                pointsChanged = false;
                break;
            case DashboardAction.AddPoint when editPoint >= 0 && activePattern is { Points.Length: < 256 } savedPoints:
                var appended = savedPoints.AppendPoint();
                patternLibrary.Save(patternIds[selectedPattern], appended);
                activePattern = appended;
                pointsChanged = true;
                // Glide to the new last row.
                pointScroll.To(DashboardPanel.PointScrollToShow(appended.Points.Length - 1, (int)MathF.Round(pointScroll.Target), appended.Points.Length),
                    DashboardPanel.PointScrollMax(appended.Points.Length));
                break;
            case DashboardAction.CustomSmooth:
            case DashboardAction.CustomIntervalDown:
            case DashboardAction.CustomIntervalUp:
            case DashboardAction.CustomRepeat:
            case DashboardAction.CustomOrder:
                ChangePatternSettings(action);
                break;
            case >= DashboardAction.PatternRow and < DashboardAction.PatternRow + DashboardPanel.PatternsPerPage:
                OpenPattern(patternPage * DashboardPanel.PatternsPerPage + (action - DashboardAction.PatternRow));
                break;
            case DashboardAction.Toggle:
                EndSpaceTurn();
                CancelAction();
                teleportEnabled = !teleportEnabled;
                status = teleportEnabled ? ready : PausedStatus();
                break;
            case DashboardAction.Reset: ResetPlaySpace(); break;
            case DashboardAction.PatternTransition when mode == TeleportMode.Teleport:
                turnSettings = turnSettings with { SmoothTransition = !turnSettings.SmoothTransition };
                break;
            case DashboardAction.PatternTransition when mode == TeleportMode.Sweep:
                sweepSettings = sweepSettings with { SmoothTransition = !sweepSettings.SmoothTransition };
                break;
            case DashboardAction.PatternTransition when mode == TeleportMode.Circle:
                settings = settings with { SmoothTransition = !settings.SmoothTransition };
                break;
            case DashboardAction.RadiusDown or DashboardAction.RadiusUp or DashboardAction.PointsDown or
                DashboardAction.PointsUp or DashboardAction.IntervalDown or DashboardAction.IntervalUp or DashboardAction.Order or
                DashboardAction.SweepPointsDown or DashboardAction.SweepPointsUp or DashboardAction.RowDistanceDown or DashboardAction.RowDistanceUp
                when mode == TeleportMode.Sweep:
                sweepSettings = action switch
                {
                    DashboardAction.RadiusDown => sweepSettings with { Width = Math.Max(.25m, sweepSettings.Width - .25m) },
                    DashboardAction.RadiusUp => sweepSettings with { Width = Math.Min(1000m, sweepSettings.Width + .25m) },
                    DashboardAction.PointsDown => sweepSettings with { Rows = Math.Max(1, sweepSettings.Rows - 1) },
                    DashboardAction.PointsUp => sweepSettings with { Rows = Math.Min(SweepControls.MaxRows, sweepSettings.Rows + 1) },
                    DashboardAction.SweepPointsDown => sweepSettings with { PointsPerRow = Math.Max(2, sweepSettings.PointsPerRow - 1) },
                    DashboardAction.SweepPointsUp => sweepSettings with { PointsPerRow = Math.Min(32, sweepSettings.PointsPerRow + 1) },
                    DashboardAction.RowDistanceDown => sweepSettings with { RowDistance = SweepControls.SnapRowDistance(sweepSettings.EffectiveRowDistance - SweepControls.RowDistanceStep) },
                    DashboardAction.RowDistanceUp => sweepSettings with { RowDistance = SweepControls.SnapRowDistance(sweepSettings.EffectiveRowDistance + SweepControls.RowDistanceStep) },
                    DashboardAction.Order => sweepSettings with { Random = !sweepSettings.Random },
                    DashboardAction.IntervalDown => sweepSettings with { IntervalMs = Math.Max(10, sweepSettings.IntervalMs - 10) },
                    _ => sweepSettings with { IntervalMs = Math.Min(60000, sweepSettings.IntervalMs + 10) }
                };
                break;
            case DashboardAction.RadiusDown: settings = settings with { Radius = Math.Max(.25m, settings.Radius - .25m) }; break;
            case DashboardAction.RadiusUp: settings = settings with { Radius = Math.Min(1000m, settings.Radius + .25m) }; break;
            case DashboardAction.PointsDown: settings = settings with { Points = Math.Max(3, settings.Points - 1) }; break;
            case DashboardAction.PointsUp: settings = settings with { Points = Math.Min(360, settings.Points + 1) }; break;
            case DashboardAction.IntervalDown or DashboardAction.IntervalUp when mode == TeleportMode.Teleport:
                if (turnSettings.SmoothTransition)
                    turnSettings = turnSettings with { TransitionMs = Math.Clamp(turnSettings.TransitionMs +
                        (action == DashboardAction.IntervalUp ? 10 : -10), 10, 60000) };
                break;
            case DashboardAction.IntervalDown: settings = settings with { IntervalMs = Math.Max(10, settings.IntervalMs - 10) }; break;
            case DashboardAction.IntervalUp: settings = settings with { IntervalMs = Math.Min(60000, settings.IntervalMs + 10) }; break;
            case DashboardAction.Order: settings = settings with { Random = !settings.Random }; break;
            case DashboardAction.GravityDown:
            case DashboardAction.GravityUp:
                ref int gravity = ref (mode == TeleportMode.Flight ? ref flightGravity : ref (RegularDragSettings ? ref spaceDragGravity : ref gravity3D));
                bool increase = action == DashboardAction.GravityUp;
                gravity = PercentStep(gravity, increase, 5, -100, 100);
                break;
            case DashboardAction.ShowDragGrids when swingMode: // greyed on the wrist too; a grid that is already shown stays
                ready = status = "Turn Swing off to change Show boundaries.";
                break;
            case DashboardAction.ShowDragGrids:
                showDragGrids = !showDragGrids;
                if (!showDragGrids)
                {
                    wallFadeUntil = AppClock.Ms;
                    ceilingPreviewUntil = wallFadeUntil;
                }
                break;
            case DashboardAction.DragWalls when (EditingWalls || !PlacingAnyWalls && walls.Count > 0) && !PrepareWallRemoval(): // editing or removing: works with any gimmick on, unless it must wait
                break;
            case DashboardAction.DragWalls when !IsGimmickOn && (PlacingAnyWalls || walls.Count == 0) && (australian.Active || spiderman.Active): // still rolling back: the poses are turned
                ready = status = "Wait until the space is turned back to place walls.";
                break;
            case DashboardAction.DragWalls when spidermanMode && !spiderman.Active && !PlacingAnyWalls && walls.Count == 0: // on but not started: its poses are not turned yet
                ready = status = "Spiderman mode is still starting.";
                break;
            case DashboardAction.DragWalls when !IsGimmickOn || SpidermanPlacingOk || PlacingAnyWalls || walls.Count > 0: // cancelling and removing are always possible
                if (StartWallEditing(false)) break; // walls placed, editing possible: Edit walls (the walls stay)
                CancelAction();
                bool removingWalls = EditingWalls || !PlacingAnyWalls && walls.Count > 0; // placed walls (or edit mode): this press only removes them
                wallEditFlag = false;
                placingWalls = !PlacingAnyWalls && walls.Count == 0; // a press while either list is being placed cancels
                placingSpidermanWalls = false;
                walls.Clear();
                SaveWallsSoon();
                wallFadeUntil = spidermanWallFadeUntil = AppClock.Ms; // either set may be what is on screen (the edit started from the other button)
                ready = status = placingWalls ? "Aim the laser at the floor and press Action to place a wall." : removingWalls ? "Walls removed." : "Walls cleared.";
                break;
            case DashboardAction.KeepDragActive:
                keepSpaceDragActive = !keepSpaceDragActive;
                CancelAction();
                break;
            case DashboardAction.DragRotate:
                CancelAction();
                spaceDragRotate = !spaceDragRotate;
                break;
            case DashboardAction.DragHeightLock:
                spaceDragLockHeight = !spaceDragLockHeight;
                spaceDragFalling = false;
                break;
            case DashboardAction.CeilingToggle:
                ref bool selectedCeiling = ref (RegularDragSettings ? ref spaceDragCeilingBounce : ref ceilingBounce);
                selectedCeiling = !selectedCeiling;
                ceilingPreviewCm = ceilingCm;
                ceilingPreviewUntil = selectedCeiling ? AppClock.Ms + 5500 : AppClock.Ms;
                break;
            case DashboardAction.CeilingDown:
            case DashboardAction.CeilingUp:
                StepCeiling(action == DashboardAction.CeilingUp);
                ceilingPreviewCm = ceilingCm;
                ceilingPreviewUntil = AppClock.Ms + 5500;
                break;
            case DashboardAction.TurnStrengthDown: turnStrength = Math.Max(0m, turnStrength - .25m); break;
            case DashboardAction.TurnStrengthUp: turnStrength = Math.Min(AppSettings.MaxTurnStrength, turnStrength + .25m); break;
            case DashboardAction.TurnDragDown: turnDragSteps = Math.Max(AppSettings.MinTurnDragSteps, turnDragSteps - 1); break;
            case DashboardAction.TurnDragUp: turnDragSteps = Math.Min(AppSettings.MaxTurnDragSteps, turnDragSteps + 1); break;
            case DashboardAction.FloorOffsetDown:
            case DashboardAction.FloorOffsetUp:
                // Auto is the step below 0 cm.
                ref int offset = ref (RegularDragSettings ? ref spaceDragFloorOffsetCm : ref floorOffsetCm);
                ref bool auto = ref (RegularDragSettings ? ref spaceDragFloorOffsetAuto : ref floorOffsetAuto);
                (offset, auto) = StepFloorOffset(offset, auto, action == DashboardAction.FloorOffsetUp);
                break;
            case DashboardAction.Bounce:
                if (RegularDragSettings) spaceDragFloorBounce = !spaceDragFloorBounce;
                else floorBounce = !floorBounce;
                break;
            case DashboardAction.ResistanceLock:
                resistanceLocked = !resistanceLocked;
                if (resistanceLocked) spinResistance = glideResistance;
                break;
            case DashboardAction.SpinDown: spinResistance = ResistanceStep(spinResistance, false); if (resistanceLocked) glideResistance = spinResistance; break;
            case DashboardAction.SpinUp: spinResistance = ResistanceStep(spinResistance, true); if (resistanceLocked) glideResistance = spinResistance; break;
            case DashboardAction.ResistanceDown:
                if (mode == TeleportMode.Flight) flightResistance = ResistanceStep(flightResistance, false);
                else if (RegularDragSettings) spaceDragResistance = ResistanceStep(spaceDragResistance, false);
                else { glideResistance = ResistanceStep(glideResistance, false); if (resistanceLocked) spinResistance = glideResistance; }
                break;
            case DashboardAction.ResistanceUp:
                if (mode == TeleportMode.Flight) flightResistance = ResistanceStep(flightResistance, true);
                else if (RegularDragSettings) spaceDragResistance = ResistanceStep(spaceDragResistance, true);
                else { glideResistance = ResistanceStep(glideResistance, true); if (resistanceLocked) spinResistance = glideResistance; }
                break;
            case DashboardAction.MultiplierDown: dragSettings = dragSettings with { Multiplier = Math.Max(.25m, dragSettings.Multiplier - .25m) }; break;
            case DashboardAction.MultiplierUp: dragSettings = dragSettings with { Multiplier = dragSettings.Multiplier + .25m }; break;
            case DashboardAction.StrengthDown:
                dragSettings = dragSettings with
                {
                    AccelerationStrength = Math.Max(0m, dragSettings.AccelerationStrength - .25m)
                };
                break;
            case DashboardAction.StrengthUp:
                dragSettings = dragSettings with
                {
                    AccelerationStrength = Math.Min(100m, dragSettings.AccelerationStrength + .25m)
                };
                break;
            case DashboardAction.TurnDown: turnSettings = turnSettings with { Multiplier = Math.Max(.25m, turnSettings.Multiplier - .25m) }; break;
            case DashboardAction.TurnUp: turnSettings = turnSettings with { Multiplier = turnSettings.Multiplier + .25m }; break;
            case DashboardAction.ToggleTurn:
                turnSettings = turnSettings with { Enabled = !turnSettings.Enabled };
                ReleaseTurnSet();
                lastTurnTick = AppClock.Ms;
                CancelAction();
                if (normalTeleported) status = ready = NormalLandingStatus();
                break;
        }
        if (settingsFile is not null && before != CurrentSettings)
            saveSettingsAt = AppClock.Ms + 250;
    }

    private void ResizeWristGrid(int newColumns, int newRows)
    {
        int columns = Math.Clamp(newColumns, WristLayout.MinColumns, WristLayout.MaxColumns);
        int rows = Math.Clamp(newRows, WristLayout.MinRows, WristLayout.MaxRows);
        if (columns == wristColumns && rows == wristRows) return;
        RectangleF oldRest = WristEditorPlaces.Picture;
        wristSlots = WristLayout.Resize(WristEditorSlots(), wristColumns, wristRows, columns, rows);
        wristColumns = columns;
        wristRows = rows;
        RebuildWristLayout();
        if (!WristEditorOpen) return;
        // The editor's picture glides only when it changes its place around the card's title; else it is there at once (a running glide aims anew).
        RectangleF newRest = WristEditorPlaces.Picture;
        if (WristPictureGlide.SwitchesPlace(oldRest, newRest)) wristGlide.Start(wristGlide.Shown ?? oldRest, newRest);
        else wristGlide.Retarget(newRest);
    }
}
