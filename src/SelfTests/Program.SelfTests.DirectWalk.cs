// Program: self-test checks for Direct Walk: defaults, steppers, saved settings, its page, the registry and wrist catalog, the walk and turn math, Action ignored, mode restored.
using System.Numerics;

internal static partial class Program
{
    private static void TestDirectWalk(SelfTestContext ctx)
    {
        int page = Gimmicks.DirectWalkPage;
        Check(page == 3 && Gimmicks.All[page].Toggle == WristToggle.DirectWalk && Gimmicks.All[page].Name == "Direct Walk" && Gimmicks.All[page].WristLabel == "Direct walk" &&
            Gimmicks.All[page].StandInMode == TeleportMode.SpaceDrag && Gimmicks.All[page].CannotStart is not null &&
            Gimmicks.Pages.Length == Gimmicks.All.Length + 4 && Gimmicks.BobbingPage == 4 && Gimmicks.SnapRollPage == Gimmicks.Pages.Length - 1 && Gimmicks.Pages[Gimmicks.BobbingPage].Name == "Idle Bobbing" &&
            Gimmicks.For(WristToggle.DirectWalk) == Gimmicks.All[page] && Gimmicks.IsUsable(WristToggle.DirectWalk, true, false),
            "Direct Walk is the fourth gimmick (after Rubber Band), Idle Bobbing is the page after the gimmicks (Snap Roll is the last page), and its wrist toggle is a gimmick toggle");
        Check(WristMenu.Toggles.Any(item => item.Toggle == WristToggle.DirectWalk && item.Label == "Direct walk") &&
            WristEntry.ForToggle(Array.FindIndex(WristMenu.Toggles, item => item.Toggle == WristToggle.DirectWalk)).Key == "toggle:DirectWalk" &&
            Enum.GetValues<WristToggle>().Last() == WristToggle.ResetOffset && (int)WristToggle.DirectWalk == 8 && (int)WristToggle.NextWall == 7,
            "Direct Walk is in the wrist menu editor's catalog, saved by name, and was appended to the toggle list");

        // Defaults, steppers and lock sticks from the page.
        using var window = new MainWindow(connectOnShow: false);
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + page);
        bool defaults = window.PanelStateNow is { DirectWalkSpeed: 6f, DirectWalkTurnMultiplier: 1m, DirectWalkLockSticks: true, DirectWalkMode: false, Gimmick: 3 } &&
            AppSettings.FreshDefaults is { DirectWalkSpeed: 6f, DirectWalkTurnMultiplier: 1m, DirectWalkLockSticks: true };
        window.Act(DashboardAction.DirectWalkSpeedUp);
        window.Act(DashboardAction.DirectWalkTurnUp);
        bool stepped = MathF.Abs(window.PanelStateNow.DirectWalkSpeed - 6.1f) < 1e-5f && window.PanelStateNow.DirectWalkTurnMultiplier == 1.25m;
        for (int i = 0; i < 199; i++) { window.Act(DashboardAction.DirectWalkSpeedUp); window.Act(DashboardAction.DirectWalkTurnUp); }
        bool tops = MathF.Abs(window.PanelStateNow.DirectWalkSpeed - 26f) < 1e-3f && MathF.Abs(window.SettingsNow.DirectWalkSpeed - 26f) < 1e-3f && window.PanelStateNow.DirectWalkTurnMultiplier == 10m && window.SettingsNow.DirectWalkTurnMultiplier == 10m; // 200 presses from 6: no stop at 10
        for (int i = 0; i < 300; i++) { window.Act(DashboardAction.DirectWalkSpeedDown); window.Act(DashboardAction.DirectWalkTurnDown); }
        bool bottoms = MathF.Abs(window.PanelStateNow.DirectWalkSpeed - .1f) < 1e-5f && window.PanelStateNow.DirectWalkTurnMultiplier == .25m;
        // Triple press on a value resets to the default (the value areas are looked up in the page's rows).
        var speedValue = GimmickValuePoint(window.PanelStateNow, DashboardAction.DirectWalkSpeedDown);
        var turnValue = GimmickValuePoint(window.PanelStateNow, DashboardAction.DirectWalkTurnDown);
        for (int press = 0; press < 3; press++)
        {
            window.PointerAt(speedValue, true);
            window.PointerAt(speedValue, false);
        }
        for (int press = 0; press < 3; press++)
        {
            window.PointerAt(turnValue, true);
            window.PointerAt(turnValue, false);
        }
        bool reset = window.PanelStateNow is { DirectWalkSpeed: 6f, DirectWalkTurnMultiplier: 1m };
        bool repeats = window.RepeatAllowedNow(DashboardAction.DirectWalkSpeedUp) && window.RepeatAllowedNow(DashboardAction.DirectWalkTurnDown) &&
            MainWindow.IsStepAction(DashboardAction.DirectWalkSpeedDown) && MainWindow.IsStepAction(DashboardAction.DirectWalkSpeedUp) &&
            MainWindow.IsStepAction(DashboardAction.DirectWalkTurnDown) && MainWindow.IsStepAction(DashboardAction.DirectWalkTurnUp);
        window.Act(DashboardAction.GimmickItem);
        bool onlyOnItsPage = !window.RepeatAllowedNow(DashboardAction.DirectWalkSpeedUp);
        window.Act(DashboardAction.GimmickItem + page);
        window.Act(DashboardAction.DirectWalkLockSticks);
        bool lockOff = window.PanelStateNow is { DirectWalkLockSticks: false } && !window.SettingsNow.DirectWalkLockSticks;
        window.Act(DashboardAction.DirectWalkLockSticks);
        bool lockBack = window.PanelStateNow.DirectWalkLockSticks;
        Check(defaults && stepped && tops && bottoms && reset && repeats && onlyOnItsPage && lockOff && lockBack,
            "Direct Walk: 6 m/s, 1x and Lock sticks on by default; walk speed 0.1 to 10 in 0.1 steps and turn speed 0.25 to 10 in 0.25 steps clamp at both ends, repeat only on its page, reset by three presses; Lock sticks toggles");

        // Saved and reloaded; bad values are clamped when the window loads them.
        string path = Path.Combine(Path.GetTempPath(), $"space-teleporter-directwalk-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            file.Save(new AppSettings { DirectWalkSpeed = 7.5f, DirectWalkTurnMultiplier = 2.25m, DirectWalkLockSticks = false });
            bool roundTrip = file.Load() is { DirectWalkSpeed: 7.5f, DirectWalkTurnMultiplier: 2.25m, DirectWalkLockSticks: false };
            file.Save(new AppSettings { DirectWalkSpeed = 250.5f });
            bool bigSaved = file.Load() is { DirectWalkSpeed: 250.5f };
            file.Save(new AppSettings());
            bool fresh = file.Load() is { DirectWalkSpeed: 6f, DirectWalkTurnMultiplier: 1m, DirectWalkLockSticks: true };
            Check(roundTrip && bigSaved && fresh && typeof(AppSettings).GetProperties().All(property => property.Name != "DirectWalkMode"),
                "Direct Walk's speed, turn speed and Lock sticks survive a reload; the gimmick's on-state is not saved");
        }
        finally { File.Delete(path); }

        // The page: both steppers (with value areas) and the toggle, no on/off button, and every text fits.
        var shown = window.PanelStateNow with { GimmicksOpen = true, Gimmick = page, SettingsOpen = false, InfoOpen = false };
        var lockTile = TargetOf(shown, DashboardAction.DirectWalkLockSticks);
        var turnUp = TargetOf(shown, DashboardAction.DirectWalkTurnUp);
        bool hits = new[] { DashboardAction.DirectWalkSpeedDown, DashboardAction.DirectWalkSpeedUp, DashboardAction.DirectWalkTurnDown, DashboardAction.DirectWalkTurnUp,
                DashboardAction.DirectWalkLockSticks, DashboardAction.GimmickItem + Gimmicks.DirectWalkPage }.All(action => ClickCentreGives(shown, action)) &&
            DashboardPanel.StepperValueAt(GimmickValuePoint(shown, DashboardAction.DirectWalkSpeedDown), shown) == DashboardAction.DirectWalkSpeedDown &&
            DashboardPanel.StepperValueAt(GimmickValuePoint(shown, DashboardAction.DirectWalkTurnDown), shown) == DashboardAction.DirectWalkTurnDown &&
            DashboardPanel.HitTest(new PointF(lockTile.Right + 70, lockTile.Y + 29), shown) == DashboardAction.None && DashboardPanel.HitTest(new PointF(390, 600), shown) == DashboardAction.None &&
            // Right of the Turn stepper's "+" and its row answers nothing, and no target lies there.
            DashboardPanel.HitTest(new PointF(turnUp.Right + 8, turnUp.Y + turnUp.Height / 2f), shown) == DashboardAction.None &&
            !PanelTargets(shown).Any(t => t.Bounds.X >= turnUp.Right && t.Bounds.Top < turnUp.Bottom && t.Bounds.Bottom > turnUp.Top);
        bool noToggleButton = true;
        foreach (var state in new[] { shown, shown with { DirectWalkMode = true } })
            for (int y = 0; y < 800 && noToggleButton; y += 6)
                for (int x = 0; x < DashboardPanel.Width; x += 6)
                    if (DashboardPanel.HitTest(new PointF(x, y), state) is >= DashboardAction.GimmickToggle and < DashboardAction.GimmickToggle + DashboardPanel.MaxGimmicks) { noToggleButton = false; break; }
        DashboardPanel.TextOverflows.Clear();
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            foreach (var state in new[] { shown, shown with { DirectWalkSpeed = 12345.6f, DirectWalkTurnMultiplier = 10m, DirectWalkLockSticks = false, DirectWalkMode = true } })
                DashboardPanel.DrawDirectWalkPage(graphics, state);
        Check(hits && noToggleButton && DashboardPanel.TextOverflows.Count == 0, "Direct Walk's page has both steppers (with value areas) and the Lock sticks toggle, no on/off button, and its texts fit: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(6)));

        // Walk: full forward stick for 1 s at 5 m/s is 5 m along the head's yaw on the floor, none in Y; inside the dead zone nothing; the speed scales it.
        Vector3 headForward = Vector3.Normalize(new Vector3(.6f, -.5f, -.8f)), flat = Vector3.Normalize(new Vector3(.6f, 0, -.8f));
        Vector3 forward5 = MainWindow.DirectWalkStep(new Vector2(0, 1), headForward, Vector3.UnitY, 1f, 5f);
        Vector3 inside = MainWindow.DirectWalkStep(new Vector2(0, .15f), headForward, Vector3.UnitY, 1f, 5f);
        Vector3 sideways = MainWindow.DirectWalkStep(new Vector2(1, 0), headForward, Vector3.UnitY, 1f, 5f);
        Vector3 doubled = MainWindow.DirectWalkStep(new Vector2(0, 1), headForward, Vector3.UnitY, 1f, 10f);
        Vector3 straightDown = MainWindow.DirectWalkStep(new Vector2(0, 1), -Vector3.UnitY, Vector3.UnitX, 1f, 5f);
        Check(Vector3.Distance(forward5, flat * 5f) < 1e-3f && forward5.Y == 0 && inside == Vector3.Zero && MathF.Abs(sideways.Y) < 1e-6f && MathF.Abs(sideways.Length() - 5f) < 1e-3f &&
            MathF.Abs(Vector3.Dot(sideways, flat)) < 1e-3f && Vector3.Distance(doubled, forward5 * 2) < 1e-3f && float.IsFinite(straightDown.Length()) && straightDown.Y == 0 &&
            MainWindow.DirectWalkStep(new Vector2(float.NaN, 1), headForward, Vector3.UnitY, 1f, 5f) == Vector3.Zero,
            "Direct Walk's left stick walks 5 m/s along the head's yaw on the floor (no height change), nothing inside the dead zone, scales with the speed, and stays finite looking straight down");

        // Turn: the rate is the Space Turn rate times the multiplier; twice the multiplier turns twice as fast; the dead zone turns nothing.
        float one = new TurnControls(true, 1m).Angle(1f, .05f), two = new TurnControls(true, 2m).Angle(1f, .05f);
        Check(one != 0 && MathF.Abs(two - one * 2) < 1e-6f && MathF.Abs(one - TurnControls.Default.Angle(1f, .05f)) < 1e-7f && new TurnControls(true, 2m).Angle(.1f, .05f) == 0,
            "Direct Walk's right stick turns at Space Turn's rate times its multiplier (2x is twice as fast)");

        // On and off: the Action button is ignored while it is on, Reset is not part of that, and turning it off brings the selected mode back.
        using var run = new MainWindow(connectOnShow: false);
        run.SelectMode(TeleportMode.Flight);
        bool before = !run.ActionIgnoredNow && !run.DirectWalkSwitchedOn && run.SettingsNow.Mode == TeleportMode.Flight;
        run.Act(DashboardAction.GimmickToggle + page);
        bool on = run.DirectWalkSwitchedOn && run.ActionIgnoredNow && run.IsGimmickOn && run.ActiveGimmick == Gimmicks.All[page] && run.PanelStateNow.DirectWalkMode &&
            run.SettingsNow.Mode == TeleportMode.Flight && run.PanelStateNow.Mode == TeleportMode.SpaceDrag && !run.ShowDragGridsNow && !run.PageDragNow;
        run.Act(DashboardAction.GimmickToggle + page);
        bool off = !run.DirectWalkSwitchedOn && !run.ActionIgnoredNow && !run.IsGimmickOn && run.PanelStateNow.Mode == TeleportMode.Flight && run.SettingsNow.Mode == TeleportMode.Flight;
        // The page with the gimmick off works like the selected mode (like the Idle Bobbing page): no Space Drag is forced there.
        run.Act(DashboardAction.Gimmicks);
        run.Act(DashboardAction.GimmickItem + page);
        bool pageLikeMode = !run.PageDragNow && run.PanelStateNow.Mode == TeleportMode.Flight;
        Check(before && on && off && pageLikeMode, "Direct Walk ignores the Action button while it is on, stands in as Space Drag, and turning it off brings the previous mode back; its page leaves the selected mode in charge");

        // Review fixes: Direct Walk's gravity is Space Drag's (fresh values, not the Australian setting), an open Custom pattern survives a gimmick, pages come from the registry.
        using var fixes = new MainWindow(connectOnShow: false);
        fixes.SelectMode(TeleportMode.SpaceDrag);
        for (int i = 0; i < 4; i++) fixes.Act(DashboardAction.GravityUp);
        int ownGravity = fixes.SpaceDragGravityNow;
        fixes.Act(DashboardAction.GimmickToggle + page);
        bool freshGravity = ownGravity > 0 && fixes.SpaceDragGravityNow == AppSettings.FreshDefaults.SpaceDragGravity && !fixes.AustralianActiveForTest;
        fixes.Act(DashboardAction.GimmickToggle + page);
        bool ownBack = fixes.SpaceDragGravityNow == ownGravity;
        var kept = new SavedPattern([new Vector3(0, 0, 1), new Vector3(1, 0, 1)], 500, "Kept");
        fixes.SelectMode(TeleportMode.Custom);
        fixes.OpenPatternForTest(kept, 0);
        fixes.Act(DashboardAction.GimmickToggle + page);
        bool closed = fixes.OpenedPattern is null && fixes.SelectedPatternNow == -1;
        fixes.Act(DashboardAction.GimmickToggle + page);
        bool restored = ReferenceEquals(fixes.OpenedPattern, kept) && fixes.SelectedPatternNow == 0 && fixes.PanelStateNow.Mode == TeleportMode.Custom;
        Check(freshGravity && ownBack && closed && restored && Gimmicks.AustralianPage == 0 && Gimmicks.SpidermanPage == 1,
            "Direct Walk uses Space Drag's fresh gravity, not Australian's; an open Custom pattern and its selection come back when the gimmick goes off; Australian and Spiderman pages come from the registry");
    }
}
