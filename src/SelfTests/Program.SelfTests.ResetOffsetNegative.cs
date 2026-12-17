// Self-tests: Reset Offset heights below 0 (ResetOffsetNegativeChecks, called by TestResetOffset): settings, the page's stepper and texts, the wrist cycle, PlaySpace.Reset(raise < 0), ResetPlaySpace, and the live twins on SmoothResetRig (instant Reset, Smooth Reset, the lowered floor).
using System.Numerics;

internal static partial class Program
{
    private static void ResetOffsetNegativeChecks()
    {
        ResetOffsetNegativeSettingsChecks();
        ResetOffsetNegativePageChecks();
        ResetOffsetNegativeWristChecks();
        ResetOffsetNegativePlaySpaceChecks();
        ResetOffsetNegativeWindowChecks();
        try
        {
            ResetOffsetNegativeInstantChecks();
            ResetOffsetNegativeSmoothChecks();
            ResetOffsetNegativeFloorChecks();
        }
        finally { AppClock.TestNow = null; }
    }

    private static void ResetOffsetNegativeSettingsChecks()
    {
        Check(AppSettings.MinResetOffsetCm == -1000 && AppSettings.MaxResetOffsetCm == 1000 && AppSettings.ClampResetOffsetCm(-1) == -1 && AppSettings.ClampResetOffsetCm(-1000) == -1000 &&
            AppSettings.ClampResetOffsetCm(-1001) == -1000 && AppSettings.ClampResetOffsetCm(1001) == 1000 && AppSettings.ClampResetOffsetCm(0) == 0 &&
            AppSettings.FixResetOffsetSlot(2, [0, -5, 0, 0]) == 2 && AppSettings.FixResetOffsetSlot(1, [0, -5, 0, 0]) == 0 && AppSettings.FixResetOffsetSlot(4, [0, 0, 0, -1000]) == 4,
            "Reset Offset heights clamp to -1000..1000; a slot with a negative height is a valid pick, a slot of 0 is not");

        string path = Path.Combine(Path.GetTempPath(), $"ovr-resetoffset-neg-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            file.Save(new AppSettings { ResetOffset1Cm = -150, ResetOffset2Cm = 0, ResetOffset3Cm = -1000, ResetOffset4Cm = 1000, ResetOffsetSlot = 3 });
            bool roundTrip = file.Load() is { ResetOffset1Cm: -150, ResetOffset2Cm: 0, ResetOffset3Cm: -1000, ResetOffset4Cm: 1000, ResetOffsetSlot: 3 };
            using (var loaded = new MainWindow(connectOnShow: false))
            {
                loaded.ApplySavedForTest(file.Load());
                roundTrip &= loaded.PanelStateNow is { ResetOffset1Cm: -150, ResetOffset3Cm: -1000, ResetOffset4Cm: 1000, ResetOffsetSlot: 3 } && loaded.ResetOffsetMetersNow == -10f;
            }
            File.WriteAllText(path, "{ \"ResetOffset1Cm\": -5000, \"ResetOffset2Cm\": 5000, \"ResetOffset3Cm\": -1001, \"ResetOffset4Cm\": 1001, \"ResetOffsetSlot\": 1 }");
            bool clamps = file.Load() is { ResetOffset1Cm: -1000, ResetOffset2Cm: 1000, ResetOffset3Cm: -1000, ResetOffset4Cm: 1000, ResetOffsetSlot: 1 };
            File.WriteAllText(path, "{ \"ResetOffset1Cm\": -7, \"ResetOffsetSlot\": 1 }");
            bool negativeSlot = file.Load() is { ResetOffset1Cm: -7, ResetOffsetSlot: 1 };
            File.WriteAllText(path, "{ \"ResetOffset2Cm\": 0, \"ResetOffset3Cm\": -4, \"ResetOffsetSlot\": 2 }");
            bool zeroSlot = file.Load() is { ResetOffset2Cm: 0, ResetOffset3Cm: -4, ResetOffsetSlot: 0 };
            File.WriteAllText(path, "{ \"SnapRollMs\": 900 }");
            bool oldFile = file.Load() is { ResetOffset1Cm: 0, ResetOffset4Cm: 0, ResetOffsetSlot: 0, SnapRollMs: 900 };
            Check(roundTrip && clamps && negativeSlot && zeroSlot && oldFile,
                "Negative Reset Offset heights survive a reload, the file load clamps them at -1000 and 1000, a negative height keeps its slot, a slot of 0 loads as none, an old file gets the defaults");
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
        Check(ResetOffsetLoaded(new AppSettings { ResetOffset1Cm = -5000, ResetOffset2Cm = -30, ResetOffset3Cm = 5000, ResetOffsetSlot = 2 }) is { ResetOffset1Cm: -1000, ResetOffset2Cm: -30, ResetOffset3Cm: 1000, ResetOffsetSlot: 2 },
            "The window clamps loaded negative Reset Offset heights at -1000 and keeps a pick on a negative height");
        using var window = new MainWindow(connectOnShow: false);
        window.ApplySavedForTest(AppSettings.FreshDefaults with { ResetOffset2Cm = -30, ResetOffsetSlot = 2 });
        Check(window.ResetOffsetMetersNow == -.3f && window.SettingsNow is { ResetOffset2Cm: -30, ResetOffsetSlot: 2 },
            "A picked negative height is a negative number of metres");
    }

    private static void ResetOffsetNegativePageChecks()
    {
        int page = Gimmicks.ResetOffsetPage;
        using var window = new MainWindow(connectOnShow: false);
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + page);
        var shown = window.PanelStateNow;
        var neg = shown with { ResetOffset1Cm = -35, ResetOffset2Cm = 0, ResetOffset3Cm = -1000, ResetOffset4Cm = 1000, ResetOffsetSlot = 1 };
        Check(DashboardPanel.GimmickRows(neg).Select(row => row.Value).SequenceEqual(["-35", "Off", "-1000", "1000"]) && DashboardPanel.ResetOffsetText(-1) == "-1" && DashboardPanel.ResetOffsetText(0) == "Off",
            "Reset Offset's value texts: a negative height is the number with a plain minus (-35), 0 is Off");
        var actions = new[] { DashboardAction.ResetOffset1Down, DashboardAction.ResetOffset1Up, DashboardAction.ResetOffset2Down, DashboardAction.ResetOffset2Up,
            DashboardAction.ResetOffset3Down, DashboardAction.ResetOffset3Up, DashboardAction.ResetOffset4Down, DashboardAction.ResetOffset4Up };
        Check(actions.All(action => ClickCentreGives(neg, action)), "Every control of the Reset Offset page answers a click in its middle with negative heights shown");
        DashboardPanel.TextOverflows.Clear();
        var widest = shown with { ResetOffset1Cm = -1000, ResetOffset2Cm = -1000, ResetOffset3Cm = -1000, ResetOffset4Cm = -1000, ResetOffsetSlot = 4 };
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            foreach (var state in new[] { neg, widest })
                DashboardPanel.DrawResetOffsetPage(graphics, state);
        Check(DashboardPanel.TextOverflows.Count == 0, "Reset Offset's page texts fit with negative heights: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct()));

        // The stepper across 0, both ways, and both limits.
        window.Act(DashboardAction.ResetOffset1Down);
        bool minusOne = window.PanelStateNow.ResetOffset1Cm == -1 && window.SettingsNow.ResetOffset1Cm == -1 && DashboardPanel.GimmickRows(window.PanelStateNow)[0].Value == "-1";
        window.Act(DashboardAction.ResetOffset1Down);
        bool minusTwo = window.PanelStateNow.ResetOffset1Cm == -2;
        window.Act(DashboardAction.ResetOffset1Up);
        window.Act(DashboardAction.ResetOffset1Up);
        bool backToOff = window.PanelStateNow.ResetOffset1Cm == 0 && DashboardPanel.GimmickRows(window.PanelStateNow)[0].Value == "Off";
        window.Act(DashboardAction.ResetOffset1Up);
        bool plusOne = window.PanelStateNow.ResetOffset1Cm == 1;
        window.Act(DashboardAction.ResetOffset1Down);
        window.Act(DashboardAction.ResetOffset1Down);
        bool downAgain = window.PanelStateNow.ResetOffset1Cm == -1;
        for (int press = 0; press < 1100; press++) window.Act(DashboardAction.ResetOffset3Down);
        bool bottom = window.PanelStateNow.ResetOffset3Cm == -1000 && DashboardPanel.GimmickRows(window.PanelStateNow)[2].Value == "-1000" && window.SettingsNow.ResetOffset3Cm == -1000;
        window.Act(DashboardAction.ResetOffset3Up);
        bool offTheBottom = window.PanelStateNow.ResetOffset3Cm == -999;
        for (int press = 0; press < 1100; press++) window.Act(DashboardAction.ResetOffset4Up);
        window.Act(DashboardAction.ResetOffset4Down);
        bool top = window.PanelStateNow.ResetOffset4Cm == 999;
        Check(minusOne && minusTwo && backToOff && plusOne && downAgain && bottom && offTheBottom && top,
            "Reset Offset steppers cross 0 both ways by 1 (Off, -1, -2 ... and 1, 2 ...), stop at -1000 and at 1000, and the settings follow");

        // A picked slot: going to 0 from below unpicks it too, going from 0 to -1 does not pick it.
        window.ApplySavedForTest(AppSettings.FreshDefaults with { ResetOffset1Cm = -2, ResetOffset2Cm = 5, ResetOffsetSlot = 1 });
        window.Act(DashboardAction.ResetOffset1Up);
        bool stillPicked = window.PanelStateNow is { ResetOffsetSlot: 1, ResetOffset1Cm: -1 } && window.ResetOffsetMetersNow == -.01f;
        window.Act(DashboardAction.ResetOffset1Up);
        bool unpicked = window.PanelStateNow is { ResetOffsetSlot: 0, ResetOffset1Cm: 0 } && window.SettingsNow.ResetOffsetSlot == 0 && window.ResetOffsetMetersNow == 0;
        window.Act(DashboardAction.ResetOffset1Down);
        bool notPicked = window.PanelStateNow is { ResetOffsetSlot: 0, ResetOffset1Cm: -1 } && window.ResetOffsetMetersNow == 0;
        Check(stillPicked && unpicked && notPicked, "A picked slot whose height goes from below 0 to 0 is unpicked; a step from Off to -1 does not pick it");

        // Triple press on a negative value sets it to Off; hold repeat on the page; a press steps once.
        window.ApplySavedForTest(AppSettings.FreshDefaults with { ResetOffset1Cm = -35, ResetOffset2Cm = -1000, ResetOffset3Cm = 20, ResetOffset4Cm = 1000, ResetOffsetSlot = 1 });
        foreach (var minus in new[] { DashboardAction.ResetOffset1Down, DashboardAction.ResetOffset2Down, DashboardAction.ResetOffset3Down, DashboardAction.ResetOffset4Down })
            for (int press = 0; press < 3; press++)
            {
                var point = GimmickValuePoint(window.PanelStateNow, minus);
                window.PointerAt(point, true);
                window.PointerAt(point, false);
            }
        bool reset = window.PanelStateNow is { ResetOffset1Cm: 0, ResetOffset2Cm: 0, ResetOffset3Cm: 0, ResetOffset4Cm: 0, ResetOffsetSlot: 0 };
        bool repeats = actions.All(action => window.RepeatAllowedNow(action));
        window.ApplySavedForTest(AppSettings.FreshDefaults with { ResetOffset2Cm = -20 });
        window.HoldStepper(DashboardAction.ResetOffset2Down);
        window.ReleaseStepper();
        Check(reset && repeats && window.PanelStateNow.ResetOffset2Cm == -21, "Reset Offset: three presses on a negative value set it to Off (and unpick it), hold repeat works, a press on a minus below 0 steps once");
    }

    private static void ResetOffsetNegativeWristChecks()
    {
        using var window = new MainWindow(connectOnShow: false);
        window.AssumeDriverReady(true);
        window.SetWristGrid(4, 2, ResetOffsetWristSlots());
        void Apply(AppSettings saved)
        {
            window.ApplySavedForTest(saved);
            window.SetWristGrid(4, 2, ResetOffsetWristSlots());
        }
        var entry = window.WristLayoutNow.Entries.First(e => e.Toggle == WristToggle.ResetOffset);

        // The cycle with mixed signs: 1 = -50, 2 = 0, 3 = 120 visits 1, 3, none.
        Apply(AppSettings.FreshDefaults with { ResetOffset1Cm = -50, ResetOffset2Cm = 0, ResetOffset3Cm = 120 });
        var order = new List<(int Slot, string Label, bool On, string Text, float Meters)>();
        for (int press = 0; press < 4; press++)
        {
            window.ActivateWrist(entry);
            order.Add((window.PanelStateNow.ResetOffsetSlot, window.WristToggles().LabelFor(entry), window.WristToggles().IsOn(WristToggle.ResetOffset), window.ReadyTextsForTest().Ready, window.ResetOffsetMetersNow));
        }
        Check(order[0] == (1, "Offset 1", true, "Reset offset 1: -50 cm. Reset to go there.", -.5f) && order[1] == (3, "Offset 3", true, "Reset offset 3: 120 cm. Reset to go there.", 1.2f) &&
            order[2] == (0, "Offset", false, "Reset offset off.", 0f) && order[3].Slot == 1 && window.SettingsNow.ResetOffsetSlot == 1,
            "The Offset button cycles mixed signs (-50, Off, 120): slot 1, slot 3, none, slot 1; the text names the negative height; the metres are negative for it");

        // One negative height alone: the label stays Offset, the text says "on".
        Apply(AppSettings.FreshDefaults with { ResetOffset4Cm = -80 });
        window.ActivateWrist(entry);
        bool on = window.PanelStateNow.ResetOffsetSlot == 4 && window.ReadyTextsForTest().Ready == "Reset offset on: -80 cm. Reset to go there." && window.WristToggles().IsOn(WristToggle.ResetOffset) &&
            window.WristToggles().LabelFor(entry) == "Offset" && window.ResetOffsetMetersNow == -.8f;
        window.ActivateWrist(entry);
        bool off = window.PanelStateNow.ResetOffsetSlot == 0 && !window.WristToggles().IsOn(WristToggle.ResetOffset) && window.ResetOffsetMetersNow == 0;
        Check(on && off, "With one negative height set the Offset button turns it on and off, keeps the label Offset and lights while it is on");

        // Two heights, one negative: the label has the slot number.
        Apply(AppSettings.FreshDefaults with { ResetOffset1Cm = -5, ResetOffset2Cm = 6, ResetOffsetSlot = 1 });
        Check(window.WristToggles().LabelFor(entry) == "Offset 1" && window.WristToggles().IsOn(WristToggle.ResetOffset), "The label is Offset N when a negative and a positive height are set and one is picked");

        // The flip rule is unchanged: Australian switched on makes the raise 0 and greys the button, off again brings the negative pick back.
        Apply(AppSettings.FreshDefaults with { ResetOffset1Cm = -40, ResetOffsetSlot = 1 });
        bool before = window.ResetOffsetMetersNow == -.4f && !window.WristToggles().IsUnavailable(WristToggle.ResetOffset);
        window.Act(DashboardAction.GimmickToggle + Gimmicks.AustralianPage);
        bool grey = window.ResetOffsetFlipOn && window.ResetOffsetMetersNow == 0 && window.FloorRaiseForTest == 0 && window.WristToggles().IsUnavailable(WristToggle.ResetOffset);
        window.Act(DashboardAction.GimmickToggle + Gimmicks.AustralianPage);
        Check(before && grey && !window.ResetOffsetFlipOn && window.ResetOffsetMetersNow == -.4f, "A negative pick follows the flip rule: Australian mode switched on makes the raise 0 and greys the button, off again it is -40 cm");
    }

    private static void ResetOffsetNegativePlaySpaceChecks()
    {
        var start = NewUprightCalibration();
        var shifted = (float meters) => start.Shift(Vector3.UnitY * meters, allowHeight: true);

        // No start yet: a negative raise is a target, and Reset shows the calibration now lowered and keeps it as the start.
        var fresh = new ResetOffsetSpace(start);
        bool target = fresh.Space.ResetTarget(-1) is { } lowered && NearCalibration(lowered, shifted(-1)) && fresh.Space.StartingCalibration is null && fresh.Shown.Count == 0;
        string? text = fresh.Space.Reset(-.5f);
        Check(target && text == "Play space restored." && fresh.Shown.Count == 1 && NearCalibration(fresh.Shown[0], shifted(-.5f)) && fresh.Space.StartingCalibration is { } kept && NearCalibration(kept, start) &&
            MathF.Abs(fresh.Space.Offset.Y + .5f) < 1e-4f && MathF.Abs(fresh.Space.AppliedPose(Vector3.Zero, Quaternion.Identity).Position.Y + .5f) < 1e-4f,
            "A negative raise: ResetTarget is the start lowered; Reset(-0.5) on a play space that never previewed shows it lowered, keeps the start, and Offset.Y and the applied pose Y are -0.5");

        // A start exists: from a moved, a raised and a lowered state alike; a non-finite raise is the start.
        fresh.Space.Drag(fresh.Read, new Vector3(2, -.3f, 1));
        fresh.Shown.Clear();
        fresh.Space.Reset(-.5f);
        bool fromMoved = fresh.Shown.Count == 1 && NearCalibration(fresh.Shown[0], shifted(-.5f)) && MathF.Abs(fresh.Space.Offset.Y + .5f) < 1e-4f;
        fresh.Space.Reset(.5f);
        bool fromLowered = NearCalibration(fresh.Shown[^1], shifted(.5f)) && MathF.Abs(fresh.Space.Offset.Y - .5f) < 1e-4f;
        fresh.Space.Reset(-2f);
        bool fromRaised = NearCalibration(fresh.Shown[^1], shifted(-2)) && MathF.Abs(fresh.Space.Offset.Y + 2f) < 1e-4f;
        fresh.Space.Reset();
        bool back = NearCalibration(fresh.Shown[^1], start) && ReferenceEquals(fresh.Shown[^1], fresh.Space.StartingCalibration) && fresh.Space.Offset == Vector3.Zero;
        fresh.Space.Reset(float.NegativeInfinity);
        bool junk = ReferenceEquals(fresh.Shown[^1], fresh.Space.StartingCalibration);
        Check(fromMoved && fromLowered && fromRaised && back && junk && NearCalibration(fresh.Space.StartingCalibration!, start),
            "With a start, Reset(-0.5) shows the start lowered (from a moved, a raised or a lowered state), Reset() shows the start itself, minus infinity is 0, the start is never changed");

        // A recenter then Reset: the lowering goes on the new start.
        var recentred = new ResetOffsetSpace(start);
        recentred.Space.Reset(-.25f);
        var moved = start.Shift(new Vector3(.7f, 0, -.2f));
        recentred.Read = moved;
        recentred.Shown.Clear();
        recentred.Space.Reset(-1f);
        Check(recentred.Shown.Count == 1 && NearCalibration(recentred.Shown[0], moved.Shift(-Vector3.UnitY, allowHeight: true)) && recentred.Space.StartingCalibration is { } newStart && NearCalibration(newStart, moved),
            "A recenter then Reset(-1) goes to the new start lowered by 1 m");
    }

    private static void ResetOffsetNegativeWindowChecks()
    {
        var model = new ResetOffsetSpace(NewUprightCalibration());
        using var window = new MainWindow(connectOnShow: false);
        window.UseSpaceForTest(model.Space);
        window.ApplySavedForTest(AppSettings.FreshDefaults with { ResetOffset1Cm = -35, ResetOffset2Cm = 150, ResetOffsetSlot = 1 });
        window.ResetPlaySpaceForTest();
        Check(window.ReadyTextsForTest() == ("Play space restored at -35 cm.", "Play space restored at -35 cm.") && MathF.Abs(window.PanelStateNow.Offset.Y + .35f) < 1e-4f &&
            MathF.Abs(window.ResetRaiseAppliedForTest + .35f) < 1e-6f && MathF.Abs(window.FloorRaiseForTest + .35f) < 1e-6f && MathF.Abs(model.Space.Offset.Y + .35f) < 1e-4f,
            "The instant Reset with a negative slot picked says \"Play space restored at -35 cm.\", shows Y -0.35 and remembers the lowered floor");
        string info = window.SystemInfoForTest();
        Check(info.Contains("Reset offset: picked slot 1, slots -35/150/0/0 cm, picked height -0.35 m") && info.Contains("last reset height (resetRaiseApplied) -0.35 m"), "The debug report's Reset offset line shows the negative heights");
        window.Act(DashboardAction.WristResetOffset);
        window.ResetPlaySpaceForTest();
        bool positive = window.ReadyTextsForTest().Ready == "Play space restored at 150 cm." && MathF.Abs(window.FloorRaiseForTest - 1.5f) < 1e-6f;
        window.Act(DashboardAction.WristResetOffset);
        window.ResetPlaySpaceForTest();
        bool none = window.ReadyTextsForTest().Ready == "Play space restored." && window.FloorRaiseForTest == 0 && window.PanelStateNow.Offset == Vector3.Zero;
        window.ResetPlaySpaceForTest(-.75f);
        bool told = window.ReadyTextsForTest().Ready == "Play space restored at -75 cm." && MathF.Abs(window.FloorRaiseForTest + .75f) < 1e-6f && MathF.Abs(model.Space.Offset.Y + .75f) < 1e-4f;
        Check(positive && none && told, "From a negative pick the next pick goes up, none puts the floor back to 0, and a Reset told a negative height (a Smooth Reset's frozen one) uses it");

        // The lowered floor is forgotten on Disconnect and when a flip gimmick starts, like the raised one.
        var space2 = new ResetOffsetSpace(NewUprightCalibration());
        using var rig = new MainWindow(connectOnShow: false);
        rig.AssumeDriverReady(true);
        rig.UseSpaceForTest(space2.Space);
        rig.ApplySavedForTest(AppSettings.FreshDefaults with { ResetOffset1Cm = -100, ResetOffsetSlot = 1 });
        rig.ResetPlaySpaceForTest();
        bool lowered = rig.FloorRaiseForTest == -1f;
        rig.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
        bool directWalkKeeps = rig.FloorRaiseForTest == -1f;
        rig.Act(DashboardAction.GimmickToggle + Gimmicks.DirectWalkPage);
        rig.Act(DashboardAction.GimmickToggle + Gimmicks.SpidermanPage);
        bool flipClears = rig.ResetRaiseAppliedForTest == 0 && rig.FloorRaiseForTest == 0;
        rig.Act(DashboardAction.GimmickToggle + Gimmicks.SpidermanPage);
        rig.ResetPlaySpaceForTest();
        bool again = rig.FloorRaiseForTest == -1f;
        rig.DisconnectForTest();
        Check(lowered && directWalkKeeps && flipClears && again && rig.ResetRaiseAppliedForTest == 0 && rig.FloorRaiseForTest == 0,
            "The lowered floor stays with Direct Walk, is cleared when a flip gimmick starts, and on Disconnect");
    }

    // The instant Reset on the rig to a negative height: the calibration layer holds it, the driver is cleared.
    private static void ResetOffsetNegativeInstantChecks()
    {
        foreach (var (name, mode) in new[] { ("3D Space Drag", TeleportMode.SpaceDrag3D), ("Space Drag", TeleportMode.SpaceDrag) })
        {
            using var rig = new SmoothResetRig(mode, SmoothTurned, SmoothFar);
            ResetOffsetPick(rig, 1, -150, -300);
            rig.Tick();
            var before = (rig.Shown, rig.Channel!.FlightSequence, rig.Channel.View.ReadInt32(4), rig.Reads);
            rig.Window.Act(DashboardAction.WristResetOffset); // slot 2 (-300 cm)
            rig.Window.Act(DashboardAction.WristResetOffset); // none
            rig.Window.Act(DashboardAction.WristResetOffset); // slot 1 again
            bool movesNothing = (rig.Shown, rig.Channel.FlightSequence, rig.Channel.View.ReadInt32(4), rig.Reads) == before && rig.Window.FloorRaiseForTest == 0 && rig.Window.PanelStateNow.ResetOffsetSlot == 1;
            rig.Window.ResetPlaySpaceForTest();
            bool atN = NearCalibration(rig.Calibration, ResetOffsetRaised(rig, -1.5f)) && rig.Channel.View.ReadInt32(4) == 0 && rig.Window.ReadyTextsForTest().Ready == "Play space restored at -150 cm." &&
                MathF.Abs(rig.Space.Offset.Y + 1.5f) < 1e-4f && rig.Space.StartingCalibration is { } kept && kept.Matches(rig.Start);
            rig.Tick();
            rig.Tick();
            bool driverCleared = RotationDegrees(rig.Rotation) < .01 && rig.Translation.Length() < .01f;
            var displayed = rig.Window.DisplayedPoseForTest().Offset;
            Check(movesNothing && atN && driverCleared && MathF.Abs(displayed.Y + 1.5f) < .011f && MathF.Abs(rig.Window.FloorRaiseForTest + 1.5f) < 1e-6f,
                $"{name}: picking a negative slot moves nothing; the instant Reset then ends at the start minus 150 cm with the driver cleared, the header shows Y {displayed.Y:0.00}, the floor is lowered");
            rig.Window.ResetPlaySpaceForTest();
            bool again = NearCalibration(rig.Calibration, ResetOffsetRaised(rig, -1.5f));
            rig.Window.Act(DashboardAction.WristResetOffset);
            rig.Window.ResetPlaySpaceForTest();
            bool other = NearCalibration(rig.Calibration, ResetOffsetRaised(rig, -3f)) && MathF.Abs(rig.Window.FloorRaiseForTest + 3f) < 1e-6f;
            rig.Window.Act(DashboardAction.WristResetOffset);
            rig.Window.ResetPlaySpaceForTest();
            bool none = rig.Calibration.Matches(rig.Start) && rig.Window.FloorRaiseForTest == 0 && rig.Window.ReadyTextsForTest().Ready == "Play space restored.";
            Check(again && other && none, $"{name}: a second Reset lands at -N again, another slot goes to its height, none goes back to the start and the floor to 0");
        }
    }

    // A full Smooth Reset to a negative height ends where the instant Reset puts you: start - N, with no step at the touchdown.
    private static void ResetOffsetNegativeSmoothChecks()
    {
        var cases = new (string Name, TeleportMode Mode, Quaternion Rotation, Vector3 Translation, bool Moved)[]
        {
            ("from the start (a calibration-only height flight)", TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, false),
            ("from a driver offset", TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar, false),
            ("from a moved calibration", TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero, true),
            ("from a driver offset and a moved calibration (Space Drag)", TeleportMode.SpaceDrag, SmoothTurned, SmoothFar, true),
        };
        foreach (var (name, mode, rotation, translation, moved) in cases)
        {
            using var rig = new SmoothResetRig(mode, rotation, translation);
            if (moved) rig.Space.Drag(rig.Start, new Vector3(3, .6f, -2));
            ResetOffsetPick(rig, 1, -150, 300);
            rig.Tick();
            var positions = new List<Vector3>();
            float raiseSeen = 0;
            var run = SmoothFly(rig, each: r => { positions.Add(r.Calibration.Origin.Position); raiseSeen = r.Window.SmoothResetRaiseForTest; });
            bool ended = run is not null && !rig.Window.SmoothResetRunning && NearCalibration(rig.Calibration, ResetOffsetRaised(rig, -1.5f)) && rig.Channel!.View.ReadInt32(4) == 0 &&
                rig.Window.ReadyTextsForTest().Ready == "Play space restored at -150 cm." && MathF.Abs(raiseSeen + 1.5f) < 1e-6f && rig.Window.SmoothResetRaiseForTest == 0 &&
                MathF.Abs(rig.Window.FloorRaiseForTest + 1.5f) < 1e-6f;
            Check(ended, $"Smooth Reset {name}: the flight starts, flies and lands at the start minus 150 cm (ran {run?.EndAt - run?.StartAt} ms), the text and the lowered floor say so");
            if (run is null || positions.Count < 4) continue;
            float lastStep = Vector3.Distance(positions[^1], rig.Calibration.Origin.Position);
            float biggest = 0;
            for (int i = 1; i < positions.Count; i++) biggest = Math.Max(biggest, Vector3.Distance(positions[i], positions[i - 1]));
            float expectedHeight = translation.Y + (moved ? .6f : 0) + 1.5f; // how far the user is above the target (the target is 1.5 m below the start)
            Check(lastStep <= biggest * 1.5f + .002f && lastStep < .05f && MathF.Abs((float)run.Plan.Height - expectedHeight) < .02f,
                $"Smooth Reset {name}: no step at the touchdown ({lastStep * 1000:0.0} mm against the largest step {biggest * 1000:0.0} mm), the plan's height is {run.Plan.Height:0.00} m (expected {expectedHeight:0.00})");
            rig.Tick();
            Check(RotationDegrees(rig.Rotation) < .01 && rig.Translation.Length() < .01f, $"Smooth Reset {name}: level and the driver cleared after the touchdown at the negative height");
        }

        // A wrist press mid-flight changes the pick only; a second wrist press lands at -N at once; Action stops it and forgets the frozen height.
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            ResetOffsetPick(rig, 1, -150, 300);
            rig.Tick();
            int flying = 0;
            var run = SmoothFly(rig, each: r =>
            {
                if (++flying == 20) r.Window.Act(DashboardAction.WristResetOffset);
            });
            Check(run is not null && flying > 20 && NearCalibration(rig.Calibration, ResetOffsetRaised(rig, -1.5f)) && rig.Window.PanelStateNow.ResetOffsetSlot == 2 && MathF.Abs(rig.Window.FloorRaiseForTest + 1.5f) < 1e-6f,
                "A wrist Offset press during a Smooth Reset to a negative height changes the pick only: the flight still lands at -150 cm");
            rig.Window.ResetPlaySpaceForTest();
            Check(NearCalibration(rig.Calibration, ResetOffsetRaised(rig, 3f)), "The next Reset goes to the new pick (from a negative landing to a positive height)");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            ResetOffsetPick(rig, 1, -150);
            rig.Tick();
            rig.Window.Act(DashboardAction.WristSmoothReset);
            for (int tick = 0; tick < 60 && rig.Window.SmoothResetPhaseForTest != "Flying"; tick++) rig.Tick();
            for (int tick = 0; tick < 30; tick++) rig.Tick();
            bool flyingNow = rig.Window.SmoothResetRunning && !NearCalibration(rig.Calibration, ResetOffsetRaised(rig, -1.5f));
            rig.Window.Act(DashboardAction.WristSmoothReset);
            Check(flyingNow && !rig.Window.SmoothResetRunning && NearCalibration(rig.Calibration, ResetOffsetRaised(rig, -1.5f)) && rig.Channel!.View.ReadInt32(4) == 0 && MathF.Abs(rig.Window.FloorRaiseForTest + 1.5f) < 1e-6f,
                "A second wrist press while a Smooth Reset to a negative height flies lands at the start minus N at once");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag3D, SmoothTurned, SmoothFar))
        {
            ResetOffsetPick(rig, 1, -150);
            rig.Window.HoldForTest = origin => { };
            rig.Tick();
            rig.Window.Act(DashboardAction.WristSmoothReset);
            for (int tick = 0; tick < 60 && rig.Window.SmoothResetPhaseForTest != "Flying"; tick++) rig.Tick();
            bool frozen = MathF.Abs(rig.Window.SmoothResetRaiseForTest + 1.5f) < 1e-6f;
            rig.Tick(PadPressed());
            Check(frozen && !rig.Window.SmoothResetRunning && rig.Window.SmoothResetRaiseForTest == 0 && rig.Window.FloorRaiseForTest == 0, "A stopped Smooth Reset to a negative height forgets its frozen height and lowers no floor");
        }
    }

    // The lowered floor: Space Drag with gravity rests at -N after a Reset to -N; the resumed fall, the fixed floor bounce, the flight block's floor limit and the Rubber Band floor limit follow.
    private static void ResetOffsetNegativeFloorChecks()
    {
        static float Settle(SmoothResetRig rig, int ticks = 400)
        {
            for (int tick = 0; tick < ticks; tick++) rig.Tick();
            return rig.Space.Offset.Y;
        }
        AppSettings Gravity(SmoothResetRig rig) => rig.Window.SettingsNow with { SpaceDragGravity = 100, SpaceDragFloorBounce = false, SpaceDragLockHeight = false, FlightGravity = 100 };

        // A Reset to -100 cm: no fall (the user is already at the rest height), a fall from above lands at -1 (not at 0), a Reset with none puts the floor back to 0.
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            rig.Window.ApplySavedForTest(Gravity(rig));
            ResetOffsetPick(rig, 1, -100);
            rig.Window.ResetPlaySpaceForTest();
            float rest = rig.Space.Offset.Y;
            rig.Window.SetAppGlideForTest(Vector3.Zero, 0, Vector3.Zero);
            float stays = Settle(rig, 300);
            Check(MathF.Abs(rest + 1f) < 1e-4f && MathF.Abs(stays + 1f) < .002f, $"Space Drag with gravity rests at -N after a Reset to -N: no fall, no float up to 0 (Offset.Y {rest:0.000} then {stays:0.000})");
            rig.Space.Drag(rig.Calibration, new Vector3(0, .5f, 0));
            rig.Window.SetAppGlideForTest(Vector3.Zero, 0, Vector3.Zero);
            float landed = Settle(rig);
            Check(MathF.Abs(landed + 1f) < .003f, $"A fall from 0.5 m above -N lands at -N (ended at {landed:0.000} m)");
            rig.Window.Act(DashboardAction.WristResetOffset); // none
            rig.Window.ResetPlaySpaceForTest();
            rig.Space.Drag(rig.Calibration, new Vector3(0, 1, 0));
            rig.Window.SetAppGlideForTest(Vector3.Zero, 0, Vector3.Zero);
            float floor = Settle(rig);
            Check(rig.Window.FloorRaiseForTest == 0 && MathF.Abs(floor) < .003f, $"A Reset with none picked after a negative one puts the floor back to 0 (ended at {floor:0.000} m)");
        }

        // The fall that starts again after an Upright turn and after the dashboard measures from the lowered floor.
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            rig.Window.ApplySavedForTest(Gravity(rig));
            ResetOffsetPick(rig, 1, -100);
            rig.Window.ResetPlaySpaceForTest();
            rig.Window.SetUprightResumeForTest(true);
            rig.Window.StepDriverLevelForTest(rig.Now);
            bool restNoFall = !rig.Window.FallingNow && !rig.Window.UprightResumePendingForTest;
            rig.Space.Drag(rig.Calibration, new Vector3(0, .5f, 0));
            rig.Window.SetUprightResumeForTest(true);
            rig.Window.StepDriverLevelForTest(rig.Now);
            bool aboveFalls = rig.Window.FallingNow;
            Check(restNoFall && aboveFalls, "The resumed fall after an Upright turn does not start at the lowered rest height and does start above it");
        }
        using (var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero))
        {
            rig.Window.ApplySavedForTest(Gravity(rig));
            ResetOffsetPick(rig, 1, -100);
            rig.Window.ResetPlaySpaceForTest();
            bool restNoFall = !rig.Window.ResumeFallAfterDashboardForTest() && !rig.Window.FallingNow;
            rig.Space.Drag(rig.Calibration, new Vector3(0, .5f, 0));
            bool aboveFalls = rig.Window.ResumeFallAfterDashboardForTest() && rig.Window.FallingNow;
            Check(restNoFall && aboveFalls, "When the dashboard closes the fall does not start at the lowered rest height and does start 0.5 m above it");
        }

        // Floor bounce with a fixed floor offset: the floor limit is 70 cm plus the (negative) raise.
        foreach (bool lowered in new[] { false, true })
        {
            using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, Quaternion.Identity, Vector3.Zero);
            rig.Window.ApplySavedForTest(Gravity(rig) with { SpaceDragFloorBounce = true, SpaceDragFloorOffsetAuto = false, SpaceDragFloorOffsetCm = 70 });
            ResetOffsetPick(rig, 1, -100);
            if (lowered) rig.Window.ResetPlaySpaceForTest();
            float head = .75f + (lowered ? -1f : 0f); // 5 cm above the 70 cm floor limit, minus the lowering
            var (movement, speed) = rig.Window.FixedFloorBounceForTest(-.1f, -2f, head);
            Check(MathF.Abs(movement + .05f) < 1e-4f && speed > 1f,
                $"Floor bounce with a fixed floor offset bounces {(lowered ? "at the lowered floor (70 cm - N) after a Reset to -N" : "at 70 cm with no raise")} (cut to {movement:0.000} m, speed {speed:0.00})");
        }

        // The flight block's floor limit follows the lowered floor: rest - the play space's height = 0 after a Reset to -N, +1 m when the same height came from a drag.
        foreach (bool lowered in new[] { true, false })
        {
            using var rig = new SmoothResetRig(TeleportMode.Flight, Quaternion.Identity, Vector3.Zero);
            rig.Window.ApplySavedForTest(Gravity(rig));
            ResetOffsetPick(rig, 1, -100);
            if (lowered) rig.Window.ResetPlaySpaceForTest();
            else rig.Space.Drag(rig.Start, new Vector3(0, -1, 0)); // the same height by a drag: the floor stays at 0
            rig.Window.SetAppGlideForTest(new Vector3(0, 0, 1), 0, Vector3.Zero);
            rig.Tick();
            float limit = rig.Channel!.View.ReadSingle(420 + 72);
            Check(MathF.Abs(limit - (lowered ? 0f : 1f)) < 1e-4f && MathF.Abs(rig.Space.Offset.Y + 1f) < .01f,
                $"Flight Mode's floor limit in the driver is {(lowered ? "0 after a Reset to -N (the floor is at -N)" : "+1 m when the same height came from a drag")} (read {limit:0.000})");
        }

        // Rubber Band: the limit is raise - lift, captured at the start and again at a Reset.
        using (var rig = BandRig())
        {
            ResetOffsetPick(rig, 1, -150);
            rig.Window.Act(DashboardAction.Reset);
            rig.Space.Drag(rig.Space.CurrentCalibration(), new Vector3(0, .3f, 0)); // lifted another 0.3 m on top of the lowering
            BandOn(rig);
            BandTicks(rig, 4);
            var started = BandBlock(rig);
            Check(Math.Abs(started.Limit - (-1.5f - rig.Space.Offset.Y)) < 1e-5 && Math.Abs(started.Limit + .3f) < 1e-5, $"Rubber Band: with a Reset offset of -150 cm and 30 cm of lift on top the limit is raise - lift = {started.Limit:0.000} m");
            rig.Window.Act(DashboardAction.Reset);
            BandTicks(rig, 6);
            var after = BandBlock(rig);
            Check(after.Epoch != started.Epoch && Math.Abs(after.Limit) < 1e-5 && after.Ack == after.Epoch,
                $"Rubber Band: a Reset to a negative height re-arms with a new epoch ({started.Epoch} -> {after.Epoch}) and that Reset's limit ({after.Limit:0.000})");
        }
    }
}
