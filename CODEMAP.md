# CODEMAP

One line per source file. `MainWindow` and `Program` are `partial` classes split by topic.

## Entry and self-tests
- `Program.cs` - Main, `--probe` diagnostic, RunDiagnostic.
- `Program.Previews.cs` - `--preview-ui`: renders panel states to PNG files.
- `Program.SelfTests.cs` - `--self-test` entry (Test), Check helper, targeting / boundary / shared controls / Space Drag checks.
- `Program.SelfTests.Settings.cs` - pattern library, settings migration, debug logging checks.
- `Program.SelfTests.Ui.cs` - main window UI checks (settings, point editor, stepper repeat, Experimental page).
- `Program.SelfTests.Wrist.cs` - wrist menu editor, layout, wide buttons, toggles checks.
- `Program.SelfTests.Australian.cs` - Australian mode, stick invert, flipped-space checks.

## MainWindow (the app window, tray, per-frame logic)
- `MainWindow.cs` - fields, constructor, tray, State/CurrentSettings/SaveSettings, desktop hover, Tick.
- `MainWindow.Actions.cs` - test hooks, SelectMode/ApplyMode, HandleAction (all button actions), HandlePointer, stepper repeat.
- `MainWindow.Drag.cs` - Space Drag / 3D drag, wall placement, momentum, gravity, bounce, controller turn.
- `MainWindow.Flight.cs` - flight (UpdateFly).
- `MainWindow.Teleport.cs` - pattern list/editor, custom recording, Normal-mode turn, circle/sweep/custom advance.
- `MainWindow.Wrist.cs` - wrist menu update, wrist toggles, scrolling, wrist editor drag.
- `MainWindow.Australian.cs` - Australian mode, flip return, stick invert.
- `MainWindow.Lifecycle.cs` - driver registration, SteamVR connect/disconnect, panel refresh/upload, dispose.
- `DebugReport.cs` - MainWindow part: debug report / log export.

## Other files
- `AppSettings.cs` - AppSettings, WristMenuSettings, SettingsFile (JSON load/save).
- `CirclePattern.cs` - circle/sweep patterns: CircleSettings, FloorPattern, guides.
- `CustomPatterns.cs` - SavedPattern, PatternLibrary, CustomPlayback, CustomEditorState.
- `DashboardTexture.cs` - uploads the panel image to the SteamVR overlay.
- `DebugLog.cs` - DebugLog and LogExport (log files, scrubbing).
- `InterfaceStyle.cs` - all UI drawing/layout: DashboardPanel, PanelState, DashboardAction, TeleportMode, styles, SmoothScroll.
- `OpenVr.cs` - OpenVR native interop: poses, input actions, overlays, calibration.
- `PlaySpace.cs` - math and play-space logic: Matrix34, CalibrationSnapshot, PlaySpace, DragControls, TurnControls, FlightSteering, SpaceFlip, AimGesture.
- `RotationDriver.cs` - SteamVR driver install/registration and pose channel (RotationDriver, DriverDiagnostics).
- `WristMenu.cs` - wrist menu: WristMenu, WristLayout, WristEntry, WristToggle.
- `OVRSpaceControl.csproj` - project file; build with `dotnet build -c Release -p:SkipNativeDriver=true`.
