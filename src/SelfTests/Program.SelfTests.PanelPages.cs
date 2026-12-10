// Program: self-test dashboard text fit, Space Drag layout, flight steering maths and custom/settings/debug page checks.
using System.Numerics;
using System.Runtime.InteropServices;

internal static partial class Program
{
    private static void TestDashboardText(SelfTestContext ctx)
    {
        var panel = ctx.Panel;
        {
            static (int R, int G) HoverColor(PanelState state)
            {
                using var settingsPanel = new DashboardPanel();
                settingsPanel.Render(state);
                var target = DashboardPanel.SettingsRows(state).First(row => row.Label is "Uninstall driver" or "Install driver").Tile;
                var centre = Centre(target);
                byte[] pixels = settingsPanel.CopyBgra(new DashboardPointerFrame(centre, target, 220));
                int i = 4 * (target.Y + 6) * DashboardPanel.Width + 4 * (target.X + 20);
                return (pixels[i + 2], pixels[i + 1]);
            }
            var uninstall = HoverColor(panel with { SettingsOpen = true, DriverRegistered = true });
            var install = HoverColor(panel with { SettingsOpen = true, DriverRegistered = false });
            Check(uninstall.R > uninstall.G + 60 && Math.Abs(install.R - install.G) < 20,
                $"Hovering Uninstall driver is red; hovering Install driver is not (uninstall {uninstall}, install {install})");
        }
        {
            // Every page and the longest label variants: fixed-size text must never be cut off.
            // Widest realistic cells: three-decimal negatives and a yaw of almost -180°.
            var states = AllPanelStates(panel);
            DashboardPanel.TextOverflows.Clear();
            using (var layoutPanel = new DashboardPanel())
                foreach (var state in states) layoutPanel.Render(state);
            Check(DashboardPanel.TextOverflows.Count == 0,
                "Buttons, values and labels all fit at the shared text size: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(8)));

            // Repeated renders of the same overflowing text must not grow the overflow list or the GDI+ cache.
            DashboardPanel.TextOverflows.Clear();
            var overflowing = panel with { Status = new string('W', 400) };
            using (var repeatPanel = new DashboardPanel())
            {
                repeatPanel.Render(overflowing);
                int firstCount = DashboardPanel.TextOverflows.Count, firstCache = DashboardPanel.TextCacheCount;
                for (int i = 0; i < 50; i++) repeatPanel.Render(overflowing);
                Check(firstCount > 0 && DashboardPanel.TextOverflows.Count == firstCount && DashboardPanel.TextOverflows.Distinct().Count() == firstCount && DashboardPanel.TextCacheCount == firstCache,
                    $"Rendering the same overflowing text 50 more times adds no overflow entries ({firstCount}) and no new cached fonts ({firstCache}).");
            }
            DashboardPanel.TextOverflows.Clear();

            // Shared dashboard texture: a normal upload returns a texture handle (skipped when the machine has no D3D11 device).
            using var texture = DashboardTexture.TryCreate(-1, 16, 16);
            if (texture is not null)
            {
                byte[] bgra = new byte[16 * 16 * 4];
                nint first = texture.Upload(bgra), second = texture.Upload(bgra);
                Check(first != 0 && second != 0 && first != second, "The dashboard texture uploads into alternating textures.");
            }
        }
    }

    private static void TestSpaceDragLayout(SelfTestContext ctx)
    {
        var panel = ctx.Panel;
        var spaceDragLayout = panel with { Mode = TeleportMode.SpaceDrag };
        var turnLayout = panel with { Mode = TeleportMode.ControllerTurn };
        DashboardAction[] bobbingActions = [DashboardAction.IdleHoverBobbing, DashboardAction.HoverIntensityDown, DashboardAction.HoverIntensityUp, DashboardAction.BobbingTimeDown, DashboardAction.BobbingTimeUp];
        Check(ClickCentreGives(spaceDragLayout, DashboardAction.GravityDown) && ClickCentreGives(spaceDragLayout, DashboardAction.DragRotate) &&
            ClickCentreGives(turnLayout, DashboardAction.GravityDown) &&
            DashboardPanel.HitTest(new Point(436, 630), spaceDragLayout) == DashboardAction.None &&
            !bobbingActions.Any(a => HasTarget(spaceDragLayout, a) || HasTarget(spaceDragLayout with { IdleHoverBobbing = true }, a) || HasTarget(turnLayout with { IdleHoverBobbing = true }, a)),
            "Space Drag gravity and rotation controls match their displayed positions");
        Check(MainWindow.PercentStep(0, true, 10, 0, 100) == 1 && MainWindow.PercentStep(9, true, 10, 0, 100) == 10 && MainWindow.PercentStep(10, true, 5, 0, 100) == 15 &&
            MainWindow.PercentStep(15, false, 5, 0, 100) == 10 && MainWindow.PercentStep(10, false, 10, 0, 100) == 9 && MainWindow.PercentStep(12, false, 5, 0, 100) == 10 &&
            MainWindow.PercentStep(-10, false, 5, -100, 100) == -15 && MainWindow.PercentStep(-15, true, 5, -100, 100) == -10 && MainWindow.PercentStep(-10, true, 10, -100, 100) == -9 && MainWindow.PercentStep(0, false, 5, 0, 100) == 0,
            "Percentage steppers use 1% steps within the first 10%");

        // Resistance steppers: 1% to 10, 5% to 90, 1% to 100.
        var expectedUp = Enumerable.Range(0, 10).Concat(Enumerable.Range(2, 17).Select(i => i * 5)).Concat(Enumerable.Range(91, 10)).ToList();
        var expectedDown = Enumerable.Reverse(expectedUp).ToList();
        var walkUp = new List<int> { 0 };
        while (MainWindow.ResistanceStep(walkUp[^1], true) != walkUp[^1]) walkUp.Add(MainWindow.ResistanceStep(walkUp[^1], true));
        var walkDown = new List<int> { 100 };
        while (MainWindow.ResistanceStep(walkDown[^1], false) != walkDown[^1]) walkDown.Add(MainWindow.ResistanceStep(walkDown[^1], false));
        Check(walkUp.SequenceEqual(expectedUp) && walkDown.SequenceEqual(expectedDown) && expectedUp.Count == 37 &&
            MainWindow.ResistanceStep(85, true) == 90 && MainWindow.ResistanceStep(90, true) == 91 && MainWindow.ResistanceStep(99, true) == 100 && MainWindow.ResistanceStep(100, true) == 100 &&
            MainWindow.ResistanceStep(100, false) == 99 && MainWindow.ResistanceStep(91, false) == 90 && MainWindow.ResistanceStep(90, false) == 85 &&
            MainWindow.ResistanceStep(0, false) == 0 && MainWindow.ResistanceStep(12, true) == MainWindow.PercentStep(12, true, 5, 0, 100) && MainWindow.ResistanceStep(62, false) == MainWindow.PercentStep(62, false, 5, 0, 100),
            "Resistance step table: 0 to 10 by 1, 10 to 90 by 5, 90 to 100 by 1 (up and down, both ends stop)");
        {
            using var window = new MainWindow(connectOnShow: false);
            List<int> Walk(DashboardAction action, Func<PanelState, int> read)
            {
                for (int i = 0; i < 120; i++) window.Act(action == DashboardAction.ResistanceUp ? DashboardAction.ResistanceDown : DashboardAction.SpinDown);
                var seen = new List<int> { read(window.PanelStateNow) };
                for (int i = 0; i < 120; i++) { window.Act(action); seen.Add(read(window.PanelStateNow)); }
                return seen.Distinct().ToList();
            }
            window.SelectMode(TeleportMode.SpaceDrag);
            var spaceDrag = Walk(DashboardAction.ResistanceUp, s => s.Resistance);
            window.SelectMode(TeleportMode.ControllerTurn);
            window.Act(DashboardAction.ResistanceLock);
            bool unlocked = !window.PanelStateNow.ResistanceLocked;
            var glide = Walk(DashboardAction.ResistanceUp, s => s.Resistance);
            window.SelectMode(TeleportMode.Fly);
            var flight = Walk(DashboardAction.ResistanceUp, s => s.Resistance);
            window.SelectMode(TeleportMode.ControllerTurn);
            var spin = Walk(DashboardAction.SpinUp, s => s.SpinResistance);
            window.Act(DashboardAction.ResistanceLock);
            bool locked = window.PanelStateNow.ResistanceLocked;
            for (int i = 0; i < 120; i++) window.Act(DashboardAction.ResistanceDown);
            var linked = new List<int>();
            for (int i = 0; i < 120; i++) { window.Act(DashboardAction.ResistanceUp); linked.Add(window.PanelStateNow.SpinResistance); }
            bool linkedSame = window.PanelStateNow.SpinResistance == window.PanelStateNow.Resistance && linked.Distinct().SequenceEqual(expectedUp.Skip(1));
            Check(spaceDrag.SequenceEqual(expectedUp) && glide.SequenceEqual(expectedUp) && flight.SequenceEqual(expectedUp) && spin.SequenceEqual(expectedUp) && unlocked && locked && linkedSame,
                $"Movement resistance (Space Drag, 3D Space Drag, Flight) and Rotation resistance step 1% / 5% / 1% through the window; the padlock keeps them equal (sd {spaceDrag.Count}, 3d {glide.Count}, fl {flight.Count}, spin {spin.Count}, linked {linkedSame})");
            window.SelectMode(TeleportMode.ControllerTurn);
            for (int i = 0; i < 120; i++) window.Act(DashboardAction.BrakeStrengthUp);
            int before = window.PanelStateNow.BrakeStrength;
            window.Act(DashboardAction.BrakeStrengthDown);
            Check(before == 100 && window.PanelStateNow.BrakeStrength == 95, "Air brake strength still steps by 5 between 90 and 100");
        }
        Check(FlightSteering.HoverOffset(0, 4) == 0 && Math.Abs(FlightSteering.HoverOffset(2, 4) - .04f) < .0001f &&
            Math.Abs(FlightSteering.HoverOffset(2, 12) - .12f) < .0001f && Math.Abs(FlightSteering.HoverOffset(4, 12)) < .0001f, "Hover bobbing returns to its starting altitude without drift");
    }

    private static void TestFlightSteering(SelfTestContext ctx)
    {
        var forward = -Vector3.UnitZ;
        Check(Vector3.Distance(FlightSteering.ControllerDirection(Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, default), 90, 45), Vector3.UnitY) < .001f &&
            Vector3.Distance(FlightSteering.ControllerDirection(Matrix34.FromBasis(Vector3.UnitZ, Vector3.UnitY, -Vector3.UnitX, default), 0, -90), -Vector3.UnitZ) < .001f,
            "Flight offsets use controller-local pitch and yaw axes");
        Check(FlightSteering.AdjustTopSpeed(2, 2, false) == 0 && FlightSteering.AdjustTopSpeed(0, 2, true) == 2,
            "Top speed can be disabled and enabled with the same control");
        // 2D flight turns like 3D Flight: the controller's yaw from its starting orientation sets a turn rate.
        static Matrix34 Tilted(Quaternion q) => Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, q),
            Vector3.Transform(Vector3.UnitY, q), Vector3.Transform(Vector3.UnitZ, q), default);
        static float TurnFor(Quaternion start, Quaternion now) =>
            FlightSteering.TurnRate(FlightSteering.Orientation(Tilted(start)), FlightSteering.Orientation(Tilted(now)));
        var level = Quaternion.Identity;
        float fullTilt = MathF.PI / 4 + .045f;
        float leftRate = TurnFor(level, Quaternion.CreateFromAxisAngle(Vector3.UnitY, fullTilt));
        float rightRate = TurnFor(level, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -fullTilt));
        var tiltedStart = Quaternion.CreateFromYawPitchRoll(.7f, .3f, -.2f);
        Check(FlightSteering.TiltRate(0) == 0 && FlightSteering.TiltRate(.045f) == 0 && Math.Abs(FlightSteering.TiltRate(.545f) - 1) < .0001f &&
            FlightSteering.TiltRate(3) == 2.4f && Math.Abs(leftRate - MathF.PI / 2) < .001f && rightRate == -leftRate &&
            TurnFor(level, Quaternion.CreateFromAxisAngle(Vector3.UnitX, .5f)) == 0 && TurnFor(level, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .8f)) == 0 &&
            TurnFor(level, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .04f)) == 0 && TurnFor(tiltedStart, tiltedStart) == 0,
            "Turn rate follows the 3D Flight curve: dead zone, yaw turns left and right, pitch, roll and the starting angle do nothing");
        var flightOrigin = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, default);
        var plane = new CalibrationSnapshot(flightOrigin, []);
        Vector3 firstLeg = plane.Origin.Unrotate(forward);
        for (int tick = 0; tick < 50; tick++)
            plane = plane.TurnAroundHead(Vector3.Zero, leftRate * .02f);
        Check(leftRate > 0 && Vector3.Distance(firstLeg, forward) < .001f &&
            Vector3.Distance(plane.Origin.Unrotate(forward), -Vector3.UnitX) < .001f,
            "Holding a left tilt continues to turn the flight path");
        Check(FlightSteering.AdjustBoostSpeed(10, true) == 11 && FlightSteering.AdjustBoostSpeed(9.5m, true) == 10 &&
            FlightSteering.AdjustBoostSpeed(11, false) == 10 && FlightSteering.AdjustBoostSpeed(5, false) == 4.5m &&
            FlightSteering.AdjustBoostSpeed(.5m, false) == 0 && FlightSteering.AdjustBoostSpeed(0, false) == 0 &&
            FlightSteering.AdjustBoostSpeed(0, true) == .5m && FlightSteering.AdjustBoostSpeed(100, true) == 101 && FlightSteering.AdjustBoostSpeed(101, false) == 100,
            "Boost speed steps are reversible, have no upper limit and 0 means off");
        var halfwayUp = FlightSteering.SmoothDirection(forward, Vector3.UnitY, .5f);
        var halfwayDown = FlightSteering.SmoothDirection(forward, -Vector3.UnitY, .5f);
        var reversed = FlightSteering.SmoothDirection(forward, -forward, .5f);
        float halfStep = FlightSteering.Blend(35, .01f);
        float fullStep = FlightSteering.Blend(35, .02f);
        var firstStep = FlightSteering.SmoothDirection(forward, Vector3.UnitY, halfStep);
        Check(Vector3.Distance(halfwayUp, Vector3.Normalize(forward + Vector3.UnitY)) < .001f &&
            Vector3.Distance(halfwayDown, Vector3.Normalize(forward - Vector3.UnitY)) < .001f &&
            Math.Abs(reversed.Length() - 1) < .001f && Math.Abs(Vector3.Dot(reversed, forward)) < .001f &&
            Vector3.Distance(FlightSteering.SmoothDirection(firstStep, Vector3.UnitY, halfStep),
                FlightSteering.SmoothDirection(forward, Vector3.UnitY, fullStep)) < .001f &&
            FlightSteering.SmoothDirection(forward, Vector3.UnitY, FlightSteering.Blend(0, 0)) == Vector3.UnitY,
            "Flight smoothing handles pitch, reversal, frame timing and zero smoothing");
    }

    private static void TestCustomAndSettingsPages(SelfTestContext ctx)
    {
        var panel = ctx.Panel;
        var customPanel = panel with
        {
            Mode = TeleportMode.Custom,
            Custom = new CustomEditorState(false, false, false, 0, 1000, Names: ["Test pattern"], Selected: -1)
        };
        Check(ClickCentreGives(panel, DashboardAction.Custom) &&
            ClickCentreGives(customPanel, DashboardAction.Custom) &&
            ClickCentreGives(customPanel, DashboardAction.PatternRow) &&
            ClickCentreGives(customPanel with {Mode = TeleportMode.Circle}, DashboardAction.PatternRow) &&
            DashboardPanel.HitTest(new PointF(810, 160), customPanel) == DashboardAction.None,
            "Custom navigation and saved pattern buttons match their displayed positions");
        var namingPanel = customPanel with { Custom = customPanel.Custom with { Naming = true } };
        Check(ClickCentreGives(customPanel, DashboardAction.EditName) && ClickCentreGives(namingPanel, DashboardAction.CustomRecord) &&
            TargetOf(namingPanel, DashboardAction.EditName).Y < TargetOf(namingPanel, DashboardAction.CustomRecord).Y,
            "The recording page supports naming before capture and recording while the name field is focused");
        var preferencesPanel = panel with { SettingsOpen = true };
        var registeredPanel = preferencesPanel with { DriverRegistered = true };
        var settingsTiles = DashboardPanel.SettingsRows(preferencesPanel);
        var coordinatesRow = settingsTiles.First(row => row.Action == DashboardAction.Coordinates);
        var flightLineRow = settingsTiles.First(row => row.Action == DashboardAction.FlightLineDown);
        var pivotRow = settingsTiles.First(row => row.Action == DashboardAction.RotationPivot);
        Check(DashboardPanel.HitTest(new Point(1000, DashboardPanel.Height - 48), panel) == DashboardAction.Settings &&
            ClickCentreGives(preferencesPanel, DashboardAction.Coordinates) &&
            DashboardPanel.HitTest(Centre(flightLineRow.Minus), preferencesPanel) == DashboardAction.FlightLineDown &&
            DashboardPanel.HitTest(Centre(flightLineRow.Plus), preferencesPanel) == DashboardAction.FlightLineUp &&
            DashboardPanel.HitTest(Centre(flightLineRow.ValueBox), preferencesPanel) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(566, 600), preferencesPanel) == DashboardAction.None && // the gap between the two cards
            ClickCentreGives(preferencesPanel, DashboardAction.DriverInstall) &&
            DashboardPanel.HitTest(Centre(settingsTiles.First(row => row.Label == "Install driver").Tile), preferencesPanel with { DriverRegistered = false }) == DashboardAction.DriverInstall &&
            DashboardPanel.HitTest(Centre(DashboardPanel.SettingsRows(registeredPanel).First(row => row.Label == "Uninstall driver").Tile), registeredPanel) == DashboardAction.DriverRemove &&
            ClickCentreGives(preferencesPanel, DashboardAction.StartMinimized) &&
            DashboardPanel.HitTest(Centre(pivotRow.Tile), preferencesPanel) == DashboardAction.RotationPivot &&
            ClickCentreGives(preferencesPanel, DashboardAction.PickCenterColor) && ClickCentreGives(preferencesPanel, DashboardAction.PlaySpaceCenter) &&
            ClickCentreGives(customPanel with { Custom = customPanel.Custom with { Recording = true, PointCount = 1 } }, DashboardAction.UndoPoint),
            "Settings and recording controls share the same visible hit targets");
        // Start with SteamVR only answers while connected (offline it is unavailable and says Offline); the driver tiles do not answer while the driver is busy.
        var offlinePanel = preferencesPanel with { Connected = false, AutoLaunch = true };
        var offlineStartup = DashboardPanel.SettingsRows(offlinePanel).First(row => row.Action == DashboardAction.SteamStartup);
        Check(ClickCentreGives(preferencesPanel, DashboardAction.SteamStartup) && !HasTarget(offlinePanel, DashboardAction.SteamStartup) && !offlineStartup.Enabled && !offlineStartup.On && offlineStartup.Value == "Offline" &&
            !HasTarget(preferencesPanel with { DriverBusy = true }, DashboardAction.DriverInstall) && !HasTarget(registeredPanel with { DriverBusy = true }, DashboardAction.DriverRemove) &&
            ClickCentreGives(preferencesPanel with { DriverBusy = true }, DashboardAction.DebugPage),
            "Start with SteamVR is unavailable (Offline) while not connected, and the driver tiles are unavailable while the driver is busy");
        // The Debug tile sits left of the driver tiles on the title line; the Debug page has Done, a logging switch and an export button.
        var debugPage = preferencesPanel with { DebugPageOpen = true };
        using (var debugPreview = new DashboardPanel())
        {
            debugPreview.Render(debugPage);
            var debugTile = TargetOf(preferencesPanel, DashboardAction.DebugPage);
            var removeTile = TargetOf(registeredPanel, DashboardAction.DriverRemove);
            var repairTile = TargetOf(registeredPanel, DashboardAction.DriverInstall); // registered: the middle tile uninstalls, so only Repair gives DriverInstall
            var debugDone = TargetOf(debugPage, DashboardAction.DebugPage);
            var exportTile = TargetOf(debugPage, DashboardAction.DebugExport);
            Check(debugTile.Right < removeTile.Left && removeTile.Right < repairTile.Left && debugTile.Y == removeTile.Y && removeTile.Y == repairTile.Y &&
                DashboardPanel.HitTest(Centre(debugTile), preferencesPanel with { DriverBusy = true }) == DashboardAction.DebugPage &&
                DashboardPanel.HitTest(Centre(debugTile), debugPage) == DashboardAction.None &&
                debugDone.Y == debugTile.Y && debugDone.Right > DashboardPanel.Width - 24 && ClickCentreGives(debugPage, DashboardAction.DebugLogging) &&
                TargetOf(debugPage, DashboardAction.DebugLogging).Y < exportTile.Y && ClickCentreGives(debugPage, DashboardAction.DebugExport) &&
                !HasTarget(debugPage with { DebugExporting = true }, DashboardAction.DebugExport) &&
                DashboardPanel.HitTest(new Point(960, 500), debugPage) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(exportTile.Right + 10, exportTile.Y + exportTile.Height / 2), debugPage) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(Centre(exportTile).X, PanelTargets(debugPage).Max(t => t.Bounds.Bottom) + 6), debugPage) == DashboardAction.None &&
                !HasTarget(panel, DashboardAction.DebugPage),
                "The Debug button and page controls hit where they are drawn");
        }
        foreach (var dragMode in new[] { TeleportMode.SpaceDrag, TeleportMode.ControllerTurn })
            Check(ClickCentreGives(panel with { Mode = dragMode }, DashboardAction.BrakeStrengthUp),
                "Each Space Drag mode exposes the air brake control");
        var flightLayout = panel with { Mode = TeleportMode.Fly };
        var direct = TargetOf(flightLayout, DashboardAction.DirectFlight);
        var flight3D = TargetOf(flightLayout, DashboardAction.Flight3D);
        Check(ClickCentreGives(flightLayout, DashboardAction.Flight3D) && flight3D.X == direct.X && flight3D.Y > direct.Y && flight3D.Y - direct.Bottom < 20 && direct.X > DashboardPanel.Width / 2 - 20,
            "Flight Mode displays 3D Flight under Direct flight in the right column");
        using (var preview = new DashboardPanel())
        {
            preview.Render(panel);
            var cursor = Centre(TargetOf(panel, DashboardAction.RadiusUp));
            var hit = DashboardPanel.HitTarget(cursor, panel);
            Check(hit.Action == DashboardAction.RadiusUp && hit.Bounds.Contains(cursor),
                "VR hover uses the same button bounds as click hit testing");
            var baseline = preview.CopyBgra(default).ToArray();
            byte[] hovered = preview.CopyBgra(new DashboardPointerFrame(cursor, hit.Bounds, 220));
            int pixel = (cursor.Y * DashboardPanel.Width + cursor.X) * 4;
            Check(hovered[pixel] == 255 && hovered[pixel + 1] == 255 &&
                !hovered.AsSpan().SequenceEqual(baseline) && preview.CopyBgra(default).AsSpan().SequenceEqual(baseline),
                "VR hover changes only the dashboard upload and clears without modifying the desktop image");
        }
    }
}
