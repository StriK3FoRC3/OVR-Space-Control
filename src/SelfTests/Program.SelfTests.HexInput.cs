// Program: self-test "hex input": HexColor parsing, the two hex chips of the Accent color page (geometry, hits, no cut-off text), desktop typing, paste, the SteamVR keyboard result and no stuck typing state.
internal static partial class Program
{
    private static void TestHexInput(SelfTestContext ctx)
    {
        HexInputParsing();
        HexInputGeometry(ctx);
        HexInputNoCutOff(ctx);
        HexInputDesktop();
        HexInputKeyboard();
    }

    private static void HexInputParsing()
    {
        foreach (var (text, expected) in new[] { ("FF4689", 0xFF4689), ("#ff4689", 0xFF4689), ("  #FF4689  ", 0xFF4689), ("f0a", 0xFF00AA), ("#F0A", 0xFF00AA), ("000000", 0), ("\tabcDEF\n", 0xABCDEF) })
            Check(HexColor.TryParse(text, out int rgb) && rgb == expected, $"HexColor accepts \"{text}\" as {expected:X6} (got {rgb:X6})");
        foreach (var text in new string?[] { null, "", " ", "#", "##FF4689", "FF468", "FF46899", "FF", "GG0000", "#FF 4689", "0xFF4689", "#FF4689 #", new string('F', 17), "  " + new string('0', 20), "ÄÄÄ", "ＦＦＦ" })
            Check(!HexColor.TryParse(text, out int rgb) && rgb == 0, $"HexColor refuses \"{text}\"");
        Check(HexColor.Format(0xFF4689) == "#FF4689" && HexColor.Format(0) == "#000000" && HexColor.Format(0x00AB0C) == "#00AB0C" && HexColor.Format(0x12345678) == "#345678",
            "HexColor.Format gives #RRGGBB with all 6 digits");
        for (int rgb = 0; rgb <= 0xFFFFFF; rgb += 0x1357)
            Check(HexColor.TryParse(HexColor.Format(rgb), out int back) && back == rgb, $"HexColor round trip of {rgb:X6}");
    }

    private static PanelState HexPage(SelfTestContext ctx) =>
        ctx.Panel with { Connected = true, SettingsOpen = true, CenterColorPickerOpen = true, PlaySpaceCenterColor = 0x6E00FF, AccentColor2 = 0x00FFAA, AccentColorPick2 = false };

    private static void HexInputGeometry(SelfTestContext ctx)
    {
        var page = HexPage(ctx);
        var row = DashboardPanel.PreviewRow;
        var swatch = DashboardPanel.HexSwatch;
        var arrow = DashboardPanel.HexArrow;
        var chip1 = DashboardPanel.HexChip(0);
        var chip2 = DashboardPanel.HexChip(1);
        Check(row.Contains(swatch) && row.Contains(arrow) && row.Contains(chip1) && row.Contains(chip2), "The swatch, the arrow and both hex chips lie inside the preview row");
        Check(chip1.Size == chip2.Size && chip1.Height == DashboardPanel.InputChipHeight && chip1.Y == chip2.Y && chip1.Y + chip1.Height / 2 == row.Y + row.Height / 2,
            "Both hex chips are the same size, as high as an input chip and centred in the row");
        Check(!swatch.IntersectsWith(chip1) && !swatch.IntersectsWith(chip2) && !swatch.IntersectsWith(arrow) && !chip1.IntersectsWith(arrow) && !chip2.IntersectsWith(arrow) && !chip1.IntersectsWith(chip2) &&
            swatch.Right < chip1.X && chip1.Right < arrow.X && arrow.Right < chip2.X, "The swatch, chip 1, the arrow and chip 2 are in that order and do not overlap");
        int gapA = chip1.X - swatch.Right, gapB = arrow.X - chip1.Right, gapC = chip2.X - arrow.Right, padLeft = swatch.X - row.X, padRight = row.Right - chip2.Right;
        Check(gapA == gapB && gapB == gapC && padLeft == padRight && padLeft == gapA, $"The gaps in the preview row are even ({padLeft}, {gapA}, {gapB}, {gapC}, {padRight})");
        Check(DashboardPanel.HitTest(Centre(chip1), page) == DashboardAction.HexField1 && DashboardPanel.HitTest(Centre(chip2), page) == DashboardAction.HexField2 &&
            DashboardPanel.HitTarget(Centre(chip1), page).Bounds == chip1 && DashboardPanel.HitTarget(Centre(chip2), page).Bounds == chip2,
            "The centre of each hex chip hits its action and the whole chip is the target");
        Check(DashboardPanel.HitTest(Centre(chip1), page with { AccentColorPick2 = true }) == DashboardAction.HexField1 && DashboardPanel.HitTest(Centre(chip2), page with { HexInput = "" }) == DashboardAction.HexField2,
            "A hex chip answers whichever colour is picked and while typing");
        Check(DashboardPanel.HitTest(Centre(swatch), page) == DashboardAction.None && DashboardPanel.HitTest(Centre(arrow), page) == DashboardAction.None, "The swatch and the arrow answer nothing");
        var asked = page with { DiscardPrompt = true };
        Check(DashboardPanel.HitTest(Centre(chip1), asked) == DashboardAction.None && DashboardPanel.HitTest(Centre(chip2), asked) == DashboardAction.None, "The hex chips do not answer while \"Discard changes?\" is asked");
    }

    private static void HexInputNoCutOff(SelfTestContext ctx)
    {
        var pairs = new[] { (0xDDDDDD, 0x888888), (0x6500FF, 0xFF4689), (0x000000, 0xFFFFFF), (0xDDDDDD, 0xDDDDDD), (0xBBBBBB, 0xB0B0B0), (0x808080, 0x0D0D0D) };
        using var shot = new DashboardPanel();
        int drawnCodes = 0;
        foreach (var (a, b) in pairs)
            foreach (bool second in new[] { false, true })
                foreach (string? typing in new string?[] { null, "", "DDDDDD", "FF" })
                {
                    var state = HexPage(ctx) with { PlaySpaceCenterColor = a, AccentColor2 = b, AccentColorPick2 = second, HexInput = typing };
                    DashboardPanel.TextLog = [];
                    shot.Render(state);
                    var log = DashboardPanel.TextLog;
                    DashboardPanel.TextLog = null;
                    string code1 = HexColor.Format(a), code2 = HexColor.Format(b), editedShown = typing is { Length: > 0 } ? "#" + typing : second ? code2 : code1;
                    string[] expected = second ? [code1, editedShown] : [editedShown, code2];
                    foreach (var text in expected)
                    {
                        var drawn = log.Where(entry => entry.Value == text).ToList();
                        Check(drawn.Count > 0 && drawn.All(entry => entry.Size == DashboardPanel.ControlTextSize), $"The hex text {text} is drawn at the full control text size (Color {(second ? 2 : 1)} picked, typing {typing ?? "off"})");
                        drawnCodes++;
                    }
                }
        string[] cut;
        lock (DashboardPanel.TextOverflows) cut = DashboardPanel.TextOverflows.Where(entry => entry.StartsWith("\"#")).ToArray();
        Check(cut.Length == 0, "No hex code of the Accent color page is cut off: " + string.Join("; ", cut));
        Check(drawnCodes == pairs.Length * 2 * 4 * 2, $"Every hex text of every picked and typing state was found in the drawn text ({drawnCodes})");
    }

    /// <summary>A window with the Accent color page open (Color 1 = start colours of the window).</summary>
    private static MainWindow HexWindow()
    {
        var ui = new MainWindow(connectOnShow: false);
        ui.Act(DashboardAction.Settings);
        ui.Act(DashboardAction.PickCenterColor);
        return ui;
    }

    private static void HexType(MainWindow ui, string keys)
    {
        foreach (char key in keys) ui.HexKeyForTest(key);
    }

    private static void HexInputDesktop()
    {
        using var ui = HexWindow();
        int color1 = ui.Color1Now, color2 = ui.Color2Now;
        Check(!ui.HexTypingNow && ui.PanelStateNow.HexInput is null, "Typing is off when the picker opens");

        ui.Act(DashboardAction.HexField2);
        Check(ui.ColorPicker2Now && ui.HexTypingNow && ui.PanelStateNow.AccentColorPick2 && ui.PanelStateNow.HexInput == "", "Selecting chip 2 picks Color 2 for editing and starts typing (empty)");
        HexType(ui, "00ff7f");
        Check(ui.HexTextNow == "00FF7F" && ui.PanelStateNow.HexInput == "00FF7F" && ui.Color2Now == color2, "Typed digits show in upper case and change nothing until Enter");
        ui.HexKeyForTest('\r');
        Check(!ui.HexTypingNow && ui.PanelStateNow.HexInput is null && ui.Color2Now == 0x00FF7F && ui.Color1Now == color1 && ui.PanelStateNow.AccentColor2 == 0x00FF7F, "00ff7f + Enter sets Color 2 and ends typing");

        ui.Act(DashboardAction.HexField1);
        Check(!ui.ColorPicker2Now && ui.HexTypingNow, "Selecting chip 1 picks Color 1 and starts typing");
        HexType(ui, "12");
        ui.HexKeyForTest('\r');
        Check(!ui.HexTypingNow && ui.Color1Now == color1 && ui.PanelStateNow.Status == "A hex color needs 3 or 6 digits (0-9, A-F).", "2 digits + Enter changes nothing, ends typing and says what is needed");
        ui.Act(DashboardAction.HexField1);
        ui.HexKeyForTest('\r');
        Check(!ui.HexTypingNow && ui.Color1Now == color1, "Enter with no digits changes nothing and ends typing");
        ui.Act(DashboardAction.HexField1);
        HexType(ui, "f0a");
        ui.HexKeyForTest('\r');
        Check(!ui.HexTypingNow && ui.Color1Now == 0xFF00AA, "3 digits + Enter use the short form");

        ui.Act(DashboardAction.HexField1);
        HexType(ui, "123456");
        ui.HexKeyForTest('7');
        HexType(ui, "#g z-.");
        Check(ui.HexTextNow == "123456" && ui.PanelStateNow.HexInput == "123456", "A 7th digit, '#' and other characters are ignored");
        ui.HexKeyForTest('\b');
        ui.HexKeyForTest('\b');
        Check(ui.HexTextNow == "1234", "Backspace removes the last digit");
        HexType(ui, "ab");
        ui.HexKeyForTest('\u001b');
        Check(!ui.HexTypingNow && ui.Color1Now == 0xFF00AA && ui.PanelStateNow.HexInput is null, "Escape ends typing without a change");
        ui.HexKeyForTest('5');
        Check(ui.HexTextNow == "", "Keys do nothing when typing is off");

        // Paste.
        ui.Act(DashboardAction.HexField1);
        HexType(ui, "12");
        ui.HexPasteForTest("#00ff7f");
        Check(ui.HexTextNow == "00FF7F", "Ctrl+V of a hex color replaces the typed digits with its 6 digits");
        ui.HexPasteForTest("nonsense");
        ui.HexPasteForTest(null);
        ui.HexPasteForTest("0xFF4689");
        Check(ui.HexTextNow == "00FF7F", "Ctrl+V of anything else is ignored");
        ui.HexPasteForTest("f0a");
        Check(ui.HexTextNow == "FF00AA", "Ctrl+V of a short hex color gives its 6 digits");
        ui.HexKeyForTest('\u0016'); // the real clipboard: whatever it holds, the state stays valid
        Check(ui.HexTextNow.Length == 6 && ui.HexTextNow.All(char.IsAsciiHexDigitUpper), "Ctrl+V with the real clipboard leaves 6 valid digits");
        ui.HexKeyForTest('\u001b');

        // Another action ends typing first: a valid text is applied, anything else dropped.
        ui.Act(DashboardAction.HexField1);
        HexType(ui, "ff4689");
        ui.Act(DashboardAction.CenterColorChannel + 0 * DashboardPanel.ColorChannelValues + 0x11);
        Check(!ui.HexTypingNow && ui.Color1Now == 0x114689, "A slider first applies the typed text, then moves (Color 1 red 0x11)");
        ui.Act(DashboardAction.HexField2);
        HexType(ui, "12345");
        ui.Act(DashboardAction.AccentColorPick);
        Check(!ui.HexTypingNow && ui.Color2Now == 0x00FF7F && !ui.ColorPicker2Now, "The Edit chooser drops an unfinished text and runs");
        ui.Act(DashboardAction.HexField1);
        HexType(ui, "AAA");
        ui.Act(DashboardAction.HexField2);
        Check(ui.HexTypingNow && ui.ColorPicker2Now && ui.Color1Now == 0xAAAAAA && ui.HexTextNow == "", "The other chip applies the typed text and starts typing for its own colour");
        ui.HexKeyForTest('\u001b');

        // Save keeps a typed colour, also when Save is pressed while typing.
        ui.Act(DashboardAction.HexField1);
        HexType(ui, "FF4689");
        ui.Act(DashboardAction.PickCenterColor);
        var saved = ui.PanelStateNow;
        Check(!saved.CenterColorPickerOpen && saved.HexInput is null && !ui.HexTypingNow && saved.PlaySpaceCenterColor == 0xFF4689 && ui.SettingsNow.PlaySpaceCenterColor == 0xFF4689, "Type FF4689, click Save: the typed colour is saved and typing is off");

        // Cancel after a typed change asks, Discard puts the opened colours back.
        ui.Act(DashboardAction.PickCenterColor);
        var opened = ui.PanelStateNow;
        ui.Act(DashboardAction.HexField2);
        HexType(ui, "13579B");
        ui.HexKeyForTest('\r');
        Check(ui.Color2Now == 0x13579B, "A typed Color 2 is set");
        ui.Act(DashboardAction.CancelColorPicker);
        Check(ui.PanelStateNow.DiscardPrompt && ui.PanelStateNow.CenterColorPickerOpen, "Cancel after a typed change asks \"Discard changes?\"");
        ui.Act(DashboardAction.DiscardChanges);
        Check(!ui.PanelStateNow.CenterColorPickerOpen && ui.Color1Now == opened.PlaySpaceCenterColor && ui.PanelStateNow.AccentColor2 == opened.AccentColor2, "Discard puts back the colours the picker opened with");

        // Typing ends when the picker closes or the page is left.
        ui.Act(DashboardAction.PickCenterColor);
        ui.Act(DashboardAction.HexField1);
        HexType(ui, "AB");
        ui.Act(DashboardAction.PickCenterColor);
        Check(!ui.HexTypingNow && ui.HexTextNow == "" && ui.PanelStateNow.HexInput is null, "Typing ends when the picker closes (an unfinished text is dropped)");
        ui.Act(DashboardAction.PickCenterColor);
        ui.Act(DashboardAction.HexField2);
        ui.Act(DashboardAction.Settings);
        Check(!ui.HexTypingNow && ui.PanelStateNow.HexInput is null, "Typing ends when Settings is left");
        ui.Act(DashboardAction.Settings);
        ui.Act(DashboardAction.PickCenterColor);
        Check(ui.PanelStateNow.HexInput is null && !ui.HexTypingNow, "The picker opens again without typing");
        ui.Act(DashboardAction.HexField1);
        ui.SelectMode(TeleportMode.Normal);
        Check(!ui.HexTypingNow && ui.PanelStateNow.HexInput is null, "Choosing a mode ends typing");
        // A chip pressed while no picker is open does nothing.
        ui.Act(DashboardAction.HexField1);
        Check(!ui.HexTypingNow, "A hex chip action without the picker starts nothing");
        // A stale typing state is dropped by the tick check.
        ui.Act(DashboardAction.Settings);
        ui.Act(DashboardAction.PickCenterColor);
        ui.Act(DashboardAction.HexField1);
        ui.Act(DashboardAction.Info);
        ui.HexKeyForTest('A');
        Check(!ui.HexTypingNow && ui.HexTextNow == "" && ui.PanelStateNow.HexInput is null, "Leaving the page (Info) leaves no typing state behind");
    }

    private static void HexInputKeyboard()
    {
        using var ui = HexWindow();
        int color1 = ui.Color1Now;
        ui.Act(DashboardAction.HexField2);
        ui.HexKeyboardOpenForTest();
        ui.HexKeyForTest('A');
        Check(ui.HexTextNow == "" && ui.PanelStateNow.HexInput == "", "While the SteamVR keyboard is open the desktop keys do nothing and the chip shows the current code");
        ui.HexKeyboardResultForTest("1a2B3c");
        Check(!ui.HexTypingNow && ui.Color2Now == 0x1A2B3C && ui.Color1Now == color1, "A valid keyboard result applies to the picked colour and ends typing");

        ui.Act(DashboardAction.HexField1);
        ui.HexKeyboardOpenForTest();
        ui.HexKeyboardResultForTest("#zz12");
        Check(!ui.HexTypingNow && ui.Color1Now == color1 && ui.PanelStateNow.Status == "That is not a hex color. Use 6 digits like FF4689.", "An invalid keyboard result changes nothing, ends typing and says so");
        Check(ui.DashboardStatusForTest() == "That is not a hex color. Use 6 digits like FF4689.", "The SteamVR footer keeps the hex message on the open picker (the tick does not replace it)");
        ui.Act(DashboardAction.Info);
        ui.DropStaleHexTypingForTest();
        Check(ui.DashboardStatusForTest() != "That is not a hex color. Use 6 digits like FF4689.", "The hex message is gone from the SteamVR footer after leaving the picker");
        ui.Act(DashboardAction.Settings);
        ui.Act(DashboardAction.PickCenterColor);
        ui.Act(DashboardAction.HexField1);
        ui.HexKeyboardOpenForTest();
        ui.DropStaleHexTypingForTest(); // no SteamVR connection: the keyboard cannot be open
        Check(!ui.HexTypingNow && ui.PanelStateNow.HexInput is null, "Typing with the SteamVR keyboard ends when SteamVR is gone");
        ui.Act(DashboardAction.HexField1);
        ui.HexKeyboardOpenForTest();
        ui.HexKeyboardResultForTest(null);
        Check(!ui.HexTypingNow && ui.Color1Now == color1 && ui.Color2Now == 0x1A2B3C, "A closed keyboard (no text) changes nothing and ends typing");
        ui.Act(DashboardAction.HexField1);
        ui.HexKeyboardOpenForTest();
        ui.HexKeyboardResultForTest("");
        Check(!ui.HexTypingNow && ui.Color1Now == color1, "An empty keyboard text changes nothing and ends typing");
        ui.HexKeyboardResultForTest("123456");
        Check(ui.Color1Now == color1, "A keyboard result without typing is ignored");
        // The keyboard is open and another action runs: typing ends, nothing is applied.
        ui.Act(DashboardAction.HexField1);
        ui.HexKeyboardOpenForTest();
        ui.Act(DashboardAction.AccentColorPick);
        Check(!ui.HexTypingNow && ui.Color1Now == color1 && ui.Color2Now == 0x1A2B3C, "Another action while the keyboard is open ends typing without a change");
    }
}
