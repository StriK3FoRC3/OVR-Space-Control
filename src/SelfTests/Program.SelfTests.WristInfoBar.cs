// Program: self-test checks for the wrist menu info bar: the two settings and their switches, the texts (same as the header, AM/PM time), layout and fit for every grid width (small clock or coordinates bar, time with two coordinate lines in a bar fitted to the content, one coordinate line), lit picture, pose above the panel, update gate.
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Numerics;

internal static partial class Program
{
    /// <summary>True when a point (texture pixels) in a corner square of the bar lies beyond the rounded corner (plus the slack: antialiasing and the scaling of big grids).</summary>
    private static bool OutsideCorner(float x, float y, int width, int height, float slack)
    {
        float r = WristInfoBar.Radius, centreX = x < width / 2f ? WristInfoBar.Inset + r : width - WristInfoBar.Inset - r, centreY = y < height / 2f ? WristInfoBar.Inset + r : height - WristInfoBar.Inset - r;
        bool beyondX = x < width / 2f ? x < centreX : x > centreX, beyondY = y < height / 2f ? y < centreY : y > centreY;
        return beyondX && beyondY && MathF.Sqrt((x - centreX) * (x - centreX) + (y - centreY) * (y - centreY)) > r + slack;
    }

    private static void TestWristInfoBar(SelfTestContext ctx)
    {
        // ---- Settings: off by default and for old files, saved, reset by Reset settings ----
        string file = Path.Combine(Path.GetTempPath(), "ovr-wristinfo-" + Guid.NewGuid().ToString("N") + ".settings.json");
        try
        {
            var preferences = new SettingsFile(file);
            File.WriteAllText(file, "{}");
            bool oldFileOff = preferences.Load() is { WristMenuShowTime: false, WristMenuShowCoordinates: false };
            preferences.Save(AppSettings.FreshDefaults with { WristMenuShowTime = true, WristMenuShowCoordinates = false });
            bool timeSaved = preferences.Load() is { WristMenuShowTime: true, WristMenuShowCoordinates: false };
            preferences.Save(AppSettings.FreshDefaults with { WristMenuShowTime = false, WristMenuShowCoordinates = true });
            bool coordinatesSaved = preferences.Load() is { WristMenuShowTime: false, WristMenuShowCoordinates: true };
            var reset = WristMenuSettings.Reset(AppSettings.FreshDefaults with { WristMenuShowTime = true, WristMenuShowCoordinates = true });
            Check(!AppSettings.FreshDefaults.WristMenuShowTime && !AppSettings.FreshDefaults.WristMenuShowCoordinates && oldFileOff && timeSaved && coordinatesSaved &&
                !reset.WristMenuShowTime && !reset.WristMenuShowCoordinates,
                "Show time and Show coordinates are off by default and for old settings files, survive a reload, and Reset settings turns them off");
        }
        finally { File.Delete(file); }

        // ---- The two switches on the wrist settings page ----
        var wristPage = ctx.WristPage;
        var wristRight = wristPage with { WristMenu = WristMenuHand.Right };
        var rows = DashboardPanel.WristSettingsRows(wristRight with { WristMenuShowTime = true });
        var timeRow = rows.First(row => row.Action == DashboardAction.WristShowTime);
        var coordinatesRow = rows.First(row => row.Action == DashboardAction.WristShowCoordinates);
        var offRows = DashboardPanel.WristSettingsRows((wristPage with { WristMenu = WristMenuHand.Off }) with { WristMenuShowTime = true });
        Check(timeRow.Kind == RowKind.Switch && coordinatesRow.Kind == RowKind.Switch && timeRow.On && !coordinatesRow.On && timeRow.Enabled && coordinatesRow.Enabled &&
            timeRow.Label == "Show time" && coordinatesRow.Label == "Show coordinates" &&
            ClickCentreGives(wristRight, DashboardAction.WristShowTime) && ClickCentreGives(wristRight, DashboardAction.WristShowCoordinates) &&
            TargetOf(wristRight, DashboardAction.WristShowTime).Right < TargetOf(wristRight, DashboardAction.WristShowCoordinates).Left &&
            TargetOf(wristRight, DashboardAction.WristShowTime).Y == TargetOf(wristRight, DashboardAction.WristShowCoordinates).Y &&
            TargetOf(wristRight, DashboardAction.WristShowTime).Y > TargetOf(wristRight, DashboardAction.WristBackground).Y,
            "On the wrist menu settings page Show time and Show coordinates are two half tiles under Button background, and a click on each centre hits it");
        Check(offRows.First(row => row.Action == DashboardAction.WristShowTime) is { Enabled: false, On: false } &&
            offRows.First(row => row.Action == DashboardAction.WristShowCoordinates) is { Enabled: false, On: false } &&
            !HasTarget(wristPage with { WristMenu = WristMenuHand.Off }, DashboardAction.WristShowTime) &&
            !HasTarget(wristPage with { WristMenu = WristMenuHand.Off }, DashboardAction.WristShowCoordinates),
            "Show time and Show coordinates are disabled and shown off while the wrist menu is off");

        // ---- They toggle, save and reset ----
        using (var window = new MainWindow(connectOnShow: false))
        {
            bool offAtStart = window.PanelStateNow is { WristMenuShowTime: false, WristMenuShowCoordinates: false } && window.SettingsNow is { WristMenuShowTime: false, WristMenuShowCoordinates: false };
            window.Act(DashboardAction.WristShowTime);
            bool timeOn = window.PanelStateNow is { WristMenuShowTime: true, WristMenuShowCoordinates: false } && window.SettingsNow is { WristMenuShowTime: true, WristMenuShowCoordinates: false };
            window.Act(DashboardAction.WristShowCoordinates);
            bool bothOn = window.PanelStateNow is { WristMenuShowTime: true, WristMenuShowCoordinates: true } && window.SettingsNow is { WristMenuShowTime: true, WristMenuShowCoordinates: true };
            window.Act(DashboardAction.WristShowTime);
            bool timeOff = window.PanelStateNow is { WristMenuShowTime: false, WristMenuShowCoordinates: true };
            window.Act(DashboardAction.WristShowTime);
            window.Act(DashboardAction.WristResetSettings);
            window.Act(DashboardAction.WristResetConfirm);
            bool resetOff = window.PanelStateNow is { WristMenuShowTime: false, WristMenuShowCoordinates: false } && window.SettingsNow is { WristMenuShowTime: false, WristMenuShowCoordinates: false };
            Check(offAtStart && timeOn && bothOn && timeOff && resetOff, "The Show time and Show coordinates switches toggle, reach the saved settings, and Reset settings turns both off");
        }

        // ---- Texts: the header's coordinate lines, the time in the short time format with an injected clock ----
        var offset = new Vector3(1.25f, -0.5f, -3.4f);
        Vector3? rotation = new Vector3(-12.3f, 123.4f, 4.5f);
        string[] expectedLines = [$"X {1.25f:0.00}  Y {-0.5f:0.00}  Z {-3.4f:0.00} m", $"Yaw {123.4f:0.0}°  Pitch {-12.3f:0.0}°  Roll {4.5f:0.0}°"];
        var clockBefore = WristInfoBar.Clock;
        try
        {
            var fixedNow = new DateTime(2026, 12, 7, 15, 4, 59);
            WristInfoBar.Clock = () => fixedNow;
            var both = WristInfoBar.Texts(true, true, WristInfoBar.Clock(), offset, rotation);
            var fallback = WristInfoBar.Texts(false, true, fixedNow, offset, null);
            Check(both.Time == WristInfoBar.TimeText(fixedNow, CultureInfo.CurrentCulture) && !both.Time!.Contains(fixedNow.ToString("ss")) &&
                both.Coordinates == string.Join('\n', expectedLines) && both.Coordinates == string.Join('\n', DashboardPanel.CoordinateLines(offset, rotation)) &&
                fallback.Time is null && fallback.Coordinates == "X —  Y —  Z —" && DashboardPanel.CoordinateLines(offset, null).SequenceEqual(["X —  Y —  Z —"]) &&
                WristInfoBar.Texts(true, false, fixedNow, offset, rotation) is { Time: not null, Coordinates: null } &&
                !WristInfoBar.Texts(false, false, fixedNow, offset, rotation).Any && WristInfoBar.Layout(default, 700).Height == 0,
                "The info bar's texts are the header's coordinate lines (and its fallback line) and the local time in the short time format from the injected clock; nothing is shown when both are off");
        }
        finally { WristInfoBar.Clock = clockBefore; }

        // ---- TimeText: AM/PM on a 12 hour clock without a designator ----
        var afternoon = new DateTime(2026, 12, 7, 14, 35, 0);
        var morning = new DateTime(2026, 12, 7, 9, 5, 0);
        CultureInfo Clone(string pattern, string? am = null, string? pm = null)
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.DateTimeFormat.ShortTimePattern = pattern;
            if (am is not null) culture.DateTimeFormat.AMDesignator = am;
            if (pm is not null) culture.DateTimeFormat.PMDesignator = pm;
            return culture;
        }
        Check(WristInfoBar.TimeText(afternoon, Clone("HH:mm")) == "14:35" && WristInfoBar.TimeText(afternoon, Clone("h:mm tt")) == "2:35 PM" && WristInfoBar.TimeText(morning, Clone("h:mm tt")) == "9:05 AM" &&
            WristInfoBar.TimeText(afternoon, Clone("hh:mm")) == "02:35 PM" && WristInfoBar.TimeText(morning, Clone("hh:mm")) == "09:05 AM" &&
            WristInfoBar.TimeText(afternoon, Clone("hh:mm", "", "")) == "02:35 PM" && WristInfoBar.TimeText(morning, Clone("hh:mm", " ", " ")) == "09:05 AM" &&
            WristInfoBar.TimeText(afternoon, Clone("hh:mm", "vm", "nm")) == "02:35 NM" && WristInfoBar.TimeText(afternoon, Clone("hh:mm", "am", "pm")) == "02:35 PM" &&
            WristInfoBar.TimeText(afternoon, Clone("h:mm tt", "am", "pm")) == "2:35 PM" && WristInfoBar.TimeText(morning, Clone("h:mm tt", "am", "pm")) == "9:05 AM" &&
            WristInfoBar.TimeText(afternoon, Clone("h:mm tt", "", "")) == "2:35 PM" &&
            WristInfoBar.TimeText(afternoon, Clone("HH 'h' mm")) == "14 h 35" && WristInfoBar.TimeText(afternoon, Clone("HH \"h\" mm")) == "14 h 35" && WristInfoBar.TimeText(afternoon, Clone("HH\\h mm")) == "14h 35",
            "TimeText keeps 24 hour and AM/PM patterns, adds AM/PM to a 12 hour pattern without it (also blank designators), shows the designator in capitals, and ignores an h inside quotes or after a backslash");

        // ---- Every grid width and content kind: width, fit, picture, nothing outside the rounded bar ----
        var worst = new Vector3(-12.3f, -123.4f, -12.3f);
        var kinds = new (string Name, bool Time, bool Coordinates, Vector3? Rotation)[]
        {
            ("time", true, false, worst), ("coordinates", false, true, worst), ("both", true, true, worst), ("coordinates (no rotation)", false, true, null), ("both (no rotation)", true, true, null)
        };
        var worstTime = new DateTime(2026, 12, 7, 12, 59, 0);
        var measure = WristInfoBar.MeasureGraphics(out var measureBitmap);
        using (measureBitmap)
        using (measure)
        {
            for (int columns = WristLayout.MinColumns; columns <= WristLayout.MaxColumns; columns++)
            {
                var grid = WristLayout.Create(new string?[columns], columns, 1, null);
                foreach (var (name, time, coordinates, rot) in kinds)
                {
                    string where = $"{name}, {columns} column(s)";
                    var texts = WristInfoBar.Texts(time, coordinates, worstTime, new Vector3(-12.34f, 12.34f, -123.45f), rot);
                    var layout = WristInfoBar.Layout(texts, grid.TextureWidth);
                    var upload = WristInfoBar.UploadSizeFor(layout, grid);
                    int left = WristInfoBar.Inset + WristInfoBar.PadX, right = layout.Width - left;
                    bool fits = layout.Lines.Length == (time ? 1 : 0) + (coordinates ? (rot is null || layout.OneLineCoordinates ? 1 : 2) : 0) && layout.Lines.Length > 0;
                    fits &= (rot is null || !coordinates || !layout.OneLineCoordinates || layout.Lines[^1].Size >= (time ? WristInfoBar.CoordLineMin : WristInfoBar.CoordMin)) && (!layout.OneLineCoordinates || layout.Lines[^1].Text.Contains(WristInfoBar.CoordSeparator));
                    foreach (var line in layout.Lines)
                        fits &= WristInfoBar.TextWidth(measure, line.Text, line.Size) <= line.Box.Width && line.Box.Left >= left && line.Box.Right <= right &&
                            line.Box.Top >= WristInfoBar.Inset + WristInfoBar.PadY && line.Box.Bottom <= layout.Height - WristInfoBar.Inset - WristInfoBar.PadY && line.Size >= (time && coordinates && columns >= 2 ? WristInfoBar.CoordMin : WristInfoBar.FloorSize);
                    for (int i = 0; i < layout.Lines.Length; i++)
                        for (int j = i + 1; j < layout.Lines.Length; j++)
                            fits &= !layout.Lines[i].Box.IntersectsWith(layout.Lines[j].Box);
                    var pixels = WristInfoBar.Render(layout, upload);
                    int opaque = 0;
                    for (int p = 0; p < pixels.Length; p += 4)
                        if (pixels[p + 3] > 200) opaque++;
                    bool widthOk = time ^ coordinates || time && coordinates && !layout.OneLineCoordinates
                        ? layout.Width <= grid.TextureWidth && layout.Width >= (int)MathF.Ceiling(layout.Lines.Max(line => WristInfoBar.TextWidth(measure, line.Text, line.Size))) + 2 * left && upload.Width <= grid.UploadSize.Width
                            && (!coordinates || layout.Width < grid.TextureWidth || layout.Lines.Max(line => WristInfoBar.TextWidth(measure, line.Text, line.Size)) + 2 * left > grid.TextureWidth - 8)
                        : layout.Width == grid.TextureWidth && upload.Width == grid.UploadSize.Width;
                    if (time && coordinates && !layout.OneLineCoordinates) widthOk = layout.Width <= grid.TextureWidth && upload.Width <= grid.UploadSize.Width;
                    Check(widthOk && upload.Height > 0 && pixels.Length == upload.Width * upload.Height * 4 &&
                        fits && opaque > pixels.Length / 4 / 2,
                        $"The info bar ({where}) is as wide as the panel's upload (the clock or the coordinates alone: only as wide as the text needs), no text is wider than its space or cut off, and the bar is drawn");

                    // Nothing outside the rounded bar: the frame around it and the pixels beyond its rounded corners stay transparent.
                    float sx = upload.Width / (float)layout.Width, sy = upload.Height / (float)layout.Height;
                    // The rounded corners are circles of the bar radius around (Inset + Radius) from each edge; a pixel and a half of antialiasing plus one uploaded pixel is allowed.
                    int cornerX = (int)MathF.Ceiling((WristInfoBar.Inset + WristInfoBar.Radius + 2) * sx), cornerY = (int)MathF.Ceiling((WristInfoBar.Inset + WristInfoBar.Radius + 2) * sy);
                    bool inside = true; string offender = "";
                    for (int y = 0; y < upload.Height && inside; y++)
                        for (int x = 0; x < upload.Width; x++)
                        {
                            if (pixels[(y * upload.Width + x) * 4 + 3] == 0) continue;
                            bool inCorner = (x < cornerX || x >= upload.Width - cornerX) && (y < cornerY || y >= upload.Height - cornerY);
                            if (inCorner ? OutsideCorner((x + .5f) / sx, (y + .5f) / sy, layout.Width, layout.Height, 1.5f + 1 / MathF.Min(sx, sy)) : x < (WristInfoBar.Inset - 2) * sx || y < (WristInfoBar.Inset - 2) * sy || x > upload.Width - (WristInfoBar.Inset - 2) * sx || y > upload.Height - (WristInfoBar.Inset - 2) * sy)
                            {
                                inside = false;
                                offender = $" first at {x},{y} alpha {pixels[(y * upload.Width + x) * 4 + 3]} of {upload.Width}x{upload.Height}";
                                break;
                            }
                        }
                    Check(inside, $"Nothing of the info bar ({where}) is drawn outside its rounded shape{offender}");

                    if (coordinates)
                    {
                        // The layout does not follow the numbers: short and long values give the same bar, sizes and boxes (no jumping while moving).
                        var calm = WristInfoBar.Layout(WristInfoBar.Texts(time, coordinates, worstTime, new Vector3(1.5f, -2.5f, 123.45f), rot is null ? null : Vector3.Zero), grid.TextureWidth);
                        Check(calm.Height == layout.Height && calm.SideBySide == layout.SideBySide && calm.Lines.Select(l => (l.Size, l.Box)).SequenceEqual(layout.Lines.Select(l => (l.Size, l.Box))),
                            $"The info bar ({where}) keeps its height, sizes and boxes when only the coordinate numbers change (same digit count)");
                    }

                    if (time && coordinates)
                    {
                        // Time with coordinates that are not on one line: the bar is fitted to the content (narrower than the panel when the content is), equal padding, the pieces close together.
                        int pad = WristInfoBar.Inset + WristInfoBar.PadX;
                        if (layout.OneLineCoordinates)
                            Check(layout.Width == grid.TextureWidth, $"Time with one coordinate line ({where}) keeps the full panel width");
                        else if (layout.SideBySide)
                        {
                            var timeBox = layout.Lines[0].Box;
                            int coordLeft = layout.Lines.Skip(1).Min(l => l.Box.Left), coordRight = layout.Lines.Skip(1).Max(l => l.Box.Right);
                            Check(timeBox.Left == pad && layout.Width - coordRight == pad && coordLeft - timeBox.Right == WristInfoBar.ColumnGap
                                && layout.Width <= grid.TextureWidth && (layout.Width < grid.TextureWidth || layout.Width == 2 * pad + timeBox.Width + WristInfoBar.ColumnGap + (coordRight - coordLeft)),
                                $"Time with two coordinate lines side by side ({where}): equal padding left and right, the gap between the boxes is {WristInfoBar.ColumnGap} (width {layout.Width} of {grid.TextureWidth})");
                        }
                        else
                        {
                            int widest = (int)MathF.Ceiling(layout.Lines.Max(l => WristInfoBar.TextWidth(measure, l.Text, l.Size)));
                            // The bar is fitted to the widest possible text (the layout's template), so it is at least as wide as these numbers need.
                            Check(layout.Width >= Math.Min(grid.TextureWidth, widest + 2 * pad) && layout.Width <= grid.TextureWidth && layout.Lines.All(l => l.Box.Left == pad && l.Box.Right == layout.Width - pad),
                                $"Time stacked above the coordinates ({where}): the bar is as wide as the widest line plus the padding (width {layout.Width} of {grid.TextureWidth})");
                        }
                    }
                    if (time && coordinates && rot is not null)
                    {
                        bool side = layout.SideBySide;
                        Check(columns <= 2 ? !side : side, $"The info bar with both shows side by side from 3 columns and stacked on {columns} column(s)");
                        if (columns >= 6) Check(layout.OneLineCoordinates && layout.Lines.Length == 2 && layout.Lines[1].Size >= WristInfoBar.CoordLineMin, $"With both on {columns} columns the coordinates share one line, size 28 or more");
                        if (columns == 3) Check(!layout.OneLineCoordinates && layout.Lines.Length == 3 && layout.Lines.Skip(1).All(line => line.Size <= WristInfoBar.CoordMax), "With both on 3 columns the coordinates keep two lines, size 26 or less");
                        if (side)
                        {
                            var timeLine = layout.Lines[0];
                            Check(timeLine.Align == StringAlignment.Near && layout.Lines.Skip(1).All(line => line.Align == StringAlignment.Far && line.Box.Left > timeLine.Box.Right && line.Size < timeLine.Size),
                                "Side by side the time is at the left and bigger, the coordinate lines are right-aligned");
                        }
                        else
                            Check(layout.Lines[0].Box.Bottom <= layout.Lines[1].Box.Top && layout.Lines.All(line => line.Align == StringAlignment.Center), "Stacked, the time line is above the coordinate lines");
                    }
                    else if (coordinates && rot is not null)
                    {
                        if (columns >= 4) Check(layout.OneLineCoordinates && layout.Lines.Length == 1 && layout.Lines[0].Size >= WristInfoBar.CoordMin, $"With only the coordinates on {columns} columns they share one line, size 22 or more");
                        if (columns <= 2) Check(!layout.OneLineCoordinates && layout.Lines.Length == 2 && layout.Lines.All(line => line.Size <= WristInfoBar.CoordMax), $"With only the coordinates on {columns} column(s) they keep two lines, size 26 or less");
                        Check(layout.Lines.All(line => line.Align == StringAlignment.Center), "With only the coordinates the lines are centred");
                    }
                    else if (time ^ coordinates)
                        Check(!layout.SideBySide && layout.Lines.All(line => line.Align == StringAlignment.Center && line.Box.Left + line.Box.Width / 2 == layout.Width / 2),
                            $"With only the {name} the lines are centred in the bar");
                }
            }
        }

        // ---- Coordinates alone: a bar fitted to the text, one line when it fits, a stable shape ----
        {
            var g4 = WristLayout.Create(new string?[4], 4, 3, null);
            var g2 = WristLayout.Create(new string?[2], 2, 1, null);
            var gm = WristInfoBar.MeasureGraphics(out var gmBitmap);
            using (gmBitmap)
            using (gm)
            {
                InfoBarLayout Alone(WristLayout grid, Vector3 pos, Vector3? rot) => WristInfoBar.Layout(WristInfoBar.Texts(false, true, worstTime, pos, rot), grid.TextureWidth);
                int pad = 2 * (WristInfoBar.Inset + WristInfoBar.PadX);
                var four = Alone(g4, new Vector3(1.25f, -0.5f, 3.4f), new Vector3(-12.3f, 123.4f, 4.5f));
                float textWidth = four.Lines.Max(l => WristInfoBar.TextWidth(gm, l.Text, l.Size));
                Check(four.OneLineCoordinates && four.Lines.Length == 1 && four.Width < g4.TextureWidth && four.Width >= (int)MathF.Ceiling(textWidth) + pad &&
                    four.Lines[0].Align == StringAlignment.Center && four.Lines[0].Box.Left + four.Lines[0].Box.Width / 2 == four.Width / 2 && textWidth <= four.Lines[0].Box.Width,
                    $"Coordinates alone on 4 columns: one line in a bar only a bit wider than the text, centred, not cut (width {four.Width} of {g4.TextureWidth})");
                var two = Alone(g2, new Vector3(1.25f, -0.5f, 3.4f), new Vector3(-12.3f, 123.4f, 4.5f));
                float twoText = two.Lines.Max(l => WristInfoBar.TextWidth(gm, l.Text, l.Size));
                Check(!two.OneLineCoordinates && two.Lines.Length == 2 && two.Width <= g2.TextureWidth && two.Width >= (int)MathF.Ceiling(twoText) + pad && twoText <= two.Lines[0].Box.Width,
                    $"Coordinates alone on 2 columns: two lines, the bar fits the text (width {two.Width} of {g2.TextureWidth})");
                var noRotation = Alone(g4, Vector3.One, null);
                Check(noRotation.Lines.Length == 1 && noRotation.Width < g4.TextureWidth && noRotation.Width >= (int)MathF.Ceiling(WristInfoBar.TextWidth(gm, noRotation.Lines[0].Text, noRotation.Lines[0].Size)) + pad,
                    "Coordinates alone without head rotation: the bar fits the single line");

                // A sign change keeps width and sizes; a rotation change keeps the whole shape; the digit count may change it, but nothing is cut.
                for (int columns = WristLayout.MinColumns; columns <= WristLayout.MaxColumns; columns++)
                {
                    var grid = WristLayout.Create(new string?[columns], columns, 1, null);
                    foreach (bool withTime in new[] { false, true })
                    {
                        InfoBarLayout Of(Vector3 pos, Vector3? rot) => WristInfoBar.Layout(WristInfoBar.Texts(withTime, true, worstTime, pos, rot), grid.TextureWidth);
                        var plus = Of(new Vector3(1.25f, 2.5f, 3.75f), new Vector3(1, 2, 3));
                        var minus = Of(new Vector3(-1.25f, -0.001f, -3.75f), new Vector3(1, 2, 3));
                        var turned = Of(new Vector3(1.25f, 2.5f, 3.75f), new Vector3(-188.8f, 99.9f, -45));
                        bool sameSign = plus.Width == minus.Width && plus.Height == minus.Height && plus.Lines.Select(l => (l.Size, l.Box)).SequenceEqual(minus.Lines.Select(l => (l.Size, l.Box)));
                        bool sameTurn = plus.Width == turned.Width && plus.Height == turned.Height && plus.Lines.Select(l => (l.Size, l.Box)).SequenceEqual(turned.Lines.Select(l => (l.Size, l.Box)));
                        bool noCut = true;
                        foreach (var pos in new[] { new Vector3(9.99f, -9.99f, 0.5f), new Vector3(9.996f, 1, 1), new Vector3(-99.5f, 12.3f, 1), new Vector3(-123.45f, 888.88f, -999.99f) })
                            foreach (var rot in new Vector3?[] { null, new Vector3(-188.8f, -188.8f, -188.8f), Vector3.Zero })
                            {
                                var l = Of(pos, rot);
                                noCut &= l.Width <= grid.TextureWidth && l.Lines.All(line => WristInfoBar.TextWidth(gm, line.Text, line.Size) <= line.Box.Width && line.Box.Left >= WristInfoBar.Inset + WristInfoBar.PadX && line.Box.Right <= l.Width - WristInfoBar.Inset - WristInfoBar.PadX);
                            }
                        Check(sameSign && noCut && (!withTime || WristInfoBar.Layout(WristInfoBar.Texts(true, true, worstTime, Vector3.One, new Vector3(1, 2, 3)), grid.TextureWidth) is var withBoth && (withBoth.OneLineCoordinates ? withBoth.Width == grid.TextureWidth : withBoth.Width <= grid.TextureWidth)) && sameTurn,
                            $"Info bar ({columns} column(s), {(withTime ? "with time" : "coordinates alone")}): a sign change keeps width and sizes, a head turn keeps the shape, 1 to 3 integer digits are never cut, with time and one coordinate line it stays panel wide");
                    }
                }
                Check(WristInfoBar.IntegerDigits("X 1,25  Y -0,50  Z 10,00 m") == 2 && WristInfoBar.IntegerDigits("X 1.25  Y -0.50  Z 3.40 m") == 1 && WristInfoBar.IntegerDigits("X -123.45  Y 1.00  Z 0.00 m") == 3 && WristInfoBar.IntegerDigits("X —  Y —  Z —") == 1 &&
                    WristInfoBar.IntegerDigits(DashboardPanel.CoordinateLines(new Vector3(9.996f, 0, 0), new Vector3(0, 0, 0))[0]) == 2,
                    "The digit count of a position line works with a decimal point or comma, counts 9.996 (printed 10.00) as 2 and is at least 1");
                var previousCulture = CultureInfo.CurrentCulture;
                try
                {
                    CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                    string line = DashboardPanel.CoordinateLines(new Vector3(-12.5f, 1, 2), new Vector3(0, 0, 0))[0];
                    string template = WristInfoBar.PositionTemplate(WristInfoBar.IntegerDigits(line));
                    Check(line.Contains(',') && template.Contains("-88,88") && WristInfoBar.IntegerDigits(line) == 2 &&
                        WristInfoBar.TextWidth(gm, template, 30) >= WristInfoBar.TextWidth(gm, line, 30),
                        "With a decimal comma the position template has the comma and is not narrower than the real text");
                }
                finally { CultureInfo.CurrentCulture = previousCulture; }

                // Tight template: fewer digits = a narrower bar; the bar width is the template width plus padding; biggest size wins.
                var g6 = WristLayout.Create(new string?[6], 6, 1, null);
                var small = WristInfoBar.Layout(WristInfoBar.Texts(false, true, worstTime, new Vector3(1.25f, 0.5f, 3.4f), new Vector3(1, 2, 3)), g6.TextureWidth);
                var big = WristInfoBar.Layout(WristInfoBar.Texts(false, true, worstTime, new Vector3(-123.45f, 100, -999), new Vector3(1, 2, 3)), g6.TextureWidth);
                Check(small.Width < big.Width && WristInfoBar.TextWidth(gm, WristInfoBar.PositionTemplate(1), 26) < WristInfoBar.TextWidth(gm, WristInfoBar.PositionTemplate(3), 26),
                    $"Coordinates alone: 1 integer digit gives a narrower bar than 3 ({small.Width} < {big.Width})");
                bool biggest = true;
                foreach (var grid in new[] { g4, g6 })
                {
                    var l = Alone(grid, new Vector3(1.25f, 0.5f, 3.4f), new Vector3(1, 2, 3));
                    if (!l.OneLineCoordinates) { biggest = false; continue; }
                    string joined = string.Join(WristInfoBar.CoordSeparator, WristInfoBar.PositionTemplate(1), DashboardPanel.CoordinateLines(new(0, 0, 0), new Vector3(-188.8f, -188.8f, -188.8f))[1]);
                    int avail = grid.TextureWidth - pad;
                    biggest &= l.Lines[0].Size >= WristInfoBar.CoordMin && (l.Lines[0].Size >= WristInfoBar.CoordLineMax || WristInfoBar.TextWidth(gm, joined, l.Lines[0].Size + 1) > avail);
                }
                Check(biggest, "Coordinates alone in one line use the biggest size that fits");

                // A decimal sign that is neither '.' nor ',' still counts the digits, and the bar is not cut under that culture.
                var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
                odd.NumberFormat.NumberDecimalSeparator = "٫";
                var oddBefore = CultureInfo.CurrentCulture;
                try
                {
                    CultureInfo.CurrentCulture = odd;
                    var oddLayout = Alone(g4, new Vector3(-123.45f, 12.3f, -45.6f), new Vector3(-12.3f, 123.4f, 4.5f));
                    Check(WristInfoBar.IntegerDigits(oddLayout.Lines[0].Text) == 3 && oddLayout.Lines.All(line => WristInfoBar.TextWidth(gm, line.Text, line.Size) <= line.Box.Width),
                        "With an unusual decimal sign the digits are counted and the text is not cut");
                    CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                    var deLayout = Alone(g2, new Vector3(-12.5f, 1, 2), new Vector3(-188.8f, -188.8f, -188.8f));
                    Check(deLayout.Lines.All(line => WristInfoBar.TextWidth(gm, line.Text, line.Size) <= line.Box.Width), "With a decimal comma the worst rotation line is not cut");
                }
                finally { CultureInfo.CurrentCulture = oddBefore; }
            }
        }

        // ---- The bar sits straight above the panel ----
        var panelGrid = WristLayout.All;
        var barLayout = WristInfoBar.Layout(WristInfoBar.Texts(true, true, worstTime, offset, rotation), panelGrid.TextureWidth);
        var barUpload = WristInfoBar.UploadSizeFor(barLayout, panelGrid);
        float panelWidth = WristMenu.WidthFor(70, panelGrid), panelHeight = WristMenu.HeightFor(panelWidth, panelGrid);
        var relative = WristMenu.DefaultPose(WristMenuHand.Right);
        float barWidthMetres = panelWidth * barLayout.Width / panelGrid.TextureWidth, barHeight = WristInfoBar.HeightMetres(barWidthMetres, barUpload);
        var above = WristInfoBar.PoseAbove(relative, panelWidth, panelHeight, barHeight, panelGrid.TextureWidth);
        var local = WristMenu.Multiply(WristMenu.Inverse(relative), above); // the bar in the panel's own frame
        float gapMetres = local.Position.Y - barHeight / 2 - panelHeight / 2;
        Check(Math.Abs(local.Position.X) < 1e-5f && Math.Abs(local.Position.Z) < 1e-5f && gapMetres > 0 && gapMetres < barHeight / 2 &&
            (local.Rotate(Vector3.UnitX) - Vector3.UnitX).Length() < 1e-4f && (local.Rotate(Vector3.UnitY) - Vector3.UnitY).Length() < 1e-4f && (local.Rotate(Vector3.UnitZ) - Vector3.UnitZ).Length() < 1e-4f &&
            barUpload.Width <= panelGrid.UploadSize.Width && barHeight > 0 && barHeight < panelHeight / 2,
            "The info bar sits in the panel's plane, centred above its top edge with a small gap and no overlap");

        // A narrower bar (time with two coordinate lines) is still centred above the panel, in its plane.
        foreach (int columns in new[] { 1, 2, 3, 4 })
        {
            var narrowGrid = WristLayout.Create(new string?[columns], columns, 1, null);
            var narrow = WristInfoBar.Layout(WristInfoBar.Texts(true, true, worstTime, offset, rotation), narrowGrid.TextureWidth);
            var narrowUpload = WristInfoBar.UploadSizeFor(narrow, narrowGrid);
            float narrowPanelWidth = WristMenu.WidthFor(70, narrowGrid), narrowPanelHeight = WristMenu.HeightFor(narrowPanelWidth, narrowGrid);
            float narrowBarHeight = WristInfoBar.HeightMetres(narrowPanelWidth * narrow.Width / narrowGrid.TextureWidth, narrowUpload);
            var narrowAbove = WristInfoBar.PoseAbove(relative, narrowPanelWidth, narrowPanelHeight, narrowBarHeight, narrowGrid.TextureWidth);
            var narrowLocal = WristMenu.Multiply(WristMenu.Inverse(relative), narrowAbove);
            Check(narrow.Width < narrowGrid.TextureWidth && Math.Abs(narrowLocal.Position.X) < 1e-5f && narrowUpload.Width < narrowGrid.UploadSize.Width,
                $"Time with two coordinate lines on {columns} column(s): a narrower bar ({narrow.Width} of {narrowGrid.TextureWidth}) that stays centred above the panel");
        }

        // ---- The bar is lit like an active wrist button: lit colours, lit label colour ----
        {
            var litLayout = WristInfoBar.Layout(WristInfoBar.Texts(true, true, worstTime, offset, rotation), panelGrid.TextureWidth);
            var litUpload = WristInfoBar.UploadSizeFor(litLayout, panelGrid);
            var litPixels = WristInfoBar.Render(litLayout, litUpload);
            Color start = WristMenu.LitStart, end = WristMenu.LitEnd, label = WristMenu.LitLabel;
            const int slack = 24;
            int sampleX = (int)((WristInfoBar.Inset + WristInfoBar.PadX / 2) * litUpload.Width / (float)litLayout.Width);
            int inRange = 0, samples = 0;
            for (int y = litUpload.Height / 4; y < litUpload.Height * 3 / 4; y++)
            {
                int i = (y * litUpload.Width + sampleX) * 4;
                samples++;
                bool Within(byte v, int a, int b) => v >= Math.Min(a, b) - slack && v <= Math.Max(a, b) + slack;
                if (litPixels[i + 3] > 240 && Within(litPixels[i], start.R, end.R) && Within(litPixels[i + 1], start.G, end.G) && Within(litPixels[i + 2], start.B, end.B)) inRange++;
            }
            int labelPixels = 0;
            for (int i = 0; i < litPixels.Length; i += 4)
                if (litPixels[i + 3] > 240 && Math.Abs(litPixels[i] - label.R) + Math.Abs(litPixels[i + 1] - label.G) + Math.Abs(litPixels[i + 2] - label.B) < 30) labelPixels++;
            Check(samples > 0 && inRange == samples && labelPixels > 30, $"The info bar background is in the lit colour range (not the dark glass) and its text is the lit label colour ({inRange}/{samples} sampled, {labelPixels} label pixels)");
        }

        // ---- Update gate ----
        var gate = new WristInfoBarGate();
        var a = new InfoBarTexts("2:35 PM", "c1");
        var b = a with { Coordinates = "c2" };
        var c = b with { Coordinates = "c3" };
        bool first = gate.Due(a, 1, 723, 1000), same = !gate.Due(a, 1, 723, 1500);
        bool held = !gate.Due(b, 1, 723, 1050) && !gate.Due(b, 1, 723, 1099), arrives = gate.Due(b, 1, 723, 1100);
        bool heldAgain = !gate.Due(c, 1, 723, 1150), lastArrives = gate.Due(c, 1, 723, 1200) && !gate.Due(c, 1, 723, 1300);
        bool timeAtOnce = gate.Due(c with { Time = "2:36 PM" }, 1, 723, 1201);
        bool accentAtOnce = gate.Due(c with { Time = "2:36 PM" }, 2, 723, 1202), widthAtOnce = gate.Due(c with { Time = "2:36 PM" }, 2, 253, 1203);
        bool kindAtOnce = gate.Due(new InfoBarTexts("2:36 PM", null), 2, 253, 1204) && gate.Due(new InfoBarTexts("2:36 PM", "c1"), 2, 253, 1205);
        gate.Clear();
        bool clearedDraws = gate.Due(new InfoBarTexts("2:36 PM", "c1"), 2, 253, 1206) && !gate.Due(new InfoBarTexts("2:36 PM", "c1"), 2, 253, 1207);
        bool patternAtOnce = gate.Due(new InfoBarTexts("2:36 PM", "c1"), 2, 253, 1208, 66) && !gate.Due(new InfoBarTexts("2:36 PM", "c1"), 2, 253, 1209, 66) && gate.Due(new InfoBarTexts("2:36 PM", "c1"), 2, 253, 1210, 132);
        // A burst of changing coordinates draws at most every 100 ms, and the last value arrives within 100 ms of the last change.
        var burst = new WristInfoBarGate();
        int draws = 0;
        long t;
        for (t = 0; t <= 2000; t += 11)
            if (burst.Due(new InfoBarTexts("t", "c" + t), 1, 723, t)) draws++;
        long lastChange = t - 11;
        var lastValue = new InfoBarTexts("t", "c" + lastChange);
        long arrivedAt = lastChange;
        while (!burst.Due(lastValue, 1, 723, arrivedAt) && arrivedAt < lastChange + 1000) arrivedAt++;
        bool nothingPending = !burst.Due(lastValue, 1, 723, arrivedAt + 500);
        Check(first && same && held && arrives && heldAgain && lastArrives && timeAtOnce && accentAtOnce && widthAtOnce && kindAtOnce && clearedDraws && patternAtOnce &&
            draws >= 15 && draws <= 22 && arrivedAt - lastChange <= WristInfoBarGate.CoordinateIntervalMs && nothingPending,
            "The info bar gate draws nothing while nothing changes, holds a coordinate change for 100 ms but lets the last value through, and draws a time, accent, size, kind or pattern time change at once");
    }
}
