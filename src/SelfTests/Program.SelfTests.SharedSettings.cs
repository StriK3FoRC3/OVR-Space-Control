// Program: self-test checks for the one ceiling height and the one wall list every mode shares (steppers, Spiderman's Off, migration, saved walls).
using System.Numerics;

internal static partial class Program
{
    private static void SharedCeilingAndWallChecks(string savedPath)
    {
        // Spiderman's wall row keeps the old aim line in every state and adds the count; the rename page still says "Done or Save".
        string WallHint(int count, bool placing) => DashboardPanel.GimmickHintText(new PanelState(true, TeleportMode.SpaceDrag, CircleControls.Default, "", true,
            GimmicksOpen: true, Gimmick: 1, SpidermanWallCount: count, PlacingSpidermanWalls: placing));
        const string aim = "Aim at the floor, press Action. Up to 4 walls.";
        Check(WallHint(0, false).Contains(aim) && WallHint(0, false).Contains("None placed yet.")
            && WallHint(2, true).Contains(aim) && WallHint(2, true).Contains("2 of 4 placed.")
            && WallHint(4, false).Contains(aim) && WallHint(4, false).Contains("4 of 4 placed.")
            && DashboardPanel.RenameInstruction == "Enter the new name, then choose Done or Save.",
            "Spiderman's Place walls row always shows the aim line plus the count (none, placing, full), and the rename page says Done or Save");

        DragWall[] room =
        [
            new(new(0, 4, -2), new(0, 0, 1)), new(new(2, 4, 0), new(-1, 0, 0)), new(new(0, 4, 2), new(0, 0, -1)), new(new(-2, 4, 0), new(1, 0, 0))
        ];

        // One ceiling height: every page's stepper shows and edits it, in steps of 10 down to 100, and the three resets give 250.
        using var c = new MainWindow(connectOnShow: false);
        c.SelectMode(TeleportMode.SpaceDrag);
        c.Act(DashboardAction.CeilingUp);
        bool spaceDrag = c.PanelStateNow.CeilingCm == AppSettings.DefaultCeilingCm + 10;
        c.SelectMode(TeleportMode.ControllerTurn);
        bool threeD = c.PanelStateNow.CeilingCm == AppSettings.DefaultCeilingCm + 10;
        c.Act(DashboardAction.CeilingUp);
        c.Act(DashboardAction.Gimmicks);
        bool australianShows = c.PanelStateNow.AustralianCeilingCm == 270;
        c.Act(DashboardAction.AustralianCeilingUp);
        c.Act(DashboardAction.GimmickItem + 1);
        bool spidermanShows = c.PanelStateNow.SpidermanCeilingCm == 280;
        c.Act(DashboardAction.SpidermanCeilingUp);
        c.SelectMode(TeleportMode.SpaceDrag);
        bool oneValue = c.PanelStateNow is { CeilingCm: 290, AustralianCeilingCm: 290, SpidermanCeilingCm: 290 } && c.SettingsNow.SharedCeilingCm == 290;
        for (int i = 0; i < 40; i++) c.Act(DashboardAction.CeilingDown);
        bool minimum = c.PanelStateNow is { CeilingCm: 100, AustralianCeilingCm: 100 } && c.SettingsNow is { SharedCeilingCm: 100, SpidermanCeilingOff: false };
        c.Act(DashboardAction.AustralianCeilingUp);
        bool australianEdits = c.PanelStateNow.CeilingCm == 110;
        c.ResetStepper(DashboardAction.CeilingDown);
        bool resetSpaceDrag = c.PanelStateNow.CeilingCm == 250;
        c.Act(DashboardAction.AustralianCeilingUp);
        c.ResetStepper(DashboardAction.AustralianCeilingDown);
        bool resetAustralian = c.PanelStateNow.CeilingCm == 250;
        c.Act(DashboardAction.CeilingUp);
        c.ResetStepper(DashboardAction.SpidermanCeilingDown);
        bool resetSpiderman = c.PanelStateNow is { CeilingCm: 250, SpidermanCeilingCm: 250 };
        bool repeats = new[] { DashboardAction.CeilingUp, DashboardAction.CeilingDown, DashboardAction.AustralianCeilingUp, DashboardAction.AustralianCeilingDown }
            .All(MainWindow.IsStepAction);
        // The ceiling preview uses the shared height whichever page changed it.
        c.Act(DashboardAction.AustralianCeilingUp);
        bool preview = c.CeilingPreviewShowingNow && c.PanelStateNow.CeilingCm == 260;
        // Spiderman's Off leaves the shared height alone, and the other pages keep their height while it is off.
        for (int i = 0; i < 20; i++) c.Act(DashboardAction.SpidermanCeilingDown);
        bool offKeeps = c.PanelStateNow is { SpidermanCeilingCm: 0, CeilingCm: 100 } && c.SettingsNow.SpidermanCeilingOff == true;
        c.Act(DashboardAction.CeilingUp);
        bool offThenShared = c.PanelStateNow is { SpidermanCeilingCm: 0, CeilingCm: 110 };
        c.Act(DashboardAction.SpidermanCeilingUp);
        bool backOnSame = c.PanelStateNow is { SpidermanCeilingCm: 110, CeilingCm: 110 } && c.SettingsNow.SpidermanCeilingOff == false;
        Check(spaceDrag && threeD && australianShows && spidermanShows && oneValue && minimum && australianEdits && resetSpaceDrag && resetAustralian && resetSpiderman && repeats && preview && offKeeps && offThenShared && backOnSame,
            "Space Drag, 3D Space Drag, Australian and Spiderman steppers all show and edit one ceiling height (steps of 10 from 100, reset 250, repeat, preview); Spiderman's Off leaves it alone");

        // Migration of the four old heights and Spiderman's old 0 = Off.
        var file = new SettingsFile(savedPath + ".shared.json");
        (int Height, bool Off) Migrated(string json)
        {
            File.WriteAllText(savedPath + ".shared.json", json);
            var loaded = file.Load();
            return (loaded.SharedCeilingCmSaved, loaded.SpidermanCeilingOffSaved);
        }
        bool migration = Migrated("""{"SpidermanCeilingCm":800,"AustralianCeilingCm":300,"SpaceDragCeilingCm":350,"CeilingCm":400}""") == (800, false) &&
            Migrated("""{"SpidermanCeilingCm":0,"AustralianCeilingCm":300,"SpaceDragCeilingCm":350,"CeilingCm":400}""") == (300, true) &&
            Migrated("""{"AustralianCeilingCm":270,"SpaceDragCeilingCm":350,"CeilingCm":400}""") == (270, false) &&
            Migrated("""{"SpaceDragCeilingCm":350,"CeilingCm":400}""") == (350, false) &&
            Migrated("""{"CeilingCm":60}""") == (100, false) && Migrated("{}") == (250, false) &&
            Migrated("""{"SharedCeilingCm":420,"SpidermanCeilingCm":800,"SpidermanCeilingOff":true}""") == (420, true);
        file.Save(new AppSettings { SharedCeilingCm = 330 });
        string written = File.ReadAllText(savedPath + ".shared.json");
        bool noOldKeys = !written.Contains("AustralianCeilingCm") && !written.Contains("SpaceDragCeilingCm") && !written.Contains("\"CeilingCm\"") && !written.Contains("SpidermanCeilingCm") && written.Contains("SharedCeilingCm");
        File.Delete(savedPath + ".shared.json");
        Check(migration && noOldKeys, "An old settings file takes the first of Spiderman's (above 0), Australian's, Space Drag's, 3D Space Drag's height (800 stays 800; at least 100, else 250); an old 0 is Off; old keys are not written");

        // One wall list: what Spiderman placed is what Space Drag blocks on, and it is saved.
        using var w = new MainWindow(connectOnShow: false);
        w.AssumeDriverReady(true);
        w.SelectMode(TeleportMode.SpaceDrag);
        w.SetSpidermanWalls(room[..3]);
        bool shared = w.PanelStateNow is { WallCount: 3, SpidermanWallCount: 3 } && w.WallsBlock && w.SettingsNow.Walls is { Length: 3 };
        w.SetWalls(room);
        bool both = w.PanelStateNow is { WallCount: 4, SpidermanWallCount: 4 } && w.SettingsNow.Walls is { Length: 4 };
        // Nothing but the Place walls buttons removes them: mode switches, a gimmick on and off, a disconnect.
        w.SelectMode(TeleportMode.ControllerTurn);
        w.SelectMode(TeleportMode.Fly);
        w.SelectMode(TeleportMode.Circle);
        bool modes = w.PanelStateNow.WallCount == 4;
        w.Act(DashboardAction.Gimmicks);
        w.Act(DashboardAction.GimmickItem + 1);
        w.Act(DashboardAction.GimmickToggle);
        bool gimmickOn = w.IsGimmickOn && w.PanelStateNow.WallCount == 4;
        w.Act(DashboardAction.GimmickToggle);
        bool gimmickOff = !w.IsGimmickOn && w.PanelStateNow.WallCount == 4;
        w.DisconnectForTest();
        bool disconnected = w.PanelStateNow.WallCount == 4 && w.SettingsNow.Walls is { Length: 4 };
        // Round trip through the settings file.
        var wallFile = new SettingsFile(savedPath + ".walls.json");
        wallFile.Save(w.SettingsNow);
        var reloaded = SavedWall.ToWalls(wallFile.Load().Walls);
        bool roundTrip = reloaded.Count == 4 && reloaded.Zip(room).All(pair => Vector3.Distance(pair.First.Center, pair.Second.Center) < 1e-4f && Vector3.Distance(pair.First.Normal, pair.Second.Normal) < 1e-4f);
        File.Delete(savedPath + ".walls.json");
        // Either walls button removes placed walls without starting to place, and a Cancel keeps what is placed.
        w.SelectMode(TeleportMode.SpaceDrag);
        w.Act(DashboardAction.SpidermanWalls); // walls placed: the first press starts Edit walls, the second removes them
        w.Act(DashboardAction.SpidermanWalls);
        bool spidermanButton = w.PanelStateNow is { WallCount: 0, SpidermanWallCount: 0, PlacingSpidermanWalls: false } && w.SettingsNow.Walls is { Length: 0 };
        w.SetWalls(room[..2]);
        w.Act(DashboardAction.DragWalls);
        w.Act(DashboardAction.DragWalls);
        bool dragButton = w.PanelStateNow is { WallCount: 0, PlacingWalls: false } && w.SettingsNow.Walls is { Length: 0 };
        w.SetSpidermanWalls(room[..2]);
        w.FinishPlacingForTests(false);
        bool cancelKeeps = w.PanelStateNow is { WallCount: 2, PlacingWalls: false };
        Check(shared && both && modes && gimmickOn && gimmickOff && disconnected && roundTrip && spidermanButton && dragButton && cancelKeeps,
            "Space Drag, 3D Space Drag and Spiderman share one wall list that is saved; mode switches, a gimmick on and off and a disconnect keep it, only the Place walls buttons clear it");

        // Placing does not resume after a gimmick: the flag is cleared when the gimmick goes on, and a failed settings load still saves placed walls.
        using var p = new MainWindow(connectOnShow: false);
        p.AssumeDriverReady(true);
        p.SelectMode(TeleportMode.SpaceDrag);
        p.SetWalls(room[..2]);
        p.Act(DashboardAction.DragWalls); // starts Edit walls
        p.Act(DashboardAction.DragWalls); // removes them
        p.Act(DashboardAction.DragWalls);
        bool placing = p.PlacingWallsNow;
        p.Act(DashboardAction.Gimmicks);
        p.Act(DashboardAction.GimmickItem + 1);
        p.Act(DashboardAction.GimmickToggle);
        bool clearedOn = p.IsGimmickOn && !p.PlacingWallsNow && !p.PanelStateNow.PlacingWalls;
        p.Act(DashboardAction.GimmickToggle);
        bool noResume = !p.IsGimmickOn && !p.PlacingWallsNow && !p.PanelStateNow.PlacingWalls;
        var failedFile = new SettingsFile(savedPath + ".failed.json");
        bool savedAfterFailure = p.WallSaveScheduledAfterFailedLoad(failedFile);
        Check(placing && clearedOn && noResume && savedAfterFailure, "Placing walls does not resume after a gimmick, and placed walls are saved even after the settings failed to load");

        // The walls button: text and outline follow "placing or walls placed"; a press with walls placed only removes them.
        bool texts = DashboardPanel.WallButtonText(false, 0) == "Place walls" && DashboardPanel.WallButtonText(false, 1) == "Edit walls" &&
            DashboardPanel.WallButtonText(false, 3) == "Edit walls" && DashboardPanel.WallButtonText(false, 4) == "Edit walls" && DashboardPanel.WallButtonText(true, 2) == "Cancel" &&
            DashboardPanel.WallButtonText(false, 2, editBlocked: true) == "Remove walls" && DashboardPanel.WallButtonText(true, 2, editing: true) == "Remove walls";
        using var r = new MainWindow(connectOnShow: false);
        r.AssumeDriverReady(true);
        r.SelectMode(TeleportMode.SpaceDrag);
        r.SetWalls(room[..1]);
        var one = r.PanelStateNow;
        bool outlines = !one.PlacingWalls && !one.PlacingSpidermanWalls && DashboardPanel.WallButtonActive(one.PlacingSpidermanWalls, one.SpidermanWallCount) &&
            DashboardPanel.ModeRows(one).Any(c => c.Action == DashboardAction.DragWalls && c.On && c.Label == "Edit walls") &&
            r.WristToggleOn(WristToggle.Walls) && !DashboardPanel.WallButtonActive(false, 0);
        r.SetWalls(room[..2]);
        r.Act(DashboardAction.DragWalls); // Edit walls
        r.Act(DashboardAction.DragWalls); // Remove walls
        bool removesDrag = r.PanelStateNow is { WallCount: 0, PlacingWalls: false } && r.PanelStateNow.Status == "Walls removed." && !r.WristToggleOn(WristToggle.Walls) && r.SettingsNow.Walls is { Length: 0 };
        r.SetWalls(room[..2]);
        r.Act(DashboardAction.SpidermanWalls);
        r.Act(DashboardAction.SpidermanWalls);
        bool removesSpiderman = r.PanelStateNow is { SpidermanWallCount: 0, PlacingSpidermanWalls: false } && r.PanelStateNow.Status == "Walls removed.";
        r.Act(DashboardAction.DragWalls);
        bool startsOnNone = r.PanelStateNow is { PlacingWalls: true, WallCount: 0 };
        r.Act(DashboardAction.DragWalls);
        bool cancels = r.PanelStateNow is { PlacingWalls: false, WallCount: 0 } && r.PanelStateNow.Status == "Walls cleared.";
        Check(texts && outlines && removesDrag && removesSpiderman && startsOnNone && cancels,
            "The walls button reads Place walls, Cancel, Edit walls or Remove walls and is outlined while placing or with walls placed (Space Drag page, Spiderman page, wrist); a press with walls starts Edit walls and a second removes them, with none it starts placing, while placing it cancels");

        // Loading: at most 4, non-finite numbers and a zero normal dropped, normals normalized.
        var bad = new SavedWall[]
        {
            new(0, 4, 0, 0, 0, 2), new(float.NaN, 4, 0, 0, 0, 1), new(1, 4, 0, 0, 0, 0), new(1, 4, 0, float.PositiveInfinity, 0, 1), new(2, 4, 0, 1, 0, 0),
            new(3, 4, 0, 0, 0, 1), new(4, 4, 0, 0, 0, 1), new(5, 4, 0, 0, 0, 1)
        };
        var kept = SavedWall.ToWalls(bad);
        bool dropped = kept.Count == 4 && kept[0].Normal == new Vector3(0, 0, 1) && kept[1].Center.X == 2 && kept[2].Center.X == 3 && kept[3].Center.X == 4 && SavedWall.ToWalls(null).Count == 0 &&
            SavedWall.From(kept.Concat(kept)).Length == 4 && SavedWall.From([new DragWall(new(float.NaN, 0, 0), Vector3.UnitZ)]).Length == 0;
        Check(dropped, "Loading saved walls keeps at most 4, drops non-finite entries and a zero normal, and normalizes the normals");
    }
}
