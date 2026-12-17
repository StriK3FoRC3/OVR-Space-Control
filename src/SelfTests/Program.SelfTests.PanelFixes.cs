// Program: self-test dashboard fixes: controller choosers on one line at one size, one name for the turn speed, "Smooth" movement, only drawn destructive buttons turn red, the offset coordinates label.
internal static partial class Program
{
    private static void TestPanelFixes(SelfTestContext ctx)
    {
        var panel = ctx.Panel;
        TestControllerChoosers(panel);
        TestDestructiveTargets(ctx);
        TestRenamedLabels(ctx);
    }

    /// <summary>Wrist menu, Fly direction and Space Drag rotation pivot: "Left controller" and "Right controller" are drawn once, on one line, at one size, inside the chip's text box; Off / Headset keep the normal size.</summary>
    private static void TestControllerChoosers(PanelState panel)
    {
        var cases = new (string Name, string Label, Func<string, PanelState> State)[]
        {
            ("Wrist menu", "Wrist menu", o => panel with { SettingsOpen = true, WristSettingsOpen = true, WristMenu = o == "Left controller" ? WristMenuHand.Left : o == "Right controller" ? WristMenuHand.Right : WristMenuHand.Off }),
            ("Fly direction", "Fly direction", o => panel with { Mode = TeleportMode.Flight, FlyDirection = o == "Left controller" ? DragPivot.LeftController : o == "Right controller" ? DragPivot.RightController : DragPivot.Headset }),
            ("Rotation pivot", "Space Drag rotation pivot", o => panel with { SettingsOpen = true, RotationPivot = o == "Left controller" ? DragPivot.LeftController : o == "Right controller" ? DragPivot.RightController : DragPivot.Headset })
        };
        foreach (var (name, label, make) in cases)
        {
            var sizes = new Dictionary<string, int>();
            foreach (string option in new[] { "Left controller", "Right controller", name == "Wrist menu" ? "Off" : "Headset" })
            {
                var state = make(option);
                var row = UniformRowsOf(state)!.First(r => r.Label == label);
                Check(row.Value == option, $"{name}: the row shows '{option}' (shows '{row.Value}')");
                var log = new List<(string Value, int Size)>();
                DashboardPanel.TextLog = log;
                DashboardPanel.TextOverflows.Clear();
                try { using var p = new DashboardPanel(); p.Render(state); }
                finally { DashboardPanel.TextLog = null; }
                var drawn = log.Where(e => e.Value == option).ToList();
                bool controller = option.EndsWith("controller");
                if (!controller) { Check(drawn.Count > 0 && drawn.All(e => e.Size >= DashboardPanel.ControlTextSize), $"{name}: '{option}' keeps the normal size"); continue; }
                Check(drawn.Count == 1, $"{name}: '{option}' is drawn once, on one line ({drawn.Count} pieces)");
                Check(DashboardPanel.TextOverflows.Count == 0, $"{name}: '{option}' is not cut off: " + string.Join("; ", DashboardPanel.TextOverflows.Take(3)));
                if (drawn.Count != 1) continue;
                sizes[option] = drawn[0].Size;
                Check(drawn[0].Size >= DashboardPanel.ChipFitFloor, $"{name}: '{option}' is at least {DashboardPanel.ChipFitFloor} px (is {drawn[0].Size})");
            }
            Check(sizes.GetValueOrDefault("Left controller") == sizes.GetValueOrDefault("Right controller") && sizes.ContainsKey("Left controller"),
                $"{name}: Left and Right controller are drawn at the same size (left {sizes.GetValueOrDefault("Left controller")}, right {sizes.GetValueOrDefault("Right controller")})");
        }
        Check(DashboardPanel.ControllerFit("Left controller") == "Right controller" && DashboardPanel.ControllerFit("Right controller") == "Right controller"
            && DashboardPanel.ControllerFit("Headset") is null && DashboardPanel.ControllerFit("Off") is null && DashboardPanel.ControllerFit("Tracker 1") is null,
            "ControllerFit sizes only the two controller options by 'Right controller'");
    }

    /// <summary>Only a destructive button that is really drawn registers its tile: Save height is not red, Delete is; after every render each registered tile answers with a destructive action.</summary>
    private static void TestDestructiveTargets(SelfTestContext ctx)
    {
        var states = AllPanelStates(ctx.Panel);
        var extra = new List<PanelState>();
        foreach (var state in states)
        {
            if (state.SettingsOpen && state.CenterColorPickerOpen || state.Mode == TeleportMode.Custom && state.Custom.EditScroll >= 0) extra.Add(state with { DiscardPrompt = true });
            if (state.SettingsOpen && state.WristSettingsOpen && !state.WristLayoutOpen) extra.Add(state with { WristResetConfirm = true });
        }
        using var p = new DashboardPanel();
        int seen = 0;
        foreach (var state in states.Concat(extra))
        {
            p.Render(state);
            foreach (var tile in DashboardPanel.DestructiveTargetsForTest.ToList())
            {
                var hit = DashboardPanel.HitTarget(Centre(tile), state);
                Check(hit.Bounds == tile && DashboardPanel.IsDestructive(hit.Action), $"A red hover tile {tile} answers with a destructive action (answers {hit.Action}, mode {state.Mode})");
                seen++;
            }
        }
        Check(seen >= 8, $"Destructive tiles were checked ({seen})");

        // Record page: Save height at the old Delete place is plain; the saved pattern page has Delete red.
        var record = states.First(s => s.Mode == TeleportMode.Custom && s.Custom.Selected < 0 && s.Custom.EditScroll < 0 && !s.Custom.Naming);
        p.Render(record);
        var saveHeight = DashboardPanel.CustomRows(record.Custom).First(r => r.Label == "Save height").Tile;
        Check(!DashboardPanel.DestructiveTargetsForTest.Contains(saveHeight), "On the Record page Save height is not a destructive (red) target");
        var saved = states.First(s => s.Mode == TeleportMode.Custom && s.Custom.Selected >= 0 && !s.Custom.Naming && !s.Custom.ConfirmDelete && s.Custom.EditScroll < 0);
        p.Render(saved);
        var delete = DashboardPanel.CustomRows(saved.Custom).First(r => r.Label == "Delete").Tile;
        Check(DashboardPanel.DestructiveTargetsForTest.Contains(delete), "On a saved pattern's page Delete is a destructive (red) target");
        var settings = states.First(s => s.SettingsOpen && !s.WristSettingsOpen && !s.CenterColorPickerOpen && !s.DebugPageOpen && s.DriverRegistered);
        p.Render(settings);
        Check(DashboardPanel.DestructiveTargetsForTest.Count == 1, "The Settings page with a driver registered has exactly one red tile (Uninstall driver)");
        var wrist = states.First(s => s.SettingsOpen && s.WristSettingsOpen && !s.WristLayoutOpen);
        p.Render(wrist);
        Check(DashboardPanel.DestructiveTargetsForTest.Count == 1, "Wrist menu settings has exactly one red tile (Reset settings)");
        p.Render(wrist with { WristResetConfirm = true });
        Check(DashboardPanel.DestructiveTargetsForTest.Count == 1, "The wrist reset question has one red tile (Confirm reset)");
    }

    /// <summary>One name for the turn setting, "Smooth" movement, the offset coordinates label.</summary>
    private static void TestRenamedLabels(SelfTestContext ctx)
    {
        var panel = ctx.Panel;
        var turn = panel with { Mode = TeleportMode.Teleport, Turn = new TurnControls(true, 1.25m, true, 750) };
        Check(DashboardPanel.TeleportRows(turn).Any(r => r.Label == "Turn speed") && !DashboardPanel.TeleportRows(turn).Any(r => r.Label == "Turn multiplier"), "Teleport page calls the turn setting 'Turn speed'");
        Check(DashboardPanel.GimmickRows(panel with { GimmicksOpen = true, Gimmick = Array.FindIndex(Gimmicks.Pages, g => g.Name.Contains("Direct", StringComparison.OrdinalIgnoreCase)) }).Any(r => r.Label == "Turn speed"), "Direct Walk calls the turn setting 'Turn speed'");
        foreach (var state in AllPanelStates(panel))
        {
            if (UniformRowsOf(state) is not { } rows) continue;
            Check(!rows.Any(r => r.Value == "Smooth Transition" || r.Label == "Turn multiplier"), "No row shows 'Smooth Transition' or 'Turn multiplier'");
            if (state.SettingsOpen && !state.WristSettingsOpen && !state.CenterColorPickerOpen && !state.DebugPageOpen)
                Check(rows.Any(r => r.Label == "Show offset coordinates in app"), "Settings page says 'Show offset coordinates in app'");
        }
        Check(AllPanelStates(panel).Any(s => UniformRowsOf(s) is { } r && r.Any(x => x.Value == "Smooth")), "Some page shows the movement option 'Smooth'");
        Check(InfoPages.Topics.All(t => t.Paragraphs.All(x => !x.Contains("Turn multiplier") && !x.Contains("Smooth Transition"))), "Info texts use the new names");
    }
}
