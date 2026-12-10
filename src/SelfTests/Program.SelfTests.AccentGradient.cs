// Program: self-test checks for the second accent colour (Color 2): settings, InterfaceStyle (auto Color 2, version), the shared lit gradient, the Accent color picker and the lit dashboard fills.
internal static partial class Program
{
    /// <summary>Pairs (Color 1, Color 2) whose label must stay readable along the whole lit gradient: the hard ones and equal colours.</summary>
    private static readonly (int One, int Two)[] AccentHardPairs =
        [(0xFFFF00, 0x0000FF), (0x000000, 0xFFFFFF), (0xFFFFFF, 0x000000), (0xFF0000, 0x00FF00), (0x6E00FF, 0x6E00FF), (0xFFFF00, 0xFFFF00), (0x00E5FF, 0xFF2A2A), (0x808080, 0x808080)];

    private static void TestAccentGradient(SelfTestContext ctx)
    {
        try
        {
            AccentGradientSettings();
            AccentGradientStyle();
            AccentGradientLit();
            AccentGradientPicker();
            AccentGradientPanel(ctx);
        }
        finally { InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb); }
    }

    private static Color Rgb(int rgb) => Color.FromArgb(0xFF, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);

    private static void AccentGradientSettings()
    {
        string path = Path.Combine(Path.GetTempPath(), $"ovr-accent2-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            File.WriteAllText(path, "{}");
            var none = file.Load();
            Check(none.AccentColor2 is null && none.ResolvedAccentColor2() == InterfaceStyle.AutoAccent2(InterfaceStyle.DefaultAccentRgb),
                "A settings file without Color 2 loads as the default accent with its hue turned (auto Color 2)");
            File.WriteAllText(path, """{"PlaySpaceCenterColor":65280}""");
            Check(file.Load().ResolvedAccentColor2() == InterfaceStyle.AutoAccent2(0x00FF00),
                "A settings file with a Color 1 but no Color 2 loads Color 2 as that colour with its hue turned");
            file.Save(none with { PlaySpaceCenterColor = 0x336699, AccentColor2 = 0x12AB34 });
            var back = file.Load();
            Check(back is { AccentColor2: 0x12AB34, PlaySpaceCenterColor: 0x336699 } && back.ResolvedAccentColor2() == 0x12AB34, "An explicit Color 2 survives a reload");
            using var ui = new MainWindow(connectOnShow: false);
            Check(ui.PanelStateNow.AccentColor2 is int real && real == InterfaceStyle.DefaultAccent2Rgb && ui.SettingsNow.AccentColor2 == real,
                "A fresh main window carries (and saves) the default Color 2, a real colour");
        }
        finally
        {
            foreach (var leftover in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(path) + "*").Append(path))
                try { File.Delete(leftover); } catch (IOException) { }
        }
    }

    private static void AccentGradientStyle()
    {
        var one = Rgb(0x6E00FF);
        float shift = (Rgb(InterfaceStyle.AutoAccent2(0x6E00FF)).GetHue() - one.GetHue() + 360) % 360;
        Check(Math.Abs(shift - 20) < 2, $"Auto Color 2 is Color 1 with its hue turned 20 degrees (turned {shift:0.0})");
        InterfaceStyle.SetAccent(0x6E00FF);
        Check(InterfaceStyle.Accent2IsAuto && Math.Abs((InterfaceStyle.Accent2.GetHue() - InterfaceStyle.Accent.GetHue() + 360) % 360 - 20) < 2,
            "With no second colour given, Accent2 is the accent with its hue turned 20 degrees and says it is auto");
        int version = InterfaceStyle.AccentVersion;
        bool sameAuto = InterfaceStyle.SetAccent(0x6E00FF);
        Check(!sameAuto && InterfaceStyle.AccentVersion == version, "The same colours again do not raise the accent version");
        bool toExplicit = InterfaceStyle.SetAccent(0x6E00FF, 0x00FFAA);
        Check(toExplicit && InterfaceStyle.AccentVersion == version + 1 && !InterfaceStyle.Accent2IsAuto && InterfaceStyle.Accent2.ToArgb() == Rgb(0x00FFAA).ToArgb(),
            "Giving an explicit Color 2 raises the accent version and sets Accent2");
        bool sameExplicit = InterfaceStyle.SetAccent(0x6E00FF, 0x00FFAA);
        Check(!sameExplicit && InterfaceStyle.AccentVersion == version + 1, "The same two colours again do not raise the accent version");
        bool onlyTwo = InterfaceStyle.SetAccent(0x6E00FF, 0x00FFAB);
        Check(onlyTwo && InterfaceStyle.AccentVersion == version + 2, "Changing only Color 2 raises the accent version");
        bool toAuto = InterfaceStyle.SetAccent(0x6E00FF);
        Check(toAuto && InterfaceStyle.AccentVersion == version + 3 && InterfaceStyle.Accent2IsAuto, "Going from explicit back to auto raises the accent version");
        int before = InterfaceStyle.AccentVersion;
        InterfaceStyle.ApplyAccentQuietly(0x00FF00, 0xFF0000);
        Check(InterfaceStyle.AccentVersion == before && !InterfaceStyle.Accent2IsAuto && InterfaceStyle.Accent2.ToArgb() == Rgb(0xFF0000).ToArgb(), "The quiet change takes both colours without raising the version");
        InterfaceStyle.ApplyAccentQuietly(0x6E00FF);
        Check(InterfaceStyle.AccentVersion == before && InterfaceStyle.Accent2IsAuto, "The quiet change with one colour goes back to auto");
    }

    private static void AccentGradientLit()
    {
        // Old wrist look (before Color 2), written out here: in auto the shared function must give exactly this.
        static (Color Start, Color End, Color Label) Old(Color accent)
        {
            bool white = InterfaceStyle.ContrastRatio(WristMenu.LabelColor, accent) >= 3.0;
            var label = white ? WristMenu.LabelColor : Color.FromArgb(0x10, 0x11, 0x16);
            var toward = white ? Color.Black : Color.White;
            Color start = default, end = default;
            for (int step = 0; step <= 50; step++)
            {
                var fill = InterfaceStyle.Blend(accent, toward, Math.Min(1, step * .02f));
                start = InterfaceStyle.Blend(fill, Color.White, .10f);
                end = InterfaceStyle.Blend(InterfaceStyle.RotateHue(fill, 20), Color.Black, .10f);
                double worst = double.MaxValue;
                for (int point = 0; point <= 8; point++) worst = Math.Min(worst, InterfaceStyle.ContrastRatio(label, InterfaceStyle.Blend(start, end, point / 8f)));
                if (worst >= 4.5) break;
            }
            return (start, end, label);
        }
        bool same = true;
        string different = "";
        foreach (int accent in WristLookAccents)
        {
            var color = Rgb(accent);
            var (start, end, label) = InterfaceStyle.LitColors(color, InterfaceStyle.RotateHue(color, 20), true);
            var old = Old(color);
            if (start != old.Start || end != old.End || label != old.Label) { same = false; different += $" {accent:X6}"; }
        }
        Check(same, $"In auto the shared lit function gives exactly the old wrist look for every tested accent (different:{different})");

        // Explicit: the end follows Color 2's hue (saturated pairs), and the label reaches 4.5 at all 9 points for the hard pairs.
        bool hueFollows = true;
        string hueWorst = "";
        foreach (var (a, b) in new[] { (0xFF0000, 0x0000FF), (0x00A0FF, 0xFF8000), (0x6E00FF, 0x00FFAA), (0x00FF00, 0xFF00FF) })
        {
            var (_, end, _) = InterfaceStyle.LitColors(Rgb(a), Rgb(b), false);
            float gap = Math.Abs(end.GetHue() - Rgb(b).GetHue());
            gap = Math.Min(gap, 360 - gap);
            if (gap > 8) { hueFollows = false; hueWorst += $" {a:X6}->{b:X6}: {gap:0}"; }
        }
        Check(hueFollows, $"With an explicit Color 2 the end of the lit gradient has Color 2's hue (off by more than 8 degrees:{hueWorst})");
        double worstContrast = double.MaxValue;
        string worstPair = "";
        foreach (var (a, b) in AccentHardPairs)
        {
            var (start, end, label) = InterfaceStyle.LitColors(Rgb(a), Rgb(b), false);
            for (int point = 0; point <= 8; point++)
            {
                double ratio = InterfaceStyle.ContrastRatio(label, InterfaceStyle.Blend(start, end, point / 8f));
                if (ratio < worstContrast) { worstContrast = ratio; worstPair = $"{a:X6}->{b:X6}"; }
            }
            // The dashboard caches the same result when the accent is applied (near-black picks are lifted first).
            InterfaceStyle.SetAccent(a, b);
            for (int point = 0; point <= 8; point++)
            {
                double ratio = InterfaceStyle.ContrastRatio(InterfaceStyle.LitText, InterfaceStyle.Blend(InterfaceStyle.LitStart, InterfaceStyle.LitEnd, point / 8f));
                if (ratio < worstContrast) { worstContrast = ratio; worstPair = $"{a:X6}->{b:X6} (dashboard)"; }
            }
            // The wrist menu reads the same colours (tamed).
            for (int point = 0; point <= 8; point++)
            {
                double ratio = InterfaceStyle.ContrastRatio(WristMenu.LitLabel, WristMenu.LitAt(point / 8f));
                if (ratio < worstContrast) { worstContrast = ratio; worstPair = $"{a:X6}->{b:X6} (wrist)"; }
            }
        }
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        Check(worstContrast >= 4.5, $"The label reaches contrast 4.5 at all 9 points of the lit gradient for the hard pairs, equal colours, the dashboard and the wrist (worst {worstContrast:0.00} at {worstPair})");
    }

    private static void AccentGradientPicker()
    {
        using var ui = new MainWindow(connectOnShow: false);
        ui.Act(DashboardAction.Settings);
        ui.Act(DashboardAction.PickCenterColor);
        var opened = ui.PanelStateNow;
        Check(opened.CenterColorPickerOpen && !opened.AccentColorPick2, "The accent picker opens with Color 1 picked");
        ui.Act(DashboardAction.AccentColorPick);
        Check(ui.PanelStateNow.AccentColorPick2, "The Edit chooser switches to Color 2");
        ui.Act(DashboardAction.AccentColorPick);
        Check(!ui.PanelStateNow.AccentColorPick2, "The Edit chooser switches back to Color 1");

        static int redOf(int rgb) => (rgb >> 16) & 0xff;
        static int greenOf(int rgb) => (rgb >> 8) & 0xff;
        ui.Act(DashboardAction.CenterColorChannel + 0 * DashboardPanel.ColorChannelValues + (redOf(opened.PlaySpaceCenterColor) ^ 0x55));
        var changedOne = ui.PanelStateNow;
        Check(changedOne.PlaySpaceCenterColor != opened.PlaySpaceCenterColor && changedOne.AccentColor2 == opened.AccentColor2, "With Color 1 picked the sliders change only Color 1");
        ui.Act(DashboardAction.AccentColorPick);
        ui.Act(DashboardAction.CenterColorChannel + 1 * DashboardPanel.ColorChannelValues + (greenOf(opened.AccentColor2!.Value) ^ 0x55));
        var changedBoth = ui.PanelStateNow;
        Check(changedBoth.AccentColor2 != opened.AccentColor2 && changedBoth.PlaySpaceCenterColor == changedOne.PlaySpaceCenterColor && changedBoth.AccentColor2 == ((opened.AccentColor2 & ~0xff00) | ((greenOf(opened.AccentColor2.Value) ^ 0x55) << 8)),
            "With Color 2 picked the sliders change only Color 2 (the channel of the right colour)");

        ui.Act(DashboardAction.CancelColorPicker);
        Check(ui.PanelStateNow.DiscardPrompt && ui.PanelStateNow.CenterColorPickerOpen, "Cancel asks first when only the colours changed");
        ui.Act(DashboardAction.DiscardChanges);
        var discarded = ui.PanelStateNow;
        Check(!discarded.CenterColorPickerOpen && discarded.PlaySpaceCenterColor == opened.PlaySpaceCenterColor && discarded.AccentColor2 == opened.AccentColor2,
            "Discard puts both colours back");

        ui.Act(DashboardAction.PickCenterColor);
        Check(!ui.PanelStateNow.AccentColorPick2, "The picker opens with Color 1 picked again after Color 2 was picked before");
        ui.Act(DashboardAction.AccentColorPick);
        ui.Act(DashboardAction.CenterColorChannel + 2 * DashboardPanel.ColorChannelValues + ((opened.AccentColor2.Value & 0xff) ^ 0x55));
        ui.Act(DashboardAction.CancelColorPicker);
        Check(ui.PanelStateNow.DiscardPrompt, "Cancel asks first when only Color 2 changed");
        ui.Act(DashboardAction.KeepEditing);
        ui.Act(DashboardAction.PickCenterColor);
        var saved = ui.PanelStateNow;
        Check(!saved.CenterColorPickerOpen && saved.AccentColor2 != opened.AccentColor2 && saved.AccentColor2 == ui.SettingsNow.AccentColor2 && saved.PlaySpaceCenterColor == opened.PlaySpaceCenterColor,
            "Save keeps Color 2 and the app would save it");
        ui.Act(DashboardAction.PickCenterColor);
        ui.Act(DashboardAction.AccentColorPick);
        ui.Act(DashboardAction.CenterColorChannel + 0 * DashboardPanel.ColorChannelValues + 7);
        ui.Act(DashboardAction.AccentColorPick);
        ui.Act(DashboardAction.CenterColorChannel + 0 * DashboardPanel.ColorChannelValues + 9);
        var both = ui.PanelStateNow;
        ui.Act(DashboardAction.PickCenterColor);
        Check(ui.PanelStateNow.PlaySpaceCenterColor == both.PlaySpaceCenterColor && ui.PanelStateNow.AccentColor2 == both.AccentColor2 && both.PlaySpaceCenterColor != saved.PlaySpaceCenterColor,
            "Save keeps both colours when both were changed");
    }

    private static void AccentGradientPanel(SelfTestContext ctx)
    {
        var page = ctx.Panel with { Connected = true, SettingsOpen = true, CenterColorPickerOpen = true, PlaySpaceCenterColor = 0x6E00FF, AccentColor2 = 0x00FFAA, AccentColorPick2 = true };
        var rows = DashboardPanel.ColorPickerRows(page);
        var chooser = rows.Single(row => row.Kind == RowKind.Segment);
        var colour1Chip = chooser.Chip(0);
        var colour2Chip = chooser.Chip(1);
        var otherPicked = DashboardPanel.ColorPickerRows(page with { AccentColorPick2 = false }).Single(row => row.Kind == RowKind.Segment);
        Check(chooser.Action == DashboardAction.AccentColorPick && chooser.Label == "Edit" && chooser.Value == "Color 1|Color 2" && chooser.On && !otherPicked.On &&
            chooser.Tile.Contains(colour1Chip) && chooser.Tile.Contains(colour2Chip) && !colour1Chip.IntersectsWith(colour2Chip) && colour1Chip.Width == colour2Chip.Width &&
            colour1Chip.Width * 2 + 4 == DashboardPanel.ControlWidth,
            "The Edit chooser is one row with two chips, Color 1 and Color 2, side by side inside its tile");
        Check(DashboardPanel.HitTest(Centre(colour1Chip), page) == DashboardAction.AccentColorPick && DashboardPanel.HitTest(Centre(colour2Chip), page) == DashboardAction.None &&
            DashboardPanel.HitTest(Centre(colour2Chip), page with { AccentColorPick2 = false }) == DashboardAction.AccentColorPick &&
            DashboardPanel.HitTest(Centre(colour1Chip), page with { AccentColorPick2 = false }) == DashboardAction.None &&
            DashboardPanel.HitTest(new Point(chooser.Tile.X + 20, chooser.Tile.Y + 29), page) == DashboardAction.None &&
            DashboardPanel.HitTarget(new Point(colour1Chip.X + 2, chooser.Tile.Y + 1), page).Bounds is { Height: DashboardPanel.RowHeight } hitBounds && hitBounds.Y == chooser.Tile.Y,
            "Only the chip that is not picked answers with AccentColorPick (the picked chip and the label do nothing)");

        // The three sliders sit under the chooser, one under the other, and the cards end above the footer; each hits where it is drawn (the left end of its track shows the start of its gradient).
        var targets = PanelTargets(page);
        var sliders = Enumerable.Range(0, 3).Select(channel => targets.First(t => t.Action >= DashboardAction.CenterColorChannel + channel * DashboardPanel.ColorChannelValues &&
            t.Action < DashboardAction.CenterColorChannel + (channel + 1) * DashboardPanel.ColorChannelValues).Bounds).ToArray();
        Check(chooser.Tile.Bottom <= sliders[0].Y && sliders[0].Bottom <= sliders[1].Y && sliders[1].Bottom <= sliders[2].Y && targets.All(t => t.Bounds.Bottom < 714 || t.Bounds.Y >= 714),
            "The chooser row, then Red, Green and Blue sit one under the other and every control of the page ends above the footer");
        using (var shot = new DashboardPanel())
        {
            foreach (bool second in new[] { false, true })
            {
                var state = page with { AccentColorPick2 = second };
                shot.Render(state);
                int picked = second ? state.AccentColor2!.Value : state.PlaySpaceCenterColor;
                for (int channel = 0; channel < 3; channel++)
                {
                    var track = sliders[channel];
                    int shiftBits = (2 - channel) * 8, baseRgb = picked & ~(255 << shiftBits), value = (picked >> shiftBits) & 0xff;
                    // The thumb covers the end of the track where the value is: look at the other end (the start of the gradient, or its end).
                    bool lookAtStart = value >= 128;
                    var pixel = shot.Frame.GetPixel(lookAtStart ? track.X + 6 : track.Right - 7, track.Y + track.Height / 2);
                    var expected = Rgb(lookAtStart ? baseRgb : baseRgb | (255 << shiftBits));
                    bool near = Math.Abs(pixel.R - expected.R) <= 10 && Math.Abs(pixel.G - expected.G) <= 10 && Math.Abs(pixel.B - expected.B) <= 10;
                    Check(near && DashboardPanel.HitTest(Centre(track), state) >= DashboardAction.CenterColorChannel,
                        $"The {(second ? "Color 2" : "Color 1")} slider {channel} is drawn where it hits, from the picked colour ({pixel} against {expected})");
                }
            }
        }

        // The active tab pill is lit: with different colours its left and right end differ in hue, with equal colours they do not.
        var normal = ctx.Panel with { Connected = true, SettingsOpen = false, CenterColorPickerOpen = false, Mode = TeleportMode.Normal, PlaySpaceCenterColor = 0x6E00FF };
        // The active tab answers no click, so it is the free slot among the tabs that do.
        Rectangle ActiveTab()
        {
            var tabs = new HashSet<Rectangle>();
            for (int x = 0; x < DashboardPanel.Width; x += 2)
                if (DashboardPanel.HitTarget(new PointF(x, 92), normal) is { Action: not DashboardAction.None } hit && hit.Bounds.Height is >= 40 and <= 56) tabs.Add(hit.Bounds);
            var present = tabs.OrderBy(tab => tab.X).ToList();
            int pitch = present.Zip(present.Skip(1), (a, b) => b.X - a.X).Min();
            for (int slot = 0; slot < 5; slot++)
                if (!present.Any(tab => tab.X == 16 + slot * pitch)) return new Rectangle(16 + slot * pitch, present[0].Y, present[0].Width, present[0].Height);
            return Rectangle.Empty;
        }
        using var panel = new DashboardPanel();
        panel.Render(normal with { AccentColor2 = 0x00FFAA });
        var tab = ActiveTab();
        var left = panel.Frame.GetPixel(tab.X + 30, tab.Y + 38);
        var right = panel.Frame.GetPixel(tab.Right - 30, tab.Y + 38);
        float apart = Math.Abs(left.GetHue() - right.GetHue());
        Check(tab.Width > 100 && Math.Min(apart, 360 - apart) >= 40, $"The active tab pill fades from Color 1 to a different Color 2: left hue {left.GetHue():0}, right hue {right.GetHue():0}");
        panel.Render(normal with { AccentColor2 = 0x6E00FF });
        left = panel.Frame.GetPixel(tab.X + 30, tab.Y + 38);
        right = panel.Frame.GetPixel(tab.Right - 30, tab.Y + 38);
        apart = Math.Abs(left.GetHue() - right.GetHue());
        Check(Math.Min(apart, 360 - apart) < 8, $"With Color 2 equal to Color 1 the hue does not change along the active tab pill: left hue {left.GetHue():0}, right hue {right.GetHue():0}");
    }
}
