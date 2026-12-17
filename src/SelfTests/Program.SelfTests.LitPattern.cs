// Program: self-test checks for the lit liquid pattern (LitPattern): determinism, different options, colour range, smoothness, both colours, round drops (not streaks), drop colour share, colour change without a new tone map, the plain switch track, label contrast on a lit tile, wrist sprite and moved buttons, the idle wrist face colour.
using System.Drawing.Drawing2D;

internal static partial class Program
{
    private static void TestLitPattern()
    {
        try
        {
            LitPatternBitmaps();
            LitPatternLiquid();
            LitPatternDashboard();
            LitPatternWrist();
        }
        finally { InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb); }
    }

    private static Color[,] LitPixels(Bitmap bitmap)
    {
        var pixels = new Color[bitmap.Width, bitmap.Height];
        for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++) pixels[x, y] = bitmap.GetPixel(x, y);
        return pixels;
    }

    private static int LitDiffering(Color[,] a, Color[,] b)
    {
        int count = 0;
        for (int y = 0; y < a.GetLength(1); y++)
            for (int x = 0; x < a.GetLength(0); x++)
                if (Math.Abs(a[x, y].R - b[x, y].R) + Math.Abs(a[x, y].G - b[x, y].G) + Math.Abs(a[x, y].B - b[x, y].B) > 6) count++;
        return count;
    }

    /// <summary>The per-run salt: 0 = the old seeds, other salts = other seeds and pixels, the same salt = the same seed. Always restored to 0.</summary>
    private static void LitPatternSalt(Color start, Color end)
    {
        int saved = LitPattern.Salt;
        try
        {
            LitPattern.Salt = 0;
            uint hash = 2166136261;
            foreach (char c in "Space Drag")
            {
                hash = unchecked((hash ^ (uint)(c & 0xff)) * 16777619);
                hash = unchecked((hash ^ (uint)(c >> 8)) * 16777619);
            }
            int plain = LitPattern.Seed("Space Drag");
            Check(plain == unchecked((int)hash), "Salt 0 gives the old stable seed");
            LitPattern.Salt = 12345;
            int a = LitPattern.Seed("Space Drag"), again = LitPattern.Seed("Space Drag");
            LitPattern.Salt = 67890;
            int b = LitPattern.Seed("Space Drag");
            Check(a == again && a != plain && b != plain && a != b, "A salt changes the seed, the same salt keeps it, two salts differ");
            using var pa = LitPattern.Render(a, 140, 92, start, end);
            using var pb = LitPattern.Render(b, 140, 92, start, end);
            Check(LitDiffering(LitPixels(pa), LitPixels(pb)) > 140 * 92 / 8, "Two salts give clearly different pixels for the same option");
            LitPattern.Randomize();
            Check(LitPattern.Salt != 0, "Randomize sets a non-zero salt");
        }
        finally { LitPattern.Salt = saved; }
    }

    private static void LitPatternBitmaps()
    {
        var start = Rgb(0x6E00FF);
        var end = Rgb(0xFF3AA0);
        Check(LitPattern.Seed("Space Drag") == LitPattern.Seed("Space Drag") && LitPattern.Seed("Space Drag") != LitPattern.Seed("Flight"),
            "The pattern seed of a text is stable and differs between options");
        LitPatternSalt(start, end);
        foreach (var (width, height) in new[] { (500, 56), (140, 92), (76, 42) })
        {
            using var one = LitPattern.Render(LitPattern.Seed("Boundaries"), width, height, start, end);
            using var again = LitPattern.Render(LitPattern.Seed("Boundaries"), width, height, start, end);
            using var other = LitPattern.Render(LitPattern.Seed("Walls"), width, height, start, end);
            var a = LitPixels(one);
            Check(LitDiffering(a, LitPixels(again)) == 0, $"The same seed, size and colours give the same pixels ({width} x {height})");
            int differing = LitDiffering(a, LitPixels(other));
            Check(differing > width * height / 8, $"Two different options give clearly different patterns ({width} x {height}: {differing} of {width * height} pixels differ)");
        }

        // Range, smoothness and both colours for many seeds on a wide tile and a button.
        int outOfRange = 0, worstStep = 0, noStart = 0, noEnd = 0;
        for (int i = 0; i < 24; i++)
            foreach (var (width, height) in new[] { (500, 56), (140, 92) })
            {
                using var bitmap = LitPattern.Render(LitPattern.Seed("option " + i), width, height, start, end);
                int nearStart = 0, nearEnd = 0;
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        var c = bitmap.GetPixel(x, y);
                        if (c.A != 255 || c.R < Math.Min(start.R, end.R) - 1 || c.R > Math.Max(start.R, end.R) + 1 || c.G < Math.Min(start.G, end.G) - 1 || c.G > Math.Max(start.G, end.G) + 1 ||
                            c.B < Math.Min(start.B, end.B) - 1 || c.B > Math.Max(start.B, end.B) + 1) outOfRange++;
                        float t = (c.G - start.G) / (float)(end.G - start.G);
                        if (t < .3f) nearStart++;
                        if (t > .7f) nearEnd++;
                        if (x > 0) { var l = bitmap.GetPixel(x - 1, y); worstStep = Math.Max(worstStep, Math.Max(Math.Abs(c.R - l.R), Math.Max(Math.Abs(c.G - l.G), Math.Abs(c.B - l.B)))); }
                        if (y > 0) { var u = bitmap.GetPixel(x, y - 1); worstStep = Math.Max(worstStep, Math.Max(Math.Abs(c.R - u.R), Math.Max(Math.Abs(c.G - u.G), Math.Abs(c.B - u.B)))); }
                    }
                if (nearStart < width * height / 50) noStart++;
                if (nearEnd < width * height / 50) noEnd++;
            }
        Check(outOfRange == 0, $"Every pattern pixel lies between the start and the end colour ({outOfRange} pixels outside)");
        Check(worstStep <= 64, $"The pattern has soft edges: the largest step between neighbour pixels is {worstStep} levels (limit 64, a hard edge steps over 140)");
        Check(noStart == 0 && noEnd == 0, $"Both colours show in every pattern (patterns without the start colour: {noStart}, without the end colour: {noEnd})");
    }

    private static void LitPatternLiquid()
    {
        var start = Rgb(0x6E00FF);
        var end = Rgb(0xFF3AA0);
        // Round drops, not streaks: neighbour changes along x and along y are alike (square and wide tile); the drop colour covers a fair share of the area.
        var worstRatio = (Low: double.MaxValue, High: 0.0);
        double lowCover = 1, highCover = 0, wideLow = double.MaxValue, wideHigh = 0;
        string worstAt = "";
        foreach (var (width, height) in new[] { (100, 100), (500, 56), (140, 92), (560, 76) })
            for (int i = 0; i < 8; i++)
            {
                using var bitmap = LitPattern.Render(LitPattern.Seed("liquid " + i), width, height, start, end);
                double horizontal = 0, vertical = 0;
                int drop = 0;
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        int r = bitmap.GetPixel(x, y).R;
                        if (x > 0) horizontal += Math.Abs(r - bitmap.GetPixel(x - 1, y).R);
                        if (y > 0) vertical += Math.Abs(r - bitmap.GetPixel(x, y - 1).R);
                        if (r > (start.R + end.R) / 2) drop++;
                    }
                double ratio = horizontal / Math.Max(vertical, 1);
                if (width > 3 * height)
                {
                    // A wide flat tile: the drops are bigger than the tile is high, so it cuts them off at the top and bottom and the colour changes mostly along the width.
                    wideLow = Math.Min(wideLow, ratio);
                    wideHigh = Math.Max(wideHigh, ratio);
                }
                else
                {
                    if (ratio < worstRatio.Low || ratio > worstRatio.High) worstAt = $"{width} x {height} seed {i}";
                    worstRatio = (Math.Min(worstRatio.Low, ratio), Math.Max(worstRatio.High, ratio));
                }
                double cover = drop / (double)(width * height);
                lowCover = Math.Min(lowCover, cover);
                highCover = Math.Max(highCover, cover);
            }
        Check(worstRatio.Low >= .5 && worstRatio.High <= 2, $"The drops are round, not streaks, on a square or button shape: horizontal and vertical change per pixel are alike (ratio {worstRatio.Low:0.00} to {worstRatio.High:0.00}, limit 0.5 to 2, last extreme at {worstAt})");
        // One or two drops far bigger than the tile is high: the colour changes almost only along the width there, so only the lower limit (no streaks along the width) applies.
        Check(wideLow >= .5, $"On a wide flat tile the huge drops are cut off at the top and bottom, never long streaks along the width (horizontal to vertical change {wideLow:0.00} to {wideHigh:0.00}, at least 0.5)");
        Check(lowCover >= .25 && highCover <= .70, $"The drop colour covers between 25 % and 70 % of every pattern ({lowCover:P0} to {highCover:P0})");

        // A colour change only re-colours: no new tone map, and the cache does not grow (one coloured bitmap per shape).
        using var canvas = new Bitmap(500, 56);
        using var g = Graphics.FromImage(canvas);
        using var shape = new GraphicsPath();
        var area = new RectangleF(0, 0, 500, 56);
        shape.AddRectangle(area);
        int seed = LitPattern.Seed("colour change");
        LitPattern.Fill(g, shape, area, seed, start, end);
        int renders = LitPattern.ToneRenders, tones = LitPattern.CachedTones, images = LitPattern.CachedImages;
        for (int i = 0; i < 60; i++) LitPattern.Fill(g, shape, area, seed, Color.FromArgb(10 + i * 3, 20, 200 - i), Color.FromArgb(250 - i * 2, 60 + i, 90));
        Check(LitPattern.ToneRenders == renders, $"A colour change does not compute the tone map again ({LitPattern.ToneRenders - renders} new)");
        Check(LitPattern.CachedTones == tones && LitPattern.CachedImages == images, $"A colour change does not grow the pattern cache (tone maps {tones} -> {LitPattern.CachedTones}, bitmaps {images} -> {LitPattern.CachedImages})");
        var last = canvas.GetPixel(250, 28);
        using var direct = LitPattern.Render(seed, 500, 56, Color.FromArgb(10 + 59 * 3, 20, 200 - 59), Color.FromArgb(250 - 59 * 2, 60 + 59, 90));
        Check(last == direct.GetPixel(250, 28), "The re-coloured cached pattern equals a freshly rendered one");
    }

    private static Bitmap LitDraw(int width, int height, Action<Graphics> draw)
    {
        var bitmap = new Bitmap(width, height);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.FromArgb(0x20, 0x22, 0x2C));
        draw(g);
        return bitmap;
    }

    private static void LitPatternDashboard()
    {
        var tile = new Rectangle(20, 20, 500, 56);
        var track = new Rectangle(tile.Right - 12 - 48, tile.Y + (tile.Height - 28) / 2, 48, 28);
        // An on switch track is one plain colour (no gradient): the pixels left of the check mark, both on a lit tile and plain, over a flat backdrop.
        foreach (bool litTile in new[] { true, false })
        {
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
            using var switchOnly = LitDraw(160, 80, g => DashboardPanel.GlassSwitch(g, new Rectangle(20, 20, 48, 28), true, onLitTile: litTile));
            var a = switchOnly.GetPixel(20 + 5, 20 + 14);
            var b = switchOnly.GetPixel(20 + 5, 20 + 19);
            var c = switchOnly.GetPixel(20 + 9, 20 + 22);
            var d = switchOnly.GetPixel(20 + 16, 20 + 24);
            Check(a == b && b == c && c == d && a.A == 255 && a == (litTile ? DashboardPanel.LitTrack : InterfaceStyle.Accent),
                $"An on switch track is one plain colour, not a gradient ({(litTile ? "on a lit tile" : "on a plain tile")})");
        }
        using var bigOnly = LitDraw(160, 90, g => DashboardPanel.GlassSwitch(g, new Rectangle(20, 20, 76, 42), true, big: true, onLitTile: true));
        Check(bigOnly.GetPixel(26, 41) == bigOnly.GetPixel(30, 30) && bigOnly.GetPixel(30, 30) == DashboardPanel.LitTrack, "The big on switch track on a lit tile is one plain colour");

        // The lit tile: same option same pixels, other option other pixels, off is not lit; the label and "On" in LitText have contrast on every pixel of the pattern.
        Bitmap Row(string label, bool on, bool enabled = true) => LitDraw(540, 96, g => DashboardPanel.SwitchTile(g, tile, label, on, enabled));
        using var rowA = Row("Show boundaries", true);
        using var rowAAgain = Row("Show boundaries", true);
        using var rowB = Row("Floor bounce", true);
        using var rowOff = Row("Show boundaries", false);
        using var rowDisabled = Row("Show boundaries", true, enabled: false);
        var pa = LitPixels(rowA);
        Check(LitDiffering(pa, LitPixels(rowAAgain)) == 0, "A lit switch row looks the same when drawn again");
        Check(LitDiffering(LitPixels(rowA), LitPixels(rowB)) > 4000, "Two lit switch rows with different labels have clearly different patterns");
        // Left of the label and the switch (top and bottom rows of the tile): lit differs from off, a disabled on row looks like off.
        int litAgainstOff = 0, disabledAgainstOff = 0;
        for (int x = tile.X + 6; x < tile.X + 460; x += 4)
            foreach (int y in new[] { tile.Y + 4, tile.Bottom - 5 })
            {
                var off = rowOff.GetPixel(x, y);
                if (Math.Abs(rowA.GetPixel(x, y).G - off.G) + Math.Abs(rowA.GetPixel(x, y).B - off.B) > 20) litAgainstOff++;
                if (rowDisabled.GetPixel(x, y) != off) disabledAgainstOff++;
            }
        Check(litAgainstOff > 100 && disabledAgainstOff == 0, $"An on row is lit with the pattern, an off row and a disabled on row are not (lit differs at {litAgainstOff} probes, disabled differs at {disabledAgainstOff})");
        using var mainOn = LitDraw(640, 120, g => DashboardPanel.MainSwitchCard(g, new Rectangle(20, 20, 560, 76), "Space Drag", true));
        using var mainOther = LitDraw(640, 120, g => DashboardPanel.MainSwitchCard(g, new Rectangle(20, 20, 560, 76), "Flight Mode", true));
        Check(LitDiffering(LitPixels(mainOn), LitPixels(mainOther)) > 4000, "The main card of two pages has two different patterns");

        double worst = double.MaxValue;
        string worstPair = "";
        var pairs = AccentHardPairs.Concat(WristLookAccents.Select(accent => (accent, accent))).ToArray();
        foreach (var (a1, a2) in pairs)
        {
            InterfaceStyle.SetAccent(a1, a2);
            foreach (var seedText in new[] { "Show boundaries", "Floor bounce", "Walls" })
            {
                using var pattern = LitPattern.Render(LitPattern.Seed(seedText), 500, 56, InterfaceStyle.LitStart, InterfaceStyle.LitEnd);
                for (int y = 0; y < pattern.Height; y += 3)
                    for (int x = 0; x < pattern.Width; x += 3)
                    {
                        double ratio = InterfaceStyle.ContrastRatio(InterfaceStyle.LitText, pattern.GetPixel(x, y));
                        if (ratio < worst) { worst = ratio; worstPair = $"{a1:X6}->{a2:X6}"; }
                    }
            }
        }
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        Check(worst >= InterfaceStyle.LabelContrastMin - .05, $"The label and the word On (LitText) keep contrast {InterfaceStyle.LabelContrastMin} on every sampled pixel of a lit tile for the hard accents (worst {worst:0.00} at {worstPair})");
    }

    private static void LitPatternWrist()
    {
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        int pad = WristMenu.OutlinePad;
        // An option keeps its pattern when it moves to another slot; two options have different patterns.
        var first = WristLayout.Create(["SpaceDrag", "Flight", "Teleport", "Circle"], 4, 1);
        var second = WristLayout.Create(["Teleport", "Circle", "Flight", "SpaceDrag"], 4, 1);
        var flyHere = WristMenu.RenderButton(TeleportMode.Flight, first, 1, null, true, default);
        var flyThere = WristMenu.RenderButton(TeleportMode.Flight, second, 2, null, true, default);
        var dragLit = WristMenu.RenderButton(TeleportMode.SpaceDrag, first, 0, null, true, default);
        Check(flyHere.SequenceEqual(flyThere), "A lit wrist button keeps its pattern when it is moved to another slot");
        int differing = 0;
        for (int i = 0; i < flyHere.Length; i += 4) if (Math.Abs(flyHere[i] - dragLit[i]) + Math.Abs(flyHere[i + 1] - dragLit[i + 1]) + Math.Abs(flyHere[i + 2] - dragLit[i + 2]) > 6) differing++;
        Check(differing > 800, $"Two lit wrist buttons have different patterns ({differing} pixels differ)");

        // The sprite of a lit button equals the button in the panel (toggle and mode).
        var layout = WristLayout.Create(["SpaceDrag", "Flight", "toggle:Walls", "toggle:IdleBobbing"], 4, 1);
        var on = new WristToggleState(WristToggleState.Bit(WristToggle.IdleBobbing), null);
        var panel = WristMenu.Render(TeleportMode.Flight, layout, null, true, on, drawBackground: false);
        bool allEqual = true;
        foreach (int slot in new[] { 1, 3 })
        {
            var sprite = WristMenu.RenderButton(TeleportMode.Flight, layout, slot, null, true, on);
            var size = WristMenu.ButtonTextureSize(layout, slot);
            var b = layout.Bounds(slot);
            for (int y = pad + 6; y < size.Height - pad - 6 && allEqual; y++)
                for (int x = pad + 6; x < size.Width - pad - 6; x++)
                {
                    int s = (y * size.Width + x) * 4, p = ((b.Y - pad + y) * layout.TextureWidth + b.X - pad + x) * 4;
                    for (int c = 0; c < 4; c++) if (Math.Abs(sprite[s + c] - panel[p + c]) > 1) { allEqual = false; break; }
                }
        }
        Check(allEqual, "The sprite of a lit wrist button (mode and toggle) is the button as the panel draws it, pattern included");

        // The idle face has more accent than before (old shares .06 / .04 / .18) and its label keeps contrast for every tested accent.
        static Color Old(int rgb, float share, Color accent) => InterfaceStyle.Blend(Rgb(rgb), accent, share);
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        var accentNow = Rgb(InterfaceStyle.DefaultAccentRgb);
        Check(WristMenu.FaceTop.GetSaturation() > Old(0x2A2D3A, .06f, accentNow).GetSaturation() + .02f && WristMenu.FaceBottom.GetSaturation() > Old(0x23262F, .04f, accentNow).GetSaturation() + .02f &&
            WristMenu.FaceTopAccent > .06f && WristMenu.FaceBottomAccent > .04f && WristMenu.FaceEdgeAccent > .18f && WristMenu.FaceTopAccent <= .2f,
            "The idle wrist face carries more accent than before, but not loud");
        double worst = double.MaxValue;
        string worstAccent = "";
        foreach (int accent in WristLookAccents.Concat([0xFF0000, 0xFF00FF, 0x7F00FF, 0x00FFFF]))
        {
            InterfaceStyle.SetAccent(accent);
            foreach (var face in new[] { WristMenu.FaceTop, WristMenu.FaceBottom })
            {
                double ratio = InterfaceStyle.ContrastRatio(WristMenu.LabelColor, face);
                if (ratio < worst) { worst = ratio; worstAccent = accent.ToString("X6"); }
            }
        }
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        Check(worst >= WristMenu.LabelContrastMin, $"The idle wrist label keeps contrast 4.5 with the stronger accent for every tested accent (worst {worst:0.00} at {worstAccent})");
    }
}
