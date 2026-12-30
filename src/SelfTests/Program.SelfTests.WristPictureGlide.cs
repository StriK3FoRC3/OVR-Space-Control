// Program: self-test of the wrist layout editor picture's 300 ms glide: the law over all grid sizes, the live window and the drawing.
internal static partial class Program
{
    private static void TestWristPictureGlide(SelfTestContext ctx)
    {
        WristGlideLawChecks();
        WristGlideAimChecks();
        WristGlideLiveChecks();
        WristGlideDrawChecks(ctx.WristPage with { WristLayoutOpen = true });
    }

    private static RectangleF WristRest(int columns, int rows) => DashboardPanel.WristPicture(columns, rows);

    private static float[] Edges(RectangleF r) => [r.Left, r.Top, r.Right, r.Bottom];

    private static bool EdgesWithin(RectangleF a, RectangleF b, float tolerance) => Edges(a).Zip(Edges(b)).All(edge => Math.Abs(edge.First - edge.Second) <= tolerance);

    private static void WristGlideLawChecks()
    {
        const int ms = WristPictureGlide.GlideMs;
        var menuCard = DashboardPanel.WristEditorGeometryFor(1, 1).MenuCard;
        var inner = Rectangle.FromLTRB(menuCard.X + 14, 334, menuCard.Right - 14, 690);
        var sizes = Enumerable.Range(1, WristLayout.MaxColumns).SelectMany(columns => Enumerable.Range(1, WristLayout.MaxRows).Select(rows => (Columns: columns, Rows: rows))).ToArray();
        var rests = sizes.Select(size => WristRest(size.Columns, size.Rows)).ToArray();
        // Inside the card, with a size, and never in the corner of the card's title.
        bool Fits(RectangleF r) => r.Left >= inner.Left - .01f && r.Top >= inner.Top - .01f && r.Right <= inner.Right + .01f && r.Bottom <= inner.Bottom + .01f &&
            r.Width > 0 && r.Height > 0 && !(r.Left < DashboardPanel.WristPictureBesideLeft - .01f && r.Top < DashboardPanel.WristPictureTop - .01f);

        RectangleF flat = WristRest(4, 2), one = WristRest(1, 1);
        var half = WristPictureGlide.At(flat, one, 150);
        Check(ms == 300 && WristPictureGlide.At(flat, one, 0) == flat && WristPictureGlide.At(flat, one, ms) == one && WristPictureGlide.At(flat, one, 10000) == one &&
            flat != one && Edges(half).Select((edge, i) => Math.Abs(edge - (Edges(flat)[i] + (Edges(one)[i] - Edges(flat)[i]) * .875f))).All(off => off < .001f),
            $"The wrist picture's glide starts on the old place, ends on the new one after 300 ms and is 7/8 of the way at half time ({flat} to {one}: {half})");

        var pairs = new[] { ((4, 4), (5, 4)), ((5, 4), (4, 4)), ((4, 6), (4, 5)), ((1, 1), (10, 10)), ((10, 1), (1, 10)), ((1, 10), (10, 1)), ((4, 2), (1, 1)) };
        var back = new List<string>();
        var jumps = new List<string>();
        foreach (var (a, b) in pairs)
        {
            RectangleF from = WristRest(a.Item1, a.Item2), to = WristRest(b.Item1, b.Item2);
            float[] start = Edges(from), end = Edges(to), last = start;
            for (int at = 1; at <= ms; at++)
            {
                float[] now = Edges(WristPictureGlide.At(from, to, at));
                for (int i = 0; i < 4; i++)
                {
                    float way = end[i] - start[i], step = now[i] - last[i];
                    if (way == 0 ? Math.Abs(step) > .001f : step * Math.Sign(way) < -.001f) back.Add($"{a}>{b} edge {i} at {at}");
                    if (Math.Abs(step) > 6 * Math.Abs(way) / ms + .01f) jumps.Add($"{a}>{b} edge {i} at {at}: {step}");
                }
                last = now;
            }
        }
        Check(back.Count == 0, "Every edge of the gliding wrist picture only ever moves towards its target: " + string.Join(", ", back.Take(5)));
        Check(jumps.Count == 0, "The gliding wrist picture never jumps (no edge faster than 6 times its way in 300 ms): " + string.Join(", ", jumps.Take(5)));

        // Around the title's corner: the edge that waits (left one way, top the other) stands still until 150 ms and then starts softly.
        RectangleF beside = WristRest(4, 4), under = WristRest(5, 4);
        foreach (var (from, to, edge) in new[] { (beside, under, 0), (under, beside, 1) })
        {
            float way = Edges(to)[edge] - Edges(from)[edge];
            float Gone(int at) => (Edges(WristPictureGlide.At(from, to, at))[edge] - Edges(from)[edge]) / way;
            Check(way != 0 && Math.Abs(Gone(150)) < .001f && Gone(166) is > 0 and < .05f && Math.Abs(Gone(225) - .5f) < .001f && Math.Abs(Gone(ms) - 1) < .001f,
                $"The wrist picture's waiting edge starts softly at half time (edge {edge}: {Gone(150)} at 150 ms, {Gone(166)} at 166 ms, {Gone(225)} at 225 ms)");
        }

        // Every pair of grid sizes, every 10 ms.
        var outside = new List<string>();
        for (int a = 0; a < sizes.Length; a++)
            for (int b = 0; b < sizes.Length; b++)
                for (int at = 0; at <= ms; at += 10)
                {
                    var shown = WristPictureGlide.At(rests[a], rests[b], at);
                    if (!Fits(shown)) { outside.Add($"{sizes[a]}>{sizes[b]} at {at}: {shown}"); break; }
                }
        Check(outside.Count == 0, $"Between any two grid sizes the gliding wrist picture stays inside the Menu card and off its title ({outside.Count} bad): " + string.Join("; ", outside.Take(3)));

        // The rule: only a change between the two places (beside the title, under it) glides.
        const int titleTop = DashboardPanel.WristPictureTop;
        int misruled = rests.Sum(a => rests.Count(b => WristPictureGlide.SwitchesPlace(a, b) != (a.Top < titleTop != b.Top < titleTop)));
        var named = new[] { ((4, 3), (4, 4), true), ((4, 4), (4, 5), false), ((4, 6), (4, 7), false), ((4, 4), (5, 4), true), ((5, 4), (6, 4), false), ((1, 2), (1, 3), true), ((1, 1), (2, 1), false) };
        var otherwise = named.Where(n => WristPictureGlide.SwitchesPlace(WristRest(n.Item1.Item1, n.Item1.Item2), WristRest(n.Item2.Item1, n.Item2.Item2)) != n.Item3)
            .Select(n => $"{n.Item1}>{n.Item2}").ToArray();
        Check(rests.Length == 100 && misruled == 0 && otherwise.Length == 0,
            $"A grid size change switches the wrist picture's place exactly when its old and new resting place lie on different sides of the title ({misruled} of the 10000 pairs off; named pairs off: {string.Join(", ", otherwise)})");

        // A change during a glide: from the rectangle shown at 100 and 200 ms to every size.
        var restarts = new List<string>();
        var shortened = new List<string>(); // the same with other durations than 300 ms
        int starts = 0;
        foreach (int factor in new[] { 7, 37, 53, 91 })
            for (int a = 0; a < sizes.Length; a++)
            {
                int b = (a * factor + 11) % sizes.Length;
                foreach (int cut in new[] { 100, 200 })
                {
                    var from = WristPictureGlide.At(rests[a], rests[b], cut);
                    starts++;
                    for (int to = 0; to < sizes.Length; to++)
                    {
                        for (int at = 0; at <= ms; at += 10)
                        {
                            var shown = WristPictureGlide.At(from, rests[to], at);
                            if (!Fits(shown)) { restarts.Add($"{sizes[a]}>{sizes[b]} cut at {cut}, then {sizes[to]} at {at}: {shown}"); break; }
                        }
                        foreach (int duration in new[] { 200, 100 })
                            for (int at = 0; at <= duration; at += 10)
                            {
                                var shown = WristPictureGlide.At(from, rests[to], at, duration);
                                if (!Fits(shown)) { shortened.Add($"{sizes[a]}>{sizes[b]} cut at {cut}, then {sizes[to]} at {at} of {duration}: {shown}"); break; }
                            }
                    }
                }
            }
        Check(starts >= 600 && restarts.Count == 0, $"A wrist picture glide restarted in mid-way stays inside the Menu card and off its title ({restarts.Count} bad): " + string.Join("; ", restarts.Take(3)));
        Check(shortened.Count == 0, $"A wrist picture glide of 200 or 100 ms from mid-way stays inside the Menu card and off its title ({shortened.Count} bad): " + string.Join("; ", shortened.Take(3)));
    }

    // The glide's own state on a test clock: another resting place in mid-glide, and a change between two frames.
    private static void WristGlideAimChecks()
    {
        const int ms = WristPictureGlide.GlideMs;
        const long zero = 7_000_000;
        var glide = new WristPictureGlide();
        RectangleF Frame(int at) { AppClock.TestNow = zero + at; glide.Advance(); return glide.Shown ?? RectangleF.Empty; }
        void Begin(RectangleF from, RectangleF to) { glide.Stop(); AppClock.TestNow = zero; glide.Start(from, to); }
        try
        {
            // Columns + at 0 and 100 or 200 ms (the left edge waits), Rows + at 90, 180 and 270 ms on the way up (the top edge waits).
            RectangleF beside = WristRest(4, 4), under = WristRest(5, 4), wider = WristRest(6, 4);
            foreach (int cut in new[] { 100, 200 })
            {
                Begin(beside, under);
                var plain = Enumerable.Range(0, ms / 10).Select(i => Frame(i * 10)).ToArray();
                Begin(beside, under);
                for (int at = 0; at <= cut; at += 10) Frame(at);
                glide.Retarget(wider);
                var next = Frame(cut + 10);
                bool waited = true;
                for (int at = cut + 20; at <= 150; at += 10) waited &= Frame(at).Left == beside.Left;
                Check(waited && beside.Left != wider.Left && EdgesWithin(next, plain[cut / 10 + 1], 1.5f),
                    $"Aimed anew at {cut} ms the wrist picture does not kick off (10 ms later {next}, without the change {plain[cut / 10 + 1]}, waiting edge still until 150 ms {waited})");
            }

            RectangleF low = WristRest(5, 4), up = WristRest(4, 4);
            var rows = new[] { (90, WristRest(4, 5)), (180, WristRest(4, 6)), (270, WristRest(4, 7)) };
            Begin(low, up);
            var tops = new List<float>();
            for (int at = 0; at < ms; at += 10)
            {
                tops.Add(Frame(at).Top);
                foreach (var (cut, to) in rows)
                    if (at == cut) glide.Retarget(to);
            }
            Check(tops.Take(16).All(top => top == low.Top) && Math.Abs(tops[16] - low.Top) < 3 && tops[^1] != low.Top && Frame(ms) == RectangleF.Empty,
                $"The waiting top edge still starts softly at half time when rows are added on the way ({low.Top}, {tops[15]} at 150 ms, {tops[16]} at 160 ms)");

            // A change between two frames counts from the last frame shown: the next one has moved on.
            Begin(beside, under);
            var last = Frame(100);
            AppClock.TestNow = zero + 110;
            glide.Retarget(wider);
            var after = Frame(110);
            Check(after != last && Frame(ms - 1) != RectangleF.Empty && Frame(ms) == RectangleF.Empty,
                $"A new resting picture between two frames repeats no frame and keeps the end ({last}, then {after})");
            Begin(beside, under);
            last = Frame(100);
            AppClock.TestNow = zero + 110;
            glide.Start(glide.Shown!.Value, beside);
            after = Frame(110);
            Check(after != last && Frame(109 + ms) != RectangleF.Empty && Frame(110 + ms) == RectangleF.Empty,
                $"A change of place between two frames repeats no frame and ends 300 ms after it ({last}, then {after})");

            // From every size to every place on the other side of the title and on to every other one there.
            var menuCard = DashboardPanel.WristEditorGeometryFor(1, 1).MenuCard;
            var inner = Rectangle.FromLTRB(menuCard.X + 14, 334, menuCard.Right - 14, 690);
            var rests = Enumerable.Range(1, WristLayout.MaxColumns).SelectMany(columns => Enumerable.Range(1, WristLayout.MaxRows).Select(row => WristRest(columns, row))).ToArray();
            var outside = new List<string>();
            foreach (var from in rests)
                foreach (var first in rests)
                {
                    if (!WristPictureGlide.SwitchesPlace(from, first)) continue;
                    foreach (var second in rests)
                    {
                        if (WristPictureGlide.SwitchesPlace(first, second)) continue;
                        foreach (int cut in new[] { 20, 140 })
                        {
                            Begin(from, first);
                            Frame(cut);
                            glide.Retarget(second);
                            for (int at = cut + 10; at < ms; at += 10)
                            {
                                var r = Frame(at);
                                if (r.Left >= inner.Left - .01f && r.Top >= inner.Top - .01f && r.Right <= inner.Right + .01f && r.Bottom <= inner.Bottom + .01f &&
                                    r.Width > 0 && r.Height > 0 && !(r.Left < DashboardPanel.WristPictureBesideLeft - .01f && r.Top < DashboardPanel.WristPictureTop - .01f)) continue;
                                outside.Add($"{from} to {first}, at {cut} to {second}: {r} at {at}");
                                break;
                            }
                        }
                    }
                }
            Check(outside.Count == 0, $"A wrist picture glide aimed anew stays inside the Menu card and off its title ({outside.Count} bad): " + string.Join("; ", outside.Take(3)));
        }
        finally { AppClock.TestNow = null; }
    }

    private static void WristGlideLiveChecks()
    {
        long now = 5_000_000;
        AppClock.TestNow = now;
        try
        {
            using var ui = new MainWindow(connectOnShow: false);
            ui.Act(DashboardAction.Settings);
            ui.Act(DashboardAction.WristSettings);
            void GoTo(int columns, int rows)
            {
                while (ui.PanelStateNow.WristColumns != columns) ui.Act(ui.PanelStateNow.WristColumns < columns ? DashboardAction.WristColumnsUp : DashboardAction.WristColumnsDown);
                while (ui.PanelStateNow.WristRows != rows) ui.Act(ui.PanelStateNow.WristRows < rows ? DashboardAction.WristRowsUp : DashboardAction.WristRowsDown);
            }
            GoTo(4, 4);
            RectangleF? Shown() => ui.PanelStateNow.WristPictureShown;
            RectangleF Rest() => WristRest(ui.PanelStateNow.WristColumns, ui.PanelStateNow.WristRows);
            void Wait(int milliseconds) { now += milliseconds; AppClock.TestNow = now; ui.TickForTest(); }
            Point Stepper(string label, bool up) => DashboardPanel.WristEditorRows(ui.PanelStateNow).Single(r => r.Label == label) is var row ? Centre(up ? row.Plus : row.Minus) : default;
            Point Plus() => Stepper("Columns", true);
            Point Minus() => Stepper("Columns", false);
            void Click(Point at) { ui.DesktopPressForTest(at, true); ui.DesktopPressForTest(at, false); }

            ui.Act(DashboardAction.WristLayoutEdit);
            bool openedStill = Shown() is null;
            Wait(20);
            Check(openedStill && Shown() is null, "Opening the wrist layout editor starts no picture glide");

            var old = Rest();
            Click(Plus());
            var first = Shown();
            var target = Rest();
            Wait(150);
            var middle = Shown();
            int renders = ui.PanelRendersNow;
            ui.RefreshPanelForTest();
            bool drawnAgain = ui.PanelRendersNow == renders + 1;
            Wait(150);
            Check(first is { } f && EdgesWithin(f, old, .5f) && ui.PanelStateNow is { WristColumns: 5, WristRows: 4 } && old != target &&
                middle is { } m && m != old && m != target && Edges(m).Select((edge, i) => edge >= Math.Min(Edges(old)[i], Edges(target)[i]) - .01f && edge <= Math.Max(Edges(old)[i], Edges(target)[i]) + .01f).All(x => x) &&
                drawnAgain && Shown() is null,
                $"Columns + starts the wrist picture's glide on its old place, it is on the way at 150 ms and at rest at 300 ms ({old}, {first}, {middle}, {target}, redrawn {drawnAgain}, then {Shown()})");

            // The end: nothing changes any more.
            ui.RefreshPanelForTest();
            renders = ui.PanelRendersNow;
            var after = ui.PanelStateNow;
            Wait(16);
            var later = ui.PanelStateNow;
            Wait(16);
            ui.RefreshPanelForTest();
            Check(after == later && later == ui.PanelStateNow && ui.PanelRendersNow == renders, "After the wrist picture's glide the panel state stays the same and nothing is drawn again");

            Click(Minus()); // back to 4 columns: beside the title again
            Wait(100);
            var before = Shown();
            ui.DesktopPressForTest(Plus(), true); // 5 columns, in mid-glide
            var restarted = Shown();
            ui.DesktopPressForTest(Plus(), false);
            Check(ui.PanelStateNow.WristColumns == 5 && before is { } b && restarted is { } r && EdgesWithin(b, r, 1) && b != Rest(),
                $"A second change during a glide goes on from the shown rectangle without a jump ({before} and {restarted})");

            Wait(100);
            bool gliding = Shown() is not null;
            var menuCard = DashboardPanel.WristEditorGeometryFor(ui.PanelStateNow).MenuCard;
            ui.DesktopPressForTest(new Point(menuCard.X + 30, menuCard.Y + 20), true);
            bool stopped = Shown() is null;
            ui.DesktopPressForTest(new Point(menuCard.X + 30, menuCard.Y + 20), false);
            Wait(16);
            Check(gliding && stopped && Shown() is null, "A press inside the Menu card ends a running glide at once");

            Click(Minus()); // 4 columns
            Wait(400);
            Click(Plus()); // 5 columns
            Wait(100);
            gliding = Shown() is not null;
            ui.Act(DashboardAction.WristLayoutCancel);
            bool closed = Shown() is null && !ui.PanelStateNow.WristLayoutOpen;
            ui.Act(DashboardAction.WristLayoutEdit);
            Check(gliding && closed && Shown() is null && ui.PanelStateNow is { WristColumns: 4, WristRows: 4 }, "Cancel in mid-glide drops it: the editor opens again with the picture at rest");

            Click(Plus()); // 5 columns
            Wait(100);
            bool beforeSave = Shown() is not null;
            ui.Act(DashboardAction.WristLayoutEdit); // Save
            ui.Act(DashboardAction.WristLayoutEdit);
            bool savedStill = Shown() is null;
            Click(Minus()); // 4 columns
            Wait(400);
            Click(Plus()); // 5 columns
            Wait(100);
            gliding = Shown() is not null;
            ui.Act(DashboardAction.Settings); // leaves the page, back to the Settings page
            Wait(16);
            ui.Act(DashboardAction.WristSettings);
            ui.Act(DashboardAction.WristLayoutEdit);
            Check(beforeSave && savedStill && gliding && ui.PanelStateNow.WristLayoutOpen && Shown() is null, "Save or leaving the page in mid-glide drops the glide");

            // Triple press on the Columns value: back to the default in one go, gliding too.
            Wait(1000);
            var tile = DashboardPanel.WristEditorRows(ui.PanelStateNow).Single(row => row.Label == "Columns").Tile;
            var value = Enumerable.Range(tile.Left, tile.Width).Select(x => new Point(x, tile.Top + tile.Height / 2))
                .First(p => DashboardPanel.StepperValueAt(p, ui.PanelStateNow) == DashboardAction.WristColumnsDown);
            old = Rest();
            for (int i = 0; i < 3; i++)
            {
                Click(value);
                if (i < 2) Wait(100);
            }
            var reset = Shown();
            Check(reset is { } x && EdgesWithin(x, old, .5f) && ui.PanelStateNow.WristColumns == AppSettings.FreshDefaults.WristMenuColumns && Rest() != old,
                $"The triple-press reset of the grid size glides too ({old}, {reset}, {Rest()})");

            // At the largest size the plus button changes nothing and starts nothing.
            Wait(400);
            while (ui.PanelStateNow.WristColumns < WristLayout.MaxColumns) ui.Act(DashboardAction.WristColumnsUp);
            Wait(400);
            Click(Plus());
            Check(Shown() is null && ui.PanelStateNow.WristColumns == WristLayout.MaxColumns, "A press that does not change the grid size starts no glide");

            // Every size and each of its neighbours: the picture glides exactly when it changes its place, else it is there at once.
            var wrong = new List<string>();
            var steps = new[] { (DashboardAction.WristColumnsUp, 1, 0), (DashboardAction.WristColumnsDown, -1, 0), (DashboardAction.WristRowsUp, 0, 1), (DashboardAction.WristRowsDown, 0, -1) };
            int switching = 0, staying = 0;
            for (int columns = 1; columns <= WristLayout.MaxColumns; columns++)
                for (int rows = 1; rows <= WristLayout.MaxRows; rows++)
                    foreach (var (action, across, down) in steps)
                    {
                        int toColumns = columns + across, toRows = rows + down;
                        if (toColumns < 1 || toColumns > WristLayout.MaxColumns || toRows < 1 || toRows > WristLayout.MaxRows) continue;
                        GoTo(columns, rows);
                        Wait(400);
                        bool switches = WristPictureGlide.SwitchesPlace(WristRest(columns, rows), WristRest(toColumns, toRows));
                        ui.Act(action);
                        var pressed = ui.PanelStateNow;
                        bool right = pressed.WristColumns == toColumns && pressed.WristRows == toRows && pressed.WristPictureShown is not null == switches;
                        if (switches) switching++;
                        else
                        {
                            staying++;
                            Wait(16);
                            var next = ui.PanelStateNow;
                            Wait(16);
                            right &= pressed == next && next == ui.PanelStateNow;
                        }
                        if (!right) wrong.Add($"{columns} x {rows} to {toColumns} x {toRows}");
                    }
            Check(wrong.Count == 0 && switching + staying == 360 && switching > 0 && staying > 0,
                $"The wrist picture glides only when a step changes its place around the title ({switching} steps do, {staying} do not, {wrong.Count} wrong): " + string.Join("; ", wrong.Take(5)));

            // A step that keeps the place aims the running glide anew; it still ends 300 ms after the change that started it.
            GoTo(4, 4);
            Wait(400);
            old = Rest();
            Click(Plus()); // 5 columns: under the title
            var fivePlace = Rest();
            Wait(100);
            before = Shown();
            ui.DesktopPressForTest(Plus(), true); // 6 columns: under the title too
            var aimed = Shown();
            ui.DesktopPressForTest(Plus(), false);
            Wait(150);
            var late = Shown();
            Wait(50);
            // At 250 ms: the first way, with the new one's share of 150 of its 200 ms (.84375 on the soft curve) faded in.
            float[] oldWay = Edges(WristPictureGlide.At(old, fivePlace, 250)), newWay = Edges(WristPictureGlide.At(old, Rest(), 250));
            float[] mixed = [.. oldWay.Select((edge, i) => edge + (newWay[i] - edge) * .84375f)];
            Check(before is { } k && aimed is { } n && EdgesWithin(k, n, 1) && ui.PanelStateNow is { WristColumns: 6, WristRows: 4 } &&
                late is { } l && EdgesWithin(l, RectangleF.FromLTRB(mixed[0], mixed[1], mixed[2], mixed[3]), .5f) && Shown() is null,
                $"A step within one place goes on to the new resting picture and keeps the glide's end ({before}, {aimed}, {late} at 250 ms, {Shown()} at 300 ms, rest {Rest()})");

            // A step that changes the place during a glide starts a full 300 ms.
            GoTo(4, 4);
            Wait(400);
            Click(Plus());
            Wait(100);
            before = Shown();
            ui.DesktopPressForTest(Minus(), true);
            aimed = Shown();
            ui.DesktopPressForTest(Minus(), false);
            Wait(250);
            bool still = Shown() is not null;
            Wait(50);
            Check(before is { } p && aimed is { } q && EdgesWithin(p, q, 1) && still && Shown() is null,
                $"A change of place during a glide goes on without a jump for another 300 ms ({before}, {aimed}, running after 350 ms {still}, then {Shown()})");

            // Rows added while the glide runs do not prolong it: the size change at the repeat interval, from the step that switches.
            GoTo(4, 3);
            Wait(400);
            ui.Act(DashboardAction.WristRowsUp); // 4 rows: beside the title
            bool running = Shown() is not null;
            for (int i = 0; i < 3; i++)
            {
                Wait(90);
                ui.Act(DashboardAction.WristRowsUp);
                running &= Shown() is not null;
            }
            Wait(30);
            Check(running && ui.PanelStateNow.WristRows == 7 && Shown() is null, $"Rows added during the glide end it no later (rows {ui.PanelStateNow.WristRows}, {Shown()})");

            // The same with a held Rows + on the real repeat path: the first repeat (300 ms) switches the place, three more follow during the glide.
            GoTo(4, 2);
            Wait(400);
            var rowsPlus = Stepper("Rows", true);
            ui.DesktopPressForTest(rowsPlus, true); // 3 rows
            bool quiet = Shown() is null && ui.PanelStateNow.WristRows == 3;
            Wait(300);
            running = Shown() is not null && ui.PanelStateNow.WristRows == 4;
            for (int i = 0; i < 3; i++)
            {
                Wait(90);
                running &= Shown() is not null;
            }
            int heldRows = ui.PanelStateNow.WristRows;
            Wait(30);
            var ended = Shown();
            ui.DesktopPressForTest(rowsPlus, false);
            Check(quiet && running && heldRows == 7 && ended is null, $"A held Rows + adds rows during the glide without prolonging it (quiet first step {quiet}, running {running}, rows {heldRows}, {ended})");
        }
        finally { AppClock.TestNow = null; }
    }

    private static void WristGlideDrawChecks(PanelState page)
    {
        using var panel = new DashboardPanel();
        byte[] Draw(PanelState state)
        {
            panel.Render(state);
            return FrameBytes(panel.Frame);
        }
        // The box around all pixels in which two pictures of the panel differ.
        static Rectangle Differences(byte[] a, byte[] b)
        {
            int left = int.MaxValue, top = int.MaxValue, right = 0, bottom = 0;
            for (int y = 0; y < DashboardPanel.Height; y++)
                for (int x = 0; x < DashboardPanel.Width; x++)
                {
                    int at = (y * DashboardPanel.Width + x) * 4;
                    if (a[at] == b[at] && a[at + 1] == b[at + 1] && a[at + 2] == b[at + 2]) continue;
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
                }
            return right == 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right, bottom);
        }

        // Empty cells, one button and a drop frame on a 6 x 4 grid: all of it must move with the shown rectangle.
        string?[] slots = new string?[24];
        slots[0] = "SpaceDrag";
        slots[23] = "Flight";
        var wide = page with { WristColumns = 6, WristRows = 4, WristSlots = slots };
        var rest = DashboardPanel.WristPicture(6, 4);
        var small = new RectangleF(250, 420, 300, 200);
        var over = DashboardPanel.WristPictureCell(14, 6, 4);
        var dragging = wide with { WristDrag = new WristDragState("Teleport", -1, new Point(over.X + over.Width / 2, over.Y + over.Height / 2), true) };
        foreach (var (state, what) in new[] { (wide, "the grid"), (dragging, "the grid with a drop frame") })
        {
            // Far off the panel: the page without the picture (the dragged item stays at the pointer).
            byte[] without = Draw(state with { WristPictureShown = new RectangleF(-4000, -4000, rest.Width, rest.Height) });
            var atRest = Differences(Draw(state), without);
            var shown = Differences(Draw(state with { WristPictureShown = small }), without);
            var expected = Rectangle.Round(small);
            if (state.WristDrag is { } drag) expected = Rectangle.Union(expected, new Rectangle(drag.Pointer.X - 48, drag.Pointer.Y - 28, 96, 56));
            Check(Rectangle.Inflate(expected, 3, 3).Contains(shown) && Rectangle.Inflate(shown, 3, 3).Contains(expected) && atRest.Width > small.Width + 100,
                $"In mid-glide {what} is drawn on the shown rectangle, not on the resting one (drawn {shown}, shown {small}, resting {rest}, drawn at rest {atRest})");
        }

        // Nothing of the picture stays behind: with it far off the panel, the Menu card of a 6 x 4 grid looks like that of a 1 x 1 grid.
        var card = DashboardPanel.WristEditorGeometryFor(6, 4).MenuCard;
        byte[] CardOnly(PanelState state)
        {
            var picture = DashboardPanel.WristPicture(state.WristColumns, state.WristRows);
            byte[] all = Draw(state with { WristPictureShown = new RectangleF(-4000, -4000, picture.Width, picture.Height) });
            return Enumerable.Range(card.Y, card.Height).SelectMany(y => all.Skip((y * DashboardPanel.Width + card.X) * 4).Take(card.Width * 4)).ToArray();
        }
        var single = page with { WristColumns = 1, WristRows = 1, WristSlots = new string?[1] };
        Check(CardOnly(wide).AsSpan().SequenceEqual(CardOnly(single)) && CardOnly(dragging).AsSpan().SequenceEqual(CardOnly(single with { WristDrag = dragging.WristDrag })),
            "Buttons, dashed cells and the drop frame all move with the shown rectangle: none of them stays at its resting place");

        var between = WristPictureGlide.At(WristRest(4, 4), WristRest(5, 4), 150);
        foreach (var (columns, rows) in new[] { (4, 6), (3, 3), (6, 4) })
        {
            var state = page with { WristColumns = columns, WristRows = rows };
            byte[] plain = Draw(state);
            byte[] onItself = Draw(state with { WristPictureShown = WristRest(columns, rows) });
            Draw(page with { WristColumns = 5, WristRows = 4, WristPictureShown = between });
            byte[] again = Draw(state with { WristPictureShown = null });
            Check(plain.AsSpan().SequenceEqual(again) && plain.AsSpan().SequenceEqual(onItself),
                $"At rest the {columns} x {rows} editor is drawn pixel for pixel as before, also after a glide picture");
        }

        // Hits stay on the resting cells in mid-glide.
        var moving = page with { WristColumns = 5, WristRows = 4, WristSlots = new string?[20], WristPictureShown = between };
        var cell = DashboardPanel.WristPictureCell(0, 5, 4);
        Check(DashboardPanel.WristDropCell(Centre(cell), moving) == 0, "In mid-glide a drop on the resting place of cell 0 is still cell 0");
    }
}
