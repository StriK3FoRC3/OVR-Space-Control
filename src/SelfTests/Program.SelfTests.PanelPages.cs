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
                var target = DashboardPanel.HitTarget(new PointF(600, 177), state).Bounds;
                byte[] pixels = settingsPanel.CopyBgra(new DashboardPointerFrame(new Point(600, 177), target, 220));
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
            var pattern = new SavedPattern([new Vector3(-12.345f, -1.234f, -12.345f), new Vector3(-1, 0, 3)], 99999, "Test pattern", [-3.14157f, 3.14157f]);
            var custom = new CustomEditorState(false, true, false, 0, 1000, Names: ["Test pattern", "Second pattern"], Selected: -1);
            var states = new List<PanelState>();
            foreach (var m in Enum.GetValues<TeleportMode>())
                foreach (bool on in new[] { false, true })
                    states.Add(panel with
                    {
                        Mode = m, Enabled = on, Custom = custom,
                        Settings = CircleControls.Default with { Random = on, SmoothTransition = on },
                        Sweep = SweepControls.Default with { Stacked = on, Vertical = !on, Random = on, SmoothTransition = on },
                        Turn = new TurnControls(on, 1.25m, on, 750), KeepDragActive = on, Bounce = on, Ceiling = on,
                        HeightLocked = on, DragRotate = on, DirectFlight = on, IdleHoverBobbing = on, ShowDragGrids = on,
                        CeilingCm = on ? int.MaxValue : 300, BoostSpeed = on ? 100m : 0m, HoverBobbingIntensity = on ? 20 : 4,
                        PlacingWalls = on, FlyDirection = on ? DragPivot.RightController : DragPivot.LeftController
                    });
            states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Recording = true, PointCount = 12, Drag3D = true } });
            states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Selected = 0, Pattern = pattern, PointCount = 2 } });
            states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Selected = 0, Pattern = pattern, Naming = true } });
            states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Selected = 0, Pattern = pattern, ConfirmDelete = true } });
            states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Selected = 0, Pattern = pattern, EditScroll = 0 } });
            var bigTable = new SavedPattern(Enumerable.Range(0, 30).Select(i => new Vector3(-12.345f - i, -1.234f, -12.345f)).ToArray(), 99999, "Test pattern", Enumerable.Repeat(-3.14157f, 30).ToArray());
            foreach (int tableScroll in new[] { 0, 301, 99999 })
                states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Selected = 0, Pattern = bigTable, EditScroll = tableScroll } });
            foreach (var pivot in new[] { DragPivot.LeftController, DragPivot.RightController, DragPivot.FirstTracker + 3 })
                foreach (bool registered in new[] { false, true })
                    states.Add(panel with { SettingsOpen = true, RotationPivot = pivot, DriverRegistered = registered, AutoLaunch = registered, CloseToTray = registered });
            foreach (var hand in Enum.GetValues<WristMenuHand>())
                states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristMenu = hand, WristMenuSizePercent = WristMenu.MaxSizePercent,
                    WristMenuTransparency = WristMenu.MaxTransparency, WristMenuHideAngle = WristMenu.MaxHideAngle, WristSlots = ["Fly", null, "toggle:Walls", null, null, null, null, null] });
            states.Add(panel with { SettingsOpen = true, CenterColorPickerOpen = true, PlaySpaceCenterTransparency = 100, PlaySpaceCenterSize = DashboardPanel.MaxCenterSize });
            states.Add(panel with { SettingsOpen = true, RotationPivot = DragPivot.FirstTracker + 1, TrackerNames = ["Vive Tracker 3.0 (LHR-ABCDEF12)", "Vive Tracker Pro MV (LHR-12345678)"] });
            states.Add(panel with { SettingsOpen = true, RotationPivot = DragPivot.FirstTracker + 7, TrackerNames = ["Vive Tracker 3.0 (LHR-ABCDEF12)"] });
            states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristSlots = ["Fly", null, null, null, null, null, null, null] });
            states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristLayoutOpen = true });
            var longPatterns = Enumerable.Range(0, 9).Select(i => ($"p{i}.json", i == 0 ? "A very long recorded pattern name 32ch" : $"Pattern {i}")).ToArray();
            string?[] editorFull = Enumerable.Range(0, 24).Select(i => i % 3 == 2 ? null : i % 3 == 1 ? "toggle:Walls" : "pattern:p0.json").ToArray();
            foreach (int editorScroll in new[] { 0, 37, 5000 })
                states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristLayoutOpen = true, WristScroll = editorScroll, WristPatterns = longPatterns,
                    WristColumns = 6, WristRows = 4, WristSlots = editorFull,
                    WristDrag = new WristDragState("pattern:p0.json", -1, new Point(700, 420), true) });
            states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristLayoutOpen = true, WristColumns = 1, WristRows = 1, WristSlots = [null] });
            states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristLayoutOpen = true, WristColumns = 6, WristRows = 4, WristPatterns = longPatterns,
                WristSlots = ["pattern:p0.json", WristLayout.SpanMarker, "toggle:Walls", null, "Fly", "Normal", null, null, null, null, "Circle", WristLayout.SpanMarker, null, null, null, null, null, null, null, null, null, null, null, null],
                WristDrag = new WristDragState("toggle:Boundaries", -1, new Point(DashboardPanel.WristPictureCell(2, 6, 4).Right + 4, DashboardPanel.WristPictureCell(2, 6, 4).Top + 20), true) });
            foreach (int pointed in new[] { 0, 5, 100 })
                states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristMenu = WristMenuHand.Right, WristMenuPointedVisibility = pointed });
            states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristPatterns = longPatterns });
            states.Add(panel with { Connected = false });
            states.Add(panel with { SettingsOpen = true, DebugPageOpen = true });
            states.Add(panel with { SettingsOpen = true, DebugPageOpen = true, DebugLogging = true, DebugExporting = true,
                DebugStatus = "Logs saved to Desktop: OVR Space Control logs 2026-11-28 235959.zip" });
            states.Add(panel with { SettingsOpen = true, DebugPageOpen = true, DebugStatus = "Could not export logs. " + new string('x', 73) });
            // Status line: the longest real messages must fit in two lines at the shared size.
            foreach (string message in new[]
            {
                "Turn control active. Action aims again. Reset restores your play space.",
                "Space Drag stopped. The movement exceeded tracking coordinate precision.",
                "SteamVR calibration changed elsewhere. The old offset was discarded.",
                "Fly controller tip pose unavailable. Check tracking and the Aim binding."
            })
                states.Add(panel with { Status = message });
            states.Add(panel with { Connected = false, ConnectionStatus = "SteamVR is taking longer than expected to respond." });
            states.Add(panel with { DesktopBindingsNotice = true });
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
        Check(DashboardPanel.HitTest(new Point(75, 440), spaceDragLayout) == DashboardAction.GravityDown &&
            DashboardPanel.HitTest(new Point(850, 350), spaceDragLayout) == DashboardAction.DragRotate &&
            DashboardPanel.HitTest(new Point(75, 440), panel with { Mode = TeleportMode.ControllerTurn }) == DashboardAction.GravityDown &&
            DashboardPanel.HitTest(new Point(380, 630), spaceDragLayout) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(540, 630), spaceDragLayout with { IdleHoverBobbing = true }) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(700, 630), panel with { Mode = TeleportMode.ControllerTurn, IdleHoverBobbing = true }) == DashboardAction.None,
            "Space Drag gravity and rotation controls match their displayed positions");
        Check(MainWindow.PercentStep(0, true, 10, 0, 100) == 1 && MainWindow.PercentStep(9, true, 10, 0, 100) == 10 && MainWindow.PercentStep(10, true, 5, 0, 100) == 15 &&
            MainWindow.PercentStep(15, false, 5, 0, 100) == 10 && MainWindow.PercentStep(10, false, 10, 0, 100) == 9 && MainWindow.PercentStep(12, false, 5, 0, 100) == 10 &&
            MainWindow.PercentStep(-10, false, 5, -100, 100) == -15 && MainWindow.PercentStep(-15, true, 5, -100, 100) == -10 && MainWindow.PercentStep(-10, true, 10, -100, 100) == -9 && MainWindow.PercentStep(0, false, 5, 0, 100) == 0,
            "Percentage steppers use 1% steps within the first 10%");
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
        Check(DashboardPanel.HitTest(new PointF(120, 352), panel) == DashboardAction.Custom &&
            DashboardPanel.HitTest(new PointF(120, 352), customPanel) == DashboardAction.Custom &&
            DashboardPanel.HitTest(new PointF(105, 455), customPanel) == DashboardAction.PatternRow &&
            DashboardPanel.HitTest(new PointF(105, 455), customPanel with {Mode = TeleportMode.Circle}) == DashboardAction.PatternRow &&
            DashboardPanel.HitTest(new PointF(810, 160), customPanel) == DashboardAction.None,
            "Custom navigation and saved pattern buttons match their displayed positions");
        Check(DashboardPanel.HitTest(new Point(600, 315), customPanel) == DashboardAction.EditName &&
            DashboardPanel.HitTest(new Point(370, 380), customPanel with { Custom = customPanel.Custom with { Naming = true } }) == DashboardAction.CustomRecord,
            "The recording page supports naming before capture and recording while the name field is focused");
        var preferencesPanel = panel with { SettingsOpen = true };
        Check(DashboardPanel.HitTest(new Point(900, DashboardPanel.Height - 48), panel) == DashboardAction.Settings &&
            DashboardPanel.HitTest(new Point(910, 320), preferencesPanel) == DashboardAction.Coordinates &&
            DashboardPanel.HitTest(new Point(780, 388), preferencesPanel) == DashboardAction.FlightLineDown &&
            DashboardPanel.HitTest(new Point(940, 388), preferencesPanel) == DashboardAction.FlightLineUp &&
            DashboardPanel.HitTest(new Point(590, 600), preferencesPanel) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(435, 420), preferencesPanel) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(830, 160), preferencesPanel) == DashboardAction.DriverInstall &&
            DashboardPanel.HitTest(new Point(600, 160), preferencesPanel with { DriverRegistered = false }) == DashboardAction.DriverInstall &&
            DashboardPanel.HitTest(new Point(600, 160), preferencesPanel with { DriverRegistered = true }) == DashboardAction.DriverRemove &&
            DashboardPanel.HitTest(new Point(440, 520), preferencesPanel) == DashboardAction.StartMinimized &&
            DashboardPanel.HitTest(new Point(860, 590), preferencesPanel) == DashboardAction.RotationPivot &&
            DashboardPanel.HitTest(new Point(760, 470), customPanel with
                { Custom = customPanel.Custom with { Recording = true, PointCount = 1 } }) == DashboardAction.UndoPoint,
            "Settings and recording controls share the same visible hit targets");
        // The Debug header button sits next to the driver buttons; its page has Done, a logging toggle and an export button.
        var debugPage = preferencesPanel with { DebugPageOpen = true };
        using (var debugPreview = new DashboardPanel())
        {
            debugPreview.Render(debugPage);
            Check(DashboardPanel.HitTest(new Point(380, 177), preferencesPanel) == DashboardAction.DebugPage &&
                DashboardPanel.HitTest(new Point(600, 177), preferencesPanel with { DriverRegistered = true }) == DashboardAction.DriverRemove &&
                DashboardPanel.HitTest(new Point(500, 177), preferencesPanel) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(380, 177), preferencesPanel with { DriverBusy = true }) == DashboardAction.DebugPage &&
                DashboardPanel.HitTest(new Point(380, 177), debugPage) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(850, 177), debugPage) == DashboardAction.DebugPage &&
                DashboardPanel.HitTest(new Point(150, 308), debugPage) == DashboardAction.DebugLogging &&
                DashboardPanel.HitTest(new Point(390, 308), debugPage) == DashboardAction.DebugExport &&
                DashboardPanel.HitTest(new Point(390, 308), debugPage with { DebugExporting = true }) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(700, 308), debugPage) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(600, 500), debugPage) == DashboardAction.None &&
                DashboardPanel.HitTest(new Point(380, 177), panel) == DashboardAction.None,
                "The Debug button and page controls hit where they are drawn");
        }
        foreach (var dragMode in new[] { TeleportMode.SpaceDrag, TeleportMode.ControllerTurn })
            Check(DashboardPanel.HitTest(new Point(230, 535), panel with { Mode = dragMode }) == DashboardAction.BrakeStrengthUp,
                "Each Space Drag mode exposes the air brake control");
        Check(DashboardPanel.HitTest(new Point(850, 535), panel with { Mode = TeleportMode.Fly }) == DashboardAction.Flight3D,
            "Flight Mode displays 3D Flight under Direct flight in the right column");
        using (var preview = new DashboardPanel())
        {
            preview.Render(panel);
            var cursor = new Point(462, 350);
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
