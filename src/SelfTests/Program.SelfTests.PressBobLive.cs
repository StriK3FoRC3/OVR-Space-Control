// Program: self-test checks for the dashboard press bob on the live path: a MainWindow with a fake clock, VR and desktop presses, the tick, desktop repaint areas, steppers, chips, page changes and the controls that never bob.
using System.Numerics;

internal static partial class Program
{
    private const long PressBobBase = 70_000_000;

    private static void TestPressBobLive(SelfTestContext ctx)
    {
        try
        {
            PressBobSwitch();
            PressBobStepper();
            PressBobSegment();
            PressBobPages();
            PressBobSilent();
            PressBobWiring();
        }
        finally { AppClock.TestNow = null; }
    }

    private static MainWindow PressBobWindow(TeleportMode mode)
    {
        AppClock.TestNow = PressBobBase;
        var ui = new MainWindow(connectOnShow: false);
        ui.SelectMode(mode);
        return ui;
    }

    /// <summary>Steps the bob in 11 ms steps (a frame at 90 Hz) from <paramref name="from"/> up to and including <paramref name="until"/>, by the bob hook or by the real tick; returns the last time.</summary>
    private static long PressBobRun(MainWindow ui, long from, long until, bool realTick = false, Action<long>? each = null)
    {
        long now = from;
        while (now + 11 <= until)
        {
            now += 11;
            AppClock.TestNow = now;
            if (realTick) ui.TickForTest(); else ui.StepPressBobForTest(now);
            each?.Invoke(now);
        }
        return now;
    }

    /// <summary>The invalidation rectangle the window should make for a control's bob area: panel pixels scaled to the control, 2 px more on each side.</summary>
    private static Rectangle PressBobInvalidation(MainWindow ui, Rectangle target)
    {
        var area = DashboardPanel.PressBobArea(target);
        var size = ui.ScreenSizeNow;
        float sx = size.Width / (float)DashboardPanel.Width, sy = size.Height / (float)DashboardPanel.Height;
        return Rectangle.FromLTRB((int)MathF.Floor(area.Left * sx) - 2, (int)MathF.Floor(area.Top * sy) - 2, (int)MathF.Ceiling(area.Right * sx) + 2, (int)MathF.Ceiling(area.Bottom * sy) + 2);
    }

    /// <summary>The first point of <paramref name="within"/> (every <paramref name="step"/> px) whose hit action satisfies <paramref name="match"/>.</summary>
    private static Point? PressBobFind(PanelState state, Rectangle within, Func<DashboardAction, bool> match, int step)
    {
        for (int y = within.Top; y < within.Bottom; y += step)
            for (int x = within.Left; x < within.Right; x += step)
                if (match(DashboardPanel.HitTarget(new PointF(x, y), state).Action)) return new Point(x, y);
        return null;
    }

    /// <summary>A desktop press and release at a point must start no bob.</summary>
    private static void PressBobNone(MainWindow ui, Point point, string what)
    {
        ui.DesktopPressForTest(point, true);
        bool bobbed = ui.PressBobForTest.Active || ui.PressBobNow != PanelBob.None;
        ui.DesktopPressForTest(point, false);
        Check(!bobbed && !ui.PressBobForTest.Active, $"A press on {what} starts no bob");
    }

    // L1, L2, L3, L8: a switch row pressed with the VR laser: the bob, the desktop repaint areas, the release, a release elsewhere and a release alone.
    private static void PressBobSwitch()
    {
        using var ui = PressBobWindow(TeleportMode.SpaceDrag);
        long t0 = PressBobBase;
        var state = ui.PanelStateNow;
        var tile = DashboardPanel.SpaceDragRows(state).First(r => r.Action == DashboardAction.Bounce).Tile;
        var point = Centre(tile);
        var expected = PressBobInvalidation(ui, tile);
        bool areasOk = true;
        int updates = 0, invalidatesAtStart = ui.PressBobInvalidatesNow;
        float peak = 0;
        long restAt = -1;
        void Observe(long now)
        {
            peak = Math.Max(peak, ui.PressBobForTest.Position);
            if (restAt < 0 && ui.PressBobNow == PanelBob.None) restAt = now - t0;
            if (ui.PressBobInvalidatesNow == invalidatesAtStart + updates) return;
            updates = ui.PressBobInvalidatesNow - invalidatesAtStart;
            areasOk &= ui.PressBobInvalidatedNow.Count is >= 1 and <= 2 && ui.PressBobInvalidatedNow.All(r => r == expected);
        }
        ui.PointerAt(point, true);
        Check(ui.PressBobForTest.Active && ui.PressBobNow.Target == tile, "A VR press on a switch row starts the bob on that row's rectangle");
        Check(ui.PanelStateNow.Bounce == state.Bounce, "The press itself does not toggle the switch (it acts on the release)");

        // 5 steps of 11 ms: pressed in. Then the release toggles the switch, the panel is drawn again and the bob goes on.
        long now = PressBobRun(ui, t0, t0 + 55, each: Observe);
        Check(ui.PressBobNow.Target == tile && ui.PressBobForTest.Position > .9f, $"The bob is pressed in at about 50 ms (position {ui.PressBobForTest.Position:F2} at 55 ms)");
        int rendersBefore = ui.PanelRendersNow;
        ui.PointerAt(point, false);
        ui.RefreshPanelForTest(); // what the tick does after the pointer loop
        Check(ui.PanelStateNow.Bounce != state.Bounce && ui.PanelRendersNow > rendersBefore, $"The release toggles the switch and the panel is drawn again (bounce {state.Bounce} -> {ui.PanelStateNow.Bounce}, renders {rendersBefore} -> {ui.PanelRendersNow})");
        Check(ui.PressBobForTest.Active && ui.PressBobNow.Target == tile, "...and the bob goes on, on the same row");
        now = PressBobRun(ui, now, t0 + 1000, each: Observe);
        Check(peak > .97f && peak < 1.05f && restAt > 0 && restAt < 1000 && ui.PressBobNow == PanelBob.None, $"The bob peaks at about 1 and is at rest before 1000 ms (peak {peak:F2}, rest at {restAt} ms)");
        Check(updates >= 5 && areasOk, $"While it moves the desktop repaints only the bob area of the control, scaled and 2 px more ({updates} repaints, area {expected})");
        int invalidatesAtRest = ui.PressBobInvalidatesNow;
        PressBobRun(ui, now, now + 300);
        Check(ui.PressBobInvalidatesNow == invalidatesAtRest, "After the bob ended there are no more repaints");

        // L8: a release alone starts nothing; a release somewhere else does not stop a bob.
        now = t0 + 1500;
        AppClock.TestNow = now;
        ui.PointerAt(point, false);
        Check(!ui.PressBobForTest.Active && ui.PressBobNow == PanelBob.None, "A release alone never starts a bob");
        ui.DesktopPressForTest(point, true);
        now = PressBobRun(ui, now, now + 33);
        ui.PointerAt(new Point(20, 400), false);
        Check(ui.PressBobForTest.Active && ui.PressBobNow.Target == tile, "A release somewhere else does not stop the bob");
        PressBobRun(ui, now, now + 1000);
        Check(!ui.PressBobForTest.Active, "...and it runs to its end");

        // L9: the same start through the desktop mouse.
        now = t0 + 4000;
        AppClock.TestNow = now;
        ui.DesktopPressForTest(point, true);
        Check(ui.PressBobForTest.Active && ui.PressBobNow.Target == tile, "A desktop press on a switch row starts the bob on that row's rectangle");
        now = PressBobRun(ui, now, now + 55);
        float desktopAt55 = ui.PressBobForTest.Position;
        ui.DesktopPressForTest(point, false);
        long desktopStart = t0 + 4000;
        long desktopRest = -1;
        PressBobRun(ui, now, desktopStart + 1000, each: n => { if (desktopRest < 0 && ui.PressBobNow == PanelBob.None) desktopRest = n - desktopStart; });
        Check(desktopAt55 > .9f && desktopRest > 0 && desktopRest < 1000, $"A desktop press bobs like a VR press (position {desktopAt55:F2} at 55 ms, rest at {desktopRest} ms)");
    }

    // L4: a stepper: the press steps once and bobs, the held repeats do not kick again, and a press that reaches the limit bobs to its end.
    private static void PressBobStepper()
    {
        using (var ui = PressBobWindow(TeleportMode.SpaceDrag))
        {
            long t0 = PressBobBase;
            var state = ui.PanelStateNow;
            var plus = DashboardPanel.SpaceDragRows(state).First(r => r.Kind == RowKind.Stepper && r.Action == DashboardAction.GravityDown).Plus;
            var point = Centre(plus);
            ui.DesktopPressForTest(point, true);
            Check(ui.PanelStateNow.Gravity == MainWindow.PercentStep(state.Gravity, true, 5, -100, 100) && ui.PressBobNow.Target == plus, $"A press on a stepper's plus changes the value once and starts the bob on that button (gravity {state.Gravity} -> {ui.PanelStateNow.Gravity}, target {ui.PressBobNow.Target} vs {plus})");
            long restAt = -1;
            float peak = 0;
            bool onPlus = true;
            PressBobRun(ui, t0, t0 + 1000, realTick: true, each: now =>
            {
                peak = Math.Max(peak, ui.PressBobForTest.Position);
                if (restAt < 0 && ui.PressBobNow == PanelBob.None) restAt = now - t0;
                else if (restAt < 0) onPlus &= ui.PressBobNow.Target == plus;
            });
            Check(ui.PanelStateNow.Gravity > MainWindow.PercentStep(state.Gravity, true, 5, -100, 100), "Held, the stepper repeats (the tick runs the real repeat)");
            Check(peak > .97f && restAt > 400 && restAt < 1000 && onPlus, $"...and the repeats neither kick nor drop the bob: it stays on the button and runs to its end (peak {peak:F2}, on the button {onPlus}, at rest after {restAt} ms of holding)");
            ui.DesktopPressForTest(point, false);
            Check(!ui.PressBobForTest.Active, "Letting go of the held stepper starts no bob");
        }
        using (var ui = PressBobWindow(TeleportMode.SpaceDrag))
        {
            long t0 = PressBobBase;
            ui.Act(DashboardAction.Settings);
            ui.Act(DashboardAction.WristSettings);
            ui.Act(DashboardAction.WristLayoutEdit);
            for (int i = 0; i < WristLayout.MaxColumns + 2; i++) ui.Act(DashboardAction.WristColumnsUp);
            ui.Act(DashboardAction.WristColumnsDown);
            ui.RefreshPanelForTest();
            var state = ui.PanelStateNow;
            var plus = DashboardPanel.WristEditorRows(state).First(r => r.Kind == RowKind.Stepper && r.Action == DashboardAction.WristColumnsDown).Plus;
            Check(state.WristLayoutOpen && state.WristColumns == WristLayout.MaxColumns - 1, "The wrist editor's Columns stepper is one below its limit");
            ui.DesktopPressForTest(Centre(plus), true);
            var after = ui.PanelStateNow;
            Check(after.WristColumns == WristLayout.MaxColumns && DashboardPanel.HitTarget(Centre(plus), after).Bounds.IsEmpty && ui.PressBobNow.Target == plus,
                "A press that reaches the limit bobs, although the button no longer answers");
            float peak = 0;
            long restAt = -1;
            PressBobRun(ui, t0, t0 + 1000, each: now => { peak = Math.Max(peak, ui.PressBobForTest.Position); if (restAt < 0 && ui.PressBobNow == PanelBob.None) restAt = now - t0; });
            Check(peak > .97f && restAt > 400 && restAt < 1000, $"...and runs to its end (peak {peak:F2}, rest at {restAt} ms)");
            ui.DesktopPressForTest(Centre(plus), false);
        }
    }

    // L5: a segment chip: the release picks it, the bob goes on, on the chip; the picked chip does not answer, so it does not bob.
    private static void PressBobSegment()
    {
        using var ui = PressBobWindow(TeleportMode.SpaceDrag);
        long t0 = PressBobBase;
        ui.Act(DashboardAction.Settings);
        ui.Act(DashboardAction.PickCenterColor);
        ui.RefreshPanelForTest();
        var state = ui.PanelStateNow;
        var row = DashboardPanel.ColorPickerRows(state).First(r => r.Kind == RowKind.Segment);
        var chip = PressBobSegmentHit(row, 1);
        var point = Centre(chip);
        Check(state.CenterColorPickerOpen && !state.AccentColorPick2 && DashboardPanel.PressShapeOf(chip) == row.Chip(1), $"The Accent color page shows the chooser with Color 1 picked, and the chip's press shape is the chip ({state.CenterColorPickerOpen}, {state.AccentColorPick2}, {DashboardPanel.PressShapeOf(chip)} vs {row.Chip(1)})");
        ui.DesktopPressForTest(point, true);
        Check(ui.PressBobForTest.Active && ui.PressBobNow.Target == chip, "A press on the chip that is not picked starts the bob on that chip");
        long now = PressBobRun(ui, t0, t0 + 33);
        ui.DesktopPressForTest(point, false);
        Check(ui.PanelStateNow.AccentColorPick2 && ui.PressBobForTest.Active && ui.PressBobNow.Target == chip, "The release picks the chip and the bob goes on, on the chip");
        long restAt = -1;
        PressBobRun(ui, now, t0 + 1000, each: n => { if (restAt < 0 && ui.PressBobNow == PanelBob.None) restAt = n - t0; });
        Check(restAt > 0 && restAt < 1000, $"...to its end (rest at {restAt} ms)");
        PressBobNone(ui, point, "the chip that is picked (it does not answer)");
    }

    // L6: a control that opens a page where nothing like it is drawn ends the bob at once; a control that is still there keeps it.
    private static void PressBobPages()
    {
        using (var ui = PressBobWindow(TeleportMode.SpaceDrag))
        {
            long t0 = PressBobBase;
            ui.Act(DashboardAction.Settings);
            ui.RefreshPanelForTest();
            var state = ui.PanelStateNow;
            var tile = DashboardPanel.SettingsRows(state).First(r => r.Action == DashboardAction.DebugPage).Tile;
            var point = Centre(tile);
            ui.DesktopPressForTest(point, true);
            Check(ui.PressBobForTest.Active && ui.PressBobNow.Target == tile, "A press on the Settings page's Debug button starts the bob");
            PressBobRun(ui, t0, t0 + 33);
            ui.DesktopPressForTest(point, false);
            var next = ui.PanelStateNow;
            Check(next.DebugPageOpen && DashboardPanel.DrawnTargetAt(point, next) != tile, "The Debug page opens and draws no control with the Debug button's rectangle under the press");
            Check(!ui.PressBobForTest.Active && ui.PressBobNow == PanelBob.None, $"A control that opens a page without a control of that rectangle under the press ends the bob at once (active {ui.PressBobForTest.Active}, target {ui.PressBobForTest.Target}, drawn {DashboardPanel.DrawnTargetAt(point, next)} vs {tile})");
        }
        using (var ui = PressBobWindow(TeleportMode.SpaceDrag))
        {
            long t0 = PressBobBase;
            var point = new Point(DashboardPanel.Width - 70, 740);
            var settings = DashboardPanel.HitTarget(point, ui.PanelStateNow).Bounds;
            ui.DesktopPressForTest(point, true);
            long now = PressBobRun(ui, t0, t0 + 33);
            ui.DesktopPressForTest(point, false);
            Check(ui.PanelStateNow.SettingsOpen && ui.PressBobForTest.Active && ui.PressBobNow.Target == settings, "A button that is still there after the page change (Settings) keeps its bob");
            long restAt = -1;
            PressBobRun(ui, now, t0 + 1000, each: n => { if (restAt < 0 && ui.PressBobNow == PanelBob.None) restAt = n - t0; });
            Check(restAt > 0 && restAt < 1000, $"...to its end (rest at {restAt} ms)");
        }
        // A question page puts other buttons on the rectangles of the buttons that open and close it: the bob does not move over to them.
        using (var ui = PressBobWindow(TeleportMode.SpaceDrag))
        {
            long t0 = PressBobBase;
            ui.Act(DashboardAction.Settings);
            ui.Act(DashboardAction.WristSettings);
            ui.RefreshPanelForTest();
            var reset = DashboardPanel.WristSettingsRows(ui.PanelStateNow).First(r => r.Action == DashboardAction.WristResetSettings).Tile;
            var point = Centre(reset);
            ui.DesktopPressForTest(point, true);
            Check(ui.PressBobForTest.Active && ui.PressBobNow.Target == reset, "A press on Reset settings starts the bob");
            PressBobRun(ui, t0, t0 + 33);
            ui.DesktopPressForTest(point, false);
            var next = ui.PanelStateNow;
            Check(next.WristResetConfirm && DashboardPanel.DrawnTargetAt(point, next) == reset, "The reset question draws Confirm reset on the rectangle of Reset settings");
            Check(!ui.PressBobForTest.Active && ui.PressBobNow == PanelBob.None, "...and Confirm reset does not take over the bob (nobody pressed it)");
            // The same the other way: Cancel closes the question, Done sits on its rectangle.
            long now = t0 + 2000;
            AppClock.TestNow = now;
            var cancel = DashboardPanel.WristSettingsRows(next).First(r => r.Action == DashboardAction.WristResetCancel).Tile;
            ui.DesktopPressForTest(Centre(cancel), true);
            PressBobRun(ui, now, now + 33);
            ui.DesktopPressForTest(Centre(cancel), false);
            var back = ui.PanelStateNow;
            Check(!back.WristResetConfirm && DashboardPanel.DrawnTargetAt(Centre(cancel), back) == cancel && !ui.PressBobForTest.Active && ui.PressBobNow == PanelBob.None,
                "Cancel closes the question and Done, drawn on its rectangle, does not take over the bob");
        }
    }

    // L7: no bob for the open tab, a stepper's value area, a disabled row, a colour slider, a scroll bar, a wrist editor list card and placed button, a point table cell.
    private static void PressBobSilent()
    {
        using (var ui = PressBobWindow(TeleportMode.Circle))
        {
            var state = ui.PanelStateNow;
            var openTab = Enumerable.Range(0, DashboardPanel.Width / 4).Select(i => new Point(i * 4, 90))
                .FirstOrDefault(p => DashboardPanel.HitTarget(p, state) is { Action: DashboardAction.None, Bounds.IsEmpty: false });
            Check(openTab != default, "The Teleport page has an open tab");
            PressBobNone(ui, openTab, "the open tab");
        }
        using (var ui = PressBobWindow(TeleportMode.SpaceDrag))
        {
            PressBobNone(ui, RowValuePoint(ui.PanelStateNow, DashboardAction.GravityDown), "a stepper's value area");
            var reset = DashboardPanel.SpaceDragRows(ui.PanelStateNow).First(r => r.Action == DashboardAction.Reset);
            Check(!reset.Enabled, "Reset play space is disabled while SteamVR is not connected");
            PressBobNone(ui, Centre(reset.Tile), "a disabled row");
        }
        using (var ui = PressBobWindow(TeleportMode.SpaceDrag))
        {
            ui.Act(DashboardAction.Settings);
            ui.Act(DashboardAction.PickCenterColor);
            var state = ui.PanelStateNow;
            var slider = PressBobFind(state, new Rectangle(0, 126, DashboardPanel.Width, 580), a => a >= DashboardAction.CenterColorChannel && a < DashboardAction.CenterColorChannel + DashboardPanel.ColorChannelCount * DashboardPanel.ColorChannelValues, 4);
            Check(slider is not null, "The Accent color page has a colour slider to press");
            if (slider is { } at) PressBobNone(ui, at, "a colour slider");
        }
        using (var ui = PressBobWindow(TeleportMode.SpaceDrag))
        {
            ui.Act(DashboardAction.Settings);
            ui.Act(DashboardAction.WristSettings);
            ui.Act(DashboardAction.WristLayoutEdit);
            var state = ui.PanelStateNow;
            var card = PressBobFind(state, new Rectangle(0, 126, DashboardPanel.Width, 580), a => a >= DashboardAction.WristPaletteItem && a < DashboardAction.WristPaletteItem + DashboardPanel.WristMaxItems, 8);
            var placed = PressBobFind(state, new Rectangle(0, 126, DashboardPanel.Width, 580), a => a >= DashboardAction.WristGridCell && a < DashboardAction.WristGridCell + WristLayout.MaxItems, 8);
            var bar = PressBobFind(state, DashboardPanel.WristEditorGeometryFor(state).ScrollTrack, a => a == DashboardAction.WristScroll, 2);
            Check(card is not null && placed is not null, "The wrist layout editor has a list card and a placed button to press");
            if (card is { } c) PressBobNone(ui, c, "a wrist editor list card");
            if (placed is { } p) PressBobNone(ui, p, "a placed wrist button");
            Check(bar is not null, "The wrist layout editor's list has a scroll bar to press");
            if (bar is { } b) PressBobNone(ui, b, "the wrist editor's scroll bar");
        }
        using (var ui = PressBobWindow(TeleportMode.SpaceDrag))
        {
            Point? bar = null;
            for (int topic = 0; topic < InfoPages.Topics.Count && bar is null; topic++)
            {
                if (topic == 0) ui.Act(DashboardAction.Info); else ui.Act(DashboardAction.InfoItem + topic);
                bar = PressBobFind(ui.PanelStateNow, DashboardPanel.InfoScrollTrack, a => a == DashboardAction.InfoScroll, 2);
            }
            Check(bar is not null, "An Info topic has a scroll bar to press");
            if (bar is { } at) PressBobNone(ui, at, "the Info page's scroll bar");
        }
        using (var ui = PressBobWindow(TeleportMode.Custom))
        {
            var pattern = new SavedPattern([new Vector3(-12.345f, -1.234f, -12.345f), new Vector3(-1, 0, 3)], 99999, "Test pattern", [-3.14157f, 3.14157f]);
            ui.OpenPatternForTest(pattern, 0);
            ui.Act(DashboardAction.EditPoints);
            var state = ui.PanelStateNow;
            var cell = PressBobFind(state, DashboardPanel.PointListBounds, a => a >= DashboardAction.PointCell && a < DashboardAction.PointCell + DashboardPanel.MaxPoints * DashboardPanel.PointColumns, 6);
            Check(state.Custom.EditScroll >= 0 && cell is not null, "The point editor has a table cell to press");
            if (cell is { } at) PressBobNone(ui, at, "a point table cell");
        }
    }
}
