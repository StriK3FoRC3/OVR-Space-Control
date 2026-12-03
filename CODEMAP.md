# OVR Space Control - code map

C# WinForms app (.NET 10) + native SteamVR driver (C++). All app code is in `src/`. `MainWindow`, `Program`, `DashboardPanel` and `OpenVr` are `partial` classes split by topic. Line 1 of every file says what it holds.

## Working on the code
- New code goes in the matching topic file. If a file grows past ~500 lines, start a new partial `<Class>.<Topic>.cs` in the same folder and add it to this map.
- New self-test checks go in the matching topic file `src/SelfTests/Program.SelfTests.<Topic>.cs`; `Test()` only calls the topic methods in order.
- `HandleAction` in `src/MainWindow/MainWindow.Actions.cs` holds all button actions: search for the `case DashboardAction.<Name>` line.
- Build: `dotnet build -c Release -p:SkipNativeDriver=true` (without the flag it also builds the C++ driver via CMake).
- Verify: `"bin/Release/net10.0-windows7.0/OVR Space Control.exe" --self-test <out.txt>` -> exit 0, file says "checks passed". UI images: `--preview-ui <folder>`.

## src/App
- `Program.cs` - Main, `--probe` diagnostic, RunDiagnostic.
- `AppSettings.cs` - AppSettings, WristMenuSettings, SettingsFile (JSON load/save).
- `DebugLog.cs` - DebugLog and LogExport (log files, scrubbing).
- `InfoPages.cs` - the Info page (opened by the logo): the built-in topic texts (Topics), first-start check.
- `AppClock.cs` - AppClock.Ms: 1 ms clock on the Environment.TickCount64 epoch (use it instead of TickCount64; the native driver stamps stay on Environment.TickCount).

## src/MainWindow (app window, tray, per-frame logic)
- `MainWindow.cs` - fields, constructor, OnHandleCreated, SavePanelPreview.
- `MainWindow.State.cs` - tray, State, CurrentSettings, SaveSettings, desktop hover.
- `MainWindow.Tick.cs` - Tick, UpdateInput, ReadTurnControls (driver stick lock or SteamVR capture fallback).
- `MainWindow.FrameSync.cs` - frame pump: background thread reads the headset frame counter and posts one Tick per frame (coalesced); WinForms timer is the fallback (TimerTick).
- `MainWindow.Actions.cs` - SelectMode, ApplyMode, HandleAction (all button actions), ResizeWristGrid.
- `MainWindow.Pointer.cs` - PausedStatus, PointerPress, CountValueTap, HandlePointer.
- `MainWindow.Steppers.cs` - stepper repeat and triple-press reset (ResetStepper, RepeatStep, RepeatIntervalMs).
- `MainWindow.TestHooks.cs` - self-test hooks.
- `MainWindow.Drag.cs` - Space Drag / 3D drag, wall placing (UpdatePlacing), momentum, gravity and bounce (wall frame on a wall), controller turn.
- `MainWindow.Flight.cs` - flight (UpdateFly); driver integrates motion (SetFlight), old drivers fall back to space.Drag.
- `MainWindow.Teleport.cs` - pattern list/editor, custom recording, Normal-mode turn, circle/sweep/custom advance.
- `MainWindow.Wrist.cs` - wrist menu update (press bob), wrist toggles, scrolling, wrist editor drag.
- `MainWindow.Australian.cs` - Australian mode, shared fall to the real floor after a gimmick turns off (StepFloorReturn), WriteFlip, stick invert.
- `MainWindow.Spiderman.cs` - Spiderman glue: UpdateSpiderman, arming gravity, Next wall, start/stop, user frame on a wall, wall walk, test hooks.
- `MainWindow.DirectWalk.cs` - Direct Walk gimmick: on/off, stick walk and turn of the play space on the normal floor, Action ignored.
- `MainWindow.DriverLevel.cs` - when a gimmick turns on: turns the driver's 3D drag tilt upright, folds it and the lift into the play space, clears the driver (DriverLevelling gates the gimmick start).
- `MainWindow.Lifecycle.cs` - driver registration, SteamVR connect/disconnect, panel refresh/upload, dispose.
- `Gimmicks.cs` - gimmick registry (Gimmicks.All: wrist key, label, page, on/off hooks; Gimmicks.Pages adds the non-exclusive Idle Bobbing page) and the override layer (IsGimmickOn, *Now values, SetGimmick).
- `DebugReport.cs` - debug report / log export.

## src/UI (drawing and layout)
- `PanelTypes.cs` - TeleportMode, DashboardAction, DragPivot, CircleControls, SweepControls, PanelState, WristDragState and other small records.
- `InterfaceStyle.cs` - InterfaceStyle (colors, fonts), TrayMenuRenderer.
- `DashboardPanel.cs` - size, layout rectangles (settings, gimmick, info, wrist, color picker, modes), button lists, bitmaps, Frame.
- `DashboardPanel.Render.cs` - Render, PivotHint, SpeedText, wall/grid button texts.
- `DashboardPanel.Pages.cs` - tabs, DrawWristSettings, DrawInfoPage, gimmick pages, DrawDebugPage, DrawWristLayoutEditor, wrist steppers, pixel copy helpers.
- `DashboardPanel.CustomEditor.cs` - point table, DrawCustomEditor, DrawTurnSettings, DrawBindingLabels, DrawPatternSettings.
- `DashboardPanel.InfoScroll.cs` - Info page scrolling: InfoScrollMax (measured, cached per topic), scroll bar track and thumb.
- `DashboardPanel.Controls.cs` - color picker, Button, DrawButtonFace, Text, SavePreview, Dispose.
- `DashboardPanel.HitTesting.cs` - HitTest and the per-page Hit* methods, StepperValueAt.
- `SmoothScroll.cs` - SmoothScroll.
- `WristMenu.cs` - WristMenu, WristLayout, WristEntry, WristToggle.
- `WristPressBob.cs` - WristPressBob: damped spring; only the clicked button bobs (WristButtonBob: dip and squeeze).
- `DashboardTexture.cs` - uploads the panel image to the SteamVR overlay.

## src/Core (logic without OpenVR)
- `PlaySpace.cs` - Matrix34, DragWall, SpaceFlip, AustralianFlipper, CalibrationSnapshot, DragControls, TurnControls, FlightSteering, AimPreview, PlaySpace, AimGesture.
- `Spiderman.cs` - SpidermanFlipper (on/off, Next wall, touch switch, gravity delay, Compose), facing wall, yaw between walls, UserFrame, Walk.
- `StickLock.cs` - StickLock: when the turn set's stick block is captured, re-applied after the dashboard, or held back while a stick is deflected (fallback); whether the driver's own stick lock is used.
- `FrameSync.cs` - FrameSync (new frame, fallback timer decision) and FramePostGate (one posted tick at a time); pure, no OpenVR or WinForms.
- `CirclePattern.cs` - CircleSettings, FloorPattern, guides.
- `CustomPatterns.cs` - SavedPattern, PatternLibrary, CustomPlayback, CustomEditorState.

## src/OpenVR (native interop)
- `OpenVr.cs` - fields, constructor, init, auto-launch, RegisterInput, markers, laser, Dispose, P/Invoke and structs.
- `OpenVr.Input.cs` - ReadControls, UpdateActionSets, binding labels, ReadDigitalAction.
- `OpenVr.Poses.cs` - head, device and tracker poses, DescribeDevices.
- `OpenVr.FrameSync.cs` - TryReadFrameCounter (IVRSystem slot 6, thread-safe, lock shared with Dispose).
- `OpenVr.Calibration.cs` - ReadCalibration, CommitCalibration, play-space preview.
- `OpenVr.Walls.cs` - ShowWalls, center marker, floor, ceiling, gimmick surface, edge-faded grid images (WallGridPixels for walls; FlatGridPixels for floor, ceiling, gimmick surface).
- `OpenVr.AimPreview.cs` - custom guide, Preview, direction lines, SetAimPose/Tint.
- `OpenVr.Wrist.cs` - wrist menu overlay, cursor, highlight, outlines, pressed-button sprite (own overlay), opacity, HideWristMenu.
- `OpenVr.Dashboard.cs` - QuitRequested, dashboard overlay, name keyboard, TryReadDashboardPointer.
- `OpenVrTypes.cs` - DigitalAction, TrackedPose.
- `RotationDriver.cs` - driver install/registration and pose channel incl. flight block and stick lock block (SetStickBlock, TryReadStick) (RotationDriver, DriverDiagnostics).

## src/SelfTests (built into the app: `--self-test`, `--preview-ui`)
- `Program.SelfTests.cs` - Test entry (calls the topic methods in order), Check helper, SelfTestContext (state shared between topics).
- `Program.SelfTests.Targeting.cs` - TestTargeting (aim, boundary shift, recovery, aim gesture), TestPanelHits.
- `Program.SelfTests.PanelPages.cs` - TestDashboardText, TestSpaceDragLayout, TestFlightSteering, TestCustomAndSettingsPages.
- `Program.SelfTests.PlaySpace.cs` - TestPlaySpace (jumps, reset, circle/sweep, turns, custom playback), then calls SettingsChecks and UiChecks.
- `Program.SelfTests.WristLayout.cs` - TestWristGeometry, TestWristLayoutEditor.
- `Program.SelfTests.Settings.cs` - pattern library, settings migration, debug logging.
- `Program.SelfTests.Ui.cs` - main window UI (settings, point editor, stepper repeat, Gimmicks tab, stepper reset).
- `Program.SelfTests.Wrist.cs` - wrist menu editor, layout, wide buttons, toggles.
- `Program.SelfTests.WristPressBob.cs` - wrist press bob: spring curve, pressed button move, panel without it, button sprite, click wiring.
- `Program.SelfTests.WristTenByTen.cs` - biggest wrist grid (10 x 10): limits, 2048 px upload size, hits, editor picture, overlay index ranges, old-file migration.
- `Program.SelfTests.Australian.cs` - Australian mode, stick invert, flipped space.
- `Program.SelfTests.Spiderman.cs` - Spiderman: facing wall, turn math, landing, live standing height (sitting), wall switches, touch, off from the floor keeps the view (fold), hand-over, page, settings, wrist items.
- `Program.SelfTests.SpidermanDrag.cs` - optional walls, placing, keep-active drag, turning about the wall normal, Show boundaries, wall walk, manifest.
- `Program.SelfTests.SpidermanCeiling.cs` - Spiderman ceiling: touches, roll, Next from it, low/changed height, height setting, grid choice, fall to the floor after off.
- `Program.SelfTests.IdleBobbing.cs` - Idle Bobbing: migration, global switch with gimmicks, its Gimmicks page, wrist toggle, bobbing time.
- `Program.SelfTests.SpidermanPlacing.cs` - placing walls while Spiderman is on: buttons, refusals, wall math under the flip, paused touches/Next, re-arm, off while placing.
- `Program.SelfTests.DirectWalk.cs` - Direct Walk: defaults, steppers, saved settings, page hits, registry/wrist catalog, walk and turn math, Action ignored.
- `Program.SelfTests.SharedSettings.cs` - the one shared ceiling height (steppers, Spiderman Off, migration) and the one shared, saved wall list.
- `Program.SelfTests.WallRemoval.cs` - removing walls while a gimmick is on: Spiderman LeaveWalls turn, 0-wall touches/Next, wrist toggle, Australian.
- `Program.SelfTests.StickBlock.cs` - driver stick lock block: detection, SetStickBlock, TryReadStick seqlock, clearing, StickLock driver helpers.
- `Program.SelfTests.StickLock.cs` - StickLock decisions: dead zone, gated capture, first start, re-apply, Lock sticks off.
- `Program.SelfTests.InfoScroll.cs` - Info page scrolling: range, thumb, bar hits, no overflow.
- `Program.SelfTests.FloorOffset.cs` - Auto Floor offset: settings migration/round trip, stepper (Auto below 0 cm), bounce math (feet vs head), driver bounce floor.
- `Program.SelfTests.DriverLevel.cs` - driver level: upright part and offset, level target, emulated run and fold, NeedsLevel, no stuck state.
- `Program.SelfTests.FrameSync.cs` - AppClock (monotonic, 1 ms, TickCount64 epoch), FrameSync decisions, post gate.
- `Program.SelfTests.Flight.cs` - driver flight block, old-driver fallback, driver motion matches space.Drag.
- `Program.SelfTests.GridFade.cs` - edge-faded grid images (walls; flat grids for floor, ceiling, gimmick surface): plain source image unchanged, fade at the right edges, wall bottom solid, only alpha changes, built once.
- `Program.Previews.cs` - `--preview-ui`: renders panel states to PNG.

## Outside src
- `NativeDriver/` - C++ SteamVR driver (`Driver.cpp`, `PoseTests.cpp`, vendor libs). Changing it needs a SteamVR restart.
- `SteamVR/` - driver manifest, bindings, icon (copied to output).
- `OVRSpaceControl.csproj` - project file.
