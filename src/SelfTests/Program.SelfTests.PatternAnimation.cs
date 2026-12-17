// Program: self-test checks for the moving lit patterns: the pure PatternClock (steps, standing still, no jump), the pattern over time (time 0 = static, small steps, drift, both colours, cache), the reduced size, the dashboard tile redraw and the wrist clock rules, the Animate patterns setting, and the Speed setting (PatternSpeed list, saved value, Speed tile, clock rate at 50 / 100 / 300 %, no jump on a change).
using System.Drawing.Imaging;

internal static partial class Program
{
    private static void TestPatternAnimation(SelfTestContext ctx)
    {
        try
        {
            PatternClockChecks();
            PatternOverTime();
            PatternReducedSize();
            PatternDashboard();
            PatternCustomPurple(ctx);
            PatternPopChecks();
            PatternWristStep();
            PatternSetting(ctx);
            PatternSpeedChecks();
        }
        finally
        {
            LitPattern.Time = 0;
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        }
    }

    /// <summary>The red channel of every pixel (the pattern drawn from black to white gives the tone).</summary>
    private static byte[] PatternTones(Bitmap bitmap)
    {
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var tones = new byte[bitmap.Width * bitmap.Height];
            var row = new byte[bitmap.Width * 4];
            for (int y = 0; y < bitmap.Height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                for (int x = 0; x < bitmap.Width; x++) tones[y * bitmap.Width + x] = row[x * 4 + 2];
            }
            return tones;
        }
        finally { bitmap.UnlockBits(data); }
    }

    private static byte[] PatternAt(string key, int width, int height, long timeMs)
    {
        using var bitmap = LitPattern.Render(LitPattern.Seed(key), width, height, Color.Black, Color.White, timeMs);
        return PatternTones(bitmap);
    }

    private static int LargestTone(byte[] a, byte[] b)
    {
        int largest = 0;
        for (int i = 0; i < a.Length; i++) largest = Math.Max(largest, Math.Abs(a[i] - b[i]));
        return largest;
    }

    /// <summary>Pattern time one real step adds at 100%: the base rate is 1.5 x real time.</summary>
    private const long PatternStepTime = PatternClock.StepMs * 3 / 2;

    private static void PatternClockChecks()
    {
        Check(new PatternClock().Pinned == !PatternClock.Live && !PatternClock.Live, "A clock made in the self-test is pinned (pattern time stays 0)");
        var pinned = new PatternClock();
        pinned.Advance(1000, true);
        Check(!pinned.Advance(5000, true) && pinned.Time == 0, "A pinned clock never moves");

        var clock = new PatternClock { Pinned = false };
        Check(!clock.Advance(1000, true) && clock.Time == 0, "The first call only notes the time");
        Check(!clock.Advance(1060, true) && clock.Time == 0, "60 ms is less than a step: the pattern time stays");
        Check(clock.Advance(1100, true) && clock.Time == PatternStepTime, "100 ms gives one 66 ms step: 99 ms of pattern time at 100%");
        Check(!clock.Advance(1120, true) && clock.Time == PatternStepTime, "Inside a step nothing changes");

        // Stands still, and goes on from the same value: the gap while it stood still is not counted.
        long held = clock.Time;
        Check(!clock.Advance(1200, false) && !clock.Advance(60_000, false) && clock.Time == held, "Not running (Action held): the clock stands still");
        Check(!clock.Advance(61_000, true) && clock.Time == held, "The first running call after standing still does not jump");
        Check(clock.Advance(61_080, true) && clock.Time is >= 99 and <= 297 && clock.Time - held is >= PatternStepTime and <= 2 * PatternStepTime, "...and goes on from the same value");
        long before = clock.Time;
        clock.Advance(500_000, true);
        Check(clock.Time - before <= PatternClock.MaxGapMs * 3 / 2, "A stalled tick makes the clock jump by no more than the largest gap");
        Check(!clock.Advance(400_000, true) && clock.Time >= before, "A clock that goes backwards never moves it back");

        // About 15 steps a second.
        var steady = new PatternClock { Pinned = false };
        int steps = 0;
        steady.Advance(0, true);
        for (long ms = 1; ms <= 1000; ms++)
            if (steady.Advance(ms, true)) steps++;
        Check(steps == 15 && steady.Time % PatternStepTime == 0, $"One second of running gives 15 steps of 66 ms ({steps})");
    }

    private static void PatternOverTime()
    {
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        LitPattern.Time = 0;
        var seed = LitPattern.Seed("Show boundaries");
        using (var plain = LitPattern.Render(seed, 480, 58, Color.Black, Color.White))
        using (var zero = LitPattern.Render(seed, 480, 58, Color.Black, Color.White, 0))
            Check(PatternTones(plain).AsSpan().SequenceEqual(PatternTones(zero)), "Pattern time 0 is the static pattern, pixel for pixel");
        using (var again = LitPattern.Render(seed, 480, 58, Color.Black, Color.White, 12_345))
        using (var same = LitPattern.Render(seed, 480, 58, Color.Black, Color.White, 12_345))
            Check(PatternTones(again).AsSpan().SequenceEqual(PatternTones(same)), "The same seed, size and time give the same pixels");

        // Sizes of a flat tile, the big card and a wrist button, many options, many times.
        (string Key, int Width, int Height)[] shapes = [("Show boundaries", 480, 58), ("Floor bounce", 1080, 90), ("Fly", 220, 120), ("toggle:Walls", 190, 100), ("Circle", 480, 58)];
        int worstStep = 0, lowShare = 100, highShare = 0, darkest = 255, lightest = 0, minimumSpread = 255, largestPlainStep = 0;
        long toneBefore = LitPattern.ToneRenders;
        foreach (var (key, width, height) in shapes)
        {
            var previous = PatternAt(key, width, height, 0);
            for (long time = PatternClock.StepMs; time <= 60_000; time += time < 4000 ? PatternClock.StepMs * 3 : 3300)
            {
                var tones = PatternAt(key, width, height, time);
                int dark = 0;
                foreach (byte t in tones) if (t > 127) dark++;
                int share = dark * 100 / tones.Length;
                (lowShare, highShare) = (Math.Min(lowShare, share), Math.Max(highShare, share));
                (darkest, lightest) = (Math.Min(darkest, (int)tones.Min()), Math.Max(lightest, (int)tones.Max()));
                // One step (66 ms) on from the time before: only checked where the two are one step apart.
                if (time < 4000 && (time / PatternClock.StepMs) % 3 == 0)
                {
                    var next = PatternAt(key, width, height, time + PatternClock.StepMs);
                    worstStep = Math.Max(worstStep, LargestTone(tones, next));
                }
                previous = tones;
            }
            var first = PatternAt(key, width, height, 0);
            largestPlainStep = Math.Max(largestPlainStep, LargestTone(first, PatternAt(key, width, height, PatternClock.StepMs)));
            minimumSpread = Math.Min(minimumSpread, (int)LargestTone(first, PatternAt(key, width, height, 5000)));
        }
        Check(worstStep <= 8, $"One 66 ms step changes no pixel by more than a few levels (largest {worstStep} of 255)");
        Check(largestPlainStep <= 14, $"The first step away from the static pattern is as small (largest {largestPlainStep} of 255)");
        Check(minimumSpread > 40, $"After 5 s the picture clearly differs (largest change {minimumSpread} of 255 in the least moving pattern)");
        Check(darkest <= 8 && lightest >= 247, $"Both colours show at every time ({darkest} .. {lightest})");
        Check(lowShare >= 25 && highShare <= 75, $"The drop colour share stays in range at many times ({lowShare} % .. {highShare} %)");

        // Clearly differs: a good part of the pixels moved by 5 s and by 10 s, in a flat tile.
        var at0 = PatternAt("Show boundaries", 480, 58, 0);
        foreach (long seconds in new long[] { 5, 10, 20 })
        {
            var later = PatternAt("Show boundaries", 480, 58, seconds * 1000);
            int moved = 0;
            for (int i = 0; i < at0.Length; i++) if (Math.Abs(at0[i] - later[i]) > 25) moved++;
            Check(moved * 100 / at0.Length >= 4, $"After {seconds} s over 4 % of the tile's pixels changed by more than 25 levels ({moved * 100 / at0.Length} %)");
        }

        // Cache: one picture per seed and size, however many times; no new tone map for a time that was drawn already.
        LitPattern.Time = 0;
        int cachedBefore = LitPattern.CachedTones, imagesBefore = LitPattern.CachedImages;
        var animated = LitPattern.Seed("Cache probe");
        for (int i = 1; i <= 120; i++)
        {
            using var bitmap = LitPattern.Render(animated, 333, 77, Color.Black, Color.White, i * PatternClock.StepMs);
        }
        Check(LitPattern.CachedTones <= cachedBefore + 1 && LitPattern.CachedImages == imagesBefore, "120 pattern times of one tile add one tone map to the cache, not 120");
        long renders = LitPattern.ToneRenders;
        using (var once = LitPattern.Render(animated, 333, 77, Color.Black, Color.White, 120 * PatternClock.StepMs)) { }
        Check(LitPattern.ToneRenders == renders, "The picture of the time that is cached is not made again");
        Check(LitPattern.ToneRenders > toneBefore, "Moving patterns do make new tone maps");
        LitPattern.Time = 0;
    }

    private static void PatternReducedSize()
    {
        long worstMean = 0;
        int worstMax = 0;
        (string Key, int Width, int Height)[] shapes = [("Show boundaries", 480, 58), ("Floor bounce", 1080, 90), ("Fly", 220, 120), ("toggle:Walls", 190, 100)];
        foreach (var (key, width, height) in shapes)
            foreach (long time in new long[] { PatternClock.StepMs, 3000, 9000, 17_000, 31_000 })
            {
                var reduced = PatternAt(key, width, height, time);
                using var fullBitmap = LitPattern.RenderFull(LitPattern.Seed(key), width, height, Color.Black, Color.White, time);
                var full = PatternTones(fullBitmap);
                long sum = 0;
                for (int i = 0; i < full.Length; i++) sum += Math.Abs(full[i] - reduced[i]);
                worstMean = Math.Max(worstMean, sum * 100 / full.Length);
                worstMax = Math.Max(worstMax, LargestTone(full, reduced));
            }
        Check(worstMean <= 250, $"The reduced size pattern is close to the full size one (mean difference {worstMean / 100.0:0.00} of 255)");
        Check(worstMax <= 30, $"...and no pixel is far off (largest difference {worstMax} of 255)");
    }

    private static byte[] FrameBytes(Bitmap bitmap)
    {
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[data.Stride * bitmap.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            return bytes;
        }
        finally { bitmap.UnlockBits(data); }
    }

    private static void PatternDashboard()
    {
        using var ui = new MainWindow(connectOnShow: false);
        ui.SetAnimatePatternsForTest(true); // the default is off; these checks are about running animation
        var clock = ui.PatternClockForTest;
        var panel = ui.PanelForTest;
        ui.SetDesktopWatchedForTest(true); // the self-tests have no foreground window: the desktop copy counts as watched unless a check says otherwise
        try
        {
            ui.Act(DashboardAction.Settings);
            ui.Act(DashboardAction.PickCenterColor);
            var pickerState = ui.PanelStateNow;
            panel.Render(pickerState);
            Check(panel.HasLitTiles && panel.LitTileCount >= 2, $"The Accent color page has lit tiles to animate ({panel.LitTileCount})");
            var animateRow = DashboardPanel.ColorPickerRows(pickerState).First(row => row.Action == DashboardAction.AnimatePatterns).Tile;

            // Pinned (the self-tests' default): the pattern time stays 0 and nothing is redrawn.
            ui.StepPatternsForTest(1_000_000, false);
            ui.StepPatternsForTest(1_000_500, false);
            Check(clock.Time == 0 && LitPattern.Time == 0 && ui.PatternRedrawsNow == 0, "A pinned clock redraws nothing and the pattern time stays 0");

            clock.Pinned = false;
            long tones = LitPattern.ToneRenders;
            long now = 2_000_000;
            ui.StepPatternsForTest(now, false);
            var start = FrameBytes(panel.Frame);
            for (int i = 1; i <= 200; i++) ui.StepPatternsForTest(now + i * 5, false);
            Check(ui.PatternRedrawsNow is >= 14 and <= 15, $"One second of ticks redraws the lit tiles at most 15 times ({ui.PatternRedrawsNow})");
            Check(LitPattern.Time == clock.Time && clock.Time > 0, "The pattern time follows the clock");
            Check(LitPattern.ToneRenders - tones <= (ui.PatternRedrawsNow) * panel.LitTileCount, "A redraw makes one tone map per lit tile at most");

            // Only the lit tiles changed, and the redraw equals a full render at that time.
            var moved = FrameBytes(panel.Frame);
            int changedOutside = 0, changedInside = 0, stride = BitmapStride(panel.Frame);
            var litBounds = LitBoundsOfPicker(pickerState);
            for (int y = 0; y < panel.Frame.Height; y++)
                for (int x = 0; x < panel.Frame.Width; x++)
                {
                    int at = y * stride + x * 4;
                    if (start[at] == moved[at] && start[at + 1] == moved[at + 1] && start[at + 2] == moved[at + 2]) continue;
                    if (litBounds.Any(b => b.Contains(x, y))) changedInside++; else changedOutside++;
                }
            Check(changedInside > 300 && changedOutside == 0, $"The redraw changes pixels only inside the lit tiles (inside {changedInside}, outside {changedOutside})");
            Check(litBounds.Contains(animateRow), "The Animate patterns tile is one of the lit tiles");
            var partial = FrameBytes(panel.Frame);
            panel.Render(pickerState);
            Check(partial.AsSpan().SequenceEqual(FrameBytes(panel.Frame)), "Drawing the lit tiles again gives the same picture as a full render at that time (clean corners)");

            // Switch off: no redraw, the clock stands still and the pattern time is 0 again.
            int redraws = ui.PatternRedrawsNow;
            long toneNow = LitPattern.ToneRenders;
            ui.Act(DashboardAction.AnimatePatterns);
            Check(!ui.PanelStateNow.AnimatePatterns && !ui.SettingsNow.AnimatePatterns, "The Animate patterns switch turns the setting off");
            long timeOff = clock.Time;
            for (int i = 1; i <= 100; i++) ui.StepPatternsForTest(now + 2000 + i * 5, false);
            Check(ui.PatternRedrawsNow == redraws && LitPattern.ToneRenders == toneNow && clock.Time == timeOff && LitPattern.Time == 0, "Animation off: no redraw, no tone map, the clock stands still and the pattern is the static one");
            ui.Act(DashboardAction.AnimatePatterns);
            Check(ui.PanelStateNow.AnimatePatterns, "The switch turns it on again");

            // Action held: stands still, goes on from the same value.
            long stillAt = clock.Time;
            redraws = ui.PatternRedrawsNow;
            now += 10_000;
            for (int i = 0; i < 100; i++) ui.StepPatternsForTest(now + i * 5, true);
            Check(clock.Time == stillAt && ui.PatternRedrawsNow == redraws, "Action held: the clock and the tiles stand still");
            ui.StepPatternsForTest(now + 600, false);
            Check(clock.Time == stillAt && ui.PatternRedrawsNow == redraws, "Action let go: no jump on the first tick");
            ui.StepPatternsForTest(now + 700, false);
            Check(clock.Time >= stillAt + PatternClock.StepMs && clock.Time <= stillAt + 2 * PatternClock.StepMs, "...it goes on from the same value");

            // Panel hidden: nothing is drawn and the clock stands still (nothing visible to move).
            redraws = ui.PatternRedrawsNow;
            tones = LitPattern.ToneRenders;
            stillAt = clock.Time;
            ui.SetPanelHiddenForTest(true);
            for (int i = 0; i < 100; i++) ui.StepPatternsForTest(now + 1000 + i * 5, false);
            Check(ui.PatternRedrawsNow == redraws && LitPattern.ToneRenders == tones && clock.Time == stillAt, "Panel hidden: no redraw, no tone map, the clock stands still");
            ui.SetPanelHiddenForTest(false);
            Check(!MainWindow.PanelVisible(true, false, () => false) && MainWindow.PanelVisible(true, true, () => false) && MainWindow.PanelVisible(true, false, () => true), "A connected panel is visible with the dashboard open or the window shown only");

            // Panel hidden also covers the VR side and the watched desktop window.
            ui.SetVrSeesPanelForTest(true);
            ui.SetPanelHiddenForTest(true);
            for (int i = 0; i < 100; i++) ui.StepPatternsForTest(now + 1500 + i * 5, false);
            Check(ui.PatternRedrawsNow == redraws && clock.Time == stillAt, "Panel hidden: neither the VR side nor a watched desktop window draws");
            ui.SetPanelHiddenForTest(false);
            ui.SetVrSeesPanelForTest(null);

            // Who sees the panel: only a dashboard open on this app's tab (it is uploaded then) or a watched desktop window.
            // The desktop rule as a table: visible, not minimized, and active or the mouse over the picture (bits 1, 2, 4, 8 = visible, minimized, active, pointer over; true only for 5, 9 and 13).
            var watchedRows = Enumerable.Range(0, 16).Where(bits => MainWindow.DesktopWatched((bits & 1) != 0, (bits & 2) != 0, (bits & 4) != 0, (bits & 8) != 0)).ToArray();
            Check(watchedRows.SequenceEqual([5, 9, 13]), $"The desktop copy counts as watched only when visible, not minimized and active or under the mouse (true for rows {string.Join(", ", watchedRows)} of 16)");
            Check(MainWindow.VrUploadsPanel(true, true, true, false) && MainWindow.VrUploadsPanel(true, true, false, true) && !MainWindow.VrUploadsPanel(true, true, false, false) &&
                !MainWindow.VrUploadsPanel(false, true, true, true) && !MainWindow.VrUploadsPanel(true, false, true, true), "The VR side counts only with the dashboard open, available, and this app's tab active (or its keyboard open)");
            ui.SetDesktopWatchedForTest(false);
            ui.SetVrSeesPanelForTest(false); // the dashboard is open on another app's tab
            long step = now + 20_000;
            ui.StepPatternsForTest(step, false);
            redraws = ui.PatternRedrawsNow;
            int invalidates = ui.AnimationInvalidatesNow;
            stillAt = clock.Time;
            tones = LitPattern.ToneRenders;
            for (int i = 1; i <= 100; i++) ui.StepPatternsForTest(step + i * 5, false);
            Check(ui.PatternRedrawsNow == redraws && LitPattern.ToneRenders == tones && clock.Time == stillAt && ui.AnimationInvalidatesNow == invalidates,
                "Dashboard open on another tab, desktop not watched: no lit redraw, no tone map, no desktop invalidate, the clock stands still");
            ui.SetVrSeesPanelForTest(true); // this app's tab is active
            ui.StepPatternsForTest(step + 1000, false);
            for (int i = 1; i <= 200; i++) ui.StepPatternsForTest(step + 1000 + i * 5, false);
            Check(ui.PatternRedrawsNow >= redraws + 13 && ui.AnimationInvalidatesNow == invalidates, $"Own tab active: the lit tiles are redrawn ({ui.PatternRedrawsNow - redraws} in a second) and the unwatched desktop control is left alone");

            // The desktop window is shown but not watched, the dashboard closed: nothing is drawn, nothing is invalidated.
            ui.SetVrSeesPanelForTest(false);
            redraws = ui.PatternRedrawsNow;
            stillAt = clock.Time;
            for (int i = 1; i <= 100; i++) ui.StepPatternsForTest(step + 3000 + i * 5, false);
            Check(ui.PatternRedrawsNow == redraws && clock.Time == stillAt && ui.AnimationInvalidatesNow == invalidates, "Desktop window not watched and no dashboard: no redraw and no desktop invalidate");

            // Watched again: the very next tick repaints the whole control once (the steps drawn for VR only never reached it), then the steps invalidate only the lit tiles.
            ui.SetVrSeesPanelForTest(true);
            ui.StepPatternsForTest(step + 5000, false);
            for (int i = 1; i <= 40; i++) ui.StepPatternsForTest(step + 5000 + i * 5, false); // VR only
            int beforeWatch = ui.AnimationInvalidatesNow;
            ui.SetDesktopWatchedForTest(true);
            ui.StepPatternsForTest(step + 5000 + 40 * 5, false); // same time: no new step, only the catch-up
            Check(ui.AnimationInvalidatesNow == beforeWatch + 1, "Watched again: the desktop control is repainted once on the next tick");
            Check(ui.LitInvalidatedNow.Count == 1 && ui.LitInvalidatedNow[0].Size == ui.ScreenSizeNow, "...as one rectangle: the whole control");
            ui.StepPatternsForTest(step + 5000 + 40 * 5, false);
            Check(ui.AnimationInvalidatesNow == beforeWatch + 1, "...and not again while nothing moved");
            var caughtUp = FrameBytes(panel.Frame);
            panel.Render(pickerState);
            Check(caughtUp.AsSpan().SequenceEqual(FrameBytes(panel.Frame)), "The panel picture after steps drawn for VR only equals a full render at that time (no stale lit tile)");

            // Partial invalidation: only the lit tile rectangles, scaled to the control and padded by 2 px.
            ui.StepPatternsForTest(step + 9000, false);
            int partialBefore = ui.AnimationInvalidatesNow;
            for (int i = 1; i <= 40; i++) ui.StepPatternsForTest(step + 9000 + i * 5, false);
            var tiles = new List<Rectangle>();
            panel.CopyLitBounds(tiles);
            var screenSize = ui.ScreenSizeNow;
            float sx = screenSize.Width / (float)DashboardPanel.Width, sy = screenSize.Height / (float)DashboardPanel.Height;
            bool matches = ui.LitInvalidatedNow.Count == tiles.Count && tiles.Count > 0;
            long area = 0;
            for (int i = 0; matches && i < tiles.Count; i++)
            {
                var tile = tiles[i];
                var expected = Rectangle.FromLTRB((int)MathF.Floor(tile.Left * sx) - 2, (int)MathF.Floor(tile.Top * sy) - 2, (int)MathF.Ceiling(tile.Right * sx) + 2, (int)MathF.Ceiling(tile.Bottom * sy) + 2);
                matches &= ui.LitInvalidatedNow[i] == expected;
                area += (long)expected.Width * expected.Height;
            }
            Check(ui.AnimationInvalidatesNow > partialBefore && matches, $"A step invalidates one padded rectangle per lit tile ({ui.LitInvalidatedNow.Count} of {tiles.Count} tiles)");
            Check(screenSize.IsEmpty || area < (long)screenSize.Width * screenSize.Height, "...and together they are smaller than the whole control");
            ui.SetVrSeesPanelForTest(null);
            ui.SetDesktopWatchedForTest(true);

            // A page with no lit tile: nothing to animate.
            var plain = pickerState with { SettingsOpen = false, CenterColorPickerOpen = false, InfoOpen = true };
            panel.Render(plain);
            Check(!panel.HasLitTiles && !panel.AnimateLit(), "A page without a lit tile has nothing to animate");
            redraws = ui.PatternRedrawsNow;
            tones = LitPattern.ToneRenders;
            stillAt = clock.Time;
            for (int i = 0; i < 100; i++) ui.StepPatternsForTest(now + 2000 + i * 5, false);
            Check(ui.PatternRedrawsNow == redraws && LitPattern.ToneRenders == tones && clock.Time == stillAt, "No lit tile shown: no redraw, no tone map, the clock stands still");

            // Wrist menu: the clock runs for a lit wrist button, not while Action is held, not while the menu is hidden or has nothing lit.
            ui.SetWristLitForTest(true);
            stillAt = clock.Time;
            for (int i = 0; i < 100; i++) ui.StepPatternsForTest(now + 3000 + i * 5, true);
            Check(clock.Time == stillAt, "Wrist menu: Action held, the clock stands still");
            ui.StepPatternsForTest(now + 3600, false);
            for (int i = 1; i <= 100; i++) ui.StepPatternsForTest(now + 3600 + i * 5, false);
            Check(clock.Time >= stillAt + 6 * PatternClock.StepMs && ui.PatternRedrawsNow == redraws, "Wrist menu shown with a lit button: the clock runs (and no dashboard tile is drawn)");
            ui.SetWristLitForTest(false);
            stillAt = clock.Time;
            for (int i = 0; i < 100; i++) ui.StepPatternsForTest(now + 5000 + i * 5, false);
            Check(clock.Time == stillAt, "Wrist menu hidden or nothing lit: the clock stands still");

            // Only the wrist info bar shown (nothing else lit): the clock runs too, and stops when the bar is hidden.
            ui.SetWristInfoLitForTest(true);
            ui.StepPatternsForTest(now + 6000, false);
            stillAt = clock.Time;
            for (int i = 1; i <= 100; i++) ui.StepPatternsForTest(now + 6000 + i * 5, false);
            bool barRuns = clock.Time >= stillAt + 6 * PatternClock.StepMs;
            ui.SetWristInfoLitForTest(false);
            stillAt = clock.Time;
            for (int i = 0; i < 100; i++) ui.StepPatternsForTest(now + 7000 + i * 5, false);
            Check(barRuns && clock.Time == stillAt, "Only the wrist info bar shown: the pattern clock runs; bar hidden: it stands still");
        }
        finally { LitPattern.Time = 0; }

        var lit = WristLayout.Create(["SpaceDrag", "Flight", "toggle:Walls", "toggle:Boundaries"], 4, 1, null);
        var none = new WristToggleState(0, null);
        var walls = new WristToggleState(WristToggleState.Bit(WristToggle.Walls), null);
        Check(!WristMenu.AnyLit(TeleportMode.Teleport, lit, null, none), "The wrist menu has nothing lit when no button is selected");
        Check(WristMenu.AnyLit(TeleportMode.Flight, lit, null, none) && WristMenu.AnyLit(TeleportMode.Teleport, lit, null, walls), "The wrist menu has a lit button for a selected mode or a toggle that is on");
    }

    /// <summary>The custom pattern pages draw in the fixed purple: a lit tile redrawn by AnimateLit stays purple (not the user's accent) and the user's colours are back afterwards.</summary>
    private static void PatternCustomPurple(SelfTestContext ctx)
    {
        using var ui = new MainWindow(connectOnShow: false);
        var panel = ui.PanelForTest;
        InterfaceStyle.SetAccent(0x6000FF);
        try
        {
            var state = ctx.Panel with
            {
                Mode = TeleportMode.Custom,
                PlaySpaceCenterColor = 0x6000FF,
                AccentColor2 = null,
                Custom = new CustomEditorState(false, false, true, 0, 1000, Names: ["Test pattern"], Selected: -1)
            };
            LitPattern.Time = 20_000;
            panel.Render(state);
            Check(panel.HasLitTiles && DashboardPanel.CustomRows(state.Custom).Any(row => row.Action == DashboardAction.LockHeight && row.On), "The custom record page has a lit 'Lock drag height' tile");
            var full = FrameBytes(panel.Frame);
            LitPattern.Time = 25_000;
            Check(panel.AnimateLit(), "The custom page's lit tiles are drawn again");
            var stepped = FrameBytes(panel.Frame);
            panel.Render(state);
            Check(stepped.AsSpan().SequenceEqual(FrameBytes(panel.Frame)) && !stepped.AsSpan().SequenceEqual(full),
                "A lit tile of the custom pattern page redrawn by AnimateLit is purple again (the same picture as a full render)");
            Check(InterfaceStyle.Accent == Color.FromArgb(0xff, 0x60, 0x00, 0xff) && InterfaceStyle.Accent2IsAuto, "AnimateLit puts the user's accent back after the purple tiles");
        }
        finally
        {
            LitPattern.Time = 0;
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        }
    }

    /// <summary>Only the wrist is lit for a while: the clock runs but the dashboard picture is not drawn. When the panel is seen again it is drawn at once (inside the same step), not up to one step late.</summary>
    private static void PatternPopChecks()
    {
        using var ui = new MainWindow(connectOnShow: false);
        ui.SetAnimatePatternsForTest(true); // the default is off; these checks are about running animation
        var clock = ui.PatternClockForTest;
        var panel = ui.PanelForTest;
        try
        {
            ui.Act(DashboardAction.Settings);
            ui.Act(DashboardAction.PickCenterColor);
            panel.Render(ui.PanelStateNow);
            Check(panel.HasLitTiles && panel.LitDrawnTime == LitPattern.Time, "A full render records the pattern time its lit tiles were drawn with");
            ui.SetDesktopWatchedForTest(false);
            ui.SetVrSeesPanelForTest(false);
            ui.SetWristLitForTest(true);
            clock.Pinned = false;
            long now = 3_000_000;
            ui.StepPatternsForTest(now, false);
            int redraws = ui.PatternRedrawsNow;
            for (int i = 1; i <= 200; i++) ui.StepPatternsForTest(now + i * 5, false);
            Check(clock.Time > 0 && LitPattern.Time == clock.Time && ui.PatternRedrawsNow == redraws && panel.LitDrawnTime != LitPattern.Time,
                $"Only the wrist lit, panel not seen: the clock runs ({clock.Time}) and the dashboard is not drawn ({ui.PatternRedrawsNow - redraws} redraws)");
            // The dashboard opens on this app's tab, and the tick falls inside the same 66 ms step (the clock does not move): the picture is brought up to the clock once.
            ui.SetVrSeesPanelForTest(true);
            ui.DashboardDirtyForTest(false);
            long same = now + 1000;
            long timeBefore = clock.Time;
            ui.StepPatternsForTest(same, false);
            Check(clock.Time == timeBefore && ui.PatternRedrawsNow == redraws + 1 && ui.DashboardDirtyForTest() && panel.LitDrawnTime == LitPattern.Time,
                $"Panel seen again inside one step: exactly one redraw ({ui.PatternRedrawsNow - redraws}), the picture is uploaded again and shows the clock's time ({panel.LitDrawnTime} of {LitPattern.Time})");
            ui.DashboardDirtyForTest(false);
            ui.StepPatternsForTest(same, false);
            ui.StepPatternsForTest(same, false);
            Check(ui.PatternRedrawsNow == redraws + 1 && !ui.DashboardDirtyForTest(), "A second tick in the same step adds no redraw (no retry loop)");
            // A pinned clock (self-tests, previews) keeps the pattern time at 0: nothing to catch up.
            clock.Pinned = true;
            ui.StepPatternsForTest(same + 5000, false);
            Check(ui.PatternRedrawsNow == redraws + 1, "A pinned clock never makes the dashboard redraw");
        }
        finally
        {
            LitPattern.Time = 0;
            ui.SetDesktopWatchedForTest(null);
            ui.SetVrSeesPanelForTest(null);
        }
    }

    private static void PatternWristStep()
    {
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        string?[] slots = ["SpaceDrag", "Flight", "Teleport", "Circle", "toggle:Walls", "toggle:Boundaries", "toggle:IdleBobbing", null];
        var small = WristLayout.Create(slots, 4, 2, null);
        string?[] bigSlots = new string?[100];
        Array.Copy(slots, bigSlots, slots.Length);
        var big = WristLayout.Create(bigSlots, 10, 10, null);
        var toggles = new WristToggleState(WristToggleState.Bit(WristToggle.Walls) | WristToggleState.Bit(WristToggle.IdleBobbing), null);
        try
        {
            foreach (var (name, layout, outline) in new[] { ("4 x 2", small, false), ("4 x 2 with frame overlays", small, true), ("10 x 10 (scaled upload)", big, false) })
            {
                using var cache = new WristPanelCache();
                LitPattern.Time = 0;
                var first = WristMenu.Render(TeleportMode.Flight, layout, null, !outline, toggles, cache: cache);
                var plain = WristMenu.Render(TeleportMode.Flight, layout, null, !outline, toggles);
                Check(first.AsSpan().SequenceEqual(plain), $"Wrist {name}: a render that fills the cache gives the same pixels as one without");
                Check(cache.CanStep && cache.LitCount == 3, $"Wrist {name}: the cache knows its 3 lit buttons ({cache.LitCount})");
                Check(WristMenu.RenderLitStep(cache)!.AsSpan().SequenceEqual(plain), $"Wrist {name}: a step at time 0 equals the static panel");
                foreach (long time in new long[] { 66, 5000, 12_000, 19_998 })
                {
                    LitPattern.Time = time;
                    var step = WristMenu.RenderLitStep(cache)!;
                    var full = WristMenu.Render(TeleportMode.Flight, layout, null, !outline, toggles);
                    Check(step.AsSpan().SequenceEqual(full), $"Wrist {name}: drawing only the lit buttons at {time} ms equals a full render");
                }
                var again = WristMenu.RenderLitStep(cache)!;
                Check(ReferenceEquals(again, cache.Pixels), $"Wrist {name}: a step patches the cached pixels in place");
            }
            using var none = new WristPanelCache();
            WristMenu.Render(TeleportMode.Custom, small, null, true, default, cache: none);
            Check(!none.CanStep && WristMenu.RenderLitStep(none) is null, "A wrist panel with nothing lit has nothing to step");
        }
        finally { LitPattern.Time = 0; }
    }

    private static int BitmapStride(Bitmap bitmap)
    {
        var data = bitmap.LockBits(new Rectangle(0, 0, 1, 1), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int stride = data.Stride;
        bitmap.UnlockBits(data);
        return stride;
    }

    /// <summary>The bounds of the lit tiles of the Accent color page: its on switch rows.</summary>
    private static List<Rectangle> LitBoundsOfPicker(PanelState state) =>
        DashboardPanel.ColorPickerRows(state).Where(row => row.Kind == RowKind.Switch && row.On).Select(row => row.Tile).ToList();

    private static void PatternSetting(SelfTestContext ctx)
    {
        Check(!new AppSettings().AnimatePatterns && !AppSettings.FreshDefaults.AnimatePatterns, "Animate patterns is off by default");
        string path = Path.Combine(Path.GetTempPath(), $"ovr-animate-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            File.WriteAllText(path, "{}");
            Check(!file.Load().AnimatePatterns, "A settings file without the value means off");
            file.Save(new AppSettings { AnimatePatterns = false });
            Check(!file.Load().AnimatePatterns, "Off survives a reload");
            file.Save(new AppSettings { AnimatePatterns = true });
            Check(file.Load().AnimatePatterns, "On survives a reload");
        }
        finally
        {
            foreach (var leftover in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(path) + "*").Append(path))
                try { File.Delete(leftover); } catch (IOException) { }
        }
        using var ui = new MainWindow(connectOnShow: false);
        Check(!ui.PanelStateNow.AnimatePatterns && !ui.SettingsNow.AnimatePatterns, "The main window starts with animation off");
        ui.Act(DashboardAction.Settings);
        ui.Act(DashboardAction.PickCenterColor);
        var state = ui.PanelStateNow;
        Check(HasTarget(state, DashboardAction.AnimatePatterns) && ClickCentreGives(state, DashboardAction.AnimatePatterns), "The Animate patterns switch is on the Accent color page and a click on it hits it");
        ui.Act(DashboardAction.AnimatePatterns);
        Check(ui.SettingsNow.AnimatePatterns, "Clicking the switch saves on");
        ui.Act(DashboardAction.AnimatePatterns);
        Check(!ui.SettingsNow.AnimatePatterns, "Clicking the switch again saves off");
    }

    /// <summary>Real time one step apart: the pattern time the clock reaches after <paramref name="seconds"/> of 5 ms ticks at <paramref name="percent"/>, and how many pictures were due.</summary>
    private static (long Time, int Pictures) RunPatternClock(PatternClock clock, ref long now, int seconds, int percent)
    {
        int pictures = 0;
        for (int i = 0; i < seconds * 200; i++)
        {
            now += 5;
            if (clock.Advance(now, true, percent)) pictures++;
        }
        return (clock.Time, pictures);
    }

    private static void PatternSpeedChecks()
    {
        // The pure list: default, snap, next with the wrap.
        Check(new AppSettings().PatternSpeedPercent == 100 && PatternSpeed.Default == 100, "The pattern speed is 100% by default");
        Check(PatternSpeed.Values.SequenceEqual([50, 75, 100, 150, 200, 300]), "The allowed speeds are 50, 75, 100, 150, 200 and 300");
        Check(PatternSpeed.Snap(110) == 100 && PatternSpeed.Snap(130) == 150 && PatternSpeed.Snap(0) == 50 && PatternSpeed.Snap(-5) == 50 && PatternSpeed.Snap(1000) == 300 && PatternSpeed.Snap(200) == 200, "A speed that is not allowed snaps to the nearest one");
        int[] order = [50, 75, 100, 150, 200, 300, 50];
        Check(Enumerable.Range(0, 6).All(i => PatternSpeed.Next(order[i]) == order[i + 1]) && PatternSpeed.Next(120) == 150, "Next steps through the list and 300 wraps to 50");

        // Saved setting: missing = 100, snapped on load, round trip.
        string path = Path.Combine(Path.GetTempPath(), $"ovr-speed-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            File.WriteAllText(path, "{}");
            Check(file.Load().PatternSpeedPercent == 100, "A settings file without the speed means 100%");
            File.WriteAllText(path, "{\"PatternSpeedPercent\": 120}");
            Check(file.Load().PatternSpeedPercent == 75, "A speed in an old file that is not allowed is converted and snapped on load (120 -> 80 -> 75)");
            file.Save(new AppSettings { PatternSpeedPercent = 300 });
            Check(file.Load().PatternSpeedPercent == 300, "The speed survives a reload");

            // Old scale (no marker): converted once, new = old x 2 / 3 snapped; a file the app wrote is not converted again.
            int[] olds = [150, 300, 200, 100, 75, 50], news = [100, 200, 150, 75, 50, 50];
            for (int i = 0; i < olds.Length; i++)
            {
                File.WriteAllText(path, "{\"PatternSpeedPercent\": " + olds[i] + "}");
                var loaded = file.Load();
                Check(loaded.PatternSpeedPercent == news[i], $"An old file with {olds[i]}% becomes {news[i]}% (same real speed)");
                file.Save(loaded);
                Check(file.Load().PatternSpeedPercent == news[i], $"{news[i]}% saved by the new version is not converted again");
            }
            File.WriteAllText(path, "{\"PatternSpeedPercent\": 150, \"PatternSpeedRescaled\": true}");
            Check(file.Load().PatternSpeedPercent == 150, "A file with the marker keeps its speed");
            File.WriteAllText(path, "{\"AnimatePatterns\": true}");
            Check(file.Load().PatternSpeedPercent == 100, "An old file without the speed means the new default 100%");
        }
        finally
        {
            foreach (var leftover in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(path) + "*").Append(path))
                try { File.Delete(leftover); } catch (IOException) { }
        }

        // The Speed tile: on the page, hit, cycle, disabled while animation is off, saved at once.
        using var ui = new MainWindow(connectOnShow: false);
        ui.SetAnimatePatternsForTest(true); // the default is off; the tile answers only while animation is on
        ui.Act(DashboardAction.Settings);
        ui.Act(DashboardAction.PickCenterColor);
        var state = ui.PanelStateNow;
        var rows = DashboardPanel.ColorPickerRows(state);
        var animate = rows.First(row => row.Action == DashboardAction.AnimatePatterns);
        var speed = rows.First(row => row.Action == DashboardAction.PatternSpeed);
        Check(speed.Kind == RowKind.Choice && speed.Label == "Speed" && speed.Value == "100%" && speed.Enabled, "The Speed tile is a choice tile showing 100%");
        Check(animate.Tile == DashboardPanel.CardHalf(new(16, DashboardPanel.CardTop, DashboardPanel.WideCardWidth, DashboardPanel.CardHeightFor(6)), 5, false) && animate.Kind == RowKind.Switch, "The Animate patterns switch is the left half of the Color card's last row");
        Check(speed.Tile == DashboardPanel.CardHalf(new(16, DashboardPanel.CardTop, DashboardPanel.WideCardWidth, DashboardPanel.CardHeightFor(6)), 5, true), "The Speed tile is the right half of that row");
        Check(speed.Tile.Bottom + DashboardPanel.CardBottomPad < 714, "The Color card ends above the footer");
        Check(HasTarget(state, DashboardAction.PatternSpeed) && ClickCentreGives(state, DashboardAction.PatternSpeed) && ClickCentreGives(state, DashboardAction.AnimatePatterns), "A click on the centre of the Speed tile and of the switch hits them");
        foreach (int expected in new[] { 150, 200, 300, 50, 75, 100 })
        {
            ui.Act(DashboardAction.PatternSpeed);
            Check(ui.PanelStateNow.PatternSpeedPercent == expected && ui.SettingsNow.PatternSpeedPercent == expected, $"Clicking Speed goes to {expected}% and saves at once");
        }
        Check(DashboardPanel.ColorPickerRows(ui.PanelStateNow).First(row => row.Action == DashboardAction.PatternSpeed).Value == "100%", "The tile shows the saved speed");
        ui.Act(DashboardAction.PatternSpeed);
        ui.Act(DashboardAction.AnimatePatterns);
        var off = ui.PanelStateNow;
        Check(!DashboardPanel.ColorPickerRows(off).First(row => row.Action == DashboardAction.PatternSpeed).Enabled && !HasTarget(off, DashboardAction.PatternSpeed), "Animation off: the Speed tile is greyed and does not answer");
        ui.Act(DashboardAction.PatternSpeed);
        Check(ui.SettingsNow.PatternSpeedPercent == 150, "...and an action sent to it changes nothing");
        ui.Act(DashboardAction.AnimatePatterns);

        // The clock: rate, redraw rate, no jump, never backward, max gap.
        long now = 5_000_000;
        var rates = new Dictionary<int, (long Time, int Pictures)>();
        foreach (int percent in PatternSpeed.Values)
        {
            var clock = new PatternClock { Pinned = false };
            clock.Advance(now, true, percent);
            rates[percent] = RunPatternClock(clock, ref now, 10, percent);
        }
        Check(Math.Abs(rates[100].Time - 15_000) <= 2 * PatternStepTime && rates[100].Time % PatternStepTime == 0, $"100%: ten seconds move the pattern fifteen seconds (1.5 x), in whole steps ({rates[100].Time} ms)");
        Check(Math.Abs(rates[50].Time - 7_500) <= 2 * PatternStepTime && Math.Abs(rates[300].Time - 45_000) <= 4 * PatternStepTime && Math.Abs(rates[150].Time - 22_500) <= 3 * PatternStepTime, $"50% moves half and 300% three times as far as 100% ({rates[50].Time}, {rates[150].Time}, {rates[300].Time} ms)");
        Check(PatternSpeed.Values.All(p => rates[p].Pictures is >= 148 and <= 152), "The number of new pictures in real time is the same at every speed (15 a second)");

        var changing = new PatternClock { Pinned = false };
        changing.Advance(now, true, 100);
        RunPatternClock(changing, ref now, 2, 100);
        long worstJump = 0, last = changing.Time;
        bool backward = false;
        int[] sequence = [300, 50, 300, 75, 200, 50, 100];
        foreach (int percent in sequence)
            for (int i = 0; i < 100; i++)
            {
                now += 5;
                changing.Advance(now, true, percent);
                if (i == 0) worstJump = Math.Max(worstJump, changing.Time - last);
                backward |= changing.Time < last;
                last = changing.Time;
            }
        Check(!backward, "A speed change never moves the pattern backward");
        Check(worstJump <= PatternStepTime * 3, $"The tick of a speed change adds one step at most ({worstJump} ms)");

        var hop = new PatternClock { Pinned = false };
        long hopAt = 1000;
        hop.Advance(hopAt, true, 100);
        hop.Advance(hopAt += PatternClock.StepMs, true, 100);
        long beforeHop = hop.Time;
        hop.Advance(hopAt += PatternClock.StepMs, true, 300);
        Check(hop.Time - beforeHop == PatternStepTime, "The tick where the speed changes from 100% to 300% still adds a 100% step");

        var gap = new PatternClock { Pinned = false };
        gap.Advance(now, true, 300);
        gap.Advance(now + 60_000, true, 300);
        Check(gap.Time <= PatternClock.MaxGapMs * 9 / 2, $"A stalled tick adds at most the max gap, also at 300% ({gap.Time} ms)");
        var still = new PatternClock { Pinned = false };
        still.Advance(now, true, 300);
        still.Advance(now + 200, true, 300);
        long stillAt = still.Time;
        Check(!still.Advance(now + 5_000, false, 300) && !still.Advance(now + 9_000, false, 50) && still.Time == stillAt, "Not running: the clock stands still at any speed");
        Check(!new PatternClock { Pinned = true }.Advance(now, true, 300), "A pinned clock stays still at any speed");
    }
}
