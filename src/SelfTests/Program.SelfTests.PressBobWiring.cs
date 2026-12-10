// Program: self-test checks for the dashboard press bob's wiring on the live path: the frame the VR upload builds, the desktop picture screen.Paint makes, a second press on another control, a stalled tick and a page change that is not a press.

internal static partial class Program
{
    /// <summary>How many pixels differ between two desktop pictures (same size), inside and outside <paramref name="area"/> (control pixels).</summary>
    private static (int Inside, int Outside) PressBobScreenDiff(Bitmap a, Bitmap b, Rectangle area)
    {
        var first = FrameBytes(a);
        var second = FrameBytes(b);
        int inside = 0, outside = 0;
        for (int y = 0; y < a.Height; y++)
            for (int x = 0; x < a.Width; x++)
            {
                int at = (y * a.Width + x) * 4;
                if (first.AsSpan(at, 4).SequenceEqual(second.AsSpan(at, 4))) continue;
                if (area.Contains(x, y)) inside++; else outside++;
            }
        return (inside, outside);
    }

    private static void PressBobWiring()
    {
        PressBobUploadAndPaint();
        PressBobAnotherPress();
        PressBobStall();
        PressBobOtherPageChange();
    }

    // W1, W2: a VR press: every upload during the bob carries the bob the window shows and none is held back; at rest the frame has no bob and the idle ticks upload nothing. The desktop picture shows the bob only while it moves.
    private static void PressBobUploadAndPaint()
    {
        using var ui = PressBobWindow(TeleportMode.SpaceDrag);
        long t0 = PressBobBase;
        var tile = DashboardPanel.SpaceDragRows(ui.PanelStateNow).First(r => r.Action == DashboardAction.Bounce).Tile;
        var point = Centre(tile);
        var uploads = new List<(DashboardPointerFrame Frame, byte[] Pixels)>();
        ui.SetUploadSinkForTest((frame, pixels) => uploads.Add((frame, (byte[])pixels.Clone())));
        ui.DashboardDirtyForTest(true);
        ui.UploadPanelForTest();
        Check(uploads.Count == 1 && uploads[0].Frame.Bob == PanelBob.None, "The first dashboard upload has no bob");
        var rest = uploads[0].Pixels;
        ui.UploadPanelForTest();
        Check(uploads.Count == 1, "Nothing changed: a second upload at once is not made");
        var restPicture = ui.ScreenPictureForTest();
        var scaledArea = PressBobInvalidation(ui, tile);

        ui.PointerAt(point, true);
        uploads.Clear();
        bool equalToWindow = true, moving = false, areaOnly = true;
        int steps = 0, picturesChanged = 0, picturesOutside = 0;
        long now = PressBobRun(ui, t0, t0 + 66, each: n =>
        {
            steps++;
            ui.UploadPanelForTest();
            if (uploads.Count != steps) { equalToWindow = false; return; }
            var last = uploads[^1];
            equalToWindow &= last.Frame.Bob == ui.PressBobNow && last.Frame.Bob.Moves;
            moving |= last.Frame.Bob.Moves;
            var (inside, outside) = PressBobDiff(rest, last.Pixels, DashboardPanel.PressBobArea(tile));
            areaOnly &= inside > 100 && outside == 0;
            using var picture = ui.ScreenPictureForTest();
            var (pictureInside, pictureOutside) = PressBobScreenDiff(restPicture, picture, scaledArea);
            if (pictureInside > 0) picturesChanged++;
            picturesOutside += pictureOutside;
        });
        Check(equalToWindow && moving, $"While the bob moves every 11 ms tick uploads a frame whose Bob is the bob the window shows ({steps} steps, {uploads.Count} uploads)");
        Check(areaOnly, "...and the uploaded pixels differ from the idle ones inside the bob area only");
        Check(picturesChanged == steps && picturesOutside == 0, $"The desktop picture shows the bob at every step and changes nothing outside its scaled area ({picturesChanged} of {steps} pictures changed, {picturesOutside} pixels outside)");

        PressBobRun(ui, now, t0 + 1500, each: _ => ui.UploadPanelForTest());
        var final = uploads.Count > 0 ? uploads[^1] : (Frame: default(DashboardPointerFrame), Pixels: rest);
        int uploadsAtRest = uploads.Count;
        ui.UploadPanelForTest();
        var (endInside, endOutside) = PressBobDiff(rest, final.Pixels, DashboardPanel.PressBobArea(tile));
        Check(!ui.PressBobForTest.Active && final.Frame.Bob == PanelBob.None && endOutside == 0 && uploads.Count == uploadsAtRest,
            $"When the bob has ended the last upload has no bob (only the laser ring and hover differ from the idle picture: {endInside} px in the area, {endOutside} outside), and then nothing more is uploaded");
        using var endPicture = ui.ScreenPictureForTest();
        Check(PressBobScreenDiff(restPicture, endPicture, new Rectangle(0, 0, endPicture.Width, endPicture.Height)) == (0, 0), "When the bob has ended the desktop picture is the idle one");
        restPicture.Dispose();
        ui.PointerAt(point, false);
    }

    // W3: a press on another control while one bobs: the new control starts clean, the old one is left at once and the desktop repaints both areas.
    private static void PressBobAnotherPress()
    {
        using var ui = PressBobWindow(TeleportMode.SpaceDrag);
        long t0 = PressBobBase;
        var rows = DashboardPanel.SpaceDragRows(ui.PanelStateNow);
        var first = rows.First(r => r.Action == DashboardAction.Bounce).Tile;
        var second = rows.First(r => r.Kind == RowKind.Switch && r.Action != DashboardAction.Bounce).Tile;
        ui.DesktopPressForTest(Centre(first), true);
        long now = PressBobRun(ui, t0, t0 + 55);
        Check(ui.PressBobNow.Target == first && ui.PressBobForTest.Position > .9f, "The first control is pressed in");
        ui.DesktopPressForTest(Centre(second), true);
        Check(ui.PressBobNow.Target == second && ui.PressBobForTest.Position == 0 && ui.PressBobForTest.Active, "A press on another control moves the bob over to it, starting clean");
        now = PressBobRun(ui, now, now + 11);
        Check(ui.PressBobInvalidatedNow.Count == 2 && ui.PressBobInvalidatedNow.Contains(PressBobInvalidation(ui, first)) && ui.PressBobInvalidatedNow.Contains(PressBobInvalidation(ui, second)),
            "...and the desktop repaints the area of the old control and of the new one");
        bool onSecond = true;
        long restAt = -1;
        PressBobRun(ui, now, now + 1000, each: n =>
        {
            if (restAt < 0 && ui.PressBobNow == PanelBob.None) restAt = n - now;
            else if (restAt < 0) onSecond &= ui.PressBobNow.Target == second;
        });
        Check(onSecond && restAt > 400 && !ui.PressBobForTest.Active, $"...and the new control bobs to its end alone (rest after {restAt} ms)");
        ui.DesktopPressForTest(Centre(second), false);
    }

    // W4: a tick that stalls (the app was busy for seconds) steps the spring by at most 0.1 s: the bob is not skipped to its end.
    private static void PressBobStall()
    {
        using var ui = PressBobWindow(TeleportMode.SpaceDrag);
        long t0 = PressBobBase;
        var tile = DashboardPanel.SpaceDragRows(ui.PanelStateNow).First(r => r.Action == DashboardAction.Bounce).Tile;
        var point = Centre(tile);
        var reference = new DashboardPressBob();
        reference.Press(tile, point);
        reference.Step(.011f);
        reference.Step(.1f);
        ui.DesktopPressForTest(point, true);
        long now = PressBobRun(ui, t0, t0 + 11);
        AppClock.TestNow = now + 5000;
        ui.StepPressBobForTest(now + 5000);
        Check(ui.PressBobForTest.Active && ui.PressBobNow.Target == tile && MathF.Abs(ui.PressBobForTest.Position - reference.Position) < 1e-4f && float.IsFinite(ui.PressBobForTest.Position),
            $"A tick 5 s late steps the bob by 0.1 s only (position {ui.PressBobForTest.Position:F3}, expected {reference.Position:F3})");
        long restAt = -1;
        long from = now + 5000;
        PressBobRun(ui, from, from + 1000, each: n => { if (restAt < 0 && ui.PressBobNow == PanelBob.None) restAt = n - from; });
        Check(restAt > 0 && restAt < 1000, $"...and goes on from there to its end (rest after {restAt} ms)");
        ui.DesktopPressForTest(point, false);
    }

    // W5: the page changes without a release (a wrist toggle or a command opens another page): the bob ends as soon as the new picture is drawn, when no control of its rectangle is drawn under the press.
    private static void PressBobOtherPageChange()
    {
        using var ui = PressBobWindow(TeleportMode.SpaceDrag);
        long t0 = PressBobBase;
        var tile = DashboardPanel.SpaceDragRows(ui.PanelStateNow).First(r => r.Action == DashboardAction.Bounce).Tile;
        var point = Centre(tile);
        ui.DesktopPressForTest(point, true);
        PressBobRun(ui, t0, t0 + 33);
        ui.Act(DashboardAction.Info);
        ui.RefreshPanelForTest();
        var next = ui.PanelStateNow;
        Check(next.InfoOpen && DashboardPanel.DrawnTargetAt(point, next) != tile, "The Info page opens and draws no control with the pressed row's rectangle under the press");
        Check(!ui.PressBobForTest.Active && ui.PressBobNow == PanelBob.None, "A page change with no release ends the bob when the new picture is drawn");
        ui.DesktopPressForTest(point, false);
    }
}
