// Self-tests: Smooth Reset settings, Gimmicks page, wrist button, actions, steppers.
internal static partial class Program
{
    private static void TestSmoothResetSettings()
    {
        int page = Gimmicks.SmoothResetPage;
        // Registry: the page after Idle Bobbing, not a gimmick, and the saved defaults.
        Check(page == 7 && page == Gimmicks.BobbingPage + 1 && Gimmicks.Pages.Length == Gimmicks.All.Length + 4 && Gimmicks.Pages[page].Name == "Smooth Reset" &&
            Gimmicks.For(WristToggle.SmoothReset) is null && !Gimmicks.All.Any(gimmick => gimmick.Toggle == WristToggle.SmoothReset) && Gimmicks.Pages[page].WristLabel == "Smooth reset",
            "Smooth Reset is the Gimmicks page after Idle Bobbing and not an exclusive gimmick");
        var fresh = new AppSettings();
        Check(fresh is { SmoothResetOnController: false, SmoothResetSpeed: 10, SmoothResetAcceleration: 2, SmoothResetSmoothness: 100, SmoothResetMaxSeconds: 0 } &&
            AppSettings.FreshDefaults is { SmoothResetOnController: false, SmoothResetSpeed: 10, SmoothResetAcceleration: 2, SmoothResetSmoothness: 100, SmoothResetMaxSeconds: 0 } &&
            new PanelState().SmoothResetMaxSeconds == 0 && AppSettings.DefaultSmoothResetMaxSeconds == 0 &&
            AppSettings.MinSmoothResetSpeed == 1 && AppSettings.MaxSmoothResetSpeed == 1000 && AppSettings.MinSmoothResetAcceleration == 1 && AppSettings.MaxSmoothResetAcceleration == 50 &&
            AppSettings.MinSmoothResetMaxSeconds == 3 && AppSettings.MaxSmoothResetMaxSeconds == 300,
            "Smooth Reset defaults: Override off, 10 m/s, 2 m/s2, 100 %, time Off");

        // Round trip, old file, load clamps.
        string path = Path.Combine(Path.GetTempPath(), $"ovr-smoothreset-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            file.Save(new AppSettings { SmoothResetOnController = true, SmoothResetSpeed = 1000, SmoothResetAcceleration = 3, SmoothResetSmoothness = 100, SmoothResetMaxSeconds = 0 });
            bool roundTrip = file.Load() is { SmoothResetOnController: true, SmoothResetSpeed: 1000, SmoothResetAcceleration: 3, SmoothResetSmoothness: 100, SmoothResetMaxSeconds: 0 };
            File.WriteAllText(path, "{\"DirectWalkSpeed\": 7}");
            bool oldFile = file.Load() is { SmoothResetOnController: false, SmoothResetSpeed: 10, SmoothResetAcceleration: 2, SmoothResetSmoothness: 100, SmoothResetMaxSeconds: 0 };
            File.WriteAllText(path, "{\"SmoothResetMaxSeconds\": 30}");
            bool saved30 = file.Load() is { SmoothResetMaxSeconds: 30 };
            File.WriteAllText(path, "{}");
            bool emptyFile = file.Load() is { SmoothResetMaxSeconds: 0 };
            using (var fromEmpty = new MainWindow(connectOnShow: false)) { fromEmpty.ApplySavedForTest(file.Load()!); emptyFile &= fromEmpty.PanelStateNow.SmoothResetMaxSeconds == 0; }
            Check(roundTrip && oldFile && saved30 && emptyFile, "Smooth Reset settings survive a reload (Off = 0 stays Off); a file without the keys gets the defaults (time Off); a saved 30 stays 30");
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
        AppSettings Loaded(AppSettings from)
        {
            using var started = new MainWindow(connectOnShow: false);
            started.ApplySavedForTest(from);
            return started.SettingsNow;
        }
        Check(Loaded(new AppSettings { SmoothResetSpeed = 0, SmoothResetAcceleration = 0, SmoothResetSmoothness = -5, SmoothResetMaxSeconds = -4 }) is { SmoothResetSpeed: 1, SmoothResetAcceleration: 1, SmoothResetSmoothness: 0, SmoothResetMaxSeconds: 0 } &&
            Loaded(new AppSettings { SmoothResetSpeed = 5000, SmoothResetAcceleration = 500, SmoothResetSmoothness = 900, SmoothResetMaxSeconds = 5000 }) is { SmoothResetSpeed: 1000, SmoothResetAcceleration: 50, SmoothResetSmoothness: 100, SmoothResetMaxSeconds: 300 } &&
            Loaded(new AppSettings { SmoothResetMaxSeconds = 2 }).SmoothResetMaxSeconds == 3 && Loaded(new AppSettings { SmoothResetMaxSeconds = 0 }).SmoothResetMaxSeconds == 0,
            "Smooth Reset values are clamped on load (speed 1..1000, acceleration 1..50, smoothness 0..100, time 0 = Off or 3..300)");

        // The page: five cells, every action hits, value texts, switch on and off.
        using var window = new MainWindow(connectOnShow: false);
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + page);
        var shown = window.PanelStateNow;
        var rows = DashboardPanel.GimmickRows(shown);
        Check(shown.Gimmick == page && rows.Count == 5 && rows[0].Kind == RowKind.Switch && rows.Skip(1).All(row => row.Kind == RowKind.Stepper) &&
            rows.Select(row => row.Label).SequenceEqual(["Override Reset button", "Return speed (m/s)", "Acceleration (m/s²)", "Turn smoothness", "Max flight time (s)"]) &&
            rows.Skip(1).Select(row => row.Value).SequenceEqual(["10", "2", "100%", "Off"]),
            "Smooth Reset's page has the switch and four steppers with their labels and default values");
        var actions = new[] { DashboardAction.SmoothResetOnController, DashboardAction.SmoothResetSpeedDown, DashboardAction.SmoothResetSpeedUp, DashboardAction.SmoothResetAccelerationDown, DashboardAction.SmoothResetAccelerationUp,
            DashboardAction.SmoothResetSmoothnessDown, DashboardAction.SmoothResetSmoothnessUp, DashboardAction.SmoothResetMaxTimeDown, DashboardAction.SmoothResetMaxTimeUp, DashboardAction.GimmickItem + Gimmicks.BobbingPage };
        Check(actions.All(action => ClickCentreGives(shown, action)) && (int)DashboardAction.WristSmoothReset == 2451 && (int)DashboardAction.SmoothResetOnController == 2460 &&
            (int)DashboardAction.SmoothResetMaxTimeDown == 2467 && (int)DashboardAction.SmoothResetMaxTimeUp == 2468,
            "Every control of Smooth Reset's page answers a click in its middle; the action numbers are the explicit ones");
        var big = shown with { SmoothResetOnController = true, SmoothResetSpeed = 1000, SmoothResetAcceleration = 50, SmoothResetSmoothness = 100, SmoothResetMaxSeconds = 0 };
        Check(DashboardPanel.GimmickRows(big).Skip(1).Select(row => row.Value).SequenceEqual(["1000", "50", "100%", "Off"]) && DashboardPanel.GimmickRows(big)[0].On && !rows[0].On,
            "Smooth Reset's value texts: 1000, 50, 100%, Off; the switch shows on and off");
        DashboardPanel.TextOverflows.Clear();
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            foreach (var state in new[] { shown, big })
                DashboardPanel.DrawSmoothResetPage(graphics, state);
        Check(DashboardPanel.TextOverflows.Count == 0, "Smooth Reset's page texts fit: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct()));

        // Steppers through Act (ladders, limits), the switch, and the saved copy.
        window.Act(DashboardAction.SmoothResetOnController);
        bool on = window.PanelStateNow.SmoothResetOnController && window.SettingsNow.SmoothResetOnController && window.ReadyTextsForTest().Status == "The Reset button now flies you back.";
        window.Act(DashboardAction.SmoothResetOnController);
        bool off = !window.PanelStateNow.SmoothResetOnController && window.ReadyTextsForTest().Status == "The Reset button now resets at once.";
        bool startsOff = window.PanelStateNow.SmoothResetMaxSeconds == 0;
        window.Act(DashboardAction.SmoothResetSpeedUp); window.Act(DashboardAction.SmoothResetAccelerationUp); window.Act(DashboardAction.SmoothResetSmoothnessDown); window.Act(DashboardAction.SmoothResetMaxTimeUp);
        bool up = window.PanelStateNow is { SmoothResetSpeed: 11, SmoothResetAcceleration: 3, SmoothResetSmoothness: 90, SmoothResetMaxSeconds: 3 } && window.SettingsNow.SmoothResetSpeed == 11 && window.SettingsNow.SmoothResetMaxSeconds == 3;
        window.Act(DashboardAction.SmoothResetMaxTimeDown); window.Act(DashboardAction.SmoothResetMaxTimeDown);
        bool offDown = window.PanelStateNow.SmoothResetMaxSeconds == 0 && window.SettingsNow.SmoothResetMaxSeconds == 0;
        // Down through the whole range: every press changes by exactly 1 (Max flight time is already Off and stays).
        bool singleDown = true;
        for (int i = 0; i < 1000; i++)
        {
            var before = window.PanelStateNow;
            window.Act(DashboardAction.SmoothResetSpeedDown); window.Act(DashboardAction.SmoothResetAccelerationDown); window.Act(DashboardAction.SmoothResetSmoothnessDown); window.Act(DashboardAction.SmoothResetMaxTimeDown);
            var after = window.PanelStateNow;
            singleDown &= after.SmoothResetSpeed == Math.Max(1, before.SmoothResetSpeed - 1) && after.SmoothResetAcceleration == Math.Max(1, before.SmoothResetAcceleration - 1) &&
                after.SmoothResetMaxSeconds == 0;
        }
        bool bottoms = window.PanelStateNow is { SmoothResetSpeed: 1, SmoothResetAcceleration: 1, SmoothResetSmoothness: 0, SmoothResetMaxSeconds: 0 };
        bool singleUp = true;
        for (int i = 0; i < 1000; i++)
        {
            var before = window.PanelStateNow;
            window.Act(DashboardAction.SmoothResetSpeedUp); window.Act(DashboardAction.SmoothResetAccelerationUp); window.Act(DashboardAction.SmoothResetSmoothnessUp); window.Act(DashboardAction.SmoothResetMaxTimeUp);
            var after = window.PanelStateNow;
            singleUp &= after.SmoothResetSpeed == Math.Min(1000, before.SmoothResetSpeed + 1) && after.SmoothResetAcceleration == Math.Min(50, before.SmoothResetAcceleration + 1) &&
                after.SmoothResetMaxSeconds == (before.SmoothResetMaxSeconds == 0 ? 3 : Math.Min(300, before.SmoothResetMaxSeconds + 1));
        }
        bool tops = window.PanelStateNow is { SmoothResetSpeed: 1000, SmoothResetAcceleration: 50, SmoothResetSmoothness: 100, SmoothResetMaxSeconds: 300 } && window.SettingsNow.SmoothResetMaxSeconds == 300;
        // Max flight time from the top: 300 -> 3 in steps of 1, then Off.
        bool timeDown = true;
        for (int i = 0; i < 298; i++)
        {
            int before = window.PanelStateNow.SmoothResetMaxSeconds;
            window.Act(DashboardAction.SmoothResetMaxTimeDown);
            timeDown &= window.PanelStateNow.SmoothResetMaxSeconds == (before == 3 ? 0 : before - 1);
        }
        window.Act(DashboardAction.SmoothResetMaxTimeDown);
        bool offStays = window.PanelStateNow.SmoothResetMaxSeconds == 0 && window.SettingsNow.SmoothResetMaxSeconds == 0;
        Check(on && off && startsOff && up && offDown && singleDown && bottoms && singleUp && tops && timeDown && offStays,
            "Smooth Reset: the switch toggles with its texts; speed, acceleration and time change by exactly 1 per press over the whole range, stop at both ends, and Off is below 3 s");
        // Pure functions over the full range and the limit rules.
        bool pure = true;
        for (int v = 1; v < 1000; v++) pure &= SmoothReturn.StepSpeed(v, true) == v + 1 && SmoothReturn.StepSpeed(v + 1, false) == v;
        for (int v = 1; v < 50; v++) pure &= SmoothReturn.StepAcceleration(v, true) == v + 1 && SmoothReturn.StepAcceleration(v + 1, false) == v;
        for (int v = 3; v < 300; v++) pure &= SmoothReturn.StepMaxSeconds(v, true) == v + 1 && SmoothReturn.StepMaxSeconds(v + 1, false) == v;
        Check(pure && SmoothReturn.StepSpeed(1000, true) == 1000 && SmoothReturn.StepSpeed(1, false) == 1 && SmoothReturn.StepSpeed(0, true) == 1 && SmoothReturn.StepSpeed(2000, false) == 1000 &&
            SmoothReturn.StepSpeed(2000, true) == 1000 && SmoothReturn.StepSpeed(-5, false) == 1 &&
            SmoothReturn.StepAcceleration(50, true) == 50 && SmoothReturn.StepAcceleration(1, false) == 1 && SmoothReturn.StepAcceleration(0, true) == 1 && SmoothReturn.StepAcceleration(99, false) == 50 &&
            SmoothReturn.StepMaxSeconds(300, true) == 300 && SmoothReturn.StepMaxSeconds(0, true) == 3 && SmoothReturn.StepMaxSeconds(0, false) == 0 && SmoothReturn.StepMaxSeconds(3, false) == 0 &&
            SmoothReturn.StepMaxSeconds(400, true) == 300 && SmoothReturn.StepMaxSeconds(400, false) == 300 && SmoothReturn.StepMaxSeconds(1, true) == 3 && SmoothReturn.StepMaxSeconds(1, false) == 0 &&
            SmoothReturn.StepMaxSeconds(2, true) == 3 && SmoothReturn.StepMaxSeconds(2, false) == 0 && SmoothReturn.StepMaxSeconds(-1, false) == 0 && SmoothReturn.StepMaxSeconds(-1, true) == 3,
            "Smooth Reset: the pure steppers move by 1 over the whole range and follow the limit and Off rules");

        // Triple press on a value goes back to the default; hold repeat only on this page.
        var values = new[] { DashboardAction.SmoothResetSpeedDown, DashboardAction.SmoothResetAccelerationDown, DashboardAction.SmoothResetSmoothnessDown, DashboardAction.SmoothResetMaxTimeDown };
        foreach (var down in values)
            for (int press = 0; press < 3; press++)
            {
                var point = GimmickValuePoint(window.PanelStateNow, down);
                window.PointerAt(point, true);
                window.PointerAt(point, false);
            }
        bool reset = window.PanelStateNow is { SmoothResetSpeed: 10, SmoothResetAcceleration: 2, SmoothResetSmoothness: 100, SmoothResetMaxSeconds: 0 };
        bool repeats = Enum.GetValues<DashboardAction>().Where(a => a.ToString().StartsWith("SmoothReset") && (a.ToString().EndsWith("Down") || a.ToString().EndsWith("Up"))).All(a => MainWindow.IsStepAction(a) && window.RepeatAllowedNow(a)) &&
            !MainWindow.IsStepAction(DashboardAction.SmoothResetOnController);
        window.Act(DashboardAction.GimmickItem + Gimmicks.BobbingPage);
        bool onlyOnItsPage = !window.RepeatAllowedNow(DashboardAction.SmoothResetSpeedUp) && !window.RepeatAllowedNow(DashboardAction.SmoothResetMaxTimeDown);
        Check(reset && repeats && onlyOnItsPage, "Smooth Reset: three presses on a value reset it (speed, acceleration, smoothness, time); hold repeat works on its page only");

        // Wrist button: last in the catalog, saved by name, never on, grey while a gimmick is on, not in the default layout.
        int last = WristMenu.Toggles.Length - 6; // the Offset button and the four Roll buttons follow it
        Check(WristMenu.Toggles[last].Toggle == WristToggle.SmoothReset && WristMenu.Toggles[last].Label == "Smooth reset" && Enum.GetValues<WristToggle>()[^9] == WristToggle.SmoothReset &&
            WristEntry.ForToggle(last).Key == "toggle:SmoothReset" && !WristLayout.DefaultSlots().Contains("toggle:SmoothReset") &&
            WristLayout.Palette(WristLayout.DefaultSlots(), null).Any(entry => entry.Toggle == WristToggle.SmoothReset) &&
            Gimmicks.IsUsable(WristToggle.SmoothReset, false, false) && !Gimmicks.IsUsable(WristToggle.SmoothReset, true, false) && !Gimmicks.IsUsable(WristToggle.SmoothReset, true, true),
            "Smooth reset is the last wrist button before the Offset button and the four Roll buttons, saved as toggle:SmoothReset, optional (not in the default layout), and grey while a gimmick is on");
        using var wrist = new MainWindow(connectOnShow: false);
        wrist.SetWristGrid(4, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:SmoothReset", "toggle:DirectWalk"]);
        wrist.SelectMode(TeleportMode.SpaceDrag); // the button is grey in the teleport modes (TestSmoothResetTeleport)
        var entry = wrist.WristLayoutNow.Entries.First(item => item.Toggle == WristToggle.SmoothReset);
        bool neverLit = !wrist.WristToggles().IsOn(WristToggle.SmoothReset) && !wrist.WristToggles().IsUnavailable(WristToggle.SmoothReset);
        wrist.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
        bool grey = wrist.IsGimmickOn && wrist.WristToggles().IsUnavailable(WristToggle.SmoothReset) && !wrist.WristToggles().IsOn(WristToggle.SmoothReset);
        wrist.SetReadyTextsForTest("untouched");
        wrist.ActivateWrist(entry);
        wrist.Act(DashboardAction.WristSmoothReset);
        bool nothing = wrist.ReadyTextsForTest() == ("untouched", "untouched") && wrist.IsGimmickOn;
        Check(neverLit && grey && nothing, "The Smooth reset button is never lit, grey while a gimmick is on, and then does nothing");

        // Info text.
        var gimmickTopic = InfoPages.Topics.First(topic => topic.Title == "Gimmicks");
        var wristTopic = InfoPages.Topics.First(topic => topic.Title == "Wrist menu");
        Check(gimmickTopic.Paragraphs.Any(p => p.StartsWith("Smooth Reset flies you back") && p.Contains("Override Reset button") && p.Contains("Max flight time (s)")) &&
            wristTopic.Paragraphs.Any(p => p.Contains("The Smooth reset button flies you back to where you started")),
            "The Info page tells about Smooth Reset (Gimmicks topic) and its wrist button (Wrist menu topic)");
    }
}
