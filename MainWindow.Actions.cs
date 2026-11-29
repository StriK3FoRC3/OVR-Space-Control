// Main window: test hooks, mode selection, HandleAction, pointer handling and stepper repeat.
internal sealed partial class MainWindow : Form
{
    // Self-test hooks: click a panel action and read the state the panel would draw, with a test pattern library.
    internal PanelState PanelStateNow => State;
    /// <summary>Self-test hook: the settings that would be saved now.</summary>
    internal AppSettings SettingsNow => CurrentSettings;
    internal SavedPattern? OpenedPattern => activePattern;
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
        if (down is bool pressed) HandlePointer(DashboardPanel.HitTest(panelPoint, State), pressed, inVr: true);
    }
    internal void ActivateWrist(WristEntry entry) => ActivateWristEntry(entry);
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

    internal void SelectMode(TeleportMode next)
    {
        settingsOpen = experimentalOpen = false;
        centerColorPickerOpen = false;
        wristSettingsOpen = wristLayoutOpen = debugPageOpen = false;
        colorDragChannel = -1;
        discardPrompt = wristResetConfirm = false;
        colorSnapshot = null;
        pointSnapshot = null;
        pointsChanged = false;
        if (australianMode)
        {
            // Choosing a mode ends Australian mode, which only stands in for the selected one while it is on.
            australianMode = false;
            australianPreviousMode = null;
            australianNoticeShown = false;
            ready = status = "Australian mode off.";
        }
        ApplyMode(next);
    }

    private void ApplyMode(TeleportMode next)
    {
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

    private void HandleAction(DashboardAction action)
    {
        if (action == DashboardAction.None) return;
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
                settingsOpen = !settingsOpen;
                experimentalOpen = false;
                centerColorPickerOpen = false;
                wristSettingsOpen = wristLayoutOpen = debugPageOpen = false;
                colorDragChannel = -1;
                discardPrompt = wristResetConfirm = false;
                colorSnapshot = null;
                if (settingsOpen) rotationDriver.ReadRegistration();
                repeatedStep = DashboardAction.None;
                break;
            case DashboardAction.Experimental:
                // The app icon: a hidden page that sits under Settings (the Settings button and the mode tabs close it again).
                experimentalOpen = !experimentalOpen;
                settingsOpen = experimentalOpen;
                centerColorPickerOpen = false;
                wristSettingsOpen = wristLayoutOpen = debugPageOpen = false;
                colorDragChannel = -1;
                discardPrompt = wristResetConfirm = false;
                colorSnapshot = null;
                repeatedStep = DashboardAction.None;
                break;
            case DashboardAction.AustralianMode:
                if (!australianMode && !(driverReadyForTests ?? (rotationDriver.Ready && rotationDriver.SupportsFlip)))
                {
                    ready = status = "Australian mode needs the SteamVR driver (install it in Settings, then restart SteamVR).";
                    break;
                }
                EndSpaceTurn();
                CancelAction();
                if (!australianMode)
                {
                    australianPreviousMode = mode;
                    australianMode = true;
                    ApplyMode(TeleportMode.SpaceDrag);
                }
                else
                {
                    var back = australianPreviousMode ?? mode;
                    australianPreviousMode = null;
                    australianMode = false;
                    ApplyMode(back);
                }
                australianNoticeShown = false;
                ready = status = australianMode ? "Australian mode on. You are standing on the ceiling." : "Australian mode off.";
                break;
            case DashboardAction.AustralianInvertLeftRight:
                australianInvertLeftRight = !australianInvertLeftRight;
                break;
            case DashboardAction.AustralianInWrist:
                australianInWrist = !australianInWrist;
                if (!australianInWrist) ClearAustralianSlot();
                RebuildWristLayout();
                break;
            case DashboardAction.AustralianCeilingDown:
            case DashboardAction.AustralianCeilingUp:
                australianCeilingCm = (int)Math.Clamp((long)australianCeilingCm + (action == DashboardAction.AustralianCeilingUp ? 10 : -10), AppSettings.MinAustralianCeilingCm, int.MaxValue);
                ceilingPreviewCm = australianCeilingCm;
                ceilingPreviewUntil = Environment.TickCount64 + 5500;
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
            case DashboardAction.DriverInstall:
            case DashboardAction.DriverRemove:
                _ = ChangeDriverRegistration(action == DashboardAction.DriverRemove);
                break;
            case DashboardAction.DebugPage:
                debugPageOpen = !debugPageOpen;
                repeatedStep = DashboardAction.None;
                break;
            case DashboardAction.DebugLogging:
                SetDebugLogging(!debugLogging);
                break;
            case DashboardAction.DebugExport:
                _ = ExportLogs();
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
            case DashboardAction.PickCenterColor:
                // Opening remembers the colour, transparency and size so Cancel can put them back; Save keeps what was set.
                centerColorPickerOpen = !centerColorPickerOpen;
                discardPrompt = false;
                colorSnapshot = centerColorPickerOpen ? (playSpaceCenterColor, playSpaceCenterTransparency, playSpaceCenterSize, scalePlaySpaceCenterWithDistance) : null;
                break;
            case DashboardAction.CancelColorPicker:
                if (colorSnapshot is { } opened && opened != (playSpaceCenterColor, playSpaceCenterTransparency, playSpaceCenterSize, scalePlaySpaceCenterWithDistance))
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
                    (playSpaceCenterColor, playSpaceCenterTransparency, playSpaceCenterSize, scalePlaySpaceCenterWithDistance) = colors;
                    centerColorPickerOpen = false;
                    colorSnapshot = null;
                    colorDragChannel = -1;
                }
                else if (editPoint >= 0 && pointSnapshot is { } original && selectedPattern >= 0)
                {
                    FinishPointInput(null);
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
                playSpaceCenterColor = (playSpaceCenterColor & ~(255 << shift)) | (value << shift);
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
                break;
            case DashboardAction.WristPointedDown:
            case DashboardAction.WristPointedUp:
                wristMenuPointedVisibility = PercentStep(wristMenuPointedVisibility, action == DashboardAction.WristPointedUp, 5, 0, WristMenu.MaxPointedVisibility);
                break;
            case DashboardAction.WristOutlineAlways:
                wristOutlineAlways = !wristOutlineAlways;
                break;
            case DashboardAction.WristBackground:
                wristButtonBackground = !wristButtonBackground;
                break;
            case DashboardAction.WristColumnsDown or DashboardAction.WristColumnsUp or DashboardAction.WristRowsDown or DashboardAction.WristRowsUp:
            {
                // The grid grows or shrinks; every item keeps its row and column, and those in cells that no longer exist go back to the list.
                int columns = Math.Clamp(wristColumns + (action == DashboardAction.WristColumnsUp ? 1 : action == DashboardAction.WristColumnsDown ? -1 : 0), WristLayout.MinColumns, WristLayout.MaxColumns);
                int rows = Math.Clamp(wristRows + (action == DashboardAction.WristRowsUp ? 1 : action == DashboardAction.WristRowsDown ? -1 : 0), WristLayout.MinRows, WristLayout.MaxRows);
                if (columns == wristColumns && rows == wristRows) break;
                wristSlots = WristLayout.Resize(WristEditorSlots(), wristColumns, wristRows, columns, rows);
                wristColumns = columns;
                wristRows = rows;
                RebuildWristLayout();
                break;
            }
            case DashboardAction.WristBobbingAll:
                // Global toggles: every mode that has the option gets the opposite of what the wrist button shows.
                idleHoverBobbing = spaceDragBobbing = drag3DBobbing = !WristToggleOn(WristToggle.IdleBobbing);
                hoverTick = 0;
                break;
            case DashboardAction.WristFloorBounceAll:
                floorBounce = spaceDragFloorBounce = !WristToggleOn(WristToggle.FloorBounce);
                break;
            case DashboardAction.WristCeilingBounceAll:
                ceilingBounce = spaceDragCeilingBounce = !WristToggleOn(WristToggle.CeilingBounce);
                if (mode is TeleportMode.SpaceDrag or TeleportMode.ControllerTurn)
                {
                    ceilingPreviewCm = RegularDragSettings ? spaceDragCeilingCm : ceilingCm;
                    ceilingPreviewUntil = ceilingBounce ? Environment.TickCount64 + 5500 : Environment.TickCount64;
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
                break;
            case DashboardAction.WristLayoutCancel:
                if (wristLayoutSnapshot is var (columns0, rows0, slots0))
                {
                    (wristColumns, wristRows, wristSlots) = (columns0, rows0, slots0.ToArray());
                    RebuildWristLayout();
                    saveSettingsAt = Environment.TickCount64 + 250;
                }
                wristLayoutSnapshot = null;
                wristLayoutOpen = false;
                wristDrag = null;
                wristScroll.To(0, 0, false);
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
            case DashboardAction.Normal: SelectMode(TeleportMode.Normal); break;
            case DashboardAction.Circle: SelectMode(TeleportMode.Circle); break;
            case DashboardAction.Sweep: SelectMode(TeleportMode.Sweep); break;
            case DashboardAction.SweepDirection: sweepSettings = sweepSettings.Stacked ? sweepSettings with { Stacked = false, Vertical = false }
                    : sweepSettings.Vertical ? sweepSettings with { Stacked = true, Vertical = false }
                    : sweepSettings with { Vertical = true };
                break;
            case DashboardAction.Fly: SelectMode(TeleportMode.Fly); break;
            case DashboardAction.HoverIntensityDown:
            case DashboardAction.HoverIntensityUp:
                ref int intensity = ref BobbingIntensityForMode;
                intensity = Math.Clamp(intensity + (action == DashboardAction.HoverIntensityUp ? 1 : -1), 1, 20);
                break;
            case DashboardAction.IdleHoverBobbing:
                BobbingForMode = !BobbingForMode;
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
                flySpeed = Math.Clamp(flySpeed + (action == DashboardAction.FlySpeedUp ? .25m : -.25m), .25m, 30m);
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
            case DashboardAction.ControllerTurn: SelectMode(TeleportMode.ControllerTurn); break;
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
            case DashboardAction.PatternTransition when mode == TeleportMode.Normal:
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
            case DashboardAction.IntervalDown or DashboardAction.IntervalUp when mode == TeleportMode.Normal:
                if (turnSettings.SmoothTransition)
                    turnSettings = turnSettings with { TransitionMs = Math.Clamp(turnSettings.TransitionMs +
                        (action == DashboardAction.IntervalUp ? 10 : -10), 10, 60000) };
                break;
            case DashboardAction.IntervalDown: settings = settings with { IntervalMs = Math.Max(10, settings.IntervalMs - 10) }; break;
            case DashboardAction.IntervalUp: settings = settings with { IntervalMs = Math.Min(60000, settings.IntervalMs + 10) }; break;
            case DashboardAction.Order: settings = settings with { Random = !settings.Random }; break;
            case DashboardAction.GravityDown:
            case DashboardAction.GravityUp:
                ref int gravity = ref (mode == TeleportMode.Fly ? ref flightGravity : ref (RegularDragSettings ? ref spaceDragGravity : ref gravity3D));
                bool increase = action == DashboardAction.GravityUp;
                gravity = PercentStep(gravity, increase, 5, -100, 100);
                break;
            case DashboardAction.ShowDragGrids:
                showRegularDragCeiling = RegularDragSettings;
                showDragGrids = !showDragGrids;
                if (!showDragGrids)
                {
                    wallFadeUntil = Environment.TickCount64;
                    ceilingPreviewUntil = wallFadeUntil;
                }
                break;
            case DashboardAction.DragWalls:
                CancelAction();
                placingWalls = !placingWalls && walls.Count < 4;
                walls.Clear();
                wallFadeUntil = Environment.TickCount64;
                ready = status = placingWalls ? "Aim the laser at the floor and press Action to place a wall." : "Walls cleared.";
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
                ceilingPreviewCm = RegularDragSettings ? spaceDragCeilingCm : ceilingCm;
                ceilingPreviewUntil = selectedCeiling ? Environment.TickCount64 + 5500 : Environment.TickCount64;
                break;
            case DashboardAction.CeilingDown:
            case DashboardAction.CeilingUp:
                ref int height = ref (RegularDragSettings ? ref spaceDragCeilingCm : ref ceilingCm);
                height = (int)Math.Clamp((long)height + (action == DashboardAction.CeilingUp ? 10 : -10), 50, int.MaxValue);
                ceilingPreviewCm = height;
                ceilingPreviewUntil = Environment.TickCount64 + 5500;
                break;
            case DashboardAction.TurnStrengthDown: turnStrength = Math.Max(0m, turnStrength - .25m); break;
            case DashboardAction.TurnStrengthUp: turnStrength = Math.Min(int.MaxValue / 4m, turnStrength + .25m); break;
            case DashboardAction.TurnDragDown: turnDragSteps = Math.Max(1, turnDragSteps - 1); break;
            case DashboardAction.TurnDragUp: turnDragSteps = Math.Min(400, turnDragSteps + 1); break;
            case DashboardAction.FloorOffsetDown:
            case DashboardAction.FloorOffsetUp:
                ref int offset = ref (RegularDragSettings ? ref spaceDragFloorOffsetCm : ref floorOffsetCm);
                offset = Math.Clamp(offset + (action == DashboardAction.FloorOffsetUp ? 5 : -5), 0, 300);
                break;
            case DashboardAction.Bounce:
                if (RegularDragSettings) spaceDragFloorBounce = !spaceDragFloorBounce;
                else floorBounce = !floorBounce;
                break;
            case DashboardAction.ResistanceLock:
                resistanceLocked = !resistanceLocked;
                if (resistanceLocked) spinResistance = glideResistance;
                break;
            case DashboardAction.SpinDown: spinResistance = PercentStep(spinResistance, false, 5, 0, 100); if (resistanceLocked) glideResistance = spinResistance; break;
            case DashboardAction.SpinUp: spinResistance = PercentStep(spinResistance, true, 5, 0, 100); if (resistanceLocked) glideResistance = spinResistance; break;
            case DashboardAction.ResistanceDown:
                if (mode == TeleportMode.Fly) flightResistance = PercentStep(flightResistance, false, 5, 0, 100);
                else if (RegularDragSettings) spaceDragResistance = PercentStep(spaceDragResistance, false, 5, 0, 100);
                else { glideResistance = PercentStep(glideResistance, false, 5, 0, 100); if (resistanceLocked) spinResistance = glideResistance; }
                break;
            case DashboardAction.ResistanceUp:
                if (mode == TeleportMode.Fly) flightResistance = PercentStep(flightResistance, true, 5, 0, 100);
                else if (RegularDragSettings) spaceDragResistance = PercentStep(spaceDragResistance, true, 5, 0, 100);
                else { glideResistance = PercentStep(glideResistance, true, 5, 0, 100); if (resistanceLocked) spinResistance = glideResistance; }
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
                vr?.ReleaseTurn();
                lastTurnTick = Environment.TickCount64;
                CancelAction();
                if (normalTeleported) status = ready = NormalLandingStatus();
                break;
        }
        if (settingsFile is not null && before != CurrentSettings)
            saveSettingsAt = Environment.TickCount64 + 250;
    }

    private string PausedStatus() => mode switch
    {
        TeleportMode.Circle => "Circle Teleport paused.",
        TeleportMode.Sweep => "Sweep Teleport paused.",
        TeleportMode.ControllerTurn => "3D Space Drag paused.",
        TeleportMode.SpaceDrag => "Space Drag paused.",
        TeleportMode.Fly => "Flight Mode paused.",
        _ => "Teleport paused."
    };

    private void HandlePointer(DashboardAction action, bool down, bool inVr)
    {
        // The list only scrolls by its scrollbar or the wheel: pressing and dragging an item in it picks that item up instead.
        if (HandleScrollPointer(wristScroll, WristEditorOpen, DashboardAction.WristScroll, Rectangle.Empty, DashboardPanel.WristScrollTrack, WristScrollMax,
                () => DashboardPanel.WristScrollThumb(wristScroll.Pixels, WristItemCount), action, down, inVr) ||
            HandleScrollPointer(pointScroll, PointEditorOpen, DashboardAction.PointScroll, DashboardPanel.PointListBounds, DashboardPanel.PointScrollTrack, PointScrollMax,
                () => DashboardPanel.PointScrollThumb(pointScroll.Pixels, activePattern!.Points.Length), action, down, inVr))
            return;
        if (HandleWristDrag(action, down, inVr)) return;
        if (!down && colorDragChannel >= 0 && colorDragInVr == inVr)
        {
            colorDragChannel = -1;
            return;
        }
        int colorValue = action - DashboardAction.CenterColorChannel;
        if ((uint)colorValue < DashboardPanel.ColorChannelCount * DashboardPanel.ColorChannelValues)
        {
            if (down)
            {
                colorDragChannel = colorValue / DashboardPanel.ColorChannelValues;
                colorDragInVr = inVr;
            }
            HandleAction(action);
            return;
        }
        bool step = IsStepAction(action);
        if (down)
        {
            if (!step) return;
            repeatedStep = action;
            repeatingInVr = inVr;
            repeatAt = Environment.TickCount64 + 300;
            HandleAction(action);
            return;
        }
        if (repeatedStep != DashboardAction.None && repeatingInVr == inVr)
        {
            repeatedStep = DashboardAction.None;
            return;
        }
        if (step) return;
        int cell = action - DashboardAction.PointCell;
        if (cell >= 0 && cell < DashboardPanel.MaxPoints * DashboardPanel.PointColumns)
        {
            BeginPointInput(cell, inVr);
            return;
        }
        if (inVr && action == DashboardAction.Bindings) desktopBindingsNoticeUntil = Environment.TickCount64 + 8000;
        HandleAction(action);
        if (inVr && action == DashboardAction.EditName && vr is not null && vr.ShowNameKeyboard(EditingName) != 0)
        {
            naming = false;
            ready = status = "SteamVR keyboard could not open. Select the name to retry.";
            RefreshPanel();
        }
    }

    /// <summary>
    /// Every +/- stepper: holding it repeats (fast advance, see <see cref="RepeatStep"/>). The self-test checks this against every
    /// <see cref="DashboardAction"/> named ...Up or ...Down, so a new stepper cannot be left out.
    /// </summary>
    internal static bool IsStepAction(DashboardAction action) => action is
        DashboardAction.RadiusDown or DashboardAction.RadiusUp or
        DashboardAction.PointsDown or DashboardAction.PointsUp or DashboardAction.IntervalDown or DashboardAction.IntervalUp or
        DashboardAction.FlyPitchDown or DashboardAction.FlyPitchUp or DashboardAction.FlyYawDown or DashboardAction.FlyYawUp or
        DashboardAction.FlyTopSpeedDown or DashboardAction.FlyTopSpeedUp or DashboardAction.FlyAccelerationDown or DashboardAction.FlyAccelerationUp or DashboardAction.FlySmoothingDown or DashboardAction.FlySmoothingUp or
        DashboardAction.FlySpeedDown or DashboardAction.FlySpeedUp or DashboardAction.MultiplierDown or DashboardAction.MultiplierUp or DashboardAction.TurnDown or DashboardAction.TurnUp or
        DashboardAction.StrengthDown or DashboardAction.StrengthUp or
        DashboardAction.CustomIntervalDown or DashboardAction.CustomIntervalUp or DashboardAction.SweepPointsDown or DashboardAction.SweepPointsUp or DashboardAction.RowDistanceDown or DashboardAction.RowDistanceUp or
        DashboardAction.GravityDown or DashboardAction.GravityUp or DashboardAction.ResistanceDown or DashboardAction.ResistanceUp or
        DashboardAction.BrakeStrengthDown or DashboardAction.BrakeStrengthUp or
        DashboardAction.SpinDown or DashboardAction.SpinUp or DashboardAction.TurnDragDown or DashboardAction.TurnDragUp or
        DashboardAction.TurnStrengthDown or DashboardAction.TurnStrengthUp or DashboardAction.FloorOffsetDown or DashboardAction.FloorOffsetUp or
        DashboardAction.CeilingDown or DashboardAction.CeilingUp or DashboardAction.WristSizeDown or DashboardAction.WristSizeUp or
        DashboardAction.WristTransparencyDown or DashboardAction.WristTransparencyUp or DashboardAction.WristHideAngleDown or DashboardAction.WristHideAngleUp or
        DashboardAction.WristPointedDown or DashboardAction.WristPointedUp or
        DashboardAction.FlightLineDown or DashboardAction.FlightLineUp or
        DashboardAction.HoverIntensityDown or DashboardAction.HoverIntensityUp or DashboardAction.BoostSpeedDown or DashboardAction.BoostSpeedUp or
        DashboardAction.WristColumnsDown or DashboardAction.WristColumnsUp or DashboardAction.WristRowsDown or DashboardAction.WristRowsUp or
        DashboardAction.AustralianCeilingDown or DashboardAction.AustralianCeilingUp or DashboardAction.AustralianGravityDown or DashboardAction.AustralianGravityUp or
        DashboardAction.AustralianFlipDown or DashboardAction.AustralianFlipUp or DashboardAction.AustralianDelayDown or DashboardAction.AustralianDelayUp;

    /// <summary>Whether holding this stepper may keep repeating in the current page and mode (the press itself always acts once).</summary>
    private bool RepeatAllowed(DashboardAction action) => action switch
    {
        DashboardAction.WristSizeDown or DashboardAction.WristSizeUp or DashboardAction.WristTransparencyDown or DashboardAction.WristTransparencyUp or
            DashboardAction.WristHideAngleDown or DashboardAction.WristHideAngleUp or DashboardAction.WristPointedDown or DashboardAction.WristPointedUp =>
            settingsOpen && wristSettingsOpen && !wristLayoutOpen && wristMenuHand != WristMenuHand.Off,
        DashboardAction.WristColumnsDown or DashboardAction.WristColumnsUp or DashboardAction.WristRowsDown or DashboardAction.WristRowsUp => WristEditorOpen,
        DashboardAction.FlightLineDown or DashboardAction.FlightLineUp => settingsOpen && !wristSettingsOpen && !experimentalOpen && !debugPageOpen && !centerColorPickerOpen,
        DashboardAction.AustralianCeilingDown or DashboardAction.AustralianCeilingUp or DashboardAction.AustralianGravityDown or DashboardAction.AustralianGravityUp or
            DashboardAction.AustralianFlipDown or DashboardAction.AustralianFlipUp or DashboardAction.AustralianDelayDown or DashboardAction.AustralianDelayUp => experimentalOpen,
        _ when settingsOpen => false,
        DashboardAction.BrakeStrengthDown or DashboardAction.BrakeStrengthUp => mode is TeleportMode.SpaceDrag or TeleportMode.ControllerTurn,
        DashboardAction.MultiplierDown or DashboardAction.MultiplierUp => mode == TeleportMode.SpaceDrag,
        DashboardAction.StrengthDown or DashboardAction.StrengthUp => RegularDragSettings,
        DashboardAction.FlyPitchDown or DashboardAction.FlyPitchUp or DashboardAction.FlyYawDown or DashboardAction.FlyYawUp =>
            mode == TeleportMode.Fly && flyDirection != DragPivot.Headset,
        DashboardAction.FlySpeedDown or DashboardAction.FlySpeedUp or DashboardAction.FlyTopSpeedDown or DashboardAction.FlyTopSpeedUp or
            DashboardAction.FlyAccelerationDown or DashboardAction.FlyAccelerationUp or DashboardAction.FlySmoothingDown or DashboardAction.FlySmoothingUp => mode == TeleportMode.Fly,
        DashboardAction.BoostSpeedDown or DashboardAction.BoostSpeedUp => mode == TeleportMode.Fly,
        DashboardAction.HoverIntensityDown or DashboardAction.HoverIntensityUp => IsDragMode && BobbingForMode,
        DashboardAction.IntervalDown or DashboardAction.IntervalUp when mode == TeleportMode.Normal =>
            turnSettings.SmoothTransition,
        DashboardAction.TurnDown or DashboardAction.TurnUp => mode == TeleportMode.Normal && turnSettings.Enabled,
        DashboardAction.CustomIntervalDown or DashboardAction.CustomIntervalUp => mode == TeleportMode.Custom,
        DashboardAction.GravityDown or DashboardAction.GravityUp or DashboardAction.ResistanceDown or DashboardAction.ResistanceUp or
            DashboardAction.FloorOffsetDown or DashboardAction.FloorOffsetUp or DashboardAction.CeilingDown or DashboardAction.CeilingUp => IsDragMode,
        DashboardAction.SpinDown or DashboardAction.SpinUp or DashboardAction.TurnDragDown or DashboardAction.TurnDragUp => mode == TeleportMode.ControllerTurn,
        DashboardAction.TurnStrengthDown or DashboardAction.TurnStrengthUp => mode == TeleportMode.ControllerTurn,
        _ => mode is TeleportMode.Circle or TeleportMode.Sweep
    };

    private void RepeatStep()
    {
        if (repeatedStep == DashboardAction.None) return;
        bool validMode = RepeatAllowed(repeatedStep);
        if (!validMode || (repeatingInVr && (!dashboardAvailable || vr?.DashboardActive != true)))
        {
            repeatedStep = DashboardAction.None;
            return;
        }
        long now = Environment.TickCount64;
        if (now < repeatAt) return;
        HandleAction(repeatedStep);
        repeatAt = now + (repeatedStep switch
        {
            DashboardAction.GravityDown or DashboardAction.GravityUp or DashboardAction.AustralianGravityDown or DashboardAction.AustralianGravityUp or
            DashboardAction.ResistanceDown or DashboardAction.ResistanceUp or
            DashboardAction.SpinDown or DashboardAction.SpinUp or
            DashboardAction.BrakeStrengthDown or DashboardAction.BrakeStrengthUp or
            DashboardAction.FlySmoothingDown or DashboardAction.FlySmoothingUp => 45,
            _ => 90
        });
    }
}
